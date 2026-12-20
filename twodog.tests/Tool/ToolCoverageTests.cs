using twodog.cli;

namespace twodog.tests.ToolTests;

[Trait("Precision", "Independent")]
public class ProgramTests
{
    [Fact]
    public void Main_HandlesHelpVersionAndUserErrors()
    {
        Assert.Equal(0, CliConsole.Run().ExitCode);
        Assert.Equal(0, CliConsole.Run("help").ExitCode);
        Assert.Equal(0, CliConsole.Run("--version").ExitCode);
        Assert.Equal(0, CliConsole.Run("version").ExitCode);

        var pin = CliConsole.Run("--pin", "1.2.3");
        Assert.Equal(1, pin.ExitCode);
        Assert.Contains("cannot pin its own version", pin.Stderr);

        var unknown = CliConsole.Run("--unknown");
        Assert.Equal(1, unknown.ExitCode);
        Assert.Contains("unknown option '--unknown'", unknown.Stderr);

        var nameless = CliConsole.Run("new", "--generic");
        Assert.Equal(1, nameless.ExitCode);
        Assert.Contains("2dog new needs a project name", nameless.Stderr);

        var missing = Path.Combine(Path.GetTempPath(), "2dog-missing-" + Guid.NewGuid().ToString("N"));
        var noProject = CliConsole.Run("add", missing, "--generic");
        Assert.Equal(2, noProject.ExitCode);
        Assert.Contains("no project.godot", noProject.Stderr);
    }

    [Fact]
    public void Main_NonInteractiveDryRun_ExercisesFullDispatchWithoutWriting()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", "[application]\nconfig/name=\"My Game\"\n");

        Assert.Equal(0, CliConsole.Run("add", tmp.Dir, "--generic", "--dry-run", "--no-restore").ExitCode);

        Assert.False(File.Exists(Path.Combine(tmp.Dir, "MyGame.csproj")));
    }

    // Bare `2dog` shows version info + usage; anything more without a verb is
    // an error (the old create-vs-add auto-detection is gone).
    [Fact]
    public void VerblessArguments_AreUsageErrors()
    {
        Assert.Equal(Verb.None, CommandLine.Parse([]).Verb);
        Assert.Throws<UsageException>(() => CommandLine.Parse(["some/path"]));
        Assert.Throws<UsageException>(() => CommandLine.Parse(["--generic"]));
        Assert.Throws<UsageException>(() => CommandLine.Parse(["--yes"]));
    }

    [Fact]
    public void PrepareNewProject_MapsNameAndOutputIntoScaffoldOptions()
    {
        var cmd = CommandLine.Parse(["new", "My Game!", "games/mine", "--generic"]);

        Program.PrepareNewProject(cmd, interactive: false);

        Assert.Equal("My Game!", cmd.Options.NameOverride);
        Assert.Equal("games/mine", cmd.Options.ProjectPath);
        Assert.True(cmd.Options.CreateProject);
    }

    [Fact]
    public void IsEmpty_IgnoresDotfilesButNotRegularEntries()
    {
        using var tmp = new TempProjectDir();
        var missing = Path.Combine(tmp.Dir, "missing");
        Assert.True(Program.IsEmpty(missing));

        tmp.Write(".gitignore", "bin/");
        Assert.True(Program.IsEmpty(tmp.Dir));

        tmp.Write("README.md", "content");
        Assert.False(Program.IsEmpty(tmp.Dir));
    }
}

[Trait("Precision", "Independent")]
public class CommandLineCoverageTests
{
    [Fact]
    public void Parse_RecognizesAliasesAndAllScalarOptions()
    {
        var cmd = CommandLine.Parse(
            ["add", "-n", "Game", "--2dog", "Desk", "--browser", "Web", "--webxr", "Xr", "--test", "Tests",
             "--winforms", "Forms", "--winui", "Wui", "--avalonia", "Ava", "--dry-run", "--force", "--verbose", "--no-input"]);

        Assert.Equal(Verb.Add, cmd.Verb);
        Assert.Equal("Game", cmd.Options.NameOverride);
        Assert.True(cmd.Options.DryRun);
        Assert.True(cmd.Options.Force);
        Assert.True(cmd.NoInteractive);
        Assert.Equal(
            [(HostKind.Desktop, "Desk"), (HostKind.Web, "Web"), (HostKind.WebXr, "Xr"), (HostKind.Tests, "Tests"),
             (HostKind.WinForms, "Forms"), (HostKind.WinUi, "Wui"), (HostKind.Avalonia, "Ava")],
            cmd.Requested.Select(r => (r.Kind, r.Folder!)).ToArray());
    }

