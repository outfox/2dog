using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace twodog.cli;

/// <summary>The machine as the checks see it; tests substitute a fake.</summary>
internal interface IEnvironment
{
    string? Var(string name);
    bool IsWindows { get; }
    bool IsMacOS { get; }
    /// <summary>False only on Windows with the 260-character path limit in force.</summary>
    bool LongPathsEnabled { get; }
    Architecture Architecture { get; }
    bool FileExists(string path);
    bool DirectoryExists(string path);
}

internal sealed class SystemEnvironment : IEnvironment
{
    public static readonly SystemEnvironment Instance = new();

    public string? Var(string name) => Environment.GetEnvironmentVariable(name);
    public bool IsWindows => OperatingSystem.IsWindows();
    public bool IsMacOS => OperatingSystem.IsMacOS();
    public bool LongPathsEnabled => !OperatingSystem.IsWindows() || Microsoft.Win32.Registry.GetValue(
        @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled", 0) is 1;
    public Architecture Architecture => RuntimeInformation.OSArchitecture;
    public bool FileExists(string path) => File.Exists(path);
    public bool DirectoryExists(string path) => Directory.Exists(path);
}

/// <summary>What the doctor command line asked for.</summary>
internal sealed class DoctorOptions
{
    public bool Fix;
    public bool FixAll;
    public bool Strict;
    public bool Offline;
    public bool ListChecks;
    public bool InstallWasmTools;
    public bool InstallAndroidWorkload;
    public HashSet<string> Ignore = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Run a build: null = no build, "" = the default target, else a host folder or project/solution.</summary>
    public string? BuildTarget;

    public string Configuration = "Debug";

    /// <summary>Analyse an existing log instead of checking a project ("-" = stdin).</summary>
    public string? LogFile;
}

/// <summary>
/// Everything a check may consult: the project, the machine, the tool's own versions, the options, and lazily the
/// subprocess-backed facts (each probe runs at most once, and only when a check needs it). The nuget.org query
/// starts as soon as the context exists, so it overlaps with the file checks and the dotnet probes.
/// </summary>
internal sealed class DoctorContext
{
    public required ProjectModel Project { get; init; }
    public required IEnvironment Env { get; init; }
    public required IProcessRunner Runner { get; init; }
    public required DoctorOptions Options { get; init; }

    private readonly Lazy<List<DotnetInfo.Sdk>> _sdks;
    private Lazy<List<string>?> _workloads;
    private readonly Lazy<string?> _globalPackages;
    private Task<IReadOnlyDictionary<string, string?>>? _latest;
    private Dictionary<string, PackageVersion>? _versions;

    public DoctorContext()
    {
        _sdks = new(() => DotnetInfo.ParseSdks(Dotnet("--list-sdks")?.Output ?? []));
        _workloads = new(() => Dotnet("workload", "list") is { Ok: true } r ? DotnetInfo.ParseWorkloads(r.Output) : null);
        _globalPackages = new(() => DotnetInfo.ParseGlobalPackages(Dotnet("nuget", "locals", "global-packages", "-l")?.Output ?? []));
    }

    /// <summary>The same machine facts (probes already run or running) with a freshly loaded project.</summary>
    [SetsRequiredMembers]
    private DoctorContext(DoctorContext other, ProjectModel project)
    {
        Project = project;
        Env = other.Env;
        Runner = other.Runner;
        Options = other.Options;
        _sdks = other._sdks;
        _workloads = other._workloads;
        _globalPackages = other._globalPackages;
        _latest = other._latest;
    }

    public DoctorContext WithProject(ProjectModel project) => new(this, project);

    /// <summary>Kicks off the nuget.org lookup in the background (unless --offline).</summary>
    public DoctorContext Prefetch()
    {
        if (!Options.Offline) _latest ??= Task.Run(() => NuGetLatest.Query([("2dog", ToolVersions.TwoDogVersion)]));
        return this;
    }

    /// <summary>Installed SDKs, newest first; empty when dotnet could not be asked.</summary>
    public List<DotnetInfo.Sdk> Sdks => _sdks.Value;

    /// <summary>Installed workload ids, or null when the listing failed.</summary>
    public List<string>? Workloads => _workloads.Value;

    /// <summary>Hosts included in the requested build; an ordinary check requires no optional workloads.</summary>
    public IReadOnlyList<HostModel> BuildHosts => _buildHosts ??= Options.BuildTarget is { } target
        ? BuildRunner.HostsForTarget(Project, target, Options.Configuration)
        : [];

