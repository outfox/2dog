using System.Text.Json;
using System.Xml.Linq;
using twodog.cli;
using twodog.pck;

namespace twodog.tests.ToolTests;

[Trait("Precision", "Independent")]
public class ConfigureTests
{
    private static string Create(TempProjectDir temp)
    {
        var path = Path.Combine(temp.Dir, "Game");
        var result = CliConsole.Run("new", "Game", path, "--generic", "--web", "--no-restore", "--yes");
        Assert.True(result.ExitCode == 0, result.Stderr);
        return path;
    }

    [Fact]
    public void ConfigureIsScopedIdempotentAndReversible()
    {
        using var temp = new TempProjectDir();
        var game = Create(temp);
        var host = Path.Combine(game, "Game.2dog");
        var path = Path.Combine(host, "Game.2dog.csproj");
        var library = Path.Combine(host, ".2dog-scripts", "Game.2dog.Scripts.csproj");
        var web = Path.Combine(game, "Game.web", "Game.web.csproj");
        var original = File.ReadAllText(path);
        var untouched = File.ReadAllText(web);
        string[] command = ["configure", host, "--gdscript", "il", "--fallback", "false", "--variant", "release"];
        var preview = CliConsole.Run([.. command, "--dry-run", "--json"]);
        Assert.Equal(0, preview.ExitCode);
        Assert.True(JsonDocument.Parse(preview.Stdout).RootElement.GetProperty("dryRun").GetBoolean());
        Assert.False(File.Exists(library));
        Assert.Equal(original, File.ReadAllText(path));
        var apply = CliConsole.Run([.. command, "--json"]);
        Assert.Equal(0, apply.ExitCode);
        using var applied = JsonDocument.Parse(apply.Stdout);
        Assert.False(applied.RootElement.TryGetProperty("settings", out _));
        Assert.All(applied.RootElement.GetProperty("actions").EnumerateArray(),
            action => Assert.Equal("applied", action.GetProperty("status").GetString()));
        var configured = File.ReadAllText(path);
        var scripts = File.ReadAllText(library);
        Assert.Contains("<TwoDogCompileGDScript>true", scripts);
        Assert.Contains("<TwoDogCompileGDScriptStrict>true", scripts);
        Assert.DoesNotContain("TwoDogGDScriptJIT", configured);
        Assert.Equal(0, CliConsole.Run(command).ExitCode);
        Assert.Equal(configured, File.ReadAllText(path));
        Assert.Equal(scripts, File.ReadAllText(library));
        using var report = JsonDocument.Parse(CliConsole.Run("configure", path, "--show", "--json").Stdout);
        var settings = report.RootElement.GetProperty("settings");
        Assert.Contains(report.RootElement.GetProperty("overrides").EnumerateArray(), p => p.GetString() == "gdscript");
        Assert.Equal("il", settings.GetProperty("gdscript").GetString());
        Assert.Equal("false", settings.GetProperty("fallback").GetString());
        Assert.Equal(0, CliConsole.Run("configure", path, "--gdscript", "contracts").ExitCode);
        Assert.Contains("<TwoDogCompileGDScript>false", File.ReadAllText(library));
        using var contracts = JsonDocument.Parse(CliConsole.Run("configure", path, "--show", "--json").Stdout);
        Assert.False(contracts.RootElement.GetProperty("settings").TryGetProperty("fallback", out _));
        Assert.DoesNotContain(contracts.RootElement.GetProperty("overrides").EnumerateArray(), p => p.GetString() == "fallback");
        Assert.Equal(0, CliConsole.Run("configure", path, "--reset").ExitCode);
        Assert.Equal(MsBuildXml.Serialize(XDocument.Parse(original, LoadOptions.PreserveWhitespace)), File.ReadAllText(path));
        Assert.Equal(untouched, File.ReadAllText(web));
    }

    [Fact]
    public void ShowListsHostsAndTheirSupportedSwitchesWithoutWriting()
    {
        using var temp = new TempProjectDir();
        var game = Create(temp);
        var root = CliConsole.Run("configure", "--show", game);
        var prefix = game.Replace(Path.DirectorySeparatorChar, '/');
        Assert.Contains($"dnx 2dog configure {ProcessRunner.Quote(prefix + "/Game.2dog")}", root.Stdout);
        Assert.Contains($"dnx 2dog configure {ProcessRunner.Quote(prefix + "/Game.web")}", root.Stdout);
        var host = Path.Combine(game, "Game.web");
        var web = CliConsole.Run("configure", "--show", "--", host);
        Assert.Contains("--gdscript", web.Stdout);
        Assert.Contains("--wasm-aot", web.Stdout);
        Assert.DoesNotContain("--fallback", web.Stdout);
        Assert.DoesNotContain("--native-aot", web.Stdout);
        Assert.False(Directory.Exists(Path.Combine(host, ".2dog-scripts")));
        using var json = JsonDocument.Parse(CliConsole.Run("configure", game, "--show", "--json").Stdout);
        Assert.Equal(2, json.RootElement.GetProperty("hosts").GetArrayLength());
    }

