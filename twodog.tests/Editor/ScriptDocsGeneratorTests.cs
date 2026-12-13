using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using twodog.ScriptDocs;

namespace twodog.tests.EditorTests;

/// <summary>
/// Runs 2dog.godotsharp.editor's script docs generator on sample scripts and checks the class docs it embeds for the
/// editor host. The editor smoke (showcase.editor) checks how the editor shows them.
/// </summary>
public class ScriptDocsGeneratorTests
{
    private static readonly string ProjectDir = Path.Combine(Path.GetTempPath(), "twodog-scriptdocs-game");

    [Fact]
    public void ScriptDoc_PrefersAttributeDescriptions_AndConvertsXmlToBbcode()
    {
        var docs = Generate(
            ("props/Lamp.cs", """
                using System.ComponentModel;
                using Godot;

                /// <summary>A lamp.</summary>
                /// <remarks>Lights <b>rooms</b>.</remarks>
                /// <seealso href="https://example.com/lamps">Lamp guide</seealso>
                public partial class Lamp : Node3D
                {
                    /// <summary>Not shown.</summary>
                    /// <remarks>Appended.</remarks>
                    [Export, Description("Watts [max]")] public float Power { get; set; }

                    /// <summary>Hue in <c>[0, 1]</c>, like <see cref="Power"/> and <see cref="Light3D"/>.</summary>
                    [Export] public float Hue;

                    /// <summary>Not shown either.</summary>
                    [Export, Hint(Description = "Bulb count")] public int Bulbs { get; set; }

                    public float NotExported { get; set; }
                }
                """),
            ("HintAttribute.cs", "public sealed class HintAttribute : System.Attribute { public string? Description { get; set; } }"),
            ("Helper.cs", "public class Helper { }"),
            ("Mismatch.cs", "public partial class Other : Godot.Node { }"));

        var lamp = Assert.Single(docs);
        Assert.Equal("\"props/Lamp.cs\"", lamp.GetProperty("name").GetString());
        Assert.Equal("res://props/Lamp.cs", lamp.GetProperty("script_path").GetString());
        Assert.Equal("Node3D", lamp.GetProperty("inherits").GetString());
        Assert.True(lamp.GetProperty("is_script_doc").GetBoolean());
        Assert.Equal("A lamp.", lamp.GetProperty("brief_description").GetString());
        Assert.Equal("Lights [b]rooms[/b].", lamp.GetProperty("description").GetString());
        var tutorial = Assert.Single(lamp.GetProperty("tutorials").EnumerateArray());
        Assert.Equal("https://example.com/lamps", tutorial.GetProperty("link").GetString());
        Assert.Equal("Lamp guide", tutorial.GetProperty("title").GetString());

        var properties = lamp.GetProperty("properties").EnumerateArray().ToDictionary(p => p.GetProperty("name").GetString()!);
        Assert.Equal(new[] { "Bulbs", "Hue", "Power" }, properties.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("Watts [lb]max]\nAppended.", properties["Power"].GetProperty("description").GetString());
        Assert.Equal("Bulb count", properties["Bulbs"].GetProperty("description").GetString());
        Assert.Equal("int", properties["Bulbs"].GetProperty("type").GetString());
        Assert.Equal("float", properties["Power"].GetProperty("type").GetString());
        Assert.Equal("Hue in [code][0, 1][/code], like [member Power] and [Light3D].",
            properties["Hue"].GetProperty("description").GetString());
    }

    [Fact]
    public void ScriptDoc_DocumentsSignalsEnumsAndStatus()
    {
        var doc = Assert.Single(Generate(("Switch.cs", """
            using System;
            using Godot;

            /// <summary>A switch.</summary>
            [GlobalClass]
            public partial class Switch : Node
            {
                /// <summary>Fires on toggle.</summary>
                /// <param name="on">New state.</param>
                [Signal] public delegate void ToggledEventHandler(bool on);

                /// <summary>Modes.</summary>
                public enum Mode
                {
                    /// <summary>Emits <see cref="Toggled"/>.</summary>
                    Pulse = 1,
                }

                [Flags] public enum Sides { Left = 1, Right = 2 }

                /// <deprecated>Use <see cref="Faces"/>.</deprecated>
                [Export] public Mode Kind { get; set; }

                /// <experimental>May move.</experimental>
                [Export, Obsolete("Gone.")] public Sides Faces { get; set; }

                [Export] public Godot.Collections.Array<Switch> Peers { get; set; } = [];

                [Export] public Switch[] Group { get; set; } = [];

                [Export] public Weapon.Mode Grip { get; set; }
            }

            public static class Weapon
            {
                public enum Mode { Melee }
            }
            """)));

        Assert.Equal("Switch", doc.GetProperty("name").GetString());

        var signal = Assert.Single(doc.GetProperty("signals").EnumerateArray());
        Assert.Equal("Toggled", signal.GetProperty("name").GetString());
        Assert.Equal("Fires on toggle.\n[param on]: New state.", signal.GetProperty("description").GetString());
        var argument = Assert.Single(signal.GetProperty("arguments").EnumerateArray());
        Assert.Equal("bool", argument.GetProperty("type").GetString());

        var constants = doc.GetProperty("constants").EnumerateArray().ToDictionary(c => c.GetProperty("name").GetString()!);
        Assert.Equal("1", constants["Pulse"].GetProperty("value").GetString());
        Assert.Equal("Mode", constants["Pulse"].GetProperty("enumeration").GetString());
        Assert.Equal("Emits [signal Toggled].", constants["Pulse"].GetProperty("description").GetString());
        Assert.True(constants["Right"].GetProperty("is_bitfield").GetBoolean());
        Assert.Equal("Modes.", doc.GetProperty("enums").GetProperty("Mode").GetProperty("description").GetString());

        var properties = doc.GetProperty("properties").EnumerateArray().ToDictionary(p => p.GetProperty("name").GetString()!);
        Assert.Equal("Switch.Mode", properties["Kind"].GetProperty("enumeration").GetString());
        Assert.False(properties["Kind"].GetProperty("is_bitfield").GetBoolean());
        Assert.Equal("Use [member Faces].", properties["Kind"].GetProperty("deprecated").GetString());
        Assert.True(properties["Faces"].GetProperty("is_bitfield").GetBoolean());
        Assert.Equal("Gone.", properties["Faces"].GetProperty("deprecated").GetString());
        Assert.Equal("May move.", properties["Faces"].GetProperty("experimental").GetString());
        // Godot's docs write typed arrays as Type[].
        Assert.Equal("Switch[]", properties["Peers"].GetProperty("type").GetString());
        Assert.Equal("Switch[]", properties["Group"].GetProperty("type").GetString());

        // Another class's Mode keeps its own values instead of sharing the script's Mode entry.
        Assert.Equal("Switch.Weapon_Mode", properties["Grip"].GetProperty("enumeration").GetString());
        Assert.Equal("Weapon_Mode", constants["Melee"].GetProperty("enumeration").GetString());
        Assert.True(doc.GetProperty("enums").TryGetProperty("Weapon_Mode", out _));
    }

    private static JsonElement[] Generate(params (string Path, string Source)[] files)
    {
        var trees = files.Select(file => CSharpSyntaxTree.ParseText(file.Source, path: Path.Combine(ProjectDir, file.Path)));
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(path => Path.GetFileName(path) is var name
                           && (name.StartsWith("System.", StringComparison.Ordinal) || name == "netstandard.dll"))
            .Append(typeof(Godot.GodotObject).Assembly.Location)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("Game", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        Assert.DoesNotContain(compilation.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);

        var driver = CSharpGeneratorDriver.Create([new ScriptDocsGenerator().AsSourceGenerator()],
            optionsProvider: new ProjectOptions(ProjectDir));
        var result = driver.RunGenerators(compilation).GetRunResult();
        Assert.Empty(result.Diagnostics);
        return result.GeneratedTrees
            .SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<AttributeSyntax>())
            .Select(attribute => ((LiteralExpressionSyntax)attribute.ArgumentList!.Arguments[1].Expression).Token.ValueText)
            .Select(json => JsonDocument.Parse(json).RootElement.Clone())
            .ToArray();
    }

    private sealed class ProjectOptions(string projectDir) : AnalyzerConfigOptionsProvider
    {
        private static readonly AnalyzerConfigOptions None = new Options(null);

        public override AnalyzerConfigOptions GlobalOptions { get; } = new Options(projectDir);
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => None;
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => None;
    }

    private sealed class Options(string? projectDir) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value)
        {
            value = key == "build_property.GodotProjectDir" ? projectDir : null;
            return value is not null;
        }
    }
}
