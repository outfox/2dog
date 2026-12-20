using System.Text.Json;
using twodog.cli;

namespace twodog.tests.ToolTests;

// Individual doctor checks against deliberately damaged scaffolds: what a fresh project passes must be reported
// once an author disables, removes or mistypes it, and the fixes must follow a solution migration.
[Collection("doctor statics")] // DoctorCommand.Runner/Environment are process-wide seams: never swap them in parallel.
[Trait("Precision", "Independent")]
public class DoctorCheckTests : IDisposable
{
    private readonly TempProjectDir _tmp = new();
    private readonly string _cache;

    public DoctorCheckTests()
    {
        _cache = Path.Combine(_tmp.Dir, "cache");
        foreach (var (id, version) in new[]
                 {
                     ("2dog.engine", ToolVersions.TwoDogVersion), ("2dog.tools", ToolVersions.NativesVersion),
                     ("2dog.win-x64.editor", ToolVersions.NativesVersion), ("2dog.browser-wasm.release", ToolVersions.NativesVersion),
                 })
            Directory.CreateDirectory(Path.Combine(_cache, id, version));
    }

    public void Dispose() => _tmp.Dispose();

    private FakeProcessRunner Runner() => new(r =>
    {
        if (r.Args.Contains("--list-sdks"))
            return FakeProcessRunner.Result(r, 0, "10.0.303 [C:\\Program Files\\dotnet\\sdk]");
        if (r.Args.Contains("workload"))
            return FakeProcessRunner.Result(r, 0, "Installed Workload Id   Manifest Version   Installation Source",
                "------------------------------------------------------------", "wasm-tools              10.0.100/10.0.100  SDK 10.0.300", "");
        if (r.Args.Contains("locals"))
            return FakeProcessRunner.Result(r, 0, $"global-packages: {_cache}{Path.DirectorySeparatorChar}");
        return FakeProcessRunner.Result(r, 0);
    });

    private (int ExitCode, string Stdout, string Stderr) Doctor(string dir, params string[] extra)
    {
        var previousRunner = DoctorCommand.Runner;
        var previousEnv = DoctorCommand.Environment;
        DoctorCommand.Runner = Runner();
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
        var (exitCode, stdout, stderr) = CliConsole.Run(["new", "Game", dir, "--no-restore", .. hostFlags]);
        Assert.True(exitCode == 0, $"new exited {exitCode}\n{stdout}\n{stderr}");
        return dir;
    }

    private static List<JsonElement> Findings(string stdout, string id) =>
        JsonDocument.Parse(stdout).RootElement.GetProperty("doctor").GetProperty("findings").EnumerateArray()
            .Where(f => f.GetProperty("id").GetString() == id).ToList();

    /// <summary>The one warn/fail finding with that id; asserts its severity and whether it carries a fix.</summary>
    private static JsonElement Issue(string stdout, string id, string severity, bool fixable)
    {
        var issue = Assert.Single(Findings(stdout, id), f => f.GetProperty("severity").GetString() is "warn" or "fail");
        Assert.Equal(severity, issue.GetProperty("severity").GetString());
        Assert.Equal(fixable, issue.TryGetProperty("fix", out _));
        return issue;
    }

    private static void Edit(string dir, string relative, string from, string to)
    {
        var path = Path.Combine(dir, relative);
        var text = File.ReadAllText(path);
        Assert.Contains(from, text);
        File.WriteAllText(path, text.Replace(from, to));
    }

    [Fact]
    public void DoctorChecksConfiguredScriptPackagesAgainstGamePrecision()
    {
        var dir = Scaffold("--generic");
        var host = Path.Combine(dir, "Game.2dog");
        Assert.Equal(0, CliConsole.Run("configure", host, "--gdscript", "il", "--double-precision").ExitCode);
        Assert.DoesNotContain(Findings(Doctor(dir, "--json").Stdout, "host.gdscript"),
            f => f.GetProperty("severity").GetString() == "fail");
        Edit(host, ".2dog-scripts/Game.2dog.Scripts.csproj", "2dog.gdscript$(_ScriptsSuffix)", "2dog.gdscript");
        Issue(Doctor(dir, "--json").Stdout, "host.gdscript", "fail", false);
    }