    [Fact]
    public void ConfigureRetargetsTheWholeGameWithoutUpgradingPackages()
    {
        using var temp = new TempProjectDir();
        var game = Create(temp);
        var host = Path.Combine(game, "Game.2dog");
        var library = Path.Combine(host, ".2dog-scripts", "Game.2dog.Scripts.csproj");
        var props = Path.Combine(game, "Directory.Build.props");
        File.WriteAllText(props, PropsPatcher.SetValues(props, [("TwoDogVersion", "4.8.0.123")])!);
        Assert.Equal(0, CliConsole.Run("configure", host, "--gdscript", "il").ExitCode);
        Assert.NotEqual(0, CliConsole.Run("configure", host, "--dotnet", "11").ExitCode);
        Assert.NotEqual(0, CliConsole.Run("configure", game, "--dotnet", "12").ExitCode);
        var preview = CliConsole.Run("configure", game, "--dotnet", "11", "--dry-run");
        Assert.Contains("retarget global.json", preview.Stdout);
        Assert.Equal(10, DotNet.OfFile(library));
        foreach (var major in new[] { 11, 10 })
        {
            var change = CliConsole.Run("configure", game, "--dotnet", major.ToString(), "--double-precision", "true");
            Assert.Equal(0, change.ExitCode);
            var model = ProjectModel.Load(game);
            Assert.Equal(major, model.DotNetMajor);
            Assert.All(model.HostCsprojs, file => Assert.Equal(major, DotNet.OfFile(file)));
            Assert.Equal(major, DotNet.OfFile(library));
            Assert.Contains($"{major}.0.100", model.RootGlobalJsonText);
            Assert.Contains($"{major}.0.100", File.ReadAllText(Path.Combine(game, "Game.web", "global.json")));
            Assert.Equal("4.8.0.123", model.PropsValues["TwoDogVersion"]);
            Assert.Equal(DotNet.AspNetCoreVersion(major), model.PropsValues["TwoDogAspNetCoreVersion"]);
            Assert.True(BuildSettings.IsDouble(game));
            using var report = JsonDocument.Parse(CliConsole.Run("configure", game, "--show", "--json").Stdout);
            Assert.Equal(major.ToString(), report.RootElement.GetProperty("settings").GetProperty("dotnet").GetString());
        }

        const string custom = """{"sdk":{"version":"10.0.100","rollForward":"latestFeature"}}""";
        var rootPin = Path.Combine(game, "global.json");
        var webPin = Path.Combine(game, "Game.web", "global.json");
        File.WriteAllText(rootPin, custom);
        File.WriteAllText(webPin, custom);
        var run = CliConsole.Run("configure", game, "--dotnet", "11");
        Assert.Contains("cannot build net11.0", run.Stderr);
        Assert.Equal(custom, File.ReadAllText(rootPin));
        Assert.Equal(custom, File.ReadAllText(webPin));
    }

    [Fact]
    public void ShaderDriverSelectionsRoundTripThroughTheHost()
    {
        using var temp = new TempProjectDir();
        var host = Path.Combine(Create(temp), "Game.2dog");
        const string selection = "forward_plus:vulkan+d3d12+metal,mobile:webgpu";
        var result = CliConsole.Run("configure", host, "--bake-shaders", selection);
        Assert.True(result.ExitCode == 0, result.Stderr);
        var desktop = XDocument.Load(Path.Combine(host, "Game.2dog.csproj"));
        Assert.Equal(selection.Replace(',', ';'), desktop.Descendants("TwoDogBakeShaders").Single().Value);
        using var show = JsonDocument.Parse(CliConsole.Run("configure", host, "--show", "--json").Stdout);
        Assert.Equal(selection, show.RootElement.GetProperty("settings").GetProperty("bake-shaders").GetString());
        foreach (var invalid in new[] { "mobile:", "forward_plus:dx11", "mobile:vulkan+", "gl_compatibility:metal", "none,mobile" })
            Assert.NotEqual(0, CliConsole.Run("configure", host, "--bake-shaders", invalid).ExitCode);
    }

