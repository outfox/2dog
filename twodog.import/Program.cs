using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using twodog.pck;

string? editorPath = null;
string? libgodotPath = null;
string? apiDir = null;
string? toolsDir = null;
string? projectPath = null;
string? exportPreset = null;
string? exportOutput = null;
string? listPackPath = null;
string? assemblyHash = null;
string? embedPackPath = null;
string? embedIntoPath = null;
string? renderingDriver = null;
string? renderingMethod = null;
string? bakeShaders = null;
string? extractGdScriptOutput = null;
var verbose = false;
var exportDebug = false;

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--editor" when i + 1 < args.Length:
            editorPath = args[++i];
            break;
        case "--libgodot" when i + 1 < args.Length:
            libgodotPath = args[++i];
            break;
        case "--api-dir" when i + 1 < args.Length:
            apiDir = args[++i];
            break;
        case "--tools-dir" when i + 1 < args.Length:
            toolsDir = args[++i];
            break;
        case "--export-pack" when i + 1 < args.Length:
            exportPreset = args[++i];
            break;
        case "--export-pack-base64" when i + 1 < args.Length:
            // MSBuild Exec goes through a shell. Keep quotes and backslashes out of the command line.
            try { exportPreset = Encoding.UTF8.GetString(Convert.FromBase64String(args[++i])); }
            catch (FormatException)
            {
                Console.Error.WriteLine("twodog.import: Invalid encoded export preset.");
                return 1;
            }
            break;
        case "--output" when i + 1 < args.Length:
            exportOutput = args[++i];
            break;
        case "--list-pack" when i + 1 < args.Length:
            listPackPath = args[++i];
            break;
        case "--assembly-hash" when i + 1 < args.Length:
            assemblyHash = args[++i];
            break;
        case "--embed-pack" when i + 1 < args.Length:
            embedPackPath = args[++i];
            break;
        case "--into" when i + 1 < args.Length:
            embedIntoPath = args[++i];
            break;
        case "--rendering-driver" when i + 1 < args.Length:
            renderingDriver = args[++i];
            break;
        case "--rendering-method" when i + 1 < args.Length:
            renderingMethod = args[++i];
            break;
        case "--bake-shaders" when i + 1 < args.Length:
            bakeShaders = args[++i];
            break;
        case "--extract-gdscript" when i + 1 < args.Length:
            extractGdScriptOutput = args[++i];
            break;
        case "--debug":
            exportDebug = true;
            break;
        case "--verbose":
            verbose = true;
            break;
        default:
            projectPath ??= args[i];
            break;
    }
}

projectPath = projectPath != null ? Path.GetFullPath(projectPath) : null;
exportOutput = exportOutput != null ? Path.GetFullPath(exportOutput) : null;
extractGdScriptOutput = extractGdScriptOutput != null ? Path.GetFullPath(extractGdScriptOutput) : null;

// Pure file-format work ("why is my pck 99 MiB?"): no engine, no project.
// The GDPC reader itself lives in GdpcPack.cs, shared with the 2dog tool.
if (listPackPath != null)
    return GdpcPack.ListToConsole(listPackPath);

if (embedPackPath != null && embedIntoPath != null)
{
    try
    {
        EmbeddedPack.Embed(embedIntoPath, embedPackPath);
        return 0;
    }
    catch (Exception ex) when (ex is InvalidOperationException or IOException)
    {
        Console.Error.WriteLine($"twodog.import: {ex.Message}");
        return 1;
    }
}

