using System.CommandLine;

namespace twodog.cli;

/// <summary>
/// The command tree, the single source of truth for verbs, options and their help text: CommandLine parses with it,
/// Usage renders from it, and the docs drift test locks the documentation against it.
/// </summary>
internal static class CliTree
{
    public static readonly ParserConfiguration Configuration = new()
    {
        // No @file expansion (an argument starting with @ stays literal) and no -yv style flag bundling.
        ResponseFileTokenReplacer = null,
        EnablePosixBundling = false,
    };

    /// <summary>
    /// The host folder value standing for "pick a free name". The command-line pre-pass gives a bare host flag this
    /// value: System.CommandLine drops empty option values and would swallow the next token instead.
    /// </summary>
    public const string AnyFolder = "*";

    // Global options, valid under every verb.
    public static readonly Option<bool> HelpOption = new("--help", "-h")
        { Recursive = true, Description = "Show help; after a verb, the help for that verb" };

    public static readonly Option<bool> VersionOption = new("--version")
    {
        Recursive = true,
        Description = "Print tool and package versions; under dnx use '2dog version' (dnx consumes --version " +
                      "itself; to pin the tool version: 'dnx 2dog@<version>')",
    };

    public static readonly Option<string?> Pin = new("--pin")
        { Recursive = true, Hidden = true, Arity = ArgumentArity.ZeroOrOne };

    public static readonly Option<bool> Yes = new("--yes", "-y", "--non-interactive", "--no-input")
        { Recursive = true, Description = "Do not prompt; take the flags and defaults (also --non-interactive, --no-input)" };

    public static readonly Option<bool> Verbose = new("--verbose", "-v")
    {
        Recursive = true,
        Description = "Extra detail on stderr: subprocess command lines and their output, stack traces",
    };

    // Output options: how things are printed, never what is done.
    public static readonly Option<bool> Json = new("--json")
        { Recursive = true, Description = "Machine-readable output: one JSON document on stdout, nothing else; implies --yes" };

    public static readonly Option<bool> Quiet = new("--quiet", "-q")
        { Recursive = true, Description = "Results and problems only: no header, plan, progress or next steps" };

    public static readonly Option<bool> PlainOption = new("--plain")
        { Recursive = true, Description = "No colour, no cursor movement, ASCII markers (also TERM=dumb)" };

    public static readonly Option<bool> NoColor = new("--no-color")
        { Recursive = true, Description = "No colour (also the NO_COLOR environment variable)" };

    public static readonly Option<bool> Accessible = new("--accessible")
    {
        Recursive = true,
        Description = "Numbered choices and yes/no prompts without animation (also TWODOG_ACCESSIBLE=1)",
    };

    /// <summary>The output options, in help order.</summary>
    public static readonly Option[] OutputOptions = [Json, Quiet, PlainOption, NoColor, Accessible, Verbose];

    // Scaffolding options.
    public static readonly Option<string> Name = new("--name", "-n")
    {
        HelpName = "name",
        Description = "Project name (new) or base name override (letters, digits, '.' and '_' survive, '-' becomes " +
                      "'_'; adjustments are announced)",
    };

    public static readonly Option<string> Rename = new("--rename")
    {
        HelpName = "NewName",
        Description = "Fix a project whose .NET name contains spaces (breaks publish): renames the csproj, sets " +
                      "assembly_name, repoints the solution. add only, before any hosts exist",
    };

    public static readonly Option<string> Output = new("--output", "-o")
        { HelpName = "dir", Description = "Directory for a new project" };

    public static readonly Option<bool> DryRun = new("--dry-run")
        { Description = "Print planned actions without changing anything" };

    public static readonly Option<bool> Force = new("--force")
        { Description = "Overwrite files that already exist (never deletes)" };

    public static readonly Option<bool> NoRestore = new("--no-restore")
        { Description = "Skip the final 'dotnet restore'" };

    public static readonly Option<bool> DoublePrecision = new("--double-precision")
        { Description = "Use double precision bindings and natives for the game and all hosts (false selects single precision)" };

    public static readonly Option<bool> WebThreads = new("--web-threads")
        { Description = "Enable experimental multithreading for Web and Blazor hosts (requires COOP/COEP headers)" };