    [Theory]
    [InlineData("Windows Desktop", "forward_plus:vulkan,forward_plus:d3d12,mobile:webgpu")]
    [InlineData("Linux", "forward_plus:vulkan,mobile:webgpu")]
    [InlineData("Linux/X11", "forward_plus:vulkan,mobile:webgpu")]
    [InlineData("macOS", "forward_plus:vulkan,mobile:metal,mobile:webgpu")]
    [InlineData("Android", "forward_plus:vulkan")]
    [InlineData("iOS", "mobile:metal")]
    [InlineData("visionOS", "mobile:metal")]
    [InlineData("Web", "mobile:webgpu")]
    public void ShaderBakesFollowTheNamedPresetsPlatform(string platform, string expected)
    {
        var config = $"""
            [preset.0]
            name="Other"
            platform="Android"
            [preset.0.options]
            name="Shipping \"HD\" (A\\B)"
            [preset.1]
            platform="{platform}"
            name="Shipping \"HD\" (A\\B)"
            """;
        var target = ShaderBake.PresetPlatform(config, "Shipping \"HD\" (A\\B)");
        var bakes = ShaderBake.Parse("forward_plus:vulkan+d3d12; mobile:metal+webgpu;mobile:metal")!;
        Assert.Equal(expected, string.Join(",", bakes.Where(b => b.Supports(target)).Select(b => $"{b.Method}:{b.Driver}")));
    }

    [Fact]
    public void HostSettingsRespectConfigurationDependenciesAndPlatform()
    {
        using var temp = new TempProjectDir();
        var game = Create(temp);
        var host = Path.Combine(game, "Game.2dog");
        var web = Path.Combine(game, "Game.web");
        var preview = CliConsole.Run("configure", host, "--trim", "--dry-run", "--plain");
        Assert.Contains("Proposed", preview.Stdout);
        Assert.Contains("-> true", preview.Stdout);
        Assert.DoesNotContain('\u001b', preview.Stdout);
        Assert.NotEqual(0, CliConsole.Run("configure", host, "-c", "Debug", "--trim").ExitCode);
        Assert.NotEqual(0, CliConsole.Run("configure", host, "--auto-import", "false", "--require-import").ExitCode);
        Assert.NotEqual(0, CliConsole.Run("configure", host, "--ready-to-run", "--native-aot").ExitCode);
        Assert.NotEqual(0, CliConsole.Run("configure", host, "--web-level", "fastest").ExitCode);
        Assert.NotEqual(0, CliConsole.Run("configure", web, "--export-preset", "Windows Desktop").ExitCode);
        Assert.NotEqual(0, CliConsole.Run("configure", web, "--web-formats", "br", "--web-keep-originals", "false").ExitCode);
        Assert.NotEqual(0, CliConsole.Run("configure", web, "--web-precompress", "false", "--web-level", "fastest").ExitCode);
        Assert.Equal(0, CliConsole.Run("configure", host, "--self-contained", "--trim", "--ready-to-run",
            "--require-import", "--gdscript", "il", "--export-preset", "Windows Desktop", "--bake-shaders", "forward_plus,mobile").ExitCode);
        var desktop = XDocument.Load(Path.Combine(host, "Game.2dog.csproj"));
        Assert.Equal("Windows Desktop", desktop.Descendants("TwoDogDesktopExportPreset").Single().Value);
        Assert.Equal("forward_plus;mobile", desktop.Descendants("TwoDogBakeShaders").Single().Value);
        Assert.Equal("true", desktop.Descendants("PublishReadyToRun").Single().Value);
        using var editor = JsonDocument.Parse(CliConsole.Run("configure", host, "--show", "-c", "Editor", "--json").Stdout);
        Assert.Equal("contracts", editor.RootElement.GetProperty("settings").GetProperty("gdscript").GetString());
        Assert.Equal(0, CliConsole.Run("configure", web, "--web-formats", "gz", "--web-level", "fastest",
            "--web-heap", "512MB", "--web-size-manifest", "false", "--web-keep-originals", "false").ExitCode);
        using var debug = JsonDocument.Parse(CliConsole.Run("configure", web, "--show", "-c", "Debug", "--json").Stdout);
        var values = debug.RootElement.GetProperty("settings");
        Assert.Equal("debug", values.GetProperty("variant").GetString());
        Assert.Equal("true", values.GetProperty("web-symbols").GetString());
        Assert.Equal("false", values.GetProperty("web-strip-maps").GetString());
        Assert.Equal("gz", values.GetProperty("web-formats").GetString());
        Assert.Equal("false", values.GetProperty("web-keep-originals").GetString());
        Assert.Contains("<WasmInitialHeapSize>512MB", File.ReadAllText(Path.Combine(web, "Game.web.csproj")));
    }

