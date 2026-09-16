namespace ContractChecks;

public static class ContractCheckRunner
{
    public static IReadOnlyList<Violation> Run(string root, ChecksConfig config)
    {
        var workspace = Workspace.Load(root, config);

        return workspace.LoadErrors
            .Concat(AssemblyIsolationCheck.Run(workspace, config))
            .Concat(TypeBranchingCheck.Run(workspace, config))
            .Concat(CapabilityMatchingCheck.Run(workspace, config))
            .Concat(PublicSurfaceCheck.Run(workspace, config))
            .Distinct()
            .OrderBy(v => v.Path, StringComparer.Ordinal)
            .ThenBy(v => v.Line)
            .ThenBy(v => v.Column)
            .ThenBy(v => v.RuleId, StringComparer.Ordinal)
            .ToList();
    }
}
