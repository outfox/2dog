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
    public void GdContractParser_ExtractsEnumsConstsTypedCollectionsOptionalParamsAndDocs()
    {
        const string src = """
            ## Player entity controller.
            class_name Player extends Node2D

            ## Movement state machine.
            enum State {
                IDLE,
                RUN = 2,
                JUMP
            }
            enum { FLAG_A = 1, FLAG_B = 4 }

            const MAX_HP: int = 100 # max health
            const TAG := "hero"

            ## Emitted when health hits zero.
            signal died(reason: String, code: int)

            ## Movement speed in px/s.
            @export var speed := 1.5 # inline comment
            @export var signal_name := &"died"
            var scores: Array[int] = []
            var lookup: Dictionary[String, int] = {}

            ## Apply damage with optional multiplier.
            func take_damage(amount: int, critical: bool = false, offset: Vector2 = Vector2.ZERO) -> int:
                return amount
            """;

        var parsed = GdContractParser.ParseFile("res://player.gd", src);
        Assert.Equal("Player", parsed.ClassName);
        Assert.Equal("Node2D", parsed.BaseType);
        Assert.Equal("Player entity controller.", parsed.Doc);

        Assert.Single(parsed.Enums!);
        Assert.Equal("State", parsed.Enums![0].CsName);
        Assert.Equal([("IDLE", "Idle", 0L), ("RUN", "Run", 2L), ("JUMP", "Jump", 3L)], parsed.Enums![0].Values);

        Assert.Contains(parsed.Constants!, c => c.CsName == "FlagA" && c.CsLiteral == "1L");
        Assert.Contains(parsed.Constants!, c => c.CsName == "FlagB" && c.CsLiteral == "4L");
        Assert.Contains(parsed.Constants!, c => c.CsName == "MaxHp" && c.TypeName == "long" && c.CsLiteral == "100L");
        Assert.Contains(parsed.Constants!, c => c.CsName == "Tag" && c.TypeName == "string" && c.CsLiteral == "\"hero\"");

        Assert.Contains(parsed.Signals, s => s.GdName == "died" && s.CsName == "Died" && s.Args.Count == 2 && s.Doc == "Emitted when health hits zero.");
        Assert.Contains(parsed.Properties, p => p.GdName == "speed" && p.TypeName == "double" && p.Exported && p.Doc == "Movement speed in px/s.");
        Assert.Contains(parsed.Properties, p => p.GdName == "signal_name" && p.TypeName == "global::Godot.StringName");
        Assert.Contains(parsed.Properties, p => p.GdName == "scores" && p.TypeName == "global::Godot.Collections.Array<long>");
        Assert.Contains(parsed.Properties, p => p.GdName == "lookup" && p.TypeName == "global::Godot.Collections.Dictionary<string, long>");

        var m = Assert.Single(parsed.Methods);
        Assert.Equal("TakeDamage", m.CsName);
        Assert.Equal(3, m.Params.Count);
        Assert.False(m.Params[0].Optional);
        Assert.True(m.Params[1].Optional);
        Assert.True(m.Params[2].Optional);

        var outDir = Path.Combine(Path.GetTempPath(), "2dog-gdscript-m1-" + Guid.NewGuid().ToString("N"));
        try
        {
            var diags = ContractEmitter.EmitContracts([parsed], "TestContracts", outDir);
            Assert.Empty(diags);
            var code = File.ReadAllText(Path.Combine(outDir, "Player.Contract.g.cs"));
            Assert.Contains("/// <summary>Player entity controller.</summary>", code);
            Assert.Contains("public enum State : long", code);
            Assert.Contains("public const long MaxHp = 100L;", code);
            Assert.Contains("event global::System.Action<string, long>? Died;", code);
            Assert.Contains("long TakeDamage(long @amount);", code);
            Assert.Contains("long TakeDamage(long @amount, bool @critical);", code);
            Assert.Contains("long TakeDamage(long @amount, bool @critical, global::Godot.Vector2 @offset);", code);
        }
        finally
        {
            if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
        }
    }

    [Fact]
    public void ContractEmitter_ReportsTdgd002OnMemberNameCollision()
    {
        const string src = """
            class_name Clash
            var foo_bar: int = 1
            func fooBar() -> int:
                return 2
            """;

        var parsed = GdContractParser.ParseFile("res://clash.gd", src);
        var outDir = Path.Combine(Path.GetTempPath(), "2dog-gdscript-clash-" + Guid.NewGuid().ToString("N"));
        try
        {
            var diags = ContractEmitter.EmitContracts([parsed], "TestContracts", outDir);
            Assert.Contains(diags, d => d.Contains("error TDGD002", StringComparison.Ordinal) && d.Contains("FooBar", StringComparison.Ordinal));
        }
        finally
        {
            if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
        }
    }

    [Fact]
    public void GdContractParser_ExcludesAddonsByDefault()
    {
        var dir = Path.Combine(Path.GetTempPath(), "2dog-gdscript-addons-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "addons", "third_party"));
            File.WriteAllText(Path.Combine(dir, "game.gd"), "extends Node\nvar hp := 10\n");
            File.WriteAllText(Path.Combine(dir, "addons", "third_party", "plugin.gd"), "@tool\nextends EditorPlugin\n");

            var defaultScripts = GdContractParser.ParseProject(dir, includeAddons: false);
            Assert.Single(defaultScripts);
            Assert.Equal("res://game.gd", defaultScripts[0].ResPath);

            var allScripts = GdContractParser.ParseProject(dir, includeAddons: true);
            Assert.Equal(2, allScripts.Count);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void CSharpCompiler_EmitsLifetimeWarningDebugAssertsAndSkipsToolScripts()
    {
        var doc = new GdirDocument
        {
            Format = "2dog.gdir.v1",
            Scripts =
            [
                new GdirScript
                {
                    Key = "res://tool_only.gd",
                    Path = "res://tool_only.gd",
                    NativeBase = "EditorPlugin",
                    IsTool = true,
                },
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
            Assert.Contains(compiler.Diagnostics, d => d.Contains("TDGD003", StringComparison.Ordinal) && d.Contains("tool_only.gd", StringComparison.Ordinal));
            Assert.False(File.Exists(Path.Combine(outDir, "ToolOnly.Compiled.g.cs")));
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
