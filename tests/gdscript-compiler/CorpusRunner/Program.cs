using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using Godot;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using twodog.GdScript;
using twodog.GdScript.Compiler;
using Engine = twodog.Engine;

internal static class Program
{
    private static readonly HashSet<string> M3AwaitTests = new(StringComparer.OrdinalIgnoreCase)
    {
        "await_on_void",
        "await_signal_with_parameters",
        "await_with_overwritten_coroutine",
        "await_without_coroutine",
        "coroutine_clearing",
        "emit_after_await",
        "untyped_override_return_compatible_value_coroutine",
    };

    private static readonly HashSet<string> M3LifetimeTests = new(StringComparer.OrdinalIgnoreCase)
    {
        "release_at_end_of_statement",
        "set_does_not_leak",
        "self_destruction",
        "getter_with_freed_object",
        "free_is_callable",
    };

    private static readonly HashSet<string> M3ReflectionTests = new(StringComparer.OrdinalIgnoreCase)
    {
        "member_info",
        "member_info_inheritance",
        "member_info_abstract_methods",
        "metatypes",
        "gdscript",
        "export_group_no_name_conflict_with_properties",
    };

    private sealed record TestOutcome(string Name, string Scope, string Status, string Detail);

    [STAThread]
    static int Main(string[] args)
    {
        string? filter = null;
        bool forceExtract = false;
        bool includeMirJit = false;
        bool verbose = false;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--filter" && i + 1 < args.Length) filter = args[++i];
            else if (args[i] == "--extract") forceExtract = true;
            else if (args[i] == "--with-mir-jit") includeMirJit = true;
            else if (args[i] == "--verbose") verbose = true;
        }

        var repoRoot = FindRepoRoot();
        var featuresDir = Path.Combine(repoRoot, "godot", "modules", "gdscript", "tests", "scripts", "runtime", "features");
        var mirJitDir = Path.Combine(repoRoot, "godot", "modules", "gdscript", "tests", "scripts", "runtime", "mir_jit");

        var workDir = Path.Combine(repoRoot, "tests", "gdscript-compiler", "CorpusRunner", "obj", "corpus-project");
        var gdirPath = Path.Combine(workDir, "corpus.gdir.json");

        StageCorpusProject(workDir, featuresDir, includeMirJit ? mirJitDir : null);

        if (forceExtract || !File.Exists(gdirPath))
        {
            Console.WriteLine("Extracting Godot runtime corpus IR via libgodot-editor...");
            ExtractCorpusIr(repoRoot, workDir, gdirPath);
        }

        var doc = JsonSerializer.Deserialize<GdirDocument>(File.ReadAllText(gdirPath))
            ?? throw new InvalidOperationException("Failed to deserialize corpus.gdir.json");
        Console.WriteLine($"Loaded corpus GDIR: {doc.Scripts.Count} script class(es), {doc.Errors.Count} extract error(s).");

        // Build metadata references for in-process Roslyn compilation.
        var references = BuildMetadataReferences();

        Engine.AutoRegisterCompiledGdScript = false;
        using var engine = new Engine("GdScriptCorpusRunner", args: ["--headless", "--audio-driver", "Dummy"]);
        engine.Start();

        var testFiles = Directory.EnumerateFiles(workDir, "*.gd")
            .Where(f => !f.EndsWith(".notest.gd", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal)
            .ToList();

        var outcomes = new List<TestOutcome>();
        int idx = 0;
        foreach (var gdFile in testFiles)
        {
            var baseName = Path.GetFileNameWithoutExtension(gdFile);
            if (filter != null && !baseName.Contains(filter, StringComparison.OrdinalIgnoreCase))
                continue;

            var outFile = Path.ChangeExtension(gdFile, ".out");
            if (!File.Exists(outFile))
                continue;

            string scope = M3AwaitTests.Contains(baseName) ? "M3:await"
                : M3LifetimeTests.Contains(baseName) ? "M3:lifetime"
                : M3ReflectionTests.Contains(baseName) ? "M3:reflection"
                : "M2";

            var expected = ParseExpectedOut(outFile);
            var resPath = "res://" + Path.GetFileName(gdFile);
            var outcome = RunSingleTest(++idx, baseName, scope, resPath, expected, doc, workDir, references);
            outcomes.Add(outcome);

            if (verbose || filter != null)
                Console.WriteLine($"[{outcome.Scope,-13}] {outcome.Status,-12} {outcome.Name,-48} {outcome.Detail}");
        }

        PrintSummary(outcomes);
        return 0;
    }

