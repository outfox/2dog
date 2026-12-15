using System.Text.RegularExpressions;
using twodog.cli;

namespace twodog.tests.ToolTests;

// Coverage for the `2dog` tool (twodog/), which creates Godot projects and
// scaffolds host projects into existing ones. Pure filesystem tests on temp
// directories - no Godot instance involved, so none of these join the "Godot"
// collection. The end-to-end tests additionally shell out to `dotnet sln`,
// exactly like a real run does. The interactive layer (Tui) only gathers the
// values tested here, so it is deliberately not exercised.

/// <summary>Host kinds by their folder suffix, for [InlineData].</summary>
internal static class HostKinds
{
    public static HostKind Of(string suffix) => Hosts.All.Single(k => Hosts.Suffix(k) == suffix);
}

/// <summary>A throwaway directory acting as a fake Godot project root.</summary>
internal sealed class TempProjectDir : IDisposable
{
    public string Dir { get; } = System.IO.Path.Combine(
        System.IO.Path.GetTempPath(), "2dog-add-test-" + Guid.NewGuid().ToString("N"));

    public TempProjectDir() => Directory.CreateDirectory(Dir);

    public string Write(string relativePath, string content)
    {
        var path = System.IO.Path.Combine(Dir, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    public string Write(string relativePath, byte[] content)
    {
        var path = System.IO.Path.Combine(Dir, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    public void Dispose()
    {
        try { Directory.Delete(Dir, recursive: true); }
        catch { /* best effort; temp dir */ }
    }
}

[Trait("Precision", "Independent")]
public class GodotProjectFileTests
{
    private const string Sample =
        """
        ; Engine configuration file.
        config_version=5

        [application]

        config/name="Space Miner"
        config/features=PackedStringArray("4.7")

        [dotnet]

        project/assembly_name="SpaceMiner"
        """;

    [Fact]
    public void Get_ReadsQuotedValueInSection()
    {
        using var tmp = new TempProjectDir();
        var file = new GodotProjectFile(tmp.Write("project.godot", Sample));
        Assert.Equal("Space Miner", file.Get("application", "config/name"));
        Assert.Equal("SpaceMiner", file.Get("dotnet", "project/assembly_name"));
    }

    [Fact]
    public void Get_IsScopedToTheSection()
    {
        using var tmp = new TempProjectDir();
        var file = new GodotProjectFile(tmp.Write("project.godot", Sample));
        Assert.Null(file.Get("application", "project/assembly_name"));
        Assert.Null(file.Get("dotnet", "config/name"));
        Assert.Null(file.Get("application", "config/nonexistent"));
    }

    [Fact]
    public void HasSection_DetectsPresence()
    {
        using var tmp = new TempProjectDir();
        var file = new GodotProjectFile(tmp.Write("project.godot", Sample));
        Assert.True(file.HasSection("dotnet"));
        Assert.False(file.HasSection("rendering"));
    }

    [Fact]
    public void AppendDotnetSection_LeavesExistingBytesUntouched()
    {
        using var tmp = new TempProjectDir();
        const string original = "config_version=5\n\n[application]\n\nconfig/name=\"Game\"\n";
        var path = tmp.Write("project.godot", original);

        new GodotProjectFile(path).AppendDotnetSection("Game");

        var text = File.ReadAllText(path);
        Assert.StartsWith(original, text);
        Assert.Equal("Game", new GodotProjectFile(path).Get("dotnet", "project/assembly_name"));
    }

    [Fact]
    public void AppendDotnetSection_ThrowsWhenSectionExists()
    {
        using var tmp = new TempProjectDir();
        var file = new GodotProjectFile(tmp.Write("project.godot", Sample));
        Assert.Throws<InvalidOperationException>(() => file.AppendDotnetSection("Other"));
    }
}

[Trait("Precision", "Independent")]
public class DeriveBaseNameTests
{
    private static string Derive(TempProjectDir tmp, string projectGodot, string? nameOverride = null)
    {
        var path = tmp.Write("project.godot", projectGodot);
        var options = new ScaffoldOptions { NameOverride = nameOverride };
        return ScaffoldCommand.DeriveBaseName(options, tmp.Dir, new GodotProjectFile(path));
    }

    [Fact]
    public void AssemblyName_IsAuthoritative()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("Foo.csproj", "<Project/>");
        var name = Derive(tmp, "[application]\nconfig/name=\"Something Else\"\n[dotnet]\nproject/assembly_name=\"Foo\"\n");
        Assert.Equal("Foo", name);
    }

    [Fact]
    public void DisplayName_IsSanitizedToAnIdentifier()
    {
        using var tmp = new TempProjectDir();
        Assert.Equal("GWJ_97", Derive(tmp, "[application]\nconfig/name=\"GWJ-97\"\n"));
    }

    [Fact]
    public void DisplayName_WithPunctuationAndGodotEscapes_IsSanitized()
    {
        // project.godot escapes '"' and '\\' inside the quoted value; the unescaped text is what gets sanitized.
        using var tmp = new TempProjectDir();
        Assert.Equal("CGameTheSequel",
            Derive(tmp, "[application]\nconfig/name=\"C# Game: \\\"The Sequel\\\"!\"\n"));
    }

    [Fact]
    public void DisplayName_ThatIsACSharpKeyword_GetsAPrefix()
    {
        using var tmp = new TempProjectDir();
        Assert.Equal("_event", Derive(tmp, "[application]\nconfig/name=\"event\"\n"));
    }

    [Fact]
    public void AssemblyName_MismatchingCsproj_Throws()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("Bar.csproj", "<Project/>");
        var ex = Assert.Throws<ToolException>(() =>
            Derive(tmp, "[dotnet]\nproject/assembly_name=\"Foo\"\n"));
        Assert.Contains("Foo.csproj", ex.Message);
    }

    [Fact]
    public void SoleCsproj_NamesTheProject()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("Bar.csproj", "<Project/>");
        Assert.Equal("Bar", Derive(tmp, "config_version=5\n"));
    }

    [Fact]
    public void MultipleCsprojs_WithoutAssemblyName_Throw()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("Foo.csproj", "<Project/>");
        tmp.Write("Bar.csproj", "<Project/>");
        var ex = Assert.Throws<ToolException>(() => Derive(tmp, "config_version=5\n"));
        Assert.Contains("--name", ex.Message);
    }

    [Fact]
    public void ConfigName_IsSanitizedToAValidStem()
    {
        using var tmp = new TempProjectDir();
        Assert.Equal("MyGame", Derive(tmp, "[application]\nconfig/name=\"My Game!\"\n"));
    }

    [Fact]
    public void DirectoryName_IsTheLastResort()
    {
        using var tmp = new TempProjectDir();
        var name = Derive(tmp, "config_version=5\n");
        // The temp dir starts with a digit and contains '-', so the fallback sanitizes it like any other name.
        Assert.Equal(Hosts.SanitizeName(System.IO.Path.GetFileName(tmp.Dir)), name);
        Assert.NotEqual(System.IO.Path.GetFileName(tmp.Dir), name);
    }

    [Fact]
    public void NameOverride_Wins()
    {
        using var tmp = new TempProjectDir();
        Assert.Equal("My.Tool", Derive(tmp, "[application]\nconfig/name=\"Whatever\"\n", "My.Tool!"));
    }

    [Fact]
    public void NameOverride_ConflictingWithAssemblyName_Throws()
    {
        using var tmp = new TempProjectDir();
        Assert.Throws<ToolException>(() =>
            Derive(tmp, "[dotnet]\nproject/assembly_name=\"Foo\"\n", "Bar"));
    }
}

[Trait("Precision", "Independent")]
public class CsprojPatcherTests
{
    private static readonly string[] HostFolders = ["MyGame.2dog", "MyGame.web", "MyGame.xunit"];

    // Pinned to the SDK version the tool targets so the "older than" warning
    // doesn't fire (the fixture would go stale on every Godot version bump).
    private static readonly string Bare =
        $"""
        <Project Sdk="Godot.NET.Sdk/{ToolVersions.GodotSdkVersion}">
            <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
            </PropertyGroup>
        </Project>
        """;

    [Fact]
    public void AddsAllMissingProperties()
    {
        using var tmp = new TempProjectDir();
        var result = CsprojPatcher.Patch(tmp.Write("MyGame.csproj", Bare), HostFolders);

        Assert.NotNull(result.NewContent);
        Assert.Empty(result.Warnings);
        Assert.Equal(4, result.Added.Count);
        Assert.Contains("Include=\"2dog.godotsharp\"", result.NewContent);
        Assert.Contains("Include=\"2dog.godotsharp.editor\"", result.NewContent);
        Assert.DoesNotContain("DisableImplicitGodot", result.NewContent);
        Assert.Contains("<EnableDynamicLoading>true</EnableDynamicLoading>", result.NewContent);
        Assert.Contains("<AllowUnsafeBlocks>true</AllowUnsafeBlocks>", result.NewContent);
        Assert.DoesNotContain("TwoDogWebBoot", result.NewContent);
        Assert.Contains("MyGame.2dog/**;MyGame.web/**;MyGame.xunit/**", result.NewContent);
        // The original content is preserved verbatim.
        Assert.Contains("<TargetFramework>net10.0</TargetFramework>", result.NewContent);
    }

    // Doctor derives its safe fix from the non-upgrading pass, so a missing TFM must stay an announced change.
    [Fact]
    public void MissingTargetFramework_IsAddedOnlyWhenUpgrading()
    {
        using var tmp = new TempProjectDir();
        var path = tmp.Write("MyGame.csproj", Bare.Replace("<TargetFramework>net10.0</TargetFramework>", ""));
        var safe = CsprojPatcher.Patch(path, HostFolders, upgradeTargetFramework: false);
        Assert.DoesNotContain(safe.Added, a => a.StartsWith("TargetFramework", StringComparison.Ordinal));
        Assert.DoesNotContain("TargetFramework", safe.NewContent);

        var full = CsprojPatcher.Patch(path, HostFolders);
        Assert.Contains("TargetFramework: net10.0", full.Added);
        Assert.Contains("<TargetFramework>net10.0</TargetFramework>", full.NewContent);
    }

    [Fact]
    public void RePatch_IsIdempotent()
    {
        using var tmp = new TempProjectDir();
        var path = tmp.Write("MyGame.csproj", Bare);
        var first = CsprojPatcher.Patch(path, HostFolders);
        File.WriteAllText(path, first.NewContent!);

        var second = CsprojPatcher.Patch(path, HostFolders);
        Assert.Null(second.NewContent);
        Assert.Empty(second.Added);
    }

    [Fact]
    public void UpgradesTargetFrameworkToNet10()
    {
        using var tmp = new TempProjectDir();
        var path = tmp.Write("MyGame.csproj", Bare.Replace("net10.0", "net8.0"));

        var first = CsprojPatcher.Patch(path, HostFolders);

        Assert.NotNull(first.NewContent);
        Assert.Contains("TargetFramework: net10.0", first.Added);
        Assert.Contains("<TargetFramework>net10.0</TargetFramework>", first.NewContent);
        Assert.DoesNotContain("net8.0", first.NewContent);

        File.WriteAllText(path, first.NewContent);
        var second = CsprojPatcher.Patch(path, HostFolders);
        Assert.Null(second.NewContent);
    }

    [Fact]
    public void AddsTargetFrameworkWhenMissing()
    {
        using var tmp = new TempProjectDir();
        var path = tmp.Write("MyGame.csproj", $"<Project Sdk=\"Godot.NET.Sdk/{ToolVersions.GodotSdkVersion}\">\n</Project>");

        var result = CsprojPatcher.Patch(path, HostFolders);

        Assert.Contains("TargetFramework: net10.0", result.Added);
        Assert.Contains("<TargetFramework>net10.0</TargetFramework>", result.NewContent);
    }

