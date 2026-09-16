using System.Text.Json;

namespace ContractChecks;

/// <summary>Command-line entry. Exit codes: 0 clean, 1 violations found, 2 usage or configuration error.</summary>
public static class Cli
{
    public const int ExitClean = 0;
    public const int ExitViolations = 1;
    public const int ExitError = 2;

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        string? root = null;
        string? configPath = null;
        var updateSurface = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg is "-h" or "--help")
            {
                stdout.WriteLine("usage: ContractChecks [--root <repo>] [--config <rules.json>] [--update-surface]");
                return ExitClean;
            }

            if (arg is "--update-surface")
            {
                updateSurface = true;
                continue;
            }

            if ((arg is "--root" or "--config") && i + 1 < args.Length)
            {
                if (arg == "--root") root = args[++i];
                else configPath = args[++i];
                continue;
            }

            stderr.WriteLine($"contract-checks: unknown or incomplete argument '{arg}'");
            return ExitError;
        }

        root = Path.GetFullPath(root ?? Directory.GetCurrentDirectory());
        configPath ??= Path.Combine(root, "Tools", "ContractChecks", "rules.json");

        if (!Directory.Exists(root))
        {
            stderr.WriteLine($"contract-checks: root '{root}' does not exist");
            return ExitError;
        }

        ChecksConfig config;
        try
        {
            config = ChecksConfig.Load(configPath);
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidDataException or UnauthorizedAccessException)
        {
            stderr.WriteLine($"contract-checks: cannot load config '{configPath}': {e.Message}");
            return ExitError;
        }

        if (updateSurface)
        {
            // Recording is deliberate and separate: the checks never rewrite the baseline they are checking against.
            foreach (var line in PublicSurfaceCheck.Write(Workspace.Load(root, config), config))
                stdout.WriteLine(line);
            stdout.WriteLine("contract-checks: public surface recorded; review the diff as a contract change");
            return ExitClean;
        }

        var violations = ContractCheckRunner.Run(root, config);
        foreach (var violation in violations)
            stdout.WriteLine(violation);

        stdout.WriteLine(violations.Count == 0
            ? "contract-checks: OK"
            : $"contract-checks: {violations.Count} violation(s)");

        return violations.Count == 0 ? ExitClean : ExitViolations;
    }
}
