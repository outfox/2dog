using System.Text.Json;
using twodog.cli;

namespace twodog.tests.ToolTests;

[Trait("Precision", "Independent")]
public class SkillCommandTests
{
    [Fact]
    public void AllPlansAndWritesOneFilePerSkillAndOneCombinedAgentsFile()
    {
        using var tmp = new TempProjectDir();
        string[] args = ["skill", "--set", "all", tmp.Dir, "--claude", "--codex", "--json"];
        var plan = CliConsole.Run([.. args, "--dry-run"]);
        Assert.Equal(0, plan.ExitCode);
        using var json = JsonDocument.Parse(plan.Stdout);
        var actions = json.RootElement.GetProperty("actions").EnumerateArray().ToArray();
        Assert.Equal(3, actions.Length);
        Assert.All(actions, a => Assert.Equal("planned", a.GetProperty("status").GetString()));
        var agents = Path.Combine(tmp.Dir, "AGENTS.md");
        Assert.False(File.Exists(agents));
        Assert.False(Directory.Exists(Path.Combine(tmp.Dir, ".claude")));

        Assert.Equal(0, CliConsole.Run(args).ExitCode);
        var text = File.ReadAllText(agents);
        foreach (var skill in new[] { SkillCommand.General, SkillCommand.Repl })
        {
            var file = File.ReadAllText(Path.Combine(tmp.Dir, ".claude", "skills", skill.Name, "SKILL.md"));
            Assert.StartsWith($"---\nname: {skill.Name}\ndescription: ", file);
            Assert.EndsWith("\n---\n\n" + skill.Guide + "\n", file);
            Assert.Contains(skill.Section(null), text);
        }
        using var again = JsonDocument.Parse(CliConsole.Run(args).Stdout);
        Assert.All(again.RootElement.GetProperty("actions").EnumerateArray(),
            action => Assert.Equal("unchanged", action.GetProperty("status").GetString()));
    }

    [Fact]
    public void UpdatingOneSetPreservesTheOtherGuideAndLocalInstructions()
    {
        using var tmp = new TempProjectDir();
        var agents = Path.Combine(tmp.Dir, "AGENTS.md");
        var before = "# Local\n" + SkillCommand.Repl.Section(null).Replace(SkillCommand.Repl.Guide, "custom REPL guide");
        var after = "\nKeep this ending.\n";
        File.WriteAllText(agents, before + SkillCommand.General.Section(null).Replace(SkillCommand.General.Guide, "old") + after);
        Assert.Equal(0, CliConsole.Run("skill", tmp.Dir, "--set=2dog", "--codex").ExitCode);
        Assert.Equal(before + SkillCommand.General.Section(null) + after, File.ReadAllText(agents));
        Assert.False(Directory.Exists(Path.Combine(tmp.Dir, ".claude")));

        Assert.Equal(0, CliConsole.Run("skill", "--set", "2dog-repl", tmp.Dir, "--codex").ExitCode);
        Assert.Equal("# Local\n" + SkillCommand.Repl.Section(null) + SkillCommand.General.Section(null) + after,
            File.ReadAllText(agents));
    }

    [Fact]
    public void GeneralCanBeInstalledAloneAndInvalidChoicesDoNotWrite()
    {
        using var tmp = new TempProjectDir();
        var invalid = CliConsole.Run("skill", tmp.Dir, "--set", "unknown");
        Assert.Equal(ExitCodes.Usage, invalid.ExitCode);
        Assert.Contains(SkillCommand.Choices, invalid.Stderr);
        Assert.Equal(ExitCodes.Usage, CliConsole.Run("skill", tmp.Dir, "--set").ExitCode);
        Assert.False(Directory.Exists(Path.Combine(tmp.Dir, ".claude")));
        Assert.Equal(0, CliConsole.Run("skill", tmp.Dir, "--set", "2dog").ExitCode);
        Assert.True(File.Exists(Path.Combine(tmp.Dir, ".claude/skills/2dog/SKILL.md")));
        Assert.False(File.Exists(Path.Combine(tmp.Dir, SkillCommand.Repl.SkillFile)));
        Assert.False(File.Exists(Path.Combine(tmp.Dir, "AGENTS.md")));
    }

    [Fact]
    public void BrokenMarkersCannotSwallowAnotherSection()
    {
        using var tmp = new TempProjectDir();
        var path = Path.Combine(tmp.Dir, "AGENTS.md");
        var original = SkillCommand.Repl.Begin + "\n" + SkillCommand.General.Section(null) + "<!-- /2dog:repl-guide -->";
        File.WriteAllText(path, original);
        Assert.Equal(ExitCodes.Error, CliConsole.Run("skill", tmp.Dir, "--set", "all", "--claude", "--codex").ExitCode);
        Assert.Equal(original, File.ReadAllText(path));
        Assert.False(Directory.Exists(Path.Combine(tmp.Dir, ".claude")));
    }
}
