using System.Xml.Linq;

namespace twodog.cli;

/// <summary>Every host csproj: the marker files and properties the engine and the Godot editor depend on.</summary>
internal static class HostChecks
{
    public static readonly CheckInfo[] Checks =
    [
        new("host.gdignore", Category.Hosts, "every host folder carries a .gdignore"),
        new("host.project-reference", Category.Hosts, "every ProjectReference points at an existing project"),
        new("host.godot-project-dir", Category.Hosts, "GodotProjectDir points at the Godot project"),
        new("host.variant", Category.Hosts, "the selected native variant is supported by its host platform"),
        new("host.gdscript", Category.Hosts, "configured script libraries point at the game and use the matching precision"),
        new("host.buildtype-deprecated", Category.Hosts, "the deprecated TwoDogBuildType property is gone"),
        new("host.publish-aot", Category.Hosts, "no WinForms, REPL, Qt, browser, Blazor, MAUI or iOS host enables PublishAot"),
        new("host.publish-singlefile", Category.Hosts, "no REPL host enables PublishSingleFile"),
        new("host.webxr-threads", Category.Hosts, "WebXR hosts do not enable WasmEnableThreads"),
        new("host.web-threads-shared", Category.Hosts, "each Web and Blazor host sets its own WasmEnableThreads"),
        new("host.target-framework", Category.Hosts, "no host targets an older .NET than the game"),
        new("host.global-json-band", Category.Hosts, "a host's own global.json pins an SDK that builds the host"),
        new("host.blazor-sdk", Category.Hosts, "no global.json pin lets a .NET 11 SDK build a net10.0 Blazor host"),
        new("host.duplicate-analyzers", Category.Hosts, "hosts referencing the game strip the duplicate Godot analyzers"),
        new("host.app-manifest", Category.Hosts, "the app.manifest a host declares exists"),
        new("host.web-props-shim", Category.Hosts, "browser hosts chain to the root Directory.Build.props"),
        new("host.web-global-json", Category.Hosts, "browser hosts carry their own global.json"),
        new("host.trimmer-root", Category.Hosts, "browser hosts root the game assembly for the trimmer"),
        new("host.engine-reference", Category.Hosts, "hosts using a precision-neutral 2dog package reference 2dog.engine"),
        new("host.blazor-client", Category.Hosts, "the Blazor client project exists and publishes 2dog.engine"),
        new("host.blazor-launch-settings", Category.Hosts, "Blazor hosts carry a Development launchSettings.json"),
        new("host.windows-only", Category.Hosts, "Windows-only hosts are noted on other platforms"),
        new("host.qt-dir", Category.Hosts, "Qt hosts outside win-x64 point QtDir at a Qt 6 install"),
    ];

    private static string? InspectScripts(string path, string root)
    {
        if (!File.Exists(path)) return "missing scripts project";
        try
        {
            var doc = MsBuildXml.Load(path);
            var dir = MsBuildXml.Property(doc, "GodotProjectDir");
            if (string.IsNullOrEmpty(dir) || Path.GetRelativePath(root, Path.GetFullPath(dir, Path.GetDirectoryName(path)!)) != ".")
                return "GodotProjectDir points outside the game";
            var suffix = BuildSettings.IsDouble(root) ? ".double" : "";
            var packages = doc.Descendants().Where(e => e.Name.LocalName == "PackageReference")
                .Select(e => ((string?)e.Attribute("Include"))?.Replace("$(_ScriptsSuffix)", suffix)).ToHashSet();
            if (!packages.Contains("2dog.gdscript" + suffix) || !packages.Contains("2dog.engine" + suffix))
                return "missing or mismatched 2dog.gdscript and 2dog.engine packages";
            return null;
        }
        catch (Exception ex) when (ex is IOException or System.Xml.XmlException or ArgumentException)
        {
            return ex.Message;
        }
    }

