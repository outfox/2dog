using System.Text.RegularExpressions;
using twodog.cli;

namespace twodog.tests.ToolTests;

[Trait("Precision", "Independent")]
public class UpdateTests
{
    /// <summary>A project as an older tool left it: literal versions in every csproj and no props block.</summary>
    private static string AgedProject(TempProjectDir tmp)
    {
        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(0, CliConsole.Run("new", "Game", dir, "--generic", "--web", "--xunit", "--no-restore").ExitCode);
        File.Delete(Path.Combine(dir, "Directory.Build.props"));
        foreach (var csproj in Directory.EnumerateFiles(dir, "*.csproj", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(csproj)
                .Replace("Version=\"$(TwoDogVersion)\"", "Version=\"4.7.1.10\"")
                .Replace("Version=\"[$(TwoDogNativesVersion)]\"", "Version=\"[4.7.1.1]\"")
                .Replace("Version=\"$(TwoDogGodotVersion)\"", "Version=\"4.7.1\"")
                .Replace($"Godot.NET.Sdk/{ToolVersions.GodotSdkVersion}", "Godot.NET.Sdk/4.7.1");
            File.WriteAllText(csproj, text);
        }

        return dir;
    }

    private static T WithRunner<T>(IProcessRunner runner, Func<T> action)
    {
        var previous = UpdateCommand.Runner;
        UpdateCommand.Runner = runner;
        try { return action(); }
        finally { UpdateCommand.Runner = previous; }
    }

    [Fact]
    public void AndroidUpdate_DoesNotRequireItsSdkOrWorkload()
    {
        using var tmp = new TempProjectDir();
        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(ExitCodes.Ok, CliConsole.Run("new", "Game", dir, "--android", "--no-restore").ExitCode);
        var runner = new FakeProcessRunner(r => FakeProcessRunner.Result(r, 0));
        var cmd = CommandLine.Parse(["update", dir, "--no-restore", "--allow-dirty"]);

        var run = WithRunner(runner, () => CliConsole.Capture(() => UpdateCommand.Run(cmd, new Report())));

        Assert.Equal(ExitCodes.Ok, run.ExitCode);
        Assert.DoesNotContain("Could not find an Android SDK", run.Stderr);
        Assert.Empty(runner.Requests);
    }

    [Theory]
    [InlineData(true, "--update-workloads")]
    [InlineData(false, "--update-workloads")]
    [InlineData(true, "--install-wasm-tools")]
    [InlineData(false, "--install-wasm-tools")]
    public void WorkloadFlags_UpdateInstalledOrInstallMissing(bool installed, string option)
    {
        using var tmp = new TempProjectDir();
        var dir = AgedProject(tmp);
        var runner = new FakeProcessRunner(request => request.Args.Contains("list")
            ? FakeProcessRunner.Result(request, 0, "Installed Workload Id", "--------------------",
                installed ? "wasm-tools  10.0.100  SDK" : "", "")
            : FakeProcessRunner.Result(request, 0));
        var run = WithRunner(runner, () => CliConsole.Run("update", dir, option, "--no-restore", "--allow-dirty"));
        Assert.Equal(ExitCodes.Ok, run.ExitCode);
        if (installed && option == "--install-wasm-tools") Assert.Single(runner.Requests);
        else Assert.Contains(runner.Requests, request => request.Args.SequenceEqual(installed
            ? ["workload", "update"] : ["workload", "install", "wasm-tools"]) && request.WorkingDir == dir);
    }

    [Theory]
    [InlineData(true, "--install-wasm-tools")]
    [InlineData(false, "--install-wasm-tools")]
    [InlineData(true, "--update-workloads")]
    [InlineData(false, "--update-workloads")]
    public void WorkloadOnlyUpdate_DoesNotRestoreAnUpToDateProject(bool installed, string option)
    {
        using var tmp = new TempProjectDir();
        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(ExitCodes.Ok, CliConsole.Run("new", "Game", dir, "--web", "--no-restore").ExitCode);
        var before = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, File.ReadAllText);
        var runner = new FakeProcessRunner(request => request.Args.Contains("restore")
            ? throw new Exception("a workload-only update must not restore")
            : request.Args.Contains("list")
                ? FakeProcessRunner.Result(request, 0, "Installed Workload Id", "--------------------",
                    installed ? "wasm-tools  10.0.100  SDK" : "", "")
                : FakeProcessRunner.Result(request, 0));

        var run = WithRunner(runner, () => CliConsole.Run("update", dir, option, "--allow-dirty"));

        Assert.Equal(ExitCodes.Ok, run.ExitCode);
        Assert.Contains(runner.Requests, request => request.Args.SequenceEqual(["workload", "list"]));
        Assert.DoesNotContain(runner.Requests, request => request.Args.Contains("restore"));
        Assert.Equal(before.Keys.Order(), Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Order());
        foreach (var (path, text) in before) Assert.Equal(text, File.ReadAllText(path));
    }

