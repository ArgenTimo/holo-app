using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContractChecks;

/// <summary>
/// The shared packages are a versioned contract from the first commit (02 §2.1): the editor project consumes
/// avatar.core and avatar.presentation, and their CHANGELOGs state the policy — additions are minor, removals are
/// forbidden (deprecate instead), a change of meaning is major, and it applies in 0.x already. Nothing enforced it.
/// An edited public member compiles here and breaks there, and the first sign is someone else's build.
///
/// This records the public surface of each shared assembly in a committed baseline and fails on any difference.
/// A removal is the forbidden kind. An addition is allowed, but it has to move the version and the CHANGELOG, so it
/// fails too until the baseline is updated on purpose with --update-surface. Neither can happen by accident.
///
/// Syntax level, like the other checks: sources are read without preprocessor symbols, and inherited members are not
/// listed — a baseline describes what the assembly's own files declare. The check is inactive where the baseline
/// directory does not exist, so a partial checkout is quiet rather than wrong.
/// </summary>
public static class PublicSurfaceCheck
{
    public const string RemovedRule = "SURFACE-REMOVED";
    public const string AddedRule = "SURFACE-ADDED";
    public const string MissingRule = "SURFACE-MISSING";

    public static IEnumerable<Violation> Run(Workspace workspace, ChecksConfig config)
    {
        var violations = new List<Violation>();
        var rule = config.PublicSurface;
        if (rule.Assemblies.Count == 0 || string.IsNullOrWhiteSpace(rule.BaselineDirectory)) return violations;
        if (!Directory.Exists(Path.Combine(workspace.Root, rule.BaselineDirectory))) return violations;

        foreach (var assembly in rule.Assemblies)
        {
            var asmdef = workspace.Asmdefs.FirstOrDefault(a => a.Name == assembly);
            if (asmdef == null) continue;

            var current = Surface(workspace, DirectoryOf(asmdef.RelativePath));
            var relative = BaselineRelativePath(rule, assembly);
            var path = Path.Combine(workspace.Root, relative);

            if (!File.Exists(path))
            {
                if (current.Count > 0)
                    violations.Add(new Violation(MissingRule, relative, 0, 0,
                        $"'{assembly}' has a public surface and no committed baseline; record it with " +
                        "Tools/check-contracts.sh --update-surface and review the result"));
                continue;
            }

            var baseline = File.ReadAllLines(path)
                .Where(line => line.Length > 0 && !line.StartsWith("#", StringComparison.Ordinal))
                .ToList();

            foreach (var removed in baseline.Except(current, StringComparer.Ordinal).OrderBy(l => l, StringComparer.Ordinal))
                violations.Add(new Violation(RemovedRule, relative, 0, 0,
                    $"'{assembly}' no longer declares: {removed} — a shared package never removes from its public " +
                    "surface; deprecate instead (CHANGELOG policy, 03 §3.2.2)"));

            foreach (var added in current.Except(baseline, StringComparer.Ordinal).OrderBy(l => l, StringComparer.Ordinal))
                violations.Add(new Violation(AddedRule, relative, 0, 0,
                    $"'{assembly}' now declares: {added} — an addition is a minor version: move the version and the " +
                    "CHANGELOG, then record it with --update-surface"));
        }

        return violations;
    }

    /// <summary>Writes the baseline of every configured assembly. Returns one line per file written.</summary>
    public static IReadOnlyList<string> Write(Workspace workspace, ChecksConfig config)
    {
        var written = new List<string>();
        var rule = config.PublicSurface;
        if (rule.Assemblies.Count == 0 || string.IsNullOrWhiteSpace(rule.BaselineDirectory)) return written;

        Directory.CreateDirectory(Path.Combine(workspace.Root, rule.BaselineDirectory));

        foreach (var assembly in rule.Assemblies)
        {
            var asmdef = workspace.Asmdefs.FirstOrDefault(a => a.Name == assembly);
            if (asmdef == null) continue;

            var surface = Surface(workspace, DirectoryOf(asmdef.RelativePath));
            var relative = BaselineRelativePath(rule, assembly);
            var header = new[]
            {
                $"# Public surface of {assembly}, recorded by Tools/check-contracts.sh --update-surface.",
                "# A removal is forbidden; an addition is a minor version. Review a diff here as a contract change.",
            };

            File.WriteAllLines(Path.Combine(workspace.Root, relative), header.Concat(surface));
            written.Add($"{relative}: {surface.Count} declaration(s)");
        }

        return written;
    }