    /// <summary>Parsed as text: a malformed number gets its own message instead of "requires a value".</summary>
    public static readonly Option<string> DotNetVersion = new("--dotnet")
    {
        HelpName = "10|11",
        Description = "Target .NET 10 or 11 for the game and all hosts (new projects default to 10)",
    };

    public static readonly Option<bool> InstallWasmTools = new("--install-wasm-tools")
        { Description = "Install missing wasm-tools for Web, WebXR or Blazor hosts without prompting" };

    public static readonly Option<bool> InstallAndroidWorkload = new("--install-android-workload")
        { Description = "Install the missing android workload for Android hosts without prompting" };

    public static readonly Option<bool> UpdateWorkloads = new("--update-workloads")
        { Description = "Install missing workloads the hosts need, then update all installed workloads for the project's SDK" };

    public static readonly Option<bool> AllowDirty = new("--allow-dirty")
        { Description = "Update although the git working tree has uncommitted changes" };

    /// <summary>Rejected with an explanation: the running tool's versions are the only target.</summary>
    public static readonly Option<string?> To = new("--to") { Hidden = true, Arity = ArgumentArity.ZeroOrOne };

    // Doctor options.
    public static readonly Option<bool> Fix = new("--fix")
        { Description = "Apply the safe fixes, then check again" };

    public static readonly Option<bool> FixAll = new("--fix-all")
        { Description = "Also apply announced fixes, including missing workload installation" };

    /// <summary>Optional value: the pre-pass gives a bare --build the AnyFolder sentinel, meaning the default target.</summary>
    public static readonly Option<string[]> Build = new("--build")
    {
        Arity = ArgumentArity.OneOrMore,
        AllowMultipleArgumentsPerToken = false,
        HelpName = "target",
        Description = "Build the solution, or a host folder or project, and explain known failures",
    };

    public static readonly Option<string> BuildConfiguration = new("--configuration", "-c")
        { HelpName = "Cfg", Description = "Configuration for --build (default Debug) or --show (default Release)" };

    public static readonly Option<string> Log = new("--log")
        { HelpName = "file", Description = "Only explain an existing build, restore or runtime log ('-' reads stdin)" };

    public static readonly Option<bool> Offline = new("--offline")
        { Description = "Skip the nuget.org check" };

    public static readonly Option<string[]> Ignore = new("--ignore")
    {
        Arity = ArgumentArity.OneOrMore,
        AllowMultipleArgumentsPerToken = false,
        HelpName = "id",
        Description = "Drop a finding by id (repeatable; --list-checks shows the ids)",
    };

    public static readonly Option<bool> Strict = new("--strict")
        { Description = "Warnings count as findings for the exit code" };

    public static readonly Option<bool> ListChecks = new("--list-checks")
        { Description = "List every check and build-log signature" };

    // REPL options.
    public static readonly Option<string> ReplSession = new("--session", "-s")
    {
        HelpName = "name",
        Description = "Run in a named session: variables, the selected node and worlds persist between calls until " +
                      "'2dog repl close'. Without it, each call gets a fresh session",
    };

    /// <summary>Parsed as text: a malformed number gets its own message instead of "requires a value".</summary>
    public static readonly Option<string> ReplTimeout = new("--timeout")
        { HelpName = "seconds", Description = "Cancel the submission after this many seconds (exit code 124); the session survives" };

    public static readonly Option<string> SkillSet = new("--set")
        { HelpName = "name", Description = $"Choose {SkillCommand.Choices} (default 2dog-repl)" };

    public static readonly Option<bool> SkillClaude = new("--claude")
        { Description = "Write a SKILL.md per skill under .claude/skills/ for Claude Code (the default)" };

    public static readonly Option<bool> SkillCodex = new("--codex")
        { Description = "Write a marked section per skill in AGENTS.md for Codex and other agents" };

    public static readonly Option<bool> ReplStrict = new("--strict")
        { Description = "Godot errors and warnings logged by a submission fail it (exit code 3)" };

    public static readonly Option<string> ReplPipe = new("--pipe")
    {
        Recursive = true,
        HelpName = "name",
        Description = "The REPL host to use, by its pipe name, when several are running",
    };

