using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace twodog.GdScript.Compiler;

/// <summary>
/// Lightweight declaration parser for M1 contracts mode (zero engine boot, zero fork dependency).
/// Parses top-level class_name, extends, enums, constants, signals, properties, and methods.
/// </summary>
public static partial class GdContractParser
{
    public sealed record ContractScript(
        string ResPath,
        string ClassName,
        string BaseType,
        List<ContractProperty> Properties,
        List<ContractSignal> Signals,
        List<ContractMethod> Methods,
        List<ContractConst>? Constants = null,
        List<ContractEnum>? Enums = null,
        string? Doc = null);

    public sealed record ContractProperty(string GdName, string CsName, string TypeName, bool Exported, int Line = 1, string? Doc = null);
    public sealed record ContractSignal(string GdName, string CsName, List<(string Name, string TypeName)> Args, int Line = 1, string? Doc = null);
    public sealed record ContractMethod(string GdName, string CsName, string ReturnType, List<(string Name, string TypeName, bool Optional)> Params, bool IsStatic, int Line = 1, string? Doc = null, bool Coroutine = false)
    {
        public string ApiReturnType => !Coroutine ? ReturnType : ReturnType == "void"
            ? "global::System.Threading.Tasks.ValueTask"
            : $"global::System.Threading.Tasks.ValueTask<{ReturnType}>";
    }
    public sealed record ContractConst(string GdName, string CsName, string TypeName, string CsLiteral, int Line = 1, string? Doc = null);
    public sealed record ContractEnum(string GdName, string CsName, List<(string GdName, string CsName, long Value)> Values, int Line = 1, string? Doc = null);