if (projectPath == null || !File.Exists(Path.Combine(projectPath, "project.godot")) ||
    (editorPath == null && libgodotPath == null) ||
    (exportPreset != null && exportOutput == null) || (exportDebug && exportPreset == null) ||
    ((renderingDriver != null || renderingMethod != null || bakeShaders != null) && exportPreset == null))
{
    Console.Error.WriteLine("Usage: twodog.import [--libgodot <libgodot-library>] [--editor <godot-binary>]");
    Console.Error.WriteLine("                     [--export-pack <preset> --output <pck-path>] <path-to-godot-project>");
    Console.Error.WriteLine();
    Console.Error.WriteLine("  --libgodot <path>  Path to an editor-variant libgodot shared library.");
    Console.Error.WriteLine("                     Runs the import in-process via libgodot_import_project.");
    Console.Error.WriteLine("  --api-dir <dir>    Directory containing GodotPlugins.dll (GODOTSHARP_DIR).");
    Console.Error.WriteLine("                     Defaults to the helper's own directory.");
    Console.Error.WriteLine("  --tools-dir <dir>  Directory containing GodotTools.dll (GODOT_TOOLS_DIR).");
    Console.Error.WriteLine("  --editor <path>    Path to a Godot editor binary; runs as a subprocess.");
    Console.Error.WriteLine("                     Takes precedence over --libgodot.");
    Console.Error.WriteLine("  --export-pack <preset>  Instead of importing, export the project's");
    Console.Error.WriteLine("                     content as a .pck using the named export preset");
    Console.Error.WriteLine("                     (from export_presets.cfg). Requires --output.");
    Console.Error.WriteLine("  --output <path>    Output .pck path for --export-pack.");
    Console.Error.WriteLine($"  --bake-shaders <list>  {ShaderBake.Usage}");
    Console.Error.WriteLine("  --debug            Export debug resources and GDExtensions (with --export-pack).");
    Console.Error.WriteLine("  --rendering-driver <driver> --rendering-method <method>");
    Console.Error.WriteLine("                     Export with a window-less rendering device, as the shader");
    Console.Error.WriteLine("                     baker needs one (with --export-pack).");
    Console.Error.WriteLine("  --list-pack <pck>  List a .pck's contents by size (no engine involved).");
    Console.Error.WriteLine("  --embed-pack <pck> --into <exe>  Embed a .pck where Godot finds it in a PE or ELF executable.");
    Console.Error.WriteLine("  --assembly-hash <hash>  Refresh cached export scenes when managed assemblies change.");
    Console.Error.WriteLine("  --verbose          Pass --verbose to the engine.");
    Console.Error.WriteLine();
    Console.Error.WriteLine("  The project path must contain a project.godot file.");
    return 1;
}

if (bakeShaders != null && exportOutput != null && exportPreset != null)
{
    try
    {
        ShaderBakes.Export(args, bakeShaders, exportOutput, projectPath, exportPreset);
        return 0;
    }
    catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or PckFormatException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"twodog.import: {ex.Message}");
        // Direct callers have no MSBuild OnError target to invalidate an older pack.
        if (exportOutput.EndsWith(".pck", StringComparison.OrdinalIgnoreCase))
        {
            try { File.Delete(exportOutput); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"twodog.import: Could not remove stale pack '{exportOutput}': {cleanup.Message}");
            }
        }
        return 1;
    }
}

// Serialize concurrent imports of the same project (parallel MSBuild nodes
// building multiple consumers of one game project).
Directory.CreateDirectory(Path.Combine(projectPath, ".godot"));
var lockPath = Path.Combine(projectPath, ".godot", "2dog.import.lock");
using var importLock = AcquireLock(lockPath, TimeSpan.FromSeconds(120));
if (importLock == null)
{
    Console.Error.WriteLine($"Timed out waiting for import lock: {lockPath}");
    return 1;
}

// Scene conversion does not track C# assembly metadata in Godot's cache key. Refresh under the same lock
// as export: concurrent hosts must never delete this cache while another export is repacking a scene.
var assemblyStamp = Path.Combine(projectPath, ".godot", "2dog.export-assemblies.hash");
if (exportPreset != null && assemblyHash != null &&
    (!File.Exists(assemblyStamp) || File.ReadAllText(assemblyStamp) != assemblyHash))
{
    var exportCache = Path.GetFullPath(Path.Combine(projectPath, ".godot", "exported"));
    if (Directory.Exists(exportCache)) Directory.Delete(exportCache, recursive: true);
}

void RecordExportAssemblyHash(int exitCode)
{
    if (exitCode == 0 && exportPreset != null && assemblyHash != null)
        File.WriteAllText(assemblyStamp, assemblyHash);
}