    [Theory]
    [InlineData("web", "net10.0", "godot-web-threads")]
    [InlineData("blazor", "net11.0", "godot-web-threads-net11")]
    public void BrowserCache_UsesConfiguredThreadModePrecisionAndActiveReferences(string kind, string framework, string bundledFolder)
    {
        var dir = Scaffold($"--{kind}", "--double-precision");
        var host = $"Game.{kind}";
        var path = Path.Combine(dir, kind == "blazor" ? Hosts.BlazorClientProject(host) : $"{host}/{host}.csproj");
        var props = Path.GetRelativePath(Path.GetDirectoryName(path)!, Path.Combine(dir, "Directory.Build.props"));
        HostChecks.AddProperties(Path.Combine(dir, "Directory.Build.props"), ("TwoDogWebThreads", "true"));
        File.WriteAllText(path, $$"""
            <Project>
                <Import Project="{{props}}" />
                <PropertyGroup>
                    <TargetFramework>{{framework}}</TargetFramework>
                    <RuntimeIdentifier>browser-wasm</RuntimeIdentifier>
                    <GodotProjectDir>..</GodotProjectDir>
                    <WasmEnableThreads>false</WasmEnableThreads>
                    <WasmEnableThreads Condition="'$(Configuration)' == 'Release'">$(TwoDogWebThreads)</WasmEnableThreads>
                    <TwoDogWebVariant Condition="'$(Configuration)' == 'Shipping'">Debug</TwoDogWebVariant>
                </PropertyGroup>
                <ItemGroup>
                    <PackageReference Include="2dog.browser-wasm.double" Condition="'$(WasmEnableThreads)' != 'true'" />
                    <PackageReference Include="2dog.browser-wasm.threads.double" Condition="'$(WasmEnableThreads)' == 'true'" />
                </ItemGroup>
            </Project>
            """);
        foreach (var (id, version) in new[] { ("2dog.engine", ToolVersions.TwoDogVersion), ("2dog.tools", ToolVersions.NativesVersion),
                     ("2dog.win-x64.editor", ToolVersions.NativesVersion), ("2dog.browser-wasm.debug", ToolVersions.NativesVersion),
                     ("2dog.browser-wasm.threads.release", ToolVersions.NativesVersion) })
            Directory.CreateDirectory(Path.Combine(_cache, id + ".double", version));

        var probes = Runner();
        var runner = new FakeProcessRunner(r => r.Args.Contains("msbuild") ? ProcessRunner.Default.Run(r) : probes.Run(r));
        Finding[] Check(string configuration) => EnvironmentChecks.Run(new DoctorContext
        {
            Project = ProjectModel.Load(dir), Options = new() { BuildTarget = host, Configuration = configuration },
            Runner = runner, Env = new FakeEnvironment(),
        }).Where(f => f.Id == "env.packages-restored").ToArray();

        void AddArchive(string package, string folder)
        {
            var dir = Directory.CreateDirectory(Path.Combine(_cache, package, ToolVersions.NativesVersion, folder, "libgodot"));
            File.WriteAllText(Path.Combine(dir.FullName, "libgodot.a"), "");
        }

        var band = framework.Split('.')[0];
        var singlePayload = $"2dog.browser-wasm.debug.{band}.double";
        var threadedPayload = $"2dog.browser-wasm.threads.release.{band}.double";
        var singleFolder = bundledFolder.Replace("-threads", "");
        AddArchive($"2dog.browser-wasm.debug.{band}", singleFolder);
        var otherBand = band == "net10" ? "net11" : "net10";
        AddArchive($"2dog.browser-wasm.debug.{otherBand}.double", otherBand == "net10" ? "godot-web" : "godot-web-net11");
        var missing = Assert.Single(Check("Debug"));
        Assert.Equal(Severity.Warn, missing.Severity);
        Assert.Contains(singlePayload, missing.Title);
        Assert.Contains("libgodot.a", missing.Title);
        AddArchive(singlePayload, singleFolder);
        Assert.Equal(Severity.Pass, Assert.Single(Check("Debug")).Severity);
        Assert.Equal(Severity.Pass, Assert.Single(Check("Shipping")).Severity);

        AddArchive(threadedPayload, singleFolder);
        var wrongFolder = Assert.Single(Check("Release"));
        Assert.Equal(Severity.Warn, wrongFolder.Severity);
        Assert.Contains(threadedPayload, wrongFolder.Title);
        Assert.Contains(bundledFolder, wrongFolder.Title);
        AddArchive(threadedPayload, bundledFolder);
        Assert.Equal(Severity.Pass, Assert.Single(Check("Release")).Severity);

        File.WriteAllText(path, File.ReadAllText(path).Replace("2dog.browser-wasm.threads.double", "2dog.browser-wasm.double"));
        var stale = Assert.Single(Check("Release"));
        Assert.Equal(Severity.Warn, stale.Severity);
        Assert.Contains("2dog.browser-wasm.threads.double", stale.Remedy);
        AddArchive("2dog.browser-wasm.release.double", bundledFolder);
        Assert.Equal(Severity.Pass, Assert.Single(Check("Release")).Severity);
    }

    [Theory]
    [InlineData("2dog", "TwoDogVariant", "editor", false)]
    [InlineData("android", "TwoDogVariant", "editor", true)]
    [InlineData("web", "TwoDogWebVariant", "editor", true)]
    [InlineData("webxr", "TwoDogWebVariant", "invalid", true)]
    [InlineData("blazor", "TwoDogWebVariant", "editor", true)]
    [InlineData("web", "TwoDogWebVariant", "debug", false)]
    [InlineData("web", "TwoDogVariant", "invalid", true)]
    [InlineData("web", "TwoDogVariant", "editor", false)]
    [InlineData("web", "TwoDogWebVariant", "DEBUG", false)]
    public void NativeVariants_FollowEachHostPlatform(string kind, string property, string value, bool invalid)
    {
        var dir = Scaffold(kind == "2dog" ? "--generic" : $"--{kind}");
        var path = kind == "blazor" ? Hosts.BlazorClientProject("Game.blazor") : $"Game.{kind}/Game.{kind}.csproj";
        HostChecks.AddProperties(Path.Combine(dir, path), (property, value));

        var findings = Findings(Doctor(dir, "--json").Stdout, "host.variant");

        Assert.Equal(invalid, findings.Any(f => f.GetProperty("severity").GetString() == "fail"));
        if (invalid) Assert.Contains(property, Assert.Single(findings).GetProperty("title").GetString());
    }

    [Fact]
    public void NativeVariants_RespectInheritedSettingsAndConfigurationOverrides()
    {
        var dir = Scaffold("--web");
        HostChecks.AddProperties(Path.Combine(dir, "Directory.Build.props"), ("TwoDogWebVariant", "editor"));
        Issue(Doctor(dir, "--json").Stdout, "host.variant", "fail", false);
        var path = Path.Combine(dir, "Game.web/Game.web.csproj");
        var text = File.ReadAllText(path).Replace("</Project>", "<PropertyGroup Condition=\"'$(Configuration)' == 'Debug'\"><TwoDogWebVariant>debug</TwoDogWebVariant></PropertyGroup></Project>");
        File.WriteAllText(path, text);
        Assert.DoesNotContain(Findings(Doctor(dir, "--json").Stdout, "host.variant"), f => f.GetProperty("severity").GetString() == "fail");
        Issue(Doctor(dir, "--json", "-c", "Release").Stdout, "host.variant", "fail", false);
    }