    [Theory]
    [InlineData("wasm-tools", "android")]
    [InlineData("android", "wasm-tools")]
    public void UpdateWorkloads_InstallsEveryMissingWorkloadThenUpdatesOnce(string installed, string missing)
    {
        using var tmp = new TempProjectDir();
        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(ExitCodes.Ok, CliConsole.Run("new", "Game", dir, "--web", "--android", "--no-restore").ExitCode);
        var runner = new FakeProcessRunner(request => request.Args.Contains("list")
            ? FakeProcessRunner.Result(request, 0, "Installed Workload Id", "--------------------", $"{installed}  10.0.100  SDK", "")
            : FakeProcessRunner.Result(request, 0));

        var run = WithRunner(runner, () => CliConsole.Run("update", dir, "--update-workloads", "--no-restore", "--allow-dirty"));

        Assert.Equal(ExitCodes.Ok, run.ExitCode);
        var commands = runner.Requests.Where(request => !request.Args.Contains("list")).Select(request => request.Args).ToList();
        Assert.Equal([["workload", "install", missing], ["workload", "update"]], commands);
    }

    [Fact]
    public void UpdateWorkloads_UpdatesWithoutWorkloadHosts()
    {
        using var tmp = new TempProjectDir();
        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(ExitCodes.Ok, CliConsole.Run("new", "Game", dir, "--generic", "--no-restore").ExitCode);
        var runner = new FakeProcessRunner(request => FakeProcessRunner.Result(request, 0));

        var run = WithRunner(runner, () => CliConsole.Run("update", dir, "--update-workloads", "--no-restore", "--allow-dirty"));

        Assert.Equal(ExitCodes.Ok, run.ExitCode);
        Assert.Equal(["workload", "update"], Assert.Single(runner.Requests).Args);
    }

    [Fact]
    public void WorkloadUpdate_DryRunDoesNotProbeOrModifyTheMachine()
    {
        using var tmp = new TempProjectDir();
        var dir = AgedProject(tmp);
        var runner = new FakeProcessRunner(_ => throw new Exception("must not run a workload command"));
        var run = WithRunner(runner, () => CliConsole.Run("update", dir, "--update-workloads", "--dry-run", "--allow-dirty"));
        Assert.Equal(ExitCodes.Ok, run.ExitCode);
        Assert.Empty(runner.Requests);
        Assert.Contains("update installed workloads (dotnet workload update)", run.Stdout);
    }

    [Fact]
    public void WorkloadUpdateFailure_StopsBeforeRestore()
    {
        using var tmp = new TempProjectDir();
        var dir = AgedProject(tmp);
        var runner = new FakeProcessRunner(request => request.Args.Contains("list")
            ? FakeProcessRunner.Result(request, 0, "Installed Workload Id", "--------------------", "wasm-tools  10.0.100  SDK", "")
            : FakeProcessRunner.Result(request, 1, "update denied"));
        var run = WithRunner(runner, () => CliConsole.Run("update", dir, "--update-workloads", "--allow-dirty"));
        Assert.Equal(ExitCodes.Error, run.ExitCode);
        Assert.DoesNotContain(runner.Requests, request => request.Args.Contains("restore"));
        Assert.Contains("update denied", run.Stderr);
    }

