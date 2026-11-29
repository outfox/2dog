using System.Xml.Linq;
using twodog.cli;

namespace twodog.tests.ToolTests;

// One .NET version per project: the game's framework decides, new hosts follow it, `update --dotnet` moves everything.
[Trait("Precision", "Independent")]
public class DotNetVersionTests
{
    [Fact]
    public void Retarget_MovesFrameworksAndPinsButNotWindowsPlatformVersions()
    {
        const string csproj = "<Project Sdk=\"Microsoft.NET.Sdk\"><TargetFramework>net10.0-windows10.0.19041.0</TargetFramework>" +
                              "<TargetFrameworks>net10.0-android;net10.0-ios</TargetFrameworks><!-- bin/Release/net10.0/publish --></Project>";
        Assert.Equal(csproj.Replace("net10.0", "net11.0"), DotNet.Retarget(csproj, 11));
        Assert.Equal(csproj, DotNet.Retarget(DotNet.Retarget(csproj, 11), 10));

        const string pin = "{ \"$comment\": \"a .NET 10 SDK (the 10.0 feature band)\", \"sdk\": { \"version\": \"10.0.100\", \"rollForward\": \"latestFeature\" } }";
        Assert.Equal("{ \"$comment\": \"a .NET 11 SDK (the 11.0 feature band)\", \"sdk\": { \"version\": \"11.0.100\", \"rollForward\": \"latestFeature\" } }",
            DotNet.Retarget(pin, 11));
    }

    [Fact]
    public void Retarget_MovesBrowserHostsToTheWebAssemblySdkOnlyFor11()
    {
        const string web = "<Project Sdk=\"Microsoft.NET.Sdk\"><TargetFramework>net10.0</TargetFramework><RuntimeIdentifier>browser-wasm</RuntimeIdentifier></Project>";
        Assert.Contains("Sdk=\"Microsoft.NET.Sdk.WebAssembly\"", DotNet.Retarget(web, 11));
        Assert.Contains("Sdk=\"Microsoft.NET.Sdk\"", DotNet.Retarget("<Project Sdk=\"Microsoft.NET.Sdk\"><TargetFramework>net10.0</TargetFramework></Project>", 11));
        Assert.Equal(web, DotNet.Retarget(web, 10));
    }

    [Fact]
    public void Of_TakesTheLowestLiteralFramework()
    {
        Assert.Equal(10, DotNet.Of(XDocument.Parse("<Project><TargetFrameworks>net11.0;net10.0-android;$(Extra)</TargetFrameworks></Project>")));
        Assert.Null(DotNet.Of(XDocument.Parse("<Project><TargetFramework>$(TwoDogFramework)</TargetFramework></Project>")));
        Assert.Equal(8, DotNet.Of(XDocument.Parse("<Project><TargetFramework>net8.0</TargetFramework></Project>")));
        Assert.Null(DotNet.Supporting(8));
    }

    [Fact]
    public void New_DefaultsTo10AndDotNet11ScaffoldsEveryProjectFor11()
    {
        using var tmp = new TempProjectDir();
        var ten = Path.Combine(tmp.Dir, "Ten");
        Assert.Equal(0, CliConsole.Run("new", "Ten", ten, "--web", "--no-restore").ExitCode);
        Assert.Equal(10, ProjectModel.Load(ten).NewestDotNetMajor);
        Assert.Contains("Sdk=\"Microsoft.NET.Sdk\"", File.ReadAllText(Path.Combine(ten, "Ten.web", "Ten.web.csproj")));

        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(0, CliConsole.Run("new", "Game", dir, "--dotnet", "11", "--generic", "--web", "--blazor", "--xunit", "--no-restore").ExitCode);
        var model = ProjectModel.Load(dir);
        Assert.Equal(11, model.DotNetMajor);
        Assert.All(model.Hosts, host => Assert.Equal(11, DotNet.Of(host.Doc)));
        Assert.Equal(11, DotNet.OfFile(Path.Combine(dir, Hosts.BlazorClientProject("Game.blazor"))));
        Assert.Contains("Sdk=\"Microsoft.NET.Sdk.WebAssembly\"", File.ReadAllText(Path.Combine(dir, "Game.web", "Game.web.csproj")));
        Assert.Null(DotNet.PinProblem(File.ReadAllText(Path.Combine(dir, "global.json")), 11));
        Assert.Contains("\"11.0.100\"", File.ReadAllText(Path.Combine(dir, "Game.web", "global.json")));
        Assert.Equal(ToolVersions.AspNetCoreVersionNet11, model.PropsValues["TwoDogAspNetCoreVersion"]);
    }

