using Spectre.Console;

namespace twodog.cli;

/// <summary>
/// The interactive half of the tool: it only gathers the same values the flags carry, so every prompt has a
/// command-line equivalent and can be skipped entirely. Prompts render on the stdout console and honour Ctrl+C.
/// </summary>
internal static class Tui
{
    /// <summary>
    /// Whether prompting is possible at all; redirected input, CI or a non-interactive terminal falls back to flags.
    /// </summary>
    public static bool CanPrompt => Out.Mode.CanPrompt && Out.Console.Profile.Capabilities.Interactive;
    private static bool UseLists => !Out.Mode.Accessible && Out.Console.Profile.Capabilities.Ansi;
    private static int PageSize => Math.Clamp(Out.Console.Profile.Height - 5, 3, 18);

    /// <summary>Runs a prompt on the stdout console; Ctrl+C cancels it instead of killing the process mid-draw.</summary>
    private static T Ask<T>(IPrompt<T> prompt)
    {
        Out.TerminalDirty = true;
        return Out.Console.PromptAsync(prompt, Cancellation.Token).GetAwaiter().GetResult();
    }

    private static bool Confirm(string text, bool defaultValue = true)
    {
        Out.TerminalDirty = true;
        return Out.Console.ConfirmAsync(text, defaultValue, Cancellation.Token).GetAwaiter().GetResult();
    }

    public static void Header() => Out.Header();

    internal static string ShaderDrivers()
    {
        Out.Plain("Choose vulkan, d3d12, metal or webgpu per renderer. Example: forward_plus:vulkan+d3d12,mobile:metal");
        return Ask(new TextPrompt<string>("Shader selection (Enter to go back)").AllowEmpty()
            .Validate(value => value.Length == 0 || pck.ShaderBake.Parse(value) != null
                ? ValidationResult.Success() : ValidationResult.Error(pck.ShaderBake.Usage)));
    }

    internal static string Pick(string title, IEnumerable<string> values, Func<string, string>? label = null) =>
        PickStyled(title, values, key => Markup.Escape(label?.Invoke(key) ?? key));

    internal static string PickStyled(string title, IEnumerable<string> values, Func<string, string> row,
        bool search = false, string? columns = null)
    {
        var choices = values.ToArray();
        if (UseLists)
        {
            var heading = $"[bold]{Markup.Escape(title)}[/]  [grey]Arrows move, Enter selects[/]";
            if (columns != null) heading += $"\n[grey]    {Markup.Escape(columns)}[/]";
            var prompt = new SelectionPrompt<string>().Title(heading)
                .PageSize(Math.Max(3, PageSize - (columns == null ? 0 : 1) - (search ? 1 : 0)))
                .UseConverter(row).AddChoices(choices);
            if (!Out.Mode.NoColor) prompt.HighlightStyle(new Style(Color.Black, Color.Aqua, Decoration.Bold));
            if (search) prompt.EnableSearch().SearchPlaceholderText("[grey]Type to find a setting[/]");
            return Ask(prompt);
        }

        Out.Plain(title);
        if (columns != null) Out.Plain($"        {columns}");
        for (int i = 0; i < choices.Length; i++) Out.Plain($"  {i + 1,2}. {Markup.Remove(row(choices[i]))}");
        int index = Ask(new TextPrompt<int>("Choose a number")
            .Validate(n => n > 0 && n <= choices.Length ? ValidationResult.Success()
                : ValidationResult.Error($"Choose 1 to {choices.Length}")));
        return choices[index - 1];
    }

