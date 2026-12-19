using System.Text.RegularExpressions;

namespace twodog.GdScript.Compiler;

/// <summary>
/// Lightweight declaration parser for M1 contracts mode (zero engine boot, zero fork dependency).
/// </summary>
public static partial class GdContractParser
{
    public sealed record ContractScript(
        string ResPath,
        string ClassName,
        string BaseType,
        List<ContractProperty> Properties,
        List<ContractSignal> Signals,
        List<ContractMethod> Methods);

    public sealed record ContractProperty(string GdName, string CsName, string TypeName, bool Exported);
    public sealed record ContractSignal(string GdName, string CsName, List<(string Name, string TypeName)> Args);
    public sealed record ContractMethod(string GdName, string CsName, string ReturnType, List<(string Name, string TypeName, bool Optional)> Params, bool IsStatic);

    [GeneratedRegex(@"^\s*class_name\s+([A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex ClassNameRx();

    [GeneratedRegex(@"^\s*extends\s+([A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex ExtendsRx();

    [GeneratedRegex(@"^\s*signal\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?:\(([^)]*)\))?")]
    private static partial Regex SignalRx();

    [GeneratedRegex(@"^\s*(?:@export(?:_[a-z_]+)?(?:\([^)]*\))?\s+)?(?:@onready\s+)?var\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?::\s*([A-Za-z_][A-Za-z0-9_\[\]]*))?")]
    private static partial Regex VarRx();

    [GeneratedRegex(@"^\s*(static\s+)?func\s+([A-Za-z_][A-Za-z0-9_]*)\s*\(([^)]*)\)\s*(?:->\s*([A-Za-z_][A-Za-z0-9_\[\]]*))?\s*:")]
    private static partial Regex FuncRx();

    public static List<ContractScript> ParseProject(string projectDir)
    {
        var results = new List<ContractScript>();
        var files = CollectGdFiles(projectDir);
        files.Sort(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var rel = Path.GetRelativePath(projectDir, file).Replace('\\', '/');
            results.Add(ParseFile("res://" + rel, File.ReadAllText(file)));
        }
        return results;
    }

    public static List<string> CollectGdFiles(string projectDir)
    {
        var result = new List<string>();
        Walk(projectDir, result);
        return result;

        static void Walk(string dir, List<string> acc)
        {
            if (File.Exists(Path.Combine(dir, ".gdignore")))
                return;
            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                var name = Path.GetFileName(sub);
                if (name is ".godot" or ".git" or "bin" or "obj" || name.StartsWith('.'))
                    continue;
                Walk(sub, acc);
            }
            foreach (var file in Directory.EnumerateFiles(dir, "*.gd"))
                acc.Add(file);
        }
    }

    public static ContractScript ParseFile(string resPath, string source)
    {
        string? className = null;
        string baseType = "RefCounted";
        var props = new List<ContractProperty>();
        var signals = new List<ContractSignal>();
        var methods = new List<ContractMethod>();
        var lines = source.Split('\n');

        foreach (var raw in lines)
        {
            var line = raw.TrimEnd('\r');
            // Top-level declarations only (no leading indentation).
            if (line.Length == 0 || char.IsWhiteSpace(line[0]) || line.TrimStart().StartsWith('#'))
                continue;

            var cm = ClassNameRx().Match(line);
            if (cm.Success) { className = cm.Groups[1].Value; continue; }

            var em = ExtendsRx().Match(line);
            if (em.Success) { baseType = em.Groups[1].Value; continue; }

            var sm = SignalRx().Match(line);
            if (sm.Success)
            {
                var sigName = sm.Groups[1].Value;
                var args = ParseArgs(sm.Groups[2].Value).Select(a => (a.Name, a.TypeName)).ToList();
                signals.Add(new ContractSignal(sigName, ToPascalCase(sigName), args));
                continue;
            }

            var vm = VarRx().Match(line);
            if (vm.Success)
            {
                var vname = vm.Groups[1].Value;
                if (!vname.StartsWith('_'))
                {
                    var exported = line.TrimStart().StartsWith("@export", StringComparison.Ordinal);
                    var gtype = vm.Groups[2].Success && !string.IsNullOrWhiteSpace(vm.Groups[2].Value)
                        ? vm.Groups[2].Value
                        : InferLiteralType(line);
                    props.Add(new ContractProperty(vname, ToPascalCase(vname), MapGdTypeNameToCs(gtype), exported));
                }
                continue;
            }

            var fm = FuncRx().Match(line);
            if (fm.Success)
            {
                var isStatic = fm.Groups[1].Success;
                var fname = fm.Groups[2].Value;
                if (fname.StartsWith('_')) continue;
                var prms = ParseArgs(fm.Groups[3].Value);
                var ret = fm.Groups[4].Success && !string.IsNullOrWhiteSpace(fm.Groups[4].Value)
                    ? MapGdTypeNameToCs(fm.Groups[4].Value, isReturn: true)
                    : "global::Godot.Variant";
                methods.Add(new ContractMethod(fname, ToPascalCase(fname), ret, prms, isStatic));
            }
        }

        className ??= ToPascalCase(Path.GetFileNameWithoutExtension(resPath));
        return new ContractScript(resPath, className, baseType, props, signals, methods);
    }

    private static string InferLiteralType(string line)
    {
        var eq = line.IndexOf(":=", StringComparison.Ordinal);
        if (eq < 0) return "";
        var rhs = line[(eq + 2)..].Trim();
        if (rhs.StartsWith('"') || rhs.StartsWith('\'')) return "String";
        if (rhs is "true" or "false") return "bool";
        if (rhs.StartsWith("Vector2(", StringComparison.Ordinal) || rhs.StartsWith("Vector2.", StringComparison.Ordinal)) return "Vector2";
        if (rhs.StartsWith("Vector3(", StringComparison.Ordinal) || rhs.StartsWith("Vector3.", StringComparison.Ordinal)) return "Vector3";
        if (long.TryParse(rhs, out _)) return "int";
        if (double.TryParse(rhs, System.Globalization.CultureInfo.InvariantCulture, out _)) return "float";
        return "";
    }

    private static List<(string Name, string TypeName, bool Optional)> ParseArgs(string raw)
    {
        var list = new List<(string, string, bool)>();
        if (string.IsNullOrWhiteSpace(raw)) return list;
        foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = part.Trim();
            bool optional = trimmed.Contains('=');
            var noDefault = optional ? trimmed[..trimmed.IndexOf('=')].Trim() : trimmed;
            var colon = noDefault.IndexOf(':');
            if (colon >= 0)
            {
                var name = noDefault[..colon].Trim();
                var t = noDefault[(colon + 1)..].Trim();
                list.Add((name, MapGdTypeNameToCs(t), optional));
            }
            else
            {
                list.Add((noDefault, "global::Godot.Variant", optional));
            }
        }
        return list;
    }

    public static string MapGdTypeNameToCs(string gdType, bool isReturn = false) => gdType switch
    {
        "void" => isReturn ? "void" : "global::Godot.Variant",
        "bool" => "bool",
        "int" => "long",
        "float" => "double",
        "String" => "string",
        "StringName" => "global::Godot.StringName",
        "NodePath" => "global::Godot.NodePath",
        "Vector2" => "global::Godot.Vector2",
        "Vector2i" => "global::Godot.Vector2I",
        "Vector3" => "global::Godot.Vector3",
        "Vector3i" => "global::Godot.Vector3I",
        "Color" => "global::Godot.Color",
        "Array" => "global::Godot.Collections.Array",
        "Dictionary" => "global::Godot.Collections.Dictionary",
        "Callable" => "global::Godot.Callable",
        "Signal" => "global::Godot.Signal",
        "Object" => "global::Godot.GodotObject",
        "Node" or "Node2D" or "Node3D" or "Control" or "Resource" or "RefCounted" => $"global::Godot.{gdType}",
        _ => "global::Godot.Variant",
    };

    public static string ToPascalCase(string name)
    {
        if (string.IsNullOrEmpty(name)) return "Script";
        var parts = name.Split('_', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return name;
        return string.Concat(parts.Select(p => char.ToUpperInvariant(p[0]) + (p.Length > 1 ? p[1..] : "")));
    }
}
