using Godot;
using twodog;
using twodog.fixture;

namespace twodog.tests.EngineTests;

[Collection(nameof(EngineRestartCollection))]
public class GdScriptRestartTests
{
    private const string Script = """
        extends RefCounted

        func sum_loop(n: int) -> int:
            var total := 0
            for i in n:
                total += i
            return total

        func sum_recursive(n: int) -> int:
            if n == 0:
                return 0
            return n + sum_recursive(n - 1)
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
            CheckScriptCalls();
            Assert.Empty(engine.Errors.Drain());
        }
    }

    private static void CheckScriptCalls()
    {
        using var script = new GDScript { SourceCode = Script };
        Assert.Equal(Error.Ok, script.Reload());
        using var instance = new RefCounted();
        instance.SetScript(script);
        using var loop = instance.Call("sum_loop", 1000);
        Assert.Equal(499500L, loop.AsInt64());
        // Unoptimized clang-cl builds used over 130 KiB of native stack per VM call.
        using var recursive = instance.Call("sum_recursive", 32);
        Assert.Equal(528L, recursive.AsInt64());
    }
}