    /// <summary>Flags whose value is optional; the pre-pass attaches or invents one.</summary>
    public static IEnumerable<Option> OptionalValueOptions => HostOptions.Values.Cast<Option>().Append(Build);

    /// <summary>The value of an optional-value flag as the user meant it: null when the pre-pass invented it.</summary>
    public static string? OptionalValue(string value) => value == AnyFolder ? null : value;

    /// <summary>One repeatable option per host kind; each value is a folder name or <see cref="AnyFolder"/>.</summary>
    public static readonly IReadOnlyDictionary<HostKind, Option<string[]>> HostOptions =
        Hosts.All.ToDictionary(k => k, HostOption);

    /// <summary>--no-&lt;host&gt; per kind; only the default-set kinds are advertised, the rest parse but are no-ops.</summary>
    public static readonly IReadOnlyDictionary<HostKind, Option<bool>> NoHostOptions =
        Hosts.All.ToDictionary(k => k, NoHostOption);

    // Arguments.
    public static readonly Argument<string?> NewNameArg = new("Name") { Arity = ArgumentArity.ZeroOrOne };
    public static readonly Argument<string?> NewDirArg = new("dir") { Arity = ArgumentArity.ZeroOrOne };
    public static readonly Argument<string?> ProjectPathArg = new("path") { Arity = ArgumentArity.ZeroOrOne };
    public static readonly Argument<string> PackFileArg = new("pck");
    public static readonly Argument<string?> HelpVerbArg = new("verb") { Arity = ArgumentArity.ZeroOrOne };
    public static readonly Argument<string[]> ReplCodeArg = new("code") { Arity = ArgumentArity.ZeroOrMore };
    public static readonly Argument<string> ReplSessionArg = new("session");

    // Verbs.
    public static readonly Command New = new("new", "Create a new Godot project with 2dog hosts");
    public static readonly Command Add = new("add", "Add hosts to an existing Godot project");
    public static readonly Command Configure = new("configure", "Inspect or change settings for a host or the game");
    public static readonly Option<bool> Reset = new("--reset") { Description = "Remove configure overrides for the selected scope" };
    public static readonly Option<bool> Show = new("--show") { Description = "Show current settings without editing" };
    public static readonly Command Update = new("update", "Update a project's 2dog packages to this tool's versions");
    public static readonly Command Doctor = new("doctor", "Check the project and machine, then offer fixes");
    public static readonly Command Pack = new("pack", "Inspect exported .pck files (no engine needed)");
    public static readonly Command PackList = new("list", "List a .pck's contents by size (no engine needed)");
    public static readonly Command Repl = new("repl", "Attach this terminal to a running REPL host");
    public static readonly Command ReplExec = new("exec", "Run C# and node commands in a running REPL host");
    public static readonly Command ReplHosts = new("hosts", "List local REPL pipes, processes and projects");
    public static readonly Command ReplRestart = new("restart", "Restart Godot and discard all sessions on --pipe NAME");
    public static readonly Command ReplQuit = new("quit", "Shut down the host on --pipe NAME for everyone");
    public static readonly Command ReplSessions = new("sessions", "List a REPL host's named sessions");
    public static readonly Command ReplClose = new("close", "Close a named REPL session and its worlds");
    public static readonly Command Skill = new("skill", "Install project and live REPL guides for coding agents");
    public static readonly Command VersionCommand = new("version", "Print tool and package versions");
    public static readonly Command HelpCommand = new("help", "Browse commands and options");
    public static readonly RootCommand Root = new("2dog");

    /// <summary>A verb with operations that also does something by itself (2dog repl attaches a terminal).</summary>
    public static bool RunsWithoutOperation(Command command) => command == Repl;

