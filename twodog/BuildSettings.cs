using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace twodog.cli;

/// <summary>Shared project settings and static MSBuild inspection for scaffolding, configure and doctor.</summary>
internal static class BuildSettings
{
    private const string BuildComment = "build settings selected with the 2dog tool";
    internal static readonly HashSet<string> PrecisionPackages = new(StringComparer.OrdinalIgnoreCase)
    {
        "2dog.engine", "2dog.godotsharp", "2dog.godotsharp.editor", "2dog.gdunit", "2dog.tools", "2dog.gdscript",
        "2dog.browser-wasm", "2dog.browser-wasm.threads", "2dog.win-x64", "2dog.linux-x64", "2dog.osx-arm64",
        "2dog.android-arm64", "2dog.android-x64", "2dog.ios-arm64", "2dog.iossimulator-arm64",
    };

    public static bool IsDouble(string projectDir)
    {
        var props = Path.Combine(projectDir, PropsPatcher.FileName);
        if (File.Exists(props) && ReadProperty(MsBuildXml.Load(props), "TwoDogPrecision") is { } precision)
            return precision.Equals("double", StringComparison.OrdinalIgnoreCase);
        return Directory.Exists(projectDir) && Directory.EnumerateFiles(projectDir, "*.csproj")
            .Any(path => VersionRewriter.References(MsBuildXml.Load(path))
                .Any(p => p.Id.Equals("2dog.godotsharp.double", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>The root-wide threads setting older scaffolds shared across hosts; hosts now carry their own.</summary>
    public static bool HasWebThreads(string projectDir)
    {
        var props = Path.Combine(projectDir, PropsPatcher.FileName);
        return File.Exists(props) && ReadProperty(MsBuildXml.Load(props), "TwoDogWebThreads")?.Equals("true", StringComparison.OrdinalIgnoreCase) == true;
    }

    private static string? ReadProperty(XDocument doc, string name) => doc.Descendants()
        .LastOrDefault(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value.Trim();

    public static void Plan(List<PlannedAction> plan, ProjectContext project, ScaffoldOptions options,
        IEnumerable<string> projects, bool reset = false)
    {
        var values = new List<(string Name, string Value)>();
        if (options.DoublePrecision is { } useDouble)
        {
            values.Add(("TwoDogPrecision", useDouble ? "double" : "single"));
            values.Add(("GodotFloat64", useDouble ? "true" : "false"));
        }
        if (reset)
        {
            var path = Path.Combine(project.Dir, PropsPatcher.FileName);
            if (!File.Exists(path)) return;
            var doc = MsBuildXml.Load(path);
            var groups = doc.Root!.Elements().Where(e => (string?)e.Attribute("Label") == "2dog build").ToList();
            if (groups.Count == 0) return;
            foreach (var group in groups)
            {
                group.Elements().Where(e => e.Name.LocalName is "TwoDogPrecision" or "GodotFloat64").Remove();
                if (!group.HasElements) MsBuildXml.RemoveGeneratedGroup(group, BuildComment);
            }
            options.DoublePrecision = string.Equals(ReadProperty(doc, "TwoDogPrecision"), "double", StringComparison.OrdinalIgnoreCase);
            plan.Add(new("restore inherited project precision", ActionKind.Patch, () => MsBuildXml.Write(path, MsBuildXml.Serialize(doc))));
        }
        else if (values.Count > 0)
        {
            var path = Path.Combine(project.Dir, PropsPatcher.FileName);
            plan.Add(new PlannedAction($"set {string.Join(", ", values.Select(v => $"{v.Name}={v.Value}"))} in {PropsPatcher.FileName}",
                ActionKind.Patch, () =>
                {
                    // Read at apply time: version updates or creation may already have rewritten this file.
                    var doc = MsBuildXml.Load(path);
                    var ns = doc.Root!.Name.Namespace;
                    var group = doc.Root.Elements(ns + "PropertyGroup")
                        .LastOrDefault(e => (string?)e.Attribute("Label") == "2dog build");
                    if (group is null)
                        MsBuildXml.AppendPropertyGroup(doc, BuildComment,
                            values.Select(v => new XElement(ns + v.Name, v.Value)), "2dog build");
                    else
                        foreach (var (name, value) in values)
                        {
                            if (group.Element(ns + name) is { } element) element.Value = value;
                            else group.Add(new XText("\n        "), new XElement(ns + name, value));
                        }
                    MsBuildXml.Write(path, MsBuildXml.Serialize(doc));
                }));
        }

        if (options.DoublePrecision is not { } doublePrecision) return;
        foreach (var path in projects.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            plan.Add(new PlannedAction($"select {(doublePrecision ? "double" : "single")} precision packages in {Path.GetRelativePath(project.Dir, path)}",
                ActionKind.Patch, () =>
                {
                    var doc = MsBuildXml.Load(path);
                    var changed = false;
                    foreach (var reference in doc.Descendants().Where(e => e.Name.LocalName == "PackageReference"))
                    {
                        if (reference.Attribute("Include") is not { } include) continue;
                        var id = include.Value;
                        var baseId = id.EndsWith(".double", StringComparison.OrdinalIgnoreCase) ? id[..^7] : id;
                        if (!PrecisionPackages.Contains(baseId)) continue;
                        var selected = baseId + (doublePrecision ? ".double" : "");
                        if (id == selected) continue;
                        include.Value = selected;
                        changed = true;
                    }
                    if (changed) MsBuildXml.Write(path, MsBuildXml.Serialize(doc));
                }));
        }
    }

    private static readonly Regex ConfigurationCondition = new(
        @"^\s*['"" ]*\$\(Configuration\)['"" ]*\s*(?<op>==|!=)\s*['""](?<value>[^'""]+)['""]\s*$",
        RegexOptions.IgnoreCase);

    internal static Dictionary<string, (string? Value, bool Overridden)> Properties(string path, string configuration)
    {
        var documents = new List<XDocument>();
        var directories = new Stack<string>();
        for (var dir = Path.GetDirectoryName(path); dir != null; dir = Path.GetDirectoryName(dir))
            directories.Push(dir);
        string? parentProps = null;
        foreach (var dir in directories)
        {
            var props = Path.Combine(dir, "Directory.Build.props");
            if (!File.Exists(props)) continue;
            var doc = MsBuildXml.Load(props);
            // A nested props file shadows its parent unless it explicitly chains imports.
            if (parentProps is null || !LayoutChecks.ImportsParent(props, parentProps)) documents.Clear();
            documents.Add(doc);
            parentProps = props;
        }
        documents.Add(MsBuildXml.Load(path));

        var results = new Dictionary<string, (string? Value, bool Overridden)>(StringComparer.OrdinalIgnoreCase);
        foreach (var element in documents.SelectMany(doc => doc.Descendants())
                     .Where(e => e.Parent?.Name.LocalName == "PropertyGroup"))
        {
            var conditions = new[] { (string?)element.Parent!.Attribute("Condition"), (string?)element.Attribute("Condition") }
                .Select(condition => Applies(condition, configuration)).ToList();
            if (conditions.Contains(false)) continue;
            var value = conditions.Contains(null) || element.Ancestors().Any(e => e.Name.LocalName is "Choose" or "Target")
                || element.Value.Contains("$(") || element.Value.Contains("@(") || element.Value.Contains("%(")
                ? null : element.Value.Trim();
            results[element.Name.LocalName] = (value, (string?)element.Parent!.Attribute("Label") == ConfigureCommand.Label);
        }

        return results;
    }

    private static bool? Applies(string? condition, string configuration)
    {
        if (string.IsNullOrWhiteSpace(condition)) return true;
        var match = ConfigurationCondition.Match(condition);
        if (!match.Success) return null;
        var equals = configuration.Equals(match.Groups["value"].Value, StringComparison.OrdinalIgnoreCase);
        return match.Groups["op"].Value == "==" ? equals : !equals;
    }
}