    [Fact]
    public void Update_MigratesLiterals_AndSetsTheBlock()
    {
        using var tmp = new TempProjectDir();
        var dir = AgedProject(tmp);

        var dry = CliConsole.Run("update", dir, "--dry-run", "--no-restore", "--allow-dirty");
        Assert.Equal(0, dry.ExitCode);
        Assert.Contains("would: switch Game.2dog/Game.2dog.csproj to the shared version properties", dry.Stdout);
        Assert.Contains("would: create Directory.Build.props", dry.Stdout);
        Assert.Contains($"would: set Directory.Build.props: TwoDogVersion 4.7.1.10 -> {ToolVersions.TwoDogVersion}", dry.Stdout);
        Assert.Contains($"would: set Game.csproj Sdk to Godot.NET.Sdk/{ToolVersions.GodotSdkVersion} (was 4.7.1)", dry.Stdout);
        Assert.False(File.Exists(Path.Combine(dir, "Directory.Build.props")));

        var run = CliConsole.Run("update", dir, "--no-restore", "--allow-dirty");
        Assert.Equal(0, run.ExitCode);
        var props = PropsPatcher.Read(Path.Combine(dir, "Directory.Build.props"));
        Assert.Equal(ToolVersions.TwoDogVersion, props["TwoDogVersion"]);
        Assert.Equal(ToolVersions.NativesVersion, props["TwoDogNativesVersion"]);
        Assert.Equal(ToolVersions.GodotSdkVersion, props["TwoDogGodotVersion"]);
        var web = File.ReadAllText(Path.Combine(dir, "Game.web", "Game.web.csproj"));
        Assert.Contains("Version=\"$(TwoDogVersion)\"", web);
        Assert.Contains("Version=\"[$(TwoDogNativesVersion)]\"", web);
        Assert.DoesNotMatch(@"Version=""\[?4\.7\.1", web);
        Assert.Contains("Include=\"2dog.godotsharp.editor\" Version=\"$(TwoDogVersion)\"", File.ReadAllText(Path.Combine(dir, "Game.xunit", "Game.xunit.csproj")));
        Assert.DoesNotMatch(@"Version=""\[?4\.7\.1", File.ReadAllText(Path.Combine(dir, "Game.csproj")));
        Assert.Contains($"Godot.NET.Sdk/{ToolVersions.GodotSdkVersion}", File.ReadAllText(Path.Combine(dir, "Game.csproj")));

        var again = CliConsole.Run("update", dir, "--no-restore", "--allow-dirty");
        Assert.Equal(0, again.ExitCode);
        Assert.Contains("Nothing to do", again.Stdout);
    }

    [Fact]
    public void Update_WiresExistingGodotGameWithoutOptOutProperties()
    {
        using var tmp = new TempProjectDir();
        var dir = AgedProject(tmp);
        var path = Path.Combine(dir, "Game.csproj");
        var doc = System.Xml.Linq.XDocument.Load(path);
        doc.Descendants("PackageReference").Where(e =>
            ((string?)e.Attribute("Include"))?.StartsWith("2dog.godotsharp", StringComparison.Ordinal) == true)
            .ToList().ForEach(e => e.Remove());
        doc.Save(path);
        var before = File.ReadAllText(path);
        var dry = CliConsole.Run("update", dir, "--dry-run", "--no-restore", "--allow-dirty");
        Assert.Equal(0, dry.ExitCode);
        Assert.Contains("configure fork bindings", dry.Stdout);
        Assert.Equal(before, File.ReadAllText(path));
        var run = CliConsole.Run("update", dir, "--no-restore", "--allow-dirty");
        Assert.Equal(0, run.ExitCode);
        var after = File.ReadAllText(path);
        Assert.Contains("Include=\"2dog.godotsharp\"", after);
        Assert.Contains("Include=\"2dog.godotsharp.editor\"", after);
        Assert.DoesNotContain("DisableImplicitGodot", after);
        Assert.Equal(ToolVersions.GodotSdkVersion, VersionRewriter.GodotSdkVersion(after));
        var again = CliConsole.Run("update", dir, "--no-restore", "--allow-dirty");
        Assert.Equal(0, again.ExitCode);
        Assert.Contains("Nothing to do", again.Stdout);
    }