// An explicitly configured external editor wins: it is unambiguous user intent
// and the battle-tested path.
if (editorPath != null)
{
    if (!File.Exists(editorPath))
    {
        Console.Error.WriteLine($"Editor binary not found: {editorPath}");
        return 1;
    }

    var process = new Process
    {
        StartInfo = new ProcessStartInfo
        {
            FileName = editorPath,
            UseShellExecute = false,
        }
    };
    if (exportPreset != null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(exportOutput!)!);
        // Headless keeps a window-less rendering device when a renderer is requested, like libgodot_export_pack.
        process.StartInfo.ArgumentList.Add("--headless");
        foreach (var a in new[] { "--export-pack", exportPreset, exportOutput!, "--path", projectPath })
            process.StartInfo.ArgumentList.Add(a);
        if (exportDebug)
        {
            process.StartInfo.ArgumentList.Add("--export-debug");
            process.StartInfo.ArgumentList.Add(exportPreset);
        }
        foreach (var (option, value) in new[] { ("--rendering-driver", renderingDriver), ("--rendering-method", renderingMethod) })
        {
            if (value == null) continue;
            process.StartInfo.ArgumentList.Add(option);
            process.StartInfo.ArgumentList.Add(value);
        }
    }
    else
    {
        foreach (var a in new[] { "--headless", "--import", "--path", projectPath })
            process.StartInfo.ArgumentList.Add(a);
        if (extractGdScriptOutput != null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(extractGdScriptOutput)!);
            process.StartInfo.ArgumentList.Add("--extract-gdscript-ir");
            process.StartInfo.ArgumentList.Add(extractGdScriptOutput);
        }
    }
    if (verbose) process.StartInfo.ArgumentList.Add("--verbose");
    // 2dog's editor skips dotnet publish and copies GDExtensions beside the pck only for marked host exports;
    // libgodot_export_pack adds the same marker in-process.
    if (exportPreset != null)
    {
        process.StartInfo.ArgumentList.Add("++");
        process.StartInfo.ArgumentList.Add("--2dog-host-pack");
    }

    process.Start();
    process.WaitForExit();
    RecordExportAssemblyHash(process.ExitCode);
    return process.ExitCode;
}

// In-process mode: load the editor-variant libgodot and run the full
// `--headless --import` lifecycle via libgodot_import_project.
if (!File.Exists(libgodotPath))
{
    Console.Error.WriteLine($"libgodot library not found: {libgodotPath}");
    return 1;
}

apiDir = Path.GetFullPath(apiDir ?? AppContext.BaseDirectory);
if (!File.Exists(Path.Combine(apiDir, "GodotPlugins.dll")))
{
    Console.Error.WriteLine($"GodotPlugins.dll not found in API directory: {apiDir}");
    return 1;
}

// GodotTools is mandatory for editor-mode C# initialization; the engine
// hard-aborts (CRASH_COND) if it fails to load, so validate up front.
toolsDir = toolsDir != null ? Path.GetFullPath(toolsDir) : null;
if (toolsDir == null || !File.Exists(Path.Combine(toolsDir, "GodotTools.dll")))
{
    Console.Error.WriteLine($"GodotTools.dll not found in tools directory: {toolsDir ?? "<unset>"}");
    Console.Error.WriteLine("Pass --tools-dir pointing at the GodotSharp/Tools assemblies.");
    return 1;
}

SetEnv("GODOTSHARP_DIR", apiDir);
SetEnv("GODOT_TOOLS_DIR", toolsDir);

var lib = NativeLibrary.Load(Path.GetFullPath(libgodotPath!));
var exportName = exportPreset != null ? "libgodot_export_pack" : "libgodot_import_project";
if (!NativeLibrary.TryGetExport(lib, exportName, out var export))
{
    Console.Error.WriteLine($"{exportName} export not found in {libgodotPath} - is this libgodot too old?");
    return 1;
}