    private static TestOutcome RunSingleTest(
        int seq,
        string name,
        string scope,
        string resPath,
        string expectedOutput,
        GdirDocument fullDoc,
        string workDir,
        List<MetadataReference> references)
    {
        var root = fullDoc.Scripts.FirstOrDefault(s => string.Equals(s.Path, resPath, StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(s.OwnerKey));
        if (root == null)
            return new(name, scope, "NO_IR", "script not present in corpus.gdir.json");

        // Gather root + inner classes + any referenced sibling scripts from fullDoc.
        var subset = CollectClosure(root, fullDoc);
        var subDoc = new GdirDocument
        {
            Format = fullDoc.Format,
            GodotVersion = fullDoc.GodotVersion,
            Scripts = subset,
        };

        var ns = $"Corpus_{seq}";
        var genDir = Path.Combine(workDir, "_gen", name);
        if (Directory.Exists(genDir)) Directory.Delete(genDir, true);
        Directory.CreateDirectory(genDir);

        try
        {
            var compiler = new CSharpCompiler(subDoc, ns, workDir, genDir, includeAddons: true);
            compiler.Compile();
        }
        catch (Exception ex)
        {
            return new(name, scope, "CODEGEN_ERR", $"{ex.GetType().Name}: {FirstLine(ex.Message)}");
        }

        var csFiles = Directory.EnumerateFiles(genDir, "*.g.cs").ToList();
        if (csFiles.Count == 0)
            return new(name, scope, "CODEGEN_EMPTY", "no .g.cs files emitted");

        var trees = csFiles.Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), path: f)).ToList();
        var compilation = CSharpCompilation.Create(
            $"CorpusAsm_{seq}",
            trees,
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));

        using var peStream = new MemoryStream();
        var emit = compilation.Emit(peStream);
        if (!emit.Success)
        {
            var firstErr = emit.Diagnostics.First(d => d.Severity == DiagnosticSeverity.Error);
            return new(name, scope, "ROSLYN_ERR", $"{firstErr.Id}: {FirstLine(firstErr.GetMessage())}");
        }

        peStream.Position = 0;
        var alc = new AssemblyLoadContext($"CorpusAlc_{seq}", isCollectible: true);
        try
        {
            var asm = alc.LoadFromStream(peStream);
            var rootType = asm.GetTypes().FirstOrDefault(t =>
            {
                var attr = t.GetCustomAttribute<ScriptPathAttribute>();
                return attr != null && string.Equals(attr.Path, resPath, StringComparison.OrdinalIgnoreCase);
            });
            if (rootType == null)
                return new(name, scope, "LOAD_ERR", $"compiled type with ScriptPath '{resPath}' not found");

            var output = new StringBuilder();
            GdRuntime.PrintSink = s => output.Append(s);
            try
            {
                var instance = Activator.CreateInstance(rootType);
                var testMethod = rootType.GetMethod("test", BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static);
                if (testMethod == null)
                    return new(name, scope, "NO_TEST_FN", "test() method not found");
                testMethod.Invoke(testMethod.IsStatic ? null : instance, null);
            }
            catch (TargetInvocationException tie) when (tie.InnerException != null)
            {
                var ie = tie.InnerException;
                return new(name, scope, "RUNTIME_ERR", $"{ie.GetType().Name}: {FirstLine(ie.Message)}");
            }
            catch (Exception ex)
            {
                return new(name, scope, "RUNTIME_ERR", $"{ex.GetType().Name}: {FirstLine(ex.Message)}");
            }
            finally
            {
                GdRuntime.PrintSink = null;
            }

            var actual = NormalizeOutput(output.ToString());
            var exp = NormalizeOutput(expectedOutput);
            if (actual == exp)
                return new(name, scope, "PASS", "");

            return new(name, scope, "OUTPUT_DIFF", $"expected={Quote(exp)} actual={Quote(actual)}");
        }
        finally
        {
            alc.Unload();
        }
    }

    private static List<GdirScript> CollectClosure(GdirScript root, GdirDocument fullDoc)
    {
        var byKey = fullDoc.Scripts.ToDictionary(s => s.Key, StringComparer.Ordinal);
        var byPath = fullDoc.Scripts
            .Where(s => string.IsNullOrEmpty(s.OwnerKey) && !string.IsNullOrEmpty(s.Path))
            .GroupBy(s => s.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var result = new List<GdirScript>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<GdirScript>();
        void Enqueue(GdirScript s)
        {
            if (visited.Add(s.Key)) queue.Enqueue(s);
        }

        Enqueue(root);
        // Always include Utils helper if present (used by ~15 corpus tests via global class_name Utils).
        var utilsScript = fullDoc.Scripts.FirstOrDefault(s => s.GlobalName == "Utils");
        if (utilsScript != null)
            Enqueue(utilsScript);
        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            result.Add(cur);

            // Inner classes owned by cur.
            foreach (var sub in fullDoc.Scripts.Where(s => s.OwnerKey == cur.Key))
                Enqueue(sub);

            // Base script.
            if (!string.IsNullOrEmpty(cur.BaseScriptKey) && byKey.TryGetValue(cur.BaseScriptKey, out var baseScr))
                Enqueue(baseScr);
            else if (!string.IsNullOrEmpty(cur.BaseScriptPath) && byPath.TryGetValue(cur.BaseScriptPath, out var baseByPath))
                Enqueue(baseByPath);

            // Referenced script constants/preloads.
            foreach (var c in cur.Constants)
            {
                if (c.Value?.Kind == "script" && !string.IsNullOrEmpty(c.Value.ScriptKey) && byKey.TryGetValue(c.Value.ScriptKey, out var refScr))
                    Enqueue(refScr);
            }
            foreach (var fn in cur.Functions)
            {
                foreach (var c in fn.Constants)
                {
                    if (c.Value?.Kind == "script" && !string.IsNullOrEmpty(c.Value.ScriptKey) && byKey.TryGetValue(c.Value.ScriptKey, out var refScr))
                        Enqueue(refScr);
                }
            }
        }
        return result;
    }

    private static void StageCorpusProject(string workDir, string featuresDir, string? mirJitDir)
    {
        Directory.CreateDirectory(workDir);
        File.WriteAllText(Path.Combine(workDir, "project.godot"), """
            config_version=5

            [application]
            config/name="GdScriptCorpus"
            """);

        // Copy Godot's shared test helper (class_name Utils) alongside the corpus scripts.
        var utilsSrc = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(featuresDir)!)!, "utils.notest.gd");
        if (File.Exists(utilsSrc))
        {
            var utilsDst = Path.Combine(workDir, "utils.notest.gd");
            if (!File.Exists(utilsDst) || File.GetLastWriteTimeUtc(utilsDst) < File.GetLastWriteTimeUtc(utilsSrc))
                File.Copy(utilsSrc, utilsDst, overwrite: true);
        }

        foreach (var srcDir in new[] { featuresDir, mirJitDir }.Where(d => d != null && Directory.Exists(d))!)
        {
            foreach (var f in Directory.EnumerateFiles(srcDir!, "*.*"))
            {
                var ext = Path.GetExtension(f);
                if (ext is not (".gd" or ".out" or ".tres" or ".tscn"))
                    continue;
                var dst = Path.Combine(workDir, Path.GetFileName(f));
                if (!File.Exists(dst) || File.GetLastWriteTimeUtc(dst) < File.GetLastWriteTimeUtc(f))
                    File.Copy(f, dst, overwrite: true);
            }
        }
    }

    private static void ExtractCorpusIr(string repoRoot, string workDir, string gdirPath)
    {
        var importDll = Path.Combine(repoRoot, "twodog.import", "bin", "Release", "net10.0", "2dog.import.dll");
        var editorLib = Path.Combine(repoRoot, "godot", "bin", "godot.windows.editor.x86_64.shared_library.dll");
        var apiDir = Path.Combine(repoRoot, "godot", "bin", "GodotSharp", "Api", "Debug");
        var toolsDir = Path.Combine(repoRoot, "godot", "bin", "GodotSharp", "Tools");

        var psi = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.ArgumentList.Add("exec");
        psi.ArgumentList.Add(importDll);
        psi.ArgumentList.Add("--extract-gdscript");
        psi.ArgumentList.Add(gdirPath);
        psi.ArgumentList.Add("--libgodot");
        psi.ArgumentList.Add(editorLib);
        psi.ArgumentList.Add("--api-dir");
        psi.ArgumentList.Add(apiDir);
        psi.ArgumentList.Add("--tools-dir");
        psi.ArgumentList.Add(toolsDir);
        psi.ArgumentList.Add(workDir);
        psi.Environment["GODOTSHARP_DIR"] = apiDir;
        psi.Environment["GODOT_TOOLS_DIR"] = toolsDir;

        using var proc = Process.Start(psi)!;
        var stdoutTask = proc.StandardOutput.ReadToEndAsync();
        var stderrTask = proc.StandardError.ReadToEndAsync();
        proc.WaitForExit();
        var stdout = stdoutTask.GetAwaiter().GetResult();
        var stderr = stderrTask.GetAwaiter().GetResult();
        if (proc.ExitCode != 0 || !File.Exists(gdirPath))
            throw new InvalidOperationException($"IR extraction failed (exit={proc.ExitCode}):\n{stdout}\n{stderr}");
    }

    private static List<MetadataReference> BuildMetadataReferences()
    {
        var refs = new List<MetadataReference>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddAsm(Assembly asm)
        {
            if (!string.IsNullOrEmpty(asm.Location) && paths.Add(asm.Location))
                refs.Add(MetadataReference.CreateFromFile(asm.Location));
        }

        // CoreLib + runtime assemblies from TPA list.
        var tpa = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
        if (!string.IsNullOrEmpty(tpa))
        {
            foreach (var p in tpa.Split(Path.PathSeparator))
            {
                if (File.Exists(p) && paths.Add(p))
                    refs.Add(MetadataReference.CreateFromFile(p));
            }
        }
        AddAsm(typeof(GodotObject).Assembly);
        AddAsm(typeof(GdValue).Assembly);
        return refs;
    }

    private static string ParseExpectedOut(string outFile)
    {
        var text = File.ReadAllText(outFile).Replace("\r\n", "\n");
        if (text.StartsWith("GDTEST_OK\n", StringComparison.Ordinal))
            return text["GDTEST_OK\n".Length..];
        if (text == "GDTEST_OK")
            return "";
        return text;
    }

    private static string NormalizeOutput(string s)
        => s.Replace("\r\n", "\n").TrimEnd('\n');

    private static string FirstLine(string s)
    {
        var i = s.IndexOfAny(['\r', '\n']);
        var line = i >= 0 ? s[..i] : s;
        return line.Length > 140 ? line[..140] + "..." : line;
    }

    private static string Quote(string s)
    {
        var one = s.Replace("\n", "\\n");
        return one.Length > 70 ? $"\"{one[..70]}...\"" : $"\"{one}\"";
    }

    private static void PrintSummary(List<TestOutcome> outcomes)
    {
        var m2 = outcomes.Where(o => o.Scope == "M2").ToList();
        var m3 = outcomes.Where(o => o.Scope != "M2").ToList();

        Console.WriteLine();
        Console.WriteLine($"=== GODOT GDSCRIPT CORPUS SCOREBOARD ===");
        Console.WriteLine($"M2 in-scope: {m2.Count(o => o.Status == "PASS")}/{m2.Count} PASS");
        foreach (var g in m2.GroupBy(o => o.Status).OrderByDescending(g => g.Count()))
            Console.WriteLine($"  {g.Key,-14} {g.Count(),3}");

        Console.WriteLine($"M3 deferred: {m3.Count(o => o.Status == "PASS")}/{m3.Count} PASS (await/lifetime/reflection)");

        Console.WriteLine();
        Console.WriteLine("--- Top M2 failure reasons ---");
        foreach (var g in m2.Where(o => o.Status != "PASS")
            .GroupBy(o => $"{o.Status}: {NormalizeReason(o.Detail)}")
            .OrderByDescending(g => g.Count())
            .Take(25))
        {
            var sample = string.Join(", ", g.Take(3).Select(x => x.Name));
            Console.WriteLine($"  ({g.Count(),2}) {g.Key}  [{sample}]");
        }
    }

    private static string NormalizeReason(string detail)
    {
        var i = detail.IndexOf("actual=", StringComparison.Ordinal);
        return i > 0 ? detail[..i].Trim() : detail;
    }

    private static string FindRepoRoot()
    {
        var dir = Directory.GetCurrentDirectory();
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir, "2dog.slnx")))
                return dir;
            dir = Directory.GetParent(dir)?.FullName;
        }
        throw new InvalidOperationException("Could not locate 2dog.slnx repo root.");
    }
}