    internal static string[]? ChooseCommand()
    {
        var commands = CliTree.Root.Subcommands.Where(c => !c.Hidden).ToDictionary(c => c.Name);
        string Row(string key) => commands.TryGetValue(key, out var c) ? $"{key,-11} {c.Description}" : key;
        while (true)
        {
            var name = Pick($"2dog {ToolVersions.TwoDogVersion}  /  Choose a command", commands.Keys.Append("Exit"), Row);
            if (name == "Exit") return null;
            if (name == "help")
            {
                var topic = Pick("Command help", commands.Keys.Where(k => k != "help").Append("Back"), Row);
                if (topic != "Back") Usage.Print(CliTree.VerbNamed(topic), withHeader: false);
                continue;
            }
            if (name == "pack")
            {
                var file = Ask(new TextPrompt<string>("Path to .pck (Enter to go back):").AllowEmpty()).Trim().Trim('"');
                if (file.Length == 0) continue;
                return ["pack", "list", "--", file];
            }
            if (name == "skill")
            {
                var set = Pick("Install guides", ["2dog", "2dog-repl", "all", "Back"], key => key switch
                {
                    "2dog" => "2dog       Project setup, builds and tests",
                    "2dog-repl" => "2dog-repl  Live editor and game sessions",
                    "all" => "Both guides",
                    _ => key,
                });
                if (set == "Back") continue;
                var agent = Pick("Write to this directory", ["Codex", "Claude", "Both", "Back"]);
                if (agent == "Back" || !Confirm($"Install {set} for {agent} in {Markup.Escape(Environment.CurrentDirectory)}?", false)) continue;
                return agent == "Both" ? ["skill", "--set", set, "--codex", "--claude"] :
                    ["skill", "--set", set, "--" + agent.ToLowerInvariant()];
            }
            if (name == "repl")
            {
                var action = Pick("REPL", ["List running hosts", "Attach to a host", "Back"]);
                if (action == "Back") continue;
                return action == "List running hosts" ? ["repl", "hosts"] : ["repl"];
            }
            if (name is "configure" or "add" or "doctor" or "update" && !File.Exists("project.godot"))
            {
                var path = Ask(new TextPrompt<string>("Project directory (Enter to go back):").AllowEmpty()).Trim().Trim('"');
                if (path.Length == 0) continue;
                return [name, "--", path];
            }
            return [name];
        }
    }

    public static void ShowProject(ProjectContext project) =>
        Out.ProjectSummary(project.IsNew ? "new project" : "project", project.BaseName, project.Dir,
            project.ExistingHosts.Select(h => (h.Folder, h.Kind)));

    /// <summary>The project name for a new project. No silent rewriting: an
    /// answer sanitization would alter is rejected, like the folder prompts.</summary>
    public static string AskProjectName(string? suggestion)
    {
        var prompt = new TextPrompt<string>("Project name:")
            .Validate(value => Hosts.SanitizeName(value) is { } name && name == value.Trim()
                ? ValidationResult.Success()
                : ValidationResult.Error("[red]only letters, digits, '.' and '_', no C# keywords[/]"));
        if (Hosts.SanitizeName(suggestion) is { } valid) prompt.DefaultValue(valid);
        return Ask(prompt).Trim();
    }

    /// <summary>
    /// The interactive way out of the spaced-name refusal: explain, confirm, gather the new name. Null when the
    /// user declines (the caller then surfaces the manual checklist).
    /// </summary>
    public static string? OfferRename(SpacedNameException problem)
    {
        Out.Info($"[yellow]![/] The project's .NET name [bold]{Markup.Escape(problem.OldName)}[/] contains spaces.");
        Out.Info("[grey]  .NET publish silently drops such a project's NuGet packages from hosts that[/]");
        Out.Info("[grey]  reference it (dotnet/sdk bug), so the name must change before hosts are added.[/]");
        Out.Blank();
        if (!Confirm("Rename the project's .NET identity? (the Godot display name keeps its spaces)"))
            return null;

        var prompt = new TextPrompt<string>("New name:")
            .Validate(value => Hosts.SanitizeName(value) is { } name && name == value.Trim()
                ? ValidationResult.Success()
                : ValidationResult.Error("[red]only letters, digits, '.' and '_', no C# keywords[/]"));
        if (problem.Suggested is { } suggested) prompt.DefaultValue(suggested);
        var answer = Ask(prompt).Trim();
        Out.Blank();
        return answer;
    }

    /// <summary>Where a new project is created (relative paths are fine).</summary>
    public static string AskDirectory(string suggestion) =>
        Ask(new TextPrompt<string>("Directory:")
            .DefaultValue(suggestion)
            .Validate(value => string.IsNullOrWhiteSpace(value)
                ? ValidationResult.Error("[red]a directory is required[/]")
                : ValidationResult.Success()));

    /// <summary>Creating into a directory that already has files is fine, but worth a question.</summary>
    public static bool ConfirmNonEmptyDirectory(string dir) =>
        Confirm($"{Markup.Escape(dir)} is not empty - create the project alongside its files? (existing files are kept)",
            false);

    public static bool OfferWorkloadInstall(Workload workload) =>
        Confirm($"{workload.Id} is missing. Run '{workload.InstallCommand}' now?");