    [Fact]
    public void ScriptsUseTheHostsImportSettingsAcrossDetachAndReset()
    {
        using var temp = new TempProjectDir();
        var host = Path.Combine(Create(temp), "Game.2dog");
        var library = Path.Combine(host, ".2dog-scripts", "Game.2dog.Scripts.csproj");
        Assert.Equal(0, CliConsole.Run("configure", host, "--require-import").ExitCode);
        Assert.Equal(0, CliConsole.Run("configure", host, "--gdscript", "il", "--export-compiled", "false").ExitCode);
        Assert.Contains("<TwoDogRequireImport>true", File.ReadAllText(library));
        Assert.Contains("<TwoDogExportCompiledScripts>false", File.ReadAllText(Path.Combine(host, "Game.2dog.csproj")));
        Assert.Equal(0, CliConsole.Run("configure", host, "--auto-import", "false").ExitCode);
        Assert.Contains("<TwoDogAutoImport>false", File.ReadAllText(library));
        Assert.Equal(0, CliConsole.Run("configure", host, "--reset").ExitCode);
        Assert.Equal(0, CliConsole.Run("configure", host, "--gdscript", "il").ExitCode);
        Assert.DoesNotContain("TwoDogAutoImport", File.ReadAllText(library));
        Assert.DoesNotContain("TwoDogRequireImport", File.ReadAllText(library));
    }

    [Fact]
    public void PlatformSwitchesMapToTheirOwnHostTargets()
    {
        using var temp = new TempProjectDir();
        var game = Path.Combine(temp.Dir, "Game");
        var create = CliConsole.Run("new", "Game", game, "--android", "--ios", "--webxr", "--xunit", "--no-restore", "--yes");
        Assert.True(create.ExitCode == 0, create.Stderr);
        var model = ProjectModel.Load(game);
        foreach (var (kind, flag, property) in new[]
        {
            (HostKind.Android, "--gdextensions", "TwoDogAndroidGdExtensions"),
            (HostKind.Android, "--android-signing", "TwoDogAndroidSigning"),
            (HostKind.Ios, "--gdextensions", "TwoDogIosGdExtensions"),
            (HostKind.WebXr, "--gdextensions", "TwoDogWebSideModuleExports"),
            (HostKind.Tests, "--test-thread", "TwoDogGodotTestThread"),
            (HostKind.Tests, "--fail-on-errors", "TwoDogFailOnGodotErrors"),
        })
        {
            var host = model.Hosts.Single(h => h.Kind == kind);
            Assert.Equal(0, CliConsole.Run("configure", host.CsprojPath, flag, "false").ExitCode);
            Assert.Equal("false", XDocument.Load(host.CsprojPath).Descendants(property).Single().Value);
        }
        var xr = model.Hosts.Single(h => h.Kind == HostKind.WebXr);
        Assert.NotEqual(0, CliConsole.Run("configure", xr.CsprojPath, "--web-threads").ExitCode);
        Assert.NotEqual(0, CliConsole.Run("configure", xr.CsprojPath, "--android-signing").ExitCode);
    }

    [Fact]
    public void ChangedValuesStayLegibleWithoutColour()
    {
        var row = ConfigureView.Row("gdscript", "native", "il", false);
        Assert.Contains("[bold yellow]", row);
        Assert.Contains("[bold cyan]", row);
        var plain = Spectre.Console.Markup.Remove(row);
        Assert.StartsWith("* GDScript", plain);
        Assert.Contains("IL", plain);
        Assert.Contains("was native", plain);
        Assert.Contains("override", Spectre.Console.Markup.Remove(ConfigureView.Row("gdscript", "il", null, true)));
    }

    [Fact]
    public void RetargetingFollowsTheHostEvenAfterReattaching()
    {
        using var temp = new TempProjectDir();
        var game = Create(temp);
        var host = Path.Combine(game, "Game.2dog");
        var library = Path.Combine(host, ".2dog-scripts", "Game.2dog.Scripts.csproj");
        Assert.Equal(0, CliConsole.Run("configure", host, "--gdscript", "il").ExitCode);
        Assert.Equal(0, CliConsole.Run("update", game, "--dotnet", "11", "--no-restore", "--allow-dirty").ExitCode);
        Assert.Contains("net11.0", File.ReadAllText(library));
        Assert.Equal(0, CliConsole.Run("configure", host, "--reset").ExitCode);
        Assert.Equal(0, CliConsole.Run("update", game, "--dotnet", "10", "--no-restore", "--allow-dirty").ExitCode);
        Assert.Contains("net11.0", File.ReadAllText(library));
        Assert.Equal(0, CliConsole.Run("configure", host, "--gdscript", "contracts").ExitCode);
        Assert.Contains("net10.0", File.ReadAllText(library));
    }

