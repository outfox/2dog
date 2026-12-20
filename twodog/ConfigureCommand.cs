using System.Xml.Linq;
using Spectre.Console;

namespace twodog.cli;

internal static class ConfigureCommand
{
    internal const string Label = "2dog configure";
    private const string ProjectChoice = "Project settings (all hosts)";

    internal static int Run(ParsedCommand cmd, Report report)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(cmd.Options.ProjectPath ?? "."));
        var dir = File.Exists(path) ? Path.GetDirectoryName(path)! : path;
        var root = new DirectoryInfo(dir);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "project.godot"))) root = root.Parent;
        if (root == null || !Directory.Exists(dir)) throw new ToolException($"no Godot project at {path}");
        var project = ScaffoldCommand.Open(new ScaffoldOptions { ProjectPath = root.FullName });
        var model = ProjectModel.Load(project.Dir);
        var options = cmd.Configure!;
        var interactive = !cmd.NoInteractive && Tui.CanPrompt;
        var picker = interactive && !options.Show && !options.Reset && options.Changes.Count == 0;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var host = model.Hosts.FirstOrDefault(h => Matches(h.CsprojPath) || Matches(h.ClientCsprojPath));
        bool Matches(string? file) => file != null && (string.Equals(Path.GetDirectoryName(file), dir, comparison) && path == dir || path.Equals(file, comparison));
        if (host == null && (!dir.Equals(project.Dir, comparison) || path != dir))
            throw new ToolException($"no recognized 2dog host at {path}");
        var selectHost = picker && host == null && model.Hosts.Count > 0;
        if (picker) Tui.Header();
        do
        {
            if (selectHost)
            {
                var choice = Tui.Pick($"Configure {project.BaseName}", model.Hosts.Select(h => h.Folder).Append(ProjectChoice).Append("Cancel"),
                    key => model.Hosts.Find(h => h.Folder == key) is { } h ? $"{key}  -  {Hosts.Label(h.Kind)}" : key);
                if (choice == "Cancel") return ExitCodes.Ok;
                host = model.Hosts.Find(h => h.Folder == choice);
            }
            if (ApplySettings(cmd, report, project, model, host, picker, selectHost) is { } result) return result;
        } while (selectHost);
        return ExitCodes.Ok;
    }

    private static int? ApplySettings(ParsedCommand cmd, Report report, ProjectContext project, ProjectModel model,
        HostModel? host, bool picker, bool back)
    {
        var options = cmd.Configure!;
        var changes = options.Changes;
        var settings = new Dictionary<string, string> { ["double-precision"] = BuildSettings.IsDouble(project.Dir) ? "true" : "false" };
        var plan = new List<PlannedAction>();
        report.Target = host?.Folder ?? project.Dir;
        var overrides = new List<string>();
        if (model.HasRootBuildProps && MsBuildXml.Load(Path.Combine(project.Dir, PropsPatcher.FileName)).Root!
                .Elements().Any(e => (string?)e.Attribute("Label") == "2dog build" && e.Elements().Any(p => p.Name.LocalName == "TwoDogPrecision")))
            overrides.Add("double-precision");
        if (host != null)
        {
            if (!PlanHost(project, host, settings, overrides, ref options, picker, back, plan)) return null;
        }
        else if (picker)
        {
            var current = settings["double-precision"] == "true" ? "double" : "single";
            var choice = Tui.Pick($"Precision for all hosts (currently {current})",
                ["single", "double", "Reset", back ? "Back" : "Cancel"]);
            if (choice is "Cancel" or "Back") return null;
            if (choice == "Reset") options = options with { Reset = true };
            else changes["double-precision"] = choice == "double" ? "true" : "false";
        }
        else if (changes.Keys.Any(k => k != "double-precision"))
            throw new UsageException("select a host folder or .csproj. Run 'dnx 2dog configure --show' to list hosts", Verb.Configure);

        if (changes.TryGetValue("double-precision", out var precision) || host == null && options.Reset)
        {
            if (model.LoadProblems.Count > 0) throw new ToolException(string.Join(", ", model.LoadProblems));
            if (!model.HasRootBuildProps) throw new ToolException("missing Directory.Build.props, run 2dog doctor first");
            var projects = model.HostCsprojs.Concat(model.RootCsprojs.Select(name => Path.Combine(project.Dir, name + ".csproj")));
            BuildSettings.Plan(plan, project, new ScaffoldOptions { DoublePrecision = precision == "true" },
                projects, options.Reset);
        }
        if (!options.Reset && changes.Count == 0)
        {
            var mode = settings.GetValueOrDefault("gdscript", "native");
            report.Settings = settings.Where(p => Applies(p.Key, mode)).ToDictionary();
            report.Overrides = overrides.Where(report.Settings.ContainsKey).ToList();
            Out.Line($"[bold]{Markup.Escape(report.Target)}[/]  [grey]Release[/]");
            foreach (var (key, value) in report.Settings)
            {
                var source = overrides.Contains(key) ? "override" : "inherited";
                if (key == "double-precision") source += " (all hosts)";
                Out.Line($"  [cyan]--{key,-18}[/]  {Markup.Escape(value),-12} [grey]{source}[/]");
            }
            if (host == null)
            {
                report.Hosts = model.Hosts.Select(h => new ReportHost(Hosts.Id(h.Kind), h.Folder)).ToList();
                Out.Blank();
                foreach (var h in model.Hosts)
                {
                    var target = Path.Combine(cmd.Options.ProjectPath ?? "", h.Folder).Replace(Path.DirectorySeparatorChar, '/');
                    Out.Line($"  dnx 2dog configure [bold]{Markup.Escape(ProcessRunner.Quote(target))}[/]  [grey]# {Hosts.Label(h.Kind)}[/]");
                }
                if (model.Hosts.Count == 0) Out.Info("Run [bold]dnx 2dog add[/] to create a host.");
            }
            return ExitCodes.Ok;
        }
        var result = ScaffoldCommand.Apply(plan, [], [], cmd.Options.DryRun, !cmd.NoInteractive && Tui.CanPrompt ? Tui.ConfirmPlan : null);
        JsonReport.Describe(report, project, [], result);
        return result.ExitCode;
    }

    private static bool PlanHost(ProjectContext project, HostModel host, Dictionary<string, string> settings,
        List<string> overrides, ref ConfigureOptions options, bool picker, bool back, List<PlannedAction> plan)
    {
        var path = host.Kind == HostKind.Blazor ? host.ClientCsprojPath ?? throw new ToolException("missing Blazor client") : host.CsprojPath;
        var scriptPath = host.ScriptsPath;
        var doc = MsBuildXml.Load(path);
        var root = doc.Root!;
        var ns = root.Name.Namespace;
        var reference = root.Elements(ns + "ItemGroup").SingleOrDefault(e => (string?)e.Attribute("Label") == Label);
        var group = root.Elements(ns + "PropertyGroup").SingleOrDefault(e => (string?)e.Attribute("Label") == Label);
        var available = HostSettings.For(host.Kind).ToDictionary(s => s.Key);
        var changes = options.Changes;
        var active = reference != null;
        var needsScripts = !options.Reset && (active || changes.GetValueOrDefault("gdscript") is "il" or "contracts" || picker);
        var scripts = needsScripts && File.Exists(scriptPath) ? MsBuildXml.Load(scriptPath) : null;
        var hostProperties = BuildSettings.Properties(path, "Release");
        var scriptProperties = scripts != null && active ? BuildSettings.Properties(scriptPath, "Release") : null;
        foreach (var setting in available.Values)
        {
            var source = setting.Scripts ? scriptProperties : hostProperties;
            string? raw = "";
            if (source != null && source.TryGetValue(setting.Property, out var property))
            {
                if (property.Overridden) overrides.Add(setting.Key);
                raw = property.Value?.ToLowerInvariant();
            }
            settings[setting.Key] = raw switch
            {
                null => "requires MSBuild evaluation",
                "" when setting.Key == "gdscript" => active ? "contracts" : "native",
                "" when setting.Key == "variant" => "release",
                "" when setting.Key is "fallback" or "export-pack" => "true",
                "" => "false",
                _ => setting.Decode(raw),
            };
        }
        string Value(string key) => changes.GetValueOrDefault(key, settings.GetValueOrDefault(key, "default"));
        string? Conflict() =>
            Value("native-aot") == "true" && Value("single-file") == "true" ? "NativeAOT already produces a native executable. Disable --single-file." :
            Value("variant") == "editor" && (Value("native-aot") == "true" || Value("single-file") == "true")
                ? "The editor variant loads assemblies from disk. Select --variant release or debug to publish with NativeAOT or single-file." :
            Value("embed-pack") == "true" && Value("export-pack") == "false" ? "--embed-pack requires pack export" : null;
        if (picker)
        {
            while (true)
            {
                var keys = settings.Keys.Where(k => Applies(k, Value("gdscript"))).ToList();
                if (changes.Count > 0) keys.Insert(0, "Review changes");
                if (group != null || active) keys.Add("Reset host");
                var exit = back ? "Back" : "Cancel";
                if (changes.Count > 0) exit += " (discard changes)";
                var key = Tui.Pick($"{host.Folder}  /  Release", keys.Append(exit), k =>
                {
                    if (!settings.ContainsKey(k)) return k;
                    var state = changes.ContainsKey(k) ? "changed" : overrides.Contains(k) ? "override" : "";
                    var scope = k == "double-precision" ? "all hosts" : "";
                    return $"{SettingName(k),-21} {DisplayValue(Value(k)),-10} {state} {scope}".TrimEnd();
                });
                if (key == exit) { changes.Clear(); return false; }
                if (key == "Review changes")
                {
                    if (Conflict() is not { } problem) break;
                    Out.Warning(problem);
                    continue;
                }
                if (key == "Reset host") { changes.Clear(); options = options with { Reset = true }; break; }
                available.TryGetValue(key, out var item);
                var option = item?.Option ?? CliTree.DoublePrecision;
                var choices = (item?.Values ?? ["true", "false"]).ToList();
                if (changes.ContainsKey(key)) choices.Add("Undo change");
                var value = Tui.Pick($"{option.Name}  /  {option.Description}", choices.Append("Back"),
                    v => DisplayValue(v) + (v == Value(key) ? " (current)" : ""));
                if (value == "Back") continue;
                if (value == "Undo change" || value == settings[key] && overrides.Contains(key)) changes.Remove(key);
                else changes[key] = value;
                foreach (var inactive in changes.Keys.Where(k => !Applies(k, Value("gdscript"))).ToList()) changes.Remove(inactive);
            }
        }
        foreach (var (key, value) in changes)
        {
            if (key == "double-precision") continue;
            if (!available.TryGetValue(key, out var setting))
                throw new UsageException($"--{key} is unavailable for {host.Folder}", Verb.Configure);
            if (!setting.Values.Contains(value))
                throw new UsageException($"--{key} accepts {string.Join(", ", setting.Values)}", Verb.Configure);
        }
        if (options.Reset)
        {
            MsBuildXml.RemoveGeneratedGroup(group);
            MsBuildXml.RemoveGeneratedGroup(reference);
            if (group != null || active) Save(plan, path, doc, $"reset {host.Folder} overrides");
            return true;
        }
        if (changes.Count == 0) return true;
        if (Conflict() is { } error) throw new UsageException(error, Verb.Configure);
        foreach (var key in changes.Keys.Where(k => !Applies(k, Value("gdscript"))))
            throw new UsageException($"--{key} requires --gdscript {(key == "include-addons" ? "contracts or il" : "il")}", Verb.Configure);

        var before = MsBuildXml.Serialize(doc);
        var scriptChanges = changes.Keys.Any(k => available.TryGetValue(k, out var s) && s.Scripts);
        if (scriptChanges)
        {
            if (Value("gdscript") == "native") MsBuildXml.RemoveGeneratedGroup(reference);
            else
            {
                if (scripts != null && (string?)scripts.Root?.Element("PropertyGroup")?.Attribute("Label") != Label)
                    throw new ToolException($"refusing to overwrite an existing project at {scriptPath}");
                if (!active && HasScriptProject(path, doc))
                    throw new ToolException($"a custom scripts project already exists for {host.Folder}. Configure it directly.");
                if (!active)
                {
                    var link = new XElement(ns + "ProjectReference", new XAttribute("Include", host.ScriptsReference));
                    if (host.Kind == HostKind.Blazor) link.SetAttributeValue("PrivateAssets", "all");
                    root.Add(new XText("\n    "), new XElement(ns + "ItemGroup", new XAttribute("Label", Label),
                        new XText("\n        "), link,
                        new XText("\n    ")), new XText("\n"));
                }
                var initial = scripts == null ? null : MsBuildXml.Serialize(scripts);
                var framework = $"net{DotNet.Supporting(DotNet.Of(host.ClientDoc ?? host.Doc)) ?? DotNet.Default}.0";
                scripts ??= ScriptsProject(project, scriptPath, framework);
                var scriptProps = scripts.Root!.Element("PropertyGroup")!;
                if (!active)
                {
                    scriptProps.SetElementValue("TargetFramework", framework);
                    foreach (var setting in available.Values.Where(s => s.Scripts)) scriptProps.Element(setting.Property)?.Remove();
                }
                Set(scriptProps, available, changes, true);
                if (MsBuildXml.Serialize(scripts) != initial)
                    Save(plan, scriptPath, scripts, $"configure {host.Folder} scripts " +
                        string.Join(", ", changes.Where(p => available.TryGetValue(p.Key, out var s) && s.Scripts).Select(p => $"{p.Key}={p.Value}")));
            }
        }
        if (changes.Keys.Any(k => available.TryGetValue(k, out var s) && !s.Scripts))
        {
            if (group == null)
            {
                group = new XElement(ns + "PropertyGroup", new XAttribute("Label", Label));
                root.Add(new XText("\n    "), group, new XText("\n"));
            }
            Set(group, available, changes, false);
        }
        if (before != MsBuildXml.Serialize(doc))
            Save(plan, path, doc, $"configure {host.Folder} " + string.Join(", ", changes.Select(p => $"{p.Key}={p.Value}")));
        return true;
    }

    private static bool Applies(string key, string mode) => key switch
    {
        "throw-errors" or "fallback" => mode == "il",
        "include-addons" => mode is "contracts" or "il",
        _ => true,
    };

    private static string SettingName(string key) => key switch
    {
        "gdscript" => "GDScript",
        "fallback" => "Interpreter fallback",
        "mir-jit" => "MIR JIT",
        "native-aot" => "NativeAOT",
        "wasm-aot" => "WebAssembly AOT",
        _ => char.ToUpperInvariant(key[0]) + key[1..].Replace('-', ' '),
    };

    private static string DisplayValue(string value) => value switch
    {
        "true" => "On", "false" => "Off", "il" => "IL", _ => value,
    };

    private static void Set(XElement group, Dictionary<string, HostSetting> available,
        Dictionary<string, string> changes, bool scripts)
    {
        foreach (var (key, value) in changes)
        {
            if (!available.TryGetValue(key, out var setting) || setting.Scripts != scripts) continue;
            var name = group.Name.Namespace + setting.Property;
            if (group.Element(name) is { } element) element.Value = setting.Encode(value);
            else
            {
                if (group.LastNode is XText whitespace && string.IsNullOrWhiteSpace(whitespace.Value)) whitespace.Remove();
                group.Add(new XText("\n        "), new XElement(name, setting.Encode(value)), new XText("\n    "));
            }
        }
    }

    private static bool HasScriptProject(string path, XDocument doc)
    {
        static bool Direct(XDocument project) => project.Descendants("PackageReference")
            .Any(e => (string?)e.Attribute("Include") is "2dog.gdscript" or "2dog.gdscript.double");
        if (Direct(doc)) return true;
        foreach (var reference in doc.Descendants("ProjectReference"))
        {
            if (reference.Attribute("Include") is not { } attr || attr.Value.Contains("$(")) continue;
            var target = Path.GetFullPath(attr.Value.Replace('\\', '/'), Path.GetDirectoryName(path)!);
            if (File.Exists(target) && Direct(MsBuildXml.Load(target))) return true;
        }
        return false;
    }

    private static XDocument ScriptsProject(ProjectContext project, string path, string framework)
    {
        var relative = Path.GetRelativePath(Path.GetDirectoryName(path)!, project.Dir).Replace('\\', '/');
        return XDocument.Parse($"""
            <Project Sdk="Microsoft.NET.Sdk">
                <PropertyGroup Label="{Label}">
                    <TargetFramework>{framework}</TargetFramework>
                    <GodotProjectDir>{relative}</GodotProjectDir>
                    <TwoDogGdScriptNamespace>{Hosts.NamespaceName(project.BaseName)}.Scripts</TwoDogGdScriptNamespace>
                    <TwoDogExportPack>false</TwoDogExportPack>
                    <_ScriptsSuffix Condition="'$(TwoDogPrecision)' == 'double'">.double</_ScriptsSuffix>
                </PropertyGroup>
                <ItemGroup>
                    <PackageReference Include="2dog.engine$(_ScriptsSuffix)" Version="$(TwoDogVersion)" />
                    <PackageReference Include="2dog.gdscript$(_ScriptsSuffix)" Version="$(TwoDogVersion)" />
                </ItemGroup>
                <Target Name="ImportScripts" BeforeTargets="TwoDogExtractGdScriptIr" DependsOnTargets="TwoDogImportGodotProject" />
            </Project>
            """, LoadOptions.PreserveWhitespace);
    }

    private static void Save(List<PlannedAction> plan, string path, XDocument doc, string description)
    {
        var text = MsBuildXml.Serialize(doc);
        plan.Add(new(description, File.Exists(path) ? ActionKind.Patch : ActionKind.CreateFile, () =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            MsBuildXml.Write(path, text);
        }));
    }
}
