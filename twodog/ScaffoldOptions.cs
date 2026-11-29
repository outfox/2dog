using System.Reflection;

namespace twodog.cli;

/// <summary>Versions baked in at build time from Directory.Build.props.</summary>
internal static class ToolVersions
{
    private static string Metadata(string key) =>
        typeof(ToolVersions).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == key)?.Value
        ?? throw new InvalidOperationException($"Assembly metadata '{key}' missing");

    public static string TwoDogVersion => Metadata("TwoDogVersion");
    public static string NativesVersion => Metadata("NativesVersion");
    public static string GodotSdkVersion => Metadata("GodotSdkVersion");
    public static string AvaloniaVersion => Metadata("AvaloniaVersion");
    public static string WindowsAppSdkVersion => Metadata("WindowsAppSdkVersion");
    /// <summary>Floats on the patch level ("10.0.*"): restores take the newest servicing release.</summary>
    public static string AspNetCoreVersion => Metadata("AspNetCoreVersion");
    public static string AspNetCoreVersionNet11 => Metadata("AspNetCoreVersionNet11");
    public static string MauiVersion => Metadata("MauiVersion");
    /// <summary>Qt Bridge for C# is pre-release ("0.4.0-beta"): System.Version cannot read it, see <see cref="CompareNuGet"/>.</summary>
    public static string QtBridgeVersion => Metadata("QtBridgeVersion");

    /// <summary>The lowest version a literal or floating NuGet version ("10.0.*") admits; null when unreadable.</summary>
    public static PackageVersion? Floor(string text) =>
        PackageVersion.Parse(text.EndsWith(".*", StringComparison.Ordinal) ? text[..^1] + "0" : text);

    /// <summary>
    /// NuGet's order for versions System.Version cannot read because of a prerelease label ("0.4.0-beta",
    /// "0.4.0.22-beta"): the numbers first, then a release above any prerelease of it, then the labels' dot-separated
    /// parts (numeric ones by value and below text ones). Null when a version part does not parse.
    /// </summary>
    public static int? CompareNuGet(string a, string b)
    {
        var (aNumbers, aLabel) = Split(a);
        var (bNumbers, bLabel) = Split(b);
        if (aNumbers is null || bNumbers is null) return null;
        var byNumbers = aNumbers.CompareTo(bNumbers);
        if (byNumbers != 0) return byNumbers;
        if (aLabel is null || bLabel is null) return aLabel is null ? bLabel is null ? 0 : 1 : -1;
        var aParts = aLabel.Split('.');
        var bParts = bLabel.Split('.');
        for (var i = 0; i < Math.Min(aParts.Length, bParts.Length); i++)
        {
            var aNumeric = long.TryParse(aParts[i], out var aValue);
            var bNumeric = long.TryParse(bParts[i], out var bValue);
            var part = aNumeric && bNumeric ? aValue.CompareTo(bValue)
                : aNumeric != bNumeric ? aNumeric ? -1 : 1
                : string.Compare(aParts[i], bParts[i], StringComparison.OrdinalIgnoreCase);
            if (part != 0) return part;
        }
        return aParts.Length.CompareTo(bParts.Length);

        // Missing parts count as zero, as NuGet reads "1.0" and "1.0.0.0" as one version.
        static (Version? Numbers, string? Label) Split(string text)
        {
            var dash = text.IndexOf('-');
            var numbers = dash < 0 ? text : text[..dash];
            if (!Version.TryParse(numbers, out var v)) return (null, null);
            return (new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0)), dash < 0 ? null : text[(dash + 1)..]);
        }
    }

    /// <summary>Whether a floating NuGet version ("10.0.*") already admits <paramref name="version"/>.</summary>
    public static bool Admits(string text, PackageVersion version) =>
        text.EndsWith(".*", StringComparison.Ordinal) && $"{version}.".StartsWith(text[..^1], StringComparison.Ordinal);
}

/// <summary>Everything a scaffold run needs, once flags and prompts agree.</summary>
internal sealed class ScaffoldOptions
{
    /// <summary>Directory of the Godot project - existing, or the one to create.</summary>
    public string? ProjectPath;

    /// <summary>Base name: the project name for `new`, an override otherwise.</summary>
    public string? NameOverride;

    /// <summary>
    /// New .NET name for a project whose current name contains whitespace (--rename): whitespace in the restore
    /// identity makes `dotnet publish` silently drop the game's NuGet dependencies from hosts.
    /// </summary>
    public string? RenameTo;

