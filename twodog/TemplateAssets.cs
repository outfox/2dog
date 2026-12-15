using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace twodog.cli;

/// <summary>
/// Access to the dotnet-new template content embedded in this assembly (LogicalName "tpl/...", sourced from
/// templates/twodog), with the template's literal rename/version tokens substituted at read time.
/// </summary>
internal static class TemplateAssets
{
    private const string SourceName = "Company.Product1";

    public sealed record HostFile(string RelativePath, byte[] Content)
    {
        public string Text => Encoding.UTF8.GetString(Content);
    }

    /// <summary>
    /// All embedded template resource names, normalized to forward slashes (%(RecursiveDir) yields the host OS
    /// separator at build time).
    /// </summary>
    private static readonly IReadOnlyList<string> Names =
        Assembly.GetExecutingAssembly().GetManifestResourceNames()
            .Where(n => Normalize(n).StartsWith("tpl/", StringComparison.Ordinal))
            .ToList();

    private static string Normalize(string resourceName) => resourceName.Replace('\\', '/');

    private static string ReadRaw(string name)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var actual = Names.FirstOrDefault(n => Normalize(n) == name)
                     ?? throw new InvalidOperationException($"Embedded template resource missing: {name}");
        using var stream = assembly.GetManifestResourceStream(actual)!;
        using var reader = new StreamReader(stream);
        // Text comes out with the platform's line breaks: the resource carries those of the checkout it was packed on.
        return reader.ReadToEnd().ReplaceLineEndings();
    }

    private static byte[] ReadRawBytes(string name)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var actual = Names.FirstOrDefault(n => Normalize(n) == name)
                     ?? throw new InvalidOperationException($"Embedded template resource missing: {name}");
        using var stream = assembly.GetManifestResourceStream(actual)!;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>The template's Godot project csproj, tokens substituted.</summary>
    public static string GodotCsproj(string baseName, bool doublePrecision = false, int major = DotNet.Default) =>
        For(major, Substitute(ReadRaw("tpl/Company.Product1.csproj"), baseName, doublePrecision));

    /// <summary>The template's export_presets.cfg (Web preset), verbatim - no tokens.</summary>
    public static string ExportPresets() => ReadRaw("tpl/export_presets.cfg");

    /// <summary>The template's root global.json (wasm-capable SDK pin) for that .NET major - no tokens.</summary>
    public static string RootGlobalJson(int major = DotNet.Default) => For(major, ReadRaw("tpl/global.json"));

    /// <summary>The .gdignore that keeps the Godot editor out of the publish output folder.</summary>
    public static string DistGdIgnore() => ReadRaw("tpl/dist/.gdignore");

    /// <summary>The template's root MSBuild cleanup target, verbatim.</summary>
    public static string RootBuildTargets() => ReadRaw("tpl/Directory.Build.targets");

    /// <summary>The template's root Directory.Build.props: the 2dog version properties, tokens substituted.</summary>
    public static string RootBuildProps(int major = DotNet.Default) =>
        ReplaceTokens(ReadRaw("tpl/Directory.Build.props"), Tokens(SourceName, major: major));

    /// <summary>Templates are written for the default .NET major.</summary>
    private static string For(int major, string text) => major == DotNet.Default ? text : DotNet.Retarget(text, major);

    /// <summary>
    /// The Godot project files a brand-new project needs on top of the ones above: relative path -> content.
    /// </summary>
    public static IEnumerable<(string RelativePath, string Content)> NewProjectFiles(string baseName)
    {
        yield return ("project.godot", Substitute(ReadRaw("tpl/project.godot"), baseName));
        yield return ("main.tscn", ReadRaw("tpl/main.tscn"));
        yield return ("fps_counter.tscn", ReadRaw("tpl/fps_counter.tscn"));
        yield return (".editorconfig", ReadRaw("tpl/.editorconfig"));
        yield return (".gitignore", ReadRaw("tpl/.gitignore"));
        yield return (".vscode/launch.json", ReadRaw("tpl/.vscode/launch.json"));
        yield return (".vscode/tasks.json", Substitute(ReadRaw("tpl/.vscode/tasks.json"), baseName));
        yield return (".vscode/extensions.json", ReadRaw("tpl/.vscode/extensions.json"));
    }

    /// <summary>
    /// Relative target path -> content for every file of a host subtree, with the template's folder name replaced
    /// by the host's actual folder name and the usual rename/version tokens substituted.
    /// </summary>
    public static IEnumerable<HostFile> HostFiles(HostKind kind, string baseName, string folder, bool doublePrecision = false,
        bool webThreads = false, int major = DotNet.Default)
    {
        var sourceFolder = $"{SourceName}.{Hosts.Suffix(kind)}";
        var prefix = $"tpl/{sourceFolder}/";
        foreach (var name in Names.Select(Normalize)
                     .Where(n => n.StartsWith(prefix, StringComparison.Ordinal))
                     .Order())
        {
            // Substitute in file names too (e.g. Company.Product1.2dog.csproj
            // -> MyGame.tools.csproj for a desktop host folder "MyGame.tools").
            var relative = $"{folder}/{Rename(name[prefix.Length..], sourceFolder, folder, baseName)}";
            var content = Path.GetFileName(name).StartsWith("favicon", StringComparison.Ordinal)
                          || name.EndsWith(".png", StringComparison.Ordinal)
                          || name.EndsWith(".ico", StringComparison.Ordinal)
                          || name.EndsWith(".min.js", StringComparison.Ordinal)
                ? ReadRawBytes(name)
                : Encoding.UTF8.GetBytes(For(major, Rename(ReadRaw(name), sourceFolder, folder, baseName, doublePrecision, webThreads, major)));
            yield return new HostFile(relative, content);
        }
    }

    /// <summary>The host folder tokens (they start with the project-wide tokens, so they match first), then the
    /// project-wide tokens.</summary>
    private static string Rename(string text, string sourceFolder, string folder, string baseName, bool doublePrecision = false,
        bool webThreads = false, int major = DotNet.Default) =>
        ReplaceTokens(text, [(sourceFolder, folder), ($"TPLRAWNAME.{Hosts.Suffix(KindOf(sourceFolder))}", folder),
            .. Tokens(baseName, doublePrecision, webThreads, major)]);

    private static HostKind KindOf(string sourceFolder) =>
        Enum.GetValues<HostKind>().First(kind => $"{SourceName}.{Hosts.Suffix(kind)}" == sourceFolder);

    /// <summary>
    /// Literal replacement of the template tokens, mirroring dotnet new: the sourceName token stands in
    /// namespace positions and takes the namespace-safe form, TPLRAWNAME in file names, paths and labels and
    /// takes the base name verbatim. The two differ only for a name the project dictates (assembly_name
    /// "GWJ-97" -> namespace GWJ_97); SanitizeName-derived names are already namespace-safe.
    /// </summary>
    public static string Substitute(string text, string baseName, bool doublePrecision = false) => ReplaceTokens(text, Tokens(baseName, doublePrecision));

    private static (string Token, string Value)[] Tokens(string baseName, bool doublePrecision = false, bool webThreads = false,
        int major = DotNet.Default) =>
    [
        (SourceName, Hosts.NamespaceName(baseName)),
        ("TPLRAWNAME", baseName),
        ("TPLURINAME", Regex.Replace(baseName.ToLowerInvariant(), "[^a-z0-9.+-]+", "-")),
        ("tplandroidname", Hosts.AndroidPackageName(baseName)),
        ("TWODOG_PKG_VERSION", ToolVersions.TwoDogVersion),
        ("NATIVES_PKG_VERSION", ToolVersions.NativesVersion),
        ("GODOT_SDK_VERSION", ToolVersions.GodotSdkVersion),
        ("AVALONIA_PKG_VERSION", ToolVersions.AvaloniaVersion),
        ("MAUI_PKG_VERSION", ToolVersions.MauiVersion),
        ("WINAPPSDK_PKG_VERSION", ToolVersions.WindowsAppSdkVersion),
        ("ASPNETCORE_PKG_VERSION", DotNet.AspNetCoreVersion(major)),
        ("QTBRIDGE_PKG_VERSION", ToolVersions.QtBridgeVersion),
        ("TWODOG_PRECISION_SUFFIX", doublePrecision ? ".double" : ""),
        ("TWODOG_PRECISION", doublePrecision ? "double" : "single"),
        ("TWODOG_WEB_THREADS", webThreads ? "true" : "false"),
    ];

    /// <summary>
    /// One pass, longest token first where two start at the same place: an inserted value is never scanned again,
    /// so a base name containing a token ('mytplandroidname') stays as given.
    /// </summary>
    private static string ReplaceTokens(string text, IEnumerable<(string Token, string Value)> tokens)
    {
        var values = tokens.ToDictionary(t => t.Token, t => t.Value, StringComparer.Ordinal);
        var pattern = string.Join("|", values.Keys.OrderByDescending(token => token.Length).Select(Regex.Escape));
        return Regex.Replace(text, pattern, match => values[match.Value]);
    }
}
