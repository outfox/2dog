using Godot;
using twodog;
using twodog.fixture;

namespace twodog.tests.EngineTests;

[Collection(nameof(EngineRestartCollection))]
public class GdScriptJitTests
{
    private const string LoopScript = """
        extends RefCounted

        func sum_loop(n: int) -> int:
            var total := 0
            for i in n:
                total += i
            return total
        """;

    [Fact]
    public void Engine_RecognizesJitFlag_AndRunsGdScriptAcrossRestarts()
    {
        var projectDir = Engine.ResolveProjectDir();
        AssemblyPreloader.PreloadGameAssemblies(projectDir);

        using (var withoutJit = new Engine("jit-default", projectDir, "--headless", "--audio-driver", "Dummy")
               {
                   CaptureErrors = true,
               })
        {
            withoutJit.Start(loadMainScene: false);
            Assert.DoesNotContain("--jit", OS.GetCmdlineArgs());
            Assert.Equal(499500L, RunSumLoop(1000));
            Assert.Empty(withoutJit.Errors.Drain());
        }

        // Godot consumes recognized engine flags instead of forwarding them to OS.GetCmdlineArgs().
        using (var withJit = new Engine(
                   "jit-enabled", projectDir, "--headless", "--audio-driver", "Dummy", "--jit", "--", "user-marker")
               {
                   CaptureErrors = true,
               })
        {
            withJit.Start(loadMainScene: false);
            Assert.DoesNotContain("--jit", OS.GetCmdlineArgs());
            Assert.Contains("user-marker", OS.GetCmdlineUserArgs());
            Assert.Equal(499500L, RunSumLoop(1000));
            Assert.Empty(withJit.Errors.Drain());
        }

        using (var restoredDefault = new Engine("jit-restored", projectDir, "--headless", "--audio-driver", "Dummy")
               {
                   CaptureErrors = true,
               })
        {
            restoredDefault.Start(loadMainScene: false);
            Assert.DoesNotContain("--jit", OS.GetCmdlineArgs());
            Assert.Equal(499500L, RunSumLoop(1000));
            Assert.Empty(restoredDefault.Errors.Drain());
        }
    }

    private static long RunSumLoop(int n)
    {
        using var script = new GDScript { SourceCode = LoopScript };
        Assert.Equal(Error.Ok, script.Reload());
        using var instance = new RefCounted();
        instance.SetScript(script);
        using var result = instance.Call("sum_loop", n);
        return result.AsInt64();
    }
}
