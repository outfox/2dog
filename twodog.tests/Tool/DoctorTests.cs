using System.Text.Json;
using twodog.cli;

namespace twodog.tests.ToolTests;

// `2dog doctor`: a fresh scaffold is clean, every breaker is found by id, safe fixes repair and are idempotent,
// announced fixes wait for --fix-all, and the exit code says whether findings remain.
[Collection("doctor statics")] // DoctorCommand.Runner/Environment are process-wide seams: never swap them in parallel.
[Trait("Precision", "Independent")]
public class DoctorTests : IDisposable
{
    private readonly TempProjectDir _tmp = new();
    private readonly string _cache;

    public DoctorTests()
    {
        // A NuGet cache holding exactly what a restored project has, so env.packages-restored passes.
        _cache = Path.Combine(_tmp.Dir, "cache");
        foreach (var (id, version) in new[]
                 {
                     ("2dog.engine", ToolVersions.TwoDogVersion), ("2dog.tools", ToolVersions.NativesVersion),
                     ("2dog.win-x64.editor", ToolVersions.NativesVersion), ("2dog.browser-wasm.release", ToolVersions.NativesVersion),
                 })
            Directory.CreateDirectory(Path.Combine(_cache, id, version));
    }

    public void Dispose() => _tmp.Dispose();

    private FakeProcessRunner Runner(bool wasmTools = true, bool sdk = true, bool android = true, string sdkVersion = "10.0.303") => new(r =>
    {
        if (r.Args.Contains("--list-sdks"))
            return FakeProcessRunner.Result(r, 0, sdk ? [$"{sdkVersion} [C:\\Program Files\\dotnet\\sdk]"] : []);
        if (r.Args.Contains("workload"))
            return FakeProcessRunner.Result(r, 0, "Installed Workload Id   Manifest Version   Installation Source",
                "------------------------------------------------------------", wasmTools ? "wasm-tools              10.0.100/10.0.100  SDK 10.0.300" : "aspire  1.0",
                android ? "android                 36.1.2/10.0.100    SDK 10.0.300" : "", "");
        if (r.Args.Contains("locals"))
            return FakeProcessRunner.Result(r, 0, $"global-packages: {_cache}{Path.DirectorySeparatorChar}");
        if (r.Args.Contains("build"))
            return FakeProcessRunner.Result(r, 0, "Build succeeded.");
        return FakeProcessRunner.Result(r, 0);
    });

    private (int ExitCode, string Stdout, string Stderr) Doctor(string dir, FakeProcessRunner? runner = null, params string[] extra)
    {
        var previousRunner = DoctorCommand.Runner;
        var previousEnv = DoctorCommand.Environment;
        DoctorCommand.Runner = runner ?? Runner();
        DoctorCommand.Environment = new FakeEnvironment();
        ((FakeEnvironment)DoctorCommand.Environment).Vars["GODOT4"] = Environment.ProcessPath!;
        try
        {
            return CliConsole.Run(["doctor", dir, "--offline", .. extra]);
        }
        finally
        {
            DoctorCommand.Runner = previousRunner;
            DoctorCommand.Environment = previousEnv;
        }
    }

    private string Scaffold(params string[] hostFlags)
    {
        var dir = Path.Combine(_tmp.Dir, "Game");
        Assert.Equal(0, CliConsole.Run(["new", "Game", dir, "--no-restore", .. hostFlags]).ExitCode);
        return dir;
    }

    private static JsonElement Findings(string stdout) =>
        JsonDocument.Parse(stdout).RootElement.GetProperty("doctor").GetProperty("findings");

    private static JsonElement? Finding(string stdout, string id) =>
        Findings(stdout).EnumerateArray().Where(f => f.GetProperty("id").GetString() == id).Select(f => (JsonElement?)f).FirstOrDefault();

    /// <summary>The finding when it is a warning or an error; passes and infos do not count.</summary>
    private static JsonElement? Issue(string stdout, string id) =>
        Findings(stdout).EnumerateArray()
            .Where(f => f.GetProperty("id").GetString() == id && f.GetProperty("severity").GetString() is "warn" or "fail")
            .Select(f => (JsonElement?)f).FirstOrDefault();

