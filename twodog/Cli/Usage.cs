using System.CommandLine;
using System.Text;
using Spectre.Console;

namespace twodog.cli;

/// <summary>Renders help from <see cref="CliTree"/> in the tool's own style: sections, aligned rows, examples.</summary>
internal static class Usage
{
    private static int Width => Math.Clamp(Out.Console.Profile.Width, 32, 80);
    private const int MaxLabel = 22;
    private const int MaxExampleLabel = 44;

    private enum Kind { Plain, Section, Usage }

    private sealed record Line(string Text, Kind Kind = Kind.Plain, string? Label = null);

    private sealed record Row(string Label, string Description);

    /// <summary>The options the general help lists, in display order (output options have their own section).</summary>
    private static readonly Option[] GeneralOptions =
    [
        CliTree.Name, CliTree.Rename, CliTree.Output, CliTree.Yes, CliTree.DryRun, CliTree.Force, CliTree.NoRestore,
        CliTree.DoublePrecision, CliTree.WebThreads, CliTree.DotNetVersion,
        CliTree.InstallWasmTools, CliTree.InstallAndroidWorkload,
        CliTree.VersionOption, CliTree.HelpOption,
    ];

    public static void Overview()
    {
        Out.Header();
        Out.Line("[bold]usage:[/] dnx 2dog <command> [[options]]");
        Out.Blank();
        foreach (var command in CliTree.Root.Subcommands.Where(c => !c.Hidden))
            Out.Line($"  [bold cyan]{command.Name,-11}[/] {Markup.Escape(command.Description ?? "")}");
        Out.Blank();
        Out.Plain("Try  dnx 2dog help configure  or  dnx 2dog help  for all options.");
    }

    public static void Print(Verb? verb, bool withHeader = true)
    {
        if (withHeader) Out.Header();
        foreach (var line in Lines(verb))
        {
            switch (line.Kind)
            {
                case Kind.Section:
                    Out.Line($"[bold cyan]{Markup.Escape(line.Text)}[/]");
                    break;
                case Kind.Usage:
                    Out.Line($"[bold]usage:[/]{Markup.Escape(line.Text["usage:".Length..])}");
                    break;
                case Kind.Plain when line.Label != null:
                    Out.Line($"  [bold]{Markup.Escape(line.Label)}[/]{Markup.Escape(line.Text[(2 + line.Label.Length)..])}");
                    break;
                default:
                    Out.Plain(line.Text);
                    break;
            }
        }
    }

    /// <summary>The help text as plain lines (tests and the docs drift guard read this).</summary>
    internal static string Render(Verb? verb) => string.Join('\n', Lines(verb).Select(l => l.Text));

    /// <summary>The one-line pointer printed after a usage error.</summary>
    public static string Hint(Verb? verb) =>
        verb is { } v && CliTree.CommandOf(v) is { } command ? $"see '2dog {command.Name} --help'" : "see '2dog --help'";

    private static IEnumerable<Line> Lines(Verb? verb) =>
        verb is { } v && CliTree.CommandOf(v) is { } command ? VerbLines(v, command) : GeneralLines();

    private static IEnumerable<Line> GeneralLines()
    {
        yield return new Line("usage: 2dog <verb> [path] [options]", Kind.Usage);
        yield return new Line("");
        yield return new Line("Run dnx 2dog for the menu or dnx 2dog help <verb> for one command.");
        yield return new Line("");
        yield return new Line("verbs", Kind.Section);
        foreach (var line in Rows(VerbRows())) yield return line;
        yield return new Line("");
        yield return new Line("examples", Kind.Section);
        foreach (var line in Rows(Examples(null), MaxExampleLabel)) yield return line;
        yield return new Line("");
        yield return new Line("hosts for new and add", Kind.Section);
        foreach (var line in Rows(HostRows())) yield return line;
        yield return new Line("");
        yield return new Line("options", Kind.Section);
        foreach (var line in Rows(GeneralOptions.Select(OptionRow))) yield return line;
        yield return new Line("");
        foreach (var command in new[] { CliTree.Configure, CliTree.Doctor, CliTree.Update })
        {
            yield return new Line(command.Name, Kind.Section);
            foreach (var line in Rows(command.Options.Where(o => !o.Hidden && !GeneralOptions.Contains(o)).Select(OptionRow))) yield return line;
            yield return new Line("");
        }
        yield return new Line("repl", Kind.Section);
        foreach (var line in Rows(ReplOptions.Select(OptionRow))) yield return line;
        yield return new Line("");
        yield return new Line("skill", Kind.Section);
        foreach (var line in Rows(CliTree.Skill.Options.Where(o => o != CliTree.DryRun).Select(OptionRow))) yield return line;
        yield return new Line("");
        yield return new Line("output", Kind.Section);
        foreach (var line in Rows(CliTree.OutputOptions.Select(OptionRow))) yield return line;
    }