    public static IEnumerable<Finding> Run(DoctorContext ctx)
    {
        const Category c = Category.Hosts;
        var p = ctx.Project;
        if (p.Hosts.Count == 0) yield break;
        var issues = new HashSet<string>();
        Finding Issue(Finding f) { issues.Add(f.Id); return f; }

        if (SharedWebThreads(p) is { } shared) yield return Issue(shared);
        var gameMajor = DotNet.Of(p.GameCsproj);
        // Without a root global.json the SDK resolver uses the nearest one above the project.
        var rootPin = File.Exists(Path.Combine(p.Dir, "global.json")) ? Path.Combine(p.Dir, "global.json") : LayoutChecks.FindAbove(p.Dir, "global.json");

        foreach (var host in p.Hosts)
        {
            var dir = Path.Combine(p.Dir, host.Folder);
            var csproj = $"{host.Folder}/{host.Folder}.csproj";

            if (!host.HasGdIgnore)
                yield return Issue(new Finding("host.gdignore", c, Severity.Fail, $"{host.Folder}/.gdignore missing",
                    "without it the Godot editor imports the host's sources and outputs", null, $"{host.Folder}/.gdignore",
                    new Fix($"gdignore:{host.Folder}", FixClass.Safe, $"create {host.Folder}/.gdignore",
                        () => WriteTemplateFile(p, host, ".gdignore"))));

            if (host.Doc == null) continue;

            var scriptHost = host.ClientCsprojPath ?? host.CsprojPath;
            foreach (var group in (host.ClientDoc ?? host.Doc).Root!.Elements().Where(e =>
                         e.Name.LocalName == "ItemGroup" && (string?)e.Attribute("Label") == ConfigureCommand.Label))
            {
                var include = (string?)group.Element(group.Name.Namespace + "ProjectReference")?.Attribute("Include");
                var library = Path.GetFullPath(include?.Replace('\\', '/') ?? ".", Path.GetDirectoryName(scriptHost)!);
                var reason = InspectScripts(library, p.Dir);
                if (reason != null)
                    yield return Issue(new Finding("host.gdscript", c, Severity.Fail, $"{host.Folder} scripts: {reason}",
                        "the host needs a matching scripts project for registration and pack export",
                        $"check the library and run 2dog configure {host.Folder} --gdscript il", csproj));
            }

            var hostMajor = new[] { DotNet.Of(host.Doc), host.ClientDoc is { } clientDoc ? DotNet.Of(clientDoc) : null }.Min();
            if (hostMajor < gameMajor)
                yield return Issue(new Finding("host.target-framework", c, Severity.Fail,
                    $"{csproj} targets net{hostMajor}.0, older than the game's net{gameMajor}.0",
                    "a project cannot reference one with a newer framework (NU1201)", $"2dog update --dotnet {gameMajor} moves every host", csproj,
                    DotNet.Supporting(gameMajor) is { } raise
                        ? new Fix($"tfm:{host.Folder}", FixClass.Announced, $"retarget {host.Folder} to net{raise}.0",
                            () => RetargetHost(p, host, raise))
                        : null));

            var hostPin = Path.Combine(dir, "global.json");
            if (hostMajor is { } built && File.Exists(hostPin) && DotNet.PinProblem(File.ReadAllText(hostPin), built) is { } pinProblem)
                yield return Issue(new Finding("host.global-json-band", c, Severity.Warn, $"{host.Folder}/{pinProblem}",
                    "builds started inside the host folder use that pin", null, $"{host.Folder}/global.json",
                    DotNet.Retarget(File.ReadAllText(hostPin), built) != File.ReadAllText(hostPin)
                        ? new Fix($"pin:{host.Folder}", FixClass.Safe, $"pin {host.Folder}/global.json to the .NET {built} SDK",
                            () => DotNet.RetargetFile(hostPin, built))
                        : null));

            // SDK 11 keeps a stale dotnet.js.gz in net10.0 Blazor builds (fixed only in the .NET 11 WebAssembly pack).
            // The root pin is shared with the game and other hosts, so only the host's own pin may be lowered to SDK 10.
            if (host.Kind == HostKind.Blazor && hostMajor == 10)
                foreach (var (pin, remedy) in new[]
                         {
                             (hostPin, "pin a 10.0 SDK with rollForward latestFeature there, or run 2dog update --dotnet 11"),
                             (rootPin, $"run 2dog update --dotnet 11 to retarget {host.Folder}"),
                         })
                    if (File.Exists(pin) && DotNet.PinReaches(File.ReadAllText(pin), 11))
                    {
                        var label = Path.GetRelativePath(p.Dir, pin).Replace('\\', '/');
                        yield return Issue(new Finding("host.blazor-sdk", c, Severity.Warn,
                            $"{label} lets a .NET 11 SDK build the net10.0 Blazor host {host.Folder}",
                            "that SDK serves dev builds a stale dotnet.js.gz, so `dotnet run` pages 404 after a change; publish is unaffected",
                            remedy, label));
                    }

            foreach (var include in host.Doc.Descendants().Where(e => e.Name.LocalName == "ProjectReference")
                         .Select(e => (string?)e.Attribute("Include")).OfType<string>())
            {
                var target = Path.GetFullPath(Path.Combine(dir, include.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar)));
                if (!File.Exists(target))
                    yield return Issue(new Finding("host.project-reference", c, Severity.Fail, $"{csproj} references a missing project: {include}",
                        p.BaseName is { } n ? $"the game project is ../{n}.csproj" : null, "fix the ProjectReference (a renamed game project leaves these behind)", csproj));
            }

            // One fix per host csproj: every missing property lands in a single appended PropertyGroup.
            var godotDir = host.Kind == HostKind.Blazor ? null : host.Property("GodotProjectDir");
            var referencesGame = p.BaseName is { } baseName && host.Doc.Descendants()
                .Where(e => e.Name.LocalName == "ProjectReference")
                .Any(e => ((string?)e.Attribute("Include") ?? "").EndsWith($"{baseName}.csproj", StringComparison.OrdinalIgnoreCase));
            var analyzers = host.Properties("TwoDogRemoveDuplicateGodotAnalyzers").Select(e => e.Value.Trim()).ToList();
            var missingProperties = new List<(string Name, string Value)>();
            if (host.Kind != HostKind.Blazor && godotDir == null) missingProperties.Add(("GodotProjectDir", ".."));
            if (referencesGame && analyzers.Count == 0) missingProperties.Add(("TwoDogRemoveDuplicateGodotAnalyzers", "true"));
            var propertiesFix = missingProperties.Count == 0
                ? null
                : new Fix($"csproj:{host.Folder}", FixClass.Safe,
                    $"add {string.Join(" and ", missingProperties.Select(m => $"<{m.Name}>{m.Value}</{m.Name}>"))} to {csproj}",
                    () => AddProperties(host.CsprojPath, missingProperties.ToArray()));

            if (host.Kind != HostKind.Blazor)
            {
                if (godotDir == null)
                    yield return Issue(new Finding("host.godot-project-dir", c, Severity.Fail, $"{csproj} has no GodotProjectDir",
                        "the 2dog targets import and export the Godot project it names", null, csproj, propertiesFix));
                else if (!godotDir.Contains("$(") && !SamePath(Path.Combine(dir, godotDir), p.Dir))
                    yield return Issue(new Finding("host.godot-project-dir", c, Severity.Fail, $"{csproj} GodotProjectDir '{godotDir}' does not point at this project",
                        null, "set <GodotProjectDir>..</GodotProjectDir>", csproj));
            }

            foreach (var variantFinding in VariantChecks.Check(ctx, host))
                yield return Issue(variantFinding);

            if (CsprojPatcher.MissingEngineFor(host.Doc) is { } neutral)
            {
                var doublePrecision = BuildSettings.IsDouble(p.Dir);
                var engine = "2dog.engine" + (doublePrecision ? ".double" : "");
                yield return Issue(new Finding("host.engine-reference", c, Severity.Fail, $"{csproj} references {neutral} but no 2dog.engine",
                    $"{neutral} works with either precision and no longer brings the engine, so twodog types such as the fixtures are missing",
                    null, csproj,
                    new Fix($"csproj:{host.Folder}:engine", FixClass.Safe, $"add a {engine} PackageReference to {csproj}", () =>
                    {
                        if (CsprojPatcher.PatchEngineReference(host.CsprojPath, doublePrecision) is { } text)
                            MsBuildXml.Write(host.CsprojPath, text);
                    })));
            }

            if (host.HasProperty("TwoDogBuildType"))
                yield return Issue(new Finding("host.buildtype-deprecated", c, Severity.Warn, $"{csproj} sets the deprecated TwoDogBuildType",
                    "ignored since the API layout follows TwoDogVariant", null, csproj,
                    new Fix($"csproj:{host.Folder}:buildtype", FixClass.Safe, $"remove TwoDogBuildType from {csproj}",
                        () => RemoveProperties(host.CsprojPath, "TwoDogBuildType"))));

            bool Enables(string property) =>
                host.Properties(property).Any(e => e.Value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase));

