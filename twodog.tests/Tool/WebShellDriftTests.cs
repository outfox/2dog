namespace twodog.tests.ToolTests;

// The web host ships several times (web/webxr/blazor dotnet-new templates and
// their showcase demo hosts). Each template must stay identical to its showcase
// mirror apart from the page title, and the webxr flavor must not drift from
// the web flavor: the shell differs only by the WebXR Layers polyfill block
// and the template Program.cs only by the host label - or fixes silently
// land in only some copies.
[Trait("Precision", "Independent")]
public class WebShellDriftTests
{
    private static string HostFile(string file, params string[] parts) =>
        File.ReadAllText(Path.Combine([HelperToolTestBed.RepoRoot, .. parts, .. file.Split('/')]));

    private static string Shell(params string[] parts) => HostFile("wwwroot/index.html", parts);

    private static string Normalize(string html) => System.Text.RegularExpressions.Regex.Replace(
        html.ReplaceLineEndings("\n"), "<title>.*?</title>", "<title/>");

    [Theory]
    [InlineData("web")]
    [InlineData("webxr")]
    public void TemplateAndShowcaseShells_AreIdenticalModuloTitle(string suffix)
    {
        var template = Shell("templates", "twodog", $"Company.Product1.{suffix}");
        var showcase = Shell("demos", "showcase", $"showcase.{suffix}");

        Assert.Equal(Normalize(template), Normalize(showcase));
    }

    [Fact]
    public void WebXrShell_IsTheWebShellPlusThePolyfillBlock()
    {
        const string polyfillBlock =
            "    <!-- Godot's WebXR support requires the WebXR Layers API, which most browsers\n" +
            "         (including desktop Chrome and the Immersive Web Emulator) still lack.\n" +
            "         The polyfill constructor throws without navigator.xr, so skip it there\n" +
            "         (no WebXR at all means no session to polyfill) and record the outcome\n" +
            "         for smoke checks. -->\n" +
            "    <script src=\"webxr-layers-polyfill.min.js\"></script>\n" +
            "    <script>\n" +
            "        if (navigator.xr) {\n" +
            "            new WebXRLayersPolyfill();\n" +
            "            document.documentElement.setAttribute('data-twodog-xr-layers', 'polyfilled');\n" +
            "        } else {\n" +
            "            document.documentElement.setAttribute('data-twodog-xr-layers', 'unavailable');\n" +
            "        }\n" +
            "    </script>\n";

        var web = Normalize(Shell("templates", "twodog", "Company.Product1.web"));
        var webxr = Normalize(Shell("templates", "twodog", "Company.Product1.webxr"));

        // Exactly once: the shell is the web shell plus ONE polyfill block, so
        // an accidental second copy must fail here rather than be stripped too.
        var index = webxr.IndexOf(polyfillBlock, StringComparison.Ordinal);
        Assert.True(index >= 0, "the webxr shell does not contain the expected polyfill block");
        Assert.Equal(-1, webxr.IndexOf(polyfillBlock, index + 1, StringComparison.Ordinal));

        Assert.Equal(web, webxr.Remove(index, polyfillBlock.Length));
    }

    // The showcase server's one extra line: the signal round trip its page demonstrates.
    private const string ShowcaseSignalRelay = "app.MapSignalRelay(); // showcase only: the signal round trip (SignalRelay.cs)\n";

    // The Blazor host ships twice (template + showcase); everything but the
    // app-specific page must match once the root namespace is aligned.
    [Theory]
    [InlineData("Components/App.razor")]
    [InlineData("Components/Routes.razor")]
    [InlineData("Program.cs")]
    [InlineData("wwwroot/app.css")]
    [InlineData("Client/Program.cs")]
    public void TemplateAndShowcaseBlazorHosts_ShareTheirShell(string file)
    {
        var template = HostFile(file, "templates", "twodog", "Company.Product1.blazor")
            .Replace("Company.Product1.Blazor", "showcase.blazor");
        var showcase = HostFile(file, "demos", "showcase", "showcase.blazor").ReplaceLineEndings("\n");
        if (file == "Program.cs")
        {
            // Exactly once: a second copy must fail here rather than be stripped too.
            var index = showcase.IndexOf(ShowcaseSignalRelay, StringComparison.Ordinal);
            Assert.True(index >= 0, "the showcase Program.cs does not map the signal relay");
            Assert.Equal(-1, showcase.IndexOf(ShowcaseSignalRelay, index + 1, StringComparison.Ordinal));
            showcase = showcase.Remove(index, ShowcaseSignalRelay.Length);
        }

        Assert.Equal(template.ReplaceLineEndings("\n"), showcase);
    }

    // The showcase Programs deliberately differ (the webxr flavor asserts the
    // WebXR interface for CI), but the template Programs must stay in
    // lockstep apart from the host label in the startup line.
    [Fact]
    public void TemplateWebAndWebXrPrograms_DifferOnlyByHostLabel()
    {
        var web = HostFile("Program.cs", "templates", "twodog", "Company.Product1.web").ReplaceLineEndings("\n");
        var webxr = HostFile("Program.cs", "templates", "twodog", "Company.Product1.webxr").ReplaceLineEndings("\n");

        Assert.Equal(web, webxr.Replace("(webxr) starting", "(web) starting"));
    }
}