    /// <summary>Options of the repl verb and its operations, for the general help's own section.</summary>
    private static IEnumerable<Option> ReplOptions =>
        CliTree.Repl.Options.Concat(CliTree.Repl.Subcommands.SelectMany(s => s.Options)).Where(o => !o.Hidden).Distinct();

    private static IEnumerable<Line> VerbLines(Verb verb, Command command)
    {
        var leaf = command.Subcommands.Count == 1 ? command.Subcommands[0] : command;
        // A verb with several operations lists them; their options join the verb's own.
        var operations = command.Subcommands.Count > 1 ? command.Subcommands.Where(s => !s.Hidden).ToList() : [];
        var signature = command.Subcommands.Count == 1
            ? $"{command.Name} {CliTree.Signature(leaf)}"
            : CliTree.Signature(command) + (operations.Count > 0 ? " [operation]" : "");
        var hosts = leaf.Options.Where(CliTree.IsHostOption).Any();
        var verbOptions = leaf.Options.Concat(operations.SelectMany(o => o.Options)).Distinct().ToList();
        var usage = $"usage: 2dog {signature}" + (hosts ? " [hosts]" : "") + (verbOptions.Count > 0 || hosts ? " [options]" : "");
        yield return new Line(usage, Kind.Usage);
        yield return new Line("");
        foreach (var line in Wrap($"{leaf.Description}. {Prose(verb)}".TrimEnd(), Width))
            yield return new Line(line);

        var examples = Examples(verb).ToList();
        if (examples.Count > 0)
        {
            yield return new Line("");
            yield return new Line("examples", Kind.Section);
            foreach (var line in Rows(examples, MaxExampleLabel)) yield return line;
        }

        if (operations.Count > 0)
        {
            yield return new Line("");
            yield return new Line("operations", Kind.Section);
            foreach (var line in Rows(operations.Select(o => new Row($"{command.Name} {CliTree.Signature(o)}", o.Description ?? ""))))
                yield return line;
        }

        if (hosts)
        {
            yield return new Line("");
            yield return new Line("hosts", Kind.Section);
            foreach (var line in Rows(HostRows())) yield return line;
        }

        var options = verbOptions.Where(o => !o.Hidden && !CliTree.IsHostOption(o))
            .Concat(CliTree.Root.Options.Where(o => !o.Hidden && !CliTree.OutputOptions.Contains(o)))
            .ToList();
        if (options.Count > 0)
        {
            yield return new Line("");
            foreach (var section in options.GroupBy(o => verb == Verb.Configure ? HostSettings.Section(o.Name[2..]) : "options"))
            {
                if (section.Key != "options") yield return new Line("");
                yield return new Line(section.Key, Kind.Section);
                foreach (var line in Rows(section.Select(OptionRow))) yield return line;
            }
        }

        yield return new Line("");
        yield return new Line("output", Kind.Section);
        foreach (var line in Rows(CliTree.OutputOptions.Select(OptionRow))) yield return line;
    }

