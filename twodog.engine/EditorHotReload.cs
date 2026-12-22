using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection.Metadata;
using System.Threading.Tasks;

namespace twodog;

/// <summary>Configures C# reload before starting an embedded Godot editor.</summary>
public static class EditorHotReload
{
    private const string StartupPipe = "TWODOG_WATCH_STARTUP";
    private const string WatchProject = "TWODOG_WATCH_PROJECT";

    /// <summary>
    /// Runs the host on the calling thread, starting dotnet watch first for a plain editor launch.
    /// </summary>
    public static int Run(string[] args, string project, Action<string[]> runEditor, bool watchByDefault = true)
    {
        var options = args.TakeWhile(a => a != "--").ToArray();
        if (options.Any(a => a is "--editor-pid" or "-p" or "--project-manager"))
        {
            runEditor(args);
            return Environment.ExitCode;
        }

        static bool IsMode(string a) => a is "--hot-reload" or "--build-on-save" or "--no-hot-reload";
        var mode = options.LastOrDefault(IsMode);
        if (mode != null)
            args = [.. options.Where(a => !IsMode(a)), .. args.Skip(options.Length)];

        bool watched = Environment.GetEnvironmentVariable("DOTNET_WATCH") == "1";
        // Rider can install its update agent even for Run without an attached debugger.
        bool ide = !watched && (Debugger.IsAttached || MetadataUpdater.IsSupported);
        if (mode != null || watched || ide)
            AppContext.SetSwitch("Godot.Editor.BuildOnSave", mode == "--build-on-save" ||
                (!ide && mode != "--no-hot-reload"));

        bool automatic = watchByDefault && options.All(a => a is "-e" or "--editor");
        if (!watched && !ide && (mode == "--hot-reload" || (mode == null && automatic)))
            return Watch(project, args);

        if (watched && Environment.GetEnvironmentVariable(StartupPipe) is { } pipe)
        {
            Environment.SetEnvironmentVariable(StartupPipe, null);
            Environment.SetEnvironmentVariable(WatchProject, null);
            using var client = new NamedPipeClientStream(".", pipe, PipeDirection.Out);
            client.Connect(5000);
            using var writer = new BinaryWriter(client);
            writer.Write(Environment.ProcessId);
            runEditor(args);
            writer.Write(Environment.ExitCode);
        }
        else runEditor(args);
        return Environment.ExitCode;
    }

    private static int Watch(string project, string[] args)
    {
        string pipe = $"2dog-watch-{Guid.NewGuid():N}";
        using var startup = new NamedPipeServerStream(pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            ArgumentList = { "watch", "--project", project, "-c", "Debug", "run", "--" },
        };
        foreach (string arg in args) start.ArgumentList.Add(arg);
        start.Environment[StartupPipe] = pipe;
        string fullPath = Path.GetFullPath(project);
        start.Environment[WatchProject] = File.Exists(fullPath) ? Path.GetDirectoryName(fullPath) :
            Path.TrimEndingDirectorySeparator(fullPath);
        start.Environment["TWODOG_PLAY_HOT_RELOAD"] = Environment.GetEnvironmentVariable("TWODOG_PLAY_HOT_RELOAD") ?? "1";
        start.Environment["DOTNET_WATCH_RESTART_ON_RUDE_EDIT"] = "false";
        using var watch = Process.Start(start)!;
        try
        {
            // Answer the SDK's restart prompt with Never. Godot owns full assembly reloads.
            watch.StandardInput.WriteLine("v");
            var ready = startup.WaitForConnectionAsync();
            if (Task.WaitAny([ready, watch.WaitForExitAsync()], TimeSpan.FromMinutes(2)) != 0)
            {
                if (watch.HasExited) return watch.ExitCode;
                Console.Error.WriteLine("Timed out starting the watched editor. Try --build-on-save.");
                return 1;
            }
            ready.GetAwaiter().GetResult();
            using var reader = new BinaryReader(startup);
            using var editor = Process.GetProcessById(reader.ReadInt32());
            int result = reader.ReadInt32();
            editor.WaitForExit();
            return result;
        }
        catch (EndOfStreamException)
        {
            Console.Error.WriteLine("The watched editor exited unexpectedly.");
            return 1;
        }
        finally
        {
            // The SDK keeps waiting for another edit even after the editor closes.
            if (!watch.HasExited) watch.Kill(entireProcessTree: true);
        }
    }
}
