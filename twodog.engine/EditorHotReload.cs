using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection.Metadata;
using System.Text;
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
        if (RunStandIn()) return 0;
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
            return Watch(project, args, "Debug");

        runEditor(args);
        return Environment.ExitCode;
    }

    /// <summary>
    /// In the process that dotnet watch starts, passes the watcher's environment to the launcher and waits.
    /// The launcher owns the real host, so a watcher that stops its app can't take the editor or game with it.
    /// </summary>
    internal static bool RunStandIn()
    {
        if (Environment.GetEnvironmentVariable("DOTNET_WATCH") != "1" ||
            Environment.GetEnvironmentVariable(StartupPipe) is not { } pipe)
            return false;
        using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
        client.Connect(5000);
        using var writer = new BinaryWriter(client);
        string[] command = Environment.GetCommandLineArgs();
        var environment = Environment.GetEnvironmentVariables();
        writer.Write(command.Length);
        foreach (string part in command) writer.Write(part);
        writer.Write(Environment.CurrentDirectory);
        writer.Write(environment.Count);
        foreach (DictionaryEntry variable in environment)
        {
            writer.Write((string)variable.Key);
            writer.Write((string?)variable.Value ?? "");
        }
        client.ReadByte(); // Returns when the launcher closes the pipe or exits.
        return true;
    }

    private static ProcessStartInfo ReadHost(Stream standIn)
    {
        using var reader = new BinaryReader(standIn, Encoding.UTF8, leaveOpen: true);
        int count = reader.ReadInt32();
        string assembly = reader.ReadString();
        // The host's own executable carries its icon and Windows manifest.
        string executable = Path.ChangeExtension(assembly, OperatingSystem.IsWindows() ? ".exe" : null);
        bool hasExecutable = File.Exists(executable);
        var host = new ProcessStartInfo(hasExecutable ? executable : "dotnet") { UseShellExecute = false };
        if (!hasExecutable) host.ArgumentList.Add(assembly);
        while (--count > 0) host.ArgumentList.Add(reader.ReadString());
        host.WorkingDirectory = reader.ReadString();
        host.Environment.Clear();
        for (count = reader.ReadInt32(); count > 0; count--)
            host.Environment[reader.ReadString()] = reader.ReadString();
        host.Environment.Remove(StartupPipe);
        host.Environment.Remove(WatchProject);
        return host;
    }

    internal static int Watch(string project, string[] args, string configuration, bool repl = false)
    {
        string pipe = $"2dog-watch-{Guid.NewGuid():N}";
        using var startup = new NamedPipeServerStream(pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardInput = true, // Keep the watcher's shortcuts away from the host's terminal.
            ArgumentList = { "watch", "--project", project, "-c", configuration, "run", "--" },
        };
        foreach (string arg in args) start.ArgumentList.Add(arg);
        start.Environment[StartupPipe] = pipe;
        string fullPath = Path.GetFullPath(project);
        start.Environment[WatchProject] = File.Exists(fullPath) ? Path.GetDirectoryName(fullPath) :
            Path.TrimEndingDirectorySeparator(fullPath);
        if (!repl)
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
                Console.Error.WriteLine("Timed out starting the watched host. Try --no-hot-reload.");
                return 1;
            }
            ready.GetAwaiter().GetResult();
            using var host = Process.Start(ReadHost(startup))!;
            if (Task.WaitAny(host.WaitForExitAsync(), watch.WaitForExitAsync(), startup.ReadAsync(new byte[1]).AsTask()) != 0)
            {
                // The SDK prints its error only after the stand-in is gone.
                startup.Dispose();
                watch.WaitForExit(5000);
                StopWatcher();
                Console.Error.WriteLine("2dog: dotnet watch stopped, so in-place C# updates have ended. " +
                    "The app keeps running. Restart it to resume them.");
                host.WaitForExit();
            }
            return host.ExitCode;
        }
        finally { StopWatcher(); }

        // The SDK keeps waiting for another edit even after its app closes.
        void StopWatcher()
        {
            if (!watch.HasExited) watch.Kill(entireProcessTree: true);
        }
    }
}