    [Fact]
    public void Parse_OutputFlagWinsOverNewProjectPositionals()
    {
        var cmd = CommandLine.Parse(["new", "PositionalName", "positional-dir", "-n", "FlagName", "-o", "flag-dir"]);

        Assert.Equal("FlagName", cmd.Options.NameOverride);
        Assert.Equal("flag-dir", cmd.OutputDir);
    }

    [Theory]
    [InlineData("new", "one", "two", "three")]
    [InlineData("new", "--output")]
    [InlineData("add", "--name", "--force")]
    public void Parse_RejectsAdditionalMalformedForms(params string[] args) =>
        Assert.Throws<UsageException>(() => CommandLine.Parse(args));

    [Theory]
    [InlineData(".")]
    [InlineData("folder/child")]
    [InlineData("folder\\child")]
    public void HostFlag_LeavesPathLikeTokensAsTheProjectPath(string path)
    {
        var cmd = CommandLine.Parse(["add", "--generic", path]);

        Assert.Null(cmd.Requested.Single().Folder);
        Assert.Equal(path, cmd.Options.ProjectPath);
    }
}

[Trait("Precision", "Independent")]
public class HostsCoverageTests
{
    [Theory]
    [InlineData("2dog", ".NET (generic)", "your own Main(), runs the game as a .NET app", "--generic")]
    [InlineData("editor", "Editor", "opens the Godot editor on the project, with your C# docs", "--editor")]
    [InlineData("web", "Web", "WebAssembly host, published as a static bundle", "--web")]
    [InlineData("webxr", "WebXR", "WebAssembly host with the WebXR Layers polyfill for VR", "--webxr")]
    [InlineData("xunit", "xUnit", "xUnit project driving a headless engine", "--xunit")]
    [InlineData("nunit", "NUnit", "NUnit project driving a headless engine", "--nunit")]
    [InlineData("repl", "REPL", "interactive C# prompt inside the running game", "--repl")]
    [InlineData("winforms", "WinForms", "game embedded in a WinForms window (Windows-only)", "--winforms")]
    [InlineData("winui", "WinUI", "game embedded in a WinUI 3 window (Windows-only)", "--winui")]
    [InlineData("avalonia", "Avalonia", "game embedded in an Avalonia app (cross-platform GUI)", "--avalonia")]
    [InlineData("qt", "Qt", "game embedded in a Qt Quick (QML) app via Qt Bridge for C#", "--qt")]
    [InlineData("blazor", "Blazor", "game embedded in a Blazor Web App page (WebAssembly)", "--blazor")]
    [InlineData("ios", "iOS", "iOS app with Godot's view controller, built on a Mac (experimental)", "--ios")]
    public void HostMetadata_IsComplete(string suffix, string label, string blurb, string flag)
    {
        var kind = HostKinds.Of(suffix);
        Assert.Equal(label, Hosts.Label(kind));
        Assert.Equal(blurb, Hosts.Blurb(kind));
        Assert.Equal(flag, Hosts.Flag(kind));
    }

    [Fact]
    public void HostMetadata_RejectsUnknownKinds()
    {
        var unknown = (HostKind)999;
        Assert.Throws<ArgumentOutOfRangeException>(() => Hosts.Suffix(unknown));
        Assert.Throws<ArgumentOutOfRangeException>(() => Hosts.Label(unknown));
        Assert.Throws<ArgumentOutOfRangeException>(() => Hosts.Blurb(unknown));
        Assert.Throws<ArgumentOutOfRangeException>(() => Hosts.Flag(unknown));
    }

    [Fact]
    public void Classify_UsesSuffixForOtherwiseUnrecognizedTwoDogHosts()
    {
        const string wired = "<Project><GodotProjectDir>..</GodotProjectDir></Project>";
        Assert.Equal(HostKind.Web, HostScan.Classify(wired, "custom.web"));
        Assert.Equal(HostKind.Tests, HostScan.Classify(wired, "custom.tests"));
        Assert.Equal(HostKind.Tests, HostScan.Classify(wired, "custom.xunit"));
        Assert.Equal(HostKind.Tests, HostScan.ClassifyText("<Project><GodotProjectDir>..</GodotProjectDir>", "custom.tests"));
        Assert.Equal(HostKind.Tests, HostScan.ClassifyText("<Project><GodotProjectDir>..</GodotProjectDir>", "custom.xunit"));
        Assert.Equal(HostKind.Desktop, HostScan.Classify(wired, "custom"));
        Assert.Empty(HostScan.Find(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));
    }

    [Fact]
    public void FromFlags_RejectsFolderNamesWithoutLettersOrDigits()
    {
        var cmd = CommandLine.Parse(["add", "--generic", "!!!"]);
        var project = new ProjectContext { Dir = ".", BaseName = "Game" };

        Assert.Throws<ToolException>(() => HostSelection.FromFlags(cmd, project));
    }
}