    public static bool OfferWorkloadUpdate() =>
        Confirm($"Run '{Workloads.UpdateCommand}' to check for and apply updates to all installed workloads for this SDK?",
            false);

    /// <summary>
    /// The host picker. Kinds the project already has start unchecked and pre-named so checking one adds a second
    /// host of that kind rather than colliding with the first. Accessible mode asks one yes/no question per kind.
    /// </summary>
    public static List<HostSpec> SelectHosts(ProjectContext project, IReadOnlyList<HostSpec> preselected)
    {
        var taken = new List<string>(project.TakenFolders);
        var choices = new List<HostChoice>();
        foreach (var kind in Hosts.All.OrderBy(Hosts.Group))
        {
            var chosen = preselected.FirstOrDefault(h => h.Kind == kind);
            var folder = chosen?.Folder ?? Hosts.AllocateFolder(kind, project.BaseName, taken);
            taken.Add(folder);
            choices.Add(new HostChoice(kind, folder, chosen != null,
                project.ExistingHosts.Any(h => h.Kind == kind)));
        }

        var selected = UseLists ? SelectFromList(choices) : SelectSequentially(choices);
        if (selected.Count == 0) return [];

        if (Confirm("Change the folder names?", false))
            RenameHosts(selected, project);

        return selected.Select(c => new HostSpec(c.Kind, c.Folder)).ToList();
    }

    private static List<HostChoice> SelectFromList(List<HostChoice> choices)
    {
        var prompt = new MultiSelectionPrompt<HostChoice>()
            .Title("Which [green]hosts[/] do you want?")
            .NotRequired()
            .PageSize(PageSize)
            .Mode(SelectionMode.Leaf)
            .InstructionsText("[grey](space toggles, enter accepts, nothing selected is fine)[/]")
            .UseConverter(Describe);
        foreach (var group in Enum.GetValues<HostGroup>())
        {
            var members = choices.Where(c => Hosts.Group(c.Kind) == group).ToList();
            if (members.Count > 0) prompt.AddChoiceGroup(HostChoice.GroupRow(group), members);
        }

        foreach (var choice in choices.Where(c => c.Selected)) prompt.Select(choice);

        var selected = Ask(prompt).Where(c => !c.IsGroup).ToList();
        Out.Blank();
        return selected;
    }

    public static void SelectBuildSettings(ProjectContext project, ScaffoldOptions options)
    {
        var defaults = new Dictionary<string, bool>();
        const string precision = "Double precision (--double-precision)";
        const string threads = "Web multithreading, experimental (--web-threads; requires COOP/COEP headers)";
        if (options.DoublePrecision is null) defaults.Add(precision, BuildSettings.IsDouble(project.Dir));
        // Per host: only the Web and Blazor hosts created now take it.
        if (options.WebThreads is null && options.Hosts.Any(h => Hosts.SupportsWebThreads(h.Kind)))
            defaults.Add(threads, false);
        if (defaults.Count == 0) return;

        List<string> selected;
        if (!UseLists)
            selected = defaults.Where(choice => Confirm(Markup.Escape(choice.Key) + "?", choice.Value))
                .Select(choice => choice.Key).ToList();
        else
        {
            var prompt = new MultiSelectionPrompt<string>()
                .Title("Build options")
                .NotRequired()
                .InstructionsText("[grey](space toggles, enter accepts)[/]")
                .UseConverter(Markup.Escape);
            prompt.AddChoices(defaults.Keys);
            foreach (var choice in defaults.Where(choice => choice.Value)) prompt.Select(choice.Key);
            selected = Ask(prompt);
        }
        if (defaults.TryGetValue(precision, out var wasDouble) && selected.Contains(precision) != wasDouble)
            options.DoublePrecision = selected.Contains(precision);
        if (defaults.TryGetValue(threads, out var wasThreaded) && selected.Contains(threads) != wasThreaded)
            options.WebThreads = selected.Contains(threads);
        Out.Blank();
    }

    private static List<HostChoice> SelectSequentially(List<HostChoice> choices)
    {
        Out.Info("Which hosts do you want? One yes/no question per kind.");
        var selected = new List<HostChoice>();
        var n = 0;
        foreach (var choice in choices)
        {
            var second = choice.KindPresent ? ", a second one" : "";
            var question = $"{++n}. {Hosts.Label(choice.Kind)} ({Hosts.Blurb(choice.Kind)}) as {choice.Folder}{second}?";
            if (Confirm(Markup.Escape(question), choice.Selected)) selected.Add(choice);
        }

        Out.Blank();
        return selected;
    }

