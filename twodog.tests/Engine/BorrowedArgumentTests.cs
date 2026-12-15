#if GODOT4_8_OR_GREATER
using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;
using twodog.Testing;
using twodog.Testing.Xunit;

namespace twodog.tests.EngineTests;

[Collection<HeadlessCollection>]
public class BorrowedArgumentTests(HeadlessFixture godot)
{
    private static readonly FieldInfo VariantDisposerField =
        typeof(Variant).GetField("_disposer", BindingFlags.Instance | BindingFlags.NonPublic)!;

    // Enough calls for .NET tiered compilation to promote non-inlined GodotSharp methods to Tier-1.
    private const int Tier1WarmupCalls = 64;

    [Fact]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    public void SetKeepsStringNameAndVariantAliveUntilItReturns()
    {
        using var resource = new ArrayMesh();
        for (int i = 0; i < Tier1WarmupCalls; i++)
            resource.Set(new StringName("resource_name"), Variant.From($"warmup-{i}"));

        var property = new StringName("resource_name");
        var propertyRef = new WeakReference(property);
        WeakReference? valueRef = null;
        (bool Property, bool Value)? alive = null;

        resource.Changed += () =>
        {
            GC.Collect();
            alive = (propertyRef.IsAlive, valueRef!.IsAlive);
        };

        resource.Set(property, CreateTrackedVariant("lifetime-check", out valueRef));

        Assert.Equal("lifetime-check", resource.ResourceName);
        Assert.NotNull(alive);
        Assert.Multiple(
            () => Assert.True(alive.Value.Property, "StringName property was collected before Set returned"),
            () => Assert.True(alive.Value.Value, "Variant disposer was collected before Set returned"));
        Assert.Empty(godot.Errors.Drain());
    }

    [Fact]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    public void TrackSetPathKeepsNodePathAliveUntilItReturns()
    {
        using var animation = new Animation();
        int track = animation.AddTrack(Animation.TrackType.Value);
        for (int i = 0; i < Tier1WarmupCalls; i++)
            animation.TrackSetPath(track, new NodePath($"Warmup/Node{i}:position"));

        var path = new NodePath("Root/Child:position");
        var pathRef = new WeakReference(path);
        bool? alive = null;

        animation.Changed += () =>
        {
            GC.Collect();
            alive = pathRef.IsAlive;
        };

        animation.TrackSetPath(track, path);

        Assert.Equal("Root/Child:position", animation.TrackGetPath(track).ToString());
        Assert.NotNull(alive);
        Assert.True(alive.Value);
        Assert.Empty(godot.Errors.Drain());
    }

    [Fact]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    public void ExpressionExecuteKeepsRefCountedBaseInstanceAliveUntilItReturns()
    {
        using var expression = new Expression();
        Assert.Equal(Error.Ok, expression.Parse("emit_signal(\"probe\")"));

        for (int i = 0; i < Tier1WarmupCalls; i++)
        {
            using var warmupTarget = new RefCounted();
            warmupTarget.AddUserSignal("probe");
            expression.Execute(null, warmupTarget);
        }

        var target = new RefCounted();
        target.AddUserSignal("probe");
        var targetRef = new WeakReference(target);
        bool? alive = null;

        target.Connect("probe", Callable.From(() =>
        {
            GC.Collect();
            alive = targetRef.IsAlive;
        }), (uint)GodotObject.ConnectFlags.OneShot);

        expression.Execute(null, target);

        Assert.NotNull(alive);
        Assert.True(alive.Value, "RefCounted baseInstance was collected before Expression.Execute returned");
        Assert.Empty(godot.Errors.Drain());
    }

