using Godot;
using twodog.Testing;
using twodog.Testing.Xunit;

namespace twodog.tests.EngineTests;

[Collection<HeadlessCollection>]
public class RefCountedDisposalTests(HeadlessFixture godot)
{
    [Fact]
    public void DisposingAnImageCanRaceTheEndOfAnUpload()
    {
        // The two native references stand in for the upload and a retained copy. When two of the
        // three owners let go together, a handle swap used to race the wrapper freeing the handle.
        const int count = 16384;
        var images = new Image[count];
        var uploads = new Variant[count];
        var retained = new Variant[count];
        var ids = new ulong[count];
        for (var i = 0; i < count; i++)
        {
            images[i] = new Image();
            ids[i] = images[i].GetInstanceId();
            uploads[i] = Variant.From(images[i]);
            retained[i] = Variant.From(images[i]);
        }

        using var start = new Barrier(2);
        var cancellation = TestContext.Current.CancellationToken;
        void Rendezvous()
        {
            if (!start.SignalAndWait(TimeSpan.FromSeconds(10), cancellation))
                throw new TimeoutException("Timed out waiting for the other image owner.");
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
                foreach (var image in images)
                {
                    Rendezvous();
                    image.Dispose();
                }
            });

        Assert.Empty(godot.Errors.Drain());
        for (var i = 0; i < count; i++)
        {
            using var rebound = retained[i].AsGodotObject();
            Assert.NotSame(images[i], rebound);
            Assert.Equal(ids[i], rebound.GetInstanceId());
            retained[i].Dispose();
        }
        Assert.DoesNotContain(ids, GodotObject.IsInstanceIdValid);
    }
}