    private static Dictionary<string, string> Snapshot(string dir) =>
        Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}cache{Path.DirectorySeparatorChar}"))
            .ToDictionary(f => Path.GetRelativePath(dir, f), File.ReadAllText);

    [Fact]
    public void FreshScaffold_IsClean()
    {
        var dir = Scaffold("--generic", "--web", "--xunit");

        var run = Doctor(dir);
        Assert.Equal(0, run.ExitCode);
        Assert.Contains("No issues found", run.Stdout);
        Assert.Contains("ok environment", run.Stdout);

        var json = Doctor(dir, null, "--json");
        var summary = JsonDocument.Parse(json.Stdout).RootElement.GetProperty("doctor").GetProperty("summary");
        Assert.Equal(0, summary.GetProperty("fail").GetInt32());
        Assert.Equal(0, summary.GetProperty("warn").GetInt32());
        Assert.True(summary.GetProperty("pass").GetInt32() > 15);
    }

    [Theory]
    [InlineData("Game.tests")]
    [InlineData("Game.xunit")]
    [InlineData("Game.integration")]
    public void XunitHostNames_RemainRecognizedAndAreNotDuplicated(string folder)
    {
        var dir = Scaffold("--generic", "--web", "--xunit", folder);
        var host = Assert.Single(ProjectModel.Load(dir).Hosts, h => h.Kind == HostKind.Tests);
        Assert.Equal(folder, host.Folder);
        Assert.Equal(ExitCodes.Ok, Doctor(dir, null, "--json", "--strict").ExitCode);

        var before = Snapshot(dir);
        Assert.Equal(ExitCodes.Ok, CliConsole.Run("add", dir, "--yes", "--no-restore").ExitCode);
        Assert.Equal(before, Snapshot(dir));
        Assert.Equal(ExitCodes.Ok, CliConsole.Run("update", dir, "--no-restore", "--allow-dirty", "--yes").ExitCode);
        Assert.Equal(before, Snapshot(dir));
    }

    [Fact]
    public void AllOptInHosts_AreCleanToo()
    {
        var dir = Scaffold("--generic", "--webxr", "--avalonia", "--qt", "--blazor", "--winforms", "--winui", "--xunit");
        var run = Doctor(dir, null, "--json");
        var issues = Findings(run.Stdout).EnumerateArray()
            .Where(f => f.GetProperty("severity").GetString() is "warn" or "fail")
            .Select(f => f.GetProperty("id").GetString()).ToList();
        Assert.Empty(issues);
    }

    [Fact]
    public void Verbose_ListsEveryCheck()
    {
        var dir = Scaffold("--generic", "--web", "--xunit");
        var run = Doctor(dir, null, "-v");
        Assert.Contains("  ok", run.Stdout);
        var ids = Findings(Doctor(dir, null, "--json").Stdout).EnumerateArray().Select(f => f.GetProperty("id").GetString()).ToHashSet();
        foreach (var expected in new[] { "env.dotnet-sdk", "env.wasm-tools", "layout.game-csproj", "game.sdk", "host.gdignore", "sln.contains-hosts", "ver.twodog-outdated", "preset.file" })
            Assert.Contains(expected, ids);
    }

    public static IEnumerable<object[]> SafeBreakers() =>
    [
        ["host.gdignore", "fail", (Action<string>)(d => File.Delete(Path.Combine(d, "Game.web", ".gdignore")))],
        ["host.blazor-launch-settings", "warn", (Action<string>)(d => File.Delete(Path.Combine(d, "Game.blazor", "Properties", "launchSettings.json")))],
        ["preset.desktop", "warn", (Action<string>)(d => Edit(d, "export_presets.cfg", "name=\"Linux\"", "name=\"Linux-old\""))],
        ["preset.web", "fail", (Action<string>)(d => Edit(d, "export_presets.cfg", "name=\"Web\"", "name=\"Web-old\""))],
        ["host.buildtype-deprecated", "warn", (Action<string>)(d => Edit(d, "Game.2dog/Game.2dog.csproj", "<GodotProjectDir>..</GodotProjectDir>", "<GodotProjectDir>..</GodotProjectDir><TwoDogBuildType>debug</TwoDogBuildType>"))],
        ["host.duplicate-analyzers", "warn", (Action<string>)(d => Edit(d, "Game.2dog/Game.2dog.csproj", "<TwoDogRemoveDuplicateGodotAnalyzers>true</TwoDogRemoveDuplicateGodotAnalyzers>", ""))],
        ["game.default-item-excludes", "warn", (Action<string>)(d => Edit(d, "Game.csproj", ";Game.xunit/**", ""))],
        ["layout.root-build-targets", "warn", (Action<string>)(d => File.Delete(Path.Combine(d, "Directory.Build.targets")))],
        ["layout.root-global-json", "warn", (Action<string>)(d => File.Delete(Path.Combine(d, "global.json")))],
        ["sln.build-exclusions", "warn", (Action<string>)(d => Edit(d, "Game.slnx", "<Build Project=\"false\" />", ""))],
        ["godot.xr-shaders", "warn", (Action<string>)(d => Edit(d, "project.godot", "shaders/enabled.web=true", "shaders/enabled.web=false"))],
    ];

    private static void Edit(string dir, string relative, string from, string to)
    {
        var path = Path.Combine(dir, relative);
        var text = File.ReadAllText(path);
        Assert.Contains(from, text);
        File.WriteAllText(path, text.Replace(from, to));
    }

    [Theory]
    [MemberData(nameof(SafeBreakers))]
    public void SafeBreaker_IsFound_FixedAndIdempotent(string id, string severity, Action<string> breaker)
    {
        var dir = Scaffold("--generic", "--web", "--webxr", "--blazor", "--xunit");
        breaker(dir);

        var broken = Doctor(dir, null, "--json");
        var finding = Finding(broken.Stdout, id);
        Assert.NotNull(finding);
        Assert.Equal(severity, finding.Value.GetProperty("severity").GetString());
        Assert.Equal("safe", finding.Value.GetProperty("fix").GetProperty("class").GetString());
        Assert.Equal(severity == "fail" ? ExitCodes.Findings : ExitCodes.Ok, broken.ExitCode);

        var fixed_ = Doctor(dir, null, "--fix");
        Assert.Equal(0, fixed_.ExitCode);
        Assert.Contains("re-check", fixed_.Stdout);
        Assert.Null(Issue(Doctor(dir, null, "--json").Stdout, id));

        var before = Snapshot(dir);
        Assert.Equal(0, Doctor(dir, null, "--fix").ExitCode);
        Assert.Equal(before, Snapshot(dir));
    }

    [Fact]
    public void ManualFindings_HaveRemedies_AndNoFix()
    {
        var dir = Scaffold("--generic", "--repl", "--xunit");
        Edit(dir, "Game.repl/Game.repl.csproj", "<PublishSingleFile>false</PublishSingleFile>", "<PublishSingleFile>true</PublishSingleFile>");
        Edit(dir, "Game.csproj", $"Godot.NET.Sdk/{ToolVersions.GodotSdkVersion}", "Godot.NET.Sdk/4.7.1");

        var run = Doctor(dir, null, "--json");
        Assert.Equal(ExitCodes.Findings, run.ExitCode);
        var singleFile = Finding(run.Stdout, "host.publish-singlefile")!.Value;
        Assert.Equal("fail", singleFile.GetProperty("severity").GetString());
        Assert.False(singleFile.TryGetProperty("fix", out _));
        Assert.Contains("remove PublishSingleFile", singleFile.GetProperty("remedy").GetString());

        var mismatch = Finding(run.Stdout, "game.sdk-mismatch")!.Value;
        Assert.Equal("2dog update", mismatch.GetProperty("remedy").GetString());

        var text = Doctor(dir);
        Assert.Contains("run: 2dog update", text.Stdout);
        Assert.Contains("by hand", text.Stdout);
    }

    [Fact]
    public void AnnouncedFixes_WaitForFixAll()
    {
        var dir = Scaffold("--generic", "--web");
        var csproj = Path.Combine(dir, "Game.csproj");
        File.WriteAllText(csproj, File.ReadAllText(csproj).Replace("<TargetFramework>net10.0<", "<TargetFramework>net9.0<"));

        var run = Doctor(dir, null, "--json");
        Assert.Equal("announced", Finding(run.Stdout, "game.target-framework")!.Value.GetProperty("fix").GetProperty("class").GetString());

        Assert.Equal(0, Doctor(dir, null, "--fix").ExitCode);
        Assert.Contains("<TargetFramework>net9.0<", File.ReadAllText(csproj));

        var all = Doctor(dir, null, "--fix-all");
        Assert.Equal(0, all.ExitCode);
        Assert.Contains("+ announced: upgrade Game.csproj to net10.0", all.Stdout);
        Assert.Contains("<TargetFramework>net10.0<", File.ReadAllText(csproj));
    }

    [Fact]
    public void NonInteractive_PointsAtTheFixCommands()
    {
        var dir = Scaffold("--generic");
        File.Delete(Path.Combine(dir, "Game.2dog", ".gdignore"));
        var run = Doctor(dir);
        Assert.Equal(ExitCodes.Findings, run.ExitCode);
        Assert.Contains("apply the safe fixes:", run.Stdout);
        Assert.Contains("2dog doctor --fix", run.Stdout);
        Assert.Contains("fix: create Game.2dog/.gdignore (safe)", run.Stdout);
    }

    [Fact]
    public void Ignore_DropsAFinding_AndStrict_CountsWarnings()
    {
        var dir = Scaffold("--generic");
        File.Delete(Path.Combine(dir, "Game.2dog", ".gdignore"));
        Assert.Equal(0, Doctor(dir, null, "--ignore", "host.gdignore").ExitCode);

        var dir2 = Path.Combine(_tmp.Dir, "Other");
        Assert.Equal(0, CliConsole.Run("new", "Other", dir2, "--generic", "--no-restore").ExitCode);
        File.Delete(Path.Combine(dir2, "Directory.Build.targets"));
        Assert.Equal(0, Doctor(dir2).ExitCode);
        Assert.Equal(ExitCodes.Findings, Doctor(dir2, null, "--strict").ExitCode);
    }

    [Fact]
    public void NotAProject_IsAToolError_AndGdScriptOnly_IsInfoOnly()
    {
        var missing = Path.Combine(_tmp.Dir, "nothing");
        Directory.CreateDirectory(missing);
        var run = Doctor(missing);
        Assert.Equal(ExitCodes.Error, run.ExitCode);
        Assert.Contains("no project.godot", run.Stderr);

        var gd = Path.Combine(_tmp.Dir, "gd");
        Directory.CreateDirectory(gd);
        File.WriteAllText(Path.Combine(gd, "project.godot"), "[application]\nconfig/name=\"Gd\"\n");
        var plain = Doctor(gd, null, "--json");
        Assert.Equal(0, plain.ExitCode);
        Assert.All(Findings(plain.Stdout).EnumerateArray(), f => Assert.Contains(f.GetProperty("severity").GetString(), new[] { "pass", "info" }));
        Assert.Equal("not a 2dog project yet (no hosts)", Finding(plain.Stdout, "layout.game-csproj")!.Value.GetProperty("title").GetString());
    }

    [Fact]
    public void EnvironmentProblems_AreReported()
    {
        var dir = Scaffold("--generic", "--web");

        var noSdk = Doctor(dir, Runner(sdk: false), "--json");
        Assert.Equal("fail", Finding(noSdk.Stdout, "env.dotnet-sdk")!.Value.GetProperty("severity").GetString());

        var noWasm = Doctor(dir, Runner(wasmTools: false), "--json");
        var wasm = Finding(noWasm.Stdout, "env.wasm-tools")!.Value;
        Assert.Equal("info", wasm.GetProperty("severity").GetString());
        Assert.Equal("dotnet workload install wasm-tools", wasm.GetProperty("remedy").GetString());

        Directory.Delete(Path.Combine(_cache, "2dog.tools"), true);
        var unrestored = Doctor(dir, null, "--json");
        Assert.Contains("2dog.tools", Finding(unrestored.Stdout, "env.packages-restored")!.Value.GetProperty("title").GetString());
    }

    [Fact]
    public void WebHost_WarnsWhenWindowsLongPathsAreDisabled()
    {
        var dir = Scaffold("--web");
        Severity? LongPaths(FakeEnvironment env) => EnvironmentChecks.Run(new DoctorContext
        {
            Project = ProjectModel.Load(dir), Env = env, Runner = Runner(), Options = new DoctorOptions(),
        }).SingleOrDefault(f => f.Id == "env.long-paths")?.Severity;

        Assert.Equal(Severity.Pass, LongPaths(new FakeEnvironment()));
        Assert.Equal(Severity.Warn, LongPaths(new FakeEnvironment { LongPathsEnabled = false }));
        Assert.Null(LongPaths(new FakeEnvironment(isWindows: false) { LongPathsEnabled = false }));
    }

    [Theory]
    [InlineData("--install-wasm-tools")]
    [InlineData("--fix-all")]
    [InlineData("--fix")]
    public void MissingWasmTools_RequiresExplicitInstallation_AndRechecks(string option)
    {
        var dir = Scaffold("--web");
        var installed = false;
        var fallback = Runner();
        var runner = new FakeProcessRunner(request =>
        {
            if (request.Args.SequenceEqual(["workload", "install", "wasm-tools"]))
            {
                installed = true;
                return FakeProcessRunner.Result(request, 0);
            }
            if (request.Args.SequenceEqual(["workload", "list"]))
                return FakeProcessRunner.Result(request, 0, "Installed Workload Id", "-------------------",
                    installed ? "wasm-tools  10.0.100  SDK" : "", "");
            return fallback.Run(request);
        });

        var run = Doctor(dir, runner, "--json", option);
        var shouldInstall = option == "--install-wasm-tools";
        Assert.Equal(ExitCodes.Ok, run.ExitCode);
        Assert.Equal(shouldInstall, installed);
        Assert.Equal(shouldInstall ? "pass" : "info", Finding(run.Stdout, "env.wasm-tools")!.Value.GetProperty("severity").GetString());
        Assert.Equal(shouldInstall ? 2 : 1, runner.Requests.Count(request => request.Args.SequenceEqual(["workload", "list"])));
    }

    [Theory]
    [InlineData("--install-android-workload")]
    [InlineData("--fix")]
    public void MissingAndroidWorkload_IsReportedAndInstalledOnRequest(string option)
    {
        var dir = Scaffold("--generic", "--android");
        var noAndroid = Doctor(dir, Runner(android: false), "--json");
        var finding = Finding(noAndroid.Stdout, "env.android-workload")!.Value;
        Assert.Equal("info", finding.GetProperty("severity").GetString());
        Assert.Equal("dotnet workload install android", finding.GetProperty("remedy").GetString());
        Assert.Contains("Game.android", finding.GetProperty("title").GetString());

        var installed = false;
        var fallback = Runner(android: false);
        var runner = new FakeProcessRunner(request =>
        {
            if (request.Args.SequenceEqual(["workload", "install", "android"]))
            {
                installed = true;
                return FakeProcessRunner.Result(request, 0);
            }
            if (request.Args.SequenceEqual(["workload", "list"]) && installed)
                return FakeProcessRunner.Result(request, 0, "Installed Workload Id", "-------------------",
                    "wasm-tools  10.0.100  SDK", "android  36.1.2/10.0.100  SDK", "");
            return fallback.Run(request);
        });
        var run = Doctor(dir, runner, "--json", option);
        var shouldInstall = option != "--fix";
        Assert.Equal(shouldInstall, installed);
        Assert.Equal(shouldInstall ? "pass" : "info",
            Finding(run.Stdout, "env.android-workload")!.Value.GetProperty("severity").GetString());
        Assert.DoesNotContain(runner.Requests, request => request.Args.Contains("wasm-tools"));
    }

    [Fact]
    public void MissingAndroidSdk_IsOptionalUntilAnAndroidBuild()
    {
        var dir = Scaffold("--android");
        var before = Snapshot(dir);
        var runner = Runner();

        var run = Doctor(dir, runner, "--json", "--fix-all");

        Assert.Equal(ExitCodes.Ok, run.ExitCode);
        var finding = Finding(run.Stdout, "env.android-sdk")!.Value;
        Assert.Equal("info", finding.GetProperty("severity").GetString());
        Assert.Contains("ANDROID_HOME", finding.GetProperty("title").GetString());
        Assert.False(finding.TryGetProperty("fix", out _));
        Assert.Equal(before, Snapshot(dir));
        Assert.DoesNotContain(runner.Requests, r => r.Args.Contains("install"));
    }

    [Theory]
    [InlineData("Game.web", "wasm-tools", "android")]
    [InlineData("Game.android", "android", "wasm-tools")]
    public void FixAll_InstallsOnlyTheSelectedBuildWorkload(string target, string needed, string optional)
    {
        var dir = Scaffold("--web", "--android");
        var installed = false;
        var fallback = Runner(wasmTools: false, android: false);
        var runner = new FakeProcessRunner(request =>
        {
            if (request.Args.SequenceEqual(["workload", "install", needed]))
            {
                installed = true;
                return FakeProcessRunner.Result(request, 0);
            }
            if (request.Args.SequenceEqual(["workload", "list"]) && installed)
                return FakeProcessRunner.Result(request, 0, "Installed Workload Id", "-------------------", $"{needed}  10.0.100  SDK", "");
            return fallback.Run(request);
        });

        var run = Doctor(dir, runner, "--json", "--build", target, "--fix-all");

        Assert.True(installed);
        var check = needed == "android" ? "env.android-workload" : "env.wasm-tools";
        Assert.Equal("pass", Finding(run.Stdout, check)!.Value.GetProperty("severity").GetString());
        Assert.DoesNotContain(runner.Requests, r => r.Args.Contains("install") && r.Args.Contains(optional));
    }

    [Theory]
    [InlineData(null, "info", "info")]
    [InlineData("", "info", "info")]
    [InlineData("Game.2dog", "info", "info")]
    [InlineData("Game.xunit", "info", "info")]
    [InlineData("Game.web", "fail", "info")]
    [InlineData("Game.web/Game.web.csproj", "fail", "info")]
    [InlineData("Game.blazor/Client", "fail", "info")]
    [InlineData("Game.android", "info", "fail")]
    public void WorkloadRequirements_FollowTheBuildTarget(string? target, string wasm, string android)
    {
        var dir = Scaffold("--generic", "--xunit", "--web", "--blazor", "--android");
        var runner = Runner(wasmTools: false, android: false);
        var args = target is null ? new[] { "--json", "--strict", "--fix-all" }
            : target.Length == 0 ? new[] { "--json", "--strict", "--build" }
            : new[] { "--json", "--strict", "--build", target };

        var run = Doctor(dir, runner, args);

        Assert.Equal(wasm, Finding(run.Stdout, "env.wasm-tools")!.Value.GetProperty("severity").GetString());
        Assert.Equal(android, Finding(run.Stdout, "env.android-workload")!.Value.GetProperty("severity").GetString());
        Assert.Equal(android, Finding(run.Stdout, "env.android-sdk")!.Value.GetProperty("severity").GetString());
        Assert.Equal(wasm == "fail" || android == "fail" ? ExitCodes.Findings : ExitCodes.Ok, run.ExitCode);
        Assert.DoesNotContain(runner.Requests, r => r.Args.Contains("install"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SolutionWorkloadRequirements_RespectBuildExclusions(bool legacy)
    {
        var dir = Scaffold("--generic", "--web", "--android");
        if (legacy)
        {
            File.Delete(Path.Combine(dir, "Game.slnx"));
            File.WriteAllText(Path.Combine(dir, "Game.sln"), """
                Microsoft Visual Studio Solution File, Format Version 12.00
                Project("{9A19103F-16F7-4668-BE54-9A1E7A4F7556}") = "Game", "Game.csproj", "{11111111-1111-1111-1111-111111111111}"
                EndProject
                Project("{9A19103F-16F7-4668-BE54-9A1E7A4F7556}") = "Game.web", "Game.web\Game.web.csproj", "{22222222-2222-2222-2222-222222222222}"
                EndProject
                Global
                    GlobalSection(ProjectConfigurationPlatforms) = postSolution
                        {22222222-2222-2222-2222-222222222222}.Debug|Any CPU.ActiveCfg = Debug|Any CPU
                    EndGlobalSection
                EndGlobal
                """ + "\n");
        }
        var model = ProjectModel.Load(dir);
        Assert.DoesNotContain(BuildRunner.HostsForTarget(model, ""), h => h.IsWebLike || h.Kind == HostKind.Android);
        var web = model.Hosts.Single(h => h.Kind == HostKind.Web);
        if (legacy)
        {
            var text = File.ReadAllText(model.Solution!);
            File.WriteAllText(model.Solution!, text.Replace(".ActiveCfg = Debug|Any CPU", ".Build.0 = Debug|Any CPU"));
        }
        else
        {
            var text = File.ReadAllText(model.Solution!);
            File.WriteAllText(model.Solution!, text.Replace("<Build Project=\"false\" />", "<Build Project=\"true\" />"));
        }
        Assert.Contains(BuildRunner.HostsForTarget(ProjectModel.Load(dir), ""), h => h.Folder == web.Folder);
        // A host enabled only in Release must remain optional in Debug.
        var enabled = File.ReadAllText(model.Solution!);
        File.WriteAllText(model.Solution!, legacy
            ? enabled.Replace(".Debug|Any CPU.Build.0", ".Release|Any CPU.Build.0")
            : enabled.Replace("<Build Project=\"true\" />", "<Build Project=\"false\" /><Build Solution=\"Release|*\" Project=\"true\" />"));
        model = ProjectModel.Load(dir);
        Assert.DoesNotContain(BuildRunner.HostsForTarget(model, "", "Debug"), h => h.Folder == web.Folder);
        Assert.Contains(BuildRunner.HostsForTarget(model, "", "Release"), h => h.Folder == web.Folder);
    }

    [Fact]
    public void AndroidHost_IsRecognizedAndItsPresetRestored()
    {
        var dir = Scaffold("--generic", "--android");
        Assert.Contains(ProjectModel.Load(dir).Hosts, h => h.Kind == HostKind.Android && h.Folder == "Game.android");
        Assert.Null(Issue(Doctor(dir, null, "--json").Stdout, "preset.android"));

        var presets = Path.Combine(dir, "export_presets.cfg");
        File.WriteAllText(presets, File.ReadAllText(presets).Replace("name=\"Android\"", "name=\"Phone\""));
        Assert.Equal("fail", Issue(Doctor(dir, null, "--json").Stdout, "preset.android")!.Value
            .GetProperty("severity").GetString());

        Doctor(dir, null, "--json", "--fix");
        Assert.Null(Issue(Doctor(dir, null, "--json").Stdout, "preset.android"));
        Assert.True(ExportPresetOps.HasPreset(File.ReadAllText(presets), ExportPresetOps.AndroidPresetName));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    public void FailedWorkloadProbe_ExplicitInstallIsAttemptedAndRechecked(bool cannotStart, int installExit)
    {
        var dir = Scaffold("--web");
        var installed = false;
        var fallback = Runner();
        var runner = new FakeProcessRunner(request =>
        {
            if (request.Args.SequenceEqual(["workload", "install", "wasm-tools"]))
            {
                installed = installExit == 0;
                return FakeProcessRunner.Result(request, installExit, installed ? "installed" : "installation denied");
            }
            if (request.Args.SequenceEqual(["workload", "list"]))
            {
                if (installed) return FakeProcessRunner.Result(request, 0, "Installed Workload Id", "--------------------", "wasm-tools  10.0.100  SDK", "");
                if (cannotStart) throw new ToolException("listing could not start");
                return FakeProcessRunner.Result(request, 1, "listing failed");
            }
            return fallback.Run(request);
        });

        var diagnostic = Doctor(dir, runner, "--json");
        Assert.Equal(ExitCodes.Ok, diagnostic.ExitCode);
        Assert.Equal("info", Finding(diagnostic.Stdout, "env.wasm-tools")!.Value.GetProperty("severity").GetString());
        Assert.DoesNotContain(runner.Requests, request => request.Args.Contains("install"));
        runner.Requests.Clear();

        var run = Doctor(dir, runner, "--json", "--install-wasm-tools");
        Assert.Equal(installed ? ExitCodes.Ok : ExitCodes.Findings, run.ExitCode);
        Assert.Equal(installed ? "pass" : "fail", Finding(run.Stdout, "env.wasm-tools")!.Value.GetProperty("severity").GetString());
        Assert.Single(runner.Requests, request => request.Args.SequenceEqual(["workload", "install", "wasm-tools"]) && request.WorkingDir == dir);
        Assert.Equal(installed ? 2 : 1, runner.Requests.Count(request => request.Args.SequenceEqual(["workload", "list"])));
    }

    [Fact]
    public void ExplicitInstall_StillFailingVerification_DoesNotReportSuccess()
    {
        var dir = Scaffold("--web");
        var fallback = Runner();
        var runner = new FakeProcessRunner(request => request.Args.SequenceEqual(["workload", "list"])
            ? FakeProcessRunner.Result(request, 1, "listing failed")
            : fallback.Run(request));
        var run = Doctor(dir, runner, "--json", "--install-wasm-tools");
        Assert.Equal(ExitCodes.Findings, run.ExitCode);
        Assert.Equal("fail", Finding(run.Stdout, "env.wasm-tools")!.Value.GetProperty("severity").GetString());
        Assert.Single(runner.Requests, request => request.Args.SequenceEqual(["workload", "install", "wasm-tools"]));
        Assert.Equal(2, runner.Requests.Count(request => request.Args.SequenceEqual(["workload", "list"])));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void WorkloadRepair_StillPrintsCommandsForRemainingFixes(int installExit)
    {
        var dir = Scaffold("--web");
        File.Delete(Path.Combine(dir, "Game.web", ".gdignore"));
        var csproj = Path.Combine(dir, "Game.csproj");
        File.WriteAllText(csproj, File.ReadAllText(csproj).Replace("<TargetFramework>net10.0<", "<TargetFramework>net9.0<"));
        var installed = false;
        var fallback = Runner();
        var runner = new FakeProcessRunner(request =>
        {
            if (request.Args.SequenceEqual(["workload", "install", "wasm-tools"]))
            {
                installed = installExit == 0;
                return FakeProcessRunner.Result(request, installExit);
            }
            if (request.Args.SequenceEqual(["workload", "list"]))
                return FakeProcessRunner.Result(request, 0, "Installed Workload Id", "--------------------",
                    installed ? "wasm-tools  10.0.100  SDK" : "", "");
            return fallback.Run(request);
        });
        var run = Doctor(dir, runner, "--install-wasm-tools");
        Assert.Equal(ExitCodes.Findings, run.ExitCode);
        Assert.Contains("apply the safe fixes:", run.Stdout);
        Assert.Contains("2dog doctor --fix", run.Stdout);
        Assert.Contains("the announced ones as well:", run.Stdout);
        Assert.Contains("2dog doctor --fix-all", run.Stdout);
        Assert.False(File.Exists(Path.Combine(dir, "Game.web", ".gdignore")));
        Assert.Contains("<TargetFramework>net9.0<", File.ReadAllText(csproj));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WorkloadInstallationFailure_RemainsAFinding(bool json)
    {
        var dir = Scaffold("--web");
        var fallback = Runner(wasmTools: false);
        var runner = new FakeProcessRunner(request => request.Args.Contains("install")
            ? FakeProcessRunner.Result(request, 1, "installation denied")
            : fallback.Run(request));
        var run = Doctor(dir, runner, json ? ["--json", "--install-wasm-tools"] : ["--install-wasm-tools"]);
        Assert.Equal(ExitCodes.Findings, run.ExitCode);
        if (json)
        {
            Assert.Equal("fail", Finding(run.Stdout, "env.wasm-tools")!.Value.GetProperty("severity").GetString());
            Assert.Contains(JsonDocument.Parse(run.Stdout).RootElement.GetProperty("errors").EnumerateArray(),
                error => error.GetString()!.Contains("workload install wasm-tools"));
            Assert.Empty(run.Stderr);
        }
        else
        {
            Assert.Contains("wasm-tools workload missing", run.Stdout);
            Assert.Contains("installation denied", run.Stderr);
        }
    }

    [Fact]
    public void ListChecks_CoversTheCatalogueAndSignatures()
    {
        var run = CliConsole.Run("doctor", "--list-checks");
        Assert.Equal(0, run.ExitCode);
        foreach (var check in CheckCatalog.All) Assert.Contains(check.Id, run.Stdout);
        foreach (var signature in BuildSignatures.All) Assert.Contains(signature.Id, run.Stdout);
        Assert.True(CheckCatalog.All.Select(c => c.Id).Distinct().Count() == CheckCatalog.All.Count());

        var json = CliConsole.Run("doctor", "--list-checks", "--json");
        Assert.Equal(CheckCatalog.All.Count() + BuildSignatures.All.Length,
            JsonDocument.Parse(json.Stdout).RootElement.GetProperty("checks").GetArrayLength());
    }

    [Fact]
    public void Log_ExplainsAKnownFailure()
    {
        var log = _tmp.Write("build.log",
            "MSBuild version 17.14\n" +
            "  Game -> P:\\g\\bin\\Debug\\net10.0\\Game.dll\n" +
            "P:\\g\\Game.2dog\\Game.2dog.csproj : error : TwoDog: the Godot project references GodotSharp 4.7.1 (via Godot.NET.Sdk) but 2dog.engine 4.7.2.79 is built for Godot 4.7.2. Mixed versions crash at runtime.\n" +
            "P:\\g\\Game.2dog\\Program.cs(12,5): error CS0103: The name 'Foo' does not exist in the current context\n" +
            "P:\\g\\Game.2dog\\Program.cs(12,5): error CS0103: The name 'Foo' does not exist in the current context\n");

        var run = CliConsole.Run("doctor", "--log", log);
        Assert.Equal(ExitCodes.Findings, run.ExitCode);
        Assert.Contains("Godot.NET.Sdk and 2dog.engine are on different Godot lines", run.Stdout);
        Assert.Contains("run: 2dog update", run.Stdout);
        Assert.Contains("other errors", run.Stdout);
        Assert.Single(run.Stdout.Split('\n'), l => l.Contains("CS0103"));

        var clean = _tmp.Write("ok.log", "Build succeeded.\n    0 Warning(s)\n    0 Error(s)\n");
        var fine = CliConsole.Run("doctor", "--log", clean);
        Assert.Equal(0, fine.ExitCode);
        Assert.Contains("last lines", fine.Stdout);
    }

    [Fact]
    public void Build_RunsAndExplains()
    {
        var dir = Scaffold("--generic");
        var failing = new FakeProcessRunner(r => r.Args.Contains("build")
            ? FakeProcessRunner.Result(r, 1, "error NETSDK1147: To build this project, the following workloads must be installed: wasm-tools")
            : Runner().Run(r));

        var run = Doctor(dir, failing, "--build");
        Assert.Equal(ExitCodes.Findings, run.ExitCode);
        Assert.Contains("Game.slnx (Debug): failed", run.Stdout);
        Assert.Contains("wasm-tools workload is not installed", run.Stdout);
        Assert.Contains("full log:", run.Stdout);
        Assert.Contains(failing.Requests, r => r.Args.Contains("build") && r.Args.Contains("-c") && r.Args.Contains("Debug"));

        var host = Doctor(dir, Runner(), "--build", "Game.2dog", "-c", "Release");
        Assert.Equal(0, host.ExitCode);
        Assert.Contains("Game.2dog.csproj (Release): succeeded", host.Stdout);
    }

    [Fact]
    public void HostCsproj_MissingBothProperties_IsOneFix()
    {
        var dir = Scaffold("--generic");
        Edit(dir, "Game.2dog/Game.2dog.csproj", "<GodotProjectDir>..</GodotProjectDir>", "");
        Edit(dir, "Game.2dog/Game.2dog.csproj", "<TwoDogRemoveDuplicateGodotAnalyzers>true</TwoDogRemoveDuplicateGodotAnalyzers>", "");

        var broken = Doctor(dir, null, "--json");
        Assert.NotNull(Issue(broken.Stdout, "host.godot-project-dir"));
        Assert.NotNull(Issue(broken.Stdout, "host.duplicate-analyzers"));

        Assert.Equal(0, Doctor(dir, null, "--fix").ExitCode);
        var after = Doctor(dir, null, "--json");
        Assert.Null(Issue(after.Stdout, "host.godot-project-dir"));
        Assert.Null(Issue(after.Stdout, "host.duplicate-analyzers"));
        var csproj = File.ReadAllText(Path.Combine(dir, "Game.2dog", "Game.2dog.csproj"));
        Assert.Equal(2, csproj.Split("added by 2dog doctor").Length);
    }

    [Fact]
    public void FixAll_ComposesTheTargetFrameworkUpgrade_WithSafePatches()
    {
        var dir = Scaffold("--generic", "--xunit");
        Edit(dir, "Game.csproj", "<TargetFramework>net10.0</TargetFramework>", "<TargetFramework>net8.0</TargetFramework>");
        Edit(dir, "Game.csproj", ";Game.xunit/**", "");

        var broken = Doctor(dir, null, "--json");
        Assert.Equal("announced", Finding(broken.Stdout, "game.target-framework")!.Value.GetProperty("fix").GetProperty("class").GetString());
        Assert.Equal("safe", Finding(broken.Stdout, "game.default-item-excludes")!.Value.GetProperty("fix").GetProperty("class").GetString());

        Assert.Equal(0, Doctor(dir, null, "--fix-all").ExitCode);
        var csproj = File.ReadAllText(Path.Combine(dir, "Game.csproj"));
        Assert.Contains("<TargetFramework>net10.0</TargetFramework>", csproj);
        Assert.DoesNotContain("net8.0", csproj);
        Assert.Contains("Game.xunit/**", csproj);
        var after = Doctor(dir, null, "--json");
        Assert.Null(Issue(after.Stdout, "game.target-framework"));
        Assert.Null(Issue(after.Stdout, "game.default-item-excludes"));
    }

    [Fact]
    public void Net11GameProject_KeepsItsTargetFramework()
    {
        var dir = Scaffold("--generic");
        Edit(dir, "Game.csproj", "<TargetFramework>net10.0</TargetFramework>", "<TargetFramework>net11.0</TargetFramework>");

        var sdk11 = Runner(sdkVersion: "11.0.100");
        var before = Doctor(dir, sdk11, "--json").Stdout;
        Assert.Null(Issue(before, "game.target-framework"));
        // The scaffolded net10.0 host can no longer reference the game: --fix-all raises it.
        Assert.NotNull(Issue(before, "host.target-framework"));
        Assert.Equal(0, Doctor(dir, sdk11, "--fix-all").ExitCode);
        Assert.Contains("<TargetFramework>net11.0</TargetFramework>", File.ReadAllText(Path.Combine(dir, "Game.csproj")));
        Assert.Contains("<TargetFramework>net11.0</TargetFramework>", File.ReadAllText(Path.Combine(dir, "Game.2dog", "Game.2dog.csproj")));
    }

    [Fact]
    public void OutdatedTargetFramework_IsRaisedWithoutLoweringANet11One()
    {
        var dir = Scaffold("--generic");
        Edit(dir, "Game.csproj", "<TargetFramework>net10.0</TargetFramework>",
            "<TargetFramework>net11.0</TargetFramework><TargetFramework Condition=\"'$(Legacy)' == 'true'\">net8.0</TargetFramework>");

        Assert.Equal(0, Doctor(dir, null, "--fix-all").ExitCode);
        var csproj = File.ReadAllText(Path.Combine(dir, "Game.csproj"));
        Assert.Contains("<TargetFramework>net11.0</TargetFramework>", csproj);
        Assert.Contains("<TargetFramework Condition=\"'$(Legacy)' == 'true'\">net10.0</TargetFramework>", csproj);
    }

    [Fact]
    public void LoadProblems_CoverTraversalAssemblyNames_AndUnreadableFiles()
    {
        var dir = Scaffold("--generic");
        Edit(dir, "project.godot", "project/assembly_name=\"Game\"", "project/assembly_name=\"../Game\"");
        var model = ProjectModel.Load(dir);
        Assert.Contains(model.LoadProblems, p => p.Contains("assembly_name '../Game'"));
        Assert.Equal("Game", model.BaseName);
        Assert.Equal("fail", Finding(Doctor(dir, null, "--json").Stdout, "layout.load-problems")!.Value.GetProperty("severity").GetString());

        var game = Path.Combine(dir, "Game.csproj");
        void AssertUnreadable()
        {
            var locked = ProjectModel.Load(dir);
            Assert.Contains(locked.LoadProblems, p => p.StartsWith("Game.csproj:"));
            Assert.Null(locked.GameCsprojText);
        }

        if (OperatingSystem.IsWindows())
        {
            using var handle = File.Open(game, FileMode.Open, FileAccess.Read, FileShare.None);
            AssertUnreadable();
        }
        else
        {
            if (Environment.IsPrivilegedProcess) return;
            var mode = File.GetUnixFileMode(game);
            File.SetUnixFileMode(game, UnixFileMode.None);
            try { AssertUnreadable(); }
            finally { File.SetUnixFileMode(game, mode); }
        }
    }

    [Fact]
    public void AmbiguousSolutions_AreNotSilentlyPicked()
    {
        var dir = Scaffold("--generic");
        File.Copy(Path.Combine(dir, "Game.slnx"), Path.Combine(dir, "Other.slnx"));

        var model = ProjectModel.Load(dir);
        Assert.Equal(2, model.GameSolutions.Count);
        Assert.Null(model.Solution);
        Assert.Equal("fail", Finding(Doctor(dir, null, "--json").Stdout, "sln.multiple")!.Value.GetProperty("severity").GetString());
    }

    [Fact]
    public void ASolutionNamingASimilarProject_IsNotTheGamesSolution()
    {
        var dir = Scaffold("--generic");
        File.WriteAllText(Path.Combine(dir, "Other.slnx"), "<Solution>\n  <Project Path=\"OtherGame.csproj\" />\n</Solution>\n");

        var model = ProjectModel.Load(dir);
        Assert.Single(model.GameSolutions);
        Assert.Equal("Game.slnx", Path.GetFileName(model.Solution));
    }

    [Fact]
    public void Showcase_HasNoErrors()
    {
        var showcase = Path.Combine(HelperToolTestBed.RepoRoot, "demos", "showcase");
        // The showcase's Blazor host targets net11.0, built by the SDK 11 the repo's global.json pins.
        var run = Doctor(showcase, Runner(sdkVersion: "11.0.100"), "--json");
        var fails = Findings(run.Stdout).EnumerateArray().Where(f => f.GetProperty("severity").GetString() == "fail")
            .Select(f => f.GetProperty("id").GetString()).ToList();
        Assert.Empty(fails);
        Assert.NotNull(Finding(run.Stdout, "ver.managed-elsewhere"));
    }
}

[Trait("Precision", "Independent")]
public class DotnetInfoTests
{
    [Fact]
    public void ParseSdks_OrdersNewestFirst_AndKeepsPreviews()
    {
        var sdks = DotnetInfo.ParseSdks(["8.0.424 [C:\\Program Files\\dotnet\\sdk]", "10.0.303 [C:\\Program Files\\dotnet\\sdk]",
            "11.0.100-preview.5.26302.115 [C:\\Program Files\\dotnet\\sdk]", "garbage"]);
        Assert.Equal(["11.0.100-preview.5.26302.115", "10.0.303", "8.0.424"], sdks.Select(s => s.Raw));
        Assert.True(sdks[0].IsPreview);
        Assert.Equal(300, sdks[1].FeatureBand);
    }

    [Fact]
    public void ParseWorkloads_ReadsTheTable()
    {
        var ids = DotnetInfo.ParseWorkloads(["", "Installed Workload Id      Manifest Version      Installation Source",
            "---------------------------------------------------------------------", "wasm-tools                 10.0.100/10.0.100     SDK 10.0.300",
            "aspire                     8.2.2/8.0.100         VS", "", "Use `dotnet workload search` to find additional workloads to install."]);
        Assert.Equal(["wasm-tools", "aspire"], ids);
        Assert.Empty(DotnetInfo.ParseWorkloads(["nothing here"]));
    }

    [Fact]
    public void ParseGlobalPackages_FindsThePath()
    {
        Assert.Equal("C:\\Users\\me\\.nuget\\packages\\", DotnetInfo.ParseGlobalPackages(["global-packages: C:\\Users\\me\\.nuget\\packages\\"]));
        Assert.Null(DotnetInfo.ParseGlobalPackages(["http-cache: x"]));
    }

    [Theory]
    [InlineData("10.0.100", "latestFeature", "10.0.303", true)]
    [InlineData("10.0.100", "latestFeature", "11.0.100", false)]
    [InlineData("10.0.100", "latestPatch", "10.0.303", false)]
    [InlineData("10.0.100", "latestPatch", "10.0.111", true)]
    [InlineData("10.0.100", "disable", "10.0.111", false)]
    [InlineData("10.0.100", "latestMajor", "11.0.100", true)]
    [InlineData("10.0.400", "latestFeature", "10.0.303", false)]
    public void Satisfies_FollowsTheRollForwardPolicy(string pin, string roll, string installed, bool expected) =>
        Assert.Equal(expected, DotnetInfo.Satisfies(Version.Parse(pin), roll, [new DotnetInfo.Sdk(Version.Parse(installed), installed)]));

    [Fact]
    public void ParseGlobalJson_ToleratesCommentsAndMissingParts()
    {
        var (version, roll) = DotnetInfo.ParseGlobalJson("{ \"$comment\": \"x\", \"sdk\": { \"version\": \"10.0.100\", \"rollForward\": \"latestFeature\" } }");
        Assert.Equal(new Version(10, 0, 100), version);
        Assert.Equal("latestFeature", roll);
        Assert.Equal((null, "latestPatch"), DotnetInfo.ParseGlobalJson("{}"));
        Assert.Equal((null, "latestPatch"), DotnetInfo.ParseGlobalJson("not json"));
    }

    [Fact]
    public void ParseGlobalJson_ToleratesWrongShapes()
    {
        Assert.Equal((null, "latestPatch"), DotnetInfo.ParseGlobalJson("[]"));
        Assert.Equal((null, "latestPatch"), DotnetInfo.ParseGlobalJson("{ \"sdk\": \"10.0.100\" }"));
        Assert.Equal((null, "latestPatch"), DotnetInfo.ParseGlobalJson("{ \"sdk\": { \"version\": 10, \"rollForward\": false } }"));
    }
}

[Trait("Precision", "Independent")]
public class BuildLogAnalyzerTests
{
    [Fact]
    public void EverySignature_MatchesItsOwnSample()
    {
        var samples = new Dictionary<string, string>
        {
            ["build.variant-invalid"] = "error : TwoDog: invalid TwoDogVariant 'fast'. Allowed values: release, debug, editor.",
            ["build.publish-aot"] = "error : TwoDog: PublishAot (NativeAOT) does not support TwoDogVariant 'editor': the editor loads GodotTools and game assemblies at runtime.",
            ["build.publish-singlefile"] = "error : TwoDog: PublishSingleFile does not support TwoDogVariant 'editor': the editor loads GodotTools and game assemblies from disk.",
            ["build.no-import-capability"] = "warning : TwoDog: Godot project 'x' needs a resource import, but no import capability was found (editor libgodot='', helper='', tools='').",
            ["build.import-required"] = "error : TwoDog: import required (TwoDogRequireImport=true) but no import capability is available (editor libgodot='', helper='', tools='').",
            ["build.web-payload-missing"] = "error : TwoDog: web payload (libgodot.a) not found. Searched the 2dog.browser-wasm.release package v4.7.2.3 and the source checkout.",
            ["build.native-missing"] = "warning : 2dog: could not locate libgodot-debug.dll for 2dog.win-x64. Searched NuGet: x - local: y.",
            ["build.nu1213"] = "error NU1213: The package 2dog 4.7.2.79 has a package type DotnetTool that is incompatible with this project.",
            ["build.wasm-tools-missing"] = "error NETSDK1147: To build this project, the following workloads must be installed: wasm-tools",
            ["build.android-workload-missing"] = "error NETSDK1147: To build this project, the following workloads must be installed: android",
            ["build.godotplugins-missing"] = "Unhandled exception. System.IO.FileNotFoundException: TwoDog: GodotPlugins.dll not found (probed GODOTSHARP_DIR, ...)",
            ["build.variant-fallback"] = "TwoDog: TwoDogVariant is 'editor' but libgodot-editor.dll was not found; falling back to libgodot.dll, which may be a different variant.",
        };
        foreach (var (id, line) in samples)
        {
            var diagnosis = BuildLogAnalyzer.Analyze(line);
            Assert.Contains(diagnosis.Matches, m => m.Signature.Id == id);
        }
    }

    [Theory]
    [InlineData("wasm-tools android", true, true)]
    [InlineData("maui-android", false, false)]
    [InlineData("wasm-tools-net8", false, false)]
    [InlineData("android-net8 wasm-tools", true, false)]
    public void MissingWorkloads_MatchWholeWorkloadIds(string workloads, bool wasmTools, bool android)
    {
        var diagnosis = BuildLogAnalyzer.Analyze(
            $"error NETSDK1147: To build this project, the following workloads must be installed: {workloads}");
        Assert.Equal(wasmTools, diagnosis.Matches.Any(m => m.Signature.Id == "build.wasm-tools-missing"));
        Assert.Equal(android, diagnosis.Matches.Any(m => m.Signature.Id == "build.android-workload-missing"));
    }

    [Fact]
    public void RequiredImport_IsAFailure_WhereTheSkippedImportIsAWarning()
    {
        var skipped = BuildLogAnalyzer.Analyze("warning : TwoDog: Godot project 'x' needs a resource import, but no import capability was found (editor libgodot='', helper='', tools='').");
        Assert.Contains(skipped.Matches, m => m.Signature.Id == "build.no-import-capability" && m.Signature.Severity == Severity.Warn);
        Assert.False(skipped.HasProblems);

        var required = BuildLogAnalyzer.Analyze("error : TwoDog: import required (TwoDogRequireImport=true) but no import capability is available (editor libgodot='', helper='', tools='').");
        Assert.Contains(required.Matches, m => m.Signature.Id == "build.import-required" && m.Signature.Severity == Severity.Fail);
        Assert.True(required.HasProblems);
    }

    [Fact]
    public void UnmatchedErrors_AreDedupedAndCapped_TailOnlyWhenNothingElse()
    {
        var text = string.Join('\n', Enumerable.Range(0, 30).Select(i => $"a.cs({i},1): error CS9999: boom {i % 25}"));
        var diagnosis = BuildLogAnalyzer.Analyze(text);
        Assert.Empty(diagnosis.Matches);
        Assert.Equal(20, diagnosis.UnmatchedErrors.Count);
        Assert.Empty(diagnosis.Tail);

        var quiet = BuildLogAnalyzer.Analyze(string.Join('\n', Enumerable.Range(0, 40).Select(i => $"line {i}")));
        Assert.Equal(25, quiet.Tail.Count);
        Assert.False(quiet.HasProblems);
    }
}