    [Fact]
    public void NativeVariants_UnresolvedExpressionsAreInformational()
    {
        var dir = Scaffold("--web");
        HostChecks.AddProperties(Path.Combine(dir, "Game.web/Game.web.csproj"), ("TwoDogWebVariant", "$(CustomVariant)"));
        Assert.Equal("info", Assert.Single(Findings(Doctor(dir, "--json").Stdout, "host.variant")).GetProperty("severity").GetString());
    }

    [Fact]
    public void NativeVariants_OnlyInheritPropsThatAreActuallyChained()
    {
        File.WriteAllText(Path.Combine(_tmp.Dir, "Directory.Build.props"),
            "<Project><PropertyGroup><TwoDogWebVariant>editor</TwoDogWebVariant></PropertyGroup></Project>");
        var dir = Scaffold("--web");
        Issue(Doctor(dir, "--json").Stdout, "host.variant", "fail", false);

        var hostDir = Path.Combine(dir, "Game.web");
        File.WriteAllText(Path.Combine(hostDir, "unrelated.props"), "<Project />");
        File.WriteAllText(Path.Combine(hostDir, "Directory.Build.props"),
            "<Project><Import Project=\"unrelated.props\" /></Project>");
        Assert.DoesNotContain(Findings(Doctor(dir, "--json").Stdout, "host.variant"),
            f => f.GetProperty("severity").GetString() == "fail");
    }

    [Theory]
    [InlineData("<Choose><When Condition=\"'$(UseEditor)' == 'true'\">", "</When></Choose>")]
    [InlineData("<Target Name=\"SelectVariant\">", "</Target>")]
    public void NativeVariants_ComplexControlFlowNeedsMsBuild(string open, string close)
    {
        var dir = Scaffold("--web");
        var path = Path.Combine(dir, "Game.web/Game.web.csproj");
        File.WriteAllText(path, File.ReadAllText(path).Replace("</Project>",
            open + "<PropertyGroup><TwoDogWebVariant>editor</TwoDogWebVariant></PropertyGroup>" + close + "</Project>"));
        Assert.Equal("info", Assert.Single(Findings(Doctor(dir, "--json").Stdout, "host.variant")).GetProperty("severity").GetString());
    }

    [Theory]
    [InlineData("web")]
    [InlineData("android")]
    [InlineData("ios")]
    public void NativeVariants_SelectedEditorBuildRejectsUnsupportedDefaults(string kind)
    {
        var dir = Scaffold($"--{kind}");
        var finding = Issue(Doctor(dir, "--json", "--build", $"Game.{kind}", "-c", "Editor").Stdout, "host.variant", "fail", false);
        Assert.Contains("'editor'", finding.GetProperty("title").GetString());
    }

    [Fact]
    public void MissingPresetFile_FailsAndIsRecreated()
    {
        var dir = Scaffold("--generic");
        File.Delete(Path.Combine(dir, "export_presets.cfg"));

        var run = Doctor(dir, "--json");
        Assert.Equal(ExitCodes.Findings, run.ExitCode);
        Issue(run.Stdout, "preset.file", "fail", fixable: true);

        Assert.Equal(0, Doctor(dir, "--fix").ExitCode);
        Assert.True(File.Exists(Path.Combine(dir, "export_presets.cfg")));
        Assert.All(Findings(Doctor(dir, "--json").Stdout, "preset.file"), f => Assert.Equal("pass", f.GetProperty("severity").GetString()));
    }

    [Fact]
    public void DisabledGameProperty_IsReportedWithoutAFix()
    {
        var dir = Scaffold("--generic");
        Edit(dir, "Game.csproj", "<EnableDynamicLoading>true</EnableDynamicLoading>", "<EnableDynamicLoading>false</EnableDynamicLoading>");

        var issue = Issue(Doctor(dir, "--json").Stdout, "game.properties", "warn", fixable: false);
        Assert.Contains("EnableDynamicLoading", issue.GetProperty("title").GetString());
        Assert.Contains("set EnableDynamicLoading to true", issue.GetProperty("remedy").GetString());
    }

    [Fact]
    public void PublishAot_FailsOnlyWhereNativeAotCannotWork()
    {
        var dir = Scaffold("--generic", "--avalonia", "--winforms", "--android", "--web", "--blazor", "--xunit");
        foreach (var host in new[] { "Game.2dog", "Game.avalonia", "Game.winforms", "Game.android", "Game.web", "Game.xunit" })
            Edit(dir, $"{host}/{host}.csproj", "<GodotProjectDir>..</GodotProjectDir>",
                "<GodotProjectDir>..</GodotProjectDir><PublishAot>true</PublishAot>");
        Edit(dir, "Game.blazor/Game.blazor.csproj", "<TargetFramework>net10.0</TargetFramework>",
            "<TargetFramework>net10.0</TargetFramework><PublishAot>true</PublishAot>");

        var failures = Failures(Doctor(dir, "--json").Stdout, "host.publish-aot");
        Assert.Equal(["Game.blazor", "Game.web", "Game.winforms"], failures.Keys.Order().ToArray());
        Assert.Contains("NETSDK1175", failures["Game.winforms"].GetProperty("detail").GetString());
        Assert.Contains("NETSDK1203", failures["Game.web"].GetProperty("detail").GetString());
        Assert.Equal("replace PublishAot with RunAOTCompilation", failures["Game.web"].GetProperty("remedy").GetString());
        Assert.Equal("remove PublishAot", failures["Game.blazor"].GetProperty("remedy").GetString());
    }

