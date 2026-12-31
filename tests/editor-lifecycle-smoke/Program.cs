using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Godot;
using Engine = twodog.Engine;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var host = Directory.GetCurrentDirectory();
        bool disposable = File.Exists(Path.Combine(host, "ReloadProject", ".watch-smoke"));
        return twodog.EditorHotReload.Run(args, host, RunEditor, watchByDefault: disposable);
    }

    private static void RunEditor(string[] args)
    {
        if (System.Environment.GetEnvironmentVariable("TWODOG_TEST_IDE") == "1")
        {
            if (!System.Reflection.Metadata.MetadataUpdater.IsSupported ||
                System.Environment.GetEnvironmentVariable("DOTNET_WATCH") == "1" ||
                !AppContext.TryGetSwitch("Godot.Editor.BuildOnSave", out bool build) || build)
                throw new Exception("The editor did not defer to the active IDE hot reload session.");
            Console.WriteLine("EDITOR_IDE_HANDOFF_PASSED");
            return;
        }

        int path = Array.IndexOf(args, "--path");
        if (args.Contains("--editor-pid") && path >= 0)
        {
            RunPlayer(args[path + 1].Replace("%20", " "), args);
            return;
        }
        // Keep editor preferences and generated project files out of the user's profile and checkout.
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "._sc_"), "");
        var projectDir = Path.GetFullPath("ReloadProject");
        if (File.Exists(Path.Combine(projectDir, ".watch-smoke")))
        {
            if (args is not ([] or ["--", "--no-hot-reload"]))
                throw new Exception("The host changed the arguments after the Godot separator.");
            Run(projectDir, watched: true);
            return;
        }
        var project = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N")));
        try
        {
            Run(project.FullName);
        }
        finally
        {
            Directory.SetCurrentDirectory(AppContext.BaseDirectory);
            project.Delete(recursive: true);
        }
    }

    private static void RunPlayer(string project, string[] args)
    {
        if (!File.Exists(Path.Combine(project, ".watch-smoke"))) throw new Exception("Expected a disposable game.");
        using var engine = new Engine("EditorLifecycleSmoke", project, [.. args, "--headless", "--audio-driver", "Dummy"])
        {
            ProjectAssemblyDir = Path.Combine(project, ".godot/mono/temp/bin/Debug"),
        };
        engine.Start();
        var node = engine.Tree.CurrentScene;
        node.Set("Value", 73);
        int previous = 0;
        var deadline = System.Environment.TickCount64 + 90000;
        while (engine.Update() && System.Environment.TickCount64 < deadline)
        {
            if (!ReferenceEquals(node, engine.Tree.CurrentScene) || node.Get("Value").AsInt32() != 73)
                throw new Exception("Play replaced the managed scene or lost its state.");
            int revision = node.Call("Revision").AsInt32();
            if (revision != previous && node.Get("LastDrawn").AsInt32() == revision)
            {
                if (revision != previous + 1) throw new Exception("Skipped a Play revision.");
                File.WriteAllText(Path.Combine(project, $".godot/played-{revision}"), "");
                previous = revision;
            }
            if (revision == 3 && File.Exists(Path.Combine(project, ".godot/check-after-rebuild")) &&
                !File.Exists(Path.Combine(project, ".godot/still-playing")))
                File.WriteAllText(Path.Combine(project, ".godot/still-playing"), "");
            Thread.Sleep(10);
        }
    }

    private static void Run(string project, bool watched = false)
    {
        var output = Directory.CreateDirectory(Path.Combine(project, ".godot/mono/temp/bin/Debug")).FullName;
        var projectDll = Path.Combine(output, "ReloadProject.dll");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "project.godot"), Path.Combine(project, "project.godot"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, ".godot/global_script_class_cache.cfg"),
            Path.Combine(project, ".godot/global_script_class_cache.cfg"));
        if (!watched)
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, "ReloadProject.dll"), projectDll);
            foreach (var script in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "ReloadProject"), "*.cs"))
                File.Copy(script, Path.Combine(project, Path.GetFileName(script)));
            File.SetLastWriteTimeUtc(projectDll, DateTime.UnixEpoch.AddSeconds(1700000000));
        }
        using var engine = new Engine("EditorLifecycleSmoke", project,
            "--headless", "--editor", "--audio-driver", "Dummy")
        {
            CaptureErrors = true,
            ProjectAssemblyDir = output,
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
        if (!watched)
            CheckWatcherLifecycle(engine, watcher);

        var filesystem = EditorInterface.Singleton.GetResourceFilesystem();
        WaitUntil(engine, () => !filesystem.IsScanning(), "editor filesystem scan");
        if (watched)
            TestHotReload(engine, watcher, project);
        else
        {
            TestReload(engine, watcher, projectDll);
#if GODOT4_8_OR_GREATER
            TestBuildOnSave(engine, watcher, project);
#endif
            TestConcurrentHandleRegistration();
        }
        engine.Dispose();
        engine.Completion.GetAwaiter().GetResult();
        RequireNoErrors(engine);
        Console.WriteLine(watched ? "EDITOR_HOT_RELOAD_PASSED" : "NATIVE_EDITOR_LIFECYCLE_SMOKE_PASSED");
    }

    private static void CheckWatcherLifecycle(Engine engine, Node watcher)
    {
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
    }

    private static void TestHotReload(Engine engine, Node watcher, string project)
    {
        if (!System.Reflection.Metadata.MetadataUpdater.IsSupported)
            throw new Exception("SDK hot reload is unavailable.");
        CheckRiderLaunch(watcher);
        var source = Path.Combine(project, "ReloadNode.cs");
        var original = File.ReadAllText(source);
        var settings = EditorInterface.Singleton.GetEditorSettings();
        if (settings.GetSetting("dotnet/build/build_on_save").AsBool())
            throw new Exception("The host changed the user's Build on Save preference.");
        bool play = File.Exists(Path.Combine(project, "Play.tscn"));
        if (play)
        {
            EditorInterface.Singleton.PlayCustomScene("res://Play.tscn");
            WaitUntil(engine, () => File.Exists(Path.Combine(project, ".godot/played-1")), "first Play frame");
        }
        var root = new Node2D();
        EditorInterface.Singleton.AddRootNode(root);
        var (context, id) = WatchProjectUnload(root);
        var panel = (Node)watcher.GetParent().Get("MSBuildPanel").AsGodotObject();
        using var payload = new Resource();
        SetUnsavedState(id, payload, watcher);
        PumpFor(engine, 2000);
        var lastBuild = panel.Get("LastBuildInfo").AsGodotObject();
        if (play)
        {
            Console.WriteLine("EDITOR_READY_FOR_BUILDS");
            WaitUntil(engine, () => File.Exists(Path.Combine(project, ".godot/builds-done")), "external builds");
        }
        CheckInPlace(engine, id, project, original, play);
        if (!context.IsAlive || panel.Get("LastBuildInfo").AsGodotObject() != lastBuild)
            throw new Exception("Method changes unexpectedly triggered a rebuild.");
        int revision = 3;
        if (File.Exists(Path.Combine(project, ".watch-failure")))
        {
            CallRemovedLambda(engine, id, source, ++revision);
            FailWatcher(engine, project, source);
            // Build on Save must still pick up the edit that broke the watcher.
            WaitUntil(engine, () => !context.IsAlive, "the rebuild after the watcher stopped");
            context = ProjectContext();
            if (!HasRevision(id, revision))
                throw new Exception("The rebuild after the watcher stopped lost the edit or unsaved state.");
        }
        File.WriteAllText(source, original.Replace("Revision() => 1", "Revision() => MissingName"));
        WaitUntil(engine, () => panel.GetType().GetProperty("BuildResult")!.GetValue(panel)?.ToString() == "Error",
            "compiler diagnostics after a delta");
        if (!context.IsAlive || !HasRevision(id, revision))
            throw new Exception("A failed edit discarded the last in-place revision.");
        File.WriteAllText(source, original.Replace("public int Revision() => 1;", """
            [Export] public int Extra { get; set; } = 42;
            public int Revision() => 4;
            """));
        WaitUntil(engine, () => !context.IsAlive, "full reload after export change");
        CheckState(id, payload, watcher, 4);
        if (play)
        {
            File.WriteAllText(Path.Combine(project, ".godot/check-after-rebuild"), "");
            WaitUntil(engine, () => File.Exists(Path.Combine(project, ".godot/still-playing")),
                "original Play instance after the editor rebuilt");
            EditorInterface.Singleton.StopPlayingScene();
            WaitUntil(engine, () => !EditorInterface.Singleton.IsPlayingScene(), "Play to stop");
        }
        GodotObject.InstanceFromId(id)?.Free();
    }

    // A stored lambda outlives the edit that removes it. Calling it must report an error, not freeze the editor.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CallRemovedLambda(Engine engine, ulong id, string source, int revision)
    {
        var node = (Node)GodotObject.InstanceFromId(id)!;
        if (node.Call("Stored").AsInt32() != 41) throw new Exception("The stored lambda did not run.");
        File.WriteAllText(source, File.ReadAllText(source).Replace("Revision() => 3", $"Revision() => {revision}")
            .Replace("() => 41", "Replacement"));
        WaitUntil(engine, () => node.Call("Revision").AsInt32() == revision, "the edit that removes the stored lambda");
        Godot.Engine.PrintErrorMessages = false;
        try
        {
            node.Call("Stored");
            engine.Errors.Expect("HotReloadException");
        }
        finally { Godot.Engine.PrintErrorMessages = true; }
        PumpFor(engine, 1500); // Let the editor register this edit before the next one.
    }

    // The SDK gives up on a source file it can't read and stops the app it started.
    private static void FailWatcher(Engine engine, string project, string source)
    {
        // Lock the file before the watcher reads it, and release it before the editor's own build at three seconds.
        File.AppendAllText(source, "// Locked\n");
        using (File.Open(source, FileMode.Open, System.IO.FileAccess.ReadWrite, FileShare.None))
            PumpFor(engine, 2000);
        // watch.py creates this file once the terminal shows the cause and the launcher's message.
        WaitUntil(engine, () => File.Exists(Path.Combine(project, ".godot/watch-stopped")), "the watcher to stop");
    }

    private static void CheckRiderLaunch(Node watcher)
    {
        var manager = watcher.GetType().Assembly.GetType("GodotTools.Ides.Rider.RiderPathManager", throwOnError: true)!;
        var create = manager.GetMethod("RiderStartInfo", System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Static)!;
        var start = (System.Diagnostics.ProcessStartInfo)create.Invoke(null,
            ["rider", "My Game.slnx", "My Script.cs", 12, 4])!;
        if (!start.ArgumentList.TakeLast(6).SequenceEqual(["My Game.slnx", "--line", "12", "--column", "4", "My Script.cs"]))
            throw new Exception("Opening Rider lost the solution or script location.");
        if (start.Environment.Keys.Any(k => k.StartsWith("DOTNET_WATCH") || k.StartsWith("TWODOG_PLAY_") ||
                k is "DOTNET_MODIFIABLE_ASSEMBLIES" or "TWODOG_WATCH_STARTUP" or "TWODOG_WATCH_PROJECT") ||
            System.Environment.GetEnvironmentVariable("DOTNET_WATCH") != "1")
            throw new Exception("Rider inherited watch state or launching it changed the editor environment.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool HasRevision(ulong id, int revision)
    {
        var node = (Node)GodotObject.InstanceFromId(id)!;
        return node.Call("Revision").AsInt32() == revision && node.Get("Value").AsInt32() == 73;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CheckInPlace(Engine engine, ulong id, string project, string original, bool play)
    {
        var source = Path.Combine(project, "ReloadNode.cs");
        var node = (Node2D)GodotObject.InstanceFromId(id)!;
        foreach (int revision in new[] { 2, 3 })
        {
            File.WriteAllText(source, original.Replace("Revision() => 1", $"Revision() => {revision}")
                .Replace("DrawRevision(string? label, bool enabled = false) => 1", $"DrawRevision(string? label, bool enabled = false) => {revision}"));
            WaitUntil(engine, () => node.Get("LastDrawn").AsInt32() == revision,
                $"in-place revision {revision} and redraw");
            if (play)
                WaitUntil(engine, () => File.Exists(Path.Combine(project, $".godot/played-{revision}")),
                    $"Play revision {revision} and redraw");
            if (!ReferenceEquals(node, GodotObject.InstanceFromId(id)) || node.Get("Value").AsInt32() != 73)
                throw new Exception("Hot reload replaced the managed node or lost unsaved state.");
        }
        PumpFor(engine, 3500);
    }

    private static void TestReload(Engine engine, Node watcher, string projectDll)
    {
        var (previous, nodeId) = WatchProjectUnload(engine.Tree.Root);
        using var entered = new ManualResetEventSlim();
        using var callback = CreateReloadCallback(entered);
        using var inputs = new Godot.Collections.Array { callback };
        using var query = new Expression();
        if (query.Parse("cb.get_argument_count()", new[] { "cb" }) != Error.Ok ||
            query.Execute(inputs).AsInt32() != 1)
            throw new Exception("Could not inspect the live delegate.");
        using var invoke = new Expression();
        if (invoke.Parse("cb.call(41)", new[] { "cb" }) != Error.Ok)
            throw new Exception("Could not parse the callback invocation.");
        var timestamp = File.GetLastWriteTimeUtc(projectDll);
        QueueFinalizer();
        var running = Task.Run(() => invoke.Execute(inputs).AsInt32());
        try
        {
            if (!entered.Wait(TimeSpan.FromSeconds(10)))
                throw new Exception("The worker never entered the delegate.");
            GC.Collect();
            if (!FinalizingRef.Started.Wait(TimeSpan.FromSeconds(10)))
                throw new Exception("Test object did not reach its finalizer.");

            var deadId = QueueProjectFinalizer();
            GC.Collect();
#if GODOT4_8_OR_GREATER
            File.SetLastWriteTimeUtc(projectDll, timestamp.AddMilliseconds(100));
#else
            File.SetLastWriteTimeUtc(projectDll, timestamp.AddSeconds(2));
#endif
            watcher.Notification((int)Node.NotificationWMWindowFocusIn);
            for (int i = 0; i < 10 && previous.IsAlive; i++)
                if (!engine.Update()) throw new Exception("Editor quit during assembly reload.");

            if (running.GetAwaiter().GetResult() != 41)
                throw new Exception("Reload did not let the in-flight callback finish.");
            if (query.Execute(inputs).AsInt32() != 0 || query.HasExecuteFailed() || callback.AsCallable().Delegate != null)
                throw new Exception("The retired delegate is still accessible.");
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
            running.GetAwaiter().GetResult();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Variant CreateReloadCallback(ManualResetEventSlim entered)
    {
        var target = ProjectAssembly().CreateInstance("ReloadCallback")!;
        return (Variant)target.GetType().GetMethod("Create")!.Invoke(target, [entered, FinalizingRef.Resume])!;
    }

    private static void TestConcurrentHandleRegistration()
    {
        var context = new AssemblyLoadContext("concurrent handles", isCollectible: true);
        var target = context.LoadFromAssemblyPath(Path.Combine(AppContext.BaseDirectory, "ReloadProject.dll"))
            .CreateInstance("ReloadCallback")!;
        Parallel.For(0, 256, _ => CustomGCHandle.Free(CustomGCHandle.AllocStrong(target)));
        context.Unload();
        if (!CustomGCHandle.IsAlcBeingUnloaded(context))
            throw new Exception("The collectible handle table missed assembly unload.");
    }

    private static void TestBuildOnSave(Engine engine, Node watcher, string project)
    {
        const string setting = "dotnet/build/build_on_save";
        var settings = EditorInterface.Singleton.GetEditorSettings();
        if (!settings.HasSetting(setting) || settings.GetSetting(setting).AsBool())
            throw new Exception("Build on save should be available and off by default.");

        var fixture = Path.Combine(AppContext.BaseDirectory, "ReloadProject");
        var source = Path.Combine(project, "ReloadNode.cs");
        var original = File.ReadAllText(source);
        File.Copy(Path.Combine(fixture, "ReloadProject.csproj"), Path.Combine(project, "ReloadProject.csproj"));
        var (previous, id) = WatchProjectUnload(engine.Tree.Root);
        var plugin = AddPlugin(engine.Tree.Root);
        using var payload = new Resource();
        SetUnsavedState(id, payload, watcher);
        var panel = (Node)watcher.GetParent().Get("MSBuildPanel").AsGodotObject();
        bool Building() => panel.Get("IsBuildingOngoing").AsBool();

        settings.SetSetting(setting, true);
        try
        {
            settings.EmitSignal(EditorSettings.SignalName.SettingsChanged);
            var updated = original.Replace("public int Revision() => 1;", """
                /// <summary>Added during editor reload.</summary>
                [Export] public int Extra { get; set; } = 42;
                public int Revision() => 2;
                """);
            File.WriteAllText(source, updated);
            WaitUntil(engine, Building, "automatic build");
            WaitUntil(engine, () => !previous.IsAlive, "updated assembly");
            CheckState(id, payload, watcher, 2);
            CheckInspector(engine);
            CheckPlugin(plugin);

            var good = ProjectContext();
            File.WriteAllText(source, "#error Intentional smoke test compiler error\n" + updated);
            WaitUntil(engine, Building, "failing build");
            WaitUntil(engine, () => !Building(), "compiler diagnostics");
            if (!good.IsAlive || panel.GetType().GetProperty("BuildResult")!.GetValue(panel)?.ToString() != "Error")
                throw new Exception("Compiler failure did not leave the working assembly loaded.");
            CheckState(id, payload, watcher, 2);

            // MSBuild can fail after copying a new DLL. Neither focus nor timer polling may load that output.
            var targets = Path.Combine(project, "Directory.Build.targets");
            File.WriteAllText(targets, """
                <Project>
                  <Target Name="FailAfterCopy" AfterTargets="Build">
                    <Error Text="Intentional post-build failure" />
                  </Target>
                </Project>
                """);
            File.WriteAllText(source, updated.Replace("Revision() => 2", "Revision() => 99"));
            WaitUntil(engine, Building, "post-build failure");
            WaitUntil(engine, () => !Building(), "post-build diagnostics");
            watcher.Notification((int)Node.NotificationWMWindowFocusIn);
            PumpFor(engine, 1100);
            if (!good.IsAlive)
                throw new Exception("Loaded output from a failed build.");
            CheckState(id, payload, watcher, 2);
            File.Delete(targets);
            File.WriteAllText(source, updated.Replace("Revision() => 2", "Revision() => 3"));
            WaitUntil(engine, Building, "recovery build");
            var firstBuild = panel.Get("LastBuildInfo").AsGodotObject();
            File.WriteAllText(source, updated.Replace("Revision() => 2", "Revision() => 4"));
            WaitUntil(engine, () => panel.Get("LastBuildInfo").AsGodotObject() != firstBuild, "queued build");
            WaitUntil(engine, () => !good.IsAlive && !Building(), "queued edit");
            CheckState(id, payload, watcher, 4);
            RequireNoErrors(engine);

            var beforeRemoval = ProjectContext();
            File.WriteAllText(source, "using Godot; public partial class ReloadRef : RefCounted { }");
            WaitUntil(engine, () => !beforeRemoval.IsAlive, "removed class");
            CheckPlaceholder(id);
            var beforeRestore = ProjectContext();
            File.WriteAllText(source, updated);
            WaitUntil(engine, () => !beforeRestore.IsAlive, "restored class");
            CheckState(id, payload, watcher, 2);
            RequireNoErrors(engine);

            var beforeThrow = ProjectContext();
            File.WriteAllText(source, updated.Replace("public int Revision()",
                "public ReloadNode() => throw new System.Exception(\"Expected reload failure\"); public int Revision()"));
            // Assert the intentional exception through the error callback without printing it as a CI failure.
            Godot.Engine.PrintErrorMessages = false;
            try
            {
                WaitUntil(engine, () => !beforeThrow.IsAlive, "failed constructor");
                engine.Errors.Expect("Expected reload failure");
            }
            finally { Godot.Engine.PrintErrorMessages = true; }
            CheckPlaceholder(id);
            var beforeRepair = ProjectContext();
            File.WriteAllText(source, updated);
            WaitUntil(engine, () => !beforeRepair.IsAlive, "repaired constructor");
            CheckState(id, payload, watcher, 2);
            CheckPlugin(plugin);
            settings.SetSetting(setting, false);
            settings.EmitSignal(EditorSettings.SignalName.SettingsChanged);
            var lastBuild = panel.Get("LastBuildInfo").AsGodotObject();
            File.WriteAllText(source, updated.Replace("Revision() => 2", "Revision() => 5"));
            PumpFor(engine, 1200);
            if (panel.Get("LastBuildInfo").AsGodotObject() != lastBuild)
                throw new Exception("The disabled watcher started a build.");
            var beforeManual = ProjectContext();
            panel.Call("BuildProject", false);
            WaitUntil(engine, () => !beforeManual.IsAlive, "manual build");
            CheckState(id, payload, watcher, 5);
            RequireNoErrors(engine);

            // Close the editor with a real build in flight. Its output handlers must leave with the editor.
            settings.SetSetting(setting, true);
            settings.EmitSignal(EditorSettings.SignalName.SettingsChanged);
            File.WriteAllText(source, original);
            WaitUntil(engine, Building, "build during shutdown");
        }
        finally
        {
            settings.SetSetting(setting, false);
            settings.EmitSignal(EditorSettings.SignalName.SettingsChanged);
            GodotObject.InstanceFromId(plugin)?.Free();
            GodotObject.InstanceFromId(id)?.Free();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong AddPlugin(Node root)
    {
        var plugin = (EditorPlugin)ProjectAssembly().CreateInstance("ReloadPlugin")!;
        root.AddChild(plugin);
        return plugin.GetInstanceId();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CheckPlugin(ulong id)
    {
        var plugin = (EditorPlugin)GodotObject.InstanceFromId(id)!;
        var before = plugin.Get("Notifications").AsInt32();
        EditorInterface.Singleton.GetSelection().EmitSignal(EditorSelection.SignalName.SelectionChanged);
        if (plugin.Get("Notifications").AsInt32() != before + 1)
            throw new Exception("Editor plugin registration was lost or duplicated.");
    }

    private static void CheckInspector(Engine engine)
    {
        var editor = EditorInterface.Singleton;
        WaitUntil(engine, () => editor.GetInspector().FindChildren("*", "EditorProperty", true, false)
            .OfType<EditorProperty>().Any(p => p.GetEditedProperty().ToString() == "Extra" &&
                p.TooltipText == "property|\"ReloadNode.cs\"|Extra"), "new Inspector property and tooltip");
        editor.GetScriptEditor().GotoHelp("class_name:\"ReloadNode.cs\"");
        WaitUntil(engine, () => editor.GetScriptEditor().FindChildren("*", "RichTextLabel", true, false)
            .OfType<RichTextLabel>().Any(p => p.GetParent().IsClass("EditorHelp") &&
                p.GetParsedText().Contains("Added during editor reload.")), "updated script documentation");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CheckPlaceholder(ulong id)
    {
        var node = (Node)GodotObject.InstanceFromId(id)!;
        if (node.GetScript().AsGodotObject() is not Script || node.Get("Value").AsInt32() != 73)
            throw new Exception("Placeholder lost the script or the unsaved export.");
    }

    private static void PumpFor(Engine engine, int milliseconds)
    {
        var until = System.Environment.TickCount64 + milliseconds;
        WaitUntil(engine, () => System.Environment.TickCount64 >= until, "watcher timer");
    }

    private static void WaitUntil(Engine engine, Func<bool> ready, string step)
    {
        var deadline = System.Environment.TickCount64 + 90000;
        while (!ready())
        {
            if (!engine.Update() || System.Environment.TickCount64 > deadline)
                throw new Exception($"Editor quit or timed out waiting for {step}.");
            Thread.Sleep(10);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ProjectContext() =>
        new(AssemblyLoadContext.GetLoadContext(ProjectAssembly()), trackResurrection: true);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void SetUnsavedState(ulong id, Resource payload, Node watcher)
    {
        var node = (Node)GodotObject.InstanceFromId(id)!;
        node.Set("Value", 73);
        node.Set("Payload", payload);
        node.Set("Target", watcher);
        node.Connect(Node.SignalName.ChildOrderChanged, new Callable(node, "Increment"));
        EditorInterface.Singleton.InspectObject(node);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CheckState(ulong id, Resource payload, Node watcher, int revision)
    {
        var node = (Node)GodotObject.InstanceFromId(id)!;
        if (node.Call("Revision").AsInt32() != revision || node.Get("Value").AsInt32() != 73 ||
            node.Get("Extra").AsInt32() != 42 || node.Get("Payload").AsGodotObject() != payload ||
            node.Get("Target").AsGodotObject() != watcher)
            throw new Exception($"Wrong script or lost state after revision {revision}.");
        node.EmitSignal(Node.SignalName.ChildOrderChanged);
        if (node.Get("Value").AsInt32() != 74)
            throw new Exception("Signal connection was lost or duplicated.");
        node.Set("Value", 73);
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