            // Test hosts are never published, so PublishAot there only adds analyzers.
            if (Enables("PublishAot") && !HostSettings.SupportsAot(host.Kind) &&
                host.Kind is not (HostKind.Editor or HostKind.Tests or HostKind.NUnit or HostKind.GdUnit))
                yield return Issue(new Finding("host.publish-aot", c, Severity.Fail, $"{csproj} enables PublishAot",
                    host.Kind switch
                    {
                        HostKind.Repl => "the C# REPL compiles and loads code at runtime, which requires the JIT",
                        HostKind.WinForms => "Windows Forms does not support trimming, so the SDK rejects NativeAOT (NETSDK1175)",
                        HostKind.Blazor => "Blazor does not support NativeAOT; its WebAssembly client can AOT-compile with Mono (RunAOTCompilation)",
                        HostKind.Maui => "the MAUI host supports managed Windows builds and Mono AOT on Android and iOS",
                        HostKind.Ios => "iOS hosts run on Mono (interpreter in Debug, AOT in Release); 2dog does not support NativeAOT there yet (TDGI004)",
                        HostKind.Qt => "Qt Bridge's native host starts the app through hostfxr, which needs managed assemblies",
                        _ => "NativeAOT cannot target the browser (NETSDK1203); Mono's AOT compiler (RunAOTCompilation) can",
                    },
                    host.Kind is HostKind.Web or HostKind.WebXr ? "replace PublishAot with RunAOTCompilation" : "remove PublishAot",
                    csproj));

