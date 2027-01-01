using System.Text.RegularExpressions;

namespace twodog.pck;

internal readonly record struct ShaderBake(string Method, string? Driver)
{
    internal const string Usage = "Use forward_plus or mobile with optional drivers (e.g. forward_plus:vulkan+d3d12;mobile:metal), gl_compatibility, or none on its own.";

    internal static ShaderBake[]? Parse(string selection)
    {
        if (selection.Trim() == "none") return [];
        var bakes = new List<ShaderBake>();
        foreach (var entry in selection.Split([';', ','], StringSplitOptions.TrimEntries))
        {
            var parts = entry.Split(':', 2);
            if (parts.Length == 1 && entry is "forward_plus" or "mobile" or "gl_compatibility")
                bakes.Add(new(entry, null));
            else if (parts.Length == 2 && parts[0] is "forward_plus" or "mobile")
            {
                foreach (var driver in parts[1].Split('+'))
                {
                    if (driver is not ("vulkan" or "d3d12" or "metal" or "webgpu")) return null;
                    bakes.Add(new(parts[0], driver));
                }
            }
            else return null;
        }
        return bakes.Distinct().ToArray();
    }

    internal bool Supports(string platform) => Driver switch
    {
        null => true,
        "vulkan" => platform is "Windows Desktop" or "Linux" or "macOS" or "Android",
        "d3d12" => platform == "Windows Desktop",
        "metal" => platform is "macOS" or "iOS" or "visionOS",
        "webgpu" => platform is "Windows Desktop" or "Linux" or "macOS" or "Web",
        _ => false,
    };

    internal static string PresetPlatform(string config, string preset)
    {
        var encodedName = Regex.Escape(preset.Replace("\\", "\\\\").Replace("\"", "\\\""));
        foreach (var section in Regex.Split(config, @"(?m)^[ \t]*\["))
        {
            if (!Regex.IsMatch(section, @"^preset\.\d+\]")) continue;
            if (!Regex.IsMatch(section, $@"(?m)^[ \t]*name\s*=\s*""{encodedName}""\s*(;.*)?$")) continue;
            var platform = Regex.Match(section, @"(?m)^[ \t]*platform\s*=\s*""([^""]+)""");
            if (platform.Success) return platform.Groups[1].Value is "Linux/X11" ? "Linux" : platform.Groups[1].Value;
        }
        throw new InvalidDataException($"Cannot determine platform for preset '{preset}' in export_presets.cfg.");
    }
}