    [GeneratedRegex(@"^\s*class_name\s+([A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex ClassNameRx();

    [GeneratedRegex(@"\bextends\s+([A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex ExtendsRx();

    [GeneratedRegex(@"^\s*signal\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?:\((.*)\))?")]
    private static partial Regex SignalRx();

    [GeneratedRegex(@"^\s*(?:@export(?:_[a-z_]+)?(?:\([^)]*\))?\s+)*(?:@onready\s+)?var\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?::\s*([A-Za-z_][A-Za-z0-9_,\s\[\]]*))?")]
    private static partial Regex VarRx();

    [GeneratedRegex(@"^\s*(static\s+)?func\s+([A-Za-z_][A-Za-z0-9_]*)\s*\((.*)\)\s*(?:->\s*([A-Za-z_][A-Za-z0-9_,\s\[\]]*))?\s*:")]
    private static partial Regex FuncRx();

    [GeneratedRegex(@"^\s*const\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?::\s*([A-Za-z_][A-Za-z0-9_\[\]]*))?\s*:?=\s*(.+)$")]
    private static partial Regex ConstRx();

    [GeneratedRegex(@"^\s*enum\s*(?:([A-Za-z_][A-Za-z0-9_]*)\s*)?\{(.*)$")]
    private static partial Regex EnumRx();

    public static List<ContractScript> ParseProject(string projectDir, bool includeAddons = false)
    {
        var results = new List<ContractScript>();
        var files = CollectGdFiles(projectDir, includeAddons);
        files.Sort(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var rel = Path.GetRelativePath(projectDir, file).Replace('\\', '/');
            results.Add(ParseFile("res://" + rel, File.ReadAllText(file)));
        }
        return results;
    }

    public static List<string> CollectGdFiles(string projectDir, bool includeAddons = false)
    {
        var result = new List<string>();
        Walk(projectDir, projectDir, includeAddons, result);
        return result;

        static void Walk(string rootDir, string dir, bool includeAddons, List<string> acc)
        {
            if (File.Exists(Path.Combine(dir, ".gdignore")))
                return;
            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                var name = Path.GetFileName(sub);
                if (name is ".godot" or ".git" or "bin" or "obj" || name.StartsWith('.'))
                    continue;
                if (!includeAddons && dir == rootDir && name.Equals("addons", StringComparison.OrdinalIgnoreCase))
                    continue;
                Walk(rootDir, sub, includeAddons, acc);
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
        var consts = new List<ContractConst>();
        var enums = new List<ContractEnum>();
        var enumNames = new HashSet<string>(StringComparer.Ordinal);
        var pendingDocs = new List<string>();
        string? classDoc = null;
        var lines = source.Split('\n');
        // A multiline string can contain complete, unindented GDScript declarations.
        string? delimiter = null;
        for (int n = 0; n < lines.Length; n++)
        {
            var text = lines[n];
            if (delimiter != null) lines[n] = "";
            for (int i = 0; i < text.Length; i++)
            {
                if (delimiter != null)
                {
                    if (text[i] == '\\') i++;
                    else if (text.AsSpan(i).StartsWith(delimiter, StringComparison.Ordinal))
                    {
                        i += delimiter.Length - 1;
                        delimiter = null;
                    }
                }
                else if (text[i] == '#') break;
                else if (text[i] is '"' or '\'')
                {
                    var triple = new string(text[i], 3);
                    delimiter = text.AsSpan(i).StartsWith(triple, StringComparison.Ordinal) ? triple : text[i].ToString();
                    i += delimiter.Length - 1;
                }
            }
        }

        string? TakeDoc()
        {
            if (pendingDocs.Count == 0) return null;
            var text = string.Join(" ", pendingDocs);
            pendingDocs.Clear();
            return text;
        }

        for (int idx = 0; idx < lines.Length; idx++)
        {
            int lineNo = idx + 1;
            var raw = lines[idx].TrimEnd('\r');
            // Top-level declarations only (no leading indentation).
            if (raw.Length == 0)
            {
                pendingDocs.Clear();
                continue;
            }
            if (char.IsWhiteSpace(raw[0]))
                continue;

            if (raw.StartsWith("##", StringComparison.Ordinal))
            {
                var docLine = raw[2..].Trim();
                if (docLine.Length > 0) pendingDocs.Add(docLine);
                continue;
            }

            var line = StripLineComment(raw).TrimEnd();
            if (line.StartsWith("func ") || line.StartsWith("static func ") || line.StartsWith("signal "))
            {
                while (idx + 1 < lines.Length && HasOpenParameters(line))
                    line += " " + StripLineComment(lines[++idx]).Trim();
            }
            if (line.Length == 0)
                continue;

            var cm = ClassNameRx().Match(line);
            if (cm.Success)
            {
                className = cm.Groups[1].Value;
                classDoc ??= TakeDoc();
                var emInline = ExtendsRx().Match(line);
                if (emInline.Success) baseType = emInline.Groups[1].Value;
                continue;
            }

            if (line.StartsWith("extends ", StringComparison.Ordinal))
            {
                var em = ExtendsRx().Match(line);
                if (em.Success) baseType = em.Groups[1].Value;
                classDoc ??= TakeDoc();
                continue;
            }

            var en = EnumRx().Match(line);
            if (en.Success)
            {
                var doc = TakeDoc();
                var enumGdName = en.Groups[1].Success ? en.Groups[1].Value : "";
                var bodyBuilder = new StringBuilder();
                var rest = en.Groups[2].Value;
                int closeIdx = rest.IndexOf('}');
                if (closeIdx >= 0)
                {
                    bodyBuilder.Append(rest[..closeIdx]);
                }
                else
                {
                    bodyBuilder.Append(rest).Append('\n');
                    while (idx + 1 < lines.Length)
                    {
                        idx++;
                        var nextLine = StripLineComment(lines[idx].TrimEnd('\r'));
                        int c = nextLine.IndexOf('}');
                        if (c >= 0)
                        {
                            bodyBuilder.Append(nextLine[..c]);
                            break;
                        }
                        bodyBuilder.Append(nextLine).Append('\n');
                    }
                }
                var entries = ParseEnumBody(bodyBuilder.ToString(), resPath, lineNo);
                if (string.IsNullOrEmpty(enumGdName))
                {
                    foreach (var entry in entries)
                        consts.Add(new ContractConst(entry.GdName, entry.CsName, "long", $"{entry.Value}L", lineNo, doc));
                }
                else
                {
                    enumNames.Add(enumGdName);
                    enums.Add(new ContractEnum(enumGdName, ToPascalCase(enumGdName), entries, lineNo, doc));
                }
                continue;
            }

            var csm = ConstRx().Match(line);
            if (csm.Success)
            {
                var doc = TakeDoc();
                var cname = csm.Groups[1].Value;
                if (!cname.StartsWith('_'))
                {
                    var explicitType = csm.Groups[2].Success ? csm.Groups[2].Value.Trim() : "";
                    var rhs = csm.Groups[3].Value.Trim();
                    if (TryParseConstLiteral(explicitType, rhs, out var csType, out var csLit))
                        consts.Add(new ContractConst(cname, ToPascalCase(cname), csType, csLit, lineNo, doc));
                }
                continue;
            }

            var sm = SignalRx().Match(line);
            if (sm.Success)
            {
                var doc = TakeDoc();
                var sigName = sm.Groups[1].Value;
                var args = ParseArgs(sm.Groups[2].Value, enumNames).Select(a => (a.Name, a.TypeName)).ToList();
                signals.Add(new ContractSignal(sigName, ToPascalCase(sigName), args, lineNo, doc));
                continue;
            }

            var vm = VarRx().Match(line);
            if (vm.Success)
            {
                var doc = TakeDoc();
                var vname = vm.Groups[1].Value;
                if (!vname.StartsWith('_'))
                {
                    var exported = line.StartsWith("@export", StringComparison.Ordinal);
                    var gtype = vm.Groups[2].Success && !string.IsNullOrWhiteSpace(vm.Groups[2].Value)
                        ? vm.Groups[2].Value.Trim()
                        : InferLiteralType(line);
                    props.Add(new ContractProperty(vname, ToPascalCase(vname), MapGdTypeNameToCs(gtype, enumNames: enumNames), exported, lineNo, doc));
                }
                continue;
            }

            var colon = IndexOfTopLevel(line, ':');
            var fm = FuncRx().Match(colon < 0 ? line : line[..(colon + 1)]);
            if (fm.Success)
            {
                var doc = TakeDoc();
                var isStatic = fm.Groups[1].Success;
                var fname = fm.Groups[2].Value;
                if (fname.StartsWith('_')) continue;
                var prms = ParseArgs(fm.Groups[3].Value, enumNames);
                var ret = fm.Groups[4].Success && !string.IsNullOrWhiteSpace(fm.Groups[4].Value)
                    ? MapGdTypeNameToCs(fm.Groups[4].Value.Trim(), isReturn: true, enumNames: enumNames)
                    : "global::Godot.Variant";
                methods.Add(new ContractMethod(fname, ToPascalCase(fname), ret, prms, isStatic, lineNo, doc,
                    HasAwait(line[(colon + 1)..], lines, idx)));
                continue;
            }

            // Unrecognized top-level line (e.g., @tool, @icon): don't leak prior doc onto later members unless annotation.
            if (!line.StartsWith('@'))
                pendingDocs.Clear();
        }

        if (className == null)
        {
            var stem = Regex.Replace(Path.GetFileNameWithoutExtension(resPath), @"[^a-zA-Z0-9_]", "_");
            className = ToPascalCase(stem);
            if (className.Length == 0 || char.IsDigit(className[0])) className = "Script" + className;
        }
        return new ContractScript(resPath, className, baseType, props, signals, methods, consts, enums, classDoc);
    }

    private static bool HasAwait(string line, string[] lines, int index)
    {
        string? quote = null;
        while (true)
        {
            for (int i = 0; i < line.Length; i++)
            {
                if (quote != null)
                {
                    if (line[i] == '\\') i++;
                    else if (line.AsSpan(i).StartsWith(quote, StringComparison.Ordinal))
                    {
                        i += quote.Length - 1;
                        quote = null;
                    }
                    continue;
                }
                if (line[i] == '#') break;
                if (line[i] is '"' or '\'')
                {
                    var triple = new string(line[i], 3);
                    quote = line.AsSpan(i).StartsWith(triple, StringComparison.Ordinal) ? triple : line[i].ToString();
                    i += quote.Length - 1;
                    continue;
                }
                if (!char.IsLetterOrDigit(line[i]) && line[i] != '_') continue;
                int start = i;
                while (i + 1 < line.Length && (char.IsLetterOrDigit(line[i + 1]) || line[i + 1] == '_')) i++;
                if (line.AsSpan(start, i - start + 1).SequenceEqual("await")) return true;
            }
            if (++index >= lines.Length) return false;
            line = lines[index];
            if (quote == null && line.Length > 0 && !char.IsWhiteSpace(line[0]) && line[0] != '#') return false;
        }
    }

    public static string StripLineComment(string line)
    {
        bool inDouble = false, inSingle = false, escaped = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (escaped) { escaped = false; continue; }
            if ((inDouble || inSingle) && c == '\\') { escaped = true; continue; }
            if (!inSingle && c == '"') { inDouble = !inDouble; continue; }
            if (!inDouble && c == '\'') { inSingle = !inSingle; continue; }
            if (!inDouble && !inSingle && c == '#')
                return line[..i];
        }
        return line;
    }

    private static List<(string GdName, string CsName, long Value)> ParseEnumBody(string body, string path, int line)
    {
        var list = new List<(string, string, long)>();
        long nextVal = 0;
        var values = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var rawPart in SplitTopLevel(body, ','))
        {
            var part = rawPart.Trim();
            if (part.Length == 0) continue;
            var eq = part.IndexOf('=');
            string name;
            long val;
            if (eq >= 0)
            {
                name = part[..eq].Trim();
                if (!TryInteger(part[(eq + 1)..], values, out val))
                    throw new InvalidDataException($"{path}({line},1): error TDGD004: Unsupported enum expression '{part}'.");
            }
            else
            {
                name = part;
                val = nextVal;
            }
            if (name.Length > 0 && (char.IsLetter(name[0]) || name[0] == '_'))
            {
                values[name] = val;
                list.Add((name, ToPascalCase(name), val));
                nextVal = val + 1;
            }
        }
        return list;
    }

    private static bool HasOpenParameters(string line)
    {
        var open = line.IndexOf('(');
        return open >= 0 && IndexOfTopLevel(line[(open + 1)..], ')') < 0;
    }

    private static bool TryInteger(string expression, Dictionary<string, long> values, out long value)
    {
        var text = expression.Trim();
        if (values.TryGetValue(text, out value)) return true;
        // Split at the rightmost operator of the lowest precedence (left associativity).
        foreach (var level in new[] { "|", "^", "&", "<>", "+-", "*" })
        {
            int depth = 0;
            for (int i = text.Length - 1; i > 0; i--)
            {
                if (text[i] == ')') depth++;
                if (text[i] == '(') depth--;
                if (depth != 0 || !level.Contains(text[i])) continue;
                if (text[i] is '+' or '-')
                {
                    var left = text.AsSpan(0, i).TrimEnd();
                    if (left.IsEmpty || "|^&<>+-*".Contains(left[^1])) continue;
                }
                var op = text[i].ToString();
                if (level == "<>")
                {
                    if (i == 1 || text[i - 1] != text[i]) return false;
                    op += text[--i];
                }
                if (!TryInteger(text[..i], values, out var a) ||
                    !TryInteger(text[(i + op.Length)..], values, out var b)) return false;
                value = op switch
                {
                    "|" => a | b, "^" => a ^ b, "&" => a & b,
                    "<<" => a << (int)b, ">>" => a >> (int)b,
                    "+" => a + b, "-" => a - b, _ => a * b,
                };
                return true;
            }
        }
        if (text.StartsWith('(') && text.EndsWith(')')) return TryInteger(text[1..^1], values, out value);
        text = text.Replace("_", "");
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return long.TryParse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        if (text.StartsWith("0b", StringComparison.OrdinalIgnoreCase))
            return long.TryParse(text[2..], NumberStyles.BinaryNumber, CultureInfo.InvariantCulture, out value);
        return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryParseConstLiteral(string explicitType, string rhs, out string csType, out string csLit)
    {
        csType = "";
        csLit = "";
        if (rhs is "true" or "false")
        {
            csType = "bool";
            csLit = rhs;
            return true;
        }
        if ((rhs.StartsWith('"') && rhs.EndsWith('"') && rhs.Length >= 2) ||
            (rhs.StartsWith('\'') && rhs.EndsWith('\'') && rhs.Length >= 2))
        {
            var inner = rhs[1..^1];
            if (inner.Contains(rhs[0]) && !inner.Contains('\\')) return false;
            try { inner = Regex.Unescape(inner); }
            catch (ArgumentException) { return false; }
            csType = "string";
            csLit = System.Text.Json.JsonSerializer.Serialize(inner);
            return true;
        }
        var cleanNum = rhs.Replace("_", "");
        if (explicitType == "int" || (!cleanNum.Contains('.') && !cleanNum.Contains('e') && !cleanNum.Contains('E')))
        {
            if (cleanNum.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                long.TryParse(cleanNum[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hexVal))
            {
                csType = "long";
                csLit = $"{hexVal}L";
                return true;
            }
            if (long.TryParse(cleanNum, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intVal))
            {
                csType = "long";
                csLit = $"{intVal}L";
                return true;
            }
        }
        if (double.TryParse(cleanNum, NumberStyles.Float, CultureInfo.InvariantCulture, out var dblVal))
        {
            csType = "double";
            csLit = dblVal.ToString("R", CultureInfo.InvariantCulture) + "d";
            return true;
        }
        return false;
    }

    private static string InferLiteralType(string line)
    {
        var eq = line.IndexOf(":=", StringComparison.Ordinal);
        if (eq < 0) return "";
        var rhs = line[(eq + 2)..].Trim();
        if (rhs.StartsWith("&\"", StringComparison.Ordinal) || rhs.StartsWith("&'", StringComparison.Ordinal)) return "StringName";
        if (rhs.StartsWith("^\"", StringComparison.Ordinal) || rhs.StartsWith("^'", StringComparison.Ordinal)) return "NodePath";
        if (rhs.StartsWith('"') || rhs.StartsWith('\'')) return "String";
        if (rhs is "true" or "false") return "bool";
        if (rhs.StartsWith("Vector2(", StringComparison.Ordinal) || rhs.StartsWith("Vector2.", StringComparison.Ordinal)) return "Vector2";
        if (rhs.StartsWith("Vector2i(", StringComparison.Ordinal) || rhs.StartsWith("Vector2i.", StringComparison.Ordinal)) return "Vector2i";
        if (rhs.StartsWith("Vector3(", StringComparison.Ordinal) || rhs.StartsWith("Vector3.", StringComparison.Ordinal)) return "Vector3";
        if (rhs.StartsWith("Vector3i(", StringComparison.Ordinal) || rhs.StartsWith("Vector3i.", StringComparison.Ordinal)) return "Vector3i";
        if (rhs.StartsWith("Color(", StringComparison.Ordinal) || rhs.StartsWith("Color.", StringComparison.Ordinal)) return "Color";
        if (rhs.StartsWith('[')) return "Array";
        if (rhs.StartsWith('{')) return "Dictionary";
        var clean = rhs.Replace("_", "");
        if (long.TryParse(clean, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) return "int";
        if (double.TryParse(clean, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) return "float";
        return "";
    }

    private static List<(string Name, string TypeName, bool Optional)> ParseArgs(string raw, HashSet<string>? enumNames = null)
    {
        var list = new List<(string, string, bool)>();
        if (string.IsNullOrWhiteSpace(raw)) return list;
        foreach (var part in SplitTopLevel(raw, ','))
        {
            var trimmed = part.Trim();
            if (trimmed.Length == 0) continue;
            // Variadic "...args: Array"
            if (trimmed.StartsWith("...", StringComparison.Ordinal))
                continue;

            int eq = IndexOfTopLevel(trimmed, '=');
            bool optional = eq >= 0;
            var noDefault = optional ? trimmed[..eq].Trim() : trimmed;
            int colon = IndexOfTopLevel(noDefault, ':');
            if (colon >= 0)
            {
                var name = noDefault[..colon].Trim();
                var t = noDefault[(colon + 1)..].Trim();
                list.Add((name, MapGdTypeNameToCs(t, enumNames: enumNames), optional));
            }
            else
            {
                list.Add((noDefault, "global::Godot.Variant", optional));
            }
        }
        return list;
    }

    private static List<string> SplitTopLevel(string input, char sep)
    {
        var parts = new List<string>();
        int depth = 0, start = 0;
        bool inDouble = false, inSingle = false, escaped = false;
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (escaped) { escaped = false; continue; }
            if ((inDouble || inSingle) && c == '\\') { escaped = true; continue; }
            if (!inSingle && c == '"') { inDouble = !inDouble; continue; }
            if (!inDouble && c == '\'') { inSingle = !inSingle; continue; }
            if (inDouble || inSingle) continue;
            if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}') depth--;
            else if (c == sep && depth == 0)
            {
                parts.Add(input[start..i]);
                start = i + 1;
            }
        }
        if (start <= input.Length)
            parts.Add(input[start..]);
        return parts;
    }

    private static int IndexOfTopLevel(string input, char target)
    {
        int depth = 0;
        bool inDouble = false, inSingle = false, escaped = false;
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (escaped) { escaped = false; continue; }
            if ((inDouble || inSingle) && c == '\\') { escaped = true; continue; }
            if (!inSingle && c == '"') { inDouble = !inDouble; continue; }
            if (!inDouble && c == '\'') { inSingle = !inSingle; continue; }
            if (inDouble || inSingle) continue;
            if (c == target && depth == 0) return i;
            if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}') depth--;
        }
        return -1;
    }

    public static string MapGdTypeNameToCs(string gdType, bool isReturn = false, HashSet<string>? enumNames = null)
    {
        gdType = gdType.Trim();
        if (string.IsNullOrEmpty(gdType))
            return "global::Godot.Variant";

        if (enumNames != null && enumNames.Contains(gdType))
            return "long";

        // Typed Array[T]
        if (gdType.StartsWith("Array[", StringComparison.Ordinal) && gdType.EndsWith(']'))
        {
            var elemGd = gdType[6..^1].Trim();
            var elemCs = MapGdTypeNameToCs(elemGd, enumNames: enumNames);
            if (IsGodotVariantCompatibleType(elemCs))
                return $"global::Godot.Collections.Array<{elemCs}>";
            return "global::Godot.Collections.Array";
        }

        // Typed Dictionary[K, V]
        if (gdType.StartsWith("Dictionary[", StringComparison.Ordinal) && gdType.EndsWith(']'))
        {
            var inner = gdType[11..^1];
            var kv = SplitTopLevel(inner, ',');
            if (kv.Count == 2)
            {
                var kCs = MapGdTypeNameToCs(kv[0].Trim(), enumNames: enumNames);
                var vCs = MapGdTypeNameToCs(kv[1].Trim(), enumNames: enumNames);
                if (IsGodotVariantCompatibleType(kCs) && IsGodotVariantCompatibleType(vCs))
                    return $"global::Godot.Collections.Dictionary<{kCs}, {vCs}>";
            }
            return "global::Godot.Collections.Dictionary";
        }

        return gdType switch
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
            "Vector4" => "global::Godot.Vector4",
            "Vector4i" => "global::Godot.Vector4I",
            "Rect2" => "global::Godot.Rect2",
            "Rect2i" => "global::Godot.Rect2I",
            "Transform2D" => "global::Godot.Transform2D",
            "Transform3D" => "global::Godot.Transform3D",
            "Basis" => "global::Godot.Basis",
            "Quaternion" => "global::Godot.Quaternion",
            "AABB" => "global::Godot.Aabb",
            "Plane" => "global::Godot.Plane",
            "Projection" => "global::Godot.Projection",
            "Color" => "global::Godot.Color",
            "RID" => "global::Godot.Rid",
            "Array" => "global::Godot.Collections.Array",
            "Dictionary" => "global::Godot.Collections.Dictionary",
            "Callable" => "global::Godot.Callable",
            "Signal" => "global::Godot.Signal",
            "PackedByteArray" => "byte[]",
            "PackedInt32Array" => "int[]",
            "PackedInt64Array" => "long[]",
            "PackedFloat32Array" => "float[]",
            "PackedFloat64Array" => "double[]",
            "PackedStringArray" => "string[]",
            "PackedVector2Array" => "global::Godot.Vector2[]",
            "PackedVector3Array" => "global::Godot.Vector3[]",
            "PackedColorArray" => "global::Godot.Color[]",
            "Object" => "global::Godot.GodotObject",
            "Node" or "Node2D" or "Node3D" or "Control" or "CanvasItem" or "Label" or "Button" or
            "MeshInstance3D" or "Camera2D" or "Camera3D" or "CharacterBody2D" or "CharacterBody3D" or
            "RigidBody2D" or "RigidBody3D" or "Area2D" or "Area3D" or "Sprite2D" or "Sprite3D" or
            "Timer" or "Resource" or "RefCounted" or "PackedScene" or "Texture2D" or "Material" or
            "Mesh" or "AudioStream" or "SceneTree" or "Window" or "Viewport"
                => $"global::Godot.{gdType}",
            _ => "global::Godot.Variant",
        };
    }

    private static bool IsGodotVariantCompatibleType(string csType)
    {
        return csType is "bool" or "long" or "double" or "string" or
               "byte[]" or "int[]" or "long[]" or "float[]" or "double[]" or "string[]"
            || csType.StartsWith("global::Godot.", StringComparison.Ordinal);
    }

    public static string ToPascalCase(string name)
    {
        if (string.IsNullOrEmpty(name)) return "Script";
        var parts = name.Split('_', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return name;
        return string.Concat(parts.Select(static p =>
        {
            bool allUpper = p.Length > 1 && p.All(c => !char.IsLetter(c) || char.IsUpper(c));
            var tail = p.Length > 1 ? (allUpper ? p[1..].ToLowerInvariant() : p[1..]) : "";
            return char.ToUpperInvariant(p[0]) + tail;
        }));
    }
}