            // Godot's WebXR module refuses proxy_to_pthread, so the threaded engine has none; old scaffolds wired
            // $(TwoDogWebThreads) in, which only breaks once the root enables it.
            if (host.Kind == HostKind.WebXr && host.Properties("WasmEnableThreads").Select(e => e.Value.Trim())
                    .FirstOrDefault(v => !v.Equals("false", StringComparison.OrdinalIgnoreCase)) is { } threads)
                yield return Issue(new Finding("host.webxr-threads", c,
                    threads == "$(TwoDogWebThreads)" && !BuildSettings.HasWebThreads(p.Dir) ? Severity.Warn : Severity.Fail,
                    $"{csproj} sets WasmEnableThreads to '{threads}'",
                    "the threaded engine has no WebXR, so XRServer finds no WebXR interface", null, csproj,
                    new Fix($"csproj:{host.Folder}:threads", FixClass.Safe, $"remove WasmEnableThreads from {csproj}",
                        () => RemoveProperties(host.CsprojPath, "WasmEnableThreads"))));

            if (host.Kind == HostKind.Repl && Enables("PublishSingleFile"))
                yield return Issue(new Finding("host.publish-singlefile", c, Severity.Fail, $"{csproj} enables PublishSingleFile",
                    "the C# REPL compiles against assembly files on disk, which a single-file bundle does not have",
                    "remove PublishSingleFile and publish as a folder", csproj));

            if (referencesGame && analyzers.Count == 0)
                yield return Issue(new Finding("host.duplicate-analyzers", c, Severity.Warn, $"{csproj} lacks TwoDogRemoveDuplicateGodotAnalyzers",
                    "the game's Godot source generators run twice otherwise (duplicate-type warnings)", null, csproj, propertiesFix));
            // Every definition must be true: a per-configuration false lets the duplicates back into that configuration.
            else if (referencesGame && analyzers.FirstOrDefault(v => !v.Contains("$(") && !v.Equals("true", StringComparison.OrdinalIgnoreCase)) is { } off)
                yield return Issue(new Finding("host.duplicate-analyzers", c, Severity.Warn, $"{csproj} sets TwoDogRemoveDuplicateGodotAnalyzers to '{off}'",
                    "the game's Godot source generators run twice unless it is true (duplicate-type warnings)", "set it to true", csproj));