    static CliTree()
    {
        // The built-in --help/--version actions print System.CommandLine's own help; ours render through Usage.
        foreach (var option in Root.Options.ToList()) Root.Options.Remove(option);
        foreach (var option in new Option[] { Yes, VersionOption, HelpOption, Pin }.Concat(OutputOptions)) Root.Options.Add(option);

        New.Arguments.Add(NewNameArg);
        New.Arguments.Add(NewDirArg);
        New.Options.Add(Name);
        New.Options.Add(Output);
        New.Options.Add(DotNetVersion);

        Add.Arguments.Add(ProjectPathArg);
        Add.Options.Add(Name);
        Add.Options.Add(Rename);

        foreach (var command in new[] { New, Add })
        {
            foreach (var kind in Hosts.All) command.Options.Add(HostOptions[kind]);
            foreach (var kind in Hosts.All) command.Options.Add(NoHostOptions[kind]);
            foreach (var option in new Option[] { DryRun, Force, NoRestore, DoublePrecision, WebThreads, InstallWasmTools, InstallAndroidWorkload })
                command.Options.Add(option);
        }

        Configure.Arguments.Add(ProjectPathArg);
        foreach (var option in new Option[] { Show, Reset, DryRun, BuildConfiguration, DotNetVersion, DoublePrecision, WebThreads }.Concat(HostSettings.All.Select(s => s.Option)))
            Configure.Options.Add(option);

        Update.Arguments.Add(ProjectPathArg);
        foreach (var option in new Option[] { DotNetVersion, DryRun, NoRestore, AllowDirty, To, InstallWasmTools, InstallAndroidWorkload, UpdateWorkloads })
            Update.Options.Add(option);

        Doctor.Arguments.Add(ProjectPathArg);
        foreach (var option in new Option[]
                 {
                     Fix, FixAll, Build, BuildConfiguration, Log, Offline, Ignore, Strict, ListChecks, InstallWasmTools,
                     InstallAndroidWorkload,
                 })
            Doctor.Options.Add(option);

        PackList.Arguments.Add(PackFileArg);
        Pack.Subcommands.Add(PackList);
        HelpCommand.Arguments.Add(HelpVerbArg);

        Repl.Options.Add(ReplPipe);
        ReplExec.Arguments.Add(ReplCodeArg);
        ReplExec.Options.Add(ReplSession);
        ReplExec.Options.Add(ReplTimeout);
        ReplExec.Options.Add(ReplStrict);
        ReplClose.Arguments.Add(ReplSessionArg);
        foreach (var command in new[] { ReplHosts, ReplExec, ReplSessions, ReplClose, ReplRestart, ReplQuit }) Repl.Subcommands.Add(command);
        // Never invoked (Program dispatches); without an action the parser demands an operation.
        Repl.SetAction(_ => 0);

        Skill.Arguments.Add(ProjectPathArg);
        foreach (var option in new Option[] { SkillSet, SkillClaude, SkillCodex, DryRun }) Skill.Options.Add(option);

        foreach (var command in new[] { New, Add, Configure, Doctor, Update, Pack, Repl, Skill, VersionCommand, HelpCommand }) Root.Subcommands.Add(command);
    }

    private static Option<string[]> HostOption(HostKind kind)
    {
        var option = new Option<string[]>(Hosts.Flag(kind))
        {
            Arity = ArgumentArity.OneOrMore,
            AllowMultipleArgumentsPerToken = false,
            HelpName = "folder",
            Description = Hosts.HelpText(kind),
        };
        foreach (var alias in Hosts.FlagAliases(kind)) option.Aliases.Add(alias);
        return option;
    }

    private static Option<bool> NoHostOption(HostKind kind)
    {
        var option = new Option<bool>(Hosts.NoFlag(kind))
        {
            Hidden = !Hosts.InDefaultSet(kind),
            Description = "Leave a host out of the default set",
        };
        if (kind == HostKind.Tests) option.Aliases.Add("--no-tests");
        return option;
    }

    public static Verb? VerbOf(Command command)
    {
        if (command == New) return Verb.New;
        if (command == Add) return Verb.Add;
        if (command == Configure) return Verb.Configure;
        if (command == Doctor) return Verb.Doctor;
        if (command == Update) return Verb.Update;
        if (command == Pack || command == PackList) return Verb.Pack;
        if (command == Repl || command.Parents.Contains(Repl)) return Verb.Repl;
        if (command == Skill) return Verb.Skill;
        if (command == VersionCommand) return Verb.Version;
        if (command == HelpCommand) return Verb.Help;
        return null;
    }

