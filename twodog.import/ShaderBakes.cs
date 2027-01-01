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

        var required = new Dictionary<string, ulong>(StringComparer.Ordinal);
        // Keep the pack beside its sidecars, but publish its name only after validation.
        var staged = Path.Combine(Path.GetDirectoryName(output)!, $".2dog-{Guid.NewGuid():N}.pck");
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
                if (driver == "d3d12" && !OperatingSystem.IsWindows())
                    throw new InvalidDataException($"Baking {method}:d3d12 for '{preset}' requires a Windows build host.");
                if (driver == "metal" && !OperatingSystem.IsMacOS())
                    throw new InvalidDataException($"Baking {method}:metal for '{preset}' requires a macOS build host.");
                var name = driver == null ? method : $"{method}-{driver}";
                var archive = Path.Combine(scratch.FullName, name + ".zip");
                int rc = Run(workerArgs, archive, bake, scratch.FullName);
                if (rc != 0) throw new InvalidDataException($"Shader bake {name} failed for '{preset}' (exit code {rc}).");
                if (File.Exists(archive + ".skip"))
                    throw new InvalidDataException($"Required shader bake {name} failed. {File.ReadAllText(archive + ".skip")} Check shader_baker/enabled and the build host.");
                if (!File.Exists(archive)) throw new InvalidDataException($"Shader bake {name} produced no archive.");
                using var zip = ZipFile.OpenRead(archive);
                var family = method == "mobile" ? "SceneForwardMobileShaderRD" : "SceneForwardClusteredShaderRD";
                var suffix = driver == null ? ".cache" : $".{driver}.cache";
                var found = false;
                foreach (var entry in zip.Entries)
                {
                    if (!entry.FullName.StartsWith(".godot/shader_cache/", StringComparison.Ordinal) ||
                        !entry.FullName.EndsWith(".cache", StringComparison.Ordinal)) continue;
                    if (entry.Length == 0) throw new InvalidDataException($"Empty shader cache in {name}: {entry.FullName}");
                    required[entry.FullName] = (ulong)entry.Length;
                    if (entry.FullName.StartsWith(".godot/shader_cache/" + family + "/", StringComparison.Ordinal) &&
                        entry.FullName.EndsWith(suffix, StringComparison.Ordinal)) found = true;
                }
                if (!found)
                    throw new InvalidDataException($"No {name} shader caches in the export. Check the editor, target driver and shader baker.");
            }

            if (required.Count == 0 && bakes.Any(b => b.Method != "gl_compatibility"))
                throw new InvalidDataException($"No requested shader driver applies to '{preset}' ({platform}). Check TwoDogBakeShaders.");

            int result = Run(workerArgs, staged, null, scratch.FullName);
            if (result != 0) return result;
            if (required.Count > 0)
            {
                if (!File.Exists(Path.Combine(scratch.FullName, "packed")))
                    throw new InvalidDataException("The editor did not pack the shader archives. Use matching 2dog editor tools.");
                foreach (var entry in GdpcPack.Read(staged).Entries)
                    if (required.TryGetValue(entry.Path, out var size) && size == entry.Size) required.Remove(entry.Path);
                if (required.Count > 0)
                    throw new InvalidDataException($"Final pack for '{preset}' is missing {required.Count} baked shader cache(s) or has incorrect sizes, including {required.Keys.First()}.");
            }
            File.Move(staged, output, overwrite: true);
            return 0;
        }
        finally
        {
            File.Delete(staged);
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
        // The shader baker can log compilation failures and still finish the archive with exit code zero.
        start.RedirectStandardError = bake != null;
        using var child = Process.Start(start)!;
        string? failure = null;
        if (bake != null)
        {
            while (child.StandardError.ReadLine() is { } line)
            {
                Console.Error.WriteLine(line);
                if (line.Contains("SHADER ERROR:") || line.Contains("Unable to retrieve SPIR-V data for shader.") ||
                    line.Contains("Failed to compile code to native for SPIR-V."))
                    failure ??= line;
            }
        }
        child.WaitForExit();
        if (failure != null) throw new InvalidDataException($"Shader bake {Path.GetFileNameWithoutExtension(output)} failed. {failure}");
        return child.ExitCode;
    }
}