    [Fact]
    public void WebXrThreads_FailWhenEnabledAndAreRemovedByFix()
    {
        var dir = Scaffold("--webxr");
        const string csproj = "Game.webxr/Game.webxr.csproj";
        Edit(dir, csproj, "<GodotProjectDir>..</GodotProjectDir>",
            "<GodotProjectDir>..</GodotProjectDir><WasmEnableThreads>$(TwoDogWebThreads)</WasmEnableThreads>");
        Issue(Doctor(dir, "--json").Stdout, "host.webxr-threads", "warn", fixable: true);

        Edit(dir, csproj, "$(TwoDogWebThreads)</WasmEnableThreads>", "true</WasmEnableThreads>");
        Issue(Doctor(dir, "--json").Stdout, "host.webxr-threads", "fail", fixable: true);

        Doctor(dir, "--fix");
        Assert.DoesNotContain("WasmEnableThreads", File.ReadAllText(Path.Combine(dir, csproj)));
        Assert.Empty(Findings(Doctor(dir, "--json").Stdout, "host.webxr-threads"));
    }

    [Fact]
    public void SharedWebThreads_MoveIntoEachHostWithTheirCurrentValue()
    {
        var dir = Scaffold("--web", "--blazor");
        // As older scaffolds left it: one root setting both browser hosts read.
        Edit(dir, "Directory.Build.props", "</TwoDogQtBridgeVersion>", "</TwoDogQtBridgeVersion><TwoDogWebThreads>true</TwoDogWebThreads>");
        const string shared = "<WasmEnableThreads Condition=\"'$(WasmEnableThreads)' == ''\">$(TwoDogWebThreads)</WasmEnableThreads>";
        var client = Hosts.BlazorClientProject("Game.blazor");
        foreach (var csproj in new[] { "Game.web/Game.web.csproj", client })
            Edit(dir, csproj, "<WasmEnableThreads>false</WasmEnableThreads>", shared);
        Issue(Doctor(dir, "--json").Stdout, "host.web-threads-shared", "warn", fixable: true);

        Doctor(dir, "--fix");
        foreach (var csproj in new[] { "Game.web/Game.web.csproj", client })
            Assert.Contains("<WasmEnableThreads>true</WasmEnableThreads>", File.ReadAllText(Path.Combine(dir, csproj)));
        Assert.DoesNotContain("TwoDogWebThreads", File.ReadAllText(Path.Combine(dir, "Directory.Build.props")));
        Assert.Empty(Findings(Doctor(dir, "--json").Stdout, "host.web-threads-shared"));
    }

    [Fact]
    public void TargetFramework_FailsForAHostOlderThanTheGameAndFixAllRaisesIt()
    {
        var dir = Scaffold("--web");
        Edit(dir, "Game.csproj", "<TargetFramework>net10.0</TargetFramework>", "<TargetFramework>net11.0</TargetFramework>");
        var stdout = Doctor(dir, "--json").Stdout;
        Assert.Contains("NU1201", Issue(stdout, "host.target-framework", "fail", fixable: true).GetProperty("detail").GetString());
        // The template's root pin stays in the 10.0 band, which cannot build the game any more.
        Issue(stdout, "layout.root-global-json", "warn", fixable: false);

        Doctor(dir, "--fix-all");
        Assert.Equal(11, DotNet.OfFile(Path.Combine(dir, "Game.web", "Game.web.csproj")));
        Assert.Contains("\"11.0.100\"", File.ReadAllText(Path.Combine(dir, "Game.web", "global.json")));
        Assert.DoesNotContain(Findings(Doctor(dir, "--json").Stdout, "host.target-framework"),
            f => f.GetProperty("severity").GetString() == "fail");
    }

    [Fact]
    public void HostGlobalJson_WarnsWhenItsBandCannotBuildTheHostAndFixPinsIt()
    {
        var dir = Scaffold("--web");
        // A host newer than the game is fine; its own pin still has to reach it.
        Edit(dir, "Game.web/Game.web.csproj", "<TargetFramework>net10.0</TargetFramework>", "<TargetFramework>net11.0</TargetFramework>");
        var stdout = Doctor(dir, "--json").Stdout;
        Issue(stdout, "host.global-json-band", "warn", fixable: true);
        Assert.DoesNotContain(Findings(stdout, "host.target-framework"), f => f.GetProperty("severity").GetString() == "fail");

        Doctor(dir, "--fix");
        Assert.Contains("\"11.0.100\"", File.ReadAllText(Path.Combine(dir, "Game.web", "global.json")));
        Assert.Empty(Findings(Doctor(dir, "--json").Stdout, "host.global-json-band"));
    }