    [Fact]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    public void AddAnimationKeepsStringNameAndRefCountedAliveUntilItReturns()
    {
        using var library = new AnimationLibrary();
        for (int i = 0; i < Tier1WarmupCalls; i++)
        {
            var warmupName = new StringName("warmup");
            library.AddAnimation(warmupName, new Animation());
            library.RemoveAnimation(warmupName);
        }

        var name = new StringName("walk");
        var animation = new Animation();
        var nameRef = new WeakReference(name);
        var animationRef = new WeakReference(animation);
        (bool Name, bool Animation)? alive = null;

        library.AnimationAdded += _ =>
        {
            GC.Collect();
            alive = (nameRef.IsAlive, animationRef.IsAlive);
        };

        Assert.Equal(Error.Ok, library.AddAnimation(name, animation));
        Assert.NotNull(alive);
        Assert.Multiple(
            () => Assert.True(alive.Value.Name, "StringName name was collected before AddAnimation returned"),
            () => Assert.True(alive.Value.Animation, "RefCounted animation was collected before AddAnimation returned"));
        Assert.Empty(godot.Errors.Drain());
    }

    [Fact]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    public void EmitSignalKeepsStringNameAndVarArgsAliveUntilItReturns()
    {
        var emitter = new GodotObject();
        try
        {
            emitter.AddUserSignal("probe");
            for (int i = 0; i < Tier1WarmupCalls; i++)
            {
                emitter.EmitSignal(new StringName("probe"), Variant.From($"warmup-{i}"));
                emitter.EmitSignal(new StringName("probe"), new[] { Variant.From($"warmup-{i}") }.AsSpan());
            }

            var signalArray = new StringName("probe");
            var signalArrayRef = new WeakReference(signalArray);
            WeakReference? argArrayRef = null;
            (bool Signal, bool Arg)? arrayAlive = null;

            emitter.Connect("probe", Callable.From((Variant _) =>
            {
                GC.Collect();
                arrayAlive = (signalArrayRef.IsAlive, argArrayRef!.IsAlive);
            }), (uint)GodotObject.ConnectFlags.OneShot);

            Assert.Equal(Error.Ok, emitter.EmitSignal(signalArray, CreateTrackedVariantArray("array-vararg", out argArrayRef)));
            Assert.NotNull(arrayAlive);
            Assert.Multiple(
                () => Assert.True(arrayAlive.Value.Signal, "StringName signal (array overload) was collected before EmitSignal returned"),
                () => Assert.True(arrayAlive.Value.Arg, "Variant vararg (array overload) was collected before EmitSignal returned"));

            var signalSpan = new StringName("probe");
            var signalSpanRef = new WeakReference(signalSpan);
            WeakReference? argSpanRef = null;
            (bool Signal, bool Arg)? spanAlive = null;

            emitter.Connect("probe", Callable.From((Variant _) =>
            {
                GC.Collect();
                spanAlive = (signalSpanRef.IsAlive, argSpanRef!.IsAlive);
            }), (uint)GodotObject.ConnectFlags.OneShot);

            Assert.Equal(Error.Ok, emitter.EmitSignal(signalSpan, CreateTrackedVariantArray("span-vararg", out argSpanRef).AsSpan()));
            Assert.NotNull(spanAlive);
            Assert.Multiple(
                () => Assert.True(spanAlive.Value.Signal, "StringName signal (span overload) was collected before EmitSignal returned"),
                () => Assert.True(spanAlive.Value.Arg, "Variant vararg (span overload) was collected before EmitSignal returned"));
            Assert.Empty(godot.Errors.Drain());
        }
        finally
        {
            emitter.Free();
        }
    }

