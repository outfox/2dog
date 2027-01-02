using System.Diagnostics;
using System.Runtime.InteropServices;

namespace twodog.tests.ToolTests;

/// <summary>
/// Shared plumbing for tests that exercise the twodog.import helper as a
/// subprocess (import and export-pack modes): locates the helper, the
/// editor-variant libgodot and the GodotSharp directories, and stages
/// scratch copies of the game project.
/// </summary>
internal static class HelperToolTestBed
{
#if REAL_T_IS_DOUBLE
    private const string PrecisionSubdir = "double";
    private const string PrecisionSuffix = ".double";
#else
    private const string PrecisionSubdir = "";
    private const string PrecisionSuffix = "";
#endif
    public static string RepoRoot
    {
        get
        {
            var dir = AppContext.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "2dog.slnx")))
                dir = Path.GetDirectoryName(dir);
            Assert.SkipWhen(dir == null, "Repo root not found (packaged test run)");
            return dir!;
        }
    }

    public static string HelperPath
    {
        get
        {
            var candidates = new[] { "Release", "Debug", "Editor" }
                .Select(c => Path.Combine(RepoRoot, "twodog.import", "bin", PrecisionSubdir, c, "net10.0", "2dog.import.dll"))
                .ToList();

            // Fall back to the helper packaged inside the restored 2dog.engine package
            // (CI test jobs restore from the local feed without building twodog.import).
            var packageDir = Path.Combine(RepoRoot, ".packages", "2dog.engine" + PrecisionSuffix);
            if (Directory.Exists(packageDir))
            {
                candidates.AddRange(Directory.EnumerateDirectories(packageDir)
                    .OrderDescending()
                    .Select(v => Path.Combine(v, "tools", "net10.0", "2dog.import.dll")));
            }

            var helper = candidates.FirstOrDefault(File.Exists);
            Assert.SkipWhen(helper == null, "twodog.import helper not found (build output or packaged)");
            return helper!;
        }
    }

    public static string EditorLibGodot
    {
        get
        {
            var bin = Path.Combine(RepoRoot, "godot", "bin", PrecisionSubdir);
            var (rid, name, ext) =
                RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ("win-x64", "godot.windows.editor.x86_64.shared_library.dll", "dll") :
                RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? ("linux-x64", "libgodot.linuxbsd.editor.x86_64.shared_library.so", "so") :
                ("osx-arm64", "libgodot.macos.editor.arm64.shared_library.dylib", "dylib");
            var candidates = new List<string>
            {
                Path.Combine(bin, name.Replace(".editor.", ".editor" + PrecisionSuffix + ".")),
            };
            var pkgDir = Path.Combine(RepoRoot, ".packages", $"2dog.{rid}.editor{PrecisionSuffix}");
            if (Directory.Exists(pkgDir))
            {
                candidates.AddRange(Directory.EnumerateDirectories(pkgDir)
                    .OrderDescending()
                    .Select(v => Path.Combine(v, "runtimes", rid, "native", $"libgodot-editor.{ext}")));
            }
            var path = candidates.FirstOrDefault(File.Exists);
            Assert.SkipWhen(path == null, $"Editor libgodot not found: {candidates[0]}");
            return path!;
        }
    }

    public static (string apiDir, string toolsDir) GodotSharpDirs()
    {
        var apiCandidates = new List<string>
        {
            Path.Combine(RepoRoot, "godot", "bin", PrecisionSubdir, "GodotSharp", "Api", "Debug"),
        };
        var enginePkg = Path.Combine(RepoRoot, ".packages", "2dog.engine" + PrecisionSuffix);
        if (Directory.Exists(enginePkg))
            apiCandidates.AddRange(Directory.EnumerateDirectories(enginePkg).OrderDescending().Select(v => Path.Combine(v, "build", "api")));
        var apiDir = apiCandidates.FirstOrDefault(d => File.Exists(Path.Combine(d, "GodotPlugins.dll")));

        var toolsCandidates = new List<string>
        {
            Path.Combine(RepoRoot, "godot", "bin", PrecisionSubdir, "GodotSharp", "Tools"),
        };
        var toolsPkg = Path.Combine(RepoRoot, ".packages", "2dog.tools" + PrecisionSuffix);
        if (Directory.Exists(toolsPkg))
            toolsCandidates.AddRange(Directory.EnumerateDirectories(toolsPkg).OrderDescending().Select(v => Path.Combine(v, "tools", "GodotSharp", "Tools")));
        var toolsDir = toolsCandidates.FirstOrDefault(d => File.Exists(Path.Combine(d, "GodotTools.dll")));

        Assert.SkipWhen(apiDir == null, "GodotPlugins.dll not found");
        Assert.SkipWhen(toolsDir == null, "GodotTools.dll not found");
        return (apiDir!, toolsDir!);
    }

    public static int RunHelper(params string[] arguments)
    {
        var psi = new ProcessStartInfo("dotnet");
        foreach (var arg in new[] { "exec", HelperPath }.Concat(arguments)) psi.ArgumentList.Add(arg);
        return RunProcess(psi, "Import helper").ExitCode;
    }

    /// <summary>Runs <paramref name="psi"/> with redirected output; fails with that output on timeout.</summary>
    public static (int ExitCode, string Output) RunProcess(ProcessStartInfo psi, string name)
    {
        // Never inherit the process CWD: in-process engines chdir it into scratch projects that parallel tests
        // delete, and dotnet started in a deleted directory dies in getcwd (FileNotFoundException).
        if (string.IsNullOrEmpty(psi.WorkingDirectory)) psi.WorkingDirectory = RepoRoot;
        psi.UseShellExecute = false;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        using var process = Process.Start(psi)!;
        // Drain both streams concurrently; reading them sequentially can
        // deadlock once the other pipe's buffer fills.
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        var timedOut = !process.WaitForExit(TimeSpan.FromMinutes(3));
        if (timedOut)
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
        }
        Task.WaitAll(stdout, stderr);
        var output = stdout.Result + stderr.Result;
        if (timedOut)
            Assert.Fail(name + " timed out" + Environment.NewLine + output);
        return (process.ExitCode, output);
    }

    public static string CreateScratchProject()
    {
        var source = Path.Combine(RepoRoot, "demos", "showcase");
        var scratch = Path.Combine(Path.GetTempPath(), "2dog-import-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            // Project sources only: no .godot cache, no bin/obj, and no .uid
            // files, so the test proves they are regenerated.
            if (file.EndsWith(".uid")) continue;
            File.Copy(file, Path.Combine(scratch, Path.GetFileName(file)));
        }

        return scratch;
    }
}
