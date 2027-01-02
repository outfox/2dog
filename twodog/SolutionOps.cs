using System.Text.RegularExpressions;

namespace twodog.cli;

/// <summary>
/// Solution handling: reuse the single solution at the Godot project root (Godot errors when more than one solution
/// at res:// contains the game project, so never add a second), or create one.
/// </summary>
internal static class SolutionOps
{
    /// <summary>
    /// The solution to use: an existing root sln/slnx (preferring one referencing the Godot csproj), or the path
    /// a new one should be created at. Throws on ambiguity.
    /// </summary>
    public static (string Path, bool Exists) Locate(string projectDir, string baseName)
    {
        // The directory itself may still be part of the plan (`2dog new`).
        var solutions = Directory.Exists(projectDir)
            ? Directory.EnumerateFiles(projectDir, "*.sln").Concat(Directory.EnumerateFiles(projectDir, "*.slnx")).ToList()
            : [];

        switch (solutions.Count)
        {
            case 0:
                return (Path.Combine(projectDir, baseName + ".sln"), false);
            case 1:
                return (solutions[0], true);
        }

        // Same disambiguation Godot applies: the sln containing the project.
        var containing = solutions
            .Where(s => ContainsProject(s, $"{baseName}.csproj"))
            .ToList();
        if (containing.Count == 1) return (containing[0], true);

        throw new ToolException(
            $"Multiple solutions found in {projectDir} ({string.Join(", ", solutions.Select(Path.GetFileName))}); " +
            "the Godot editor requires exactly one solution containing the game project at the project root. " +
            "Remove the extras and re-run.");
    }