int rc;
unsafe
{
    var projectUtf8 = Encoding.UTF8.GetBytes(projectPath + "\0");
    var verboseUtf8 = "--verbose\0"u8.ToArray();
    fixed (byte* pProject = projectUtf8)
    fixed (byte* pVerbose = verboseUtf8)
    {
        var extra = stackalloc byte*[1] { pVerbose };
        if (exportPreset != null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(exportOutput!)!);
            var exportPack = (delegate* unmanaged[Cdecl]<byte*, byte*, byte*, int, byte**, int>)export;
            var presetUtf8 = Encoding.UTF8.GetBytes(exportPreset + "\0");
            var outputUtf8 = Encoding.UTF8.GetBytes(exportOutput + "\0");
            var debugUtf8 = "--export-debug\0"u8.ToArray();
            var driverOptionUtf8 = "--rendering-driver\0"u8.ToArray();
            var methodOptionUtf8 = "--rendering-method\0"u8.ToArray();
            var driverUtf8 = Encoding.UTF8.GetBytes(renderingDriver + "\0");
            var methodUtf8 = Encoding.UTF8.GetBytes(renderingMethod + "\0");
            fixed (byte* pPreset = presetUtf8)
            fixed (byte* pOutput = outputUtf8)
            fixed (byte* pDebug = debugUtf8)
            fixed (byte* pDriverOption = driverOptionUtf8)
            fixed (byte* pMethodOption = methodOptionUtf8)
            fixed (byte* pDriver = driverUtf8)
            fixed (byte* pMethod = methodUtf8)
            {
                // Keep the native helper ABI: --export-pack chooses pack-only output;
                // --export-debug adds debug features without switching to a full export.
                var exportExtra = stackalloc byte*[7];
                var count = 0;
                if (verbose) exportExtra[count++] = pVerbose;
                if (exportDebug)
                {
                    exportExtra[count++] = pDebug;
                    exportExtra[count++] = pPreset;
                }
                // A rendering driver makes the headless libgodot_export_pack keep a window-less rendering device for the baker.
                if (renderingDriver != null)
                {
                    exportExtra[count++] = pDriverOption;
                    exportExtra[count++] = pDriver;
                }
                if (renderingMethod != null)
                {
                    exportExtra[count++] = pMethodOption;
                    exportExtra[count++] = pMethod;
                }
                byte* project = pProject, preset = pPreset, output = pOutput;
                byte** extraArgs = count == 0 ? null : exportExtra;
                if ((renderingDriver != null || renderingMethod != null) && OperatingSystem.IsWindows())
                {
                    // A renderer opens a window, whose drag-and-drop registration needs a single-threaded apartment.
                    // Godot makes the thread running its setup the main thread; give it the editor's 8 MiB stack and more.
                    var exportRc = 0;
                    var thread = new Thread(() => exportRc = exportPack(project, preset, output, count, extraArgs), 16 * 1024 * 1024);
                    thread.SetApartmentState(ApartmentState.STA);
                    thread.Start();
                    thread.Join();
                    rc = exportRc;
                }
                else
                    rc = exportPack(project, preset, output, count, extraArgs);
            }
        }
        else
        {
            var import = (delegate* unmanaged[Cdecl]<byte*, int, byte**, int>)export;
            if (extractGdScriptOutput != null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(extractGdScriptOutput)!);
                var extractOptUtf8 = "--extract-gdscript-ir\0"u8.ToArray();
                var extractOutUtf8 = Encoding.UTF8.GetBytes(extractGdScriptOutput + "\0");
                fixed (byte* pExtractOpt = extractOptUtf8)
                fixed (byte* pExtractOut = extractOutUtf8)
                {
                    var importExtra = stackalloc byte*[3];
                    var count = 0;
                    if (verbose) importExtra[count++] = pVerbose;
                    importExtra[count++] = pExtractOpt;
                    importExtra[count++] = pExtractOut;
                    rc = import(pProject, count, importExtra);
                }
            }
            else
            {
                rc = import(pProject, verbose ? 1 : 0, verbose ? extra : null);
            }
        }
    }
}

if (rc == -1)
    Console.Error.WriteLine($"{libgodotPath} is not an editor build of libgodot; {(exportPreset != null ? "export" : "import")} requires the editor variant.");

RecordExportAssemblyHash(rc);

// After a windowed engine, libgodot's static destructors crash under the loader lock at process exit on Windows;
// unload it first, as twodog.Engine does.
if ((renderingDriver != null || renderingMethod != null) && OperatingSystem.IsWindows())
    NativeLibrary.Free(lib);

// Engine cleanup can leave non-background threads; exit hard so the helper
// process reliably terminates.
importLock.Dispose();
Environment.Exit(rc);
return rc;

// .NET's Environment.SetEnvironmentVariable does not propagate to native
// getenv() on Linux/.NET 8+, and Godot's native code reads these variables.
static void SetEnv(string name, string value)
{
    Environment.SetEnvironmentVariable(name, value);
    if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) || RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        setenv(name, value, 1);
}

static FileStream? AcquireLock(string path, TimeSpan timeout)
{
    var deadline = DateTime.UtcNow + timeout;
    while (DateTime.UtcNow < deadline)
    {
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            Thread.Sleep(500);
        }
    }

    return null;
}

[DllImport("libc", SetLastError = true)]
static extern int setenv(string name, string value, int overwrite);
