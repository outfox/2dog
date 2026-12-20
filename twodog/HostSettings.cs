using System.CommandLine;

namespace twodog.cli;

internal sealed record HostSetting(Option Option, string Property, Func<HostKind, bool> Supports,
    string[]? Choices = null, bool Scripts = false)
{
    internal string Key => Option.Name[2..];
    internal string[] Values => Choices ?? ["true", "false"];

    internal string Encode(string value) => Key switch
    {
        "gdscript" => value == "il" ? "true" : "false",
        "fallback" => value == "true" ? "false" : "true",
        "throw-errors" => value == "true" ? "Throw" : "Report",
        _ => value,
    };

    internal string Decode(string value) => Key switch
    {
        "gdscript" => value == "true" ? "il" : "contracts",
        "fallback" => Encode(value),
        "throw-errors" => value == "throw" ? "true" : "false",
        _ => value,
    };
}

internal static class HostSettings
{
    internal static bool SupportsAot(HostKind kind) => kind is HostKind.Desktop or HostKind.Avalonia or HostKind.WinUi or HostKind.Android;
    internal static bool SupportsEditor(HostKind kind) => !Hosts.IsWebLike(kind) && kind is not (HostKind.Android or HostKind.Maui or HostKind.Ios);
    private static bool Desktop(HostKind kind) => kind is HostKind.Desktop or HostKind.Avalonia or HostKind.WinUi or HostKind.WinForms or HostKind.Qt;
    private static bool Runtime(HostKind kind) => kind != HostKind.Editor;

    private static HostSetting Toggle(string name, string description, string property, Func<HostKind, bool> supports, bool scripts = false)
        => new(new Option<bool>("--" + name) { Description = description }, property, supports, Scripts: scripts);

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
        Toggle("export-pack", "Export a Godot pack on publish", "TwoDogExportPack", kind => Desktop(kind) || Hosts.IsWebLike(kind)),
        Toggle("embed-pack", "Embed the pack in the desktop host", "TwoDogEmbedPack", Desktop),
        Toggle("single-file", "Publish a single-file desktop host", "PublishSingleFile", Desktop),
        Toggle("native-aot", "Publish with .NET NativeAOT", "PublishAot", SupportsAot),
        Toggle("wasm-aot", "Compile managed assemblies to WebAssembly ahead of time", "RunAOTCompilation", Hosts.IsWebLike),
    ];

    internal static IEnumerable<HostSetting> For(HostKind kind)
    {
        foreach (var setting in All.Where(s => s.Supports(kind)))
            yield return setting.Key == "variant" && !SupportsEditor(kind)
                ? setting with { Property = Hosts.IsWebLike(kind) ? "TwoDogWebVariant" : setting.Property, Choices = ["release", "debug"] }
                : setting;
        if (Hosts.SupportsWebThreads(kind))
            yield return new(CliTree.WebThreads, "WasmEnableThreads", Hosts.SupportsWebThreads);
    }
}

internal sealed record ConfigureOptions(bool Show, bool Reset, Dictionary<string, string> Changes)
{
    internal static ConfigureOptions Read(ParseResult parsed)
    {
        var values = new Dictionary<string, string>();
        foreach (var option in CliTree.Configure.Options)
        {
            if (parsed.GetResult(option) is not { Implicit: false }) continue;
            if (option == CliTree.Reset || option == CliTree.Show || option == CliTree.DryRun) continue;
            values[option.Name[2..]] = option is Option<bool> flag
                ? parsed.GetValue(flag) ? "true" : "false"
                : parsed.GetValue((Option<string>)option)!.ToLowerInvariant();
        }
        var show = parsed.GetValue(CliTree.Show);
        var reset = parsed.GetValue(CliTree.Reset);
        if ((show || reset) && values.Count != 0 || show && reset)
            throw new UsageException("use --show or --reset on its own", Verb.Configure);
        return new(show, reset, values);
    }
}
