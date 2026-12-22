using Godot;
using twodog;
using twodog.fixture;

namespace twodog.tests.EngineTests;

[Collection(nameof(EngineRestartCollection))]
public class GdScriptRestartTests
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
    public void Engine_RunsGdScriptAcrossRestarts()
    {
        var projectDir = Engine.ResolveProjectDir();
        AssemblyPreloader.PreloadGameAssemblies(projectDir);

        for (int i = 0; i < 2; i++)
        {
            using var engine = new Engine("gdscript-restart", projectDir, "--headless", "--audio-driver", "Dummy", "--", "user-marker")
            {
                CaptureErrors = true,
            };
            engine.Start(loadMainScene: false);
            Assert.Contains("user-marker", OS.GetCmdlineUserArgs());
            Assert.Equal(499500L, RunSumLoop(1000));
            Assert.Empty(engine.Errors.Drain());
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