    [Fact]
    public void New_RejectsUnsupportedVersions()
    {
        foreach (var value in new[] { "9", "eleven" })
            Assert.Contains("--dotnet takes 10 or 11", Assert.Throws<UsageException>(() => CommandLine.Parse(["new", "Game", "--dotnet", value])).Message);
    }

    [Fact]
    public void Add_FollowsTheGameFramework()
    {
        using var tmp = new TempProjectDir();
        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(0, CliConsole.Run("new", "Game", dir, "--generic", "--no-restore").ExitCode);
        var game = Path.Combine(dir, "Game.csproj");
        File.WriteAllText(game, File.ReadAllText(game).Replace("net10.0", "net11.0"));

        Assert.Equal(0, CliConsole.Run("add", dir, "--web", "--no-restore").ExitCode);
        Assert.Equal(11, DotNet.OfFile(Path.Combine(dir, "Game.web", "Game.web.csproj")));
        Assert.Equal(10, DotNet.OfFile(Path.Combine(dir, "Game.2dog", "Game.2dog.csproj")));
    }

    [Fact]
    public void UpdateDotNet_MovesGameHostsPinsAndAspNetCoreTogetherAndBack()
    {
        using var tmp = new TempProjectDir();
        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(0, CliConsole.Run("new", "Game", dir, "--generic", "--web", "--blazor", "--no-restore").ExitCode);

        var run = CliConsole.Run("update", dir, "--dotnet", "11", "--no-restore", "--allow-dirty");
        Assert.Equal(ExitCodes.Ok, run.ExitCode);
        var model = ProjectModel.Load(dir);
        Assert.Equal(11, model.DotNetMajor);
        Assert.All(model.HostCsprojs, path => Assert.Equal(11, DotNet.OfFile(path)));
        Assert.Contains("\"11.0.100\"", File.ReadAllText(Path.Combine(dir, "Game.web", "global.json")));
        Assert.Equal(ToolVersions.AspNetCoreVersionNet11, model.PropsValues["TwoDogAspNetCoreVersion"]);
        // The template's root pin stays in the 10.0 band: reported, never edited.
        Assert.Contains("global.json pins SDK 10.0.100 (latestFeature), which cannot build net11.0", run.Stdout + run.Stderr);
        Assert.Contains("\"10.0.100\"", File.ReadAllText(Path.Combine(dir, "global.json")));

        Assert.Equal(ExitCodes.Ok, CliConsole.Run("update", dir, "--dotnet", "10", "--no-restore", "--allow-dirty").ExitCode);
        model = ProjectModel.Load(dir);
        Assert.Equal(10, model.NewestDotNetMajor);
        Assert.Equal(ToolVersions.AspNetCoreVersion, model.PropsValues["TwoDogAspNetCoreVersion"]);

        var again = CliConsole.Run("update", dir, "--dotnet", "10", "--no-restore", "--allow-dirty", "--dry-run");
        Assert.DoesNotContain("retarget", again.Stdout);
    }

    [Fact]
    public void Update_KeepsAspNetCoreForABlazorHostNewerThanTheGame()
    {
        using var tmp = new TempProjectDir();
        var dir = Path.Combine(tmp.Dir, "Game");
        Assert.Equal(0, CliConsole.Run("new", "Game", dir, "--blazor", "--no-restore").ExitCode);
        foreach (var path in ProjectModel.Load(dir).HostCsprojs) DotNet.RetargetFile(path, 11);
        var props = Path.Combine(dir, "Directory.Build.props");
        File.WriteAllText(props, File.ReadAllText(props).Replace(ToolVersions.AspNetCoreVersion, ToolVersions.AspNetCoreVersionNet11));

        Assert.Equal(ExitCodes.Ok, CliConsole.Run("update", dir, "--no-restore", "--allow-dirty").ExitCode);
        Assert.Equal(ToolVersions.AspNetCoreVersionNet11, ProjectModel.Load(dir).PropsValues["TwoDogAspNetCoreVersion"]);
    }
}