    [Fact]
    public void BlazorSdk_WarnsWhenAPinLetsSdk11BuildANet10BlazorHost()
    {
        var dir = Scaffold("--blazor");
        Assert.Empty(Findings(Doctor(dir, "--json").Stdout, "host.blazor-sdk"));

        Edit(dir, "global.json", "\"latestFeature\"", "\"latestMajor\"");
        var finding = Issue(Doctor(dir, "--json").Stdout, "host.blazor-sdk", "warn", fixable: false);
        Assert.StartsWith("global.json lets", finding.GetProperty("title").GetString());
        // The root pin also builds the game and other hosts, so the remedy retargets instead of lowering it.
        Assert.Equal("run 2dog update --dotnet 11 to retarget Game.blazor", finding.GetProperty("remedy").GetString());

        // Without root or host pins, the SDK resolver uses the nearest global.json above the project.
        File.Move(Path.Combine(dir, "global.json"), Path.Combine(dir, "..", "global.json"));
        File.Delete(Path.Combine(dir, "Game.blazor", "global.json"));
        finding = Issue(Doctor(dir, "--json").Stdout, "host.blazor-sdk", "warn", fixable: false);
        Assert.StartsWith("../global.json lets", finding.GetProperty("title").GetString());

        // A net11.0 Blazor host is fine under SDK 11.
        Edit(dir, "Game.blazor/Game.blazor.csproj", "<TargetFramework>net10.0</TargetFramework>", "<TargetFramework>net11.0</TargetFramework>");
        Edit(dir, Hosts.BlazorClientProject("Game.blazor"), "<TargetFramework>net10.0</TargetFramework>", "<TargetFramework>net11.0</TargetFramework>");
        Assert.Empty(Findings(Doctor(dir, "--json").Stdout, "host.blazor-sdk"));
    }

    // Hosts scaffolded before the precision split relied on these packages to bring 2dog.engine along.
    [Theory]
    [InlineData("xunit")]
    [InlineData("nunit")]
    [InlineData("repl")]
    [InlineData("avalonia")]
    public void EngineReference_FailsWhenMissingAndIsAddedByFix(string kind)
    {
        var dir = Scaffold($"--{kind}");
        var csproj = $"Game.{kind}/Game.{kind}.csproj";
        Edit(dir, csproj, "<PackageReference Include=\"2dog.engine\"", "<PackageReference Include=\"removed.engine\"");
        Issue(Doctor(dir, "--json").Stdout, "host.engine-reference", "fail", fixable: true);

        Doctor(dir, "--fix");
        Assert.Contains("<PackageReference Include=\"2dog.engine\" Version=\"$(TwoDogVersion)\" />", File.ReadAllText(Path.Combine(dir, csproj)));
        Assert.All(Findings(Doctor(dir, "--json").Stdout, "host.engine-reference"), f => Assert.Equal("pass", f.GetProperty("severity").GetString()));
    }

    [Fact]
    public void PublishSingleFile_FailsOnlyForTheRepl()
    {
        var dir = Scaffold("--generic", "--winforms", "--repl");
        foreach (var host in new[] { "Game.2dog", "Game.winforms" })
            Edit(dir, $"{host}/{host}.csproj", "<GodotProjectDir>..</GodotProjectDir>",
                "<GodotProjectDir>..</GodotProjectDir><PublishSingleFile>true</PublishSingleFile>");
        Edit(dir, "Game.repl/Game.repl.csproj", "<PublishSingleFile>false</PublishSingleFile>", "<PublishSingleFile>true</PublishSingleFile>");

        var failures = Failures(Doctor(dir, "--json").Stdout, "host.publish-singlefile");
        Assert.Equal(["Game.repl"], failures.Keys.ToArray());
    }

    /// <summary>The failing findings with that id, keyed by the host folder that starts their titles.</summary>
    private static Dictionary<string, JsonElement> Failures(string stdout, string id) =>
        Findings(stdout, id).Where(f => f.GetProperty("severity").GetString() == "fail")
            .ToDictionary(f => f.GetProperty("title").GetString()!.Split('/')[0]);

    [Fact]
    public void BlazorClientLiterals_CountForTheVersionChecks()
    {
        var dir = Scaffold("--blazor");
        Edit(dir, Hosts.BlazorClientProject("Game.blazor"), "Include=\"2dog.blazor\" Version=\"$(TwoDogVersion)\"", "Include=\"2dog.blazor\" Version=\"1.0.0\"");

        var run = Doctor(dir, "--json");
        Assert.Equal(ExitCodes.Findings, run.ExitCode);
        Assert.Contains("1 literal", Issue(run.Stdout, "ver.literal-versions", "warn", fixable: false).GetProperty("title").GetString());
        Assert.Contains("1.0.0", Issue(run.Stdout, "ver.twodog-consistent", "fail", fixable: false).GetProperty("title").GetString());
    }

    [Fact]
    public void MalformedPropsVersion_Fails()
    {
        var dir = Scaffold("--generic");
        Edit(dir, "Directory.Build.props", $"<TwoDogVersion>{ToolVersions.TwoDogVersion}</TwoDogVersion>", "<TwoDogVersion>garbage</TwoDogVersion>");

        var run = Doctor(dir, "--json");
        Assert.Equal(ExitCodes.Findings, run.ExitCode);
        Assert.Contains("TwoDogVersion='garbage'", Issue(run.Stdout, "ver.props-invalid", "fail", fixable: false).GetProperty("title").GetString());
    }

    [Fact]
    public void CustomPropsVersions_WarnAndSurviveDoctorFix()
    {
        var dir = Scaffold("--generic");
        Edit(dir, "Directory.Build.props", $"<TwoDogVersion>{ToolVersions.TwoDogVersion}</TwoDogVersion>",
            "<TwoDogVersion>4.7.2.139-sora</TwoDogVersion>");
        Edit(dir, "Directory.Build.props", $"<TwoDogNativesVersion>{ToolVersions.NativesVersion}</TwoDogNativesVersion>",
            "<TwoDogNativesVersion>4.7.2.55-sora</TwoDogNativesVersion>");
        var before = File.ReadAllText(Path.Combine(dir, "Directory.Build.props"));

        var run = Doctor(dir, "--json", "--fix");

        Issue(run.Stdout, "ver.custom-versions", "warn", fixable: false);
        Assert.Empty(Findings(run.Stdout, "ver.crashed"));
        Assert.Empty(Findings(run.Stdout, "ver.props-invalid"));
        Assert.Empty(Findings(run.Stdout, "ver.twodog-outdated"));
        Assert.Equal(before, File.ReadAllText(Path.Combine(dir, "Directory.Build.props")));
    }