    [Fact]
    public void Update_DowngradesGameBindingLiterals()
    {
        using var tmp = new TempProjectDir();
        var dir = AgedProject(tmp);
        var game = Path.Combine(dir, "Game.csproj");
        File.WriteAllText(game, File.ReadAllText(game).Replace("Version=\"4.7.1.10\"", "Version=\"99.0.0.1\""));
        var run = CliConsole.Run("update", dir, "--no-restore", "--allow-dirty");
        Assert.Equal(0, run.ExitCode);
        Assert.Contains("Version=\"$(TwoDogVersion)\"", File.ReadAllText(game));
        Assert.Equal(ToolVersions.TwoDogVersion, PropsPatcher.Read(Path.Combine(dir, PropsPatcher.FileName))["TwoDogVersion"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Update_AddsTheEngineThatTestPackagesNoLongerBring(bool doublePrecision)
    {
        using var tmp = new TempProjectDir();
        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(0, CliConsole.Run(["new", "Game", dir, "--xunit", "--no-restore", .. doublePrecision ? new[] { "--double-precision" } : []]).ExitCode);
        var xunit = Path.Combine(dir, "Game.xunit", "Game.xunit.csproj");
        var engine = "2dog.engine" + (doublePrecision ? ".double" : "");
        var reference = $"<PackageReference Include=\"{engine}\" Version=\"$(TwoDogVersion)\" />";
        // The xunit host as scaffolded before the precision split: no engine reference of its own.
        File.WriteAllText(xunit, Regex.Replace(File.ReadAllText(xunit), @"\s*<PackageReference Include=""2dog\.engine[^""]*""[^>]*/>", ""));

        var dry = CliConsole.Run("update", dir, "--dry-run", "--no-restore", "--allow-dirty");
        Assert.Contains("would: add 2dog.engine to Game.xunit/Game.xunit.csproj (2dog.xunit no longer brings it)", dry.Stdout);
        Assert.DoesNotContain(reference, File.ReadAllText(xunit));

        Assert.Equal(0, CliConsole.Run("update", dir, "--no-restore", "--allow-dirty").ExitCode);
        Assert.Contains(reference, File.ReadAllText(xunit));
        Assert.Contains("Nothing to do", CliConsole.Run("update", dir, "--no-restore", "--allow-dirty").Stdout);
    }

    [Fact]
    public void Update_RefusesADirtyTree_UnlessAllowed()
    {
        using var tmp = new TempProjectDir();
        var dir = AgedProject(tmp);
        var runner = new FakeProcessRunner(r => r.FileName == "git"
            ? FakeProcessRunner.Result(r, 0, " M Game.csproj")
            : FakeProcessRunner.Result(r, 0));

        var refused = WithRunner(runner, () => CliConsole.Run("update", dir, "--no-restore"));
        Assert.Equal(ExitCodes.Error, refused.ExitCode);
        Assert.Contains("uncommitted changes", refused.Stderr);
        Assert.Contains("--allow-dirty", refused.Stderr);
        Assert.False(File.Exists(Path.Combine(dir, "Directory.Build.props")));

        var allowed = WithRunner(runner, () => CliConsole.Run("update", dir, "--allow-dirty"));
        Assert.Equal(0, allowed.ExitCode);
        Assert.True(File.Exists(Path.Combine(dir, "Directory.Build.props")));
        Assert.Contains(runner.Requests, r => r.Args.Contains("restore"));
    }

    [Fact]
    public void Update_TreatsMissingGit_AsAClean()
    {
        using var tmp = new TempProjectDir();
        var dir = AgedProject(tmp);
        var runner = new FakeProcessRunner(r => r.FileName == "git"
            ? throw new ToolException("could not start 'git'")
            : FakeProcessRunner.Result(r, 0));

        var run = WithRunner(runner, () => CliConsole.Run("update", dir, "--no-restore"));
        Assert.Equal(0, run.ExitCode);
    }

    [Fact]
    public void Update_DowngradesNewerGodotSdkWhenTheSharedPinsAlreadyMatch()
    {
        using var tmp = new TempProjectDir();
        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(0, CliConsole.Run("new", "Game", dir, "--generic", "--no-restore").ExitCode);
        var game = Path.Combine(dir, "Game.csproj");
        var before = VersionRewriter.SetGodotSdkVersion(File.ReadAllText(game), "99.0.0-rc.1")!;
        File.WriteAllText(game, before);

        var run = CliConsole.Run("update", dir, "--no-restore", "--allow-dirty");
        Assert.Equal(0, run.ExitCode);
        Assert.Contains("was 99.0.0-rc.1", run.Stdout);
        Assert.Equal(ToolVersions.GodotSdkVersion, VersionRewriter.GodotSdkVersion(File.ReadAllText(game)));
    }

    [Fact]
    public void Update_DowngradeAlignsCoreVersionsAndPreservesNewerCompanions()
    {
        using var tmp = new TempProjectDir();
        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(0, CliConsole.Run("new", "Game", dir, "--web", "--no-restore").ExitCode);
        var game = Path.Combine(dir, "Game.csproj");
        var props = Path.Combine(dir, PropsPatcher.FileName);
        var newerGame = VersionRewriter.SetGodotSdkVersion(File.ReadAllText(game), "99.0.0-rc.1")!;
        var newerProps = PropsPatcher.SetValues(props, [("TwoDogVersion", "99.0.0.2-rc1"),
            ("TwoDogNativesVersion", "99.0.0.1"), ("TwoDogGodotVersion", "99.0.0-rc.1"), ("TwoDogAvaloniaVersion", "99.1.0")])!;
        File.WriteAllText(game, newerGame);
        File.WriteAllText(props, newerProps);

        string[] args = ["update", dir, "--allow-dirty", "--no-restore"];
        var dry = CliConsole.Run([.. args, "--dry-run"]);
        Assert.Equal(0, dry.ExitCode);
        Assert.Contains($"TwoDogVersion 99.0.0.2-rc1 -> {ToolVersions.TwoDogVersion}", dry.Stdout);
        Assert.Equal(newerGame, File.ReadAllText(game));
        Assert.Equal(newerProps, File.ReadAllText(props));

        Assert.Equal(0, CliConsole.Run(args).ExitCode);
        var values = PropsPatcher.Read(props);
        Assert.Equal(ToolVersions.TwoDogVersion, values["TwoDogVersion"]);
        Assert.Equal(ToolVersions.NativesVersion, values["TwoDogNativesVersion"]);
        Assert.Equal(ToolVersions.GodotSdkVersion, values["TwoDogGodotVersion"]);
        Assert.Equal(ToolVersions.GodotSdkVersion, VersionRewriter.GodotSdkVersion(File.ReadAllText(game)));
        Assert.Equal("99.1.0", values["TwoDogAvaloniaVersion"]);
        Assert.Contains("Nothing to do", CliConsole.Run(args).Stdout);
    }

    [Theory]
    [InlineData("10.0.99", "10.0.*")]
    [InlineData("11.0.0", "11.0.0")]
    public void Update_FloatsAspNetCoreUnlessTheProjectIsOnANewerLine(string literal, string expected)
    {
        using var tmp = new TempProjectDir();
        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(0, CliConsole.Run("new", "Game", dir, "--blazor", "--no-restore").ExitCode);
        Assert.Equal(ToolVersions.AspNetCoreVersion, PropsPatcher.Read(Path.Combine(dir, "Directory.Build.props"))["TwoDogAspNetCoreVersion"]);
        var csproj = Path.Combine(dir, "Game.blazor", "Game.blazor.csproj");
        File.WriteAllText(csproj, File.ReadAllText(csproj).Replace("Version=\"$(TwoDogAspNetCoreVersion)\"", $"Version=\"{literal}\""));

        var run = CliConsole.Run("update", dir, "--no-restore", "--allow-dirty");
        Assert.Equal(0, run.ExitCode);
        Assert.Equal(expected, PropsPatcher.Read(Path.Combine(dir, "Directory.Build.props"))["TwoDogAspNetCoreVersion"]);
        Assert.Contains("Version=\"$(TwoDogAspNetCoreVersion)\"", File.ReadAllText(csproj));
    }

    [Theory]
    [InlineData("99.0.0-beta")]
    [InlineData("99.0.0")]
    public void Update_KeepsANewerQtBridgePrerelease(string newer)
    {
        using var tmp = new TempProjectDir();
        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(0, CliConsole.Run("new", "Game", dir, "--qt", "--no-restore").ExitCode);
        // A hand-picked RID package with a literal version, as a project written before the props block might have.
        var csproj = Path.Combine(dir, "Game.qt", "Game.qt.csproj");
        File.WriteAllText(csproj, File.ReadAllText(csproj).Replace(
            "Include=\"QtGroup.Qt.Bridge.CSharp.$(QtBridgeRid)\" Version=\"$(TwoDogQtBridgeVersion)\"",
            $"Include=\"QtGroup.Qt.Bridge.CSharp.win-x64\" Version=\"{newer}\""));

        var run = CliConsole.Run("update", dir, "--no-restore", "--allow-dirty");
        Assert.Equal(0, run.ExitCode);
        Assert.Contains($"TwoDogQtBridgeVersion {ToolVersions.QtBridgeVersion} -> {newer}", run.Stdout);
        Assert.Equal(newer, PropsPatcher.Read(Path.Combine(dir, "Directory.Build.props"))["TwoDogQtBridgeVersion"]);
        Assert.Contains("Version=\"$(TwoDogQtBridgeVersion)\"", File.ReadAllText(csproj));

        // The block's own newer prerelease survives later updates too.
        var again = CliConsole.Run("update", dir, "--no-restore", "--allow-dirty");
        Assert.Equal(0, again.ExitCode);
        Assert.Contains("Nothing to do", again.Stdout);
    }

    [Fact]
    public void Update_KeepsANewerCompanionVersion()
    {
        using var tmp = new TempProjectDir();
        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(0, CliConsole.Run("new", "Game", dir, "--avalonia", "--no-restore").ExitCode);
        var csproj = Path.Combine(dir, "Game.avalonia", "Game.avalonia.csproj");
        File.WriteAllText(csproj, File.ReadAllText(csproj).Replace("Version=\"$(TwoDogAvaloniaVersion)\"", "Version=\"99.0.0\""));

        var run = CliConsole.Run("update", dir, "--no-restore", "--allow-dirty");
        Assert.Equal(0, run.ExitCode);
        Assert.Contains($"TwoDogAvaloniaVersion {ToolVersions.AvaloniaVersion} -> 99.0.0", run.Stdout);
        Assert.Equal("99.0.0", PropsPatcher.Read(Path.Combine(dir, "Directory.Build.props"))["TwoDogAvaloniaVersion"]);
        var text = File.ReadAllText(csproj);
        Assert.Contains("Version=\"$(TwoDogAvaloniaVersion)\"", text);
        Assert.DoesNotContain("99.0.0", text);

        var again = CliConsole.Run("update", dir, "--no-restore", "--allow-dirty");
        Assert.Equal(0, again.ExitCode);
        Assert.Contains("Nothing to do", again.Stdout);
    }

    [Fact]
    public void Update_FailsWhenTheRestoreFails()
    {
        using var tmp = new TempProjectDir();
        var dir = AgedProject(tmp);
        var runner = new FakeProcessRunner(r => r.FileName == "git"
            ? FakeProcessRunner.Result(r, 0)
            : FakeProcessRunner.Result(r, 1, "error NU1102: Unable to find package 2dog.engine"));

        var run = WithRunner(runner, () => CliConsole.Run("update", dir));
        Assert.Equal(ExitCodes.Error, run.ExitCode);
        Assert.Contains("dotnet restore failed", run.Stderr);
        Assert.Contains("NU1102", run.Stderr);
        Assert.True(File.Exists(Path.Combine(dir, "Directory.Build.props")));
    }

    [Fact]
    public void Update_WritesAUtf16PropsFileInItsOwnEncoding()
    {
        using var tmp = new TempProjectDir();
        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(0, CliConsole.Run("new", "Game", dir, "--generic", "--no-restore").ExitCode);
        var props = Path.Combine(dir, "Directory.Build.props");
        var aged = File.ReadAllText(props).Replace($"<TwoDogVersion>{ToolVersions.TwoDogVersion}<", "<TwoDogVersion>4.7.1.10<");
        File.WriteAllText(props, "<?xml version=\"1.0\" encoding=\"utf-16\"?>\n" + aged, System.Text.Encoding.Unicode);

        var run = CliConsole.Run("update", dir, "--no-restore", "--allow-dirty");
        Assert.Equal(0, run.ExitCode);
        Assert.Equal(new byte[] { 0xFF, 0xFE }, File.ReadAllBytes(props).Take(2).ToArray());
        Assert.Equal(ToolVersions.TwoDogVersion, PropsPatcher.Read(props)["TwoDogVersion"]);
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-16\"?>", File.ReadAllText(props));
    }

    [Fact]
    public void Update_AcrossGodotLines_WarnsAboutTheEditor()
    {
        using var tmp = new TempProjectDir();
        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(0, CliConsole.Run("new", "Game", dir, "--generic", "--no-restore").ExitCode);
        var game = Path.Combine(dir, "Game.csproj");
        File.WriteAllText(game, File.ReadAllText(game).Replace($"Godot.NET.Sdk/{ToolVersions.GodotSdkVersion}", "Godot.NET.Sdk/4.6.0"));

        var run = CliConsole.Run("update", dir, "--no-restore", "--allow-dirty", "--dry-run");
        Assert.Equal(0, run.ExitCode);
        Assert.Contains("warning: this moves the project from Godot 4.6 to", run.Stderr);
        Assert.Contains("2dog doctor --build", run.Stderr);
    }

    [Fact]
    public void UpdateTo_ExplainsHowToPickAVersion()
    {
        var ex = Assert.Throws<UsageException>(() => CommandLine.Parse(["update", "--to", "1.2.3"]));
        Assert.Contains("dnx 2dog@<version> update", ex.Message);
        Assert.Equal(Verb.Update, ex.Verb);
    }

    [Fact]
    public void VersionRewriter_MapsPackagesAndReadsTheSdk()
    {
        const string csproj =
            """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="2dog.engine" Version="4.7.1.10"/>
                <PackageReference Include="2dog.browser-wasm" Version="[4.7.1.1]"/>
                <PackageReference Include="Avalonia.Controls.DataGrid" Version="12.0.0"/>
                <PackageReference Include="xunit.v3" Version="3.*"/>
              </ItemGroup>
            </Project>
            """;
        var literals = VersionRewriter.Literals(csproj);
        Assert.Equal(["2dog.engine", "2dog.browser-wasm"], literals.Select(l => l.Id));
        Assert.True(literals[1].IsPinned);
        Assert.Equal(PackageVersion.Parse("4.7.1.1"), literals[1].Parsed);
        Assert.Equal("[$(TwoDogNativesVersion)]", VersionRewriter.Reference("2dog.browser-wasm"));
        Assert.Equal("[$(TwoDogNativesVersion)]", VersionRewriter.Reference("2dog.android-arm64"));
        Assert.Null(VersionRewriter.PropertyFor("Avalonia.Controls.DataGrid"));

        Assert.Equal("4.7.1", VersionRewriter.GodotSdkVersion("<Project Sdk=\"Godot.NET.Sdk/4.7.1\">"));
        Assert.Null(VersionRewriter.SetGodotSdkVersion("<Project Sdk=\"Godot.NET.Sdk/4.7.2\">", "4.7.2"));
        Assert.Equal("<Project Sdk=\"Godot.NET.Sdk/4.7.2\">", VersionRewriter.SetGodotSdkVersion("<Project Sdk=\"Godot.NET.Sdk/4.7.1\">", "4.7.2"));
    }

    [Fact]
    public void VersionRewriter_TreatsARangeAsFloating()
    {
        Assert.True(new PackageRef("2dog.browser-wasm", "[4.7.1.1]").IsPinned);
        Assert.False(new PackageRef("2dog.browser-wasm", "[4.7.1,5.0.0)").IsPinned);
        Assert.False(new PackageRef("2dog.browser-wasm", "4.7.1.1").IsPinned);
        Assert.True(new PackageRef("2dog.browser-wasm", "[$(TwoDogNativesVersion)]").IsPinned);
        Assert.False(new PackageRef("2dog.browser-wasm", "$(TwoDogNativesVersion)").IsPinned);
    }

    [Fact]
    public void VersionRewriter_ReadsSingleQuotedAndSpacedAttributes()
    {
        const string game = "<Project Sdk = 'Godot.NET.Sdk/4.7.1'>\n</Project>\n";
        Assert.Equal("4.7.1", VersionRewriter.GodotSdkVersion(game));
        Assert.Equal("<Project Sdk = 'Godot.NET.Sdk/4.7.2'>\n</Project>\n", VersionRewriter.SetGodotSdkVersion(game, "4.7.2"));

        using var tmp = new TempProjectDir();
        var csproj = tmp.Write("x.csproj",
            "<Project Sdk='Microsoft.NET.Sdk'>\n  <ItemGroup>\n    <PackageReference Include='2dog.engine' Version = '4.7.1.10' />\n" +
            "    <PackageReference Include='2dog.browser-wasm' Version='[4.7.1.1]'/>\n  </ItemGroup>\n</Project>\n");
        var (text, changes) = VersionRewriter.Migrate(csproj);
        Assert.Equal(["2dog.engine 4.7.1.10 -> $(TwoDogVersion)", "2dog.browser-wasm [4.7.1.1] -> [$(TwoDogNativesVersion)]"], changes);
        Assert.Contains("Version = '$(TwoDogVersion)'", text);
        Assert.Contains("Version='[$(TwoDogNativesVersion)]'", text);
    }

    [Fact]
    public void Migrate_KeepsEverythingElseByteIdentical()
    {
        using var tmp = new TempProjectDir();
        var csproj = tmp.Write("x.csproj",
            "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <!-- keep -->\n  <ItemGroup>\n    <PackageReference Include=\"2dog.engine\" Version=\"4.7.1.10\" />\n" +
            "    <PackageReference Include=\"Serilog\"   Version=\"4.0.0\"/>\n  </ItemGroup>\n</Project>\n");

        var (text, changes) = VersionRewriter.Migrate(csproj);
        Assert.Equal(["2dog.engine 4.7.1.10 -> $(TwoDogVersion)"], changes);
        Assert.Equal(File.ReadAllText(csproj).Replace("Version=\"4.7.1.10\"", "Version=\"$(TwoDogVersion)\""), text);
        Assert.DoesNotContain("\r", text);
        Assert.Matches(new Regex("Serilog\"   Version"), text!);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\"")]
    public void VersionRewriter_ReadsAndMigratesVersionElements(string xmlNamespace)
    {
        using var tmp = new TempProjectDir();
        var original = $"<Project{xmlNamespace}>\n  <ItemGroup>\n" +
            "    <!-- <PackageReference Include='2dog.engine' Version='0.0.0' /> -->\n" +
            "    <PackageReference Include='2dog.engine'>\n      <!-- <Version>0.0.0</Version> -->\n      <Version> 4.7.1.10 </Version>\n    </PackageReference>\n" +
            "    <PackageReference Include='2dog.browser-wasm'><Version>[4.7.1.1]</Version></PackageReference>\n" +
            "    <PackageReference Include='2dog.xunit'><Version>$(MyVersion)</Version></PackageReference>\n" +
            "    <PackageReference Include='Serilog'><Version>4.0.0</Version></PackageReference>\n" +
            "  </ItemGroup>\n</Project>\n";
        var csproj = tmp.Write("x.csproj", original);
        var references = VersionRewriter.References(original);
        Assert.Equal(4, references.Count);
        Assert.Equal("4.7.1.10", references[0].RawVersion);
        Assert.True(references[1].IsPinned);
        Assert.Equal(2, VersionRewriter.Literals(original).Count);

        var (text, changes) = VersionRewriter.Migrate(csproj);

        Assert.Equal(2, changes.Count);
        Assert.Equal(original.Replace("4.7.1.10", "$(TwoDogVersion)")
            .Replace("[4.7.1.1]", "[$(TwoDogNativesVersion)]"), text);
        Assert.NotNull(text);
        File.WriteAllText(csproj, text);
        Assert.Null(VersionRewriter.Migrate(csproj).NewText);
    }
}