[Trait("Precision", "Independent")]
public class SolutionOpsCoverageTests
{
    [Fact]
    public void CreateSolution_RequiresSlnxAndDeclaresAllBuildTypes()
    {
        using var tmp = new TempProjectDir();
        Assert.Throws<ArgumentException>(() => SolutionOps.CreateSolution(Path.Combine(tmp.Dir, "Game.sln")));

        var slnx = Path.Combine(tmp.Dir, "Game.slnx");
        SolutionOps.CreateSolution(slnx);
        var text = File.ReadAllText(slnx);
        Assert.Contains("Debug", text);
        Assert.Contains("Editor", text);
        Assert.Contains("Release", text);
    }

    [Fact]
    public void MigrateToSlnx_RejectsWrongExtensionsAndConflictingTargets()
    {
        using var tmp = new TempProjectDir();
        Assert.Throws<ArgumentException>(() => SolutionOps.MigrateToSlnx(Path.Combine(tmp.Dir, "Game.slnx")));

        var sln = tmp.Write("Game.sln", "classic");
        tmp.Write("Game.slnx", "modern");
        Assert.Throws<ToolException>(() => SolutionOps.MigrateToSlnx(sln));
    }

    [Fact]
    public void ExcludeFromSolutionBuild_CoversSlnxNoOpAndEditorMappingBranches()
    {
        using var tmp = new TempProjectDir();
        var missing = Path.Combine(tmp.Dir, "missing.slnx");
        Assert.False(SolutionOps.ExcludeFromSolutionBuild(missing, "Game.web/Game.web.csproj"));

        var slnx = tmp.Write("Game.slnx",
            "<Solution>\n  <Configurations><BuildType Name=\"Editor\" /></Configurations>\n" +
            "  <Project Path=\"Game.web/Game.web.csproj\" />\n</Solution>\n");
        Assert.True(SolutionOps.ExcludeFromSolutionBuild(slnx, "Game.web\\Game.web.csproj"));
        var updated = File.ReadAllText(slnx);
        Assert.Contains("<BuildType Solution=\"Editor|*\" Project=\"Debug\" />", updated);
        Assert.Contains("<Build Project=\"false\" />", updated);

        Assert.True(SolutionOps.ExcludeFromSolutionBuild(slnx, "Game.web/Game.web.csproj"));
        Assert.False(SolutionOps.ExcludeFromSolutionBuild(slnx, "Other/Other.csproj"));
        Assert.False(SolutionOps.ExcludeFromSolutionBuild(tmp.Write("notes.txt", "text"), "anything"));
    }

    [Fact]
    public void Restore_ReportsSuccessForAnEmptySolution()
    {
        using var tmp = new TempProjectDir();
        var slnx = Path.Combine(tmp.Dir, "Empty.slnx");
        SolutionOps.CreateSolution(slnx);

        ProcessResult? result = null;
        CliConsole.Capture(() =>
        {
            result = SolutionOps.Restore(slnx);
            return 0;
        });

        Assert.True(result!.Ok);
        Assert.Contains("restore", result.CommandLine);
    }
}

[Trait("Precision", "Independent")]
public class ScaffoldCoverageTests
{
    [Fact]
    public void Open_RejectsMissingProjectsAndInvalidNewProjectNames()
    {
        using var tmp = new TempProjectDir();
        var missing = Path.Combine(tmp.Dir, "missing");
        Assert.Throws<ToolException>(() => ScaffoldCommand.Open(new ScaffoldOptions { ProjectPath = missing }));
        Assert.Throws<ToolException>(() => ScaffoldCommand.Open(new ScaffoldOptions
        {
            ProjectPath = missing,
            CreateProject = true,
            NameOverride = "!!!",
        }));
    }

    [Fact]
    public void Run_CancelledPlanDoesNotWriteAnything()
    {
        using var tmp = new TempProjectDir();
        var projectGodot = tmp.Write("project.godot", "[application]\nconfig/name=\"Game\"\n");
        var options = new ScaffoldOptions
        {
            ProjectPath = tmp.Dir,
            Restore = false,
            Hosts = [new HostSpec(HostKind.Desktop, "Game.desktop")],
        };
        var project = ScaffoldCommand.Open(options);
        IReadOnlyList<string>? descriptions = null;

        var result = ScaffoldCommand.Run(project, options, plan =>
        {
            descriptions = plan.Select(a => a.Description).ToList();
            return false;
        });
        Assert.Equal(0, result.ExitCode);
        Assert.True(result.Cancelled);
        Assert.All(result.Actions, a => Assert.Equal(ActionStatus.Planned, a.Status));

        Assert.NotNull(descriptions);
        Assert.Contains(descriptions, d => d.Contains("Game.desktop"));
        Assert.Equal("[application]\nconfig/name=\"Game\"\n", File.ReadAllText(projectGodot));
        Assert.False(File.Exists(Path.Combine(tmp.Dir, "Game.csproj")));
    }
}
