using System.CommandLine;

namespace twodog.cli;

internal sealed record HostSetting(Option Option, string Property, Func<HostKind, bool> Supports,
    string[]? Choices = null, bool Scripts = false)
{
    internal string Key => Option.Name[2..];
    internal string[] Values => Choices ?? ["true", "false"];
    internal bool Import => Key is "auto-import" or "require-import" or "force-import";

    internal string Encode(string value) => Key switch
    {
        "gdscript" => value == "il" ? "true" : "false",
        "fallback" => value == "true" ? "false" : "true",
        "throw-errors" => value == "true" ? "Throw" : "Report",
        "web-formats" when value == "both" => "br;gz",
        "bake-shaders" or "export-preset" when value == "auto" => "",
        "web-heap" => value.ToUpperInvariant(),
        "bake-shaders" => value.Replace(',', ';'),
        _ => value,
    };

    internal string Decode(string value) => Key switch
    {
        "gdscript" => value == "true" ? "il" : "contracts",
        "fallback" => Encode(value),
        "throw-errors" => value == "throw" ? "true" : "false",
        "web-formats" when value is "br;gz" or "gz;br" => "both",
        "bake-shaders" => value.Replace(';', ','),
        _ => value,
    };
}

internal static class HostSettings
{
    internal static string Section(string key) => key switch
    {
        "dotnet" or "double-precision" => "project",
        "gdscript" or "fallback" or "throw-errors" or "include-addons" or "mir-jit" => "scripts",
        "variant" or "auto-import" or "require-import" or "force-import" => "engine and imports",
        "export-pack" or "export-preset" or "bake-shaders" or "embed-pack" or "export-compiled" => "game pack",
        "gdextensions" or "android-signing" => "platform",
        "test-thread" or "fail-on-errors" => "xUnit",
        "self-contained" or "trim" or "ready-to-run" or "single-file" or "native-aot" => "publish",
        "wasm-aot" or "web-threads" or "web-symbols" or "web-strip-maps" or "web-size-manifest" or "web-heap"
            or "web-precompress" or "web-formats" or "web-level" or "web-keep-originals" => "web",
        _ => "options",
    };

    internal static bool SupportsAot(HostKind kind) => kind is HostKind.Desktop or HostKind.Avalonia or HostKind.WinUi or HostKind.Android;
    internal static bool SupportsEditor(HostKind kind) => !Hosts.IsWebLike(kind) && kind is not (HostKind.Android or HostKind.Maui or HostKind.Ios);
    private static bool Desktop(HostKind kind) => kind is HostKind.Desktop or HostKind.Avalonia or HostKind.WinUi or HostKind.WinForms or HostKind.Qt;
    private static bool Runtime(HostKind kind) => kind != HostKind.Editor;
    private static bool WebBundle(HostKind kind) => kind is HostKind.Web or HostKind.WebXr;
    private static bool Exports(HostKind kind) => Desktop(kind) || Hosts.IsWebLike(kind) || kind is HostKind.Android or HostKind.Ios;

    private static HostSetting Toggle(string name, string description, string property, Func<HostKind, bool> supports, bool scripts = false)
        => new(new Option<bool>("--" + name) { Description = description }, property, supports, Scripts: scripts);

    private static HostSetting Choice(string name, string description, string property, Func<HostKind, bool> supports, params string[] choices)
        => new(new Option<string>("--" + name) { HelpName = "value", Description = description }, property, supports, choices);

