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
                var width = Math.Min(30, model.Hosts.Max(h => h.Folder.Length));
                var choice = Tui.PickStyled($"Configure {project.BaseName}", model.Hosts.Select(h => h.Folder).Append(ProjectChoice).Append("Cancel"),
                    key => model.Hosts.Find(h => h.Folder == key) is { } h
                        ? $"[bold]{Markup.Escape(key.PadRight(width))}[/]  [cyan]{Markup.Escape(Hosts.Label(h.Kind))}[/]  [grey]{Markup.Escape(h.Property("TargetFramework") ?? "")}[/]"
                        : key == ProjectChoice ? $"[bold yellow]{key}[/]  [grey].NET and precision[/]" : "[grey]Cancel[/]");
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
            if (!PlanHost(project, host, model.ExportPresetsText, settings, overrides, ref options, picker, back, plan)) return null;
        }
        else
        {
            settings["dotnet"] = DotNet.Of(model.GameCsproj)?.ToString() ?? "unknown";
            if (picker && !ConfigureView.Edit($"{project.BaseName}  /  All hosts", settings, overrides, [], ref options, back,
                    overrides.Count > 0 ? "Reset precision" : null, () => null)) return null;
            if (changes.Keys.Any(k => !settings.ContainsKey(k)))
                throw new UsageException("select a host folder or .csproj. Run 'dnx 2dog configure --show' to list hosts", Verb.Configure);
        }

        var warnings = new List<string>();
        if (changes.TryGetValue("dotnet", out var framework))
        {
            if (!int.TryParse(framework, out var major) || !DotNet.Supported.Contains(major))
                throw new UsageException($"--dotnet takes {string.Join(" or ", DotNet.Supported)}", Verb.Configure);
            if (model.LoadProblems.Count > 0) throw new ToolException(string.Join(", ", model.LoadProblems));
            if (DotNet.Supporting(DotNet.Of(model.GameCsproj)) == null)
                throw new ToolException("the game needs an explicit .NET 10 or 11 target framework before it can be retargeted");
            DotNet.PlanRetarget(plan, warnings, model, major, templatePinsOnly: true);
            const string aspNet = "TwoDogAspNetCoreVersion";
            if (model.PropsValues.TryGetValue(aspNet, out var current) && !current.StartsWith($"{major}.", StringComparison.Ordinal))
            {
                var props = Path.Combine(project.Dir, PropsPatcher.FileName);
                plan.Add(new($"match ASP.NET Core to .NET {major} in {PropsPatcher.FileName}", ActionKind.Patch, () =>
                {
                    if (PropsPatcher.SetValues(props, [(aspNet, DotNet.AspNetCoreVersion(major))]) is { } text)
                        MsBuildXml.Write(props, text);
                }));
            }
        }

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
            report.Settings = settings.Where(p => Applies(p.Key, k => settings.GetValueOrDefault(k, ""))).ToDictionary();
            report.Overrides = overrides.Where(report.Settings.ContainsKey).ToList();
            ConfigureView.Show(report.Target, host == null ? "All hosts" : options.Configuration, report.Settings, report.Overrides);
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
        if (plan.Count > 0) ConfigureView.Changes(settings, changes);
        var result = ScaffoldCommand.Apply(plan, warnings, [], cmd.Options.DryRun, !cmd.NoInteractive && Tui.CanPrompt ? Tui.ConfirmPlan : null);
        JsonReport.Describe(report, project, [], result);
        return result.ExitCode;
    }

    private static bool PlanHost(ProjectContext project, HostModel host, string? presets, Dictionary<string, string> settings,
        List<string> overrides, ref ConfigureOptions options, bool picker, bool back, List<PlannedAction> plan)
    {
        var path = host.Kind == HostKind.Blazor ? host.ClientCsprojPath ?? throw new ToolException("missing Blazor client") : host.CsprojPath;
        var scriptPath = host.ScriptsPath;
        var doc = MsBuildXml.Load(path);
        var root = doc.Root!;
        var ns = root.Name.Namespace;
        var reference = root.Elements(ns + "ItemGroup").SingleOrDefault(e => (string?)e.Attribute("Label") == Label);
        var group = root.Elements(ns + "PropertyGroup").SingleOrDefault(e => (string?)e.Attribute("Label") == Label);
        var available = HostSettings.For(host.Kind, presets).ToDictionary(s => s.Key);
        var changes = options.Changes;
        var active = reference != null;
        var needsScripts = !options.Reset && (active || changes.GetValueOrDefault("gdscript") is "il" or "contracts" || picker);
        var scripts = needsScripts && File.Exists(scriptPath) ? MsBuildXml.Load(scriptPath) : null;
        var hostProperties = BuildSettings.Properties(path, options.Configuration);
        var scriptProperties = scripts != null && active ? BuildSettings.Properties(scriptPath, options.Configuration) : null;
        foreach (var setting in available.Values)
        {
            var source = setting.Scripts ? scriptProperties : hostProperties;
            string? raw = "";
            if (source != null && source.TryGetValue(setting.Property, out var property))
            {
                if (property.Overridden) overrides.Add(setting.Key);
                raw = setting.Key == "export-preset" ? property.Value : property.Value?.ToLowerInvariant();
            }
            settings[setting.Key] = raw switch
            {
                null => "requires MSBuild evaluation",
                _ when setting.Key == "gdscript" && active && options.Configuration.Equals("Editor", StringComparison.OrdinalIgnoreCase) => "contracts",
                "" when setting.Key == "gdscript" => active ? "contracts" : "native",
                "" when setting.Key == "variant" => VariantChecks.DefaultVariant(options.Configuration),
                "" when setting.Key is "fallback" or "export-pack" or "export-compiled" or "auto-import" or "web-precompress"
                    or "web-keep-originals" or "web-size-manifest" or "gdextensions" or "android-signing" or "test-thread" or "fail-on-errors" => "true",
                "" when setting.Key == "trim" && host.IsWebLike => "true",
                "" when setting.Key == "web-strip-maps" && settings["variant"] == "release" => "true",
                "" when setting.Key == "web-symbols" && !options.Configuration.Equals("Release", StringComparison.OrdinalIgnoreCase) => "true",
                "" when setting.Key == "web-level" => "optimal",
                "" when setting.Key == "web-formats" => "both",
                "" when setting.Key == "web-heap" => "256mb",
                "" when setting.Key is "bake-shaders" or "export-preset" => "auto",
                "" => "false",
                _ => setting.Decode(raw),
            };
        }
        if (settings.GetValueOrDefault("native-aot") == "true")
        {
            if (settings.ContainsKey("trim") && !hostProperties.ContainsKey("PublishTrimmed")) settings["trim"] = "true";
            if (settings.ContainsKey("self-contained") && !hostProperties.ContainsKey("PublishSelfContained")) settings["self-contained"] = "true";
        }
        bool Disabled(string key) => changes.GetValueOrDefault(key) == "false" ||
            !changes.ContainsKey(key) && available.TryGetValue(key, out var setting) &&
            hostProperties.TryGetValue(setting.Property, out var property) && property.Value?.ToLowerInvariant() == "false";
        string Value(string key) => changes.GetValueOrDefault(key, settings.GetValueOrDefault(key, "default"));
        string? Conflict() =>
            Value("native-aot") == "true" && Value("single-file") == "true" ? "NativeAOT already produces a native executable. Disable --single-file." :
            Value("native-aot") == "true" && Value("ready-to-run") == "true" ? "Choose either --native-aot or --ready-to-run." :
            Value("native-aot") == "true" && (Disabled("trim") || Disabled("self-contained"))
                ? "NativeAOT requires a trimmed, self-contained publish." :
            Value("trim") == "true" && Disabled("self-contained") ? "Trimming requires a self-contained publish." :
            Value("wasm-aot") == "true" && Value("trim") == "false" ? "--wasm-aot requires --trim." :
            Value("web-keep-originals") == "false" && (Value("web-precompress") == "false" || Value("web-formats") == "br")
                ? "Removing originals requires gzip. Enable --web-precompress with --web-formats gz or both." :
            Value("variant") == "editor" && (Value("native-aot") == "true" || Value("single-file") == "true")
                ? "The editor variant loads assemblies from disk. Select --variant release or debug to publish with NativeAOT or single-file." :
            Value("embed-pack") == "true" && Value("export-pack") == "false" ? "--embed-pack requires pack export" : null;
        if (picker && !ConfigureView.Edit($"{host.Folder}  /  Release", settings, overrides, available, ref options, back,
                group != null || active ? "Reset host" : null, Conflict)) return false;
        foreach (var (key, value) in changes)
        {
            if (key == "double-precision") continue;
            if (key == "dotnet") throw new UsageException("run 'dnx 2dog configure --dotnet 11' from the game folder to retarget all hosts", Verb.Configure);
            if (!available.TryGetValue(key, out var setting))
                throw new UsageException($"--{key} is unavailable for {host.Folder}", Verb.Configure);
            if (key == "bake-shaders" && value != "auto")
            {
                if (pck.ShaderBake.Parse(value) == null)
                    throw new UsageException($"Invalid --bake-shaders value. {pck.ShaderBake.Usage}", Verb.Configure);
            }
            else if (!setting.Values.Contains(value))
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
        foreach (var key in changes.Keys.Where(k => !Applies(k, Value)))
        {
            var required = key switch
            {
                "include-addons" => "--gdscript contracts or il",
                "require-import" or "force-import" => "--auto-import",
                "bake-shaders" or "export-preset" => "--export-pack",
                "export-compiled" => "--gdscript il and pack export",
                "web-formats" or "web-level" => "--web-precompress",
                _ => "--gdscript il",
            };
            throw new UsageException($"--{key} requires {required}", Verb.Configure);
        }

        var before = MsBuildXml.Serialize(doc);
        var scriptChanges = changes.Keys.Any(k => available.TryGetValue(k, out var s) && (s.Scripts || active && s.Import));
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
                    foreach (var setting in available.Values.Where(s => s.Scripts || s.Import)) scriptProps.Element(setting.Property)?.Remove();
                }
                // Script extraction can import the project before the host build starts.
                var scriptValues = changes.Where(p => available.TryGetValue(p.Key, out var setting) && (setting.Scripts || setting.Import)).ToDictionary();
                if (!active)
                    foreach (var setting in available.Values.Where(s => s.Import && overrides.Contains(s.Key) && settings[s.Key] is "true" or "false"))
                        scriptValues.TryAdd(setting.Key, settings[setting.Key]);
                Set(scriptProps, available, scriptValues);
                if (MsBuildXml.Serialize(scripts) != initial)
                    Save(plan, scriptPath, scripts, $"configure {host.Folder} scripts " +
                        string.Join(", ", scriptValues.Select(p => $"{p.Key}={p.Value}")));
            }
        }
        if (changes.Keys.Any(k => available.TryGetValue(k, out var s) && !s.Scripts))
        {
            if (group == null)
            {
                group = new XElement(ns + "PropertyGroup", new XAttribute("Label", Label));
                root.Add(new XText("\n    "), group, new XText("\n"));
            }
            Set(group, available, changes.Where(p => available.TryGetValue(p.Key, out var setting) && !setting.Scripts));
        }
        if (before != MsBuildXml.Serialize(doc))
            Save(plan, path, doc, $"configure {host.Folder} " + string.Join(", ", changes.Select(p => $"{p.Key}={p.Value}")));
        return true;
    }

    internal static bool Applies(string key, Func<string, string> value) => key switch
    {
        "throw-errors" or "fallback" => value("gdscript") == "il",
        "include-addons" => value("gdscript") is "contracts" or "il",
        "require-import" or "force-import" => value("auto-import") != "false",
        "bake-shaders" or "export-preset" => value("export-pack") != "false",
        "export-compiled" => value("gdscript") == "il" && value("export-pack") != "false",
        "web-level" or "web-formats" => value("web-precompress") != "false",
        _ => true,
    };

    private static void Set(XElement group, Dictionary<string, HostSetting> available,
        IEnumerable<KeyValuePair<string, string>> changes)
    {
        foreach (var (key, value) in changes)
        {
            var setting = available[key];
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