    private static void RenameHosts(IReadOnlyList<HostChoice> selected, ProjectContext project)
    {
        var taken = new List<string>(project.TakenFolders);
        foreach (var choice in selected)
        {
            var others = taken.Concat(selected.Where(c => c != choice).Select(c => c.Folder)).ToList();
            choice.Folder = Ask(new TextPrompt<string>($"  {Hosts.Label(choice.Kind)} folder:")
                .DefaultValue(choice.Folder)
                .Validate(value => Validate(value, others)));
        }

        Out.Blank();
    }

    private static ValidationResult Validate(string value, List<string> taken)
    {
        var name = Hosts.SanitizeName(value);
        if (name is null) return ValidationResult.Error("[red]needs at least one letter or digit[/]");
        if (name != value.Trim())
            return ValidationResult.Error("[red]only letters, digits, '.' and '_', no C# keywords[/]");
        return taken.Contains(name, StringComparer.OrdinalIgnoreCase)
            ? ValidationResult.Error("[red]that folder is already taken[/]")
            : ValidationResult.Success();
    }

    private static string Describe(HostChoice choice)
    {
        if (choice.IsGroup) return $"[grey]{choice.Folder}[/]";
        var suffix = choice.KindPresent ? " [yellow](adds a second one)[/]" : "";
        return $"[bold]{Hosts.Label(choice.Kind),-14}[/] {Markup.Escape(choice.Folder)}  " +
               $"[grey]{Hosts.Blurb(choice.Kind)}[/]{suffix}";
    }

    /// <summary>
    /// doctor's checklist of fixes: safe ones start checked, announced ones unchecked and tagged. Accessible mode
    /// asks one yes/no question per fix.
    /// </summary>
    public static List<Fix> SelectFixes(IReadOnlyList<Fix> fixes)
    {
        if (fixes.Count == 0) return [];
        Out.Blank();
        if (!UseLists)
        {
            var chosen = new List<Fix>();
            var n = 0;
            foreach (var fix in fixes)
                if (Confirm(Markup.Escape($"{++n}. {fix.Description} ({Tag(fix)})?"), fix.Class == FixClass.Safe)) chosen.Add(fix);
            Out.Blank();
            return chosen;
        }

        var prompt = new MultiSelectionPrompt<Fix>()
            .Title("Apply fixes?")
            .NotRequired()
            .PageSize(PageSize)
            .InstructionsText("[grey]Space toggles, Enter accepts. Announced fixes rewrite or replace files.[/]")
            .UseConverter(fix => $"{Markup.Escape(fix.Description)}  [grey]({Tag(fix)})[/]");
        prompt.AddChoices(fixes);
        foreach (var fix in fixes.Where(f => f.Class == FixClass.Safe)) prompt.Select(fix);
        var selected = Ask(prompt);
        Out.Blank();
        return selected;

        static string Tag(Fix fix) => fix.Class == FixClass.Safe ? "safe" : "announced";
    }

    /// <summary>Shows the plan and asks whether to apply it.</summary>
    public static bool ConfirmPlan(IReadOnlyList<ActionReport> plan)
    {
        Out.Plan(plan);
        return Confirm($"Apply {DoctorRenderer.Plural(plan.Count, "change")}?");
    }

    private sealed class HostChoice(HostKind kind, string folder, bool selected, bool kindPresent)
    {
        public HostKind Kind { get; } = kind;
        public string Folder { get; set; } = folder;
        public bool Selected { get; } = selected;

        /// <summary>The project already has a host of this kind.</summary>
        public bool KindPresent { get; } = kindPresent;

        /// <summary>A group header row in the picker, never a host.</summary>
        public bool IsGroup { get; private init; }

        public static HostChoice GroupRow(HostGroup group) => new(HostKind.Desktop, group switch
        {
            HostGroup.Generic => "generic",
            HostGroup.Desktop => "desktop",
            HostGroup.Browser => "browser",
            HostGroup.Mobile => "mobile",
            HostGroup.Testing => "testing",
            _ => throw new ArgumentOutOfRangeException(nameof(group)),
        }, false, false) { IsGroup = true };
    }
}
