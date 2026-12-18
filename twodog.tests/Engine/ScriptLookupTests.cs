#if GODOT4_8_OR_GREATER
using System.Reflection;
using Godot;
using Godot.Bridge;
using Godot.NativeInterop;
using twodog.Testing;
using twodog.Testing.Xunit;

namespace twodog.tests.EngineTests;

[Collection<HeadlessCollection>]
public class ScriptLookupTests(HeadlessFixture godot)
{
    private sealed partial class ProbeEffect : CompositorEffect;
    private unsafe delegate void Lookup(Type type, godot_ref* script);

    [Theory]
    [InlineData("GetOrLoadOrCreateScriptForType")]
    [InlineData("GetOrCreateScriptBridgeForType")]
    public async Task LookupDuringFinalReleaseReplacesOnlyTheDyingScript(string method)
    {
        var token = TestContext.Current.CancellationToken;
        await Task.Run(() => RaceFinalRelease(method), token).WaitAsync(TimeSpan.FromSeconds(10), token);
        Assert.Empty(godot.Errors.Drain());
    }

    private static unsafe void RaceFinalRelease(string method)
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var bridge = typeof(ScriptManagerBridge);
        var lookup = bridge.GetMethod(method, flags)!.CreateDelegate<Lookup>();
        var map = bridge.GetField("_scriptTypeBiMap", flags)!.GetValue(null)!;
        var gate = (ReaderWriterLockSlim)map.GetType().GetField("ReadWriteLock")!.GetValue(map)!;

        godot_ref first = default, next = default, again = default;
        lookup(typeof(ProbeEffect), &first);
        Assert.False(first.IsNull);
        nint address = (nint)(&first);
        var release = new Thread(() => ((godot_ref*)address)->Dispose()) { IsBackground = true };
        try
        {
            // Hold the lookup lock until the destructor queues its write, then look up the same type.
            gate.EnterUpgradeableReadLock();
            try
            {
                release.Start();
                Assert.True(SpinWait.SpinUntil(() => gate.WaitingWriteCount > 0, 5000));
                lookup(typeof(ProbeEffect), &next);
                Assert.False(next.IsNull);
            }
            finally
            {
                gate.ExitUpgradeableReadLock();
                release.Join();
            }

            lookup(typeof(ProbeEffect), &again);
            Assert.Equal(next.Reference, again.Reference);
            using var effect = new ProbeEffect();
            Assert.True(GodotObject.IsInstanceValid(effect));
        }
        finally
        {
            again.Dispose();
            next.Dispose();
        }
    }
}
#endif