    /// <summary>The hosts to create in this run, resolved from flags or prompts.</summary>
    public List<HostSpec> Hosts = [];

    public bool CreateProject;
    public bool DryRun;
    public bool Force;
    public bool Restore = true;
    public bool InstallWasmTools;
    public bool InstallAndroidWorkload;
    public bool UpdateWorkloads;
    public bool? DoublePrecision;

    /// <summary>WasmEnableThreads for the Web and Blazor hosts created in this run; existing hosts keep theirs.</summary>
    public bool? WebThreads;

    /// <summary>The .NET major for a new project (new) or to move the whole project to (update).</summary>
    public int? DotNet;

    /// <summary>Only supplied for interactive terminals; a declined offer leaves workload installation to the user.</summary>
    public Func<Workload, bool>? ConfirmWorkloadInstall;

    /// <summary>Whether the workload's own --install-... flag asked for it.</summary>
    public bool InstallRequested(Workload workload) =>
        workload == Workload.Android ? InstallAndroidWorkload : workload == Workload.WasmTools && InstallWasmTools;
}

/// <summary>The project a run operates on, resolved before anything is planned.</summary>
internal sealed class ProjectContext
{
    public required string Dir { get; init; }
    public required string BaseName { get; init; }

    /// <summary>The parsed project.godot, or null for a project being created.</summary>
    public GodotProjectFile? Godot { get; init; }

    public List<ExistingHost> ExistingHosts { get; init; } = [];

    /// <summary>Every immediate subdirectory of the project, host or not.</summary>
    public List<string> ExistingFolders { get; init; } = [];

    public bool IsNew { get; init; }

    /// <summary>The pending spaced-name fix, when --rename asked for one.</summary>
    public RenameOperation? Rename { get; init; }

    /// <summary>
    /// Folder names a new host must not use: the recognized hosts plus every other directory in the project, so
    /// scaffolding never lands inside unrelated content.
    /// </summary>
    public IEnumerable<string> TakenFolders =>
        ExistingHosts.Select(h => h.Folder).Concat(ExistingFolders).Distinct(StringComparer.OrdinalIgnoreCase);
}

/// <summary>The rename a spaced-name fix performs, resolved before planning.</summary>
internal sealed record RenameOperation(string OldName, string NewName, bool CsprojExists);

/// <summary>An error with a user-facing message (exit code 2).</summary>
internal class ToolException(string message) : Exception(message);

/// <summary>
/// A project whose .NET name contains whitespace (breaks publish, see --rename); what the interactive layer needs
/// to offer the fix.
/// </summary>
internal sealed class SpacedNameException(string message, string oldName, string? suggested, bool canOfferRename)
    : ToolException(message)
{
    public string OldName { get; } = oldName;
    public string? Suggested { get; } = suggested;

    /// <summary>Whether the automated --rename fix applies (no hosts exist yet).</summary>
    public bool CanOfferRename { get; } = canOfferRename;
}

/// <summary>One step of a plan: what it does, of which kind, and the code that does it.</summary>
internal sealed record PlannedAction(string Description, ActionKind Kind, Action Apply);

/// <summary>What kind of change a planned action makes; the JSON report and the plan summary group by it.</summary>
internal enum ActionKind
{
    CreateDir,
    CreateFile,
    Patch,
    GodotConfig,
    Rename,
    Solution,
    Workload,
    Restore,
}

internal enum ActionStatus
{
    Planned,
    Applied,
    Failed,
    NotRun,
}

internal sealed record ActionReport(string Description, ActionKind Kind, ActionStatus Status);

/// <summary>The outcome of a scaffold run, for the exit code and the --json report.</summary>
internal sealed class ScaffoldResult
{
    public required IReadOnlyList<ActionReport> Actions { get; init; }
    public IReadOnlyList<string> Skipped { get; init; } = [];
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public IReadOnlyList<(string Command, string Comment)> NextSteps { get; init; } = [];
    public bool DryRun { get; init; }
    public bool Cancelled { get; init; }

    /// <summary>The step that failed and why; earlier steps stand, later ones never ran.</summary>
    public (string Description, Exception Error)? Failure { get; init; }

    public int ExitCode => Failure is null ? ExitCodes.Ok : ExitCodes.Error;
}
