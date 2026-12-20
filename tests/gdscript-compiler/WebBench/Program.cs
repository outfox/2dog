using System.Diagnostics;
using GdTest.Compiled;
using Godot;
using twodog.GdScript;
using Engine = twodog.Engine;

internal static class Program
{
    static double BestMs(Action a, int runs = 5)
    {
        a();
        var best = double.MaxValue;
        for (int i = 0; i < runs; i++)
        {
            var t = Stopwatch.GetTimestamp();
            a();
            best = Math.Min(best, Stopwatch.GetElapsedTime(t).TotalMilliseconds);
        }
        return best;
    }

    private static async Task<int> Main(string[] args)
    {
        Console.WriteLine("2DOG_WASM_BENCH_START");
        // WebBench runs against the prebuilt godot-web-net11 archive and explicitly loads res://bench.gd
        // as interpreted GDScript to compare it side-by-side against the compiled Bench assembly.
#if !VERIFY_COMPILED_PACK
        Engine.AutoRegisterCompiledGdScript = false;
#endif
        Engine.RegisterWebPluginsInitializer(TwoDogWebBoot.PluginsInitializer());

        var engine = new Engine("WebBench", args: args);
        try
        {
            engine.Start();
#if VERIFY_COMPILED_PACK
            if (!GdNativeBridge.TryVariantEvaluate(GdNativeBridge.OpAdd, GdValue.From(40L), GdValue.From(2L), out var sum)
                || sum.AsLong() != 42)
                throw new InvalidOperationException("Native Variant evaluation failed.");
            if (Godot.FileAccess.GetFileAsString("res://scene_only.gd") != "# Compiled by 2dog\n")
                throw new InvalidOperationException("Expected a compiled script stub in the Web pack.");
            var scene = GD.Load<PackedScene>("res://main.tscn").Instantiate();
            engine.Tree.Root.AddChild(scene);
            if (scene.GetNode("SceneOnly") is not SceneOnly compiled || compiled.compiled_marker() != 42)
                throw new InvalidOperationException("Packed scene failed to call its interpreted addon from IL.");
            using var child = GD.Load<GDScript>("res://reflection_child.gd").New().AsGodotObject();
            if (child.As<IReflectionChild>().ReadAnswer() != 42)
                throw new InvalidOperationException("Interpreted child lost its contract.");
            scene.Free();
            Console.WriteLine("2DOG_WASM_COMPILED_PACK_PASSED");
#else

            // Load real bench.gd and callee.gd from the exported pack as interpreted GDScript.
            var interpBench = GD.Load<GDScript>("res://bench.gd").New().AsGodotObject();
            var interpCallee = GD.Load<GDScript>("res://callee.gd").New();
            var compiledBench = new Bench();
            var compiledCallee = new Callee();
            var node = new Node2D();
            engine.Tree.Root.AddChild(node);

            // Verify match/lambda/dict parity in WASM too!
            var lamOk = interpBench.Call("lambda_test", 7L).AsInt64() == compiledBench.lambda_test(7L);
            var matchOk = compiledBench.match_test(GdValue.From(new Godot.Collections.Array { 3L, 4L })) == "pair:3,4";
            Console.WriteLine($"WASM_VERIFY lambda={lamOk} match={matchOk}");

            void Row(string name, long n, Action gd, Action compiled)
            {
                double g = BestMs(gd), c = BestMs(compiled);
                Console.WriteLine($"WASM_ROW {name,-28} n={n,-7} interp={g * 1e6 / n,8:F1} ns/it  compiled={c * 1e6 / n,8:F1} ns/it  x{g / c:F2}");
            }

            const long big = 200_000, mid = 50_000, small = 10_000;
            Row("typed_loop", big, () => interpBench.Call("typed_loop", big), () => compiledBench.typed_loop(big));
            Row("untyped_loop (GdValue)", big, () => interpBench.Call("untyped_loop", big), () => compiledBench.untyped_loop(GdValue.From(big)));
            Row("vec_loop", big, () => interpBench.Call("vec_loop", big), () => compiledBench.vec_loop(big));
            Row("engine_loop", mid, () => interpBench.Call("engine_loop", node, mid), () => compiledBench.engine_loop(node, mid));
            Row("alloc_loop (Pt.new)", small, () => interpBench.Call("alloc_loop", small), () => compiledBench.alloc_loop(small));
            Row("array_loop", mid, () => interpBench.Call("array_loop", mid), () => compiledBench.array_loop(mid));
            Row("string_loop", mid, () => interpBench.Call("string_loop", mid), () => compiledBench.string_loop(mid));
            Row("dyn_call_loop (real IC)", mid, () => interpBench.Call("dyn_call_loop", interpCallee, mid), () => compiledBench.dyn_call_loop(GdValue.From(compiledCallee), GdValue.From(mid)));

            node.QueueFree();
#endif
            JavaScriptBridge.Eval("document.documentElement.setAttribute('data-twodog-smoke', 'passed')");
            Console.WriteLine("2DOG_WASM_SMOKE_PASSED");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"2DOG_WASM_SMOKE_FAILED: {ex}");
            JavaScriptBridge.Eval("document.documentElement.setAttribute('data-twodog-smoke', 'failed')");
            await engine.DisposeAsync();
            throw;
        }
        return 0;
    }
}
