using Spectre.Console;

namespace twodog.cli;

internal static class ConfigureView
{
    private static string Name(string key) => key switch
    {
        "dotnet" => ".NET target",
        "double-precision" => "Precision",
        "variant" => "Engine variant",
        "gdscript" => "GDScript",
        "gdextensions" => "GDExtensions",
        "export-compiled" => "Use IL manifest",
        "test-thread" => "Godot test thread",
        "fail-on-errors" => "Fail on Godot errors",
        "fallback" => "Interpreter fallback",
        "native-aot" => "NativeAOT",
        "wasm-aot" => "WebAssembly AOT",
        "ready-to-run" => "ReadyToRun",
        "web-threads" => "Web threads",
        "web-formats" => "Compression formats",
        "web-level" => "Compression level",
        "web-symbols" => "Wasm symbol map",
        "web-keep-originals" => "Keep originals",
        "web-precompress" => "Precompress assets",
        "web-strip-maps" => "Strip source maps",
        "web-size-manifest" => "Size manifest",
        "web-heap" => "Initial Wasm heap",
        "self-contained" => "Self-contained",
        "auto-import" => "Auto-import",
        "trim" => "Trim managed code",
        _ => char.ToUpperInvariant(key[0]) + key[1..].Replace('-', ' '),
    };

    private static string Display(string key, string value) => (key, value) switch
    {
        ("double-precision", "true") => "Double",
        ("double-precision", "false") => "Single",
        ("dotnet", "10" or "11") => ".NET " + value,
        (_, "true") => "On",
        (_, "false") => "Off",
        (_, "il") => "IL",
        ("web-formats", "both") => "Brotli + gzip",
        ("web-formats", "gz") => "gzip",
        ("web-formats", "br") => "Brotli",
        ("web-heap", _) => value.ToUpperInvariant(),
        ("web-level", "smallestsize") => "Smallest size",
        ("web-level", "nocompression") => "No compression",
        ("bake-shaders", "forward_plus,mobile,gl_compatibility") => "All renderers",
        _ => value,
    };

    private static string Value(string key, string value, bool raw = false)
    {
        var color = value switch { "true" => "green", "false" => "grey", _ => "cyan" };
        var text = raw ? value : Display(key, value);
        return $"[bold {color}]{Markup.Escape(text.PadRight(14))}[/]";
    }

    private static string Source(string key, bool overridden) => key == "dotnet" ? "[grey]game target[/]" :
        (overridden ? "[bold magenta]override[/]" : "[grey]inherited[/]") + (key == "double-precision" ? "  [grey]all hosts[/]" : "");

    internal static string Row(string key, string current, string? pending, bool overridden)
    {
        var name = Markup.Escape(Name(key).PadRight(21));
        if (pending == null) return $"  {name}  {Value(key, current)}  {Source(key, overridden)}";
        var previous = pending == current ? "pin value" : "was " + Display(key, current);
        return $"[bold yellow]* {name}[/]  {Value(key, pending)}  [yellow]{Markup.Escape(previous)}[/]" +
            (key is "double-precision" or "dotnet" ? "  [grey]all hosts[/]" : "");
    }

    internal static void Show(string target, string configuration, Dictionary<string, string> settings, List<string> overrides)
    {
        Out.Line($"[bold]{Markup.Escape(target)}[/]  [cyan]{Markup.Escape(configuration)}[/]");
        Out.Line("[grey]  SETTING                 VALUE           SOURCE[/]");
        foreach (var section in settings.GroupBy(p => HostSettings.Section(p.Key)))
        {
            if (settings.Count > 4) Out.Line($"[bold cyan]{section.Key}[/]");
            foreach (var (key, value) in section)
                Out.Line($"  [bold]{("--" + key),-22}[/]  {Value(key, value, raw: true)}  {Source(key, overrides.Contains(key))}");
        }
    }

    internal static void Changes(Dictionary<string, string> settings, Dictionary<string, string> changes)
    {
        if (changes.Count == 0) return;
        Out.Info("[bold]Settings[/]                 [grey]Current[/]         [yellow]Proposed[/]");
        foreach (var (key, value) in changes)
            Out.Info($"  [bold]{("--" + key),-22}[/] [grey]{Markup.Escape(settings[key].PadRight(13))}[/] [yellow]->[/] [bold cyan]{Markup.Escape(value)}[/]");
    }

    internal static bool Edit(string title, Dictionary<string, string> settings, List<string> overrides,
        Dictionary<string, HostSetting> available, ref ConfigureOptions options, bool back, string? reset, Func<string?> conflict)
    {
        var changes = options.Changes;
        string Current(string key) => changes.GetValueOrDefault(key, settings.GetValueOrDefault(key, ""));
        bool Active(string key) => ConfigureCommand.Applies(key, Current);
        while (true)
        {
            var keys = settings.Keys.Where(Active).GroupBy(HostSettings.Section).SelectMany(g => g).ToList();
            if (changes.Count > 0) keys.Insert(0, "Review changes");
            if (reset != null) keys.Add(reset);
            var exit = back ? "Back" : "Cancel";
            if (changes.Count > 0) exit += " (discard changes)";
            var key = Tui.PickStyled(title, keys.Append(exit), k =>
            {
                if (k == "Review changes") return $"[bold green]Review changes ({changes.Count})[/]";
                if (k == reset) return $"[yellow]{k}[/]";
                if (k == exit) return $"[grey]{k}[/]";
                return Row(k, settings[k], changes.GetValueOrDefault(k), overrides.Contains(k));
            }, search: keys.Count > 10, columns: "SETTING                VALUE           SOURCE / CHANGE");
            if (key == exit) { changes.Clear(); return false; }
            if (key == "Review changes")
            {
                if (conflict() is not { } problem) return true;
                Out.Warning(problem);
                continue;
            }
            if (key == reset)
            {
                changes.Clear();
                options = options with { Reset = true };
                return true;
            }
            available.TryGetValue(key, out var item);
            System.CommandLine.Option option = item?.Option ?? (key == "dotnet" ? CliTree.DotNetVersion : CliTree.DoublePrecision);
            var choices = key == "dotnet" ? DotNet.Supported.Select(m => m.ToString()).ToList()
                : (item?.Values ?? ["true", "false"]).ToList();
            if (key == "bake-shaders") choices.Add("Choose drivers");
            if (changes.ContainsKey(key)) choices.Add("Undo change");
            var value = Tui.PickStyled($"{option.Name}  /  {option.Description}", choices.Append("Back"),
                v => v is "Back" or "Undo change" ? $"[grey]{v}[/]" :
                    Value(key, v) + (v == Current(key) ? "  [bold yellow]current[/]" : ""));
            if (key == "bake-shaders" && value == "Choose drivers") value = Tui.ShaderDrivers();
            if (value is "Back" or "") continue;
            if (value == "Undo change" || value == settings[key] && (overrides.Contains(key) || key == "dotnet")) changes.Remove(key);
            else changes[key] = value;
            foreach (var inactive in changes.Keys.Where(k => !Active(k)).ToList()) changes.Remove(inactive);
        }
    }
}