            if (host.Property("ApplicationManifest") is { } manifest && !manifest.Contains("$(") && !File.Exists(Path.Combine(dir, manifest)))
                yield return Issue(new Finding("host.app-manifest", c, Severity.Warn, $"{csproj} declares ApplicationManifest {manifest}, which does not exist",
                    host.Kind == HostKind.Avalonia ? "without the DPI declaration Avalonia renders oversized or clipped" : null,
                    "restore the file or drop the property", csproj));

            if (host.IsWebLike)
            {
                if (p.HasRootBuildProps && !File.Exists(Path.Combine(dir, "Directory.Build.props")))
                    yield return Issue(new Finding("host.web-props-shim", c, Severity.Warn, $"{host.Folder}/Directory.Build.props missing",
                        "the host would shadow the root Directory.Build.props and lose the shared versions", null, $"{host.Folder}/Directory.Build.props",
                        new Fix($"create:{host.Folder}/Directory.Build.props", FixClass.Safe, $"create {host.Folder}/Directory.Build.props (chains to the root)",
                            () => WriteTemplateFile(p, host, "Directory.Build.props"))));

                if (!File.Exists(Path.Combine(dir, "global.json")))
                    yield return Issue(new Finding("host.web-global-json", c, Severity.Info, $"{host.Folder}/global.json missing",
                        "publishing from inside the folder would not pin the SDK", null, $"{host.Folder}/global.json",
                        new Fix($"create:{host.Folder}/global.json", FixClass.Safe, $"create {host.Folder}/global.json",
                            () => WriteTemplateFile(p, host, "global.json"))));

                if (host.Kind != HostKind.Blazor && p.BaseName is { } game)
                {
                    var roots = host.Doc.Descendants().Where(e => e.Name.LocalName == "TrimmerRootAssembly")
                        .Select(e => (string?)e.Attribute("Include") ?? "").ToList();
                    if (!roots.Any(r => r == game || r.Contains("$(")))
                        yield return Issue(new Finding("host.trimmer-root", c, Severity.Warn,
                            roots.Count > 0
                                ? $"{csproj} roots {string.Join(", ", roots)} but not the game assembly {game}"
                                : $"{csproj} has no TrimmerRootAssembly for the game assembly {game}",
                            "the trimmer may drop the game's types (they are reached by reflection only)", $"add <TrimmerRootAssembly Include=\"{game}\" />", csproj));
                }
            }

            if (host.Kind == HostKind.Blazor)
            {
                if (host.ClientText is not { } client)
                    yield return Issue(new Finding("host.blazor-client", c, Severity.Warn, $"{host.Folder} has no Client/{host.Folder}.Client.csproj",
                        "the Blazor host is a server plus a WebAssembly client that links Godot", "2dog add --blazor <folder> to see the pair", host.Folder));
                else if (!System.Text.RegularExpressions.Regex.IsMatch(client, @"Include=""2dog\.engine""(?=[^>]*PrivateAssets=""all"")(?=[^>]*Publish=""true"")"))
                    yield return Issue(new Finding("host.blazor-client", c, Severity.Warn, $"{host.Folder}/Client: 2dog.engine needs PrivateAssets=\"all\" Publish=\"true\"",
                        "without Publish=\"true\" the trimmer fails with IL1035", "set both attributes on the 2dog.engine PackageReference"));

                // Without the Development profile `dotnet run` starts as Production, where static web assets are off and
                // the framework's blazor.web.js is not served (the page dies with a FileNotFoundException).
                if (!File.Exists(Path.Combine(dir, "Properties", "launchSettings.json")))
                    yield return Issue(new Finding("host.blazor-launch-settings", c, Severity.Warn, $"{host.Folder}/Properties/launchSettings.json missing",
                        "`dotnet run` then starts as Production, which serves no static web assets (blazor.web.js not found)", null,
                        $"{host.Folder}/Properties/launchSettings.json",
                        new Fix($"create:{host.Folder}/Properties/launchSettings.json", FixClass.Safe, $"create {host.Folder}/Properties/launchSettings.json",
                            () => WriteTemplateFile(p, host, "Properties/launchSettings.json"))));
            }

