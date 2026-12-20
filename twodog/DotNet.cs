using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace twodog.cli;

/// <summary>
/// The project's .NET version: the game csproj's TargetFramework decides, hosts follow it (a host may be newer, never
/// older: NU1201). Templates are written for <see cref="Default"/> and retargeted as text.
/// </summary>
internal static class DotNet
{
    public const int Default = 10;
    public static readonly int[] Supported = [10, 11];

    private static readonly Regex Tfm = new(@"(?<![\w.])net(1[01])\.0(?!\d)");

    /// <summary>The major of a "netN.0[-platform]" value; null for anything else (properties, old frameworks).</summary>
    public static int? Major(string? tfm) =>
        tfm is not null && Regex.Match(tfm.Trim(), @"^net(\d+)\.0(?!\d)") is { Success: true } m ? int.Parse(m.Groups[1].Value) : null;

    /// <summary>The lowest major a csproj targets (TargetFramework or any TargetFrameworks entry), or null.</summary>
    public static int? Of(XDocument? doc) => doc?.Descendants()
        .Where(e => e.Name.LocalName is "TargetFramework" or "TargetFrameworks")
        .SelectMany(e => e.Value.Split(';')).Select(Major).Where(m => m != null).Min();

    public static int? OfFile(string csproj) => File.Exists(csproj) ? Of(MsBuildXml.Load(csproj)) : null;

    /// <summary>A supported major, or null: older games are raised to the default by the csproj patcher.</summary>
    public static int? Supporting(int? major) => major is { } m && Supported.Contains(m) ? m : null;

    /// <summary>
    /// Text retargeted to <paramref name="major"/>: target frameworks, global.json SDK pins and the comments naming
    /// the SDK. Windows platform versions ("windows10.0.19041.0") are not frameworks and stay.
    /// </summary>
    public static string Retarget(string text, int major)
    {
        text = Tfm.Replace(text, $"net{major}.0");
        // .NET 11 builds browser apps only on the WebAssembly SDK (no AppBundle builder); it serves .NET 10 too.
        if (major >= 11 && text.Contains("<RuntimeIdentifier>browser-wasm</RuntimeIdentifier>"))
            text = text.Replace("<Project Sdk=\"Microsoft.NET.Sdk\">", "<Project Sdk=\"Microsoft.NET.Sdk.WebAssembly\">");
        text = Regex.Replace(text, @"(""version""\s*:\s*"")1[01]\.0\.100""", $"${{1}}{major}.0.100\"");
        text = Regex.Replace(text, @"\.NET 1[01] SDK", $".NET {major} SDK");
        return Regex.Replace(text, @"\b1[01]\.0 feature band", $"{major}.0 feature band");
    }

    /// <summary>Rewrites a file in place when retargeting changes it; MsBuildXml.Write keeps its encoding.</summary>
    public static void RetargetFile(string path, int major) => MsBuildXml.Write(path, Retarget(File.ReadAllText(path), major));

    internal static void PlanRetarget(List<PlannedAction> plan, List<string> warnings, ProjectModel model, int major, bool templatePinsOnly)
    {
        void PlanFile(string path)
        {
            var text = File.ReadAllText(path);
            if (Retarget(text, major) == text) return;
            var relative = Path.GetRelativePath(model.Dir, path).Replace('\\', '/');
            plan.Add(new($"retarget {relative} to .NET {major}", ActionKind.Patch, () => RetargetFile(path, major)));
        }

        foreach (var path in model.HostCsprojs.Prepend(model.GameCsprojPath).OfType<string>()) PlanFile(path);
        foreach (var host in model.Hosts)
        {
            if ((host.ClientDoc ?? host.Doc)?.Descendants("ProjectReference").Any(r =>
                    (string?)r.Attribute("Include") == host.ScriptsReference &&
                    (string?)r.Parent?.Attribute("Label") == ConfigureCommand.Label) == true && File.Exists(host.ScriptsPath))
                PlanFile(host.ScriptsPath);

            var path = Path.Combine(model.Dir, host.Folder, "global.json");
            if (!File.Exists(path)) continue;
            if (!templatePinsOnly) { PlanFile(path); continue; }
            var text = File.ReadAllText(path);
            var template = TemplateAssets.HostFiles(host.Kind, model.BaseName!, host.Folder)
                .FirstOrDefault(f => f.RelativePath == $"{host.Folder}/global.json")?.Text;
            if (template != null && MatchesTemplate(text, template)) PlanFile(path);
            else if (PinProblem(text, major) is { } issue) warnings.Add($"{host.Folder}/{issue}. Custom SDK pin left unchanged.");
        }

        // Package updates preserve the root SDK policy. Configure can move an unchanged template pin too.
        if (templatePinsOnly && model.RootGlobalJsonText is { } root && MatchesTemplate(root, TemplateAssets.RootGlobalJson()))
            PlanFile(Path.Combine(model.Dir, "global.json"));
        else if (RootPinWarning(model.RootGlobalJsonText, major) is { } pin) warnings.Add(pin);
        warnings.AddRange(Caveats(major, model.Hosts.Select(h => h.Kind)));

        static bool MatchesTemplate(string text, string template) =>
            Supported.Any(m => text.ReplaceLineEndings() == Retarget(template, m).ReplaceLineEndings());
    }

    /// <summary>Why a global.json pin cannot build that major (an SDK builds its own major and older ones), or null.</summary>
    public static string? PinProblem(string? globalJson, int major)
    {
        if (globalJson is null) return null;
        var (pin, roll) = DotnetInfo.ParseGlobalJson(globalJson);
        if (pin is null || PinReaches(globalJson, major)) return null;
        return $"global.json pins SDK {pin} ({roll}), which cannot build net{major}.0";
    }

    /// <summary>Whether a global.json pin can resolve an SDK of that major or newer.</summary>
    public static bool PinReaches(string globalJson, int major)
    {
        var (pin, roll) = DotnetInfo.ParseGlobalJson(globalJson);
        return pin is not null && (pin.Major >= major || roll.ToLowerInvariant() is "latestmajor" or "major");
    }

    /// <summary>Report an incompatible SDK policy when the root pin is being preserved.</summary>
    public static string? RootPinWarning(string? globalJson, int major) => PinProblem(globalJson, major) is { } problem
        ? $"{problem} - set its version to {major}.0.100 or its rollForward to latestMajor (global.json left unchanged)"
        : null;

    /// <summary>The ASP.NET Core packages (Blazor hosts) ship per .NET major.</summary>
    public static string AspNetCoreVersion(int major) =>
        major >= 11 ? ToolVersions.AspNetCoreVersionNet11 : ToolVersions.AspNetCoreVersion;

    /// <summary>What a project on that major has to sort out by hand.</summary>
    public static IEnumerable<string> Caveats(int major, IEnumerable<HostKind> kinds)
    {
        if (major > Default && kinds.Contains(HostKind.Maui))
            yield return $"MAUI host: TwoDogMauiVersion ({ToolVersions.MauiVersion}) is a .NET {Default} release and 2dog has no " +
                         $"tested .NET {major} one - set it to a {major}.x Microsoft.Maui.Controls version in {PropsPatcher.FileName}";
    }
}