    public static Command? CommandOf(Verb verb) => verb switch
    {
        Verb.New => New,
        Verb.Add => Add,
        Verb.Configure => Configure,
        Verb.Doctor => Doctor,
        Verb.Update => Update,
        Verb.Pack => Pack,
        Verb.Repl => Repl,
        Verb.Skill => Skill,
        Verb.Version => VersionCommand,
        Verb.Help => HelpCommand,
        _ => null,
    };

    /// <summary>The verb a user-typed name or alias means, or null.</summary>
    public static Verb? VerbNamed(string name) =>
        Root.Subcommands.FirstOrDefault(c => c.Name == name || c.Aliases.Contains(name)) is { } command
            ? VerbOf(command)
            : null;

    public static IEnumerable<string> VerbNames =>
        Root.Subcommands.SelectMany(c => c.Aliases.Prepend(c.Name));

    /// <summary>
    /// The verb path the leading tokens name (root first) and the index of the first token past it. Options valid at
    /// each level are stepped over on the way (`2dog --json add`), with their detached value when they take one.
    /// </summary>
    public static (List<Command> Path, int Consumed) Resolve(IReadOnlyList<string> args)
    {
        var path = new List<Command> { Root };
        var i = 0;
        for (; i < args.Count; i++)
        {
            var arg = args[i];
            if (SubcommandOf(path[^1], arg) is { } sub)
            {
                path.Add(sub);
                continue;
            }

            if (arg == "--" || arg.Length < 2 || !arg.StartsWith('-')) break;
            var name = arg.Split(['=', ':'], 2)[0];
            var option = OptionsOf(path).FirstOrDefault(o => NamesOf(o).Contains(name, StringComparer.Ordinal));
            if (option is null) break;
            // Same rule as the parser: a following token is the option's value unless it is a flag or a verb.
            if (name == arg && option.Arity.MaximumNumberOfValues > 0 && i + 1 < args.Count
                && !args[i + 1].StartsWith('-') && SubcommandOf(path[^1], args[i + 1]) is null)
                i++;
        }

        return (path, i);
    }

    private static Command? SubcommandOf(Command command, string token) =>
        command.Subcommands.FirstOrDefault(c => c.Name == token || c.Aliases.Contains(token));

    /// <summary>The options a command accepts: its own plus the recursive ones of its ancestors.</summary>
    public static IEnumerable<Option> OptionsOf(IReadOnlyList<Command> path) =>
        path[^1].Options.Concat(path.Take(path.Count - 1).SelectMany(c => c.Options.Where(o => o.Recursive)));

    public static IEnumerable<Option> AllOptions => Commands.SelectMany(c => c.Options).Distinct();

    public static IEnumerable<Command> Commands => Walk(Root);

    private static IEnumerable<Command> Walk(Command command)
    {
        yield return command;
        foreach (var sub in command.Subcommands)
        foreach (var nested in Walk(sub))
            yield return nested;
    }

    /// <summary>Every spelling of an option: its name and its aliases.</summary>
    public static IEnumerable<string> NamesOf(Option option) => option.Aliases.Prepend(option.Name);

    public static HostKind? HostKindOf(Option option)
    {
        foreach (var (kind, candidate) in HostOptions)
            if (ReferenceEquals(candidate, option))
                return kind;
        return null;
    }

    /// <summary>The host kind a flag spelling (name or alias) selects, or null.</summary>
    public static HostKind? HostKindOfFlag(string flag)
    {
        foreach (var (kind, option) in HostOptions)
            if (NamesOf(option).Contains(flag, StringComparer.Ordinal))
                return kind;
        return null;
    }

    public static bool IsHostOption(Option option) =>
        HostKindOf(option) != null || NoHostOptions.Values.Any(o => ReferenceEquals(o, option));

    /// <summary>The label a verb table row shows: the verb and its positional arguments.</summary>
    public static string Signature(Command command, string? name = null)
    {
        var parts = new List<string> { name ?? command.Name };
        parts.AddRange(command.Arguments.Select(a =>
            a.Arity.MinimumNumberOfValues == 0 ? $"[{a.Name}]" : $"<{a.Name}>"));
        return string.Join(' ', parts);
    }
}
