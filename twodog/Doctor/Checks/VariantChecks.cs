namespace twodog.cli;

/// <summary>Static variant checks: literals and simple Configuration conditions, without requiring SDK workloads.</summary>
internal static class VariantChecks
{
    internal static IEnumerable<Finding> Check(DoctorContext ctx, HostModel host)
    {
        // Web targets validate the engine's generic variant as well as their own linking variant.
        if (host.IsWebLike && CheckProperty(ctx, host, "TwoDogVariant", supportsEditor: true, useDefault: false) is { } generic)
            yield return generic;
        if (CheckProperty(ctx, host, host.IsWebLike ? "TwoDogWebVariant" : "TwoDogVariant",
                supportsEditor: HostSettings.SupportsEditor(host.Kind), useDefault: true) is { } finding)
            yield return finding;
    }

    private static Finding? CheckProperty(DoctorContext ctx, HostModel host, string property, bool supportsEditor, bool useDefault)
    {
        var path = host.Kind == HostKind.Blazor ? host.ClientCsprojPath : host.CsprojPath;
        if (path is null) return null;
        var properties = BuildSettings.Properties(path, ctx.Options.Configuration);
        var value = properties.TryGetValue(property, out var entry) ? entry.Value : "";
        var relative = Path.GetRelativePath(ctx.Project.Dir, path).Replace('\\', '/');
        if (value is null)
            return new Finding("host.variant", Category.Hosts, Severity.Info, $"{relative}: {property} needs MSBuild evaluation",
                "static checks cannot resolve this expression or condition; use --build to evaluate the host", Path: relative);
        if (value.Length == 0)
        {
            if (!useDefault || !ctx.BuildHosts.Contains(host)) return null;
            value = DefaultVariant(ctx.Options.Configuration);
        }
        var normalized = value.ToLowerInvariant();
        if (normalized is "release" or "debug" || supportsEditor && normalized == "editor") return null;
        var allowed = supportsEditor ? "release, debug, editor" : "release, debug";
        return new Finding("host.variant", Category.Hosts, Severity.Fail, $"{relative} selects {property} '{value}'",
            $"allowed: {allowed}; {Hosts.Label(host.Kind)} uses the same restrictions at build time",
            $"set {property} to a supported variant, or build with Debug or Release", relative);
    }

    internal static string DefaultVariant(string configuration) => configuration.ToLowerInvariant() switch
    {
        "debug" => "debug",
        "editor" => "editor",
        _ => "release",
    };
}
