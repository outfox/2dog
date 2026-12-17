namespace twodog.cli;

/// <summary>One embedded guide, with a Claude skill file and an independently updatable AGENTS.md section.</summary>
internal sealed class AgentSkill(string name, string guideId, string description)
{
    internal string Name => name;
    internal string SkillFile => $".claude/skills/{name}/SKILL.md";
    internal string Begin => $"<!-- 2dog:{guideId} -->";
    private string End => $"<!-- /2dog:{guideId} -->";
    internal string Guide => field ??= ReadGuide(guideId);
    internal string Skill => $"---\nname: {name}\ndescription: {description}\n---\n\n{Guide}\n";

    private static string ReadGuide(string id)
    {
        using var stream = typeof(AgentSkill).Assembly.GetManifestResourceStream($"twodog.{id}.md")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n").Trim();
    }

    /// <summary>The project's AGENTS.md with the guide section added or replaced; everything else stays.</summary>
    internal string Section(string? existing)
    {
        var section = $"{Begin}\n{Guide}\n{End}\n";
        if (string.IsNullOrEmpty(existing)) return section;
        var start = existing.IndexOf(Begin, StringComparison.Ordinal);
        if (start < 0) return existing.TrimEnd() + "\n\n" + section;
        var end = existing.IndexOf(End, start, StringComparison.Ordinal);
        if (end < 0 || existing.AsSpan(start + Begin.Length, end - start - Begin.Length).Contains("<!-- 2dog:", StringComparison.Ordinal))
            throw new ToolException($"Incomplete {name} section in AGENTS.md. Check the {Begin} and {End} markers.");
        var after = end + End.Length;
        if (after < existing.Length && existing[after] == '\n') after++;
        return existing[..start] + section + existing[after..];
    }
}

internal static class SkillCommand
{
    internal static readonly AgentSkill General = new("2dog", "general-guide",
        "Use when creating or maintaining a Godot project with 2dog .NET hosts, adding platforms, running tests, " +
        "diagnosing build failures or aligning engine and SDK versions.");
    internal static readonly AgentSkill Repl = new("2dog-repl", "repl-guide",
        "Use when launching or sharing a live Godot editor or game through the 2dog REPL. Select a host and session, " +
        "inspect nodes, compare scenes, target window input, capture frames and hot reload scripts or resources.");
    private static readonly AgentSkill[] All = [General, Repl];
    internal static string Choices => string.Join(", ", All.Select(skill => skill.Name).Append("all"));

    internal static AgentSkill[] Select(string? name)
    {
        if (name is null) return [Repl];
        if (name == "all") return All;
        var match = All.FirstOrDefault(skill => skill.Name == name);
        if (match is null) throw new UsageException($"unknown skill set '{name}' (choose {Choices})", Verb.Skill);
        return [match];
    }

    public static int Run(SkillOptions options, Report report)
    {
        var dir = Path.GetFullPath(options.Path ?? Environment.CurrentDirectory);
        if (!Directory.Exists(dir)) throw new ToolException($"{dir} is not a directory");
        var actions = report.Actions = [];
        report.DryRun = options.DryRun ? true : null;
        if (options.Codex)
            Write(dir, "AGENTS.md", existing => options.Skills.Aggregate(existing ?? "", (text, skill) => skill.Section(text)),
                options.DryRun, actions);
        if (options.Claude || !options.Codex)
            foreach (var skill in options.Skills)
                Write(dir, skill.SkillFile, _ => skill.Skill, options.DryRun, actions);
        return ExitCodes.Ok;
    }

    private static void Write(string dir, string relative, Func<string?, string> content, bool dryRun, List<ReportAction> actions)
    {
        var path = Path.Combine(dir, relative);
        var existing = File.Exists(path) ? File.ReadAllText(path) : null;
        // Line endings are the working tree's business; compare the text alone.
        var text = content(existing?.ReplaceLineEndings("\n"));
        var status = existing is null ? "created" : existing.ReplaceLineEndings("\n") == text ? "unchanged" : "updated";
        if (status == "unchanged") Out.Skip($"{relative} is up to date");
        else if (dryRun) Out.Would($"{(existing is null ? "create" : "update")} {relative}");
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
            Out.Action($"{(existing is null ? "create" : "update")} {relative}");
        }
        actions.Add(new ReportAction("file", relative, dryRun && status != "unchanged" ? "planned" : status));
    }
}
