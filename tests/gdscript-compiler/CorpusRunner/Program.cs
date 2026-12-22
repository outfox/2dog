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

internal partial class CorpusLogger : Logger
{
    // This standalone console project has no Godot script source generator.
    private static readonly StringName LogMessage = nameof(_LogMessage);
    private static readonly StringName LogError = nameof(_LogError);
    protected override bool HasGodotClassMethod(in Godot.NativeInterop.godot_string_name method) =>
        method == LogMessage || method == LogError || base.HasGodotClassMethod(in method);

    public override void _LogError(string function, string file, int line, string code, string rationale,
        bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
    {
        var text = rationale.Length > 0 ? rationale : code;
        if (errorType == (int)ErrorType.Script)
            GdRuntime.PrintSink?.Invoke($">> SCRIPT ERROR at {file.Replace("res://", "")}:{line} on {function}(): {text}\n");
        else
        {
            string kind = errorType == (int)ErrorType.Warning ? "WARNING" : "ERROR";
            GdRuntime.PrintSink?.Invoke($">> {kind}: {code}\n");
            if (rationale.Length > 0) GdRuntime.PrintSink?.Invoke($">>   {rationale}\n");
        }
    }

    public override void _LogMessage(string message, bool error)
    {
        if (!error) GdRuntime.PrintSink?.Invoke(message);
    }
}

internal static class Program
{
    private static readonly HashSet<string> M3AwaitTests = new(StringComparer.OrdinalIgnoreCase)
    {
        "await_on_void",
        "await_signal_with_parameters",
        "await_with_overwritten_coroutine",
        "await_without_coroutine",
        "emit_after_await",
        "untyped_override_return_compatible_value_coroutine",
    };

    private static readonly HashSet<string> M3LifetimeTests = new(StringComparer.OrdinalIgnoreCase)
    {
        "coroutine_clearing", // Asserts deterministic predelete of every RefCounted local.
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

    private sealed record TestOutcome(string Name, string Scope, string Status, string Detail, bool Interpreted = false);

    [STAThread]
    static int Main(string[] args)
    {
        try { return Run(args); }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }

    private static int Run(string[] args)
    {
        string? filter = null;
        bool forceExtract = false;
        bool includeTypedOperations = true;
        bool verbose = false;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--filter" && i + 1 < args.Length) filter = args[++i];
            else if (args[i] == "--extract") forceExtract = true;
            else if (args[i] == "--features-only") includeTypedOperations = false;
            else if (args[i] == "--verbose") verbose = true;
        }

        var repoRoot = FindRepoRoot();
        var featuresDir = Path.Combine(repoRoot, "godot", "modules", "gdscript", "tests", "scripts", "runtime", "features");
        var typedOperationsDir = Path.Combine(repoRoot, "godot", "modules", "gdscript", "tests", "scripts", "runtime", "typed_operations");

        var workDir = Path.Combine(repoRoot, "tests", "gdscript-compiler", "CorpusRunner", "obj", includeTypedOperations ? "runtime-all" : "runtime-features");
        var gdirPath = Path.Combine(workDir, "corpus.gdir.json");

        var changed = StageCorpusProject(workDir, featuresDir, includeTypedOperations ? typedOperationsDir : null);
        var editor = Path.Combine(repoRoot, "godot/bin/godot.windows.editor.x86_64.shared_library.dll");
        var helper = Path.Combine(repoRoot, "twodog.import/bin/Release/net10.0/2dog.import.dll");

        if (forceExtract || changed || !File.Exists(gdirPath) || new[] { editor, helper }.Any(f => File.GetLastWriteTimeUtc(f) > File.GetLastWriteTimeUtc(gdirPath)))
        {
            Console.WriteLine("Extracting Godot runtime corpus IR via libgodot-editor...");
            File.Delete(gdirPath);
            ExtractCorpusIr(repoRoot, workDir, gdirPath);
        }

        var doc = JsonSerializer.Deserialize<GdirDocument>(File.ReadAllText(gdirPath))
            ?? throw new InvalidOperationException("Failed to deserialize corpus.gdir.json");
        Console.WriteLine($"Loaded corpus GDIR: {doc.Scripts.Count} script class(es), {doc.Errors.Count} extract error(s).");

        // Build metadata references for in-process Roslyn compilation.
        var references = BuildMetadataReferences();

        Engine.AutoRegisterCompiledGdScript = false;
        using var engine = new Engine("GdScriptCorpusRunner", path: workDir, args: ["--headless", "--audio-driver", "Dummy"]);
        engine.Start();

        var testFiles = Directory.EnumerateFiles(Path.Combine(workDir, "runtime"), "*.gd", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(".notest.gd", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal)
            .ToList();

        var outcomes = new List<TestOutcome>();
        int analyzerFailures = 0;
        int idx = 0;
        foreach (var gdFile in testFiles)
        {
            var baseName = Path.GetFileNameWithoutExtension(gdFile);
            if (filter != null && !baseName.Contains(filter, StringComparison.OrdinalIgnoreCase))
                continue;

            var outFile = Path.ChangeExtension(gdFile, ".out");
            if (!File.Exists(outFile))
                throw new FileNotFoundException("Missing expected output", outFile);

            string scope = baseName == "error_path" || Path.GetFileName(Path.GetDirectoryName(gdFile)) == "errors" ? "M3:error"
                : M3AwaitTests.Contains(baseName) ? "M3:await"
                : M3LifetimeTests.Contains(baseName) ? "M3:lifetime"
                : M3ReflectionTests.Contains(baseName) ? "M3:reflection"
                : "M2";
            if (args.Contains("--errors-only") && scope != "M3:error") continue;

            var (expected, warnings) = ParseExpectedOut(outFile);
            var resPath = "res://" + Path.GetRelativePath(workDir, gdFile).Replace('\\', '/');
            var root = doc.Scripts.FirstOrDefault(script => script.Path == resPath && script.OwnerKey == "");
            if (root != null && !root.Warnings.SequenceEqual(warnings))
            {
                analyzerFailures++;
                Console.Error.WriteLine($"[analyzer] {resPath} expected={Quote(string.Join('\n', warnings))} actual={Quote(string.Join('\n', root.Warnings))}");
            }
            var outcome = RunSingleTest(++idx, baseName, scope, resPath, expected, doc, workDir, references);
            outcomes.Add(outcome);

            if (verbose || filter != null)
                Console.WriteLine($"[{outcome.Scope,-13}] {outcome.Status,-12} {outcome.Name,-48} {outcome.Detail}");
        }

        if (outcomes.Count == 0)
        {
            Console.Error.WriteLine($"No GDScript corpus fixtures matched '{filter ?? "*"}'.");
            return 1;
        }
        Console.WriteLine($"Analyzer warning differences: {analyzerFailures}/{outcomes.Count}");
        PrintSummary(outcomes);
        foreach (var error in doc.Errors) Console.Error.WriteLine(error);
        return analyzerFailures != 0 || doc.Errors.Count != 0 || outcomes.Any(o => o.Status != "PASS") ? 1 : 0;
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
            if (compiler.Compile() != 0)
                return new(name, scope, "CODEGEN_ERR", string.Join(" ", compiler.Diagnostics));
            if (compiler.Fallbacks.TryGetValue(resPath, out var reason))
            {
                if (scope is "M2" or "M3:await")
                    return new(name, scope, "UNEXPECTED_FALLBACK", reason);
                return RunInterpreted(name, scope, resPath, expectedOutput, reason);
            }
        }
        catch (Exception ex)
        {
            return new(name, scope, "CODEGEN_ERR", $"{ex.GetType().Name}: {FirstLine(ex.Message)}");
        }

        var csFiles = Directory.EnumerateFiles(genDir, "*.g.cs").ToList();
        if (csFiles.Count == 0)
            return new(name, scope, "CODEGEN_EMPTY", "no .g.cs files emitted");

        var options = new CSharpParseOptions(preprocessorSymbols: ["DEBUG"]);
        var trees = csFiles.Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), options, path: f)).ToList();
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
            using var logger = new CorpusLogger();
            OS.AddLogger(logger);
            GdRuntime.PrintSink = s => output.Append(s);
            GdRuntime.ErrorSink = (path, line, method, message) =>
                output.Append($">> SCRIPT ERROR at {path[6..]}:{line} on {method}(): {message}\n");
            GodotObject? instance = null;
            try
            {
                instance = (GodotObject?)Activator.CreateInstance(rootType);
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
                GdRuntime.ErrorSink = null;
                OS.RemoveLogger(logger);
                if (GodotObject.IsInstanceValid(instance))
                {
                    if (instance is RefCounted) instance.Dispose();
                    else instance!.Free();
                }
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

    private static TestOutcome RunInterpreted(string name, string scope, string path, string expected, string reason)
    {
        var output = new StringBuilder();
        using var logger = new CorpusLogger();
        OS.AddLogger(logger);
        GdRuntime.PrintSink = s => output.Append(s);
        try
        {
            var script = ResourceLoader.Load<GDScript>(path);
            var instance = script.New().AsGodotObject();
            try { instance.Call("test"); }
            finally
            {
                if (instance is RefCounted) instance.Dispose();
                else if (GodotObject.IsInstanceValid(instance)) instance.Free();
            }
        }
        finally
        {
            GdRuntime.PrintSink = null;
            OS.RemoveLogger(logger);
        }
        string actual = NormalizeOutput(output.ToString());
        bool matches = actual == NormalizeOutput(expected);
        return new(name, scope, matches ? "PASS" : "OUTPUT_DIFF",
            $"interpreter: {reason}" + (matches ? "" : $" actual={Quote(actual)}"), Interpreted: true);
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
                if (c.Value?.Kind == "gdscript" && !string.IsNullOrEmpty(c.Value.ScriptKey) && byKey.TryGetValue(c.Value.ScriptKey, out var refScr))
                    Enqueue(refScr);
            }
            foreach (var fn in cur.Functions)
            {
                foreach (var c in fn.Constants)
                {
                    if (c.Value is { Type: "String", Value: { } path } && path.GetString() is { } suffix && suffix.EndsWith(".gd"))
                    {
                        var relative = cur.Path[..(cur.Path.LastIndexOf('/') + 1)] + suffix.TrimStart('/');
                        if (byPath.TryGetValue(suffix, out var loaded) || byPath.TryGetValue(relative, out loaded))
                            Enqueue(loaded);
                    }
                    if (c.Value?.Kind == "gdscript" && !string.IsNullOrEmpty(c.Value.ScriptKey) && byKey.TryGetValue(c.Value.ScriptKey, out var refScr))
                        Enqueue(refScr);
                }
            }
        }
        return result;
    }

    private static bool StageCorpusProject(string workDir, string featuresDir, string? typedOperationsDir)
    {
        Directory.CreateDirectory(workDir);
        var source = Directory.GetParent(featuresDir)!.Parent!.FullName;
        var files = new HashSet<string>(StringComparer.Ordinal);
        bool changed = false;
        void Stage(string relative, byte[] bytes)
        {
            var dst = Path.Combine(workDir, relative);
            files.Add(dst);
            if (File.Exists(dst) && File.ReadAllBytes(dst).AsSpan().SequenceEqual(bytes)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.WriteAllBytes(dst, bytes);
            changed = true;
        }

        Stage("project.godot", """
            config_version=5
            [application]
            config/name="GdScriptCorpus"
            run/main_scene="res://boot.tscn"
            [debug]
            gdscript/warnings/unsafe_call_argument=1
            gdscript/warnings/unsafe_cast=1
            gdscript/warnings/unsafe_method_access=1
            gdscript/warnings/unsafe_property_access=1
            """u8.ToArray());
        Stage("boot.tscn", "[gd_scene format=3]\n[node name=\"Boot\" type=\"Node\"]\n"u8.ToArray());
        Stage("utils.notest.gd", File.ReadAllBytes(Path.Combine(source, "utils.notest.gd")));
        foreach (var dir in new[] { featuresDir, typedOperationsDir, Path.Combine(source, "runtime", "errors") })
        {
            if (dir == null) continue;
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                if (Path.GetExtension(file) is ".gd" or ".out" or ".tres" or ".tscn")
                    Stage(Path.GetRelativePath(source, file), File.ReadAllBytes(file));
        }
        foreach (var old in Directory.EnumerateFiles(Path.Combine(workDir, "runtime"), "*", SearchOption.AllDirectories))
            if (Path.GetExtension(old) is ".gd" or ".out" or ".tres" or ".tscn" && !files.Contains(old))
            {
                File.Delete(old);
                changed = true;
            }
        return changed;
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

    private static (string Output, string[] Warnings) ParseExpectedOut(string outFile)
    {
        var lines = File.ReadAllText(outFile).Replace("\r\n", "\n").Split('\n');
        int start = lines[0] is "GDTEST_OK" or "GDTEST_RUNTIME_ERROR" ? 1 : 0;
        var warnings = lines.Skip(start).TakeWhile(line => line.StartsWith("~~ WARNING at line ", StringComparison.Ordinal)).ToArray();
        return (string.Join('\n', lines.Skip(start + warnings.Length)), warnings);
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
        return $"\"{one}\"";
    }

    private static void PrintSummary(List<TestOutcome> outcomes)
    {
        var m2 = outcomes.Where(o => o.Scope == "M2").ToList();
        var awaits = outcomes.Where(o => o.Scope == "M3:await").ToList();

        Console.WriteLine();
        Console.WriteLine($"=== GODOT GDSCRIPT CORPUS SCOREBOARD ===");
        Console.WriteLine($"M2 in-scope: {m2.Count(o => o.Status == "PASS")}/{m2.Count} PASS");
        foreach (var g in m2.GroupBy(o => o.Status).OrderByDescending(g => g.Count()))
            Console.WriteLine($"  {g.Key,-14} {g.Count(),3}");

        Console.WriteLine($"M3 await: {awaits.Count(o => o.Status == "PASS")}/{awaits.Count} PASS");
        foreach (var group in outcomes.GroupBy(o => o.Scope).Where(g => g.Key is not ("M2" or "M3:await")))
            Console.WriteLine($"{group.Key}: {group.Count(o => o.Status == "PASS")}/{group.Count()} PASS");
        Console.WriteLine($"Interpreter fallbacks: {outcomes.Count(o => o.Interpreted)}/{outcomes.Count}");
        var failures = outcomes.Where(o => o.Status != "PASS").ToList();
        if (failures.Count == 0) return;

        Console.WriteLine();
        Console.WriteLine("--- Top failure reasons ---");
        foreach (var g in failures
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