    [Fact]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    public void EmitSignalKeepsOriginalVarArgOwnersWhenCallbackReplacesArrayElements()
    {
        var emitter = new GodotObject();
        try
        {
            emitter.AddUserSignal("probe");
            for (int i = 0; i < Tier1WarmupCalls; i++)
            {
                emitter.EmitSignal("probe", new[] { Variant.From($"warmup-{i}") });
            }

            var sharedArgs = CreateTrackedVariantArray("shared-payload", out var originalRef);
            (bool Alive, string? Seen)? secondHandler = null;

            emitter.Connect("probe", Callable.From((Variant _) =>
            {
                sharedArgs[0] = default;
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }), (uint)GodotObject.ConnectFlags.OneShot);

            emitter.Connect("probe", Callable.From((Variant received) =>
            {
                secondHandler = (originalRef.IsAlive, received.AsString());
            }), (uint)GodotObject.ConnectFlags.OneShot);

            Assert.Equal(Error.Ok, emitter.EmitSignal("probe", sharedArgs));
            Assert.NotNull(secondHandler);
            Assert.True(secondHandler.Value.Alive, "Original Variant owner was collected after first handler replaced array element");
            Assert.Equal("shared-payload", secondHandler.Value.Seen);

            // Also verify the >10 vararg heap-backed owner path (11 args via a GDScript receiver).
            using var script = new GDScript
            {
                SourceCode = """
                    extends RefCounted
                    var on_first: Callable
                    var on_second: Callable
                    func first(a0, a1, a2, a3, a4, a5, a6, a7, a8, a9, a10):
                        on_first.call()
                    func second(a0, a1, a2, a3, a4, a5, a6, a7, a8, a9, a10):
                        on_second.call(a0, a10)
                    """
            };
            Assert.Equal(Error.Ok, script.Reload());
            using var receiverVariant = script.New();
            using var receiver = receiverVariant.As<RefCounted>();
            var wideArgs = CreateWideTrackedVariantArray(out var wideFirstRef, out var wideLastRef);
            (bool FirstAlive, bool LastAlive, string FirstSeen, string LastSeen)? wideSecond = null;

            receiver.Set("on_first", Callable.From(() =>
            {
                wideArgs[0] = default;
                wideArgs[10] = default;
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }));
            receiver.Set("on_second", Callable.From((Variant first, Variant last) =>
            {
                wideSecond = (wideFirstRef.IsAlive, wideLastRef.IsAlive, first.AsString(), last.AsString());
            }));

            emitter.Connect("probe", new Callable(receiver, "first"), (uint)GodotObject.ConnectFlags.OneShot);
            emitter.Connect("probe", new Callable(receiver, "second"), (uint)GodotObject.ConnectFlags.OneShot);

            Assert.Equal(Error.Ok, emitter.EmitSignal("probe", wideArgs));
            Assert.NotNull(wideSecond);
            Assert.Multiple(
                () => Assert.True(wideSecond.Value.FirstAlive, "Original first Variant owner (>10 varargs) was collected"),
                () => Assert.True(wideSecond.Value.LastAlive, "Original last Variant owner (>10 varargs) was collected"),
                () => Assert.Equal("wide-first", wideSecond.Value.FirstSeen),
                () => Assert.Equal("wide-last", wideSecond.Value.LastSeen));

            Assert.Empty(godot.Errors.Drain());
        }
        finally
        {
            emitter.Free();
        }
    }

    [Fact]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    public void CallableCallKeepsVarArgsAliveUntilItReturns()
    {
        var noop = Callable.From((Variant _) => { });
        for (int i = 0; i < Tier1WarmupCalls; i++)
        {
            noop.Call(Variant.From($"warmup-{i}"));
            noop.Call(new[] { Variant.From($"warmup-{i}") }.AsSpan());
        }

        WeakReference? argArrayRef = null;
        bool? arrayAlive = null;

        var arrayCallable = Callable.From((Variant _) =>
        {
            GC.Collect();
            arrayAlive = argArrayRef!.IsAlive;
        });
        arrayCallable.Call(CreateTrackedVariantArray("callable-array", out argArrayRef));

        Assert.NotNull(arrayAlive);
        Assert.True(arrayAlive.Value, "Variant vararg (array overload) was collected before Callable.Call returned");

        WeakReference? argSpanRef = null;
        bool? spanAlive = null;

        var spanCallable = Callable.From((Variant _) =>
        {
            GC.Collect();
            spanAlive = argSpanRef!.IsAlive;
        });
        spanCallable.Call(CreateTrackedVariantArray("callable-span", out argSpanRef).AsSpan());

        Assert.NotNull(spanAlive);
        Assert.True(spanAlive.Value, "Variant vararg (span overload) was collected before Callable.Call returned");

        var callArgs = CreateTrackedVariantArray("callable-shared-payload", out var callOriginalRef);
        bool? callAlive = null;
        var callTarget = Callable.From((Variant _) =>
        {
            callArgs[0] = default;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            callAlive = callOriginalRef.IsAlive;
        });
        callTarget.Call(callArgs);

        Assert.NotNull(callAlive);
        Assert.True(callAlive.Value, "Original Variant owner was collected after Callable.Call callback replaced array element");
        Assert.Empty(godot.Errors.Drain());
    }