    private static string BaselineRelativePath(PublicSurfaceRule rule, string assembly) =>
        $"{rule.BaselineDirectory.Replace('\\', '/').TrimEnd('/')}/{assembly}.txt";

    private static string DirectoryOf(string relativePath)
    {
        var slash = relativePath.LastIndexOf('/');
        return slash < 0 ? string.Empty : relativePath[..slash];
    }

    /// <summary>Every public type and public or protected member declared under a directory, in a stable order.</summary>
    public static IReadOnlyList<string> Surface(Workspace workspace, string directory)
    {
        var lines = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var file in workspace.Sources.Where(f => PathRules.IsUnder(f.RelativePath, directory)))
        {
            var root = file.Variants[0].GetRoot();

            foreach (var type in root.DescendantNodes().OfType<TypeDeclarationSyntax>().Where(IsPublicType))
            {
                var owner = Qualify(type);
                lines.Add($"type {owner} {type.Keyword.ValueText}{Bases(type.BaseList)}");

                if (type is RecordDeclarationSyntax { ParameterList: { } primary })
                    lines.Add($"member {owner}.ctor({Parameters(primary)})");

                foreach (var member in type.Members)
                    AddMember(lines, owner, member, implicitlyPublic: type is InterfaceDeclarationSyntax);
            }

            foreach (var enumeration in root.DescendantNodes().OfType<EnumDeclarationSyntax>().Where(IsPublicType))
            {
                var owner = Qualify(enumeration);
                lines.Add($"type {owner} enum");
                foreach (var member in enumeration.Members)
                    lines.Add($"member {owner}.{member.Identifier.ValueText}" +
                              (member.EqualsValue != null ? $" = {Normalise(member.EqualsValue.Value.ToString())}" : string.Empty));
            }

            foreach (var declaration in root.DescendantNodes().OfType<DelegateDeclarationSyntax>()
                         .Where(d => IsPublic(d.Modifiers, false) && ParentTypesArePublic(d)))
                lines.Add($"type {Qualify(declaration)} delegate ({Parameters(declaration.ParameterList)}) : " +
                          Normalise(declaration.ReturnType.ToString()));
        }