    private static string Prose(Verb verb) => verb switch
    {
        Verb.New => "Without host options it asks which hosts to create; host flags skip the project wizard. " +
                    "On terminals, missing workloads (wasm-tools, android) can still be offered. -y runs unattended. " +
                    "The directory defaults to the (sanitized) project name.",
        Verb.Add => "The path defaults to the current directory. Run it again to add more hosts, including a " +
                    "second host of the same kind. Host flags skip the project wizard; on terminals missing " +
                    "workloads (wasm-tools, android) can still be offered. -y runs unattended. Existing files are never overwritten without --force.",
        Verb.Configure => "Pick a host or pass its folder or .csproj. Use --show to inspect a build. Pass false to turn off a switch. " +
                          "Run --dotnet from the game folder. The .NET target and precision apply to every host.",
        Verb.Doctor => "Static checks by default (fast, works offline): the machine, the layout, every csproj, the " +
                       "solution, versions, export presets, project.godot. Safe fixes apply under --fix, announced " +
                       "ones under --fix-all; interactively it asks. Exit code 3 while findings remain. --build " +
                       "runs dotnet build and explains failures it knows; --log explains a log you already have.",
        Verb.Update => "Targets the versions of the running tool (dnx 2dog fetches the newest). Literal versions " +
                       "still in host csprojs move to the root Directory.Build.props first; the game project's " +
                       "Godot.NET.Sdk follows. Running an older tool downgrades those versions. A dirty git tree requires --allow-dirty.",
        Verb.Pack => "Reads the pack directly, so it works on any exported .pck without a project or engine.",
        Verb.Repl => "Talks to a REPL host started with 'dotnet run --project <Game>.repl', found through the file " +
                     "it publishes while listening; the host for the current project directory wins, --pipe picks " +
                     "another. exec prints values on stdout and errors and Godot warnings on stderr; exit code 3 " +
                     "when a submission fails. Submissions run in order and stop at the first failure; " +
                     "consecutive C# statements join into one.",
        Verb.Skill => "Choose 2dog for project setup, builds and tests, or 2dog-repl for a live editor or game. " +
                      "Projects created with --repl already get the Claude REPL skill. Rerun to refresh selected guides.",
        Verb.Version => "Asks nuget.org (best effort, 2.5 s) whether newer stable packages exist.",
        _ => "",
    };

    private static IEnumerable<Row> VerbRows()
    {
        foreach (var command in CliTree.Root.Subcommands.Where(c => !c.Hidden))
        {
            if (command.Subcommands.Count > 0)
            {
                if (CliTree.RunsWithoutOperation(command)) yield return new Row(CliTree.Signature(command), command.Description ?? "");
                foreach (var sub in command.Subcommands.Where(s => !s.Hidden))
                    yield return new Row($"{command.Name} {CliTree.Signature(sub)}", sub.Description ?? "");
                continue;
            }

            yield return new Row(CliTree.Signature(command), command.Description ?? "");
            foreach (var alias in command.Aliases)
                yield return new Row(CliTree.Signature(command, alias), $"Alias of {command.Name}");
        }
    }

    private static IEnumerable<Row> HostRows()
    {
        foreach (var kind in Hosts.All)
            yield return new Row($"{Hosts.Flag(kind)} [folder]", Hosts.HelpText(kind));

        var advertised = Hosts.All.Where(k => !CliTree.NoHostOptions[k].Hidden).Select(Hosts.NoFlag);
        yield return new Row(string.Join(", ", advertised),
            "Leave a host out of the default set (every kind has a --no-<host> form; the opt-in kinds are never " +
            "in that set, so theirs change nothing)");
    }

    private static Row OptionRow(Option option)
    {
        var label = new StringBuilder();
        if (option.Aliases.FirstOrDefault(a => a.Length == 2 && a[0] == '-' && a[1] != '-') is { } shortAlias)
            label.Append(shortAlias).Append(", ");
        label.Append(option.Name);
        if (option.ValueType != typeof(bool) && option.HelpName is { } value)
            label.Append(" <").Append(value).Append('>');
        return new Row(label.ToString(), option.Description ?? "");
    }