    [Fact]
    public void BlazorScriptsStayOnTheClient()
    {
        using var temp = new TempProjectDir();
        var game = Path.Combine(temp.Dir, "Game");
        Assert.Equal(0, CliConsole.Run("new", "Game", game, "--blazor", "--no-restore", "--yes").ExitCode);
        var host = Path.Combine(game, "Game.blazor");
        var server = Path.Combine(host, "Game.blazor.csproj");
        var original = File.ReadAllText(server);
        Assert.Equal(0, CliConsole.Run("configure", host, "--gdscript", "il").ExitCode);
        var client = Path.Combine(game, Hosts.BlazorClientProject("Game.blazor"));
        var reference = XDocument.Load(client).Descendants("ProjectReference")
            .Single(e => e.Attribute("Include")!.Value.Contains(".2dog-scripts/"));
        Assert.Equal("all", (string?)reference.Attribute("PrivateAssets"));
        Assert.Equal(original, File.ReadAllText(server));
        Assert.Equal(0, CliConsole.Run("configure", client, "--reset").ExitCode);
        Assert.DoesNotContain(".2dog-scripts/", File.ReadAllText(client));
    }

    [Fact]
    public void ConfiguringScriptsDoesNotOverwriteAnExistingLibrary()
    {
        using var temp = new TempProjectDir();
        var game = Create(temp);
        var host = Path.Combine(game, "Game.2dog");
        var scripts = Directory.CreateDirectory(Path.Combine(host, ".2dog-scripts"));
        var path = Path.Combine(scripts.FullName, "Game.2dog.Scripts.csproj");
        const string custom = "<Project Sdk=\"Microsoft.NET.Sdk\" />";
        File.WriteAllText(path, custom);
        var run = CliConsole.Run("configure", host, "--gdscript", "il", "--double-precision");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("refusing to overwrite", run.Stderr);
        Assert.Equal(custom, File.ReadAllText(path));
        Assert.False(BuildSettings.IsDouble(game));
    }

    [Fact]
    public void RejectsIncompatibleChoicesBeforeApplyingAnyEdits()
    {
        using var temp = new TempProjectDir();
        var path = Create(temp);
        var web = Path.Combine(path, "Game.web");
        var desktop = Path.Combine(path, "Game.2dog");
        var props = Path.Combine(path, "Directory.Build.props");
        var originalProps = MsBuildXml.Serialize(MsBuildXml.Load(props));
        Assert.NotEqual(0, CliConsole.Run("configure", web, "--native-aot", "--double-precision").ExitCode);
        Assert.False(BuildSettings.IsDouble(path));
        Assert.NotEqual(0, CliConsole.Run("configure", desktop, "--wasm-aot").ExitCode);
        Assert.NotEqual(0, CliConsole.Run("configure", desktop, "--native-aot", "--single-file").ExitCode);
        foreach (var publish in new[] { "--native-aot", "--single-file" })
        {
            var result = CliConsole.Run("configure", desktop, "--variant", "editor", publish);
            Assert.NotEqual(0, result.ExitCode);
            Assert.Contains("--variant release", result.Stderr);
        }
        Assert.NotEqual(0, CliConsole.Run("configure", desktop, "--gdscript", "bad").ExitCode);
        Assert.NotEqual(0, CliConsole.Run("configure", desktop, "--mir-jit").ExitCode);
        Assert.NotEqual(0, CliConsole.Run("configure", desktop, "--show", "--auto-import").ExitCode);
        Assert.Equal(0, CliConsole.Run("configure", web, "--wasm-aot", "--web-threads", "--double-precision").ExitCode);
        Assert.True(BuildSettings.IsDouble(path));
        var xml = XDocument.Load(Path.Combine(web, "Game.web.csproj"));
        Assert.Equal("true", xml.Descendants("WasmEnableThreads").Last().Value);
        Assert.Equal("true", xml.Descendants("RunAOTCompilation").Last().Value);
        Assert.Contains("2dog.engine.double", File.ReadAllText(Path.Combine(desktop, "Game.2dog.csproj")));
        Assert.Equal(0, CliConsole.Run("configure", path, "--reset").ExitCode);
        Assert.False(BuildSettings.IsDouble(path));
        Assert.DoesNotContain("2dog.engine.double", File.ReadAllText(Path.Combine(desktop, "Game.2dog.csproj")));
        Assert.Equal(originalProps, File.ReadAllText(props));
    }
}