    [Fact]
    public void MalformedCompanionVersion_Fails()
    {
        var dir = Scaffold("--generic");
        Edit(dir, "Directory.Build.props", $"<TwoDogAvaloniaVersion>{ToolVersions.AvaloniaVersion}</TwoDogAvaloniaVersion>",
            "<TwoDogAvaloniaVersion>latest</TwoDogAvaloniaVersion>");

        var issue = Issue(Doctor(dir, "--json").Stdout, "ver.props-invalid", "fail", fixable: false);
        Assert.Contains("TwoDogAvaloniaVersion='latest'", issue.GetProperty("title").GetString());
    }

    [Fact]
    public void MalformedBlazorClient_IsALoadProblem()
    {
        var dir = Scaffold("--blazor");
        File.WriteAllText(Path.Combine(dir, Hosts.BlazorClientProject("Game.blazor")), "<Project>\n  <PropertyGroup>\n</Project>\n");

        var issue = Issue(Doctor(dir, "--json").Stdout, "layout.load-problems", "fail", fixable: false);
        Assert.Contains("Game.blazor.Client.csproj is not valid XML", issue.GetProperty("title").GetString());
    }

    [Theory]
    [InlineData("--web", "Game.web/Game.web.csproj", "2dog.browser-wasm")]
    [InlineData("--android", "Game.android/Game.android.csproj", "2dog.android")]
    [InlineData("--ios", "Game.ios/Game.ios.csproj", "2dog.ios-arm64")]
    public void UnpinnedNativesProperty_Warns(string host, string csproj, string package)
    {
        var dir = Scaffold(host);
        Edit(dir, csproj, "Version=\"[$(TwoDogNativesVersion)]\"", "Version=\"$(TwoDogNativesVersion)\"");

        var title = Issue(Doctor(dir, "--json").Stdout, "ver.natives", "warn", fixable: false).GetProperty("title").GetString();
        Assert.Equal($"{package} is not exact-pinned ([version] or [$(TwoDogNativesVersion)])", title);
    }

    [Fact]
    public void AndroidPreset_FollowsHowTheHostGetsItsPck()
    {
        var dir = Scaffold("--android");
        Edit(dir, "export_presets.cfg", "name=\"Android\"", "name=\"Phone\"");
        const string csproj = "Game.android/Game.android.csproj", anchor = "<TwoDogAndroidGameAssembly>";
        bool HasIssue() => Findings(Doctor(dir, "--json").Stdout, "preset.android")
            .Any(f => f.GetProperty("severity").GetString() is "warn" or "fail");

        // The host's own preset name is the one the build exports through.
        Edit(dir, csproj, anchor, "<TwoDogAndroidExportPreset>Phone</TwoDogAndroidExportPreset>" + anchor);
        Assert.False(HasIssue());

        // A custom name cannot be appended from the template.
        Edit(dir, csproj, ">Phone<", ">Tablet<");
        var missing = Issue(Doctor(dir, "--json").Stdout, "preset.android", "fail", fixable: false);
        Assert.Equal("'Tablet' export preset missing", missing.GetProperty("title").GetString());

        // A pre-exported pck needs no preset at all.
        Edit(dir, csproj, anchor, "<TwoDogAndroidPack>game.pck</TwoDogAndroidPack>" + anchor);
        Assert.False(HasIssue());
    }

    [Fact]
    public void IosPreset_FollowsHowTheHostGetsItsPck()
    {
        var dir = Scaffold("--ios");
        Assert.All(Findings(Doctor(dir, "--json").Stdout, "preset.ios"), f => Assert.Equal("pass", f.GetProperty("severity").GetString()));
        Edit(dir, "export_presets.cfg", "name=\"iOS\"", "name=\"Phone\"");
        const string csproj = "Game.ios/Game.ios.csproj", anchor = "<TwoDogIosGameAssembly>";
        bool HasIssue() => Findings(Doctor(dir, "--json").Stdout, "preset.ios")
            .Any(f => f.GetProperty("severity").GetString() is "warn" or "fail");

        // The template preset can be appended back by the fix.
        var missing = Issue(Doctor(dir, "--json").Stdout, "preset.ios", "fail", fixable: true);
        Assert.Equal("'iOS' export preset missing", missing.GetProperty("title").GetString());
        Assert.Equal(0, Doctor(dir, "--fix").ExitCode);
        Assert.False(HasIssue());

        // The host's own preset name is the one the build exports through; a custom name cannot be appended.
        Edit(dir, csproj, anchor, "<TwoDogIosExportPreset>Tablet</TwoDogIosExportPreset>" + anchor);
        Issue(Doctor(dir, "--json").Stdout, "preset.ios", "fail", fixable: false);

        // A pre-exported pck needs no preset at all.
        Edit(dir, csproj, anchor, "<TwoDogIosPack>game.pck</TwoDogIosPack>" + anchor);
        Assert.False(HasIssue());
    }

    [Fact]
    public void IosHost_ReportsTheMacRequirementOffAMac()
    {
        var dir = Scaffold("--ios");
        var finding = Assert.Single(Findings(Doctor(dir, "--json").Stdout, "env.xcode"));
        Assert.Equal("info", finding.GetProperty("severity").GetString());
        Assert.Contains("need a Mac with Xcode", finding.GetProperty("title").GetString());
        Assert.True(SolutionOps.IsExcludedFromSolutionBuild(Path.Combine(dir, "Game.slnx"), "Game.ios/Game.ios.csproj"));
    }

