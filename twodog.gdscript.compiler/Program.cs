using System.Text.Json;
using twodog.GdScript.Compiler;

string mode = "contracts";
string? projectDir = null;
string? gdirPath = null;
string? inputs = null;
string? outputDir = null;
string ns = "Game.Scripts";
bool includeAddons = false;

for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--inputs" when i + 1 < args.Length:
            inputs = args[++i];
            break;
        case "--mode" when i + 1 < args.Length:
            mode = args[++i];
            break;
        case "--project" when i + 1 < args.Length:
            projectDir = args[++i];
            break;
        case "--gdir" when i + 1 < args.Length:
            gdirPath = args[++i];
            break;
        case "--out" when i + 1 < args.Length:
            outputDir = args[++i];
            break;
        case "--namespace" when i + 1 < args.Length:
            ns = args[++i];
            break;
        case "--include-addons":
            includeAddons = true;
            break;
    }
}

if (string.IsNullOrWhiteSpace(outputDir))
{
    Console.Error.WriteLine("Usage: twodog.gdscript.compiler --mode <contracts|compile> --project <dir> [--gdir <file>] --out <dir> [--namespace <ns>]");
    return 1;
}

outputDir = Path.GetFullPath(outputDir);
if (Directory.Exists(outputDir))
{
    foreach (var old in Directory.EnumerateFiles(outputDir, "*.g.cs"))
        File.Delete(old);
}
Directory.CreateDirectory(outputDir);

if (string.IsNullOrWhiteSpace(projectDir) || !Directory.Exists(projectDir))
{
    Console.Error.WriteLine($"twodog.gdscript.compiler: project directory not found: {projectDir}");
    return 1;
}
projectDir = Path.GetFullPath(projectDir);
List<GdContractParser.ContractScript> scripts;
try
{
    IEnumerable<string> files = inputs == null ? GdContractParser.CollectGdFiles(projectDir, includeAddons) : File.ReadAllLines(inputs);
    scripts = files.Order(StringComparer.Ordinal).Select(file => GdContractParser.ParseFile(
        "res://" + Path.GetRelativePath(projectDir, file).Replace('\\', '/'), File.ReadAllText(file))).ToList();
}
catch (Exception e) when (e is IOException or InvalidDataException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

if (mode == "contracts")
{
    var diags = ContractEmitter.EmitContracts(scripts, ns, outputDir, emitRegistrationModuleInitializer: true);
    bool hasError = false;
    foreach (var diag in diags)
    {
        Console.WriteLine(diag);
        if (diag.Contains(": error TDGD", StringComparison.Ordinal))
            hasError = true;
    }
    if (hasError)
        return 1;
    Console.WriteLine($"twodog.gdscript.compiler: generated {scripts.Count} contract(s) in {outputDir}");
    return 0;
}

if (mode == "compile")
{
    if (string.IsNullOrWhiteSpace(gdirPath) || !File.Exists(gdirPath))
    {
        Console.Error.WriteLine($"twodog.gdscript.compiler: gdir file not found: {gdirPath}");
        return 1;
    }
    if (string.IsNullOrWhiteSpace(projectDir))
    {
        Console.Error.WriteLine("twodog.gdscript.compiler: --project is required in compile mode.");
        return 1;
    }

    GdirDocument? doc;
    try { doc = JsonSerializer.Deserialize<GdirDocument>(File.ReadAllText(gdirPath)); }
    catch (JsonException ex)
    {
        Console.Error.WriteLine($"{gdirPath}: error TDGD006: {ex.Message}");
        return 1;
    }
    if (doc == null || doc.Format != "2dog.gdir.v1")
    {
        Console.Error.WriteLine($"twodog.gdscript.compiler: unsupported gdir format '{doc?.Format}'.");
        return 1;
    }

    var compiler = new CSharpCompiler(doc, ns, projectDir, outputDir, includeAddons: true, contracts: scripts)
    {
        Strict = args.Contains("--strict"),
        DoublePrecision = args.Contains("--double-precision"),
        ThrowErrors = args.Contains("--throw-errors"),
    };
    var rc = compiler.Compile();
    foreach (var diag in compiler.Diagnostics)
        Console.WriteLine(diag);
    if (rc != 0) return rc;
    Console.WriteLine($"twodog.gdscript.compiler: compiled {scripts.Count - compiler.Fallbacks.Count} script(s), {compiler.Fallbacks.Count} interpreted, into {outputDir}");
    return rc;
}

Console.Error.WriteLine($"twodog.gdscript.compiler: unknown mode '{mode}'. Expected 'contracts' or 'compile'.");
return 1;
