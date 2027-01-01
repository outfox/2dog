using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;

namespace twodog.pck;

internal static class ShaderBakes
{
    public static int Export(string[] args, string selection, string output, string project, string preset)
    {
        var bakes = ShaderBake.Parse(selection) ?? throw new ArgumentException(ShaderBake.Usage);
        var platform = bakes.Any(b => b.Driver != null)
            ? ShaderBake.PresetPlatform(File.ReadAllText(Path.Combine(project, "export_presets.cfg")), preset)
            : null;

        if (bakes.Any(b => b.Method == "gl_compatibility"))
            Console.WriteLine("2dog: gl_compatibility compiles shaders at runtime.");
        var workerArgs = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] is "--bake-shaders" or "--rendering-method" or "--rendering-driver" or "--output") { i++; continue; }
            workerArgs.Add(args[i]);
        }

        var scratch = Directory.CreateTempSubdirectory("2dog-shaders-");
        try
        {
            foreach (var bake in bakes.Where(b => b.Method != "gl_compatibility"))
            {
                var (method, driver) = bake;
                if (platform != null && !bake.Supports(platform))
                {
                    Console.WriteLine($"2dog: Skipping {method}:{driver} for {platform}.");
                    continue;
                }
                if (driver == "d3d12" && !OperatingSystem.IsWindows() || driver == "metal" && !OperatingSystem.IsMacOS())
                {
                    Console.WriteLine($"2dog: Skipping {method}:{driver} because this host cannot bake {driver}.");
                    continue;
                }
                var name = driver == null ? method : $"{method}-{driver}";
                var archive = Path.Combine(scratch.FullName, name + ".zip");
                int rc = Run(workerArgs, archive, bake, scratch.FullName);
                if (rc != 0) return rc;
                if (File.Exists(archive + ".skip"))
                {
                    Console.WriteLine("2dog: " + File.ReadAllText(archive + ".skip"));
                    File.Delete(archive);
                    continue;
                }
                using var zip = ZipFile.OpenRead(archive);
                var family = method == "mobile" ? "SceneForwardMobileShaderRD" : "SceneForwardClusteredShaderRD";
                var suffix = driver == null ? ".cache" : $".{driver}.cache";
                if (!zip.Entries.Any(e => e.FullName.StartsWith(".godot/shader_cache/" + family + "/", StringComparison.Ordinal) &&
                                          e.FullName.EndsWith(suffix, StringComparison.Ordinal)))
                    throw new InvalidDataException($"No {name} shader caches in the export. Check the editor, target driver and shader baker.");
            }

            int result = Run(workerArgs, output, null, scratch.FullName);
            if (result == 0 && Directory.EnumerateFiles(scratch.FullName, "*.zip").Any() &&
                !File.Exists(Path.Combine(scratch.FullName, "packed")))
                throw new InvalidDataException("The editor did not pack the shader archives. Use matching 2dog editor tools.");
            return result;
        }
        finally
        {
            scratch.Delete(true);
        }
    }

    private static int Run(List<string> args, string output, ShaderBake? bake, string directory)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        foreach (string arg in args) start.ArgumentList.Add(arg);
        start.ArgumentList.Add("--output");
        start.ArgumentList.Add(output);
        start.Environment["TWODOG_SHADER_BAKE_DIR"] = directory;
        start.Environment.Remove("TWODOG_SHADER_BAKE_DRIVER");
        if (bake is { } target)
        {
            // Godot writes every ZIP to the same "packtmp" name before moving it into place.
            if (OperatingSystem.IsWindows()) start.Environment["TMP"] = directory;
            start.Environment["TWODOG_SHADER_BAKE_METHOD"] = target.Method;
            if (target.Driver != null) start.Environment["TWODOG_SHADER_BAKE_DRIVER"] = target.Driver;
            start.ArgumentList.Add("--rendering-method");
            start.ArgumentList.Add(target.Method);
            // Vulkan's fog variants use a memory model the D3D12 shader compiler cannot translate.
            start.ArgumentList.Add("--rendering-driver");
            start.ArgumentList.Add(target.Driver == "d3d12" ? "d3d12" : OperatingSystem.IsMacOS() ? "metal" : "vulkan");
        }
        else start.Environment.Remove("TWODOG_SHADER_BAKE_METHOD");
        using var child = Process.Start(start)!;
        child.WaitForExit();
        return child.ExitCode;
    }
}
