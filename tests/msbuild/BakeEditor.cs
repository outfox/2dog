using System.IO.Compression;
using System.Text;

// Stand in for Godot's archive and final pack exports, including the editor's merge marker.
string? Env(string name) => Environment.GetEnvironmentVariable(name);
var project = args[Array.IndexOf(args, "--path") + 1];
if (args.Contains("--import"))
{
    File.AppendAllText("imports.txt", "import\n");
    File.WriteAllText(Path.Combine(project, "texture.png.import"), "settings");
    File.WriteAllText(Path.Combine(project, "script.gd.uid"), "uid");
    return 0;
}
var output = args[Array.IndexOf(args, "--export-pack") + 2];
var method = Env("TWODOG_SHADER_BAKE_METHOD");
var driver = Env("TWODOG_SHADER_BAKE_DRIVER");
var failure = Env("BAKE_FAILURE");
File.Delete(Path.Combine(project, ".git/checkpoint.index"));
File.AppendAllText("calls.txt", (method == null ? "pack" : $"{method}:{driver}") + "\n");
if (method != null)
{
    if (failure == "fail") return 1;
    if (failure == "compile") Console.Error.WriteLine("ERROR: Failed to compile code to native for SPIR-V.");
    if (failure == "skip") File.WriteAllText(output + ".skip", "preset disabled");
    if (failure == "wrong") driver = "vulkan";
    using var archive = ZipFile.Open(output, ZipArchiveMode.Create);
    var family = method == "mobile" ? "SceneForwardMobileShaderRD" : "SceneForwardClusteredShaderRD";
    foreach (var name in new[] { $"{family}/scene", "Custom/cloud" })
    {
        using var stream = archive.CreateEntry($".godot/shader_cache/{name}.{driver}.cache").Open();
        stream.Write("shader"u8);
    }
    return 0;
}

var directory = Env("TWODOG_SHADER_BAKE_DIR")!;
var entries = new SortedSet<string>(StringComparer.Ordinal);
foreach (var file in Directory.GetFiles(directory, "*.zip"))
{
    using var archive = ZipFile.OpenRead(file);
    foreach (var entry in archive.Entries)
        if (failure != "drop" || !entry.FullName.EndsWith("cloud.webgpu.cache")) entries.Add(entry.FullName);
}
File.WriteAllText(Path.Combine(directory, "packed"), entries.Count.ToString());
using var writer = new BinaryWriter(File.Create(output));
writer.Write("GDPC"u8);
writer.Write(2u);
writer.Write(new byte[88]);
writer.Write(entries.Count);
foreach (var path in entries)
{
    var bytes = Encoding.UTF8.GetBytes(path);
    writer.Write(bytes.Length);
    writer.Write(bytes);
    writer.Write(0UL);
    writer.Write(6UL);
    writer.Write(new byte[20]);
}
return 0;