    [Fact]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    public void HandwrittenCollectionAndVariantOpsSurviveConcurrentGc()
    {
        var stop = false;
        var collections = 0;
        using var collectorReady = new ManualResetEventSlim();
        var collector = new Thread(() =>
        {
            collectorReady.Set();
            while (!Volatile.Read(ref stop))
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                Interlocked.Increment(ref collections);
            }
        })
        {
            IsBackground = true,
        };
        collector.Start();

        try
        {
            Assert.True(
                collectorReady.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken),
                "GC stress thread did not start");

            var payload = new byte[4096];
            for (int i = 0; i < payload.Length; i++)
                payload[i] = (byte)(i * 31);

            int collectionsBefore = Volatile.Read(ref collections);
            long deadline = System.Environment.TickCount64 + 10_000;
            for (int round = 0;
                 round < 300 || (Volatile.Read(ref collections) == collectionsBefore && System.Environment.TickCount64 < deadline);
                 round++)
            {
                RunHandwrittenRound(payload, round);
            }

            Assert.True(
                Volatile.Read(ref collections) > collectionsBefore,
                "GC stress thread completed no collections during the test rounds");
        }
        finally
        {
            Volatile.Write(ref stop, true);
            collector.Join();
        }

        Assert.Empty(godot.Errors.Drain());
    }

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void RunHandwrittenRound(byte[] payload, int round)
    {
        byte[] encoded = GD.VarToBytes(Variant.From(payload));
        Assert.True(encoded.Length >= payload.Length);
        Assert.Equal(payload[round % payload.Length], GD.BytesToVar(encoded).AsByteArray()[round % payload.Length]);

        string text = $"round-{round}-payload";
        Assert.Contains(text, GD.VarToStr(Variant.From(text)));
        Assert.NotEqual(0, GD.Hash(Variant.From(text)));
        Assert.Equal(text, Variant.From(text).AsString());

        var a = new Godot.Collections.Array { text, payload, round };
        var copy = a.Duplicate(deep: true);
        copy[0] = Variant.From($"updated-{round}");
        copy.Fill(Variant.From(text));
        var slice = copy.Slice(0, 2);
        var combined = new Godot.Collections.Array();
        combined.AddRange(slice);
        Assert.Equal(2, combined.Count);
        Assert.Equal(text, combined[1].AsString());

        var typed = new Godot.Collections.Array<string> { "b", "a" };
        typed[0] = text;
        typed.Sort();
        Assert.Equal(2, typed.Count);
        Assert.Equal(text, typed.Max());
        Assert.Equal("a", typed.Min());
        Assert.NotNull(typed.PickRandom());
        Assert.True(typed.IndexOf(text, 0) >= 0);
        Assert.True(typed.LastIndexOf(Variant.From(text)) >= 0);
        Assert.True(typed.LastIndexOf(Variant.From(text), typed.Count - 1) >= 0);
        typed.Fill(text);
        Assert.Equal(text, typed[0]);

        var left = new Godot.Collections.Dictionary { ["k"] = text };
        var right = new Godot.Collections.Dictionary { ["m"] = round };
        left.Merge(right, overwrite: true);
        var dup = left.Duplicate(deep: true);
        Assert.True(left.RecursiveEqual(dup));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Variant CreateTrackedVariant(string text, out WeakReference disposerRef)
    {
        var value = Variant.From(text);
        object? disposer = VariantDisposerField.GetValue(value);
        Assert.NotNull(disposer);
        disposerRef = new WeakReference(disposer);
        return value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Variant[] CreateTrackedVariantArray(string text, out WeakReference disposerRef) =>
        [CreateTrackedVariant(text, out disposerRef)];

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Variant[] CreateWideTrackedVariantArray(out WeakReference firstRef, out WeakReference lastRef)
    {
        var args = new Variant[11];
        args[0] = CreateTrackedVariant("wide-first", out firstRef);
        args[10] = CreateTrackedVariant("wide-last", out lastRef);
        return args;
    }
}
#endif