    private IReadOnlyList<HostModel>? _buildHosts;

    /// <summary>A workload repair changes the machine facts cached for the post-fix check.</summary>
    public void InvalidateWorkloads() =>
        _workloads = new(() => Dotnet("workload", "list") is { Ok: true } r ? DotnetInfo.ParseWorkloads(r.Output) : null);

    /// <summary>The NuGet global packages folder, or null when unknown.</summary>
    public string? GlobalPackages => _globalPackages.Value;

    /// <summary>The latest stable 2dog tool on nuget.org; null offline or unreachable.</summary>
    public string? LatestTool => _latest?.GetAwaiter().GetResult().GetValueOrDefault("2dog");

    /// <summary>The versions the project uses, by property name (props block, literals, the game Sdk).</summary>
    public Dictionary<string, PackageVersion> Versions => _versions ??= ProjectVersions.Current(Project);

    public (bool Threaded, int FrameworkMajor, string Variant, string? SingleReference)? BrowserSettings(string path)
    {
        var result = Dotnet("msbuild", path, "-nologo", $"-p:Configuration={Options.Configuration}",
            "-getProperty:WasmEnableThreads,TargetFramework,TwoDogWebVariant", "-getItem:PackageReference");
        if (result is not { Ok: true }) return null;
        try
        {
            using var output = JsonDocument.Parse(string.Join('\n', result.Output));
            var properties = output.RootElement.GetProperty("Properties");
            var threaded = string.Equals(properties.GetProperty("WasmEnableThreads").GetString(), "true", StringComparison.OrdinalIgnoreCase);
            var single = output.RootElement.GetProperty("Items").GetProperty("PackageReference").EnumerateArray()
                .Select(item => item.GetProperty("Identity").GetString())
                .FirstOrDefault(id => string.Equals(id, "2dog.browser-wasm", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(id, "2dog.browser-wasm.double", StringComparison.OrdinalIgnoreCase));
            if (DotNet.Major(properties.GetProperty("TargetFramework").GetString()?.ToLowerInvariant()) is not { } major) return null;
            var variant = properties.GetProperty("TwoDogWebVariant").GetString()?.ToLowerInvariant();
            if (string.IsNullOrEmpty(variant)) variant = VariantChecks.DefaultVariant(Options.Configuration);
            return (threaded, major, variant, single);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    private ProcessResult? Dotnet(params string[] args)
    {
        try
        {
            return Runner.Run(ProcessRunner.Dotnet(Project.Dir, null, TimeSpan.FromMinutes(2), args), Cancellation.Token);
        }
        catch (ToolException)
        {
            return null;
        }
    }
}

/// <summary>The versions a project uses, read from wherever it keeps them.</summary>
internal static class ProjectVersions
{
    public static Dictionary<string, PackageVersion> Current(ProjectModel project)
    {
        // MSBuild property names are case-insensitive; a lookup by the canonical name must find a lower-cased block.
        var current = new Dictionary<string, PackageVersion>(StringComparer.OrdinalIgnoreCase);
        void Note(string property, PackageRef reference)
        {
            if (reference.Parsed is { } v && (!current.TryGetValue(property, out var have) || v > have))
                current[property] = v;
        }

        foreach (var (name, value) in project.PropsValues) Note(name, new PackageRef(name, value));
        foreach (var host in project.Hosts)
        {
            foreach (var reference in host.Packages.Where(r => r.IsManagedLiteral))
                Note(VersionRewriter.PropertyFor(reference.Id)!, reference);
            if (host.ClientText is { } client)
                foreach (var reference in SafeLiterals(client))
                    Note(VersionRewriter.PropertyFor(reference.Id)!, reference);
        }

        if (project.GameCsprojText is { } game)
        {
            foreach (var reference in SafeLiterals(game))
                Note(VersionRewriter.PropertyFor(reference.Id)!, reference);
            if (VersionRewriter.GodotSdkVersion(game) is { } sdk)
                Note("TwoDogGodotVersion", new PackageRef("Godot.NET.Sdk", sdk));
        }
        return current;
    }

    private static List<PackageRef> SafeLiterals(string text)
    {
        try { return VersionRewriter.Literals(text); }
        catch (System.Xml.XmlException) { return []; }
    }
}
