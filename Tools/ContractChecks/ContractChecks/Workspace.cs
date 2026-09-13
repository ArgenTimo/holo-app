using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ContractChecks;

public sealed record Violation(string RuleId, string Path, int Line, int Column, string Message)
{
    public override string ToString() => Line > 0
        ? $"{Path}:{Line}:{Column}: {RuleId}: {Message}"
        : $"{Path}: {RuleId}: {Message}";
}

public sealed record AsmdefFile(
    string RelativePath,
    string Name,
    string? Guid,
    IReadOnlyList<string> References,
    bool OverrideReferences,
    IReadOnlyList<string> PrecompiledReferences,
    IReadOnlyList<string> DefineConstraints);

/// <summary>
/// One C# file. Parsed once per preprocessor variant (no symbols, all symbols) so that code inside
/// <c>#if</c> blocks cannot hide from the checks.
/// </summary>
public sealed record SourceFile(string RelativePath, IReadOnlyList<SyntaxTree> Variants);

/// <summary>Files under the configured scan roots, loaded once and shared by all checks.</summary>
public sealed class Workspace
{
    private static readonly Regex DirectiveSymbol = new(
        @"^\s*#\s*(?:if|elif)\b(?<expr>.*)$", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    private static readonly Regex Identifier = new(@"[A-Za-z_][A-Za-z0-9_]*", RegexOptions.CultureInvariant);

    private static readonly Regex MetaGuid = new(@"^guid:\s*(?<guid>[0-9a-fA-F]+)\s*$", RegexOptions.Multiline);

    public string Root { get; }
    public IReadOnlyList<AsmdefFile> Asmdefs { get; }
    public IReadOnlyList<SourceFile> Sources { get; }
    public IReadOnlyList<Violation> LoadErrors { get; }

    private Workspace(string root, IReadOnlyList<AsmdefFile> asmdefs, IReadOnlyList<SourceFile> sources,
        IReadOnlyList<Violation> loadErrors)
    {
        Root = root;
        Asmdefs = asmdefs;
        Sources = sources;
        LoadErrors = loadErrors;
    }

    public static Workspace Load(string root, ChecksConfig config)
    {
        var asmdefs = new List<AsmdefFile>();
        var sources = new List<SourceFile>();
        var errors = new List<Violation>();

        foreach (var scanRoot in config.ScanRoots)
        {
            var directory = System.IO.Path.Combine(root, scanRoot);
            if (!Directory.Exists(directory)) continue;

            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                         .OrderBy(f => f, StringComparer.Ordinal))
            {
                var relative = PathRules.Relative(root, file);
                if (file.EndsWith(".asmdef", StringComparison.Ordinal))
                {
                    var parsed = ParseAsmdef(file, relative, out var error);
                    if (parsed != null) asmdefs.Add(parsed);
                    else errors.Add(new Violation("ASM-MALFORMED", relative, 0, 0, error!));
                }
                else if (file.EndsWith(".cs", StringComparison.Ordinal))
                {
                    sources.Add(ParseSource(file, relative));
                }
            }
        }

        return new Workspace(root, asmdefs, sources, errors);
    }

    private static AsmdefFile? ParseAsmdef(string path, string relative, out string? error)
    {
        error = null;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path),
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var json = document.RootElement;

            if (!json.TryGetProperty("name", out var nameElement) || nameElement.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(nameElement.GetString()))
            {
                error = "asmdef has no 'name'";
                return null;
            }

            string? guid = null;
            var metaPath = path + ".meta";
            if (File.Exists(metaPath))
            {
                var match = MetaGuid.Match(File.ReadAllText(metaPath));
                if (match.Success) guid = match.Groups["guid"].Value.ToLowerInvariant();
            }

            return new AsmdefFile(
                relative,
                nameElement.GetString()!,
                guid,
                StringArray(json, "references"),
                json.TryGetProperty("overrideReferences", out var o) && o.ValueKind == JsonValueKind.True,
                StringArray(json, "precompiledReferences"),
                StringArray(json, "defineConstraints"));
        }
        catch (JsonException e)
        {
            error = $"asmdef is not valid JSON: {e.Message}";
            return null;
        }
    }

    private static IReadOnlyList<string> StringArray(JsonElement json, string property)
    {
        if (!json.TryGetProperty(property, out var array) || array.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();
        return array.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.String)
            .Select(e => e.GetString()!)
            .ToList();
    }

    private static SourceFile ParseSource(string path, string relative)
    {
        var text = File.ReadAllText(path);

        var symbols = DirectiveSymbol.Matches(text)
            .SelectMany(m => Identifier.Matches(m.Groups["expr"].Value).Select(i => i.Value))
            .Where(s => s is not "true" and not "false")
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var variants = new List<SyntaxTree>
        {
            CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Latest), path: relative),
        };
        if (symbols.Count > 0)
        {
            variants.Add(CSharpSyntaxTree.ParseText(text,
                new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: symbols), path: relative));
        }

        return new SourceFile(relative, variants);
    }
}

public static class PathRules
{
    public static string Relative(string root, string path) =>
        System.IO.Path.GetRelativePath(root, path).Replace('\\', '/');

    /// <summary>True if <paramref name="relativePath"/> lies inside the directory <paramref name="prefix"/>.</summary>
    public static bool IsUnder(string relativePath, string prefix)
    {
        var directory = prefix.Replace('\\', '/').TrimEnd('/') + "/";
        return relativePath.StartsWith(directory, StringComparison.Ordinal);
    }

    public static bool IsUnderAny(string relativePath, IEnumerable<string> prefixes) =>
        prefixes.Any(p => IsUnder(relativePath, p));
}
