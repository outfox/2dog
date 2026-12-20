using System.Text.Json;
using System.Xml.Linq;
using twodog.cli;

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
        string[] command = ["configure", host, "--gdscript", "il", "--fallback", "false", "--mir-jit", "--variant", "release"];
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
        Assert.Contains("<TwoDogGDScriptJIT>true", configured);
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
        Assert.NotEqual(0, CliConsole.Run("configure", desktop, "--show", "--mir-jit").ExitCode);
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