            if (host.Kind is HostKind.WinForms or HostKind.WinUi && !ctx.Env.IsWindows)
                yield return Issue(new Finding("host.windows-only", c, Severity.Info, $"{host.Folder} ({Hosts.Label(host.Kind)}) only builds on Windows"));

            if (host.Kind == HostKind.Qt && QtDirFinding(ctx, host, csproj) is { } qtDir)
                yield return qtDir.Severity == Severity.Pass ? qtDir : Issue(qtDir);
        }

        foreach (var (id, title) in new[]
                 {
                     ("host.gdignore", ".gdignore"), ("host.project-reference", "references"), ("host.godot-project-dir", "GodotProjectDir"),
                     ("host.variant", "variants"), ("host.gdscript", "scripts"), ("host.duplicate-analyzers", "analyzers"), ("host.engine-reference", "engine references"),
                     ("host.target-framework", gameMajor is { } g ? $"hosts reach the game's net{g}.0" : "target frameworks"),
                 })
            if (!issues.Contains(id))
                yield return Finding.Pass(id, c, title);
    }

    /// <summary>
    /// Only Qt Bridge's win-x64 package bundles Qt; elsewhere QtDir must name a Qt 6 install. MSBuild reads it from the
    /// environment (QtDir or QTDIR) or a property, and an explicit value replaces the bundled Qt everywhere.
    /// </summary>
    private static Finding QtDirFinding(DoctorContext ctx, HostModel host, string csproj)
    {
        const Category c = Category.Hosts;
        var qtDir = new[] { ctx.Env.Var("QtDir"), ctx.Env.Var("QTDIR"), host.Property("QtDir"), RootProperty(ctx.Project, "QtDir") }
            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        var severity = ctx.BuildHosts.Contains(host) ? Severity.Fail : Severity.Warn;
        if (qtDir is null)
        {
            var rid = EnvironmentChecks.Rid(ctx.Env);
            return rid == "win-x64"
                ? Finding.Pass("host.qt-dir", c, $"{host.Folder}: Qt bundled by Qt Bridge (win-x64)")
                : new Finding("host.qt-dir", c, severity, $"{host.Folder} has no QtDir on {rid}",
                    "Qt Bridge bundles Qt only for win-x64; elsewhere it and the TwoDog QML module build against an installed Qt 6",
                    "install Qt 6 (qtbase, qtdeclarative, qtshadertools, qtsvg, qtquick3d, qtquick3dphysics, qtquicktimeline) " +
                    "and set QtDir to its prefix, e.g. export QtDir=/usr/lib/qt6", csproj);
        }
        if (qtDir.Contains("$(") || ctx.Env.FileExists(Path.Combine(qtDir, "lib", "cmake", "Qt6", "Qt6Config.cmake")))
            return Finding.Pass("host.qt-dir", c, $"{host.Folder}: QtDir {qtDir}");
        return new Finding("host.qt-dir", c, severity, $"QtDir '{qtDir}' is not a Qt 6 prefix",
            "it has no lib/cmake/Qt6/Qt6Config.cmake, and an explicit QtDir replaces the Qt that Qt Bridge bundles",
            "point QtDir at a Qt 6 prefix, or unset it on win-x64 to use the bundled Qt", csproj);
    }

    private static string? RootProperty(ProjectModel p, string name)
    {
        var path = Path.Combine(p.Dir, PropsPatcher.FileName);
        if (!File.Exists(path)) return null;
        try { return MsBuildXml.Property(MsBuildXml.Load(path), name); }
        catch (System.Xml.XmlException) { return null; }
    }

    internal static bool SamePath(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>
    /// Older scaffolds wired every Web and Blazor host to one root TwoDogWebThreads. The fix writes today's value into
    /// each host, so builds stay as they are, then drops the root property; WebXR hosts have host.webxr-threads.
    /// </summary>
    private static Finding? SharedWebThreads(ProjectModel p)
    {
        if (RootProperty(p, "TwoDogWebThreads") is null) return null;
        var value = BuildSettings.HasWebThreads(p.Dir) ? "true" : "false";
        var hosts = p.Hosts.Where(h => h.Kind is HostKind.Web or HostKind.Blazor)
            .Select(h => h.Kind == HostKind.Blazor ? h.ClientCsprojPath : h.CsprojPath).OfType<string>()
            .Where(path => File.ReadAllText(path).Contains("$(TwoDogWebThreads)")).ToList();
        var names = hosts.Select(path => Path.GetRelativePath(p.Dir, path).Replace('\\', '/')).ToList();
        return new Finding("host.web-threads-shared", Category.Hosts, Severity.Warn,
            $"{PropsPatcher.FileName} sets TwoDogWebThreads={value} for every browser host",
            names.Count > 0 ? $"{string.Join(", ", names)} cannot pick a runtime of their own" : "no host reads it any more",
            null, PropsPatcher.FileName,
            new Fix("threads:per-host", FixClass.Safe,
                names.Count > 0 ? $"write WasmEnableThreads={value} into {string.Join(", ", names)}; remove TwoDogWebThreads from {PropsPatcher.FileName}"
                    : $"remove TwoDogWebThreads from {PropsPatcher.FileName}",
                () =>
                {
                    foreach (var path in hosts)
                    {
                        var doc = MsBuildXml.Load(path);
                        foreach (var element in doc.Descendants().Where(e => e.Name.LocalName == "WasmEnableThreads" && e.Value.Contains("$(TwoDogWebThreads)")))
                        {
                            element.Value = value;
                            element.Attribute("Condition")?.Remove();
                        }
                        MsBuildXml.Write(path, MsBuildXml.Serialize(doc));
                    }
                    RemoveProperties(Path.Combine(p.Dir, PropsPatcher.FileName), "TwoDogWebThreads");
                }));
    }

    /// <summary>A host's csproj, its Blazor client and its own SDK pin move to the major together.</summary>
    private static void RetargetHost(ProjectModel p, HostModel host, int major)
    {
        var pin = Path.Combine(p.Dir, host.Folder, "global.json");
        foreach (var path in new[] { host.CsprojPath, host.ClientCsprojPath, File.Exists(pin) ? pin : null }.OfType<string>())
            DotNet.RetargetFile(path, major);
    }

    private static void WriteTemplateFile(ProjectModel p, HostModel host, string fileName)
    {
        var major = DotNet.Supporting(DotNet.Of(host.Doc)) ?? p.DotNetMajor;
        var file = TemplateAssets.HostFiles(host.Kind, p.BaseName ?? host.Folder, host.Folder, major: major)
            .First(f => f.RelativePath == $"{host.Folder}/{fileName}");
        var path = Path.Combine(p.Dir, file.RelativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, file.Content);
    }

    /// <summary>Appends a marked PropertyGroup with the given properties; whitespace elsewhere survives.</summary>
    internal static void AddProperties(string csprojPath, params (string Name, string Value)[] properties)
    {
        var doc = MsBuildXml.Load(csprojPath);
        var ns = doc.Root?.Name.Namespace ?? XNamespace.None;
        MsBuildXml.AppendPropertyGroup(doc, "added by 2dog doctor", properties.Select(p => new XElement(ns + p.Name, p.Value)));
        MsBuildXml.Write(csprojPath, MsBuildXml.Serialize(doc));
    }

    /// <summary>Removes every element with the given local name (and the whitespace node before it).</summary>
    internal static void RemoveProperties(string csprojPath, string name)
    {
        var doc = MsBuildXml.Load(csprojPath);
        foreach (var element in doc.Descendants().Where(e => e.Name.LocalName == name).ToList())
        {
            if (element.PreviousNode is XText { Value: var ws } previous && ws.Trim().Length == 0) previous.Remove();
            element.Remove();
        }

        MsBuildXml.Write(csprojPath, MsBuildXml.Serialize(doc));
    }
}
