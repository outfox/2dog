using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Godot;
using Engine = twodog.Engine;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var engine = new Engine("EditorLifecycleSmoke", AppContext.BaseDirectory,
            "--headless", "--editor", "--audio-driver", "Dummy")
        {
            CaptureErrors = true,
        };
        engine.Start();
        Node? watcher = null;
        for (int frame = 0; frame < 120 && watcher is null; frame++)
        {
            if (!engine.Update()) throw new Exception("Editor quit before its hot-reload watcher was ready.");
            watcher = engine.Tree.Root.FindChild("HotReloadAssemblyWatcher", recursive: true, owned: false);
            Thread.Sleep(10);
        }
        if (watcher is null) throw new Exception("Editor did not create its hot-reload watcher.");
        var timer = watcher.GetChildren().OfType<Godot.Timer>().Single();
        watcher.Call("RestartTimer");
        if (timer.IsStopped()) throw new Exception("The attached hot-reload timer did not start.");

        // Child nodes leave first during shutdown. A focus notification can arrive
        // while the watcher is still attached but its timer has already left.
        watcher.RemoveChild(timer);
        try
        {
            watcher.Call("RestartTimer");
            watcher.Notification((int)Node.NotificationWMWindowFocusIn);
            RequireNoErrors(engine);
        }
        finally { watcher.AddChild(timer); }

        var parent = watcher.GetParent();
        parent.RemoveChild(watcher);
        try
        {
            watcher.Call("RestartTimer");
            watcher.Notification((int)Node.NotificationWMWindowFocusIn);
            RequireNoErrors(engine);
        }
        finally { parent.AddChild(watcher); }
        watcher.Call("RestartTimer");
        if (timer.IsStopped()) throw new Exception("The reattached hot-reload timer did not resume.");

        // Let the first editor scan finish before testing normal teardown.
        var filesystem = EditorInterface.Singleton.GetResourceFilesystem();
        for (int frame = 0; filesystem.IsScanning(); frame++)
        {
            if (frame == 1000) throw new Exception("Editor filesystem scan did not finish.");
            if (!engine.Update()) throw new Exception("Editor quit during its filesystem scan.");
            Thread.Sleep(10);
        }
        TestReload(engine, watcher);
        engine.Dispose();
        engine.Completion.GetAwaiter().GetResult();
        RequireNoErrors(engine);
        Console.WriteLine("NATIVE_EDITOR_LIFECYCLE_SMOKE_PASSED");
    }

    private static void TestReload(Engine engine, Node watcher)
    {
        var (previous, nodeId) = WatchProjectUnload(engine.Tree.Root);
        var projectDll = Path.Combine(AppContext.BaseDirectory, "ReloadProject.dll");
        var timestamp = File.GetLastWriteTimeUtc(projectDll);
        QueueFinalizer();
        try
        {
            GC.Collect();
            if (!FinalizingRef.Started.Wait(TimeSpan.FromSeconds(10)))
                throw new Exception("Test object did not reach its finalizer.");

            var deadId = QueueProjectFinalizer();
            GC.Collect();
            File.SetLastWriteTimeUtc(projectDll, timestamp.AddSeconds(2));
            watcher.Notification((int)Node.NotificationWMWindowFocusIn);
            for (int i = 0; i < 10 && previous.IsAlive; i++)
                if (!engine.Update()) throw new Exception("Editor quit during assembly reload.");

            if (FinalizingRef.TimedOut)
                throw new Exception("Reload did not start unloading while the test finalizer was paused.");
            if (previous.IsAlive || !FinalizingRef.Resume.IsSet)
                throw new Exception("Editor did not unload the previous project assembly.");
            if (GodotObject.IsInstanceIdValid(deadId))
                throw new Exception("Reload resurrected a collected project object.");
            if (GodotObject.InstanceFromId(nodeId) is not Node node || node.Name != "Restored")
                throw new Exception("Editor did not restore the live project script.");
            node.Free();
            if (!GodotObject.IsInstanceValid(watcher) || !watcher.IsInsideTree())
                throw new Exception("Reload detached the editor's non-collectible watcher.");
            RequireNoErrors(engine);
        }
        finally
        {
            FinalizingRef.Resume.Set();
            File.SetLastWriteTimeUtc(projectDll, timestamp);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference, ulong) WatchProjectUnload(Node root)
    {
        var assembly = ProjectAssembly();
        var node = (Node)assembly.CreateInstance("ReloadNode")!;
        root.AddChild(node);
        var project = AssemblyLoadContext.GetLoadContext(assembly)!;
        project.Unloading += static _ => FinalizingRef.Resume.Set();
        return (new WeakReference(project, trackResurrection: true), node.GetInstanceId());
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void QueueFinalizer() => _ = new FinalizingRef();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong QueueProjectFinalizer() =>
        ((RefCounted)ProjectAssembly().CreateInstance("ReloadRef")!).GetInstanceId();

    private static System.Reflection.Assembly ProjectAssembly() =>
        AppDomain.CurrentDomain.GetAssemblies().Single(a => a.IsCollectible && a.GetName().Name == "ReloadProject");

    private static void RequireNoErrors(Engine engine)
    {
        var errors = engine.Errors.Drain();
        if (errors.Length != 0) throw new Exception(string.Join("\n", errors.Select(error => error.ToString())));
    }
}

internal partial class FinalizingRef : RefCounted
{
    internal static readonly ManualResetEventSlim Started = new();
    internal static readonly ManualResetEventSlim Resume = new();
    internal static bool TimedOut;

    protected override void Dispose(bool disposing)
    {
        // Keep the native instance registered after the GC has cleared its weak handle.
        if (!disposing)
        {
            Started.Set();
            TimedOut = !Resume.Wait(TimeSpan.FromSeconds(15));
        }
        base.Dispose(disposing);
    }
}