    [Fact]
    public void PropertyInConditionedGroup_CountsAsPresent()
    {
        using var tmp = new TempProjectDir();
        var path = tmp.Write("MyGame.csproj",
            """
            <Project Sdk="Godot.NET.Sdk/4.7.0">
                <PropertyGroup Condition="'$(Configuration)' == 'Debug'">
                    <EnableDynamicLoading>true</EnableDynamicLoading>
                </PropertyGroup>
            </Project>
            """);
        var result = CsprojPatcher.Patch(path, HostFolders);
        Assert.DoesNotContain("EnableDynamicLoading", result.Added);
    }

    [Fact]
    public void PartialDefaultItemExcludes_OnlyAddsMissingFolders()
    {
        using var tmp = new TempProjectDir();
        var path = tmp.Write("MyGame.csproj",
            """
            <Project Sdk="Godot.NET.Sdk/4.7.0">
                <PropertyGroup>
                    <DefaultItemExcludes>$(DefaultItemExcludes);MyGame.2dog/**</DefaultItemExcludes>
                </PropertyGroup>
            </Project>
            """);
        var result = CsprojPatcher.Patch(path, HostFolders);
        Assert.NotNull(result.NewContent);
        Assert.Contains(";MyGame.web/**;MyGame.xunit/**", result.NewContent);
        Assert.DoesNotContain(";MyGame.2dog/**;MyGame.web/**", result.NewContent);
    }

    [Fact]
    public void NonGodotSdk_WarnsButStillPatches()
    {
        using var tmp = new TempProjectDir();
        var path = tmp.Write("MyGame.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>");
        var result = CsprojPatcher.Patch(path, HostFolders);
        Assert.Contains(result.Warnings, w => w.Contains("Godot.NET.Sdk"));
        Assert.NotNull(result.NewContent);
    }

    /// <summary>A Godot.NET.Sdk older than the tool's on its own Godot line: the previous patch of a release, otherwise
    /// a prerelease of the tool's Godot version (4.8.0-beta and 4.8.0 have no older patch).</summary>
    internal static string OlderSdkOnTheToolsLine()
    {
        var sdk = PackageVersion.Parse(ToolVersions.GodotSdkVersion)!;
        return !sdk.IsPrerelease && sdk.Build > 0 ? $"{sdk.Major}.{sdk.Minor}.{sdk.Build - 1}" : $"{sdk.Major}.{sdk.Minor}.{sdk.Build}-alpha.1";
    }

    [Fact]
    public void OlderGodotSdk_Warns_OrIsRaisedToTheToolsWhenAsked()
    {
        using var tmp = new TempProjectDir();
        var path = tmp.Write("MyGame.csproj", "<Project Sdk=\"Godot.NET.Sdk/4.2.0\">\n</Project>");
        var result = CsprojPatcher.Patch(path, HostFolders);
        Assert.Contains(result.Warnings, w => w.Contains("older"));
        Assert.Contains("Godot.NET.Sdk/4.2.0", result.NewContent);

        var raised = CsprojPatcher.Patch(path, HostFolders, upgradeGodotSdk: true);
        Assert.Contains($"Godot.NET.Sdk: 4.2.0 -> {ToolVersions.GodotSdkVersion}", raised.Added);
        Assert.Contains($"<Project Sdk=\"Godot.NET.Sdk/{ToolVersions.GodotSdkVersion}\">", raised.NewContent);
        Assert.DoesNotContain(raised.Warnings, w => w.Contains("older"));
        // A move across Godot lines needs the matching editor: said once, in the warnings.
        Assert.Contains(raised.Warnings, w => w.Contains("moves the project from Godot 4.2"));

        // Same line, only the patch level differs: raised silently.
        var older = OlderSdkOnTheToolsLine();
        tmp.Write("MyGame.csproj", $"<Project Sdk=\"Godot.NET.Sdk/{older}\">\n</Project>");
        var sameLine = CsprojPatcher.Patch(path, HostFolders, upgradeGodotSdk: true);
        Assert.Contains($"Godot.NET.Sdk: {older} -> {ToolVersions.GodotSdkVersion}", sameLine.Added);
        Assert.Empty(sameLine.Warnings);
    }

    [Fact]
    public void NewerGodotSdk_IsLeftAlone()
    {
        using var tmp = new TempProjectDir();
        var path = tmp.Write("MyGame.csproj", "<Project Sdk=\"Godot.NET.Sdk/9.0.0\">\n</Project>");
        var result = CsprojPatcher.Patch(path, HostFolders, upgradeGodotSdk: true);
        Assert.Contains("Godot.NET.Sdk/9.0.0", result.NewContent);
        Assert.DoesNotContain(result.Added, a => a.StartsWith("Godot.NET.Sdk", StringComparison.Ordinal));
    }

    [Fact]
    public void XmlDeclaration_IsPreserved()
    {
        using var tmp = new TempProjectDir();
        var path = tmp.Write("MyGame.csproj",
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + Bare);
        var result = CsprojPatcher.Patch(path, HostFolders);
        Assert.NotNull(result.NewContent);
        Assert.StartsWith("<?xml", result.NewContent);
    }

    [Fact]
    public void ScaffoldedGodotCsproj_NeedsNoPatch()
    {
        // Invariant: the csproj the tool itself scaffolds (GDScript-only
        // conversions) must already contain everything the patcher would add.
        using var tmp = new TempProjectDir();
        var path = tmp.Write("MyGame.csproj", TemplateAssets.GodotCsproj("MyGame"));
        var result = CsprojPatcher.Patch(path, HostFolders);
        Assert.Null(result.NewContent);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Bindings_WithAPropertySuffix_CountAsPresent()
    {
        using var tmp = new TempProjectDir();
        var path = tmp.Write("MyGame.csproj",
            """
            <Project Sdk="Godot.NET.Sdk/4.7.2">
                <ItemGroup>
                    <PackageReference Include="2dog.godotsharp$(TwoDogPackageSuffix)" Version="$(TwoDogVersion)" />
                    <PackageReference Include="2dog.godotsharp.editor$(TwoDogPackageSuffix)" Version="$(TwoDogVersion)" />
                </ItemGroup>
            </Project>
            """);
        Assert.Null(CsprojPatcher.PatchBindings(path));
    }
}

[Trait("Precision", "Independent")]
public class SolutionOpsTests
{
    // Classic sln skeleton with one project entry; the separator in the
    // project path is parameterized because solution tooling has differed
    // across SDK versions and platforms.
    private static string WebSln(string sep) =>
        $$"""
        Microsoft Visual Studio Solution File, Format Version 12.00
        # Visual Studio Version 17
        Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "MyGame.web", "MyGame.web{{sep}}MyGame.web.csproj", "{11111111-2222-3333-4444-555555555555}"
        EndProject
        Global
        	GlobalSection(ProjectConfigurationPlatforms) = postSolution
        		{11111111-2222-3333-4444-555555555555}.Debug|Any CPU.ActiveCfg = Debug|Any CPU
        		{11111111-2222-3333-4444-555555555555}.Debug|Any CPU.Build.0 = Debug|Any CPU
        		{11111111-2222-3333-4444-555555555555}.Release|Any CPU.ActiveCfg = Release|Any CPU
        		{11111111-2222-3333-4444-555555555555}.Release|Any CPU.Build.0 = Release|Any CPU
        	EndGlobalSection
        EndGlobal
        """;

    [Theory]
    [InlineData("\\")]
    [InlineData("/")]
    public void ExcludeFromSolutionBuild_StripsBuildLines_KeepsActiveCfg(string sep)
    {
        using var tmp = new TempProjectDir();
        var sln = tmp.Write("MyGame.sln", WebSln(sep));
        const string webRelative = "MyGame.web/MyGame.web.csproj";

        Assert.True(SolutionOps.HasSolutionBuildEntries(sln, webRelative));
        Assert.True(SolutionOps.ExcludeFromSolutionBuild(sln, webRelative));

        var text = File.ReadAllText(sln);
        Assert.DoesNotContain(".Build.0", text);
        Assert.Contains(".Debug|Any CPU.ActiveCfg", text);
        Assert.Contains(".Release|Any CPU.ActiveCfg", text);

        // Nothing left to strip: both probes now report clean.
        Assert.False(SolutionOps.HasSolutionBuildEntries(sln, webRelative));
        Assert.False(SolutionOps.ExcludeFromSolutionBuild(sln, webRelative));
    }

    [Fact]
    public void ExcludeFromSolutionBuild_UnknownProject_ReturnsFalse()
    {
        using var tmp = new TempProjectDir();
        var sln = tmp.Write("MyGame.sln", WebSln("\\"));
        Assert.False(SolutionOps.ExcludeFromSolutionBuild(sln, "Other.web/Other.web.csproj"));
        Assert.Contains(".Build.0", File.ReadAllText(sln));
    }

    [Fact]
    public void ExcludeFromSolutionBuild_Slnx_AddsBuildFalseWithoutOtherChanges()
    {
        using var tmp = new TempProjectDir();
        var slnx = tmp.Write("MyGame.slnx",
            """
            <Solution>
              <Project Path="MyGame.web/MyGame.web.csproj" />
            </Solution>
            """);

        Assert.True(SolutionOps.ExcludeFromSolutionBuild(slnx, "MyGame.web/MyGame.web.csproj"));

        Assert.Equal(
            """
            <Solution>
              <Project Path="MyGame.web/MyGame.web.csproj">
                <Build Project="false" />
              </Project>
            </Solution>
            """,
            File.ReadAllText(slnx));
    }