        return lines.ToList();
    }

    private static void AddMember(ISet<string> lines, string owner, MemberDeclarationSyntax member, bool implicitlyPublic)
    {
        // Nested types are reached by the type walk; anything not listed here is not part of the surface.
        switch (member)
        {
            case BaseTypeDeclarationSyntax:
            case DelegateDeclarationSyntax:
                return;
        }

        if (!IsPublic(Modifiers(member), implicitlyPublic)) return;

        switch (member)
        {
            case MethodDeclarationSyntax method:
                lines.Add($"member {owner}.{method.Identifier.ValueText}{Normalise(method.TypeParameterList?.ToString())}" +
                          $"({Parameters(method.ParameterList)}) : {Normalise(method.ReturnType.ToString())}{Traits(method.Modifiers)}");
                break;
            case ConstructorDeclarationSyntax constructor:
                lines.Add($"member {owner}.ctor({Parameters(constructor.ParameterList)}){Traits(constructor.Modifiers)}");
                break;
            case PropertyDeclarationSyntax property:
                lines.Add($"member {owner}.{property.Identifier.ValueText} : {Normalise(property.Type.ToString())} " +
                          $"{{{Accessors(property.AccessorList)}}}{Traits(property.Modifiers)}");
                break;
            case IndexerDeclarationSyntax indexer:
                lines.Add($"member {owner}.this[{Parameters(indexer.ParameterList)}] : " +
                          $"{Normalise(indexer.Type.ToString())} {{{Accessors(indexer.AccessorList)}}}{Traits(indexer.Modifiers)}");
                break;
            case EventDeclarationSyntax @event:
                lines.Add($"member {owner}.{@event.Identifier.ValueText} : event {Normalise(@event.Type.ToString())}{Traits(@event.Modifiers)}");
                break;
            case EventFieldDeclarationSyntax eventField:
                foreach (var variable in eventField.Declaration.Variables)
                    lines.Add($"member {owner}.{variable.Identifier.ValueText} : event " +
                              $"{Normalise(eventField.Declaration.Type.ToString())}{Traits(eventField.Modifiers)}");
                break;
            case FieldDeclarationSyntax field:
                foreach (var variable in field.Declaration.Variables)
                    lines.Add($"member {owner}.{variable.Identifier.ValueText} : " +
                              $"{Normalise(field.Declaration.Type.ToString())}{Traits(field.Modifiers)}");
                break;
            case OperatorDeclarationSyntax @operator:
                lines.Add($"member {owner}.operator {@operator.OperatorToken.ValueText}({Parameters(@operator.ParameterList)}) : " +
                          Normalise(@operator.ReturnType.ToString()));
                break;
            case ConversionOperatorDeclarationSyntax conversion:
                lines.Add($"member {owner}.operator {Normalise(conversion.Type.ToString())}({Parameters(conversion.ParameterList)})");
                break;
        }
    }

    private static SyntaxTokenList Modifiers(MemberDeclarationSyntax member) => member switch
    {
        BaseMethodDeclarationSyntax method => method.Modifiers,
        BasePropertyDeclarationSyntax property => property.Modifiers,
        BaseFieldDeclarationSyntax field => field.Modifiers,
        _ => default,
    };

    /// <summary>Public, or protected — a protected member is surface too, for anything that derives.</summary>
    private static bool IsPublic(SyntaxTokenList modifiers, bool implicitlyPublic)
    {
        var declared = false;
        foreach (var modifier in modifiers)
        {
            var text = modifier.ValueText;
            if (text is "public" or "protected") return true;
            if (text is "private" or "internal") declared = true;
        }

        return implicitlyPublic && !declared;
    }

    private static bool IsPublicType(BaseTypeDeclarationSyntax type) =>
        IsPublic(type.Modifiers, ParentIsInterface(type)) && ParentTypesArePublic(type);

    private static bool ParentIsInterface(SyntaxNode node) =>
        node.Parent is InterfaceDeclarationSyntax;

    private static bool ParentTypesArePublic(SyntaxNode node) =>
        node.Ancestors().OfType<BaseTypeDeclarationSyntax>()
            .All(parent => IsPublic(parent.Modifiers, ParentIsInterface(parent)));

    private static string Qualify(BaseTypeDeclarationSyntax type) => Qualify((SyntaxNode)type, Name(type));

    private static string Qualify(DelegateDeclarationSyntax declaration) =>
        Qualify(declaration, declaration.Identifier.ValueText + Normalise(declaration.TypeParameterList?.ToString()));

    private static string Qualify(SyntaxNode node, string name)
    {
        var parts = new List<string> { name };
        foreach (var ancestor in node.Ancestors())
        {
            switch (ancestor)
            {
                case BaseTypeDeclarationSyntax type:
                    parts.Insert(0, Name(type));
                    break;
                case BaseNamespaceDeclarationSyntax @namespace:
                    parts.Insert(0, @namespace.Name.ToString());
                    break;
            }
        }

        return string.Join(".", parts);
    }

    private static string Name(BaseTypeDeclarationSyntax type) =>
        type.Identifier.ValueText + (type is TypeDeclarationSyntax declaration
            ? Normalise(declaration.TypeParameterList?.ToString())
            : string.Empty);

    private static string Bases(BaseListSyntax? bases) =>
        bases == null ? string.Empty : " : " + string.Join(", ", bases.Types.Select(t => Normalise(t.Type.ToString())));

    private static string Parameters(BaseParameterListSyntax? parameters) =>
        parameters == null
            ? string.Empty
            : string.Join(", ", parameters.Parameters.Select(p =>
                string.Concat(p.Modifiers.Select(m => m.ValueText + " ")) +
                Normalise(p.Type?.ToString()) +
                (p.Default != null ? $" = {Normalise(p.Default.Value.ToString())}" : string.Empty)));

    /// <summary>
    /// Accessor kinds that are part of the surface: a private setter is not. An expression-bodied property is a
    /// get-only property and is recorded identically to one — otherwise rewriting <c>{ get; }</c> as <c>=> value</c>
    /// would read as a contract change, and a check that cries wolf is a check people learn to ignore.
    /// </summary>
    private static string Accessors(AccessorListSyntax? accessors) =>
        accessors == null
            ? " get; "
            : string.Concat(accessors.Accessors
                .Where(a => IsPublic(a.Modifiers, true))
                .Select(a => $" {a.Keyword.ValueText};")) + " ";

    /// <summary>Modifiers that change what a member means to a consumer, in a stable order.</summary>
    private static string Traits(SyntaxTokenList modifiers)
    {
        var traits = modifiers
            .Select(m => m.ValueText)
            .Where(m => m is "static" or "const" or "abstract" or "virtual" or "override" or "sealed" or "readonly")
            .OrderBy(m => m, StringComparer.Ordinal)
            .ToList();

        return traits.Count == 0 ? string.Empty : $" [{string.Join(" ", traits)}]";
    }

    private static string Normalise(string? text) =>
        text == null ? string.Empty : string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
