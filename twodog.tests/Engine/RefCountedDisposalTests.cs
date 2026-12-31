using Godot;
using twodog.Testing;
using twodog.Testing.Xunit;

namespace twodog.tests.EngineTests;

[Collection<HeadlessCollection>]
public class RefCountedDisposalTests(HeadlessFixture godot)
{
    private sealed partial class ScriptedResource : Resource;

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void DisposalCanRaceANativeRelease(bool scripted, bool retain)
    {
        // The two native references stand in for the upload and a retained copy. When two of the
        // three owners let go together, a handle swap used to race the wrapper freeing the handle.
        int count = scripted ? 2048 : 16384;
        var objects = new Resource[count];
        var uploads = new Variant[count];
        var retained = new Variant[count];
        var ids = new ulong[count];
        for (var i = 0; i < count; i++)
        {
            objects[i] = scripted ? new ScriptedResource() : new Image();
            ids[i] = objects[i].GetInstanceId();
            uploads[i] = Variant.From(objects[i]);
            if (retain) retained[i] = Variant.From(objects[i]);
        }

        using var start = new Barrier(2);
        var cancellation = TestContext.Current.CancellationToken;
        void Rendezvous()
        {
            if (!start.SignalAndWait(TimeSpan.FromSeconds(10), cancellation))
                throw new TimeoutException("Timed out waiting for the other resource owner.");
        }

        Parallel.Invoke(new ParallelOptions { CancellationToken = cancellation },
            () =>
            {
                for (var i = 0; i < count; i++)
                {
                    Rendezvous();
                    Thread.SpinWait(i % 64);
                    uploads[i].Dispose();
                }
            },
            () =>
            {
                foreach (var resource in objects)
                {
                    Rendezvous();
                    resource.Dispose();
                }
            });

        Assert.Empty(godot.Errors.Drain());
        for (var i = 0; retain && i < count; i++)
        {
            using var rebound = retained[i].AsGodotObject();
            Assert.NotSame(objects[i], rebound);
            Assert.Equal(ids[i], rebound.GetInstanceId());
            retained[i].Dispose();
        }
        Assert.DoesNotContain(ids, GodotObject.IsInstanceIdValid);
    }

    [Fact]
    public void FailedCallableConstructionDoesNotKeepItsDisposedTargetAlive()
    {
        var weak = TryDisposedTarget();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(weak.IsAlive);
        Assert.Empty(godot.Errors.Drain());
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference TryDisposedTarget()
    {
        var target = new Resource();
        var action = Callable.From(target.EmitChanged);
        target.Dispose();
        Assert.Throws<ObjectDisposedException>(() => action.Call());
        Assert.Throws<ObjectDisposedException>(() => new SignalAwaiter(target, Resource.SignalName.Changed, target));
        return new WeakReference(target);
    }

    [Fact]
    public void DisposedVariantCopiesCannotUseReleasedCallable()
    {
        var original = Variant.From(Callable.From(() => { }));
        Assert.IsType<Callable>(original.Obj);
        var copy = original;
        original.Dispose();
        Assert.Throws<ObjectDisposedException>(() => copy.Obj);
        Assert.Throws<ObjectDisposedException>(() => copy.AsCallable());
        Assert.Throws<ObjectDisposedException>(() => copy.As<Callable>());
        copy.Dispose();
        Assert.Empty(godot.Errors.Drain());
    }
}