    [Fact]
    public void Add_MapsGodotExportReleaseToRelease_ForNewHostAndTests()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", "[application]\nconfig/name=\"Game\"\n\n[dotnet]\nproject/assembly_name=\"Game\"\n");
        tmp.Write("Game.csproj", "<Project Sdk=\"Godot.NET.Sdk/4.7.2\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        const string game = """
                              <Project Path="Game.csproj">
                                <BuildType Solution="ExportRelease|*" Project="Debug" />
                              </Project>
                            """;
        var slnx = tmp.Write("Game.slnx",
            $"""
            <Solution>
              <Configurations>
                <BuildType Name="Debug" />
                <BuildType Name="ExportDebug" />
                <BuildType Name="ExportRelease" />
                <BuildType Name="Release" />
              </Configurations>
            {game}
            </Solution>
            """);

        Assert.Equal(0, CliConsole.Run("add", tmp.Dir, "--generic", "--xunit", "--no-web", "--no-restore", "--yes").ExitCode);

        var text = File.ReadAllText(slnx);
        Assert.Contains(game.Replace("\r\n", "\n"), text.Replace("\r\n", "\n"));
        var added = System.Xml.Linq.XDocument.Parse(text).Descendants("Project")
            .Where(p => (string?)p.Attribute("Path") != "Game.csproj").ToList();
        Assert.Equal(2, added.Count);
        foreach (var project in added)
        {
            string? Mapped(string solution) => (string?)project.Elements("BuildType")
                .FirstOrDefault(b => (string?)b.Attribute("Solution") == solution)?.Attribute("Project");
            Assert.Equal("Release", Mapped("ExportRelease|*"));
            Assert.Equal("Debug", Mapped("ExportDebug|*"));
        }
    }

    [Fact]
    public void New_PublishesDesktopProfilesAndWebHostsIntoGdIgnoredDist()
    {
        using var tmp = new TempProjectDir();
        var dir = System.IO.Path.Combine(tmp.Dir, "Game");
        Assert.Equal(0, CliConsole.Run("new", "Game", dir, "--generic", "--web", "--no-restore").ExitCode);

        foreach (var rid in new[] { "win-x64", "linux-x64", "osx-arm64" })
        {
            var profile = File.ReadAllText(System.IO.Path.Combine(dir, "Game.2dog", "Properties", "PublishProfiles", $"{rid}.pubxml"));
            Assert.Contains($"<RuntimeIdentifier>{rid}</RuntimeIdentifier>", profile);
            foreach (var setting in new[] { "SelfContained", "PublishSingleFile", "IncludeNativeLibrariesForSelfExtract",
                         "PublishReadyToRun", "TwoDogEmbedPack" })
                Assert.Contains($"<{setting}>true</{setting}>", profile);
            Assert.Contains($"/../dist/$(MSBuildProjectName)/{rid}/</PublishDir>", profile);
        }
        var msix = System.Xml.Linq.XElement.Load(System.IO.Path.Combine(dir, "Game.2dog", "Properties", "PublishProfiles", "win-x64-msix.pubxml"));
        Assert.Equal("win-x64.pubxml", (string?)msix.Element("Import")?.Attribute("Project"));
        var pack = msix.Elements("Target").Single(t => (string?)t.Attribute("AfterTargets") == "Publish");
        Assert.Contains("TwoDogEmbedDesktopPack", ((string)pack.Attribute("DependsOnTargets")!).Split(';'));
        Assert.Contains("<WasmAppDir>$(MSBuildProjectDirectory)/../dist/$(MSBuildProjectName)</WasmAppDir>",
            File.ReadAllText(System.IO.Path.Combine(dir, "Game.web", "Game.web.csproj")));
        Assert.True(File.Exists(System.IO.Path.Combine(dir, "dist", ".gdignore")));
        var ignore = File.ReadAllLines(System.IO.Path.Combine(dir, ".gitignore"));
        Assert.Contains("/dist/**", ignore);
        Assert.Contains("!/dist/.gdignore", ignore);
        Assert.DoesNotContain("AppBundle/", ignore);
    }

    // A classic .sln migration makes callers list projects the .slnx already has; their mappings must stay.
    [Fact]
    public void AddProjects_MapsOnlyNewProjects_WithEscapedPathsAndInheritedConfigurations()
    {
        using var tmp = new TempProjectDir();
        const string sdk = "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n";
        var old = tmp.Write("Old/Old.csproj", sdk + "  </PropertyGroup>\n</Project>\n");
        var added = tmp.Write("A&B/A&B.csproj",
            sdk + "    <Configurations>$(Configurations);Editor</Configurations>\n  </PropertyGroup>\n</Project>\n");
        const string existing = """
                                  <Project Path="Old/Old.csproj">
                                    <BuildType Solution="ExportRelease|*" Project="Debug" />
                                  </Project>
                                """;
        var slnx = tmp.Write("Game.slnx",
            $"""
            <Solution>
              <Configurations>
                <BuildType Name="Debug" />
                <BuildType Name="ExportDebug" />
                <BuildType Name="ExportRelease" />
                <BuildType Name="Release" />
              </Configurations>
            {existing}
            </Solution>
            """);

        CliConsole.Capture(() =>
        {
            SolutionOps.AddProjects(slnx, [old, added]);
            return 0;
        });

        var text = File.ReadAllText(slnx);
        Assert.Contains(existing.Replace("\r\n", "\n"), text.Replace("\r\n", "\n"));
        var project = System.Xml.Linq.XDocument.Parse(text).Descendants("Project")
            .Single(p => ((string?)p.Attribute("Path"))!.Replace('\\', '/') == "A&B/A&B.csproj");
        Assert.Equal("Release", (string?)project.Elements("BuildType")
            .Single(b => (string?)b.Attribute("Solution") == "ExportRelease|*").Attribute("Project"));
    }

    [Fact]
    public void MigrateToSlnx_BacksUpAndReplacesClassicSolution()
    {
        using var tmp = new TempProjectDir();
        var sln = tmp.Write("MyGame.sln", WebSln("\\"));
        var original = File.ReadAllBytes(sln);

        CliConsole.Capture(() =>
        {
            SolutionOps.MigrateToSlnx(sln);
            return 0;
        });

        var slnx = System.IO.Path.ChangeExtension(sln, ".slnx");
        Assert.False(File.Exists(sln));
        Assert.True(File.Exists(slnx));
        Assert.Contains("<Solution>", File.ReadAllText(slnx));
        Assert.True(SolutionOps.ContainsProject(slnx, "MyGame.web.csproj"));
        Assert.Equal(original, File.ReadAllBytes(sln + ".old"));
        Assert.Equal((slnx, true), SolutionOps.Locate(tmp.Dir, "MyGame"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    public void MigrateToSlnx_NumbersBackupsWithoutOverwriting(int existingBackups)
    {
        using var tmp = new TempProjectDir();
        var sln = tmp.Write("MyGame.sln", WebSln("\\"));
        var original = File.ReadAllBytes(sln);
        var backups = new Dictionary<string, byte[]>();
        for (var number = 0; number < existingBackups; number++)
        {
            var path = sln + ".old" + (number == 0 ? "" : $".{number}");
            File.WriteAllText(path, $"previous backup {number}");
            backups.Add(path, File.ReadAllBytes(path));
        }

        CliConsole.Capture(() =>
        {
            SolutionOps.MigrateToSlnx(sln);
            return 0;
        });

        Assert.Equal(original, File.ReadAllBytes($"{sln}.old.{existingBackups}"));
        foreach (var (path, content) in backups)
            Assert.Equal(content, File.ReadAllBytes(path));
        Assert.False(File.Exists(sln));
        Assert.True(File.Exists(System.IO.Path.ChangeExtension(sln, ".slnx")));
    }

    [Fact]
    public void MigrateToSlnx_FailedConversionKeepsOriginalAndBackup()
    {
        using var tmp = new TempProjectDir();
        var sln = tmp.Write("MyGame.sln", "not a valid solution");
        var original = File.ReadAllBytes(sln);

        CliConsole.Capture(() =>
        {
            Assert.Throws<ToolException>(() => SolutionOps.MigrateToSlnx(sln));
            return 0;
        });

        Assert.Equal(original, File.ReadAllBytes(sln));
        Assert.Equal(original, File.ReadAllBytes(sln + ".old"));
        Assert.False(File.Exists(System.IO.Path.ChangeExtension(sln, ".slnx")));
    }

    [Fact]
    public void MigrateToSlnx_ExistingDestinationLeavesFilesUntouched()
    {
        using var tmp = new TempProjectDir();
        var sln = tmp.Write("MyGame.sln", WebSln("\\"));
        var slnx = tmp.Write("MyGame.slnx", "<Solution />");
        var original = File.ReadAllBytes(sln);
        var destination = File.ReadAllBytes(slnx);

        Assert.Throws<ToolException>(() => SolutionOps.MigrateToSlnx(sln));

        Assert.Equal(original, File.ReadAllBytes(sln));
        Assert.Equal(destination, File.ReadAllBytes(slnx));
        Assert.False(File.Exists(sln + ".old"));
    }

    [Fact]
    public void Locate_NoSolution_YieldsCreationPath()
    {
        using var tmp = new TempProjectDir();
        var (path, exists) = SolutionOps.Locate(tmp.Dir, "MyGame");
        Assert.False(exists);
        Assert.Equal(System.IO.Path.Combine(tmp.Dir, "MyGame.sln"), path);
    }

    [Fact]
    public void Locate_SingleSolution_IsReused()
    {
        using var tmp = new TempProjectDir();
        var sln = tmp.Write("Whatever.sln", "");
        var (path, exists) = SolutionOps.Locate(tmp.Dir, "MyGame");
        Assert.True(exists);
        Assert.Equal(sln, path);
    }

    [Fact]
    public void Locate_MultipleSolutions_PrefersTheOneContainingTheProject()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("Other.sln", "");
        var containing = tmp.Write("Real.sln", "\"MyGame.csproj\"");
        var (path, exists) = SolutionOps.Locate(tmp.Dir, "MyGame");
        Assert.True(exists);
        Assert.Equal(containing, path);
    }

    [Fact]
    public void Locate_AmbiguousSolutions_Throw()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("A.sln", "");
        tmp.Write("B.sln", "");
        Assert.Throws<ToolException>(() => SolutionOps.Locate(tmp.Dir, "MyGame"));
    }
}

[Trait("Precision", "Independent")]
public class TemplateAssetsTests
{
    [Theory]
    [InlineData("2dog")]
    [InlineData("avalonia")]
    [InlineData("qt")]
    [InlineData("repl")]
    [InlineData("winforms")]
    [InlineData("winui")]
    public void DesktopHostsRegisterTheirOwnUriSchemeOnStartup(string suffix)
    {
        var files = TemplateAssets.HostFiles(HostKinds.Of(suffix), "MyGame", $"MyGame.{suffix}");
        var program = files.Single(f => f.RelativePath == $"MyGame.{suffix}/Program.cs").Text;
        Assert.Contains($"PrepareUriStartup(\"twodog-mygame-{suffix}\", ref args, registerOnStartup: true)", program);
    }

    private static void AssertNoTokens(string text)
    {
        Assert.DoesNotContain("Company.Product1", text);
        Assert.DoesNotContain("TPLRAWNAME", text);
        Assert.DoesNotContain("PKG_VERSION", text);
        Assert.DoesNotContain("GODOT_SDK_VERSION", text);
    }

    // Theories take the folder suffix rather than the HostKind itself: xUnit
    // needs public test methods, and the tool's types are internal.
    [Theory]
    [InlineData("2dog")]
    [InlineData("editor")]
    [InlineData("web")]
    [InlineData("webxr")]
    [InlineData("xunit")]
    [InlineData("nunit")]
    [InlineData("repl")]
    [InlineData("winforms")]
    [InlineData("winui")]
    [InlineData("maui")]
    [InlineData("avalonia")]
    [InlineData("qt")]
    [InlineData("blazor")]
    public void HostFiles_SubstituteTokensInPathsAndContent(string suffix)
    {
        var files = TemplateAssets.HostFiles(HostKinds.Of(suffix), "MyGame", $"MyGame.{suffix}").ToList();
        Assert.NotEmpty(files);
        Assert.Contains(files, f => f.RelativePath == $"MyGame.{suffix}/MyGame.{suffix}.csproj");
        Assert.Contains(files, f => f.RelativePath.EndsWith(".gdignore"));

        foreach (var file in files)
        {
            Assert.StartsWith($"MyGame.{suffix}/", file.RelativePath);
            AssertNoTokens(file.RelativePath);
            AssertNoTokens(file.Text);
        }
    }

    [Theory]
    [InlineData("2dog")]
    [InlineData("editor")]
    [InlineData("web")]
    [InlineData("webxr")]
    [InlineData("xunit")]
    [InlineData("nunit")]
    [InlineData("repl")]
    [InlineData("winforms")]
    [InlineData("winui")]
    [InlineData("maui")]
    [InlineData("avalonia")]
    [InlineData("qt")]
    [InlineData("blazor")]
    public void HostFiles_CustomFolder_RenamesFolderAndProject(string suffix)
    {
        // A second host of the same kind lives in a freely named folder; the
        // csproj follows the folder, the game assembly reference does not.
        var kind = HostKinds.Of(suffix);
        var files = TemplateAssets.HostFiles(kind, "MyGame", "MyGame.extra").ToList();

        Assert.Contains(files, f => f.RelativePath == "MyGame.extra/MyGame.extra.csproj");
        foreach (var file in files)
        {
            Assert.StartsWith("MyGame.extra/", file.RelativePath);
            AssertNoTokens(file.RelativePath);
            AssertNoTokens(file.Text);
        }

        // The Blazor host is a server + client pair: the game reference sits in the client.
        var csprojs = files.Where(f => f.RelativePath.EndsWith(".csproj")).Select(f => f.Text).ToList();
        Assert.Contains(csprojs, c => c.Contains("../MyGame.csproj"));
        Assert.All(csprojs, c => Assert.DoesNotContain($"MyGame.{Hosts.Suffix(kind)}", c));
    }

    [Fact]
    public void GodotCsproj_HasNoTokens_AndExcludesHostFolders()
    {
        var csproj = TemplateAssets.GodotCsproj("MyGame");
        AssertNoTokens(csproj);
        Assert.Contains("MyGame.2dog/**", csproj);
        Assert.Contains("MyGame.web/**", csproj);
        Assert.Contains("MyGame.xunit/**", csproj);
    }

    [Theory]
    [InlineData("2dog")]
    [InlineData("avalonia")]
    [InlineData("editor")]
    [InlineData("qt")]
    [InlineData("repl")]
    [InlineData("winforms")]
    [InlineData("winui")]
    public void DesktopHost_ShipsItsApplicationIconUnaltered(string suffix)
    {
        var files = TemplateAssets.HostFiles(HostKinds.Of(suffix), "MyGame", $"MyGame.{suffix}").ToList();
        var csproj = files.Single(f => f.RelativePath == $"MyGame.{suffix}/MyGame.{suffix}.csproj").Text;
        Assert.Contains("<ApplicationIcon>2dog.ico</ApplicationIcon>", csproj);

        // Token replacement or an LFS pointer would break the last image's bounds.
        var icon = files.Single(f => f.RelativePath == $"MyGame.{suffix}/2dog.ico").Content;
        Assert.Equal(new byte[] { 0, 0, 1, 0 }, icon[..4]);
        var last = 6 + 16 * (BitConverter.ToUInt16(icon, 4) - 1);
        Assert.Equal(icon.Length, BitConverter.ToInt32(icon, last + 8) + BitConverter.ToInt32(icon, last + 12));
    }

    [Fact]
    public void WebHost_IncludesReferencedFavicons()
    {
        foreach (var suffix in new[] { "web", "webxr" })
        {
            var files = TemplateAssets.HostFiles(HostKinds.Of(suffix), "MyGame", $"MyGame.{suffix}").ToList();
            var index = files.Single(f => f.RelativePath.EndsWith("wwwroot/index.html")).Text;

            foreach (var favicon in new[]
                     {
                         "favicon.ico", "favicon.svg", "favicon-16x16.png", "favicon-32x32.png", "favicon-96x96.png",
                     })
            {
                Assert.Single(files, f => f.RelativePath.EndsWith($"wwwroot/{favicon}"));
                Assert.Contains($"href=\"{favicon}\"", index);
            }
        }
    }

    [Fact]
    public void WebXrHost_ShipsAndWiresTheLayersPolyfill()
    {
        var files = TemplateAssets.HostFiles(HostKind.WebXr, "MyGame", "MyGame.webxr").ToList();
        var index = files.Single(f => f.RelativePath.EndsWith("wwwroot/index.html")).Text;

        Assert.Single(files, f => f.RelativePath.EndsWith("wwwroot/webxr-layers-polyfill.min.js"));
        Assert.Contains("src=\"webxr-layers-polyfill.min.js\"", index);
        Assert.Contains("new WebXRLayersPolyfill()", index);
    }
}

[Trait("Precision", "Independent")]
public class ExportPresetOpsTests
{
    private const string DesktopPreset =
        """
        [preset.0]

        name="Windows Desktop"
        platform="Windows Desktop"

        [preset.0.options]

        binary_format/architecture="x86_64"
        """;

    [Fact]
    public void HasPreset_MatchesExactName()
    {
        Assert.True(ExportPresetOps.HasPreset(DesktopPreset, "Windows Desktop"));
        Assert.False(ExportPresetOps.HasPreset(DesktopPreset, "Web"));
        Assert.False(ExportPresetOps.HasPreset(DesktopPreset, "Windows"));
    }

    [Fact]
    public void AppendText_RenumbersPastExistingPresets()
    {
        var text = ExportPresetOps.AppendText(DesktopPreset, ExportPresetOps.WebPresetName);
        Assert.Contains("[preset.1]", text);
        Assert.Contains("[preset.1.options]", text);
        Assert.DoesNotContain("[preset.0]", text);
        Assert.Contains("name=\"Web\"", text);
        Assert.Contains("variant/extensions_support=true", text);
        Assert.Contains("variant/thread_support=false", text);
    }

    [Fact]
    public void AppendText_OnEmptyFile_StartsAtZero()
    {
        var text = ExportPresetOps.AppendText("", ExportPresetOps.WebPresetName);
        Assert.Contains("[preset.0]", text);
        Assert.Contains("[preset.0.options]", text);
    }

    [Theory]
    [InlineData("Windows Desktop")]
    [InlineData("Linux")]
    [InlineData("macOS")]
    public void AppendText_ExtractsSingleDesktopPreset(string presetName)
    {
        var text = ExportPresetOps.AppendText(DesktopPreset, presetName);
        Assert.Contains("[preset.1]", text);
        Assert.Contains("[preset.1.options]", text);
        Assert.True(ExportPresetOps.HasPreset(text, presetName));
        // Only the requested preset: never the whole template file.
        Assert.False(ExportPresetOps.HasPreset(text, ExportPresetOps.WebPresetName));
        Assert.DoesNotContain("[preset.2]", text);
    }
}

// Full `2dog add` runs on a scratch GDScript-only project, including the
// `dotnet sln` subprocess steps (restore is skipped). These prove the two
// contractual behaviors: a fresh add scaffolds the complete nested
// layout, and a re-run changes nothing.
[Trait("Precision", "Independent")]
public class AddEndToEndTests
{
    private const string GdScriptProject =
        """
        ; Engine configuration file.
        config_version=5

        [application]

        config/name="Space Miner"
        """;

    private static ScaffoldOptions Options(string dir, bool dryRun = false, bool web = true, bool tests = true)
    {
        var options = new ScaffoldOptions { ProjectPath = dir, DryRun = dryRun, Restore = false };
        var excluded = new List<HostKind>();
        if (!web) excluded.Add(HostKind.Web);
        if (!tests) excluded.Add(HostKind.Tests);
        var project = ScaffoldCommand.Open(options);
        options.Hosts = HostSelection.Defaults(excluded, project);
        if (tests && !project.ExistingHosts.Any(h => h.Kind == HostKind.Tests))
            options.Hosts.Add(new(HostKind.Tests, Hosts.AllocateFolder(HostKind.Tests, project.BaseName, project.TakenFolders)));
        return options;
    }

    /// <summary>Plans and applies a run the way the CLI does, with console
    /// output captured so plan/progress lines stay out of the test log.</summary>
    private static int Run(ScaffoldOptions options) => RunCaptured(options).ExitCode;

    private static (int ExitCode, string Stdout, string Stderr) RunCaptured(ScaffoldOptions options) =>
        CliConsole.Capture(() => ScaffoldCommand.Run(ScaffoldCommand.Open(options), options).ExitCode);

    [Fact]
    public void Add_HyphenatedAssemblyName_KeepsFilesAndSanitizesNamespaces()
    {
        // The Godot editor requires res://<assembly_name>.csproj, so "GWJ-97" stays the file and assembly
        // name; the namespaces the hosts declare must still compile.
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", "config_version=5\n\n[application]\n\nconfig/name=\"GWJ-97\"\n\n" +
                                   "[dotnet]\n\nproject/assembly_name=\"GWJ-97\"\n");
        tmp.Write("GWJ-97.csproj", "<Project Sdk=\"Godot.NET.Sdk/4.7.0\"><PropertyGroup>" +
                                   "<TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");

        var options = new ScaffoldOptions { ProjectPath = tmp.Dir, Restore = false };
        var project = ScaffoldCommand.Open(options);
        options.Hosts = HostSelection.FromFlags(CommandLine.Parse(["add", "--generic", "--xunit", "--blazor"]), project);
        Assert.Equal(0, RunCaptured(options).ExitCode);

        var tests = File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "GWJ-97.xunit", "BasicTests.cs"));
        Assert.Contains("namespace GWJ_97.Tests;", tests);
        var testsCsproj = File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "GWJ-97.xunit", "GWJ-97.xunit.csproj"));
        Assert.Contains("<RootNamespace>GWJ_97.Tests</RootNamespace>", testsCsproj);
        Assert.Contains("../GWJ-97.csproj", testsCsproj);

        var desktopCsproj = File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "GWJ-97.2dog", "GWJ-97.2dog.csproj"));
        Assert.Contains("<RootNamespace>GWJ_97</RootNamespace>", desktopCsproj);
        Assert.Contains("'GWJ-97.2dog'", desktopCsproj);
        var program = File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "GWJ-97.2dog", "Program.cs"));
        Assert.Contains("new Engine(\"GWJ-97\"", program);

        var blazor = System.IO.Path.Combine(tmp.Dir, "GWJ-97.blazor");
        Assert.Contains("using GWJ_97.Blazor.Components;", File.ReadAllText(System.IO.Path.Combine(blazor, "Program.cs")));
        var client = File.ReadAllText(System.IO.Path.Combine(blazor, "Client", "GWJ-97.blazor.Client.csproj"));
        Assert.Contains("<RootNamespace>GWJ_97.Blazor.Client</RootNamespace>", client);
        Assert.Contains("<TrimmerRootAssembly Include=\"GWJ-97\"/>", client);

        // No C# source may spell the raw name into a namespace position.
        foreach (var file in Directory.EnumerateFiles(tmp.Dir, "*.cs", SearchOption.AllDirectories))
            Assert.DoesNotContain("GWJ-97.", File.ReadAllText(file));
        foreach (var file in Directory.EnumerateFiles(tmp.Dir, "*", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("Company.Product1", text);
            Assert.DoesNotContain("TPLRAWNAME", text);
        }
    }

    [Fact]
    public void Add_KeywordAssemblyName_KeepsFilesAndPrefixesNamespaces()
    {
        // An existing project called "event" keeps event.csproj; the code it gets must still parse.
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", "config_version=5\n\n[application]\n\nconfig/name=\"event\"\n\n" +
                                   "[dotnet]\n\nproject/assembly_name=\"event\"\n");
        tmp.Write("event.csproj", "<Project Sdk=\"Godot.NET.Sdk/4.7.0\"><PropertyGroup>" +
                                  "<TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");

        var options = new ScaffoldOptions { ProjectPath = tmp.Dir, Restore = false };
        var project = ScaffoldCommand.Open(options);
        options.Hosts = HostSelection.FromFlags(CommandLine.Parse(["add", "--generic", "--xunit"]), project);
        Assert.Equal(0, RunCaptured(options).ExitCode);

        var tests = File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "event.xunit", "BasicTests.cs"));
        Assert.Contains("namespace _event.Tests;", tests);
        Assert.Contains("../event.csproj",
            File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "event.xunit", "event.xunit.csproj")));
        var desktopCsproj = File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "event.2dog", "event.2dog.csproj"));
        Assert.Contains("<RootNamespace>_event</RootNamespace>", desktopCsproj);
        Assert.Contains("new Engine(\"event\"",
            File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "event.2dog", "Program.cs")));
    }

    private static string Snapshot(string dir) =>
        string.Join("\n---\n", Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(f => f + "\n" + File.ReadAllText(f)));

    [Fact]
    public void DryRun_ChangesNothing()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", GdScriptProject);
        var before = Snapshot(tmp.Dir);

        Assert.Equal(0, Run(Options(tmp.Dir, dryRun: true)));

        Assert.Equal(before, Snapshot(tmp.Dir));
        Assert.Single(Directory.EnumerateFileSystemEntries(tmp.Dir, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Add_PreservesExistingIgnoresAndKeepsDistMarkerTrackable()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", GdScriptProject);
        var path = tmp.Write(".gitignore", ".godot/\ndist/");

        Assert.Equal(0, Run(Options(tmp.Dir)));
        Assert.Equal(0, Run(Options(tmp.Dir)));

        Assert.Equal(".godot/\ndist/\n!/dist/\n/dist/**\n!/dist/.gdignore\n", File.ReadAllText(path));
    }

    [Fact]
    public void Add_GdScriptOnlyProject_ScaffoldsFullLayout_AndReRunIsNoOp()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", GdScriptProject);
        var originalProjectGodot = File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "project.godot"));

        Assert.Equal(0, Run(Options(tmp.Dir)));

        // Nested-always layout: Godot csproj + sln at root, hosts nested
        // behind .gdignore.
        foreach (var expected in new[]
                 {
                    "SpaceMiner.csproj", "SpaceMiner.slnx", "Directory.Build.targets", "export_presets.cfg", "global.json",
                     "SpaceMiner.2dog/SpaceMiner.2dog.csproj", "SpaceMiner.2dog/.gdignore",
                     "SpaceMiner.web/SpaceMiner.web.csproj", "SpaceMiner.web/.gdignore", "SpaceMiner.web/Directory.Build.props",
                     "SpaceMiner.xunit/SpaceMiner.xunit.csproj", "SpaceMiner.xunit/.gdignore",
                 })
            Assert.True(File.Exists(System.IO.Path.Combine(tmp.Dir, expected)), $"missing {expected}");

        Assert.Equal(["/dist/**", "!/dist/.gdignore"], File.ReadAllLines(System.IO.Path.Combine(tmp.Dir, ".gitignore")));
        Assert.DoesNotContain("AppBundle/", File.ReadAllLines(System.IO.Path.Combine(tmp.Dir, "SpaceMiner.web", ".gitignore")));

        // project.godot: original bytes untouched, [dotnet] section appended.
        var projectGodot = File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "project.godot"));
        Assert.StartsWith(originalProjectGodot, projectGodot);
        Assert.Contains("project/assembly_name=\"SpaceMiner\"", projectGodot);

        // No template tokens leak into any created file.
        foreach (var file in Directory.EnumerateFiles(tmp.Dir, "*", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("Company.Product1", text);
            Assert.DoesNotContain("TPLRAWNAME", text);
        }

        // The sln contains all four projects; the web host keeps ActiveCfg
        // entries but is excluded from plain solution builds (wasm-tools).
        var sln = System.IO.Path.Combine(tmp.Dir, "SpaceMiner.slnx");
        foreach (var project in new[]
                 {
                     "SpaceMiner.csproj", "SpaceMiner.2dog.csproj",
                     "SpaceMiner.web.csproj", "SpaceMiner.xunit.csproj",
                 })
            Assert.True(SolutionOps.ContainsProject(sln, project), $"{project} missing from sln");
        Assert.Contains("<Build Project=\"false\" />", File.ReadAllText(sln));

        // Re-run: byte-identical no-op.
        var snapshot = Snapshot(tmp.Dir);
        Assert.Equal(0, Run(Options(tmp.Dir)));
        Assert.Equal(snapshot, Snapshot(tmp.Dir));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Add_UnchangedOptionalHosts_DoNotProbeWorkloadsOrRestore(bool installed)
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", GdScriptProject);
        Assert.Equal(ExitCodes.Ok, Run(Options(tmp.Dir)));
        var before = Snapshot(tmp.Dir);
        var options = Options(tmp.Dir);
        options.Restore = true;
        var prompts = 0;
        options.ConfirmWorkloadInstall = _ => { prompts++; return false; };
        var runner = new FakeProcessRunner(request => request.Args.SequenceEqual(["workload", "list"])
            ? FakeProcessRunner.Result(request, 0, "Installed Workload Id", "--------------------",
                installed ? "wasm-tools  10.0.100  SDK" : "", "")
            : throw new Exception("the workload-only check must not install or restore"));
        ScaffoldResult? result = null;

        var run = CliConsole.Capture(() =>
        {
            result = ScaffoldCommand.Run(ScaffoldCommand.Open(options), options, actions =>
            {
                // Reject a restore at planning time, before a real restore could run in this regression test.
                Assert.DoesNotContain(actions, action => action.Kind == ActionKind.Restore);
                return true;
            }, runner);
            return result.ExitCode;
        });

        Assert.Equal(ExitCodes.Ok, run.ExitCode);
        Assert.Empty(result!.Actions);
        Assert.Empty(runner.Requests);
        Assert.Equal(0, prompts);
        Assert.Equal(before, Snapshot(tmp.Dir));
    }

    [Fact]
    public void Add_ExistingCsproj_LeavesWebBootToTheBindings()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", GdScriptProject);
        tmp.Write("SpaceMiner.csproj",
            $"""
            <Project Sdk="Godot.NET.Sdk/{ToolVersions.GodotSdkVersion}">
                <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework>
                </PropertyGroup>
            </Project>
            """);

        Assert.Equal(0, Run(Options(tmp.Dir)));

        // 2dog.godotsharp generates TwoDogWebBoot when unsafe code is allowed; no file is scaffolded.
        Assert.Empty(Directory.EnumerateFiles(tmp.Dir, "TwoDogWebBoot.cs", SearchOption.AllDirectories));
        var csproj = File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "SpaceMiner.csproj"));
        Assert.Contains("<AllowUnsafeBlocks>true</AllowUnsafeBlocks>", csproj);
        Assert.Contains("Include=\"2dog.godotsharp\"", csproj);
        Assert.DoesNotContain("TwoDogWebBoot", csproj);
    }

    [Fact]
    public void Add_OlderProject_BringsTheSdkAndTheVersionBlockToTheTool()
    {
        // A project set up by an older tool: its hosts reference the version block, the game csproj names the
        // Godot.NET.Sdk. Adding a host must leave everything on the running tool's versions, or it does not build.
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", GdScriptProject);
        Assert.Equal(0, Run(Options(tmp.Dir, web: false)));

        var csprojPath = System.IO.Path.Combine(tmp.Dir, "SpaceMiner.csproj");
        var propsPath = System.IO.Path.Combine(tmp.Dir, "Directory.Build.props");
        var olderSdk = CsprojPatcherTests.OlderSdkOnTheToolsLine();
        File.WriteAllText(csprojPath, File.ReadAllText(csprojPath).Replace($"Godot.NET.Sdk/{ToolVersions.GodotSdkVersion}", $"Godot.NET.Sdk/{olderSdk}"));
        File.WriteAllText(propsPath, File.ReadAllText(propsPath)
            .Replace($"<TwoDogVersion>{ToolVersions.TwoDogVersion}</TwoDogVersion>", "<TwoDogVersion>4.7.0.1</TwoDogVersion>")
            .Replace($"<TwoDogGodotVersion>{ToolVersions.GodotSdkVersion}</TwoDogGodotVersion>", $"<TwoDogGodotVersion>{olderSdk}</TwoDogGodotVersion>"));

        var options = new ScaffoldOptions { ProjectPath = tmp.Dir, Restore = false };
        var project = ScaffoldCommand.Open(options);
        options.Hosts = HostSelection.FromFlags(CommandLine.Parse(["add", "--web"]), project);
        var run = CliConsole.Capture(() => ScaffoldCommand.Run(project, options).ExitCode);
        Assert.Equal(0, run.ExitCode);

        Assert.Contains($"<Project Sdk=\"Godot.NET.Sdk/{ToolVersions.GodotSdkVersion}\">", File.ReadAllText(csprojPath));
        var block = PropsPatcher.Read(propsPath);
        Assert.Equal(ToolVersions.TwoDogVersion, block["TwoDogVersion"]);
        Assert.Equal(ToolVersions.GodotSdkVersion, block["TwoDogGodotVersion"]);
        Assert.Contains($"Godot.NET.Sdk: {olderSdk} -> {ToolVersions.GodotSdkVersion}", run.Stdout);
        Assert.Contains("TwoDogVersion 4.7.0.1 ->", run.Stdout);
    }

    [Fact]
    public void Add_ProjectTwoDogWebBoot_IsLeftAlone()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", GdScriptProject);
        tmp.Write("SpaceMiner.csproj",
            $"""
            <Project Sdk="Godot.NET.Sdk/{ToolVersions.GodotSdkVersion}">
                <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework>
                </PropertyGroup>
            </Project>
            """);
        tmp.Write("TwoDogWebBoot.cs", "// legacy layout\n");

        var run = RunCaptured(Options(tmp.Dir));
        Assert.Equal(0, run.ExitCode);
        Assert.DoesNotContain("TwoDogWebBoot", run.Stderr);

        // A project's own TwoDogWebBoot replaces the generated one, so it stays as it is.
        Assert.Equal("// legacy layout\n", File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "TwoDogWebBoot.cs")));
        Assert.False(File.Exists(System.IO.Path.Combine(tmp.Dir, "SpaceMiner.web", "TwoDogWebBoot.cs")));
        Assert.DoesNotContain("TwoDogWebBoot", File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "SpaceMiner.csproj")));
    }

    [Fact]
    public void Add_ExistingNet8Project_UpgradesToNet10()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", GdScriptProject);
        tmp.Write("SpaceMiner.csproj",
            $"""
            <Project Sdk="Godot.NET.Sdk/{ToolVersions.GodotSdkVersion}">
                <PropertyGroup>
                    <TargetFramework>net8.0</TargetFramework>
                </PropertyGroup>
            </Project>
            """);

        Assert.Equal(0, Run(Options(tmp.Dir, web: false, tests: false)));

        var csproj = File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "SpaceMiner.csproj"));
        Assert.Contains("<TargetFramework>net10.0</TargetFramework>", csproj);
        Assert.DoesNotContain("net8.0", csproj);
    }

    [Fact]
    public void Add_LeavesAnUnrelatedFolderThatLooksLikeAHostAlone()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", GdScriptProject);
        tmp.Write("SpaceMiner.xunit/notes.md", "hand-written GDScript test notes");

        Assert.Equal(0, Run(Options(tmp.Dir)));

        Assert.Equal(
            ["notes.md"],
            Directory.EnumerateFileSystemEntries(System.IO.Path.Combine(tmp.Dir, "SpaceMiner.xunit"))
                .Select(e => System.IO.Path.GetFileName(e)!).ToArray());
        Assert.True(File.Exists(System.IO.Path.Combine(tmp.Dir, "SpaceMiner.xunit2", "SpaceMiner.xunit2.csproj")));
    }

    [Fact]
    public void Add_ExistingExportPresets_AppendsMissingPresets_WithoutRewriting()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", GdScriptProject);
        const string existing =
            """
            [preset.0]

            name="Windows Desktop"
            platform="Windows Desktop"

            [preset.0.options]

            binary_format/architecture="x86_64"
            """;
        tmp.Write("export_presets.cfg", existing);

        Assert.Equal(0, Run(Options(tmp.Dir)));

        // Web plus the two missing desktop presets are appended; the
        // pre-existing Windows Desktop preset is kept, never duplicated.
        var text = File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "export_presets.cfg"));
        Assert.StartsWith(existing, text);
        Assert.Contains("[preset.1]", text);
        Assert.Contains("[preset.2]", text);
        Assert.Contains("[preset.3]", text);
        Assert.DoesNotContain("[preset.4]", text);
        Assert.Contains("name=\"Web\"", text);
        Assert.Contains("variant/extensions_support=true", text);
        Assert.Contains("variant/thread_support=false", text);
        Assert.Contains("name=\"Linux\"", text);
        Assert.Contains("name=\"macOS\"", text);
        Assert.Single(Regex.Matches(text, "name=\"Windows Desktop\""));

        // Re-run: every preset is detected, nothing appended twice.
        var snapshot = Snapshot(tmp.Dir);
        Assert.Equal(0, Run(Options(tmp.Dir)));
        Assert.Equal(snapshot, Snapshot(tmp.Dir));
    }

    [Fact]
    public void Add_ExistingGlobalJson_IsNeverTouched()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", GdScriptProject);
        // latestMajor from the lowest 10.0 band: the add pipeline runs
        // `dotnet sln` inside this directory, so the pin must resolve with
        // whatever SDK the runner has (a bare version pin means latestPatch
        // and only accepts one band - broke on a runner with only 10.0.3xx,
        // and a 10.0.302 floor broke on one with only 10.0.301).
        const string existing = """{ "sdk": { "version": "10.0.100", "rollForward": "latestMajor" } }""";
        tmp.Write("global.json", existing);

        // The root global.json is the user's SDK policy: --force overwrites
        // scaffolded files, but never this one.
        var options = Options(tmp.Dir);
        options.Force = true;
        var run = RunCaptured(options);
        Assert.Equal(0, run.ExitCode);
        Assert.Contains("global.json already exists - left untouched", run.Stderr);

        Assert.Equal(existing, File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "global.json")));
    }

    // Opt-in host kinds (never in the default set) share one end-to-end scaffold flow;
    // per-kind rows carry the flag, folder suffix, a csproj marker, and the expected files
    // (the kind itself comes from HostKinds.Of - internal types can't be theory parameters).
    [Theory]
    [InlineData("--editor", "editor", "<TwoDogVariant>editor</TwoDogVariant>",
        new[] { "Program.cs", "Directory.Build.props", "app.manifest" })]
    [InlineData("--winforms", "winforms", "<UseWindowsForms>true</UseWindowsForms>",
        new[] { "Program.cs", "MainForm.cs", "app.manifest" })]
    [InlineData("--winui", "winui", "<UseWinUI>true</UseWinUI>",
        new[] { "Program.cs", "App.cs", "MainWindow.cs", "app.manifest" })]
    [InlineData("--maui", "maui", "<UseMaui>true</UseMaui>",
        new[] { "MauiProgram.cs", "App.cs", "MainPage.cs", "Platforms/Windows/App.xaml", "Platforms/Android/MainActivity.cs", "Platforms/Android/MainApplication.cs", "Platforms/iOS/AppDelegate.cs", "Platforms/iOS/SceneDelegate.cs", "Platforms/iOS/Info.plist" })]
    [InlineData("--ios", "ios", "<TwoDogIosGameAssembly>SpaceMiner</TwoDogIosGameAssembly>",
        new[] { "Main.cs", "AppDelegate.cs", "SceneDelegate.cs", "Info.plist", "Entitlements.plist", "Resources/LaunchScreen.storyboard", "Assets.xcassets/AppIcon.appiconset/appicon.png", "global.json" })]
    [InlineData("--avalonia", "avalonia", "2dog.avalonia",
        new[] { "Program.cs", "App.cs", "MainWindow.cs", "app.manifest" })]
    [InlineData("--qt", "qt", "2dog.qt",
        new[] { "Program.cs", "GameControls.cs", "Main.qml", "app.manifest" })]
    [InlineData("--webxr", "webxr", "<TwoDogWebXR>true</TwoDogWebXR>",
        new[] { "Program.cs", "wwwroot/index.html", "wwwroot/webxr-layers-polyfill.min.js" })]
    [InlineData("--blazor", "blazor", "<TwoDogBlazor>true</TwoDogBlazor>",
        new[] { "Program.cs", "Properties/launchSettings.json", "Components/App.razor", "Client/SpaceMiner.blazor.Client.csproj", "Client/Pages/Home.razor" })]
    public void Add_OptInHost_ScaffoldsOnExplicitFlagOnly(
        string flag, string suffix, string csprojMarker, string[] extraFiles)
    {
        var kind = HostKinds.Of(suffix);
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", GdScriptProject);

        // The default set never contains the opt-in host ...
        Assert.Equal(0, Run(Options(tmp.Dir)));
        Assert.False(Directory.Exists(System.IO.Path.Combine(tmp.Dir, $"SpaceMiner.{suffix}")));

        // ... but its flag scaffolds it beside the others.
        var options = new ScaffoldOptions { ProjectPath = tmp.Dir, Restore = false };
        var project = ScaffoldCommand.Open(options);
        options.Hosts = HostSelection.FromFlags(CommandLine.Parse(["add", flag]), project);
        Assert.Equal(0, ScaffoldCommand.Run(project, options).ExitCode);

        var host = System.IO.Path.Combine(tmp.Dir, $"SpaceMiner.{suffix}");
        foreach (var expected in (string[])[$"SpaceMiner.{suffix}.csproj", ".gdignore", .. extraFiles])
            Assert.True(File.Exists(System.IO.Path.Combine(host, expected)), $"missing {expected}");

        var csproj = File.ReadAllText(System.IO.Path.Combine(host, $"SpaceMiner.{suffix}.csproj"));
        Assert.Contains(csprojMarker, csproj);
        // The Blazor host's game reference lives in its nested client project.
        var gameReferencingCsproj = kind is HostKind.Blazor
            ? File.ReadAllText(System.IO.Path.Combine(host, "Client", $"SpaceMiner.{suffix}.Client.csproj"))
            : csproj;
        Assert.Contains("../SpaceMiner.csproj", gameReferencingCsproj);

        // The game project excludes the new folder, the sln picked it up, and
        // a re-scan recognizes the host by content.
        Assert.Contains($"SpaceMiner.{suffix}/**",
            File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "SpaceMiner.csproj")));
        Assert.True(SolutionOps.ContainsProject(
            System.IO.Path.Combine(tmp.Dir, "SpaceMiner.slnx"), $"SpaceMiner.{suffix}.csproj"));
        Assert.Contains(HostScan.Find(tmp.Dir),
            h => h.Kind == kind && h.Folder == $"SpaceMiner.{suffix}");
    }

    [Fact]
    public void Add_ExistingWebHostWithoutASolution_ExcludesItFromTheNewSolution()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", GdScriptProject);
        Assert.Equal(0, Run(Options(tmp.Dir)));
        var slnx = System.IO.Path.Combine(tmp.Dir, "SpaceMiner.slnx");
        File.Delete(slnx);

        // Nothing new to scaffold: the run only recreates the solution, and the existing web host must leave
        // plain builds of it just like a freshly created one.
        Assert.Equal(0, Run(Options(tmp.Dir)));
        Assert.True(SolutionOps.ContainsProject(slnx, "SpaceMiner.web.csproj"));
        Assert.True(SolutionOps.IsExcludedFromSolutionBuild(slnx, "SpaceMiner.web/SpaceMiner.web.csproj"));

        var snapshot = Snapshot(tmp.Dir);
        Assert.Equal(0, Run(Options(tmp.Dir)));
        Assert.Equal(snapshot, Snapshot(tmp.Dir));
    }

    [Fact]
    public void Add_ReExcludesABlazorClient_TheSolutionLetBackIn()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", GdScriptProject);
        var options = Options(tmp.Dir, web: false, tests: false);
        options.Hosts = [new HostSpec(HostKind.Blazor, "SpaceMiner.blazor")];
        Assert.Equal(0, Run(options));

        var slnx = System.IO.Path.Combine(tmp.Dir, "SpaceMiner.slnx");
        const string server = "SpaceMiner.blazor/SpaceMiner.blazor.csproj";
        const string client = "SpaceMiner.blazor/Client/SpaceMiner.blazor.Client.csproj";
        Assert.True(SolutionOps.IsExcludedFromSolutionBuild(slnx, client));

        // Drop the client's exclusion only; the server keeps its own.
        var text = File.ReadAllText(slnx);
        var block = Regex.Match(text,
            "<Project Path=\"SpaceMiner\\.blazor[\\\\/]Client[\\\\/]SpaceMiner\\.blazor\\.Client\\.csproj\">.*?</Project>",
            RegexOptions.Singleline);
        Assert.True(block.Success);
        File.WriteAllText(slnx, text.Replace(block.Value, Regex.Replace(block.Value, "\\s*<Build Project=\"false\" />", "")));
        Assert.False(SolutionOps.IsExcludedFromSolutionBuild(slnx, client));
        Assert.True(SolutionOps.IsExcludedFromSolutionBuild(slnx, server));

        Assert.Equal(0, Run(Options(tmp.Dir, web: false, tests: false)));
        Assert.True(SolutionOps.IsExcludedFromSolutionBuild(slnx, client));
        Assert.True(SolutionOps.IsExcludedFromSolutionBuild(slnx, server));
    }

    [Fact]
    public void Add_NoWebNoTests_PrunesScaffoldingAndExcludes()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", GdScriptProject);

        Assert.Equal(0, Run(Options(tmp.Dir, web: false, tests: false)));

        Assert.True(Directory.Exists(System.IO.Path.Combine(tmp.Dir, "SpaceMiner.2dog")));
        Assert.False(Directory.Exists(System.IO.Path.Combine(tmp.Dir, "SpaceMiner.web")));
        Assert.False(Directory.Exists(System.IO.Path.Combine(tmp.Dir, "SpaceMiner.xunit")));
        // The root global.json (wasm SDK pin) only comes with the web host.
        Assert.False(File.Exists(System.IO.Path.Combine(tmp.Dir, "global.json")));

        // DefaultItemExcludes lists only the hosts that exist; the guarded web
        // bootstrap Compile Include stays (matching dotnet-new output - inert
        // via its Exists condition until a web host appears).
        var csproj = File.ReadAllText(System.IO.Path.Combine(tmp.Dir, "SpaceMiner.csproj"));
        Assert.Contains("SpaceMiner.2dog/**", csproj);
        Assert.DoesNotContain("SpaceMiner.web/**", csproj);
        Assert.DoesNotContain("SpaceMiner.xunit", csproj);
    }
}

[Trait("Precision", "Independent")]
public class HostsTests
{
    [Fact]
    public void AllocateFolder_UsesTheDefaultNameWhenFree()
    {
        Assert.Equal("MyGame.2dog", Hosts.AllocateFolder(HostKind.Desktop, "MyGame", []));
        Assert.Equal("MyGame.xunit", Hosts.AllocateFolder(HostKind.Tests, "MyGame", []));
    }

    [Fact]
    public void AllocateFolder_NumbersPastTakenNames()
    {
        string[] taken = ["MyGame.2dog", "MyGame.2dog2"];
        Assert.Equal("MyGame.2dog3", Hosts.AllocateFolder(HostKind.Desktop, "MyGame", taken));
        // Matching is case-insensitive: folders collide on Windows regardless.
        Assert.Equal("MyGame.web2", Hosts.AllocateFolder(HostKind.Web, "MyGame", ["mygame.web"]));
    }

    // One stem serves as folder, assembly name and namespace, so it must be a
    // valid dotted identifier: "GWJ-97" once produced `namespace GWJ-97.Tests;`.
    [Theory]
    [InlineData("My Game!", "MyGame")]
    [InlineData("my-game_1.x", "my_game_1.x")]
    [InlineData("GWJ-97", "GWJ_97")]
    [InlineData("97 Games", "_97Games")]
    [InlineData("Studio..Game.2", "Studio.Game._2")]
    public void SanitizeName_ProducesIdentifierSafeStems(string input, string expected) =>
        Assert.Equal(expected, Hosts.SanitizeName(input));

    // A name the project dictates stays as is for files; only the namespace form changes.
    [Theory]
    [InlineData("MyGame", "MyGame")]
    [InlineData("GWJ-97", "GWJ_97")]
    [InlineData("Studio.2d Game", "Studio._2d_Game")]
    public void NamespaceName_ReplacesInvalidIdentifierCharacters(string input, string expected) =>
        Assert.Equal(expected, Hosts.NamespaceName(input));

    // Whitespace is the common case for a Godot display name ("My Game") and also the one .NET publish
    // silently mishandles, so every kind of it must vanish from a stem: it is dropped, never kept or
    // turned into '_', and a digit exposed at a segment start still gets its '_' prefix.
    [Theory]
    [InlineData("My Game", "MyGame")]
    [InlineData("  My Game  ", "MyGame")]
    [InlineData("My   Game", "MyGame")]
    [InlineData("My\tGame\r\n", "MyGame")]
    [InlineData("My\u00a0Game\u3000Two", "MyGameTwo")]
    [InlineData("Studio . My Game", "Studio.MyGame")]
    [InlineData("Studio. 2d Game", "Studio._2dGame")]
    [InlineData("My Game v 2", "MyGamev2")]
    public void SanitizeName_DropsAllWhitespace(string input, string expected)
    {
        var name = Hosts.SanitizeName(input);
        Assert.Equal(expected, name);
        Assert.DoesNotContain(name!, char.IsWhiteSpace);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("\t\r\n")]
    [InlineData(" . ")]
    [InlineData(" - _ ")]
    public void SanitizeName_RejectsWhitespaceOnlyNames(string input) =>
        Assert.Null(Hosts.SanitizeName(input));

    // The namespace form keeps a spaced name's shape so it stays recognizable next to the file name
    // ("Fast Dragon.csproj" -> namespace Fast_Dragon); each whitespace character becomes one '_'.
    [Theory]
    [InlineData("My Game", "My_Game")]
    [InlineData("My  Game", "My__Game")]
    [InlineData(" My Game ", "_My_Game_")]
    [InlineData("My\tGame", "My_Game")]
    [InlineData("My\u00a0Game", "My_Game")]
    [InlineData("Studio. 2d Game", "Studio._2d_Game")]
    [InlineData("Fast Dragon.Tests", "Fast_Dragon.Tests")]
    public void NamespaceName_ReplacesEachWhitespaceCharacterWithUnderscore(string input, string expected)
    {
        var ns = Hosts.NamespaceName(input);
        Assert.Equal(expected, ns);
        Assert.DoesNotContain(ns, char.IsWhiteSpace);
    }

    // A Godot display name is free text ("C# Game: The Sequel!"), so every punctuation and symbol
    // character must go; letters of any script are identifier characters and stay. An emoji is a
    // surrogate pair, which IsLetterOrDigit rejects half by half, so no lone surrogate can survive.
    [Theory]
    [InlineData("C# Game", "CGame")]
    [InlineData("Game #1", "Game1")]
    [InlineData("@$%&Game!?", "Game")]
    [InlineData("Game: \"The Sequel\"", "GameTheSequel")]
    [InlineData("a/b\\c|d*e<f>g", "abcdefg")]
    [InlineData("Game (2024) [beta] {x} +1 =2 ~3 `4 ^5 ;6 ,7 '8", "Game2024betax12345678")]
    [InlineData("Game \U0001F3AE Two", "GameTwo")]
    [InlineData("\u00dcbergame", "\u00dcbergame")]
    [InlineData("\u30b2\u30fc\u30e0", "\u30b2\u30fc\u30e0")]
    public void SanitizeName_DropsPunctuationAndSymbols(string input, string expected)
    {
        var name = Hosts.SanitizeName(input);
        Assert.Equal(expected, name);
        Assert.All(name!, c => Assert.True(char.IsLetterOrDigit(c) || c is '.' or '_'));
    }

    // Each UTF-16 unit that is not an identifier character becomes one '_', so an emoji yields two.
    [Theory]
    [InlineData("C# Game", "C__Game")]
    [InlineData("Game #1", "Game__1")]
    [InlineData("a/b\\c:d", "a_b_c_d")]
    [InlineData("Game (2024)", "Game__2024_")]
    [InlineData("Game\U0001F3AE", "Game__")]
    [InlineData("\u00dcbergame.\u30b2\u30fc\u30e0", "\u00dcbergame.\u30b2\u30fc\u30e0")]
    public void NamespaceName_ReplacesPunctuationAndSymbols(string input, string expected)
    {
        var ns = Hosts.NamespaceName(input);
        Assert.Equal(expected, ns);
        Assert.All(ns, c => Assert.True(char.IsLetterOrDigit(c) || c is '.' or '_'));
    }

    // A stem is also a namespace, and 'namespace event.Tests;' does not parse: reserved keywords get the
    // same '_' prefix as a digit-leading segment. Contextual keywords and other casings are fine.
    [Theory]
    [InlineData("event", "_event")]
    [InlineData("class.Tests", "_class.Tests")]
    [InlineData("My.new.Game", "My._new.Game")]
    [InlineData("Event", "Event")]
    [InlineData("var", "var")]
    [InlineData("record", "record")]
    public void SanitizeName_PrefixesCSharpKeywords(string input, string expected) =>
        Assert.Equal(expected, Hosts.SanitizeName(input));

    // Godot appends '_' to an assembly name that collides with its own (path_utils.cpp), and the editor
    // then wants res://<that name>.csproj, so the stem 2dog picks must be the one Godot will use.
    [Theory]
    [InlineData("GodotSharp", "GodotSharp_")]
    [InlineData("GodotSharpEditor", "GodotSharpEditor_")]
    [InlineData("Godot.SourceGenerators", "Godot.SourceGenerators_")]
    [InlineData("Godot Sharp", "GodotSharp_")]
    [InlineData("godotsharp", "godotsharp")]
    [InlineData("GodotSharp2", "GodotSharp2")]
    public void SanitizeName_SuffixesGodotReservedAssemblyNames(string input, string expected) =>
        Assert.Equal(expected, Hosts.SanitizeName(input));

    [Theory]
    [InlineData("event", "_event")]
    [InlineData("my-class", "my_class")]
    [InlineData("Studio.event.2", "Studio._event._2")]
    [InlineData("Event", "Event")]
    [InlineData("GodotSharp", "GodotSharp")]
    public void NamespaceName_PrefixesCSharpKeywords(string input, string expected) =>
        Assert.Equal(expected, Hosts.NamespaceName(input));

    // Names that survive the character filter but are pure path syntax would
    // write outside the project root once combined into a path.
    [Theory]
    [InlineData("")]
    [InlineData("!!")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("../..")]
    [InlineData("._-")]
    public void SanitizeName_RejectsNamesWithoutALetterOrDigit(string input) =>
        Assert.Null(Hosts.SanitizeName(input));
}

[Trait("Precision", "Independent")]
public class HostScanTests
{
    [Theory]
    [InlineData("2dog")]
    [InlineData("editor")]
    [InlineData("web")]
    [InlineData("webxr")]
    [InlineData("xunit")]
    [InlineData("nunit")]
    [InlineData("repl")]
    [InlineData("winforms")]
    [InlineData("winui")]
    [InlineData("maui")]
    [InlineData("avalonia")]
    [InlineData("qt")]
    [InlineData("blazor")]
    public void Classify_RecognizesScaffoldedHosts_ByContentNotName(string suffix)
    {
        var kind = HostKinds.Of(suffix);
        var csproj = TemplateAssets.HostFiles(kind, "MyGame", "some.folder")
            .Single(f => f.RelativePath == "some.folder/some.folder.csproj").Text;
        Assert.Equal(kind, HostScan.Classify(csproj, "some.folder"));
    }

    [Fact]
    public void Classify_IgnoresUnrelatedProjects()
    {
        Assert.Null(HostScan.Classify("<Project Sdk=\"Microsoft.NET.Sdk\"></Project>", "tools"));
    }

    [Fact]
    public void Find_ListsEveryHostInTheProject()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", "config_version=5\n");
        foreach (var (kind, folder) in new[]
                 {
                     (HostKind.Desktop, "MyGame.2dog"), (HostKind.Desktop, "MyGame.server"), (HostKind.Editor, "MyGame.editor"),
                     (HostKind.Web, "MyGame.web"), (HostKind.WebXr, "MyGame.webxr"), (HostKind.Tests, "MyGame.xunit"),
                     (HostKind.WinForms, "MyGame.winforms"), (HostKind.WinUi, "MyGame.winui"),
                     (HostKind.Avalonia, "MyGame.avalonia"), (HostKind.Qt, "MyGame.qt"), (HostKind.Blazor, "MyGame.blazor"),
                 })
            foreach (var (path, content) in TemplateAssets.HostFiles(kind, "MyGame", folder))
                tmp.Write(path, content);

        // Neither one is a host: no csproj named after the folder, and a
        // plain project that knows nothing about Godot.
        tmp.Write("assets/readme.txt", "");
        tmp.Write("tools/tools.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");

        var hosts = HostScan.Find(tmp.Dir);

        Assert.Equal(
            [("MyGame.2dog", HostKind.Desktop), ("MyGame.avalonia", HostKind.Avalonia),
             ("MyGame.blazor", HostKind.Blazor),
             ("MyGame.editor", HostKind.Editor), ("MyGame.qt", HostKind.Qt), ("MyGame.server", HostKind.Desktop),
             ("MyGame.web", HostKind.Web), ("MyGame.webxr", HostKind.WebXr),
             ("MyGame.winforms", HostKind.WinForms), ("MyGame.winui", HostKind.WinUi), ("MyGame.xunit", HostKind.Tests)],
            hosts.Select(h => (h.Folder, h.Kind)).Order().ToArray());
    }
}

[Trait("Precision", "Independent")]
public class CommandLineTests
{
    [Fact]
    public void NoArguments_MeanVersionInfoPlusUsage()
    {
        var cmd = CommandLine.Parse([]);
        Assert.Equal(Verb.None, cmd.Verb);
        Assert.False(cmd.HostFlagsSeen);
        Assert.Null(cmd.Options.ProjectPath);
    }

    [Fact]
    public void Add_TakesAProjectPath()
    {
        var cmd = CommandLine.Parse(["add", "some/path"]);
        Assert.Equal(Verb.Add, cmd.Verb);
        Assert.Equal("some/path", cmd.Options.ProjectPath);
    }

    [Fact]
    public void Convert_IsNotAVerb()
    {
        Assert.Throws<UsageException>(() => CommandLine.Parse(["convert", "some/path"]));
    }

    [Fact]
    public void HostFlags_TakeAnOptionalFolderName()
    {
        var cmd = CommandLine.Parse(["add", "--generic", "--web", "MyGame.web2", "--xunit"]);

        Assert.True(cmd.HostFlagsSeen);
        Assert.Equal(
            [(HostKind.Desktop, null), (HostKind.Web, "MyGame.web2"), (HostKind.Tests, null)],
            cmd.Requested.Select(r => (r.Kind, r.Folder)).ToArray());
    }

    [Fact]
    public void HostFlags_DoNotSwallowAProjectPath()
    {
        var cmd = CommandLine.Parse(["add", "--web", "./MyGame"]);
        Assert.Equal([(HostKind.Web, (string?)null)], cmd.Requested.Select(r => (r.Kind, r.Folder)).ToArray());
        Assert.Equal("./MyGame", cmd.Options.ProjectPath);
    }

    [Fact]
    public void RepeatedHostFlag_RequestsTwoHosts()
    {
        var cmd = CommandLine.Parse(["add", "--generic", "One", "--generic", "Two"]);
        Assert.Equal(["One", "Two"], cmd.Requested.Select(r => r.Folder!).ToArray());
    }

    [Fact]
    public void NegativeHostFlags_CountAsAChoice()
    {
        var cmd = CommandLine.Parse(
            ["add", "--no-web", "--no-webxr", "--no-xunit", "--no-winforms", "--no-winui", "--no-avalonia", "--no-blazor"]);
        Assert.True(cmd.HostFlagsSeen);
        Assert.Empty(cmd.Requested);
        Assert.Equal([HostKind.Web, HostKind.WebXr, HostKind.Tests, HostKind.WinForms, HostKind.WinUi, HostKind.Avalonia, HostKind.Blazor],
            cmd.Excluded.Order().ToArray());
    }

    [Fact]
    public void New_TakesANameAndADirectory()
    {
        var cmd = CommandLine.Parse(["new", "MyGame", "games/mine", "--no-restore"]);
        Assert.Equal(Verb.New, cmd.Verb);
        Assert.Equal("MyGame", cmd.Options.NameOverride);
        Assert.Equal("games/mine", cmd.OutputDir);
        Assert.False(cmd.Options.Restore);
    }

    [Fact]
    public void MalformedCommandLines_AreUsageErrors()
    {
        Assert.Throws<UsageException>(() => CommandLine.Parse(["add", "--nope"]));
        Assert.Throws<UsageException>(() => CommandLine.Parse(["add", "one", "two"]));
        Assert.Throws<UsageException>(() => CommandLine.Parse(["--name"]));
    }

    [Fact]
    public void HelpAndVersion_ShortCircuit()
    {
        Assert.Equal(Verb.Help, CommandLine.Parse(["help"]).Verb);
        Assert.Equal(Verb.Help, CommandLine.Parse(["add", "--help"]).Verb);
        Assert.Equal(Verb.Version, CommandLine.Parse(["--version"]).Verb);
        Assert.Equal(Verb.Version, CommandLine.Parse(["version"]).Verb);
    }

    // --pin does not exist in the tool: pinning happens in the launcher (dnx /
    // dotnet tool install) before 2dog runs, so the flag explains just that.
    [Fact]
    public void Pin_ExplainsLauncherPinning()
    {
        var ex = Assert.Throws<UsageException>(() => CommandLine.Parse(["--pin", "4.7.1.42"]));
        Assert.Contains("dnx 2dog@4.7.1.42", ex.Message);
        Assert.Contains("--version 4.7.1.42", ex.Message);

        ex = Assert.Throws<UsageException>(() => CommandLine.Parse(["--pin"]));
        Assert.Contains("dnx 2dog@<version>", ex.Message);
    }

    // A command line that answers the questions itself never prompts - not for
    // the host selection, and not for the final confirmation either.
    [Theory]
    [InlineData(true, "new", "MyGame")]
    [InlineData(true, "add")]
    [InlineData(false, "add", "--generic")]
    [InlineData(false, "add", "--generic", "MyGame.server")]
    [InlineData(false, "add", "--no-web")]
    [InlineData(false, "new", "MyGame", "--xunit")]
    [InlineData(false, "add", "--yes")]
    [InlineData(false, "add", "--non-interactive")]
    // --dry-run answers nothing, so it still gathers choices - it just prints
    // the plan instead of applying it.
    [InlineData(true, "add", "--dry-run")]
    public void Prompting_IsOffWheneverTheFlagsDecide(bool expected, params string[] args)
    {
        // Under the capture lock: the answer reads the process-global mode, which a parallel --json run switches.
        CliConsole.Capture(() =>
        {
            Assert.Equal(expected, Program.WantsPrompts(CommandLine.Parse(args)));
            return 0;
        });
    }
}

[Trait("Precision", "Independent")]
public class HostSelectionTests
{
    private static ProjectContext Project(params (HostKind Kind, string Folder)[] existing) =>
        new()
        {
            Dir = "/tmp/MyGame",
            BaseName = "MyGame",
            ExistingHosts = existing.Select(e => new ExistingHost(e.Kind, e.Folder)).ToList(),
            ExistingFolders = existing.Select(e => e.Folder).ToList(),
        };

    /// <summary>A project whose only subdirectories are none of 2dog's doing.</summary>
    private static ProjectContext ProjectWithFolders(params string[] folders) =>
        new() { Dir = "/tmp/MyGame", BaseName = "MyGame", ExistingFolders = folders.ToList() };

    [Fact]
    public void Defaults_AreEveryKindTheProjectLacks()
    {
        var hosts = HostSelection.Defaults([], Project((HostKind.Desktop, "MyGame.2dog")));
        Assert.Equal(
            [(HostKind.Web, "MyGame.web")],
            hosts.Select(h => (h.Kind, h.Folder)).ToArray());
    }

    [Fact]
    public void Defaults_HonorExclusions()
    {
        var hosts = HostSelection.Defaults([HostKind.Web], Project());
        Assert.Equal([HostKind.Desktop], hosts.Select(h => h.Kind).ToArray());
    }

    // WinForms and WinUI (Windows-only), Avalonia (heavy dependency set) and Qt (C++ toolchain) are never
    // part of the default set - they only come from their flags or the interactive checkbox.
    [Fact]
    public void Defaults_NeverIncludeOptInHosts()
    {
        var kinds = HostSelection.Defaults([], Project()).Select(h => h.Kind).ToArray();
        Assert.DoesNotContain(HostKind.Tests, kinds);
        Assert.DoesNotContain(HostKind.NUnit, kinds);
        Assert.DoesNotContain(HostKind.WinForms, kinds);
        Assert.DoesNotContain(HostKind.WinUi, kinds);
        Assert.DoesNotContain(HostKind.Avalonia, kinds);
        Assert.DoesNotContain(HostKind.Qt, kinds);
    }

    [Fact]
    public void FromFlags_WinForms_AllocatesItsDefaultFolder()
    {
        var cmd = CommandLine.Parse(["add", "--winforms"]);
        var host = HostSelection.FromFlags(cmd, Project()).Single();
        Assert.Equal((HostKind.WinForms, "MyGame.winforms"), (host.Kind, host.Folder));
    }

    [Fact]
    public void FromFlags_WinUi_AllocatesItsDefaultFolder()
    {
        var cmd = CommandLine.Parse(["add", "--winui"]);
        var host = HostSelection.FromFlags(cmd, Project()).Single();
        Assert.Equal((HostKind.WinUi, "MyGame.winui"), (host.Kind, host.Folder));
    }

    [Fact]
    public void FromFlags_Avalonia_AllocatesItsDefaultFolder()
    {
        var cmd = CommandLine.Parse(["add", "--avalonia"]);
        var host = HostSelection.FromFlags(cmd, Project()).Single();
        Assert.Equal((HostKind.Avalonia, "MyGame.avalonia"), (host.Kind, host.Folder));
    }

    [Fact]
    public void FromFlags_AllocatesFreeFoldersForRepeatKinds()
    {
        var cmd = CommandLine.Parse(["add", "--generic", "--generic"]);
        var hosts = HostSelection.FromFlags(cmd, Project((HostKind.Desktop, "MyGame.2dog")));
        Assert.Equal(["MyGame.2dog2", "MyGame.2dog3"], hosts.Select(h => h.Folder).ToArray());
    }

    [Fact]
    public void FromFlags_RejectsAFolderThatIsTaken()
    {
        var cmd = CommandLine.Parse(["add", "--xunit", "MyGame.xunit"]);
        var ex = Assert.Throws<ToolException>(() => HostSelection.FromFlags(cmd, Project((HostKind.Tests, "MyGame.xunit"))));
        Assert.Contains("already exists", ex.Message);
    }

    [Fact]
    public void FromFlags_SanitizesGivenFolderNames()
    {
        var cmd = CommandLine.Parse(["add", "--web", "My Game!"]);
        Assert.Equal("MyGame", HostSelection.FromFlags(cmd, Project()).Single().Folder);
    }

    // A directory that is not a 2dog host is still somebody's content: new
    // hosts go around it rather than into it.
    [Fact]
    public void Defaults_AvoidDirectoriesThatAreNotHosts()
    {
        var hosts = HostSelection.Defaults([], ProjectWithFolders("MyGame.2dog", "assets"));
        Assert.Equal(
            [(HostKind.Desktop, "MyGame.2dog2"), (HostKind.Web, "MyGame.web")],
            hosts.Select(h => (h.Kind, h.Folder)).ToArray());
    }

    [Fact]
    public void FromFlags_AllocatesAroundDirectoriesThatAreNotHosts()
    {
        var cmd = CommandLine.Parse(["add", "--xunit"]);
        Assert.Equal("MyGame.xunit2", HostSelection.FromFlags(cmd, ProjectWithFolders("MyGame.xunit")).Single().Folder);
    }

    [Fact]
    public void FromFlags_RejectsAFolderNameAnyDirectoryAlreadyUses()
    {
        var cmd = CommandLine.Parse(["add", "--xunit", "docs"]);
        var ex = Assert.Throws<ToolException>(() => HostSelection.FromFlags(cmd, ProjectWithFolders("docs")));
        Assert.Contains("already exists", ex.Message);
    }
}

// End-to-end runs of the two shapes the conversion tests above do not cover:
// creating a project from scratch, and adding a second host of a kind that is
// already present.
[Trait("Precision", "Independent")]
public class ScaffoldEndToEndTests
{
    private static int Run(ScaffoldOptions options) => CliConsole.Capture(() =>
    {
        var project = ScaffoldCommand.Open(options);
        if (options.Hosts.Count == 0) options.Hosts = HostSelection.Defaults([], project);
        return ScaffoldCommand.Run(project, options).ExitCode;
    }).ExitCode;

    private static ScaffoldOptions NewProject(string dir) =>
        new() { ProjectPath = dir, NameOverride = "MyGame", CreateProject = true, Restore = false };

    [Fact]
    public void New_CreatesTheFullProjectLayout()
    {
        using var tmp = new TempProjectDir();
        var dir = System.IO.Path.Combine(tmp.Dir, "MyGame");

        var options = NewProject(dir);
        options.Hosts = [new(HostKind.Desktop, "MyGame.2dog"), new(HostKind.Web, "MyGame.web"),
            new(HostKind.Tests, "MyGame.xunit")];
        Assert.Equal(0, Run(options));

        foreach (var expected in new[]
                 {
                     "project.godot", "main.tscn", "fps_counter.tscn", ".editorconfig", ".gitignore",
                     "MyGame.csproj", "MyGame.slnx", "Directory.Build.targets",
                     "export_presets.cfg", "global.json",
                     "MyGame.2dog/MyGame.2dog.csproj", "MyGame.web/MyGame.web.csproj",
                     "MyGame.xunit/MyGame.xunit.csproj",
                 })
            Assert.True(File.Exists(System.IO.Path.Combine(dir, expected)), $"missing {expected}");

        // The Godot editor resolves res://<assembly_name>.csproj, so the name
        // in project.godot and the csproj file name must agree.
        var projectGodot = File.ReadAllText(System.IO.Path.Combine(dir, "project.godot"));
        Assert.Contains("project/assembly_name=\"MyGame\"", projectGodot);
        Assert.Contains("config/name=\"MyGame\"", projectGodot);

        // The solution matches `dotnet new 2dog`: three build types, with the
        // web host mapped onto Debug for Editor and out of plain builds.
        var slnx = File.ReadAllText(System.IO.Path.Combine(dir, "MyGame.slnx"));
        Assert.Contains("<BuildType Name=\"Editor\" />", slnx);
        Assert.Contains("<BuildType Solution=\"Editor|*\" Project=\"Debug\" />", slnx);
        Assert.Contains("<Build Project=\"false\" />", slnx);

        foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("Company.Product1", text);
            Assert.DoesNotContain("TPLRAWNAME", text);
        }
    }

    [Fact]
    public void New_HyphenatedName_IsSanitizedEverywhere()
    {
        using var tmp = new TempProjectDir();
        var dir = System.IO.Path.Combine(tmp.Dir, "GWJ-97");
        var options = new ScaffoldOptions { ProjectPath = dir, NameOverride = "GWJ-97", CreateProject = true, Restore = false,
            Hosts = [new(HostKind.Web, "GWJ_97.web"), new(HostKind.Tests, "GWJ_97.xunit")] };

        Assert.Equal(0, Run(options));

        // Folders, assembly and namespaces share the one sanitized stem.
        var projectGodot = File.ReadAllText(System.IO.Path.Combine(dir, "project.godot"));
        Assert.Contains("project/assembly_name=\"GWJ_97\"", projectGodot);
        Assert.Contains("config/name=\"GWJ_97\"", projectGodot);
        Assert.True(File.Exists(System.IO.Path.Combine(dir, "GWJ_97.csproj")));
        Assert.Contains("GWJ_97.web/**", File.ReadAllText(System.IO.Path.Combine(dir, "GWJ_97.csproj")));
        Assert.Contains("namespace GWJ_97.Tests;",
            File.ReadAllText(System.IO.Path.Combine(dir, "GWJ_97.xunit", "BasicTests.cs")));
        Assert.False(Directory.EnumerateFileSystemEntries(dir, "GWJ-97*", SearchOption.AllDirectories).Any());
    }

    [Fact]
    public void New_RefusesAnExistingGodotProject()
    {
        using var tmp = new TempProjectDir();
        tmp.Write("project.godot", "config_version=5\n");
        Assert.Throws<ToolException>(() => Run(NewProject(tmp.Dir)));
    }

    [Fact]
    public void Add_SecondHostOfTheSameKind_LandsBesideTheFirst()
    {
        using var tmp = new TempProjectDir();
        var dir = System.IO.Path.Combine(tmp.Dir, "MyGame");
        Assert.Equal(0, Run(NewProject(dir)));

        var options = new ScaffoldOptions { ProjectPath = dir, Restore = false };
        var project = ScaffoldCommand.Open(options);
        options.Hosts = HostSelection.FromFlags(CommandLine.Parse(["add", "--generic"]), project);
        Assert.Equal(0, ScaffoldCommand.Run(project, options).ExitCode);

        var host = System.IO.Path.Combine(dir, "MyGame.2dog2");
        Assert.True(File.Exists(System.IO.Path.Combine(host, "MyGame.2dog2.csproj")));
        // It references the same game project and stays hidden from Godot ...
        Assert.True(File.Exists(System.IO.Path.Combine(host, ".gdignore")));
        Assert.Contains("../MyGame.csproj", File.ReadAllText(System.IO.Path.Combine(host, "MyGame.2dog2.csproj")));
        // ... and the game project excludes the new folder from its globs.
        Assert.Contains("MyGame.2dog2/**", File.ReadAllText(System.IO.Path.Combine(dir, "MyGame.csproj")));
        Assert.True(SolutionOps.ContainsProject(System.IO.Path.Combine(dir, "MyGame.slnx"), "MyGame.2dog2.csproj"));
    }
}