    internal static readonly HostSetting[] All =
    [
        new(new Option<string>("--variant") { HelpName = "name", Description = "Engine variant (debug, release or desktop editor)" },
            "TwoDogVariant", Runtime, ["release", "debug", "editor"]),
        new(new Option<string>("--gdscript") { HelpName = "mode", Description = "GDScript integration (native, contracts or il)" },
            "TwoDogCompileGDScript", Runtime, ["native", "contracts", "il"], true),
        Toggle("fallback", "Allow unsupported IL groups to use the interpreter", "TwoDogCompileGDScriptStrict", Runtime, true),
        Toggle("throw-errors", "Propagate compiled script exceptions", "TwoDogGDScriptErrors", Runtime, true),
        Toggle("include-addons", "Include addons in script processing", "TwoDogGdScriptIncludeAddons", Runtime, true),
        Toggle("mir-jit", "Experimental MIR JIT for native scripts on supported engines", "TwoDogGDScriptJIT", Desktop),
        Toggle("auto-import", "Import Godot resources when building the host", "TwoDogAutoImport", _ => true),
        Toggle("require-import", "Fail the build if no importer is available", "TwoDogRequireImport", _ => true),
        Toggle("force-import", "Run the importer even when inputs are unchanged", "TwoDogForceImport", _ => true),
        Toggle("export-pack", "Export a Godot pack on publish", "TwoDogExportPack", kind => Desktop(kind) || Hosts.IsWebLike(kind)),
        Toggle("export-compiled", "Use the compiled script manifest when exporting a pack", "TwoDogExportCompiledScripts", Exports),
        Choice("export-preset", "Choose a Godot export preset by name, or auto for the platform default", "TwoDogDesktopExportPreset", Exports, "auto"),
        Choice("bake-shaders", "Bake shaders for forward_plus, mobile or gl_compatibility (comma list, auto or none)",
            "TwoDogBakeShaders", Exports, "auto", "none", "forward_plus", "mobile", "gl_compatibility",
            "forward_plus,mobile", "forward_plus,gl_compatibility", "mobile,gl_compatibility", "forward_plus,mobile,gl_compatibility"),
        Toggle("embed-pack", "Embed the pack in the desktop host", "TwoDogEmbedPack", Desktop),
        Toggle("self-contained", "Include the .NET runtime when publishing", "PublishSelfContained", kind => Desktop(kind) || kind == HostKind.Repl),
        Toggle("trim", "Trim unused managed code on publish", "PublishTrimmed", kind => Desktop(kind) || Hosts.IsWebLike(kind)),
        Toggle("ready-to-run", "Precompile managed code with ReadyToRun", "PublishReadyToRun", Desktop),
        Toggle("single-file", "Publish a single-file desktop host", "PublishSingleFile", Desktop),
        Toggle("native-aot", "Publish with .NET NativeAOT", "PublishAot", SupportsAot),
        Toggle("wasm-aot", "Compile managed assemblies to WebAssembly ahead of time", "RunAOTCompilation", Hosts.IsWebLike),
        Choice("web-heap", "Initial WebAssembly heap (64MB, 128MB, 256MB, 512MB or 1024MB)", "WasmInitialHeapSize",
            Hosts.IsWebLike, "64mb", "128mb", "256mb", "512mb", "1024mb"),
        Toggle("web-symbols", "Emit a WebAssembly symbol map for stack traces", "WasmEmitSymbolMap", Hosts.IsWebLike),
        Toggle("web-strip-maps", "Remove JavaScript source maps from the bundle", "TwoDogWebStripMaps", WebBundle),
        Toggle("web-size-manifest", "Write the web bundle size manifest", "TwoDogWebSizeManifest", WebBundle),
        Toggle("web-precompress", "Precompress large web assets", "TwoDogWebPrecompress", WebBundle),
        Choice("web-formats", "Compression formats (br, gz or both)", "TwoDogWebPrecompressFormats", WebBundle, "both", "br", "gz"),
        Choice("web-level", "Compression level (optimal, fastest, smallestsize or nocompression)", "TwoDogWebPrecompressLevel",
            WebBundle, "optimal", "fastest", "smallestsize", "nocompression"),
        Toggle("web-keep-originals", "Keep uncompressed assets alongside compressed copies", "TwoDogWebPrecompressKeepOriginals", WebBundle),
        Toggle("gdextensions", "Package mobile GDExtensions or export their native symbols on web", "TwoDogWebSideModuleExports",
            kind => Hosts.IsWebLike(kind) || kind is HostKind.Android or HostKind.Ios),
        Toggle("android-signing", "Use 2dog's Android signing defaults", "TwoDogAndroidSigning", kind => kind == HostKind.Android),
        Toggle("test-thread", "Run xUnit Godot collections on the engine thread", "TwoDogGodotTestThread", kind => kind == HostKind.Tests),
        Toggle("fail-on-errors", "Fail xUnit tests on unexpected Godot errors and warnings", "TwoDogFailOnGodotErrors", kind => kind == HostKind.Tests),
    ];

    internal static IEnumerable<HostSetting> For(HostKind kind, string? presets)
    {
        foreach (var setting in All.Where(s => s.Supports(kind)))
            yield return setting.Key switch
            {
                "variant" when !SupportsEditor(kind) => setting with
                {
                    Property = Hosts.IsWebLike(kind) ? "TwoDogWebVariant" : setting.Property, Choices = ["release", "debug"],
                },
                "gdextensions" when kind == HostKind.Android => setting with { Property = "TwoDogAndroidGdExtensions" },
                "gdextensions" when kind == HostKind.Ios => setting with { Property = "TwoDogIosGdExtensions" },
                "export-preset" => setting with
                {
                    Property = kind switch
                    {
                        HostKind.Android => "TwoDogAndroidExportPreset",
                        HostKind.Ios => "TwoDogIosExportPreset",
                        _ when Hosts.IsWebLike(kind) => "TwoDogWebExportPreset",
                        _ => setting.Property,
                    },
                    Choices = ["auto", .. ExportPresetOps.Names(presets ?? "", kind).Except(["auto", "Back", "Undo change"])],
                },
                _ => setting,
            };
        if (Hosts.SupportsWebThreads(kind))
            yield return new(CliTree.WebThreads, "WasmEnableThreads", Hosts.SupportsWebThreads);
    }
}

internal sealed record ConfigureOptions(bool Show, bool Reset, Dictionary<string, string> Changes, string Configuration = "Release")
{
    internal static ConfigureOptions Read(ParseResult parsed)
    {
        var values = new Dictionary<string, string>();
        foreach (var option in CliTree.Configure.Options)
        {
            if (parsed.GetResult(option) is not { Implicit: false }) continue;
            if (option == CliTree.Reset || option == CliTree.Show || option == CliTree.DryRun || option == CliTree.BuildConfiguration) continue;
            var value = option is Option<bool> flag
                ? parsed.GetValue(flag) ? "true" : "false"
                : parsed.GetValue((Option<string>)option)!;
            values[option.Name[2..]] = option.Name == "--export-preset" ? value : value.ToLowerInvariant();
        }
        var show = parsed.GetValue(CliTree.Show);
        var reset = parsed.GetValue(CliTree.Reset);
        var configuration = parsed.GetValue(CliTree.BuildConfiguration);
        if (configuration != null && !show)
            throw new UsageException("use --configuration with --show to inspect a build. Host overrides apply to all configurations.", Verb.Configure);
        if ((show || reset) && values.Count != 0 || show && reset)
            throw new UsageException("use --show or --reset on its own", Verb.Configure);
        return new(show, reset, values, configuration ?? "Release");
    }
}
