using System.Diagnostics;
using GdTest.Compiled;
using GdTest.Contracts;
using Godot;
using twodog.GdScript;
using Engine = twodog.Engine;

internal static class Program
{
    static int failures;

    static void Check(string what, bool ok, object? detail = null)
    {
        if (!ok) failures++;
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {what}  {detail}");
    }

    static GDScript LoadInterpretedScript(string diskPath)
    {
        var scr = new GDScript();
        var lines = File.ReadAllLines(diskPath)
            .Where(l => !l.TrimStart().StartsWith("class_name ", StringComparison.Ordinal));
        scr.SourceCode = string.Join('\n', lines);
        var err = scr.Reload();
        if (err != Error.Ok)
            throw new InvalidOperationException($"Failed to reload interpreted GDScript '{diskPath}': {err}");
        return scr;
    }

    [STAThread]
    static int Main(string[] args)
    {
        try { return Run(args); }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    static int Run(string[] args)
    {
        if (args is ["verify-pack", var pack])
        {
            var packed = new Engine("GdScriptExport", path: "",
                args: ["--headless", "--audio-driver", "Dummy", "--main-pack", Path.GetFullPath(pack)]) { CaptureErrors = true };
            using (packed)
            {
                packed.Start();
                Check("compiled path is a stub", Godot.FileAccess.GetFileAsString("res://scene_only.gd") == "# Compiled by 2dog\n");
                var scene = GD.Load<PackedScene>("res://main.tscn").Instantiate();
                packed.Tree.Root.AddChild(scene);
                var script = scene.GetNode("SceneOnly");
                Check("packed scene invokes interpreted addon from IL", script is SceneOnly && script.Call("compiled_marker").AsInt64() == 42);
                Check("addon remains GDScript", GD.Load<Script>("res://addons/interop/helper.gd") is GDScript);
                VerifyFallback();
                using var writer = new LifetimeWarn();
                var save = $"user://gdscript-{Guid.NewGuid():N}.txt";
                writer.write_and_close(save);
                Check("save can be reopened before GC", Godot.FileAccess.GetFileAsString(save) == "hello");
                Check("encrypted save round-trips before GC", writer.encrypted_round_trip(save));
                Check("closed save can be deleted", DirAccess.RemoveAbsolute(save) == Error.Ok);
                scene.Free();
            }
            foreach (var error in packed.Errors.Drain())
                if (error.Type != twodog.GodotErrorType.Warning) Check("packed game", false, error);
            return failures;
        }
        var mode = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)) ?? "all";
        var enableJit = args.Contains("--jit", StringComparer.Ordinal);
        var gameDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "game"));
        if (!File.Exists(Path.Combine(gameDir, "project.godot")))
        {
            // Fallback when invoked from tests/gdscript-compiler/Runner
            gameDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "tests", "gdscript-compiler", "game"));
        }

        string[] engineArgs = enableJit
            ? ["--headless", "--audio-driver", "Dummy", "--jit"]
            : ["--headless", "--audio-driver", "Dummy"];

        int cycles = mode == "bench" ? 1 : 2;
        // Pack verification covers automatic discovery. Exercise explicit registration without scanning here.
        if (mode == "verify")
        {
            Engine.AutoRegisterCompiledGdScript = false;
            Engine.RegisterCompiledGdScriptAssembly(typeof(SceneOnly).Assembly);
        }
        Check("no native bridge before startup", !GdNativeBridge.IsAvailable);
        for (int cycle = 0; cycle < cycles; cycle++)
        {
            Task? exit = null;
            bool resumed = false;
            using (var engine = new Engine("GdScriptCompilerTest", path: gameDir, args: engineArgs))
            {
                engine.Start();
                Check("native bridge attached", GdNativeBridge.IsAvailable);
                if (mode is "all" or "verify")
                    RunVerification(engine, gameDir);
                if (cycle == 0 && mode is "all" or "bench")
                    RunBenchmarks(engine, gameDir, enableJit);
                if (mode is "all" or "verify")
                {
                    var root = engine.Tree.Root;
                    var signal = GdValue.From(new Signal(root, Node.SignalName.TreeExiting));
                    exit = AwaitExit(root, signal);
                    GdCoroutine.Await(null, signal).OnCompleted(() => resumed = true);
                }
            }
            Check("native bridge detached", !GdNativeBridge.IsAvailable);
            Check("managed formatting after shutdown", GdValue.Mod(GdValue.From("val=%d"), GdValue.From(42L)).AsString() == "val=42");
            if (exit != null)
                Check("shutdown cancels contracts and disconnects static waits before tree exit", exit.IsCanceled && !resumed);
        }

        Console.WriteLine($"failures={failures}");
        return failures;
    }

    static async Task AwaitExit(Node root, GdValue signal) => await GdCoroutine.AwaitContract(root, signal);

    static void VerifyFallback()
    {
        var child = GD.Load<GDScript>("res://reflection_child.gd");
        using var instance = child.New().AsGodotObject();
        Check("interpreted group retains base metadata and proxy", child.GetBaseScript() is GDScript &&
            instance.As<GdTest.Compiled.IReflectionChild>().ReadAnswer() == 42);
    }

    static void RunVerification(Engine engine, string gameDir)
    {
        VerifyFallback();
        // 1. Scene attachment via engine C# .gd loader (no throwaway managed ResourceFormatLoader!).
        var scene = GD.Load<PackedScene>("res://main.tscn").Instantiate();
        engine.Tree.Root.AddChild(scene);
        var sceneOnly = scene.GetNode("SceneOnly");
        Check("scene-only script discovered", sceneOnly.GetType().Assembly.GetName().Name == "Game.Scripts.Compiled"
            && sceneOnly.Call("compiled_marker").AsInt64() == 42);
        Check("implicit ready calls interpreted addon and exposes _get", sceneOnly.Get("dynamic_answer").AsInt64() == 42);
        var constants = sceneOnly.GetScript().As<Script>().GetScriptConstantMap();
        Check("native script constant map", constants.ContainsKey("MAGIC_NUMBER") && constants["MAGIC_NUMBER"].AsInt64() == 42);
        Check("typed container conditions and Engine singleton", sceneOnly.Call("probe").AsBool());
        Check("null scene overrides preserve typed camera defaults", sceneOnly.Get("follow_position").AsBool() &&
            Math.Abs(sceneOnly.Get("angular_smooth_time").AsDouble() - 0.15) < 1e-6);
        var node = scene.GetNode("Player");
        Check("main.tscn Player node is real compiled .NET class", node is GdTest.Compiled.Player, node.GetType().FullName);
        // Check repeated registration only after proving that startup discovered the scene's scripts.
        Godot.Bridge.ScriptManagerBridge.LookupScriptsInAssembly(node.GetType().Assembly);

        if (node is GdTest.Compiled.Player player)
        {
            Check(".tscn @export speed applied", Math.Abs(player.speed - 42.0) < 1e-6, player.speed);
            Check(".tscn [connection] invoked compiled _on_enemy_hit", player.hits == 1, player.hits);

            // Direct compiled call & signal emission.
            string? diedReason = null;
            player.Connect("died", Callable.From<Variant>(v => diedReason = v.AsString()));
            Check("direct compiled take_damage(40) == 60", player.take_damage(40) == 60, player.health);
            Check("direct compiled take_damage(60) == 0", player.take_damage(60) == 0, player.health);
            Check("compiled signal died.emit('enemy') reached listener", diedReason == "enemy", diedReason ?? "(null)");

            // M1 contract on compiled object: zero-wrapper direct cast!
            var contractOnCompiled = node.As<GdTest.Compiled.IPlayer>();
            Check("M1 As<IPlayer>() on compiled instance is direct (no proxy)", ReferenceEquals(contractOnCompiled, player), contractOnCompiled.GetType().FullName);
            Check("M1 contract property Health matches", contractOnCompiled.Health == 0, contractOnCompiled.Health);
        }

        // 2. M1 contract proxy on an INTERPRETED GDScript instance (proves M1 works with interpreter/JIT!).
        var interpPlayerScript = LoadInterpretedScript(Path.Combine(gameDir, "player.gd"));
        var interpNode = new Node2D();
        interpNode.SetScript(interpPlayerScript);
        interpNode = (Node2D)GodotObject.InstanceFromId(interpNode.GetInstanceId())!;
        var interpContract = interpNode.As<GdTest.Contracts.IPlayer>();
        Check("M1 As<IPlayer>() on interpreted instance uses proxy", interpContract is GdTest.Contracts.PlayerProxy, interpContract.GetType().FullName);
        Check("M1 proxy TakeDamage(25) == 75", interpContract.TakeDamage(25) == 75, interpContract.Health);
        Check("M1 proxy Health == 75", interpContract.Health == 75, interpContract.Health);
        interpNode.Free();

        // 3. Differential verification: real compiled Bench vs Godot interpreter on ALL functions!
        var interpBenchScript = LoadInterpretedScript(Path.Combine(gameDir, "bench.gd"));
        var interpBench = interpBenchScript.New().AsGodotObject();
        var compiledBench = new GdTest.Compiled.Bench();

        Check("diff typed_loop(1000)",
            Math.Abs(interpBench.Call("typed_loop", 1000L).AsDouble() - compiledBench.typed_loop(1000L)) < 1e-6,
            $"interp={interpBench.Call("typed_loop", 1000L).AsDouble():F4} compiled={compiledBench.typed_loop(1000L):F4}");
        Check("diff untyped_loop(1000)",
            Math.Abs(interpBench.Call("untyped_loop", 1000L).AsDouble() - compiledBench.untyped_loop(GdValue.From(1000L)).AsDouble()) < 1e-6,
            $"interp={interpBench.Call("untyped_loop", 1000L).AsDouble():F4} compiled={compiledBench.untyped_loop(GdValue.From(1000L)).AsDouble():F4}");
        Check("diff vec_loop(1000)",
            interpBench.Call("vec_loop", 1000L).AsVector2().DistanceTo(compiledBench.vec_loop(1000L)) < 1e-3f,
            $"interp={interpBench.Call("vec_loop", 1000L).AsVector2()} compiled={compiledBench.vec_loop(1000L)}");
        Check("diff alloc_loop(100)",
            interpBench.Call("alloc_loop", 100L).AsInt64() == compiledBench.alloc_loop(100L),
            $"interp={interpBench.Call("alloc_loop", 100L).AsInt64()} compiled={compiledBench.alloc_loop(100L)}");
        Check("diff array_loop(100)",
            interpBench.Call("array_loop", 100L).AsInt64() == compiledBench.array_loop(100L),
            $"interp={interpBench.Call("array_loop", 100L).AsInt64()} compiled={compiledBench.array_loop(100L)}");
        Check("diff string_loop(100)",
            interpBench.Call("string_loop", 100L).AsInt64() == compiledBench.string_loop(100L),
            $"interp={interpBench.Call("string_loop", 100L).AsInt64()} compiled={compiledBench.string_loop(100L)}");

        // Dynamic call via real GdCallSite inline cache (both to compiled Callee and to interpreted Callee!).
        var compiledCallee = new GdTest.Compiled.Callee();
        var interpCalleeScript = LoadInterpretedScript(Path.Combine(gameDir, "callee.gd"));
        var interpCallee = interpCalleeScript.New().AsGodotObject();
        Check("diff dyn_call_loop -> compiled Callee",
            compiledBench.dyn_call_loop(GdValue.From(compiledCallee), GdValue.From(50L)).AsLong() == 50L,
            compiledCallee.v);
        Check("diff dyn_call_loop -> interpreted Callee",
            compiledBench.dyn_call_loop(GdValue.From(interpCallee), GdValue.From(50L)).AsLong() == 50L,
            interpCallee.Get("v"));

        // Match, lambda, dict/ops, statics!
        Check("match_test(0) == 'zero'", compiledBench.match_test(GdValue.From(0L)) == "zero", compiledBench.match_test(GdValue.From(0L)));
        Check("match_test(2) == 'small'", compiledBench.match_test(GdValue.From(2L)) == "small", compiledBench.match_test(GdValue.From(2L)));
        var pairArr = new Godot.Collections.Array { 7L, 9L };
        Check("match_test([7, 9]) == 'pair:7,9'", compiledBench.match_test(GdValue.From(pairArr)) == "pair:7,9", compiledBench.match_test(GdValue.From(pairArr)));
        var dictVal = new Godot.Collections.Dictionary { ["k"] = "hi" };
        Check("match_test({'k': 'hi'}) == 'dict:hi'", compiledBench.match_test(GdValue.From(dictVal)) == "dict:hi", compiledBench.match_test(GdValue.From(dictVal)));
        Check("match_test('x') == 'other'", compiledBench.match_test(GdValue.From("x")) == "other", compiledBench.match_test(GdValue.From("x")));
        Check("diff lambda_test(7) == 44",
            interpBench.Call("lambda_test", 7L).AsInt64() == compiledBench.lambda_test(7L) && compiledBench.lambda_test(7L) == 44L,
            compiledBench.lambda_test(7L));
        Check("diff dict_and_ops_test() == 130",
            interpBench.Call("dict_and_ops_test").AsInt64() == compiledBench.dict_and_ops_test() && compiledBench.dict_and_ops_test() == 130L,
            compiledBench.dict_and_ops_test());
        Check("static_counter_test increments and resets",
            compiledBench.static_counter_test() == 1 && compiledBench.static_counter_test() == 2,
            GdTest.Compiled.Bench.counter);
        Check("static property rejects null", !Bench.__GdClassRef.TrySetNamed("counter", GdValue.Nil) && Bench.counter == 2);
        using var point = new Bench__Pt();
        compiledBench.write_point(point, GdValue.From(9L));
        compiledBench.write_point(point, GdValue.Nil);
        Check("Variant write to known script property preserves previous value", point.x == 9);
        var derived = new DispatchChild();
        Check("base dispatch preserves widening and defaults", derived.invoke() == 21, derived.invoke());
        derived.Notification(1010);
        derived.Notification(1010, true);
        Check("notification chain reverses", derived.order == "ABBA", derived.order);
        var parent = new DispatchBase();
        var site = new GdCallSite("widen");
        var receivers = new[] { GdValue.From(parent), GdValue.From(derived) };
        var errors = 0;
        Parallel.For(0, 40_000, i =>
        {
            if (site.Invoke(receivers[i & 1], [GdValue.From(10L)]).AsLong() != 10 + (i & 1))
                Interlocked.Increment(ref errors);
        });
        Check("two receiver types share a concurrent call site", errors == 0, errors);
        parent.Free();
        derived.Free();

        using var src = LoadInterpretedScript(Path.Combine(gameDir, "parity.gd"));
        var interpreted = src.New().AsGodotObject();
        var compiled = new Parity();
        VerifyPropertyWrites(interpreted, compiled);
        foreach (var target in new GodotObject[] { interpreted, compiled })
        {
            var api = target.As<GdTest.Compiled.IParity>();
            var calls = new List<long>();
            api.Changed += calls.Add;
            target.Set("hp", default);
            Check("invalid property write skips custom setter", calls.Count == 0);
            api.Hp = -2;
            Check("setter and getter via contract", api.Hp == 1 && target.Get("hp").AsInt64() == 1);
            target.Set("hp", 150);
            api.Changed -= calls.Add;
            Check("property bridge", api.Hp == 101);
            api.Hp = 10;
            Check("event subscription and removal", calls.SequenceEqual([1L, 101L]), string.Join(",", calls));
            Check("default expressions", api.MoveTo() == 9 && api.MoveTo(new Vector3(1, 6, 3)) == 13);
            Check("capture by value", api.Capture() == 5);
#if REAL_T_IS_DOUBLE
            var vector = api.PreciseVector();
            Check("vector constants keep double precision", vector.X == 1.0000000001 && vector.Y == -2.0000000002, vector);
#endif
            Check("Unicode scalar indices", api.UnicodeCount() == 8);
            Check("typed array and flags", api.Samples[1] == 2 && (long)GdTest.Compiled.IParity.Flags.Second == 8
                && GdTest.Compiled.IParity.MaxHp == 100);
#if DEBUG
            const bool compiledAsserts = true;
#else
            const bool compiledAsserts = false;
#endif
            // A Release host can load a debug or editor engine with native assertions enabled.
            bool asserts = target == compiled ? compiledAsserts : OS.IsDebugBuild();
            Check($"assert side effects ({(target == compiled ? "compiled" : "native")})", api.CheckAssert() == (asserts ? 1 : 0));
            target.Free();
        }

        VerifyCoroutines(engine, gameDir);
        scene.QueueFree();
    }

    static void VerifyPropertyWrites(GodotObject interpreted, Parity compiled)
    {
        void Compare(string name, Variant input)
        {
            interpreted.Set(name, input);
            compiled.Set(name, input);
            using var expected = interpreted.Get(name);
            using var actual = compiled.Get(name);
            Check($"set {name} from {input.VariantType}", actual.VariantType == expected.VariantType &&
                GdValue.Eq(GdValue.FromVariant(actual), GdValue.FromVariant(expected)), $"native={expected} IL={actual}");
        }

        foreach (var name in new[] { "active", "weight", "title", "tag", "location", "offset_3d", "tint", "packed", "samples", "scores", "anything" })
            Compare(name, default);
        Compare("active", false);
        Compare("weight", 4L);
        Compare("tag", "updated");
        Compare("offset_3d", new Vector3I(3, 4, 5));
        Compare("weight", Vector3.One);
        Compare("samples", new Godot.Collections.Array<long> { 3, 2 });
        Compare("samples", new Godot.Collections.Array<string> { "wrong element type" });
        Compare("samples", new Godot.Collections.Array { 9L });
        Compare("scores", new Godot.Collections.Dictionary<string, long> { ["ok"] = 2L });
        Compare("scores", new Godot.Collections.Dictionary { ["invalid"] = 2L });
        Compare("bindings", new Godot.Collections.Dictionary<string, Variant> { ["ok"] = 2L });
        Compare("bindings", new Godot.Collections.Dictionary<string, long> { ["invalid"] = 3L });
        using var resource = new Resource();
        Compare("asset", resource);
        Compare("asset", compiled);
        Compare("asset", default);
        Compare("target_node", compiled);
        Compare("target_node", 42L);
        Compare("target_node", resource);
        Compare("target_node", default);
        var dynamicTarget = GdValue.From(compiled);
        GdRuntime.SetNamed(ref dynamicTarget, "weight", GdValue.From(7L));
        GdRuntime.SetNamed(ref dynamicTarget, "weight", GdValue.Nil);
        Check("dynamic writes convert valid numbers and reject null", compiled.weight == 7);
    }

    static void VerifyCoroutines(Engine engine, string gameDir)
    {
        using var script = LoadInterpretedScript(Path.Combine(gameDir, "suspension.gd"));
        var interpreted = script.New().AsGodotObject();
        var compiled = new Suspension();
        foreach (var target in new GodotObject[] { interpreted, compiled })
        {
            var pending = target.As<GdTest.Compiled.ISuspension>().WaitForTick();
            Check("typed contract waits for signal", !pending.IsCompleted);
            target.EmitSignal("tick", 40);
            Check("typed contract gets coroutine result", pending.IsCompletedSuccessfully && pending.Result == 42);
        }
        foreach (var (listener, emitter) in new (GodotObject, GodotObject)[]
                 { (interpreted, compiled), (compiled, interpreted), (compiled, compiled) })
        {
            listener.Set("answer", 0);
            listener.Call("listen", emitter);
            Check("nested call suspends", listener.Get("answer").AsInt64() == 0);
            emitter.EmitSignal("tick", 40);
            Check("nested call resumes inline with result", listener.Get("answer").AsInt64() == 42);
        }
        compiled.answer = 0;
        compiled.twice();
        compiled.EmitSignal("tick", 17);
        Check("second wait survives first emission", compiled.answer == 0);
        compiled.EmitSignal("tick", 25);
        Check("local survives suspension", compiled.answer == 42);
        compiled.answer = 0;
        compiled.until(new Signal(interpreted, "tick"), 42);
        interpreted.EmitSignal("tick", 9);
        Check("wait loop skips unrelated emission", compiled.answer == 0);
        interpreted.EmitSignal("tick", 42);
        Check("wait loop resumes on match", compiled.answer == 42);
        compiled.answer = 0;
        engine.Tree.Root.AddChild(compiled);
        compiled.after_timer();
        Check("timer suspends until next frame", compiled.answer == 0);
        for (int i = 0; i < 4 && compiled.answer == 0; i++) engine.Update();
        Check("timer resumes nested coroutine", compiled.answer == 42);
        compiled.listen_signal(new Signal(interpreted, "tick"));
        Check("external wait connected", interpreted.GetSignalConnectionList("tick").Count == 1);
        var cancelled = ((GdTest.Compiled.ISuspension)compiled).WaitForTick();
        compiled.Free();
        Check("freeing waiter cancels typed call", cancelled.IsCanceled);
        Check("freeing waiter disconnects external signal", interpreted.GetSignalConnectionList("tick").Count == 0);
        interpreted.EmitSignal("tick", 1);
        interpreted.Free();
    }

    static (double Milliseconds, long Bytes) BestMs(Action a, int runs = 7)
    {
        a();
        Thread.Sleep(50);
        a();
        var best = double.MaxValue;
        long bytes = 0;
        for (int i = 0; i < runs; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            var t = Stopwatch.GetTimestamp();
            a();
            var elapsed = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
            if (elapsed < best)
            {
                best = elapsed;
                bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            }
        }
        return (best, bytes);
    }

    static void RunBenchmarks(Engine engine, string gameDir, bool enableJit)
    {
        Console.WriteLine($"--- BENCHMARKS (gd_mode={(enableJit ? "mir-jit" : "interpreter")}) ---");

        var interpBench = LoadInterpretedScript(Path.Combine(gameDir, "bench.gd")).New().AsGodotObject();
        var interpCallee = LoadInterpretedScript(Path.Combine(gameDir, "callee.gd")).New();
        var compiledBench = new GdTest.Compiled.Bench();
        var compiledCallee = new GdTest.Compiled.Callee();
        var node = new Node2D();
        engine.Tree.Root.AddChild(node);

        void Row(string name, long n, Action gd, Action compiled)
        {
            var (g, gb) = BestMs(gd);
            var (c, cb) = BestMs(compiled);
            Console.WriteLine($"{name,-38} n={n,-8} gd={g * 1e6 / n,8:F1} ns/it   compiled={c * 1e6 / n,8:F1} ns/it   x{g / c:F2}   managed B/it gd={gb / (double)n:F2} compiled={cb / (double)n:F2}");
        }

        const long big = 1_000_000, mid = 200_000, small = 50_000;
        Row("typed_loop", big, () => interpBench.Call("typed_loop", big), () => compiledBench.typed_loop(big));
        Row("untyped_loop (real GdValue)", big, () => interpBench.Call("untyped_loop", big), () => compiledBench.untyped_loop(GdValue.From(big)));
        Row("vec_loop", big, () => interpBench.Call("vec_loop", big), () => compiledBench.vec_loop(big));
        Row("engine_loop (Node2D.position)", mid, () => interpBench.Call("engine_loop", node, mid), () => compiledBench.engine_loop(node, mid));
        Row("alloc_loop (Pt.new())", small, () => interpBench.Call("alloc_loop", small), () => compiledBench.alloc_loop(small));
        Row("array_loop", mid, () => interpBench.Call("array_loop", mid), () => compiledBench.array_loop(mid));
        Row("string_loop", mid, () => interpBench.Call("string_loop", mid), () => compiledBench.string_loop(mid));
        Row("dyn_call_loop (GD->GD vs real IC)", mid, () => interpBench.Call("dyn_call_loop", interpCallee, mid), () => compiledBench.dyn_call_loop(GdValue.From(compiledCallee), GdValue.From(mid)));
        Row("dyn_call_loop (real IC -> interp GD)", mid, () => interpBench.Call("dyn_call_loop", interpCallee, mid), () => compiledBench.dyn_call_loop(GdValue.From(interpCallee.AsGodotObject()), GdValue.From(mid)));

        node.QueueFree();
    }
}