    private static IEnumerable<Row> Examples(Verb? verb)
    {
        (string Command, string Comment)[] rows = verb switch
        {
            null =>
            [
                ("dnx 2dog new MyGame", "create a project"),
                ("dnx 2dog add --web --dry-run", "preview a Web host"),
                ("dnx 2dog configure MyGame.2dog", "edit a desktop host"),
                ("dnx 2dog doctor", "check the project"),
            ],
            Verb.New =>
            [
                ("2dog new MyGame", "interactive host choice"),
                ("2dog new MyGame --generic --xunit", "unattended"),
                ("2dog new \"My Game\" -o games/mine --no-web", "name adjusted to MyGame"),
            ],
            Verb.Add =>
            [
                ("2dog add", "interactive, here"),
                ("2dog add --generic MyGame.server", "a second generic host, named"),
                ("2dog add path/to/project --no-web", ""),
                ("2dog add --rename MyGame", "fix a spaced .NET name first"),
            ],
            Verb.Configure =>
            [
                ("2dog configure", "pick a host"),
                ("2dog configure MyGame.2dog --show", "inspect settings"),
                ("2dog configure --dotnet 11 --dry-run", "preview a framework switch"),
                ("2dog configure MyGame.2dog --gdscript il", "enable compilation"),
                ("2dog configure MyGame.web --reset", "inherit defaults"),
            ],
            Verb.Doctor =>
            [
                ("2dog doctor", "check, then ask which fixes to apply"),
                ("2dog doctor --fix", "apply the safe fixes unattended"),
                ("2dog doctor --build MyGame.web -c Release", "build one host and explain failures"),
                ("2dog doctor --log build.log", "explain an existing log"),
                ("2dog doctor --json --strict", "for CI: exit 3 on any warning"),
            ],
            Verb.Update =>
            [
                ("2dog update", "here, after committing"),
                ("2dog update --dotnet 11", "also switch to .NET 11"),
                ("2dog update path/to/project --dry-run", "show what would change"),
                ("dnx 2dog@4.7.2.80 update", "a specific tool version"),
            ],
            Verb.Pack => [("2dog pack list dist/MyGame.web/godot.pck", "")],
            Verb.Repl =>
            [
                ("2dog repl hosts --json", "find the pipe for a running game"),
                ("2dog repl", "attach this terminal"),
                ("2dog repl exec -s agent 'cd $Main'", "a named session keeps its state"),
                ("2dog repl exec -s agent '$Player.Position'", ""),
                ("2dog repl exec --timeout 30 - < script.csx", "piped code; C# statements join"),
                ("2dog repl sessions", ""),
                ("2dog repl close agent", ""),
            ],
            Verb.Skill =>
            [
                ("2dog skill", "2dog-repl for Claude Code"),
                ("2dog skill --set 2dog --codex", "project guide in AGENTS.md"),
                ("2dog skill --set all --claude --codex", "both skills for both agents"),
            ],
            Verb.Version => [("2dog version", "")],
            Verb.Help => [("2dog help new", "")],
            _ => [],
        };
        return rows.Select(r => new Row(r.Command, r.Comment.Length == 0 ? "" : $"# {r.Comment}"));
    }

    /// <summary>Two-column rows: labels padded to the widest (capped), descriptions wrapped and aligned.</summary>
    private static IEnumerable<Line> Rows(IEnumerable<Row> rows, int maxLabel = MaxLabel)
    {
        var list = rows.ToList();
        var labelWidth = Math.Min(Math.Min(maxLabel, Width / 2), list.Max(r => r.Label.Length));
        var indent = new string(' ', labelWidth + 4);
        foreach (var row in list)
        {
            if (row.Label.Length > labelWidth)
            {
                yield return new Line($"  {row.Label}", Label: row.Label);
                foreach (var line in Wrap(row.Description, Width - 4).Where(l => l.Length > 0)) yield return new Line("    " + line);
                continue;
            }

            var wrapped = Wrap(row.Description, Width - labelWidth - 4).ToList();
            yield return new Line($"  {row.Label.PadRight(labelWidth)}  {wrapped[0]}".TrimEnd(), Label: row.Label);
            foreach (var line in wrapped.Skip(1)) yield return new Line(indent + line);
        }
    }

    /// <summary>Greedy word wrap; explicit newlines start a new paragraph.</summary>
    internal static IEnumerable<string> Wrap(string text, int width)
    {
        foreach (var paragraph in text.Split('\n'))
        {
            var line = new StringBuilder();
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Length > 0 && line.Length + 1 + word.Length > width)
                {
                    yield return line.ToString();
                    line.Clear();
                }

                if (line.Length > 0) line.Append(' ');
                line.Append(word);
            }

            yield return line.ToString();
        }
    }
}