    [Fact]
    public void AnalyzersSetToFalse_Warns()
    {
        var dir = Scaffold("--generic");
        Edit(dir, "Game.2dog/Game.2dog.csproj", "<TwoDogRemoveDuplicateGodotAnalyzers>true</TwoDogRemoveDuplicateGodotAnalyzers>",
            "<TwoDogRemoveDuplicateGodotAnalyzers>false</TwoDogRemoveDuplicateGodotAnalyzers>");

        var issue = Issue(Doctor(dir, "--json").Stdout, "host.duplicate-analyzers", "warn", fixable: false);
        Assert.Contains("'false'", issue.GetProperty("title").GetString());
    }

    [Fact]
    public void AnalyzersFalseForOneConfiguration_Warns()
    {
        var dir = Scaffold("--generic");
        Edit(dir, "Game.2dog/Game.2dog.csproj", "<TwoDogRemoveDuplicateGodotAnalyzers>true</TwoDogRemoveDuplicateGodotAnalyzers>",
            "<TwoDogRemoveDuplicateGodotAnalyzers>true</TwoDogRemoveDuplicateGodotAnalyzers>\n" +
            "    <TwoDogRemoveDuplicateGodotAnalyzers Condition=\"'$(Configuration)' == 'Release'\">false</TwoDogRemoveDuplicateGodotAnalyzers>");

        var issue = Issue(Doctor(dir, "--json").Stdout, "host.duplicate-analyzers", "warn", fixable: false);
        Assert.Contains("'false'", issue.GetProperty("title").GetString());
    }

    [Fact]
    public void NoTrimmerRoots_Warns()
    {
        var dir = Scaffold("--web");
        Edit(dir, "Game.web/Game.web.csproj", "<TrimmerRootAssembly Include=\"Game\"/>", "");
        Edit(dir, "Game.web/Game.web.csproj", "<TrimmerRootAssembly Include=\"$(TargetName)\"/>", "");

        var issue = Issue(Doctor(dir, "--json").Stdout, "host.trimmer-root", "warn", fixable: false);
        Assert.Contains("no TrimmerRootAssembly", issue.GetProperty("title").GetString());
    }

