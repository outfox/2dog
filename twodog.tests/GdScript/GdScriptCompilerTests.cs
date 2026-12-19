using Godot;
using twodog.GdScript;
using twodog.GdScript.Compiler;

namespace twodog.tests.GdScript;

[Trait("Precision", "Independent")]
public sealed class GdScriptCompilerTests
{
    [Fact]
    public void GdValue_ArithmeticAndComparisons_MatchGdScriptSemantics()
    {
        Assert.Equal(5L, GdValue.Add(GdValue.From(2L), GdValue.From(3L)).AsLong());
        Assert.Equal(5.5, GdValue.Add(GdValue.From(2L), GdValue.From(3.5)).AsDouble(), 6);
        Assert.Equal("ab", GdValue.Add(GdValue.From("a"), GdValue.From("b")).AsString());
        Assert.Equal(new Vector2(3, 5), GdValue.Add(GdValue.From(new Vector2(1, 2)), GdValue.From(new Vector2(2, 3))).AsVector2());
        Assert.Equal(new Vector2(2, 4), GdValue.Mul(GdValue.From(new Vector2(1, 2)), GdValue.From(2.0)).AsVector2());
        Assert.Equal("val=42", GdValue.Mod(GdValue.From("val=%d"), GdValue.From(42L)).AsString());
        Assert.True(GdValue.Eq(GdValue.From(3L), GdValue.From(3.0)));
        Assert.True(GdValue.Less(GdValue.From(2L), GdValue.From(2.5)));
        Assert.False(GdValue.Nil.IsTruthy());
        Assert.False(GdValue.From(0L).IsTruthy());
        Assert.True(GdValue.From("ok").IsTruthy());
    }

    [Fact]
    public void GdContractParser_ExtractsClassPropertiesSignalsAndMethods()
    {
        const string src = """
            class_name Player
            extends Node2D
            signal died(reason)
            @export var speed: float = 1.0
            var hits := 0
            func take_damage(amount: int) -> int:
                return amount
            """;

        var parsed = GdContractParser.ParseFile("res://player.gd", src);
        Assert.Equal("Player", parsed.ClassName);
        Assert.Equal("Node2D", parsed.BaseType);
        Assert.Contains(parsed.Signals, s => s.GdName == "died" && s.CsName == "Died");
        Assert.Contains(parsed.Properties, p => p.GdName == "speed" && p.CsName == "Speed" && p.TypeName == "double" && p.Exported);
        Assert.Contains(parsed.Properties, p => p.GdName == "hits" && p.TypeName == "long");
        Assert.Contains(parsed.Methods, m => m.GdName == "take_damage" && m.CsName == "TakeDamage" && m.ReturnType == "long");
    }

    [Fact]
    public void CSharpCompiler_EmitsLifetimeWarningAndDebugAsserts()
    {
        var doc = new GdirDocument
        {
            Format = "2dog.gdir.v1",
            Scripts =
            [
                new GdirScript
                {
                    Key = "res://warn.gd",
                    Path = "res://warn.gd",
                    NativeBase = "RefCounted",
                    Functions =
                    [
                        new GdirFunction
                        {
                            Id = 1,
                            Name = "write_it",
                            ReturnType = new GdirType { Kind = "builtin", Builtin = "Nil" },
                            Ops =
                            [
                                new GdirOp
                                {
                                    Op = "call_native_static",
                                    ClassField = System.Text.Json.JsonSerializer.SerializeToElement("FileAccess"),
                                    Name = "open",
                                    Args = [],
                                },
                                new GdirOp
                                {
                                    Op = "assert",
                                    Test = new GdirAddress { Mode = "nil" },
                                    Message = new GdirAddress { Mode = "nil" },
                                },
                            ],
                        },
                    ],
                },
            ],
        };

        var outDir = Path.Combine(Path.GetTempPath(), "2dog-gdscript-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var compiler = new CSharpCompiler(doc, "TestNs", outDir, outDir);
            Assert.Equal(0, compiler.Compile());
            Assert.Contains(compiler.Diagnostics, d => d.Contains("TDGD001", StringComparison.Ordinal) && d.Contains("FileAccess", StringComparison.Ordinal));
            var generated = File.ReadAllText(Path.Combine(outDir, "Warn.Compiled.g.cs"));
            Assert.Contains("#if DEBUG", generated, StringComparison.Ordinal);
            Assert.Contains("ScriptPathAttribute(\"res://warn.gd\")", generated, StringComparison.Ordinal);
            Assert.Contains("InvokeGodotClassMethod", generated, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
        }
    }
}