    public static void CreateSolution(string solutionPath)
    {
        if (!solutionPath.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("New 2dog solutions must use the .slnx format.", nameof(solutionPath));

        // Editor is 2dog's own build type (editor-variant natives); declaring it makes `dotnet build -c Editor`
        // work across the solution, matching `dotnet new 2dog` output.
        File.WriteAllText(solutionPath,
            """
            <Solution>
              <Configurations>
                <BuildType Name="Debug" />
                <BuildType Name="Editor" />
                <BuildType Name="Release" />
              </Configurations>
            </Solution>
            """ + Environment.NewLine);
    }

    /// <summary>Backs up a classic solution, converts it to .slnx, then removes the old file.</summary>
    public static void MigrateToSlnx(string classicSolutionPath)
    {
        if (!classicSolutionPath.EndsWith(".sln", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Only classic .sln files can be migrated.", nameof(classicSolutionPath));

        var slnxPath = Path.ChangeExtension(classicSolutionPath, ".slnx");
        if (File.Exists(slnxPath))
            throw new ToolException($"Cannot migrate {Path.GetFileName(classicSolutionPath)} because {Path.GetFileName(slnxPath)} already exists.");

        // Match Godot's .old / .old.1 naming, without ever overwriting an earlier backup.
        var backupBase = classicSolutionPath + ".old";
        var backupPath = backupBase;
        for (var number = 1; File.Exists(backupPath) || Directory.Exists(backupPath); number++)
            backupPath = $"{backupBase}.{number}";
        File.Copy(classicSolutionPath, backupPath, overwrite: false);
        Out.Note($"saved solution backup: {Path.GetFileName(backupPath)}");

        Run(Path.GetDirectoryName(classicSolutionPath)!, $"migrating {Path.GetFileName(classicSolutionPath)}",
            "sln", classicSolutionPath, "migrate");
        if (!File.Exists(slnxPath))
            throw new ToolException($"Migration did not create {Path.GetFileName(slnxPath)}.");

        File.Delete(classicSolutionPath);
    }

    public static void AddProjects(string solutionPath, IEnumerable<string> projectPaths)
    {
        var projects = projectPaths.ToList();
        if (projects.Count == 0) return;

        // .slnx is a small XML file: edit it directly instead of spawning `dotnet sln add` on every scaffold.
        if (solutionPath.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))
        {
            AddProjectsToSlnx(solutionPath, projects);
            return;
        }

        // `dotnet sln add` is idempotent and handles classic .sln files.
        // Every project is listed: with references followed, the .NET 11 SDK fails on a project it already added itself.
        var args = new List<string> { "sln", solutionPath, "add", "--include-references", "false" };
        args.AddRange(projects);
        Run(Path.GetDirectoryName(solutionPath)!, $"updating {Path.GetFileName(solutionPath)}", args.ToArray());
    }

    private static void AddProjectsToSlnx(string solutionPath, List<string> projectPaths)
    {
        var text = File.ReadAllText(solutionPath);
        var newLine = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var doc = System.Xml.Linq.XDocument.Parse(text, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        var root = doc.Root ?? throw new ToolException($"Invalid solution file: {solutionPath}");
        var solutionDir = Path.GetDirectoryName(Path.GetFullPath(solutionPath))!;
        var solutionBuildTypes = root.Element("Configurations")?.Elements("BuildType")
            .Select(e => (string?)e.Attribute("Name"))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Cast<string>()
            .ToList() ?? [];
        var existingPaths = root.Descendants("Project")
            .Select(e => ((string?)e.Attribute("Path"))?.Replace('\\', '/'))
            .Where(p => p is not null)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var additions = new System.Text.StringBuilder();
        foreach (var project in projectPaths)
        {
            var fullPath = Path.GetFullPath(project, solutionDir);
            var relPath = Path.GetRelativePath(solutionDir, fullPath).Replace('\\', '/');
            if (!existingPaths.Add(relPath)) continue;

            var escapedPath = System.Security.SecurityElement.Escape(relPath)!;
            var projectConfigs = ReadProjectConfigurations(fullPath);
            var defaultConfig = projectConfigs[0];
            var mappings = new List<(string Solution, string Project)>();
            foreach (var buildType in solutionBuildTypes)
            {
                if (projectConfigs.Contains(buildType, StringComparer.OrdinalIgnoreCase)) continue;
                var target = string.Equals(buildType, "ExportRelease", StringComparison.OrdinalIgnoreCase)
                             && projectConfigs.Contains("Release", StringComparer.OrdinalIgnoreCase)
                    ? "Release"
                    : defaultConfig;
                mappings.Add((buildType, target));
            }

            if (mappings.Count == 0)
            {
                additions.Append($"  <Project Path=\"{escapedPath}\" />{newLine}");
            }
            else
            {
                additions.Append($"  <Project Path=\"{escapedPath}\">{newLine}");
                foreach (var (sol, proj) in mappings)
                    additions.Append($"    <BuildType Solution=\"{sol}|*\" Project=\"{proj}\" />{newLine}");
                additions.Append($"  </Project>{newLine}");
            }
        }

        if (additions.Length == 0) return;
        var closeIndex = text.LastIndexOf("</Solution>", StringComparison.OrdinalIgnoreCase);
        if (closeIndex < 0) throw new ToolException($"Invalid solution file: {solutionPath}");
        File.WriteAllText(solutionPath, text[..closeIndex] + additions + text[closeIndex..]);
    }

    private static List<string> ReadProjectConfigurations(string csprojPath)
    {
        if (!File.Exists(csprojPath)) return ["Debug", "Release"];
        var content = File.ReadAllText(csprojPath);
        List<string> defaults = ["Debug", "Release"];
        List<string> result;
        var match = Regex.Match(content, "<Configurations>(?<c>[^<]*)</Configurations>");
        if (!match.Success)
        {
            result = new List<string>(defaults);
        }
        else
        {
            var raw = match.Groups["c"].Value;
            var tokens = raw.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var inherits = tokens.Any(t => t.Contains("$(", StringComparison.Ordinal));
            result = inherits ? new List<string>(defaults) : new List<string>();
            foreach (var token in tokens)
            {
                if (token.Contains("$(", StringComparison.Ordinal)) continue;
                if (!result.Contains(token, StringComparer.OrdinalIgnoreCase)) result.Add(token);
            }
            if (result.Count == 0) result = new List<string>(defaults);
        }

        // Match MSBuild's configuration discovery: conditions comparing $(Configuration) introduce that configuration.
        foreach (Match cond in Regex.Matches(content, "'\\$\\(Configuration\\)'\\s*==\\s*'(?<cfg>[^'$]+)'", RegexOptions.IgnoreCase))
        {
            var cfg = cond.Groups["cfg"].Value.Trim();
            if (cfg.Length > 0 && !result.Contains(cfg, StringComparer.OrdinalIgnoreCase)) result.Add(cfg);
        }
        return result;
    }

    /// <summary>
    /// `dotnet sln add` maps solution build types a project lacks onto its first one, so Godot's ExportRelease
    /// builds new hosts and tests in Debug. Point it at Release for the given projects when they have one.
    /// </summary>
    internal static void MapExportReleaseToRelease(string solutionPath, IEnumerable<string> projectPaths)
    {
        var text = File.ReadAllText(solutionPath);
        var updated = text;
        var solutionDir = Path.GetDirectoryName(Path.GetFullPath(solutionPath))!;
        foreach (var project in projectPaths)
        {
            var fullPath = Path.GetFullPath(project, solutionDir);
            if (!HasReleaseConfiguration(fullPath)) continue;
            var path = SlnxPathPattern(Path.GetRelativePath(solutionDir, fullPath));
            updated = Regex.Replace(updated, $"(<Project Path=\"{path}\"\\s*>(?:(?!</Project>).)*?" +
                "<BuildType\\s+Solution=\"ExportRelease\\|\\*\"\\s+Project=\")Debug\"",
                "$1Release\"", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        }
        if (updated != text) File.WriteAllText(solutionPath, updated);
    }

    // SDK projects have Debug and Release unless <Configurations> says otherwise; an MSBuild expression such as
    // $(Configurations) may keep them, so it counts as having Release.
    private static bool HasReleaseConfiguration(string csprojPath)
    {
        if (!File.Exists(csprojPath)) return false;
        var match = Regex.Match(File.ReadAllText(csprojPath), "<Configurations>(?<c>[^<]*)</Configurations>");
        return !match.Success || match.Groups["c"].Value.Split(';')
            .Any(c => c.Trim() == "Release" || c.Contains("$(", StringComparison.Ordinal));
    }

    /// <summary>Whether the solution already references the given project file name.</summary>
    public static bool ContainsProject(string solutionPath, string projectFileName) =>
        File.Exists(solutionPath) &&
        ProjectModel.NamesProject(File.ReadAllText(solutionPath), projectFileName);

    /// <summary>
    /// Points a solution's root game project entries at a renamed csproj (--rename fix). Textual on purpose: the
    /// game csproj sits at the solution root, so its reference is just the file name. Returns whether rewritten.
    /// </summary>
    public static bool RenameProject(string solutionPath, string oldBaseName, string newBaseName)
    {
        if (!File.Exists(solutionPath)) return false;

        var text = File.ReadAllText(solutionPath);
        var updated = text.Replace($"\"{oldBaseName}.csproj\"", $"\"{newBaseName}.csproj\"",
            StringComparison.OrdinalIgnoreCase);
        // Classic .sln also names the project: Project("{guid}") = "Old Name", "Old Name.csproj", ...
        if (solutionPath.EndsWith(".sln", StringComparison.OrdinalIgnoreCase))
            updated = Regex.Replace(updated, $"= \"{Regex.Escape(oldBaseName)}\",", $"= \"{newBaseName}\",");

        if (updated == text) return false;
        File.WriteAllText(solutionPath, updated);
        return true;
    }

    /// <summary>Whether a classic .sln still has ".Build.0" entries for the project.</summary>
    public static bool HasSolutionBuildEntries(string solutionPath, string projectRelativePath) =>
        solutionPath.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) &&
        File.Exists(solutionPath) &&
        FindBuildLines(File.ReadAllText(solutionPath), projectRelativePath, out _) > 0;

    /// <summary>
    /// Excludes a host from plain solution builds in a classic .sln by removing its ".Build.0" lines (ActiveCfg
    /// stays): browser-wasm needs the wasm-tools workload and WinUI only builds on Windows.
    /// </summary>
    public static bool ExcludeFromSolutionBuild(string solutionPath, string projectRelativePath,
        bool mapEditorToDebug = true)
    {
        if (solutionPath.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))
            return ExcludeSlnxProjectFromBuild(solutionPath, projectRelativePath, mapEditorToDebug);
        if (!solutionPath.EndsWith(".sln", StringComparison.OrdinalIgnoreCase)) return false;
        var text = File.ReadAllText(solutionPath);
        if (FindBuildLines(text, projectRelativePath, out var updated) == 0) return false;
        File.WriteAllText(solutionPath, updated!);
        return true;
    }

    private static bool ExcludeSlnxProjectFromBuild(string solutionPath, string projectRelativePath,
        bool mapEditorToDebug)
    {
        if (!File.Exists(solutionPath)) return false;

        var text = File.ReadAllText(solutionPath);
        var path = SlnxPathPattern(projectRelativePath);
        var newLine = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        // The browser-wasm host has no Editor configuration, so map the solution's Editor build type onto Debug -
        // only when the solution actually declares that build type.
        var wantsMap = mapEditorToDebug && text.Contains("<BuildType Name=\"Editor\"", StringComparison.OrdinalIgnoreCase);

        // Already expanded by an earlier run (or by hand): nothing to do.
        if (IsExcludedSlnx(text, path)) return true;

        // Self-closing entry: expand it.
        var selfClosing = Regex.Match(text, $"(?m)^(?<indent>\\s*)<Project Path=\"{path}\"\\s*/>", RegexOptions.IgnoreCase);
        if (selfClosing.Success)
        {
            var indent = selfClosing.Groups["indent"].Value;
            var actual = Regex.Match(selfClosing.Value, "Path=\"(?<p>[^\"]+)\"").Groups["p"].Value;
            var editorMap = wantsMap ? $"{indent}  <BuildType Solution=\"Editor|*\" Project=\"Debug\" />{newLine}" : "";
            var replacement = $"{indent}<Project Path=\"{actual}\">{newLine}" + editorMap +
                              $"{indent}  <Build Project=\"false\" />{newLine}" +
                              $"{indent}</Project>";
            File.WriteAllText(solutionPath, text[..selfClosing.Index] + replacement + text[(selfClosing.Index + selfClosing.Length)..]);
            return true;
        }

        // Expanded entry without the exclusion (dotnet sln add writes the Editor mapping itself): insert it.
        var block = Regex.Match(text, $"(?m)^(?<indent>\\s*)<Project Path=\"{path}\"\\s*>(?<body>.*?)^(?<close>\\s*)</Project>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!block.Success) return false;
        var blockIndent = block.Groups["indent"].Value;
        var insert = "";
        if (wantsMap && !block.Groups["body"].Value.Contains("<BuildType", StringComparison.OrdinalIgnoreCase))
            insert += $"{blockIndent}  <BuildType Solution=\"Editor|*\" Project=\"Debug\" />{newLine}";
        insert += $"{blockIndent}  <Build Project=\"false\" />{newLine}";
        var at = block.Groups["close"].Index;
        File.WriteAllText(solutionPath, text[..at] + insert + text[at..]);
        return true;
    }

    /// <summary>Whether the solution already keeps the project out of plain builds (either format).</summary>
    public static bool IsExcludedFromSolutionBuild(string solutionPath, string projectRelativePath, string? configuration = null)
    {
        if (!File.Exists(solutionPath)) return false;
        if (configuration is not null)
        {
            var text = File.ReadAllText(solutionPath);
            if (!solutionPath.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))
                return !TryFindProjectGuid(text, projectRelativePath, out var guid)
                    || !Regex.IsMatch(text, $@"^\s*\{{{Regex.Escape(guid)}\}}\.{Regex.Escape(configuration)}\|[^\r\n]*\.Build\.0\s*=",
                        RegexOptions.Multiline | RegexOptions.IgnoreCase);

            var project = System.Xml.Linq.XDocument.Parse(text).Descendants("Project")
                .FirstOrDefault(e => string.Equals(((string?)e.Attribute("Path"))?.Replace('\\', '/'),
                    projectRelativePath.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase));
            var build = project?.Elements("Build")
                .Where(e => (string?)e.Attribute("Solution") is not { } pattern || Regex.IsMatch(configuration + "|Any CPU",
                    "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$", RegexOptions.IgnoreCase))
                .OrderBy(e => ((string?)e.Attribute("Solution") ?? "*").Count(c => c != '*'))
                .LastOrDefault();
            return string.Equals((string?)build?.Attribute("Project"), "false", StringComparison.OrdinalIgnoreCase);
        }
        if (!solutionPath.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))
            return !HasSolutionBuildEntries(solutionPath, projectRelativePath);
        return IsExcludedSlnx(File.ReadAllText(solutionPath), SlnxPathPattern(projectRelativePath));
    }

    // The body must stay inside this project's block: a lazy .*? would run on into the next block's exclusion.
    private static bool IsExcludedSlnx(string text, string pathPattern) =>
        Regex.IsMatch(text, $"<Project Path=\"{pathPattern}\"\\s*>(?:(?!</Project>).)*?<Build Project=\"false\"\\s*/>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);

    /// <summary>
    /// The project path as a regex over the XML text, accepting either separator (dotnet sln writes both over time).
    /// Only '&amp;' needs escaping: '&lt;', '&gt;' and '"' cannot appear in Windows file names.
    /// </summary>
    private static string SlnxPathPattern(string projectRelativePath) =>
        string.Join("[\\\\/]", projectRelativePath.Split('/', '\\').Select(s => Regex.Escape(s.Replace("&", "&amp;"))));

    /// <summary>
    /// Counts the project's ".Build.0" lines in classic sln text; when found, yields the text with them removed.
    /// </summary>
    private static int FindBuildLines(string text, string projectRelativePath, out string? updated)
    {
        updated = null;

        // Project("{type-guid}") = "name", "rel\path.csproj", "{project-guid}"
        // Tolerate either separator: `dotnet sln add` has differed across SDK versions and platforms.
        if (!TryFindProjectGuid(text, projectRelativePath, out var guid)) return 0;
        var pattern = $@"^\s*\{{{Regex.Escape(guid)}\}}\.[^\r\n]*\.Build\.0\s*=[^\r\n]*\r?\n";
        var count = Regex.Matches(text, pattern, RegexOptions.Multiline | RegexOptions.IgnoreCase).Count;
        if (count > 0) updated = Regex.Replace(text, pattern, "", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        return count;
    }

    private static bool TryFindProjectGuid(string text, string projectRelativePath, out string guid)
    {
        var requestedPath = projectRelativePath.Replace('/', '\\');
        var matches = Regex.Matches(text,
            @"Project\(""\{[^}]+\}""\)\s*=\s*""[^""]*"",\s*""(?<path>[^""]+)"",\s*""\{(?<guid>[^}]+)\}""",
            RegexOptions.IgnoreCase);
        foreach (Match match in matches)
        {
            var candidatePath = match.Groups["path"].Value.Replace('/', '\\');
            if (!candidatePath.EndsWith(requestedPath, StringComparison.OrdinalIgnoreCase)) continue;
            guid = match.Groups["guid"].Value;
            return true;
        }

        guid = string.Empty;
        return false;
    }

    /// <summary>Restores the solution; the caller decides what a failure means.</summary>
    public static ProcessResult Restore(string solutionPath, IProcessRunner? runner = null) =>
        (runner ?? ProcessRunner.Default).Run(ProcessRunner.Dotnet(Path.GetDirectoryName(solutionPath)!,
            $"restoring {Path.GetFileName(solutionPath)}", TimeSpan.FromMinutes(10),
            "restore", Path.GetFileName(solutionPath)), Cancellation.Token);

    private static void Run(string workingDir, string label, params string[] args)
    {
        var result = ProcessRunner.Default.Run(
            ProcessRunner.Dotnet(workingDir, label, TimeSpan.FromMinutes(2), args), Cancellation.Token);
        if (result.Ok) return;
        ProcessRunner.ReportFailure(result);
        throw new ToolException($"'{result.CommandLine}' failed ({result.Outcome})");
    }
}