    [Fact]
    public void AssemblyNameWithoutAnyCsproj_Fails()
    {
        var dir = Path.Combine(_tmp.Dir, "ghost");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "project.godot"), "[application]\nconfig/name=\"Ghost\"\n\n[dotnet]\nproject/assembly_name=\"Ghost\"\n");

        var run = Doctor(dir, "--json");
        Assert.Equal(ExitCodes.Findings, run.ExitCode);
        Assert.Contains("no csproj at the root", Issue(run.Stdout, "layout.assembly-name", "fail", fixable: false).GetProperty("title").GetString());
    }

    [Fact]
    public void TargetsWithoutTheDeepCleanTarget_Warns()
    {
        var dir = Scaffold("--generic");
        File.WriteAllText(Path.Combine(dir, "Directory.Build.targets"), "<Project>\n</Project>\n");

        var issue = Issue(Doctor(dir, "--json").Stdout, "layout.root-build-targets", "warn", fixable: false);
        Assert.Contains("TwoDogDeepClean", issue.GetProperty("title").GetString());
    }

    [Fact]
    public void TargetsOnlyMentioningTheDeepCleanTarget_Warns()
    {
        var dir = Scaffold("--generic");
        File.WriteAllText(Path.Combine(dir, "Directory.Build.targets"), "<Project>\n  <!-- TwoDogDeepClean lives elsewhere -->\n</Project>\n");

        Issue(Doctor(dir, "--json").Stdout, "layout.root-build-targets", "warn", fixable: false);
    }

    [Fact]
    public void RootTargets_HideAParentsDeepClean_UnlessTheyImportIt()
    {
        var dir = Scaffold("--generic");
        File.WriteAllText(Path.Combine(_tmp.Dir, "Directory.Build.targets"), TemplateAssets.RootBuildTargets());
        var targets = Path.Combine(dir, "Directory.Build.targets");

        File.WriteAllText(targets, "<Project>\n</Project>\n");
        Issue(Doctor(dir, "--json").Stdout, "layout.root-build-targets", "warn", fixable: false);

        // An unrelated file of the same name is not the parent; neither is a malformed file a definition.
        File.WriteAllText(targets, "<Project>\n  <Import Project=\"tools/Directory.Build.targets\" />\n</Project>\n");
        Issue(Doctor(dir, "--json").Stdout, "layout.root-build-targets", "warn", fixable: false);
        File.WriteAllText(targets, "<Project>\n  <Target Name=\"TwoDogDeepClean\">\n</Project>\n");
        Issue(Doctor(dir, "--json").Stdout, "layout.root-build-targets", "warn", fixable: false);

        // A property cycle cannot be evaluated: it is not the import, and it must not hang the check.
        File.WriteAllText(targets, "<Project>\n  <PropertyGroup>\n    <_A>$(_B)</_A>\n    <_B>$(_A)Directory.Build.targets</_B>\n  </PropertyGroup>\n"
            + "  <Import Project=\"$(_A)\" />\n</Project>\n");
        Issue(Doctor(dir, "--json").Stdout, "layout.root-build-targets", "warn", fixable: false);

        // The template's own chaining style: the lookup carried by a property, a literal parent path, nested properties.
        foreach (var chained in new[]
                 {
                     "<Project>\n  <Import Project=\"$([MSBuild]::GetPathOfFileAbove('Directory.Build.targets', '$(MSBuildThisFileDirectory)../'))\" />\n</Project>\n",
                     "<Project>\n  <PropertyGroup>\n    <_Parent>$([MSBuild]::GetPathOfFileAbove('Directory.Build.targets', '$(MSBuildThisFileDirectory)../'))</_Parent>\n  </PropertyGroup>\n"
                     + "  <Import Project=\"$(_Parent)\" Condition=\"'$(_Parent)' != ''\" />\n</Project>\n",
                     "<Project>\n  <Import Project=\"$(MSBuildThisFileDirectory)../Directory.Build.targets\" />\n</Project>\n",
                     "<Project>\n  <PropertyGroup>\n    <_Root>$(MSBuildThisFileDirectory)../</_Root>\n    <_Parent>$(_Root)Directory.Build.targets</_Parent>\n  </PropertyGroup>\n"
                     + "  <Import Project=\"$(_Parent)\" />\n</Project>\n",
                 })
        {
            File.WriteAllText(targets, chained);
            var findings = Findings(Doctor(dir, "--json").Stdout, "layout.root-build-targets");
            Assert.NotEmpty(findings);
            Assert.All(findings, f => Assert.Equal("pass", f.GetProperty("severity").GetString()));
        }
    }

    [Fact]
    public void OldGlobalJsonPin_Warns()
    {
        var dir = Scaffold("--web");
        File.WriteAllText(Path.Combine(dir, "global.json"), "{ \"sdk\": { \"version\": \"8.0.100\", \"rollForward\": \"latestFeature\" } }");

        var issue = Issue(Doctor(dir, "--json").Stdout, "layout.root-global-json", "warn", fixable: false);
        Assert.Contains("8.0.100", issue.GetProperty("title").GetString());

        File.WriteAllText(Path.Combine(dir, "global.json"), "{ \"sdk\": { \"version\": \"8.0.100\", \"rollForward\": \"latestMajor\" } }");
        Assert.All(Findings(Doctor(dir, "--json").Stdout, "layout.root-global-json"), f => Assert.Equal("pass", f.GetProperty("severity").GetString()));
    }

    [Fact]
    public void TestRunner_FlagsVsTestHostsAndGlobalJsonWithoutMtp()
    {
        var dir = Scaffold("--xunit", "--nunit", "--gdunit");
        Assert.All(Findings(Doctor(dir, "--json").Stdout, "layout.test-runner"), f => Assert.Equal("pass", f.GetProperty("severity").GetString()));

        Edit(dir, "Game.xunit/Game.xunit.csproj", "<UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>", "");
        var vstest = Issue(Doctor(dir, "--json").Stdout, "layout.test-runner", "warn", fixable: false);
        Assert.Contains("Game.xunit", vstest.GetProperty("title").GetString());

        Edit(dir, "Game.xunit/Game.xunit.csproj", "<OutputType>Exe</OutputType>",
            "<OutputType>Exe</OutputType><UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>");
        File.WriteAllText(Path.Combine(dir, "global.json"), "{ \"sdk\": { \"version\": \"10.0.100\", \"rollForward\": \"latestFeature\" } }");
        Issue(Doctor(dir, "--json").Stdout, "layout.test-runner", "warn", fixable: false);

        File.Delete(Path.Combine(dir, "global.json"));
        Issue(Doctor(dir, "--json").Stdout, "layout.test-runner", "warn", fixable: true);
        Doctor(dir, "--fix");
        Assert.True(DotnetInfo.SelectsTestingPlatform(File.ReadAllText(Path.Combine(dir, "global.json"))));
    }

    [Fact]
    public void FixAll_AddsProjectsAndBacksUpBeforeMigratingSln()
    {
        var dir = Scaffold("--generic");
        File.Delete(Path.Combine(dir, "Game.slnx"));
        const string guid = "{11111111-1111-1111-1111-111111111111}";
        File.WriteAllText(Path.Combine(dir, "Game.sln"),
            "Microsoft Visual Studio Solution File, Format Version 12.00\n# Visual Studio Version 17\n" +
            $"Project(\"{{9A19103F-16F7-4668-BE54-9A1E7A4F7556}}\") = \"Game\", \"Game.csproj\", \"{guid}\"\nEndProject\n" +
            "Global\n\tGlobalSection(SolutionConfigurationPlatforms) = preSolution\n\t\tDebug|Any CPU = Debug|Any CPU\n" +
            "\t\tRelease|Any CPU = Release|Any CPU\n\tEndGlobalSection\n\tGlobalSection(ProjectConfigurationPlatforms) = postSolution\n" +
            $"\t\t{guid}.Debug|Any CPU.ActiveCfg = Debug|Any CPU\n\t\t{guid}.Debug|Any CPU.Build.0 = Debug|Any CPU\n" +
            $"\t\t{guid}.Release|Any CPU.ActiveCfg = Release|Any CPU\n\t\t{guid}.Release|Any CPU.Build.0 = Release|Any CPU\n" +
            "\tEndGlobalSection\nEndGlobal\n");

        var before = Doctor(dir, "--json");
        Assert.Equal("announced", Assert.Single(Findings(before.Stdout, "sln.legacy-format")).GetProperty("fix").GetProperty("class").GetString());
        Issue(before.Stdout, "sln.contains-hosts", "warn", fixable: true);

        var all = Doctor(dir, "--fix-all");
        Assert.Equal(0, all.ExitCode);
        Assert.DoesNotContain("fix failed", all.Stderr);
        Assert.False(File.Exists(Path.Combine(dir, "Game.sln")));
        Assert.True(SolutionOps.ContainsProject(Path.Combine(dir, "Game.sln.old"), "Game.csproj"));
        Assert.True(SolutionOps.ContainsProject(Path.Combine(dir, "Game.sln.old"), "Game.2dog.csproj"));
        Assert.Contains("Game.2dog.csproj", File.ReadAllText(Path.Combine(dir, "Game.slnx")));
    }
}
