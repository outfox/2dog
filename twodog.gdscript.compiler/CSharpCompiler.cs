using System.Globalization;
using System.Text;
using System.Text.Json;

namespace twodog.GdScript.Compiler;

/// <summary>
/// Compiles a recorded 2dog.gdir.v1 document (produced by Godot's GDScriptIRRecorder) into
/// C# classes with direct GodotSharp bridge glue (no Godot.SourceGenerators required).
/// </summary>
public sealed class CSharpCompiler
{
    private static readonly HashSet<string> LifetimeSensitiveNativeTypes = new(StringComparer.Ordinal)
    {
        "FileAccess", "DirAccess", "StreamPeer", "StreamPeerTCP", "StreamPeerTLS",
        "PacketPeerUDP", "Mutex", "Semaphore", "Thread",
    };

    private static readonly Dictionary<string, string> KnownNativePropertyMap = new(StringComparer.Ordinal)
    {
        ["position"] = "Position",
        ["global_position"] = "GlobalPosition",
        ["rotation"] = "Rotation",
        ["global_rotation"] = "GlobalRotation",
        ["scale"] = "Scale",
        ["visible"] = "Visible",
    };

    private readonly GdirDocument _doc;
    private readonly string _ns;
    private readonly string _projectDir;
    private readonly string _outputDir;
    private readonly bool _includeAddons;
    private readonly Dictionary<string, CompiledClassInfo> _classesByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, GdContractParser.ContractScript> _contracts = new(StringComparer.Ordinal);
    private readonly List<string> _diagnostics = [];

    public IReadOnlyList<string> Diagnostics => _diagnostics;
    public bool Strict { get; init; }
    public bool ThrowErrors { get; init; }
    public bool DoublePrecision { get; init; }
    public Dictionary<string, string> Fallbacks { get; } = new(StringComparer.Ordinal);

    private sealed record CompiledClassInfo(
        GdirScript Script,
        string CsClassName,
        string BaseCsType,
        bool IsRoot,
        string? ContractInterfaceName);

    public CSharpCompiler(GdirDocument doc, string ns, string projectDir, string outputDir, bool includeAddons = false,
        IReadOnlyList<GdContractParser.ContractScript>? contracts = null)
    {
        _doc = doc;
        _ns = ns;
        _projectDir = Path.GetFullPath(projectDir);
        _outputDir = outputDir;
        _includeAddons = includeAddons;
        if (contracts != null)
        {
            foreach (var script in contracts)
                _contracts.Add(script.ResPath, script);
        }
        else
        {
            foreach (var s in doc.Scripts.Where(s => string.IsNullOrEmpty(s.OwnerKey)).OrderBy(s => s.Path, StringComparer.Ordinal))
            {
                if (!includeAddons && s.Path.StartsWith("res://addons/", StringComparison.OrdinalIgnoreCase)) continue;
                var file = Path.Combine(_projectDir, s.Path.Replace("res://", ""));
                if (!File.Exists(file))
                {
                    _diagnostics.Add($"{s.Path}: error TDGD006: script source missing.");
                    continue;
                }
                _contracts[s.Path] = GdContractParser.ParseFile(s.Path, File.ReadAllText(file));
            }
        }
    }

    private bool ShouldSkipScript(GdirScript s, out string? reason)
    {
        reason = null;
        if (!_includeAddons && s.Path.StartsWith("res://addons/", StringComparison.OrdinalIgnoreCase))
        {
            reason = "addon script (excluded by default; set TwoDogGdScriptIncludeAddons=true to include)";
            return true;
        }
        if (s.IsTool)
        {
            reason = "@tool script stays interpreted for editor/Inspector compatibility";
            return true;
        }
        if (!string.IsNullOrEmpty(s.NativeBase) &&
            (s.NativeBase.StartsWith("Editor", StringComparison.Ordinal) ||
             s.NativeBase.Equals("ScriptExtension", StringComparison.Ordinal)))
        {
            reason = $"editor native base '{s.NativeBase}' stays interpreted";
            return true;
        }
        return false;
    }

    // A native GDScript type check cannot see through a C# script. Keep both ends
    // of every static reference on the same backend, including inner classes.
    private Action PlanFallbacks(Dictionary<string, GdirScript> roots)
    {
        var links = roots.Keys.ToDictionary(k => k, _ => new HashSet<string>(StringComparer.Ordinal));
        var pathKeys = roots.Values.ToDictionary(s => s.Path, s => s.Key, StringComparer.Ordinal);
        var globals = roots.Values.Where(s => s.GlobalName.Length > 0)
            .ToDictionary(s => s.GlobalName, s => s.Key, StringComparer.Ordinal);
        foreach (var script in _doc.Scripts)
        {
            string key = script.Key.Split("::", 2)[0];
            if (!roots.ContainsKey(key)) continue;
            void Link(string? target)
            {
                if (string.IsNullOrEmpty(target)) return;
                var other = target.Split("::", 2)[0];
                other = pathKeys.GetValueOrDefault(other, other);
                if (key == other || !links.ContainsKey(other)) return;
                links[key].Add(other);
                links[other].Add(key);
            }
            void LinkType(GdirType? type)
            {
                if (type == null) return;
                Link(type.ScriptKey);
                Link(type.ScriptPath);
                if (type.GlobalName != null) Link(globals.GetValueOrDefault(type.GlobalName));
                if (type.Elements != null) foreach (var item in type.Elements) LinkType(item);
            }
            void LinkConstant(GdirVariant? value)
            {
                Link(value?.ScriptKey);
                Link(value?.ScriptPath);
            }
            void FallBack(string reason) => Fallbacks.TryAdd(roots[key].Path, reason);
            if (ShouldSkipScript(script, out var skip)) FallBack(skip!);
            if (script.ExtensionBase) FallBack($"extension base '{script.NativeBase}' has no managed wrapper");
            string parent = script.BaseScriptKey.Length > 0 ? script.BaseScriptKey : script.BaseScriptPath;
            Link(parent);
            if (parent.Length > 0 && !roots.ContainsKey(parent.Split("::", 2)[0]) && !pathKeys.ContainsKey(parent))
                FallBack($"excluded base '{parent}'");
            foreach (var member in script.Members) LinkType(member.Type);
            foreach (var member in script.StaticVars) LinkType(member.Type);
            foreach (var constant in script.Constants) LinkConstant(constant.Value);
            foreach (var signal in script.Signals)
                foreach (var arg in signal.Args) Link(globals.GetValueOrDefault(arg.ClassName));
            foreach (var fn in script.Functions)
            {
                if (fn.Name == "_notification" && script.NativeBase == "RefCounted")
                    FallBack("RefCounted notification order requires deterministic release");
                LinkType(fn.ReturnType);
                foreach (var arg in fn.Params) LinkType(arg.Type);
                foreach (var local in fn.Locals) LinkType(local.Type);
                foreach (var temp in fn.Temporaries) LinkType(temp.Type);
                foreach (var constant in fn.Constants) LinkConstant(constant.Value);
                foreach (var constant in fn.LocalConstants) LinkConstant(constant.Value);
                foreach (var op in fn.Ops)
                {
                    if (op.Name is "get_property_list" or "get_signal_list"
                        or "get_script_property_list" or "get_script_method_list" or "get_script_signal_list"
                        or "can_instantiate")
                        FallBack($"'{op.Name}' requires GDScript reflection metadata");
                    if (op.Op is "assign" or "assign_conv" && op.Target?.Type is { Elements.Count: > 0 } typed &&
                        op.Source?.Type is { Elements: null } source && source.Builtin == typed.Builtin)
                        FallBack($"assignment from untyped {typed.Builtin} requires checked container conversion");
                    if (op.Name == "make_read_only" && op.Op.StartsWith("call", StringComparison.Ordinal))
                        FallBack("read-only containers require native mutation checks");
                    if (op.GlobalName != null) Link(globals.GetValueOrDefault(op.GlobalName));
                    LinkType(op.Type);
                    LinkType(op.ElementType);
                    LinkType(op.KeyType);
                    LinkType(op.ValueType);
                }
            }
        }
        void Propagate()
        {
            var queue = new Queue<string>(roots.Keys.Where(key => Fallbacks.ContainsKey(roots[key].Path)));
            while (queue.TryDequeue(out var key))
                foreach (var other in links[key])
                    if (Fallbacks.TryAdd(roots[other].Path, $"static dependency on '{roots[key].Path}'")) queue.Enqueue(other);
        }
        Propagate();
        return Propagate;
    }

    private string RootPath(GdirScript script) => script.OwnerKey.Length == 0 ? script.Path
        : _classesByKey[script.Key.Split("::", 2)[0]].Script.Path;

    public int Compile()
    {
        Directory.CreateDirectory(_outputDir);

        foreach (var error in _doc.Errors)
            _diagnostics.Add($"error TDGD006: GDScript extraction failed: {error}");
        var paths = _doc.Scripts.Where(s => string.IsNullOrEmpty(s.OwnerKey)).Select(s => s.Path).ToHashSet(StringComparer.Ordinal);
        var usedNames = new HashSet<string>(StringComparer.Ordinal);
        var rootNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var contract in _contracts.Values)
        {
            if (!paths.Contains(contract.ResPath))
                _diagnostics.Add($"{contract.ResPath}: error TDGD006: script missing from extraction.");
            rootNames[contract.ResPath] = ContractEmitter.Deduplicate(contract.ClassName, usedNames);
        }
        _diagnostics.AddRange(ContractEmitter.EmitContracts(_contracts.Values.ToList(), _ns, _outputDir));
        if (_diagnostics.Any(d => d.Contains("error TDGD", StringComparison.Ordinal))) return 1;
        var roots = _doc.Scripts.Where(s => string.IsNullOrEmpty(s.OwnerKey) && rootNames.ContainsKey(s.Path))
            .ToDictionary(s => s.Key, StringComparer.Ordinal);
        var propagateFallbacks = PlanFallbacks(roots);
        foreach (var s in _doc.Scripts)
        {
            var rootKey = s.Key.Split("::", 2)[0];
            if (!roots.TryGetValue(rootKey, out var root)) continue;
            if (Fallbacks.ContainsKey(root.Path)) continue;
            bool isRoot = string.IsNullOrEmpty(s.OwnerKey);
            var csName = isRoot ? rootNames[s.Path] :
                ContractEmitter.Deduplicate(SanitizeId($"{DeriveNameFromPath(s.OwnerKey)}__{s.LocalName}"), usedNames);
            string? iface = isRoot ? "I" + csName : null;
            var info = new CompiledClassInfo(s, csName, "global::Godot.RefCounted", isRoot, iface);
            _classesByKey[s.Key] = info;
        }

        // Resolve base C# types now that every compiled class name is known.
        foreach (var key in _classesByKey.Keys.ToList())
        {
            var info = _classesByKey[key];
            var s = info.Script;
            string baseCs;
            if (s.ExtensionBase)
            {
                _diagnostics.Add($"{s.Path}: error TDGD007: native extension base '{s.NativeBase}' has no managed wrapper.");
                continue;
            }
            if (string.IsNullOrEmpty(s.BaseScriptKey)) s.BaseScriptKey = s.BaseScriptPath;
            if (!string.IsNullOrEmpty(s.BaseScriptKey))
            {
                if (!_classesByKey.TryGetValue(s.BaseScriptKey, out var baseCls))
                {
                    _diagnostics.Add($"{s.Path}: error TDGD007: missing or excluded base '{s.BaseScriptKey}'.");
                    continue;
                }
                baseCs = baseCls.CsClassName;
            }
            else
                baseCs = MapNativeType(string.IsNullOrEmpty(s.NativeBase) ? "RefCounted" : s.NativeBase);
            _classesByKey[key] = info with { BaseCsType = baseCs };
        }

        if (_diagnostics.Any(d => d.Contains("error TDGD", StringComparison.Ordinal))) return 1;

        // A synchronous base method can dispatch to a coroutine, and vice versa.
        var families = _classesByKey.Values.SelectMany(info => info.Script.Functions.Select(fn =>
        {
            var root = fn;
            var current = info;
            if (!fn.IsStatic && !fn.Name.StartsWith('@'))
                while (_classesByKey.TryGetValue(current.Script.BaseScriptKey, out current))
                    root = current.Script.Functions.FirstOrDefault(f => f.Name == fn.Name && !f.IsStatic) ?? root;
            return (root, fn);
        })).GroupBy(pair => pair.root, pair => pair.fn);
        foreach (var family in families)
            if (family.Any(fn => fn.Ops.Any(op => op.Op == "await")))
                _canSuspend.UnionWith(family);

        // Lowering can still discover an unsupported instruction. Publish only complete groups.
        var sources = _classesByKey.Values.Select(info => (Info: info, Path: RootPath(info.Script), Code: EmitClass(info))).ToList();
        propagateFallbacks();
        foreach (var (key, reason) in Fallbacks)
            _diagnostics.Add($"{(Strict ? "error" : "warning")} TDGD003: {key}: using interpreter ({reason}).");
        if (_diagnostics.Any(d => d.Contains("error TDGD", StringComparison.Ordinal))) return 1;
        var registeredScriptTypes = new List<string>();

        foreach (var (info, path, csCode) in sources)
        {
            if (Fallbacks.ContainsKey(path))
            {
                _classesByKey.Remove(info.Script.Key);
                continue;
            }
            File.WriteAllText(Path.Combine(_outputDir, $"{info.CsClassName}.Compiled.g.cs"), csCode);
            if (info.IsRoot && !string.IsNullOrEmpty(info.Script.Path))
                registeredScriptTypes.Add($"typeof({info.CsClassName})");
        }

        // 4. Emit assembly-level registration (AssemblyHasScriptsAttribute, metadata tag).
        EmitAssemblyGlue(registeredScriptTypes);
        File.WriteAllLines(Path.Combine(_outputDir, "compiled.txt"),
            _classesByKey.Values.Where(c => c.IsRoot).Select(c => c.Script.Path).Order(StringComparer.Ordinal));
        return 0;
    }

    private void EmitAssemblyGlue(List<string> registeredTypes)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("#nullable enable");
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Runtime.CompilerServices;");
        sb.AppendLine("using Godot;");
        sb.AppendLine("using Godot.Bridge;");
        sb.AppendLine("using twodog.GdScript;");
        sb.AppendLine();
        sb.AppendLine("[assembly: System.Reflection.AssemblyMetadata(\"2dog.gdscript.compiled\", \"true\")]");
        if (registeredTypes.Count > 0)
        {
            sb.AppendLine($"[assembly: global::Godot.AssemblyHasScriptsAttribute(new global::System.Type[] {{ {string.Join(", ", registeredTypes.Select(t => t.Replace("typeof(", $"typeof({_ns}.")))} }})]");
        }
        sb.AppendLine();
        sb.AppendLine($"namespace {_ns};");
        sb.AppendLine("internal static class GdScriptResources");
        sb.AppendLine("{");
        sb.AppendLine("    public static GdValue Load(string path) => path switch");
        sb.AppendLine("    {");
        foreach (var cls in _classesByKey.Values.Where(c => c.IsRoot))
            sb.AppendLine($"        \"{EscapeString(cls.Script.Path)}\" => GdValue.FromClassRef({cls.CsClassName}.__GdClassRef),");
        sb.AppendLine("        _ => GdValue.From(ResourceLoader.Load(path)),");
        sb.AppendLine("    };");
        sb.AppendLine("}");
        File.WriteAllText(Path.Combine(_outputDir, "GdScriptCompiled.Assembly.g.cs"), sb.ToString());
    }

    private string EmitClass(CompiledClassInfo info)
    {
        var s = info.Script;
        var sb = new StringBuilder();
        var callSites = new List<(string FieldName, string MethodName)>();
        var lambdaIds = s.Functions.SelectMany(f => f.Ops).Where(op => op.Op == "lambda").Select(op => op.LambdaId).ToHashSet();
        var lambdasById = s.Functions.Where(f => lambdaIds.Contains(f.Id)).ToDictionary(f => f.Id);

        // Lifetime-sensitive RefCounted warning check (TDGD001).
        CheckLifetimeWarnings(s);

        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("#nullable enable");
        sb.AppendLine("#pragma warning disable CS0108, CS0109, CS0162, CS0168, CS0219, CS8600, CS8601, CS8602, CS8603, CS8604");
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using Godot;");
        sb.AppendLine("using Godot.Bridge;");
        sb.AppendLine("using Godot.NativeInterop;");
        sb.AppendLine(DoublePrecision ? "using GdReal = System.Double;" : "using GdReal = System.Single;");
        sb.AppendLine("using twodog.GdScript;");
        sb.AppendLine();
        sb.AppendLine($"namespace {_ns};");
        sb.AppendLine();

        if (info.IsRoot && !string.IsNullOrEmpty(s.Path))
            sb.AppendLine($"[global::Godot.ScriptPathAttribute(\"{EscapeString(s.Path)}\")]");

        var interfaces = new List<string> { "IGdDynamicDispatch" };
        if (info.ContractInterfaceName != null)
            interfaces.Add(info.ContractInterfaceName);

        var classId = info.CsClassName.All(char.IsAsciiLetterLower) ? "@" + info.CsClassName : info.CsClassName;
        sb.AppendLine($"public partial class {classId} : {info.BaseCsType}, {string.Join(", ", interfaces)}");
        sb.AppendLine("{");

        if (info.ContractInterfaceName != null)
            sb.AppendLine("    GodotObject IGdScriptContract.GdTarget => this;");

        if (s.Functions.Any(f => !f.IsStatic && _canSuspend.Contains(f)))
        {
            sb.AppendLine("    protected override void Dispose(bool disposing)");
            sb.AppendLine("    {");
            sb.AppendLine("        if (disposing) GdCoroutine.Cancel(this);");
            sb.AppendLine("        base.Dispose(disposing);");
            sb.AppendLine("    }");
        }

        // Static variables.
        foreach (var sv in s.StaticVars)
        {
            var csType = MapCsType(sv.Type);
            sb.AppendLine($"    public static {csType} @{sv.Name} = {DefaultValueExpr(csType)};");
        }

        // Instance member fields.
        var memberByIndex = new Dictionary<int, (string Name, string CsType, GdirType? GdType)>();
        foreach (var slot in s.MemberSlots)
            memberByIndex[slot.Index] = (slot.Name, MapCsType(slot.Type), slot.Type);

        var declaredMembers = new Dictionary<string, (GdirMember Member, string CsType)>(StringComparer.Ordinal);
        foreach (var m in s.Members)
        {
            var csType = MapCsType(m.Type);
            declaredMembers[m.Name] = (m, csType);
            sb.AppendLine($"    public {csType} @{m.Name} = {DefaultValueExpr(csType)};");
        }

        // Constants (scalar/enum constants).
        foreach (var c in s.Constants)
        {
            if (c.Value is null || c.Value.Type == "Object") continue;
            if (c.Value.Type == "Int" && c.Value.Value is { } iv)
                sb.AppendLine($"    public const long @{c.Name} = {iv.GetInt64()}L;");
            else if (c.Value.Type == "Float" && c.Value.Value is { } fv)
                sb.AppendLine($"    public const double @{c.Name} = {FormatDouble(fv.GetDouble())};");
            else if (c.Value.Type == "Bool" && c.Value.Value is { } bv)
                sb.AppendLine($"    public const bool @{c.Name} = {(bv.GetBoolean() ? "true" : "false")};");
            else if (c.Value.Type == "String" && c.Value.Value is { } sv)
                sb.AppendLine($"    public const string @{c.Name} = \"{EscapeString(sv.GetString() ?? "")}\";");
        }

        // Signals as cached StringName constants.
        foreach (var sig in s.Signals)
            sb.AppendLine($"    private static readonly GdCachedName __sig_{sig.Name}_cache = new(\"{EscapeString(sig.Name)}\");\n    private static StringName __sig_{sig.Name} => __sig_{sig.Name}_cache.Value;");

        // Constructor calling @implicit_new (and parameterless _init if defined).
        var implicitNew = s.Functions.FirstOrDefault(f => f.Name == "@implicit_new");
        var implicitReady = s.Functions.FirstOrDefault(f => f.Name == "@implicit_ready");
        var staticInit = s.Functions.FirstOrDefault(f => f.Name == "@static_initializer");
        var userStaticInit = s.Functions.FirstOrDefault(f => f.Name == "_static_init");
        var userInit = s.Functions.FirstOrDefault(f => f.Name == "_init");
        bool hasCompiledBaseStaticInit = !string.IsNullOrEmpty(s.BaseScriptKey) &&
            _classesByKey.TryGetValue(s.BaseScriptKey, out var baseStaticCls) &&
            (baseStaticCls.Script.StaticVars.Count > 0 ||
             baseStaticCls.Script.Functions.Any(f => f.Name is "@static_initializer" or "_static_init"));
        bool hasStaticInit = s.Subclasses.Count > 0 || staticInit != null || userStaticInit != null || s.StaticVars.Count > 0;

        sb.AppendLine($"    public {info.CsClassName}()");
        sb.AppendLine("    {");
        if (implicitNew != null)
            sb.AppendLine("        __gd_implicit_new();");
        if (userInit != null && userInit.Params.All(p => p.Optional))
            sb.AppendLine("        _init();");
        sb.AppendLine("    }");

        if (userInit != null)
        for (int arity = Math.Max(1, GetRequiredParamCount(userInit)); arity <= userInit.Params.Count; arity++)
        {
            var ctorParams = string.Join(", ", userInit.Params.Take(arity).Select(p => $"{MapCsType(p.Type)} @{p.Name}"));
            var callArgs = string.Join(", ", userInit.Params.Take(arity).Select(p => $"@{p.Name}"));
            sb.AppendLine($"    public {info.CsClassName}({ctorParams})");
            sb.AppendLine("    {");
            if (implicitNew != null)
                sb.AppendLine("        __gd_implicit_new();");
            sb.AppendLine($"        _init({callArgs});");
            sb.AppendLine("    }");
        }

        if (hasStaticInit)
        {
            sb.AppendLine($"    static {info.CsClassName}()");
            sb.AppendLine("    {");
            sb.AppendLine("        __GdResetStatics();");
            sb.AppendLine("        GdScriptRuntime.RegisterStaticReset(__GdResetStatics);");
            foreach (var sub in s.Subclasses)
                if (_classesByKey.TryGetValue(sub.Key, out var nested))
                    sb.AppendLine($"        global::System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof({nested.CsClassName}).TypeHandle);");
            sb.AppendLine("    }");
            sb.AppendLine("    public static void __GdResetStatics()");
            sb.AppendLine("    {");
            if (hasCompiledBaseStaticInit && _classesByKey.TryGetValue(s.BaseScriptKey, out var bsc))
                sb.AppendLine($"        global::System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof({bsc.CsClassName}).TypeHandle);");
            foreach (var sv in s.StaticVars)
                sb.AppendLine($"        @{sv.Name} = {DefaultValueExpr(MapCsType(sv.Type))};");
            if (staticInit != null)
                sb.AppendLine("        __gd_static_initializer();");
            sb.AppendLine("    }");
        }

        // Emit all functions (methods, @implicit_new, @implicit_ready, @static_initializer, lambdas).
        var userMethods = new List<GdirFunction>();
        var emittedUserMethodSigs = new HashSet<string>(StringComparer.Ordinal);
        var userReady = s.Functions.FirstOrDefault(f => f.Name == "_ready");

        foreach (var fn in s.Functions)
        {
            if (fn.Name == "<anonymous lambda>" || lambdasById.ContainsKey(fn.Id))
            {
                EmitFunction(sb, info, fn, $"__gd_lambda_{fn.Id}", isPrivate: true, isOverride: false, isVirtual: false, memberByIndex, callSites, lambdasById);
                continue;
            }
            if (fn.Name == "@implicit_new")
            {
                EmitFunction(sb, info, fn, "__gd_implicit_new", isPrivate: true, isOverride: false, isVirtual: false, memberByIndex, callSites, lambdasById);
                continue;
            }
            if (fn.Name == "@implicit_ready")
            {
                EmitFunction(sb, info, fn, "__gd_implicit_ready", isPrivate: true, isOverride: false, isVirtual: false, memberByIndex, callSites, lambdasById);
                continue;
            }
            if (fn.Name == "@static_initializer")
            {
                EmitFunction(sb, info, fn, "__gd_static_initializer", isPrivate: true, isOverride: false, isVirtual: false, memberByIndex, callSites, lambdasById);
                continue;
            }
            var sigKey = $"{SanitizeMethodId(fn.Name)}/{fn.Params.Count}";
            if (!emittedUserMethodSigs.Add(sigKey))
                continue;
            userMethods.Add(fn);
            bool canBeVirtual = !fn.IsStatic && fn.Name is not ("_init" or "_notification") && !fn.Name.StartsWith('@');
            bool isOvr = canBeVirtual && MatchesBaseVirtualSignature(info, fn);
            bool isVirt = canBeVirtual && !isOvr;
            if (canBeVirtual && FindBaseMethodInHierarchy(info, fn.Name) is { IsStatic: false } parent)
                EmitOverrideBridges(sb, info, fn, parent);
            EmitFunction(sb, info, fn, fn.Name, isPrivate: false, isOverride: isOvr, isVirtual: isVirt, memberByIndex, callSites, lambdasById);
        }

        // Hook _Ready() and base-before-subclass @onready chain when @onready or _ready() exists.
        bool hasOnreadyChain = HasImplicitReadyInHierarchy(info);
        bool parentHasOnreadyChain = ParentHasImplicitReady(info);
        if (hasOnreadyChain)
        {
            if (parentHasOnreadyChain)
            {
                sb.AppendLine("    protected override void __gd_run_onready()");
                sb.AppendLine("    {");
                sb.AppendLine("        base.__gd_run_onready();");
                if (implicitReady != null) sb.AppendLine("        __gd_implicit_ready();");
                sb.AppendLine("    }");
            }
            else
            {
                sb.AppendLine("    private bool __gd_onready_done;");
                sb.AppendLine("    protected void __gd_ensure_onready()");
                sb.AppendLine("    {");
                sb.AppendLine("        if (__gd_onready_done) return;");
                sb.AppendLine("        __gd_onready_done = true;");
                sb.AppendLine("        __gd_run_onready();");
                sb.AppendLine("    }");
                sb.AppendLine("    protected virtual void __gd_run_onready()");
                sb.AppendLine("    {");
                if (implicitReady != null) sb.AppendLine("        __gd_implicit_ready();");
                sb.AppendLine("    }");
            }
        }

        if (implicitReady != null || userReady != null || hasOnreadyChain)
        {
            sb.AppendLine("    public override void _Ready()");
            sb.AppendLine("    {");
            if (hasOnreadyChain) sb.AppendLine("        __gd_ensure_onready();");
            if (userReady != null) sb.AppendLine("        _ready();");
            else sb.AppendLine("        base._Ready();");
            sb.AppendLine("    }");
        }

        var get = userMethods.FirstOrDefault(f => f.Name == "_get" && f.Params.Count == 1);
        if (get != null)
        {
            var key = ConvertExpr("property", "global::Godot.StringName", MapCsType(get.Params[0].Type));
            sb.AppendLine($"    public override Variant _Get(StringName property) => {ToVariantExpr($"_get({key})", CallResultType(get))};");
        }

        var userToString = s.Functions.FirstOrDefault(f => f.Name == "_to_string" && !f.IsStatic && f.Params.Count == 0);
        if (userToString != null)
        {
            var tsExpr = ConvertExpr("_to_string()", CallResultType(userToString), "string");
            sb.AppendLine($"    public override string ToString() => {tsExpr};");
        }

        // Emit M1 explicit interface implementation so compiled classes directly satisfy I<ClassName>.
        if (info.ContractInterfaceName != null)
            EmitContractImplementation(sb, info, declaredMembers, userMethods);

        // Emit IGdDynamicDispatch and __GdClassRef for fast AOT-safe dynamic dispatch and first-class script values.
        EmitDynamicDispatch(sb, info, declaredMembers, userMethods);
        EmitClassRef(sb, info, userMethods);

        // Emit GodotSharp bridge overrides directly (replaces Godot.SourceGenerators).
        EmitGodotBridge(sb, info, declaredMembers, userMethods);

        // Emit per-callsite inline cache fields.
        foreach (var (fieldName, methodName) in callSites)
            sb.AppendLine($"    private static GdCallSite {fieldName} = new GdCallSite(\"{EscapeString(methodName)}\");");

        sb.AppendLine("}");
        return sb.ToString();
    }

    private void CheckLifetimeWarnings(GdirScript s)
    {
        var flagged = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fn in s.Functions)
        {
            for (int i = 0; i < fn.Ops.Count; i++)
            {
                var op = fn.Ops[i];
                if (op.Op is "call_native_static" or "call_native_static_validated")
                {
                    var clsName = op.ClassField?.ValueKind == JsonValueKind.String ? op.ClassField.Value.GetString() : null;
                    if (clsName == "DirAccess" && op.Name != "open") continue;
                    if (clsName == "FileAccess" && (op.Name?.StartsWith("open", StringComparison.Ordinal) != true ||
                        HasExplicitClose(fn, i))) continue;
                    if (clsName != null && LifetimeSensitiveNativeTypes.Contains(clsName) && flagged.Add(clsName))
                    {
                        _diagnostics.Add(
                            $"warning TDGD001: {s.Path}: {fn.Name} uses '{clsName}' under GC lifetime. Release it explicitly when finished (use close() for files).");
                    }
                }
            }
        }
    }

    private static bool HasExplicitClose(GdirFunction fn, int index)
    {
        var handle = fn.Ops[index].Target;
        if (handle == null) return false;
        bool Same(GdirAddress? address) => address?.Mode == handle.Mode && address.Slot == handle.Slot;
        // Recognize a straight-line close, optionally protected by an explicit null check.
        var nullBranch = false;
        var closedOnNonNull = false;
        for (int i = index + 1; i < fn.Ops.Count; i++)
        {
            var op = fn.Ops[i];
            if (op.Op == "assign" && Same(op.Source) && op.Target?.Mode == "local" && handle.Mode == "temp")
                handle = op.Target;
            else if (op.Op == "if")
            {
                var test = fn.Ops[i - 1];
                if (test.Op != "binary" || !Same(test.Left) || test.Right?.Type?.Builtin != "Nil" ||
                    test.Operator is not ("==" or "!=") || nullBranch || closedOnNonNull) return false;
                nullBranch = test.Operator == "==";
                closedOnNonNull = !nullBranch;
            }
            else if (op.Op == "endif")
            {
                if (closedOnNonNull) return false;
                nullBranch = false;
            }
            else if (op.Op == "return" && nullBranch) continue;
            else if (op.Name == "close" && Same(op.Base) && op.Op.StartsWith("call", StringComparison.Ordinal))
                return !nullBranch;
            else if (Same(op.Target) || op.Op is "return" or "else" or "await" or "break" or "continue" or "while" or "for")
                break;
        }
        return false;
    }

    private void EmitOverrideBridges(StringBuilder sb, CompiledClassInfo info, GdirFunction fn, GdirFunction parent)
    {
        if (fn.Vararg || parent.Vararg) return;
        for (int n = GetRequiredParamCount(parent); n <= parent.Params.Count; n++)
        {
            if (MatchesBaseVirtualSignature(info, fn, n)) continue;
            if (n > fn.Params.Count || n < GetRequiredParamCount(fn)) continue;
            var types = parent.Params.Take(n).Select(p => MapCsType(p.Type)).ToArray();
            if (types.SequenceEqual(fn.Params.Take(n).Select(p => MapCsType(p.Type))))
            {
                Fallbacks.TryAdd(RootPath(info.Script), $"line {fn.InitialLine} in {fn.Name}: cannot bridge a return-only override");
                return;
            }
            var prms = string.Join(", ", types.Select((t, i) => $"{t} arg{i}"));
            var args = string.Join(", ", types.Select((t, i) => ConvertExpr($"arg{i}", t, MapCsType(fn.Params[i].Type))));
            var name = SanitizeMethodId(fn.Name);
            var ret = IsVoidReturn(parent) ? "void" : CallResultType(parent);
            var call = $"{name}({args})";
            if (ret != "void") call = ConvertExpr(call, CallResultType(fn), ret);
            sb.AppendLine($"    public override {ret} {name}({prms}) => {call};");
        }
    }

    private bool MatchesBaseVirtualSignature(CompiledClassInfo info, GdirFunction fn, int? arity = null)
    {
        var baseFn = FindBaseMethodInHierarchy(info, fn.Name);
        if (baseFn == null || baseFn.IsStatic) return false;
        var count = arity ?? fn.Params.Count;
        if (baseFn.Vararg != fn.Vararg || count > baseFn.Params.Count || count < GetRequiredParamCount(baseFn)) return false;
        var retA = IsVoidReturn(fn) ? "void" : CallResultType(fn);
        var retB = IsVoidReturn(baseFn) ? "void" : CallResultType(baseFn);
        if (retA != retB) return false;
        for (int i = 0; i < count; i++)
        {
            if (MapCsType(fn.Params[i].Type) != MapCsType(baseFn.Params[i].Type))
                return false;
        }
        return true;
    }

    private static bool HasDefaultParamOps(GdirFunction fn)
        => fn.Params.Any(p => p.Optional) && fn.Ops.Any(o => o.Op == "assign_default_param");

    private static int GetRequiredParamCount(GdirFunction fn)
    {
        int count = fn.Params.Count;
        while (count > 0 && fn.Params[count - 1].Optional) count--;
        return count;
    }

    private void EmitFunction(
        StringBuilder sb,
        CompiledClassInfo info,
        GdirFunction fn,
        string methodName,
        bool isPrivate,
        bool isOverride,
        bool isVirtual,
        Dictionary<int, (string Name, string CsType, GdirType? GdType)> memberByIndex,
        List<(string FieldName, string MethodName)> callSites,
        Dictionary<int, GdirFunction> lambdasById)
    {
        var s = info.Script;
        var retCs = IsVoidReturn(fn) ? "void" : CallResultType(fn);
        bool isVoid = retCs == "void";

        // Map parameter slots, local slots, constant slots, and temporary slots.
        var paramBySlot = new Dictionary<long, (string CsVar, string CsType, GdirParam Param)>();
        var localDecls = new Dictionary<(long Slot, string CsType), string>();
        var localFirstBySlot = new Dictionary<long, (string CsVar, string CsType)>();
        var constBySlot = new Dictionary<long, GdirVariant>();
        foreach (var c in fn.Constants)
        {
            if (c.Value != null) constBySlot[c.Slot] = c.Value;
        }
        foreach (var lc in fn.LocalConstants)
        {
            if (lc.Value != null) constBySlot[lc.Slot] = lc.Value;
        }

        var paramDecls = new List<string>();
        var usedVarNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in fn.Params)
        {
            var csType = MapCsType(p.Type);
            var varName = $"_p{p.Slot}_{SanitizeId(p.Name)}";
            usedVarNames.Add(varName);
            paramBySlot[p.Slot] = (varName, csType, p);
            paramDecls.Add($"{csType} {varName}");
        }

        foreach (var l in fn.Locals)
        {
            var csType = MapCsType(l.Type);
            var key = (l.Slot, csType);
            if (!localDecls.ContainsKey(key))
            {
                var varName = $"_l{l.Slot}_{SanitizeId(l.Name)}";
                if (!usedVarNames.Add(varName)) varName += $"_{localDecls.Count}";
                localDecls[key] = varName;
                if (!localFirstBySlot.ContainsKey(l.Slot))
                    localFirstBySlot[l.Slot] = (varName, csType);
            }
        }

        // Collect all temporary and local (slot, csType) pairs referenced in ops so reused slots never clash.
        var tempDecls = new Dictionary<(long Slot, string CsType), string>();
        void RegisterAddr(GdirAddress? a)
        {
            if (a == null) return;
            if (a.Mode == "temp")
            {
                var t = MapCsType(a.Type);
                var key = (a.Slot, t);
                if (!tempDecls.ContainsKey(key))
                    tempDecls[key] = $"_t{a.Slot}_{tempDecls.Count}";
            }
            else if (a.Mode == "local" && a.Type != null)
            {
                var t = MapCsType(a.Type);
                var key = (a.Slot, t);
                if (!localDecls.ContainsKey(key))
                {
                    var varName = $"_l{a.Slot}_{localDecls.Count}";
                    while (!usedVarNames.Add(varName)) varName += "_";
                    localDecls[key] = varName;
                    if (!localFirstBySlot.ContainsKey(a.Slot))
                        localFirstBySlot[a.Slot] = (varName, t);
                }
            }
        }
        foreach (var op in fn.Ops)
        {
            RegisterAddr(op.Target); RegisterAddr(op.Source); RegisterAddr(op.Addr);
            RegisterAddr(op.Left); RegisterAddr(op.Right); RegisterAddr(op.Base);
            RegisterAddr(op.IndexAddr); RegisterAddr(op.ValueAddr); RegisterAddr(op.Condition);
            RegisterAddr(op.Expr); RegisterAddr(op.Operand); RegisterAddr(op.List);
            RegisterAddr(op.From); RegisterAddr(op.To); RegisterAddr(op.Step);
            RegisterAddr(op.Variable); RegisterAddr(op.Test); RegisterAddr(op.Message);
            if (op.Args != null) foreach (var a in op.Args) RegisterAddr(a);
            if (op.Captures != null) foreach (var a in op.Captures) RegisterAddr(a);
        }

        var vis = isPrivate ? "private" : "public";
        var stat = fn.IsStatic ? " static" : "";
        var ovr = isOverride ? " override" : (isVirtual ? " virtual" : "");
        if (fn.Name == "_notification" && FindBaseMethodInHierarchy(info, fn.Name) != null)
            ovr = " new";
        var safeMethod = SanitizeMethodId(methodName);
        bool useDefaultImpl = HasDefaultParamOps(fn);
        const string restDecl = "params ReadOnlySpan<GdValue> __rest";

        if (useDefaultImpl)
        {
            int reqCount = GetRequiredParamCount(fn);
            for (int arity = reqCount; arity <= fn.Params.Count; arity++)
            {
                var ovrMod = isOverride || isVirtual
                    ? MatchesBaseVirtualSignature(info, fn, arity) ? " override" : " virtual"
                    : "";
                var overloadDecls = paramDecls.Take(arity).ToList();
                if (fn.Vararg && arity == fn.Params.Count) overloadDecls.Add(restDecl);
                var fwdArgs = new List<string>(fn.Params.Count + 1);
                for (int pi = 0; pi < fn.Params.Count; pi++)
                {
                    var p = fn.Params[pi];
                    var pv = paramBySlot[p.Slot];
                    fwdArgs.Add(pi < arity ? pv.CsVar : DefaultValueExpr(pv.CsType));
                }
                fwdArgs.Add(arity.ToString(CultureInfo.InvariantCulture));
                if (fn.Vararg) fwdArgs.Add(arity == fn.Params.Count ? "__rest" : "[]");
                sb.AppendLine($"    {vis}{stat}{ovrMod} {retCs} {safeMethod}({string.Join(", ", overloadDecls)}) => {safeMethod}__impl({string.Join(", ", fwdArgs)});");
            }
            var implDecls = new List<string>(paramDecls) { "int __argc" };
            if (fn.Vararg) implDecls.Add(restDecl);
            sb.AppendLine($"    internal{stat} {retCs} {safeMethod}__impl({string.Join(", ", implDecls)})");
        }
        else
        {
            if (fn.Vararg) paramDecls.Add(restDecl);
            sb.AppendLine($"    {vis}{stat}{ovr} {retCs} {safeMethod}({string.Join(", ", paramDecls)})");
        }
        sb.AppendLine("    {");

        bool coroutine = fn.Ops.Any(o => o.Op == "await");
        if (coroutine)
        {
            if (fn.Vararg) sb.AppendLine("        var __restArray = GdRuntime.RestArray(__rest);");
            sb.AppendLine("        return __run().AsValue();");
            sb.AppendLine("        async GdCoroutine<GdValue> __run()");
            sb.AppendLine("        {");
        }
        bool guard = !ThrowErrors && fn.Ops.Any(o => o.Op is not ("line" or "start_block" or "end_block" or "return") ||
            o.Op == "return" && o.Convert);
        if (guard)
        {
            sb.AppendLine($"        int __gd_line = {fn.InitialLine};");
            sb.AppendLine("        try");
            sb.AppendLine("        {");
        }
        if (fn.Ops.Any(o => o.Op.StartsWith("call", StringComparison.Ordinal)))
            sb.AppendLine("        global::System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();");
        foreach (var ((slot, csType), varName) in localDecls)
        {
            var init = fn.Vararg && fn.Locals[0].Slot == slot && csType == "global::Godot.Collections.Array"
                ? (coroutine ? "__restArray" : "GdRuntime.RestArray(__rest)")
                : DefaultValueExpr(csType, fn.Locals.FirstOrDefault(l => l.Slot == slot)?.Type);
            sb.AppendLine($"        {csType} {varName} = {init};");
        }
        foreach (var ((_, csType), varName) in tempDecls)
            sb.AppendLine($"        {csType} {varName} = {DefaultValueExpr(csType)};");
        if (methodName == "_ready" && !fn.IsStatic && HasImplicitReadyInHierarchy(info))
            sb.AppendLine("        __gd_ensure_onready();");

        CompiledClassInfo StaticOwner(GdirOp op) =>
            op.ClassField is { ValueKind: JsonValueKind.Object } field &&
            field.Deserialize<GdirAddress>() is { } address &&
            TryResolveClassConstant(address, constBySlot, info, out var owner, out _) && owner != null ? owner : info;

        string AddrExpr(GdirAddress a, out string csType)
        {
            switch (a.Mode)
            {
                case "self":
                    csType = info.CsClassName;
                    return "this";
                case "class":
                    csType = "global::Godot.GodotObject";
                    return "null!";
                case "param":
                    if (paramBySlot.TryGetValue(a.Slot, out var pv))
                    {
                        csType = pv.CsType;
                        return pv.CsVar;
                    }
                    csType = "GdValue";
                    return "GdValue.Nil";
                case "local":
                    if (a.Type != null)
                    {
                        var wanted = MapCsType(a.Type);
                        if (localDecls.TryGetValue((a.Slot, wanted), out var lName))
                        {
                            csType = wanted;
                            return lName;
                        }
                    }
                    else if (localDecls.TryGetValue((a.Slot, "GdValue"), out var varLName))
                    {
                        csType = "GdValue";
                        return varLName;
                    }
                    if (localFirstBySlot.TryGetValue(a.Slot, out var lv))
                    {
                        csType = lv.CsType;
                        return lv.CsVar;
                    }
                    csType = "GdValue";
                    return "GdValue.Nil";
                case "temp":
                {
                    csType = MapCsType(a.Type);
                    return tempDecls[(a.Slot, csType)];
                }
                case "member":
                {
                    if (memberByIndex.TryGetValue((int)a.Slot, out var mv))
                    {
                        csType = mv.CsType;
                        return $"this.@{mv.Name}";
                    }
                    csType = "GdValue";
                    return "GdValue.Nil";
                }
                case "constant":
                {
                    if (constBySlot.TryGetValue(a.Slot, out var cv))
                        return ConstantExpr(cv, out csType);
                    csType = "GdValue";
                    return "GdValue.Nil";
                }
                case "nil":
                default:
                    csType = "GdValue";
                    return "GdValue.Nil";
            }
        }

        string ResolveSourceFilePath()
        {
            var path = RootPath(s);
            if (!path.StartsWith("res://", StringComparison.Ordinal))
                return "";
            return Path.Combine(_projectDir, path["res://".Length..].Replace('/', Path.DirectorySeparatorChar));
        }

        var sourceFile = ResolveSourceFilePath();
        var indent = 2;
        string Ind() => new string(' ', indent * 4);

        var shortCircuitStack = new Stack<string>();
        var ternaryStack = new Stack<(GdirAddress Target, string TargetExpr, string TargetType)>();
        var forStack = new Stack<ForFrame>();
        int tmpCounter = 0;
        int jumpIfSharedDepth = 0;

        bool inParametersSection = false;
        int nextDefaultParamIdx = GetRequiredParamCount(fn);
        bool inDefaultParamGuard = false;
        bool inAssert = false;
        int line = fn.InitialLine;

        foreach (var op in fn.Ops)
        {
            if (useDefaultImpl && inParametersSection && !inDefaultParamGuard && op.Op != "end_parameters")
            {
                sb.AppendLine($"{Ind()}if (__argc <= {nextDefaultParamIdx})");
                sb.AppendLine($"{Ind()}{{");
                indent++;
                inDefaultParamGuard = true;
            }

            switch (op.Op)
            {
                case "start_parameters":
                    inParametersSection = true;
                    nextDefaultParamIdx = GetRequiredParamCount(fn);
                    break;
                case "end_parameters":
                    if (inDefaultParamGuard)
                    {
                        indent--;
                        sb.AppendLine($"{Ind()}}}");
                        inDefaultParamGuard = false;
                    }
                    inParametersSection = false;
                    break;
                case "assign_default_param":
                    if ((useDefaultImpl || !inParametersSection) && op.Target != null && op.Target.Mode != "nil" && op.Source != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        var src = AddrExpr(op.Source, out var st);
                        if (st == "GdValue" && dt is "double" or "long")
                            sb.AppendLine($"{Ind()}GdRuntime.CheckNumber({src}, \"{(dt == "double" ? "float" : "int")}\");");
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(src, st, dt)};");
                    }
                    if (inDefaultParamGuard)
                    {
                        indent--;
                        sb.AppendLine($"{Ind()}}}");
                        inDefaultParamGuard = false;
                        nextDefaultParamIdx++;
                    }
                    break;
                case "line":
                    line = op.Line;
                    if (guard) sb.AppendLine($"{Ind()}__gd_line = {op.Line};");
                    if (op.Line > 0 && !string.IsNullOrEmpty(sourceFile))
                        sb.AppendLine($"#line {op.Line} \"{EscapeString(sourceFile)}\"");
                    break;
                case "start_block":
                case "end_block":
                case "breakpoint":
                    break;
                case "jump_if_shared":
                    if (op.ValueAddr != null)
                    {
                        var sv = AddrExpr(op.ValueAddr, out var svt);
                        sb.AppendLine($"{Ind()}if (!GdRuntime.IsSharedValue({ConvertExpr(sv, svt, "GdValue")}))");
                        sb.AppendLine($"{Ind()}{{");
                        indent++;
                        jumpIfSharedDepth++;
                    }
                    break;
                case "end_jump_if_shared":
                    if (jumpIfSharedDepth > 0)
                    {
                        jumpIfSharedDepth--;
                        indent--;
                        sb.AppendLine($"{Ind()}}}");
                    }
                    break;
                case "clear_address":
                    if (op.Addr != null && op.Addr.Mode == "local")
                    {
                        foreach (var ((slot, dt), varName) in localDecls)
                        {
                            if (slot == op.Addr.Slot)
                                sb.AppendLine($"{Ind()}{varName} = {DefaultValueExpr(dt, op.Addr.Type)};");
                        }
                    }
                    else if (op.Addr != null && op.Addr.Mode == "temp")
                    {
                        foreach (var ((slot, dt), varName) in tempDecls)
                        {
                            if (slot == op.Addr.Slot)
                                sb.AppendLine($"{Ind()}{varName} = {DefaultValueExpr(dt)};");
                        }
                    }
                    break;
                case "assign":
                case "assign_conv":
                    if (op.Target != null && op.Target.Mode != "nil" && op.Source != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        var src = AddrExpr(op.Source, out var st);
                        if (dst == src && dt == st && op.Op == "assign") break;
                        if (dt == "GdValue" && op.Target.Type?.Builtin is "Vector4i" or "Vector4" &&
                            op.Target.Type.Builtin != op.Source.Type?.Builtin)
                            src = $"GdRuntime.ConstructBuiltin(\"{op.Target.Type.Builtin}\", [{ConvertExpr(src, st, "GdValue")}])";
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(src, st, dt)};");
                    }
                    break;
                case "assign_null":
                    if (op.Target != null && op.Target.Mode != "nil")
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        sb.AppendLine($"{Ind()}{dst} = {DefaultValueExpr(dt)};");
                    }
                    break;
                case "assign_true":
                    if (op.Target != null && op.Target.Mode != "nil")
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr("true", "bool", dt)};");
                    }
                    break;
                case "assign_false":
                    if (op.Target != null && op.Target.Mode != "nil")
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr("false", "bool", dt)};");
                    }
                    break;
                case "type_adjust":
                    break;
                case "unary":
                    if (op.Target != null && op.Target.Mode != "nil" && op.Left != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        var l = AddrExpr(op.Left, out var lt);
                        var expr = EmitUnary(op.Operator ?? "", l, lt, out var rt);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(expr, rt, dt)};");
                    }
                    break;
                case "binary":
                    if (op.Target != null && op.Target.Mode != "nil" && op.Left != null && op.Right != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        var l = AddrExpr(op.Left, out var lt);
                        var r = AddrExpr(op.Right, out var rt);
                        var expr = EmitBinary(op.Operator ?? "", l, lt, r, rt, out var resT);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(expr, resT, dt)};");
                    }
                    break;
                case "and_left":
                    if (op.Left != null)
                    {
                        var l = AddrExpr(op.Left, out var lt);
                        var sc = $"_sc_{tmpCounter++}";
                        shortCircuitStack.Push(sc);
                        sb.AppendLine($"{Ind()}bool {sc} = {ToBoolExpr(l, lt)};");
                        sb.AppendLine($"{Ind()}if ({sc})");
                        sb.AppendLine($"{Ind()}{{");
                        indent++;
                    }
                    break;
                case "and_right":
                    if (op.Right != null && shortCircuitStack.Count > 0)
                    {
                        var r = AddrExpr(op.Right, out var rt);
                        var sc = shortCircuitStack.Peek();
                        sb.AppendLine($"{Ind()}{sc} = {ToBoolExpr(r, rt)};");
                    }
                    break;
                case "end_and":
                    if (op.Target != null && shortCircuitStack.Count > 0)
                    {
                        var sc = shortCircuitStack.Pop();
                        indent--;
                        sb.AppendLine($"{Ind()}}}");
                        var dst = AddrExpr(op.Target, out var dt);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(sc, "bool", dt)};");
                    }
                    break;
                case "or_left":
                    if (op.Left != null)
                    {
                        var l = AddrExpr(op.Left, out var lt);
                        var sc = $"_sc_{tmpCounter++}";
                        shortCircuitStack.Push(sc);
                        sb.AppendLine($"{Ind()}bool {sc} = {ToBoolExpr(l, lt)};");
                        sb.AppendLine($"{Ind()}if (!{sc})");
                        sb.AppendLine($"{Ind()}{{");
                        indent++;
                    }
                    break;
                case "or_right":
                    if (op.Right != null && shortCircuitStack.Count > 0)
                    {
                        var r = AddrExpr(op.Right, out var rt);
                        var sc = shortCircuitStack.Peek();
                        sb.AppendLine($"{Ind()}{sc} = {ToBoolExpr(r, rt)};");
                    }
                    break;
                case "end_or":
                    if (op.Target != null && shortCircuitStack.Count > 0)
                    {
                        var sc = shortCircuitStack.Pop();
                        indent--;
                        sb.AppendLine($"{Ind()}}}");
                        var dst = AddrExpr(op.Target, out var dt);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(sc, "bool", dt)};");
                    }
                    break;
                case "start_ternary":
                    if (op.Target != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        ternaryStack.Push((op.Target, dst, dt));
                    }
                    break;
                case "ternary_condition":
                    if (op.Condition != null)
                    {
                        var c = AddrExpr(op.Condition, out var ct);
                        sb.AppendLine($"{Ind()}if ({ToBoolExpr(c, ct)})");
                        sb.AppendLine($"{Ind()}{{");
                        indent++;
                    }
                    break;
                case "ternary_true":
                    if (op.Expr != null && ternaryStack.Count > 0)
                    {
                        var (_, dst, dt) = ternaryStack.Peek();
                        var e = AddrExpr(op.Expr, out var et);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(e, et, dt)};");
                        indent--;
                        sb.AppendLine($"{Ind()}}}");
                        sb.AppendLine($"{Ind()}else");
                        sb.AppendLine($"{Ind()}{{");
                        indent++;
                    }
                    break;
                case "ternary_false":
                    if (op.Expr != null && ternaryStack.Count > 0)
                    {
                        var (_, dst, dt) = ternaryStack.Peek();
                        var e = AddrExpr(op.Expr, out var et);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(e, et, dt)};");
                    }
                    break;
                case "end_ternary":
                    if (ternaryStack.Count > 0)
                    {
                        ternaryStack.Pop();
                        indent--;
                        sb.AppendLine($"{Ind()}}}");
                    }
                    break;
                case "if":
                    if (op.Condition != null)
                    {
                        var c = AddrExpr(op.Condition, out var ct);
                        sb.AppendLine($"{Ind()}if ({ToBoolExpr(c, ct)})");
                        sb.AppendLine($"{Ind()}{{");
                        indent++;
                    }
                    break;
                case "else":
                    indent--;
                    sb.AppendLine($"{Ind()}}}");
                    sb.AppendLine($"{Ind()}else");
                    sb.AppendLine($"{Ind()}{{");
                    indent++;
                    break;
                case "endif":
                    indent--;
                    sb.AppendLine($"{Ind()}}}");
                    break;
                case "start_for":
                    forStack.Push(new ForFrame(op.IsRange, op.IteratorType, op.ListType));
                    break;
                case "for_range":
                    if (forStack.Count > 0 && op.From != null && op.To != null && op.Step != null)
                    {
                        var f = forStack.Peek();
                        f.FromExpr = ConvertExpr(AddrExpr(op.From, out var ft), ft, "long");
                        f.ToExpr = ConvertExpr(AddrExpr(op.To, out var tt), tt, "long");
                        f.StepExpr = ConvertExpr(AddrExpr(op.Step, out var st), st, "long");
                    }
                    break;
                case "for_list":
                    if (forStack.Count > 0 && op.List != null)
                    {
                        var f = forStack.Peek();
                        f.ListExpr = AddrExpr(op.List, out var lt);
                        f.ListCsType = lt;
                    }
                    break;
                case "for":
                    if (forStack.Count > 0 && op.Variable != null)
                    {
                        var f = forStack.Peek();
                        var dst = AddrExpr(op.Variable, out var dt);
                        var idx = $"_fi_{tmpCounter++}";
                        if (op.IsRange)
                        {
                            var rf = $"_rf_{tmpCounter++}";
                            var rt = $"_rt_{tmpCounter++}";
                            var rs = $"_rs_{tmpCounter++}";
                            sb.AppendLine($"{Ind()}long {rf} = {f.FromExpr}, {rt} = {f.ToExpr}, {rs} = {f.StepExpr};");
                            sb.AppendLine($"{Ind()}for (long {idx} = {rf}; {rs} > 0 ? {idx} < {rt} : {idx} > {rt}; {idx} += {rs})");
                            sb.AppendLine($"{Ind()}{{");
                            indent++;
                            sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(idx, "long", dt)};");
                        }
                        else if (f.ListCsType == "long")
                        {
                            var lim = $"_fl_{tmpCounter++}";
                            sb.AppendLine($"{Ind()}long {lim} = {f.ListExpr};");
                            sb.AppendLine($"{Ind()}for (long {idx} = 0L; {idx} < {lim}; {idx}++)");
                            sb.AppendLine($"{Ind()}{{");
                            indent++;
                            sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(idx, "long", dt)};");
                        }
                        else if (f.ListCsType == "global::Godot.Collections.Array")
                        {
                            var arr = $"_fa_{tmpCounter++}";
                            sb.AppendLine($"{Ind()}var {arr} = {f.ListExpr};");
                            sb.AppendLine($"{Ind()}for (int {idx} = 0; {idx} < {arr}.Count; {idx}++)");
                            sb.AppendLine($"{Ind()}{{");
                            indent++;
                            sb.AppendLine($"{Ind()}{dst} = {ConvertExpr($"GdValue.FromVariant({arr}[{idx}])", "GdValue", dt)};");
                        }
                        else
                        {
                            sb.AppendLine($"{Ind()}foreach (var {idx} in GdRuntime.Enumerate({ConvertExpr(f.ListExpr, f.ListCsType, "GdValue")}))");
                            sb.AppendLine($"{Ind()}{{");
                            indent++;
                            sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(idx, "GdValue", dt)};");
                        }
                    }
                    break;
                case "endfor":
                    if (forStack.Count > 0) forStack.Pop();
                    indent--;
                    sb.AppendLine($"{Ind()}}}");
                    break;
                case "start_while":
                    sb.AppendLine($"{Ind()}while (true)");
                    sb.AppendLine($"{Ind()}{{");
                    indent++;
                    break;
                case "while":
                    if (op.Condition != null)
                    {
                        var c = AddrExpr(op.Condition, out var ct);
                        sb.AppendLine($"{Ind()}if (!({ToBoolExpr(c, ct)})) break;");
                    }
                    break;
                case "endwhile":
                    indent--;
                    sb.AppendLine($"{Ind()}}}");
                    break;
                case "break":
                    sb.AppendLine($"{Ind()}break;");
                    break;
                case "continue":
                    sb.AppendLine($"{Ind()}continue;");
                    break;
                case "get_member":
                    if (op.Target != null && op.Name != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        if (HasScriptMember(info, op.Name, out var mType))
                        {
                            if (op.Target.Mode != "nil")
                                sb.AppendLine($"{Ind()}{dst} = {ConvertExpr($"this.@{op.Name}", mType, dt)};");
                        }
                        else
                        {
                            var expr = EmitGetNamed("this", info.BaseCsType, op.Name, out var rt);
                            if (op.Target.Mode != "nil")
                                sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(expr, rt, dt)};");
                        }
                    }
                    break;
                case "set_member":
                    if (op.ValueAddr != null && op.Name != null)
                    {
                        var v = AddrExpr(op.ValueAddr, out var vt);
                        if (HasScriptMember(info, op.Name, out var mType))
                            sb.AppendLine($"{Ind()}this.@{op.Name} = {ConvertExpr(v, vt, mType)};");
                        else
                            EmitSetNamed(sb, Ind(), "this", info.BaseCsType, op.Name, v, vt);
                    }
                    break;
                case "get_named":
                    if (op.Target != null && op.Source != null && op.Name != null)
                    {
                        if (TryResolveClassConstant(op.Source, constBySlot, info, out var srcCls, out var srcNativeCls))
                        {
                            var expr = EmitGetNamedOnClass(srcCls, srcNativeCls, op.Name, out var rt);
                            AssignResult(sb, Ind(), op.Target, expr, rt, AddrExpr);
                        }
                        else
                        {
                            var src = AddrExpr(op.Source, out var st);
                            var expr = EmitGetNamed(src, st, op.Name, out var rt);
                            AssignResult(sb, Ind(), op.Target, expr, rt, AddrExpr);
                        }
                    }
                    break;
                case "set_named":
                    if (op.Target != null && op.Source != null && op.Name != null)
                    {
                        var val = AddrExpr(op.Source, out var vt);
                        if (TryResolveClassConstant(op.Target, constBySlot, info, out var tgtCls, out _) && tgtCls != null)
                        {
                            var sv = FindStaticVarInHierarchy(tgtCls, op.Name, out var svOwner);
                            if (sv != null && svOwner != null)
                                EmitStaticWrite(sb, Ind(), svOwner, sv, val, vt);
                        }
                        else
                        {
                            var tgt = AddrExpr(op.Target, out var tt);
                            EmitSetNamed(sb, Ind(), tgt, tt, op.Name, val, vt);
                        }
                    }
                    break;
                case "get":
                    if (op.Target != null && op.Source != null && op.IndexAddr != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        var src = AddrExpr(op.Source, out var st);
                        var idx = AddrExpr(op.IndexAddr, out var it);
                        if (st == "global::Godot.Collections.Array")
                        {
                            var idxInt = $"(int)({ConvertExpr(idx, it, "long")})";
                            sb.AppendLine($"{Ind()}{dst} = {ConvertExpr($"GdRuntime.ArrayGet({src}, {idxInt})", "GdValue", dt)};");
                        }
                        else if (st == "global::Godot.Collections.Dictionary")
                        {
                            var k = ToVariantExpr(idx, it);
                            sb.AppendLine($"{Ind()}{dst} = {ConvertExpr($"GdValue.FromVariant({src}[{k}])", "GdValue", dt)};");
                        }
                        else
                        {
                            sb.AppendLine($"{Ind()}{dst} = {ConvertExpr($"GdRuntime.GetIndex({ConvertExpr(src, st, "GdValue")}, {ConvertExpr(idx, it, "GdValue")})", "GdValue", dt)};");
                        }
                    }
                    break;
                case "set":
                    if (op.Target != null && op.Source != null && op.IndexAddr != null)
                    {
                        var tgt = AddrExpr(op.Target, out var tt);
                        var idx = AddrExpr(op.IndexAddr, out var it);
                        var val = AddrExpr(op.Source, out var vt);
                        if (tt == "global::Godot.Collections.Array")
                        {
                            var idxInt = $"(int)({ConvertExpr(idx, it, "long")})";
                            sb.AppendLine($"{Ind()}{tgt}[{idxInt}] = {ToVariantExpr(val, vt)};");
                        }
                        else if (tt == "global::Godot.Collections.Dictionary")
                        {
                            sb.AppendLine($"{Ind()}{tgt}[{ToVariantExpr(idx, it)}] = {ToVariantExpr(val, vt)};");
                        }
                        else
                        {
                            sb.AppendLine($"{Ind()}GdRuntime.SetIndex({ConvertExpr(tgt, tt, "GdValue")}, {ConvertExpr(idx, it, "GdValue")}, {ConvertExpr(val, vt, "GdValue")});");
                        }
                    }
                    break;
                case "get_static":
                    if (op.Target != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        var sv = StaticOwner(op).Script.StaticVars.FirstOrDefault(v => v.Index == op.IndexInt);
                        if (sv != null)
                            sb.AppendLine($"{Ind()}{dst} = {ConvertExpr($"{StaticOwner(op).CsClassName}.@{sv.Name}", MapCsType(sv.Type), dt)};");
                    }
                    break;
                case "set_static":
                    if (op.ValueAddr != null)
                    {
                        var v = AddrExpr(op.ValueAddr, out var vt);
                        var sv = StaticOwner(op).Script.StaticVars.FirstOrDefault(x => x.Index == op.IndexInt);
                        if (sv != null)
                            sb.AppendLine($"{Ind()}{StaticOwner(op).CsClassName}.@{sv.Name} = {ConvertExpr(v, vt, MapCsType(sv.Type))};");
                    }
                    break;
                case "store_global":
                case "store_named_global":
                    if (op.Target != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        var gname = op.GlobalName ?? "";
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr($"GdRuntime.GetGlobal(\"{EscapeString(gname)}\")", "GdValue", dt)};");
                    }
                    break;
                case "construct":
                    if (op.Target != null && op.Builtin != null)
                    {
                        var expr = EmitConstructBuiltin(op.Builtin, op.Args ?? [], AddrExpr, out var rt);
                        AssignResult(sb, Ind(), op.Target, expr, rt, AddrExpr);
                    }
                    break;
                case "construct_array":
                    if (op.Target != null)
                    {
                        var aVar = $"_arr_{tmpCounter++}";
                        sb.AppendLine($"{Ind()}var {aVar} = new global::Godot.Collections.Array();");
                        if (op.Args != null)
                        {
                            foreach (var a in op.Args)
                            {
                                var ae = AddrExpr(a, out var at);
                                sb.AppendLine($"{Ind()}{aVar}.Add({ToVariantExpr(ae, at)});");
                            }
                        }
                        AssignResult(sb, Ind(), op.Target, aVar, "global::Godot.Collections.Array", AddrExpr);
                    }
                    break;
                case "construct_typed_array":
                    if (op.Target != null)
                    {
                        var (elemVType, elemCls) = DescribeContainerType(op.ElementType);
                        var gvElems = (op.Args ?? []).Select(a => ConvertExpr(AddrExpr(a, out var at), at, "GdValue")).ToList();
                        var spanExpr = gvElems.Count == 0 ? "ReadOnlySpan<GdValue>.Empty" : $"[{string.Join(", ", gvElems)}]";
                        var expr = $"GdRuntime.ConstructTypedArray(global::Godot.Variant.Type.{elemVType}, \"{EscapeString(elemCls)}\", {spanExpr})";
                        if (op.ElementType?.ScriptKey is { } key && _classesByKey.TryGetValue(key, out var element))
                            expr = $"GdRuntime.ScriptArray<{element.CsClassName}>({spanExpr})";
                        AssignResult(sb, Ind(), op.Target, expr, "global::Godot.Collections.Array", AddrExpr);
                    }
                    break;
                case "construct_dict":
                    if (op.Target != null)
                    {
                        var dVar = $"_dict_{tmpCounter++}";
                        sb.AppendLine($"{Ind()}var {dVar} = new global::Godot.Collections.Dictionary();");
                        if (op.Args != null)
                        {
                            for (int i = 0; i + 1 < op.Args.Count; i += 2)
                            {
                                var ke = AddrExpr(op.Args[i], out var kt);
                                var ve = AddrExpr(op.Args[i + 1], out var vt);
                                sb.AppendLine($"{Ind()}{dVar}[{ToVariantExpr(ke, kt)}] = {ToVariantExpr(ve, vt)};");
                            }
                        }
                        AssignResult(sb, Ind(), op.Target, dVar, "global::Godot.Collections.Dictionary", AddrExpr);
                    }
                    break;
                case "construct_typed_dict":
                    if (op.Target != null)
                    {
                        var (keyVType, keyCls) = DescribeContainerType(op.KeyType);
                        var (valVType, valCls) = DescribeContainerType(op.ValueType);
                        var gvPairs = (op.Args ?? []).Select(a => ConvertExpr(AddrExpr(a, out var at), at, "GdValue")).ToList();
                        var spanExpr = gvPairs.Count == 0 ? "ReadOnlySpan<GdValue>.Empty" : $"[{string.Join(", ", gvPairs)}]";
                        var expr = $"GdRuntime.ConstructTypedDictionary(global::Godot.Variant.Type.{keyVType}, \"{EscapeString(keyCls)}\", global::Godot.Variant.Type.{valVType}, \"{EscapeString(valCls)}\", {spanExpr})";
                        AssignResult(sb, Ind(), op.Target, expr, "global::Godot.Collections.Dictionary", AddrExpr);
                    }
                    break;
                case "call_utility":
                    EmitCallUtility(sb, Ind(), op, AddrExpr);
                    break;
                case "call_gdscript_utility":
                    EmitCallGdUtility(sb, Ind(), op, AddrExpr);
                    break;
                case "call_builtin":
                    EmitCallBuiltin(sb, Ind(), op, AddrExpr);
                    break;
                case "call_builtin_static":
                    if (op.Builtin != null && op.Name != null)
                    {
                        var gvArgs = (op.Args ?? []).Select(a => ConvertExpr(AddrExpr(a, out var at), at, "GdValue")).ToList();
                        var spanExpr = gvArgs.Count == 0 ? "ReadOnlySpan<GdValue>.Empty" : $"[{string.Join(", ", gvArgs)}]";
                        AssignResult(sb, Ind(), op.Target, $"GdRuntime.CallBuiltinStatic(\"{EscapeString(op.Builtin)}\", \"{EscapeString(op.Name)}\", {spanExpr})", "GdValue", AddrExpr);
                    }
                    break;
                case "call_native_static":
                case "call_native_static_validated":
                    EmitCallNativeStatic(sb, Ind(), op, AddrExpr);
                    break;
                case "call_method_bind":
                case "call_method_bind_validated":
                    EmitCallMethodBind(sb, Ind(), op, constBySlot, AddrExpr);
                    break;
                case "call_self":
                case "call_self_async":
                    EmitCallSelf(sb, Ind(), info, op, AddrExpr);
                    break;
                case "super_call":
                    EmitSuperCall(sb, Ind(), info, op, AddrExpr);
                    break;
                case "call":
                case "call_async":
                    EmitCallGeneral(sb, Ind(), info, op, constBySlot, AddrExpr, callSites);
                    break;
                case "lambda":
                    if (op.Target != null && lambdasById.TryGetValue(op.LambdaId, out var lfn))
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        sb.AppendLine($"{Ind()}{{");
                        var capList = (op.Captures ?? []).Select(c =>
                        {
                            var ce = AddrExpr(c, out var ct);
                            var name = $"__capture_{tmpCounter++}";
                            sb.AppendLine($"{Ind()}    {ct} {name} = {ce};");
                            return (Expr: name, Type: ct);
                        }).ToList();
                        var expr = EmitLambdaExpr(lfn, capList);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(expr, "global::Godot.Callable", dt)};");
                        sb.AppendLine($"{Ind()}}}");
                    }
                    break;
                case "type_test":
                    if (op.Target != null && op.Source != null && op.Type != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        var src = AddrExpr(op.Source, out var st);
                        var expr = EmitTypeTest(src, st, op.Type);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(expr, "bool", dt)};");
                    }
                    break;
                case "cast":
                    if (op.Target != null && op.Source != null && op.Type != null)
                    {
                        var src = AddrExpr(op.Source, out var st);
                        var targetCs = MapCsType(op.Type);
                        string castExpr;
                        if (targetCs != "GdValue" && op.Type.Kind is ("native" or "gdscript"))
                        {
                            var objSrc = $"GdRuntime.CastObject({ConvertExpr(src, st, "GdValue")})";
                            castExpr = $"({objSrc} as {targetCs})";
                        }
                        else
                        {
                            if (st == "GdValue" && op.Type.Builtin != null)
                                sb.AppendLine($"{Ind()}GdRuntime.CheckCast({src}, \"{EscapeString(op.Type.Builtin)}\");");
                            castExpr = ConvertExpr(src, st, targetCs);
                        }
                        AssignResult(sb, Ind(), op.Target, castExpr, targetCs, AddrExpr);
                    }
                    break;
                case "begin_assert":
                    sb.AppendLine("#if DEBUG");
                    inAssert = true;
                    break;
                case "assert":
                    if (op.Test != null)
                    {
                        var test = AddrExpr(op.Test, out var tt);
                        var msg = op.Message != null && op.Message.Mode != "nil"
                            ? ConvertExpr(AddrExpr(op.Message, out var mt), mt, "string")
                            : "\"\"";
                        if (!inAssert) sb.AppendLine("#if DEBUG");
                        sb.AppendLine($"{Ind()}if (!({ToBoolExpr(test, tt)})) throw GdRuntime.AssertionFailed({msg});");
                    }
                    if (inAssert || op.Test != null) sb.AppendLine("#endif");
                    inAssert = false;
                    break;
                case "await":
                    if (op.Operand == null || op.Target == null) goto default;
                    var operand = AddrExpr(op.Operand, out var operandType);
                    var owner = fn.IsStatic ? "null" : "this";
                    AssignResult(sb, Ind(), op.Target,
                        $"await GdCoroutine.Await({owner}, {ConvertExpr(operand, operandType, "GdValue")})", "GdValue", AddrExpr);
                    break;
                case "return":
                    if (isVoid)
                    {
                        sb.AppendLine($"{Ind()}return;");
                    }
                    else if (op.ValueAddr != null && op.ValueAddr.Mode != "nil")
                    {
                        var val = AddrExpr(op.ValueAddr, out var vt);
                        if (op.Convert && vt == "GdValue" && fn.ReturnType is { } resultType &&
                            (resultType.Native ?? resultType.Builtin) is { } expected && expected != "Nil")
                        {
                            if (resultType.Elements is { Count: > 0 } elements)
                                expected += $"[{string.Join(", ", elements.Select(e => e.Native ?? e.Builtin ?? e.GlobalName ?? "Variant"))}]";
                            sb.AppendLine($"{Ind()}GdRuntime.CheckReturn({val}, \"{EscapeString(expected)}\", {(resultType.Native != null ? "true" : "false")});");
                        }
                        sb.AppendLine($"{Ind()}return {ConvertExpr(val, vt, retCs)};");
                    }
                    else
                    {
                        sb.AppendLine($"{Ind()}return {DefaultValueExpr(retCs)};");
                    }
                    break;
                default:
                    Fallbacks.TryAdd(RootPath(info.Script), $"line {line} in {fn.Name}: unsupported instruction '{op.Op}'");
                    break;
            }
        }

        if (!string.IsNullOrEmpty(sourceFile))
            sb.AppendLine("#line default");

        if (!isVoid && (fn.Ops.Count == 0 || fn.Ops[^1].Op != "return"))
            sb.AppendLine($"        return {DefaultValueExpr(retCs)};");

        if (guard)
        {
            sb.AppendLine("        }");
            sb.AppendLine("        catch (global::System.Exception __error) when (__error is not global::System.OutOfMemoryException)");
            sb.AppendLine("        {");
            string method = s.OwnerKey.Length > 0 ? s.LocalName + "." + fn.Name : fn.Name;
            sb.AppendLine($"            GdRuntime.ReportError(\"{EscapeString(RootPath(s))}\", __gd_line, \"{EscapeString(method)}\", __error);");
            if (!isVoid) sb.AppendLine($"            return {DefaultValueExpr(retCs, fn.ReturnType)};");
            sb.AppendLine("        }");
        }
        if (coroutine) sb.AppendLine("        }");
        sb.AppendLine("    }");
    }

    private string EmitLambdaExpr(GdirFunction lfn, List<(string Expr, string Type)> captures)
    {
        // Godot puts captures as the leading parameters of the lambda function, followed by call parameters.
        int capCount = captures.Count;
        int callParamCount = Math.Max(0, lfn.Params.Count - capCount);
        var capDecls = new List<string>();
        for (int i = 0; i < capCount; i++)
        {
            var pt = MapCsType(lfn.Params[i].Type);
            capDecls.Add(ConvertExpr(captures[i].Expr, captures[i].Type, pt));
        }

        var callArgs = new List<string>(capDecls);
        for (int i = 0; i < callParamCount; i++)
        {
            var pt = MapCsType(lfn.Params[capCount + i].Type);
            callArgs.Add($"__a.Length > {i} ? {ConvertExpr($"__a[{i}]", "GdValue", pt)} : {DefaultValueExpr(pt)}");
        }
        var method = $"__gd_lambda_{lfn.Id}";
        if (HasDefaultParamOps(lfn))
        {
            method += "__impl";
            callArgs.Add($"__a.Length + {capCount}");
        }
        if (lfn.Vararg) callArgs.Add($"__a[global::System.Math.Min(__a.Length, {callParamCount})..]");
        var call = $"{method}({string.Join(", ", callArgs)})";
        var body = IsVoidReturn(lfn) ? $"{{ {call}; return GdValue.Nil; }}" : ConvertExpr(call, CallResultType(lfn), "GdValue");
        return $"GdRuntime.Lambda(\"{EscapeString(lfn.Name)}\", {callParamCount}, __a => {body})";
    }

    private void EmitCallUtility(StringBuilder sb, string ind, GdirOp op, AddrResolver addr)
    {
        var name = op.Name ?? "";
        var args = op.Args ?? [];
        string? directExpr = null;
        string directType = "GdValue";

        if (name == "sqrt" && args.Count == 1)
        {
            var a0 = addr(args[0], out var t0);
            directExpr = $"global::System.Math.Sqrt({ConvertExpr(a0, t0, "double")})";
            directType = "double";
        }
        else if (name == "abs" && args.Count == 1)
        {
            var a0 = addr(args[0], out var t0);
            if (t0 == "long") { directExpr = $"global::System.Math.Abs({a0})"; directType = "long"; }
            else if (t0 == "double") { directExpr = $"global::System.Math.Abs({a0})"; directType = "double"; }
        }
        else if (name == "str" && args.Count == 1)
        {
            var a0 = addr(args[0], out var t0);
            directExpr = t0 switch
            {
                "long" => $"{a0}.ToString(global::System.Globalization.CultureInfo.InvariantCulture)",
                "double" => $"{a0}.ToString(\"G15\", global::System.Globalization.CultureInfo.InvariantCulture)",
                "string" => a0,
                _ => null,
            };
            if (directExpr != null) directType = "string";
        }
        else if (name == "typeof" && args.Count == 1)
        {
            var a0 = addr(args[0], out var t0);
            directExpr = $"(long)({ConvertExpr(a0, t0, "GdValue")}).GodotType";
            directType = "long";
        }

        if (directExpr == null)
        {
            var gvArgs = args.Select(a => ConvertExpr(addr(a, out var at), at, "GdValue")).ToList();
            var spanExpr = gvArgs.Count == 0 ? "ReadOnlySpan<GdValue>.Empty" : $"[{string.Join(", ", gvArgs)}]";
            directExpr = $"GdRuntime.CallUtility(\"{EscapeString(name)}\", {spanExpr})";
            directType = "GdValue";
        }

        AssignResult(sb, ind, op.Target, directExpr, directType, addr);
    }

    private void EmitCallGdUtility(StringBuilder sb, string ind, GdirOp op, AddrResolver addr)
    {
        var name = op.Name ?? "";
        var args = op.Args ?? [];
        if (name == "load" && args.Count == 1)
        {
            var path = ConvertExpr(addr(args[0], out var type), type, "string");
            AssignResult(sb, ind, op.Target, $"GdScriptResources.Load({path})", "GdValue", addr);
            return;
        }
        if (name == "len" && args.Count == 1)
        {
            var a0 = addr(args[0], out var t0);
            if (t0 == "global::Godot.Collections.Array") { AssignResult(sb, ind, op.Target, $"(long){a0}.Count", "long", addr); return; }
            if (t0 == "global::Godot.Collections.Dictionary") { AssignResult(sb, ind, op.Target, $"(long){a0}.Count", "long", addr); return; }
            if (t0 == "string") { AssignResult(sb, ind, op.Target, $"GdRuntime.StringLength({a0})", "long", addr); return; }
        }
        var gvArgs = args.Select(a => ConvertExpr(addr(a, out var at), at, "GdValue")).ToList();
        var spanExpr = gvArgs.Count == 0 ? "ReadOnlySpan<GdValue>.Empty" : $"[{string.Join(", ", gvArgs)}]";
        AssignResult(sb, ind, op.Target, $"GdRuntime.CallGdUtility(\"{EscapeString(name)}\", {spanExpr})", "GdValue", addr);
    }

    private void EmitCallBuiltin(StringBuilder sb, string ind, GdirOp op, AddrResolver addr)
    {
        if (op.Base == null) return;
        var b = addr(op.Base, out var bt);
        var m = op.Name ?? "";
        var args = op.Args ?? [];

        if (bt == "global::Godot.Collections.Array")
        {
            if (m is "append" or "push_back" && args.Count == 1)
            {
                var a0 = addr(args[0], out var t0);
                sb.AppendLine($"{ind}{b}.Add({ToVariantExpr(a0, t0)});");
                return;
            }
            if (m == "size" && args.Count == 0)
            {
                AssignResult(sb, ind, op.Target, $"(long){b}.Count", "long", addr);
                return;
            }
            if (m == "clear" && args.Count == 0)
            {
                sb.AppendLine($"{ind}{b}.Clear();");
                return;
            }
        }
        else if (bt == "string")
        {
            if (m == "length" && args.Count == 0)
            {
                AssignResult(sb, ind, op.Target, $"GdRuntime.StringLength({b})", "long", addr);
                return;
            }
        }
        else if (bt == "global::Godot.Signal" && m == "emit")
        {
            var vargs = args.Select(a => ToVariantExpr(addr(a, out var at), at)).ToList();
            var suffix = vargs.Count == 0 ? "" : ", " + string.Join(", ", vargs);
            sb.AppendLine($"{ind}{b}.Owner.EmitSignal({b}.Name{suffix});");
            return;
        }
        else if (bt == "global::Godot.Vector2")
        {
            if (m == "length" && args.Count == 0) { AssignResult(sb, ind, op.Target, $"(double){b}.Length()", "double", addr); return; }
            if (m == "normalized" && args.Count == 0) { AssignResult(sb, ind, op.Target, $"{b}.Normalized()", "global::Godot.Vector2", addr); return; }
        }

        var gvArgs = args.Select(a => ConvertExpr(addr(a, out var at), at, "GdValue")).ToList();
        var spanExpr = gvArgs.Count == 0 ? "ReadOnlySpan<GdValue>.Empty" : $"[{string.Join(", ", gvArgs)}]";
        AssignResult(sb, ind, op.Target, $"GdRuntime.CallBuiltinValue({ConvertExpr(b, bt, "GdValue")}, \"{EscapeString(m)}\", {spanExpr})", "GdValue", addr);
    }

    private void EmitCallNativeStatic(StringBuilder sb, string ind, GdirOp op, AddrResolver addr)
    {
        var clsName = op.ClassField?.ValueKind == JsonValueKind.String ? op.ClassField.Value.GetString() ?? "" : "";
        var m = op.Name ?? "";
        var args = op.Args ?? [];
        var gvArgs = args.Select(a => ConvertExpr(addr(a, out var at), at, "GdValue")).ToList();
        var spanExpr = gvArgs.Count == 0 ? "ReadOnlySpan<GdValue>.Empty" : $"[{string.Join(", ", gvArgs)}]";
        AssignResult(sb, ind, op.Target, $"GdRuntime.CallNativeStatic(\"{EscapeString(clsName)}\", \"{EscapeString(m)}\", {spanExpr})", "GdValue", addr);
    }

    private void EmitCallMethodBind(StringBuilder sb, string ind, GdirOp op, Dictionary<long, GdirVariant> constBySlot, AddrResolver addr)
    {
        if (op.Base == null) return;
        var m = op.Name ?? "";
        var args = op.Args ?? [];

        if (m == "get_script" && op.Base.Mode == "self")
        {
            AssignResult(sb, ind, op.Target, "GdValue.FromClassRef(__GdClassRef)", "GdValue", addr);
            return;
        }
        // Compiled GDScript `.new(...)` comes through GDScript::new MethodBind.
        if (m == "new" && op.Base.Mode == "constant" && constBySlot.TryGetValue(op.Base.Slot, out var cv) &&
            cv.Type == "Object" && cv.Kind == "gdscript" && !string.IsNullOrEmpty(cv.ScriptKey) &&
            _classesByKey.TryGetValue(cv.ScriptKey, out var targetCls))
        {
            var initFn = targetCls.Script.Functions.FirstOrDefault(f => f.Name == "_init");
            var ctorArgs = initFn != null ? BuildMatchedArgs(initFn, args, addr) : [];
            AssignResult(sb, ind, op.Target, $"new {targetCls.CsClassName}({string.Join(", ", ctorArgs)})", targetCls.CsClassName, addr);
            return;
        }

        var b = addr(op.Base, out var bt);

        if (bt == "GdValue" && op.Base.Type?.Native == "GDScript")
        {
            var values = args.Select(a => ConvertExpr(addr(a, out var at), at, "GdValue"));
            AssignResult(sb, ind, op.Target, $"GdRuntime.CallBuiltinValue({b}, \"{EscapeString(m)}\", [{string.Join(", ", values)}])", "GdValue", addr);
            return;
        }
        if (m == "emit_signal" && args.Count >= 1)
        {
            var sig = ConvertExpr(addr(args[0], out var st), st, "global::Godot.StringName");
            var rest = args.Skip(1).Select(a => ToVariantExpr(addr(a, out var at), at)).ToList();
            var restSuffix = rest.Count == 0 ? "" : ", " + string.Join(", ", rest);
            sb.AppendLine($"{ind}{b}.EmitSignal({sig}{restSuffix});");
            return;
        }
        if (m == "store_string" && args.Count == 1 && bt == "global::Godot.FileAccess")
        {
            var s0 = ConvertExpr(addr(args[0], out var t0), t0, "string");
            sb.AppendLine($"{ind}{b}.StoreString({s0});");
            return;
        }
        if (m == "close" && args.Count == 0 && bt == "global::Godot.FileAccess")
        {
            sb.AppendLine($"{ind}{b}.Close();");
            return;
        }

        // General GodotObject.Call fallback for method binds (route non-object builtins to CallBuiltinValue).
        if (!IsNativeGodotObjectCsType(bt) && bt != "GdValue" && !_classesByKey.Values.Any(c => c.CsClassName == bt))
        {
            var gvBuiltinArgs = args.Select(a => ConvertExpr(addr(a, out var at), at, "GdValue")).ToList();
            var spanBuiltin = gvBuiltinArgs.Count == 0
                ? "ReadOnlySpan<GdValue>.Empty"
                : $"[{string.Join(", ", gvBuiltinArgs)}]";
            AssignResult(sb, ind, op.Target, $"GdRuntime.CallBuiltinValue({ConvertExpr(b, bt, "GdValue")}, \"{EscapeString(m)}\", {spanBuiltin})", "GdValue", addr);
            return;
        }
        var vargs = args.Select(a => ToVariantExpr(addr(a, out var at), at)).ToList();
        var argStr = vargs.Count == 0 ? "" : ", " + string.Join(", ", vargs);
        var objExpr = bt == "GdValue" ? $"{b}.AsObject()!" : b;
        var callExpr = $"{objExpr}.Call(\"{EscapeString(m)}\"{argStr})";
        if (op.Target != null && op.Target.Mode != "nil")
            AssignResult(sb, ind, op.Target, $"GdValue.FromVariant({callExpr})", "GdValue", addr);
        else
            sb.AppendLine($"{ind}{callExpr};");
    }

    private void EmitCallSelf(StringBuilder sb, string ind, CompiledClassInfo info, GdirOp op, AddrResolver addr)
    {
        var m = op.Name ?? "";
        var args = op.Args ?? [];
        var targetFn = FindMethodInHierarchy(info, m);
        if (targetFn != null)
        {
            var callArgs = BuildMatchedArgs(targetFn, args, addr);
            var callExpr = $"this.{SanitizeMethodId(m)}({string.Join(", ", callArgs)})";
            if (IsVoidReturn(targetFn))
                sb.AppendLine($"{ind}{callExpr};");
            else
                AssignResult(sb, ind, op.Target, callExpr, CallResultType(targetFn), addr);
            return;
        }

        var vargs = args.Select(a => ToVariantExpr(addr(a, out var at), at)).ToList();
        var argStr = vargs.Count == 0 ? "" : ", " + string.Join(", ", vargs);
        var fallback = $"this.Call(\"{EscapeString(m)}\"{argStr})";
        if (op.Target != null && op.Target.Mode != "nil")
            AssignResult(sb, ind, op.Target, $"GdValue.FromVariant({fallback})", "GdValue", addr);
        else
            sb.AppendLine($"{ind}{fallback};");
    }

    private void EmitSuperCall(StringBuilder sb, string ind, CompiledClassInfo info, GdirOp op, AddrResolver addr)
    {
        var m = op.Name ?? "";
        var args = op.Args ?? [];
        var baseFn = FindBaseMethodInHierarchy(info, m);
        List<string> callArgs;
        string retType;
        if (baseFn != null)
        {
            callArgs = BuildMatchedArgs(baseFn, args, addr);
            retType = IsVoidReturn(baseFn) ? "void" : CallResultType(baseFn);
        }
        else
        {
            callArgs = args.Select(a => addr(a, out _)).ToList();
            retType = "GdValue";
        }
        var callExpr = $"base.{SanitizeMethodId(m)}({string.Join(", ", callArgs)})";
        if (retType != "void" && op.Target != null && op.Target.Mode != "nil")
            AssignResult(sb, ind, op.Target, callExpr, retType, addr);
        else
            sb.AppendLine($"{ind}{callExpr};");
    }

    private GdirFunction? FindBaseMethodInHierarchy(CompiledClassInfo info, string name)
    {
        if (!string.IsNullOrEmpty(info.Script.BaseScriptKey) &&
            _classesByKey.TryGetValue(info.Script.BaseScriptKey, out var baseCls))
            return FindMethodInHierarchy(baseCls, name);
        return null;
    }

    private bool HasScriptMember(CompiledClassInfo info, string name, out string csType)
    {
        var cur = info;
        while (cur != null)
        {
            var slot = cur.Script.MemberSlots.FirstOrDefault(m => m.Name == name);
            if (slot != null)
            {
                csType = MapCsType(slot.Type);
                return true;
            }
            var mem = cur.Script.Members.FirstOrDefault(m => m.Name == name);
            if (mem != null)
            {
                csType = MapCsType(mem.Type);
                return true;
            }
            if (!string.IsNullOrEmpty(cur.Script.BaseScriptKey) &&
                _classesByKey.TryGetValue(cur.Script.BaseScriptKey, out var baseCls))
                cur = baseCls;
            else
                break;
        }
        csType = "GdValue";
        return false;
    }

    private void EmitCallGeneral(
        StringBuilder sb,
        string ind,
        CompiledClassInfo info,
        GdirOp op,
        Dictionary<long, GdirVariant> constBySlot,
        AddrResolver addr,
        List<(string FieldName, string MethodName)> callSites)
    {
        if (op.Base == null) return;
        var m = op.Name ?? "";
        var args = op.Args ?? [];

        // 1. Check for `SomeCompiledClass.new(...)`, `InnerClass.new(...)`, or `NativeClass.new(...)` / static native calls!
        if (op.Base.Mode == "constant" && constBySlot.TryGetValue(op.Base.Slot, out var cv))
        {
            if (m == "new" && cv.Type == "Object" && cv.Kind == "gdscript" && !string.IsNullOrEmpty(cv.ScriptKey) &&
                _classesByKey.TryGetValue(cv.ScriptKey, out var targetCls))
            {
                var initFn = targetCls.Script.Functions.FirstOrDefault(f => f.Name == "_init");
                var ctorArgs = initFn != null ? BuildMatchedArgs(initFn, args, addr) : [];
                AssignResult(sb, ind, op.Target, $"new {targetCls.CsClassName}({string.Join(", ", ctorArgs)})", targetCls.CsClassName, addr);
                return;
            }
            var nativeClsName = cv.Kind == "native_class" ? (cv.Name ?? cv.Class) : null;
            if (!string.IsNullOrEmpty(nativeClsName))
            {
                var gvNativeArgs = args.Select(a => ConvertExpr(addr(a, out var at), at, "GdValue")).ToList();
                var spanNative = gvNativeArgs.Count == 0
                    ? "ReadOnlySpan<GdValue>.Empty"
                    : $"[{string.Join(", ", gvNativeArgs)}]";
                AssignResult(sb, ind, op.Target, $"GdRuntime.CallNativeStatic(\"{EscapeString(nativeClsName)}\", \"{EscapeString(m)}\", {spanNative})", "GdValue", addr);
                return;
            }
        }

        // 2. Check for static method call on a compiled script constant!
        if (op.Base.Mode == "constant" && constBySlot.TryGetValue(op.Base.Slot, out var scv) &&
            scv.Type == "Object" && scv.Kind == "gdscript" && !string.IsNullOrEmpty(scv.ScriptKey) &&
            _classesByKey.TryGetValue(scv.ScriptKey, out var staticCls))
        {
            var staticFn = FindMethodInHierarchy(staticCls, m, includeStatic: true, out var staticOwner);
            if (staticFn != null && staticFn.IsStatic)
            {
                var callArgs = BuildMatchedArgs(staticFn, args, addr);
                var callExpr = $"{(staticOwner ?? staticCls).CsClassName}.{SanitizeMethodId(m)}({string.Join(", ", callArgs)})";
                if (IsVoidReturn(staticFn)) sb.AppendLine($"{ind}{callExpr};");
                else AssignResult(sb, ind, op.Target, callExpr, CallResultType(staticFn), addr);
                return;
            }
        }

        // 2b. Check for direct call on `self` or `class` (including static methods/getters/setters called from lambdas).
        if (op.Base.Mode is "self" or "class")
        {
            var selfFn = FindMethodInHierarchy(info, m, includeStatic: true, out var selfOwner);
            if (selfFn != null)
            {
                var callArgs = BuildMatchedArgs(selfFn, args, addr);
                var callExpr = (selfFn.IsStatic || op.Base.Mode == "class")
                    ? $"{(selfOwner ?? info).CsClassName}.{SanitizeMethodId(m)}({string.Join(", ", callArgs)})"
                    : $"this.{SanitizeMethodId(m)}({string.Join(", ", callArgs)})";
                if (IsVoidReturn(selfFn)) sb.AppendLine($"{ind}{callExpr};");
                else AssignResult(sb, ind, op.Target, callExpr, CallResultType(selfFn), addr);
                return;
            }
        }

        // 3. Direct typed call when base has a known compiled GDScript type!
        if (op.Base.Type?.Kind == "gdscript" && !string.IsNullOrEmpty(op.Base.Type.ScriptKey) &&
            _classesByKey.TryGetValue(op.Base.Type.ScriptKey, out var recvCls))
        {
            var directFn = FindMethodInHierarchy(recvCls, m, includeStatic: true, out var directOwner);
            if (directFn != null)
            {
                var callArgs = BuildMatchedArgs(directFn, args, addr);
                string callExpr;
                if (directFn.IsStatic)
                {
                    callExpr = $"{(directOwner ?? recvCls).CsClassName}.{SanitizeMethodId(m)}({string.Join(", ", callArgs)})";
                }
                else
                {
                    var b = addr(op.Base, out var bt);
                    var recvExpr = bt == recvCls.CsClassName ? b : $"(({recvCls.CsClassName}){ConvertExpr(b, bt, recvCls.CsClassName)})";
                    callExpr = $"{recvExpr}.{SanitizeMethodId(m)}({string.Join(", ", callArgs)})";
                }
                if (IsVoidReturn(directFn)) sb.AppendLine($"{ind}{callExpr};");
                else AssignResult(sb, ind, op.Target, callExpr, CallResultType(directFn), addr);
                return;
            }
        }

        // 4. Signal emit on member signal (e.g. `died.emit("enemy")`).
        if (op.Base.Mode == "member" || op.Base.Type?.Builtin == "Signal")
        {
            var b = addr(op.Base, out var bt);
            if (bt == "global::Godot.Signal" && m == "emit")
            {
                var vargs = args.Select(a => ToVariantExpr(addr(a, out var at), at)).ToList();
                var suffix = vargs.Count == 0 ? "" : ", " + string.Join(", ", vargs);
                sb.AppendLine($"{ind}{b}.Owner.EmitSignal({b}.Name{suffix});");
                return;
            }
        }

        // 5. Real AOT-safe monomorphic inline-cached dynamic call via GdCallSite!
        var baseExpr = addr(op.Base, out var baseType);
        var siteField = $"__cs_{callSites.Count}_{SanitizeId(m)}";
        string invoke = op.Target is { Mode: not "nil" } ? "InvokeValue" : "Invoke";
        callSites.Add((siteField, m));
        var gvArgs = args.Select(a => ConvertExpr(addr(a, out var at), at, "GdValue")).ToList();
        var spanArg = $"[{string.Join(", ", gvArgs)}]";
        if (gvArgs.Count == 1)
        {
            var argVar = $"_ca_{callSites.Count}";
            sb.AppendLine($"{ind}var {argVar} = {gvArgs[0]};");
            var callExpr = $"{siteField}.{invoke}({ConvertExpr(baseExpr, baseType, "GdValue")}, new ReadOnlySpan<GdValue>(in {argVar}))";
            AssignResult(sb, ind, op.Target, callExpr, "GdValue", addr);
            return;
        }
        AssignResult(sb, ind, op.Target, $"{siteField}.{invoke}({ConvertExpr(baseExpr, baseType, "GdValue")}, {spanArg})", "GdValue", addr);
    }

    private List<string> BuildMatchedArgs(GdirFunction fn, List<GdirAddress> args, AddrResolver addr)
    {
        var result = new List<string>();
        int targetCount = HasDefaultParamOps(fn) && args.Count >= GetRequiredParamCount(fn) && args.Count < fn.Params.Count
            ? args.Count
            : fn.Params.Count;
        for (int i = 0; i < targetCount; i++)
        {
            var gdParamType = fn.Params[i].Type;
            var pt = MapCsType(gdParamType);
            if (i < args.Count)
            {
                var ae = addr(args[i], out var at);
                if (gdParamType?.Kind == "builtin" && gdParamType.Builtin == "Array" &&
                    gdParamType.Elements is { Count: 1 } && at != "global::Godot.Collections.Array")
                {
                    var (elemVType, elemCls) = DescribeContainerType(gdParamType.Elements[0]);
                    result.Add($"GdRuntime.ConvertTypedArray({ConvertExpr(ae, at, "GdValue")}, global::Godot.Variant.Type.{elemVType}, \"{EscapeString(elemCls)}\")");
                }
                else
                {
                    result.Add(ConvertExpr(ae, at, pt));
                }
            }
            else
            {
                result.Add(DefaultValueExpr(pt));
            }
        }
        if (fn.Vararg)
            foreach (var extra in args.Skip(fn.Params.Count))
                result.Add(ConvertExpr(addr(extra, out var type), type, "GdValue"));
        return result;
    }

    private GdirFunction? FindMethodInHierarchy(CompiledClassInfo info, string methodName)
        => FindMethodInHierarchy(info, methodName, includeStatic: false, out _);

    private GdirFunction? FindMethodInHierarchy(CompiledClassInfo info, string methodName, bool includeStatic, out CompiledClassInfo? owner)
    {
        var cur = info;
        while (cur != null)
        {
            var fn = cur.Script.Functions.FirstOrDefault(f => f.Name == methodName && (includeStatic || !f.IsStatic));
            if (fn != null) { owner = cur; return fn; }
            if (!string.IsNullOrEmpty(cur.Script.BaseScriptKey) && _classesByKey.TryGetValue(cur.Script.BaseScriptKey, out var parent))
                cur = parent;
            else
                break;
        }
        owner = null;
        return null;
    }

    private GdirStaticVar? FindStaticVarInHierarchy(CompiledClassInfo info, string name, out CompiledClassInfo? owner)
    {
        var cur = info;
        while (cur != null)
        {
            var sv = cur.Script.StaticVars.FirstOrDefault(v => v.Name == name);
            if (sv != null) { owner = cur; return sv; }
            if (!string.IsNullOrEmpty(cur.Script.BaseScriptKey) && _classesByKey.TryGetValue(cur.Script.BaseScriptKey, out var parent))
                cur = parent;
            else
                break;
        }
        owner = null;
        return null;
    }

    private GdirNamedConstant? FindConstantInHierarchy(CompiledClassInfo info, string name)
    {
        var cur = info;
        while (cur != null)
        {
            var c = cur.Script.Constants.FirstOrDefault(x => x.Name == name);
            if (c != null) return c;
            if (!string.IsNullOrEmpty(cur.Script.BaseScriptKey) && _classesByKey.TryGetValue(cur.Script.BaseScriptKey, out var parent))
                cur = parent;
            else
                break;
        }
        return null;
    }

    private bool HasImplicitReadyInHierarchy(CompiledClassInfo info)
    {
        var cur = info;
        while (cur != null)
        {
            if (cur.Script.Functions.Any(f => f.Name == "@implicit_ready")) return true;
            if (!string.IsNullOrEmpty(cur.Script.BaseScriptKey) && _classesByKey.TryGetValue(cur.Script.BaseScriptKey, out var parent))
                cur = parent;
            else
                break;
        }
        return false;
    }

    private bool ParentHasImplicitReady(CompiledClassInfo info)
    {
        if (!string.IsNullOrEmpty(info.Script.BaseScriptKey) && _classesByKey.TryGetValue(info.Script.BaseScriptKey, out var parent))
            return HasImplicitReadyInHierarchy(parent);
        return false;
    }

    private bool TryResolveClassConstant(
        GdirAddress addr,
        Dictionary<long, GdirVariant> constBySlot,
        CompiledClassInfo currentInfo,
        out CompiledClassInfo? compiledCls,
        out string? nativeClsName)
    {
        compiledCls = null;
        nativeClsName = null;
        if (addr.Mode == "class")
        {
            compiledCls = currentInfo;
            return true;
        }
        if (addr.Mode == "constant" && constBySlot.TryGetValue(addr.Slot, out var cv))
        {
            if (cv.Type == "Object" && cv.Kind == "gdscript" && !string.IsNullOrEmpty(cv.ScriptKey) &&
                _classesByKey.TryGetValue(cv.ScriptKey, out var cls))
            {
                compiledCls = cls;
                return true;
            }
            if (cv.Kind == "native_class")
            {
                nativeClsName = cv.Name ?? cv.Class;
                return !string.IsNullOrEmpty(nativeClsName);
            }
        }
        return false;
    }

    private static string ReadStatic(CompiledClassInfo owner, string name) =>
        owner.Script.Functions.Any(f => f.IsStatic && f.Name == $"@{name}_getter")
            ? $"{owner.CsClassName}._{name}_getter()" : $"{owner.CsClassName}.@{name}";

    private static string WriteStatic(CompiledClassInfo owner, string name, string value) =>
        owner.Script.Functions.Any(f => f.IsStatic && f.Name == $"@{name}_setter")
            ? $"{owner.CsClassName}._{name}_setter({value})" : $"{owner.CsClassName}.@{name} = {value}";

    private void EmitStaticWrite(StringBuilder sb, string ind, CompiledClassInfo owner, GdirStaticVar member, string value, string valueType)
    {
        var assignment = valueType == "GdValue"
            ? $"{owner.CsClassName}.__gd_set_{member.Name}({value})"
            : WriteStatic(owner, member.Name, ConvertExpr(value, valueType, MapCsType(member.Type)));
        sb.AppendLine($"{ind}{assignment};");
    }

    private string EmitGetNamedOnClass(CompiledClassInfo? cls, string? nativeCls, string name, out string resultType)
    {
        if (cls != null)
        {
            var sv = FindStaticVarInHierarchy(cls, name, out var svOwner);
            if (sv != null && svOwner != null)
            {
                resultType = MapCsType(sv.Type);
                return ReadStatic(svOwner, name);
            }
            var c = FindConstantInHierarchy(cls, name);
            if (c?.Value != null)
                return ConstantExpr(c.Value, out resultType);
            if (name == "new")
            {
                resultType = "global::Godot.Callable";
                return EmitNewCallableExpr(cls);
            }
            var fn = FindMethodInHierarchy(cls, name, includeStatic: true, out var fnOwner);
            if (fn != null && fn.IsStatic && fnOwner != null)
            {
                resultType = "global::Godot.Callable";
                return EmitStaticMethodCallableExpr(fnOwner.CsClassName, fn);
            }
            // Fallback to native base class static method/constant (e.g., Node.NOTIFICATION_READY).
            resultType = "global::Godot.Callable";
            return $"GdRuntime.MakeNativeStaticCallable(\"{EscapeString(cls.Script.NativeBase)}\", \"{EscapeString(name)}\")";
        }
        if (!string.IsNullOrEmpty(nativeCls))
        {
            resultType = "global::Godot.Callable";
            return $"GdRuntime.MakeNativeStaticCallable(\"{EscapeString(nativeCls)}\", \"{EscapeString(name)}\")";
        }
        resultType = "GdValue";
        return "GdValue.Nil";
    }

    private string EmitStaticMethodCallableExpr(string ownerCsClass, GdirFunction fn)
    {
        int n = fn.Params.Count;
        var pNames = Enumerable.Range(0, n).Select(i => $"_sa{i}").ToList();
        var callArgs = new List<string>(n);
        for (int i = 0; i < n; i++)
        {
            var pt = MapCsType(fn.Params[i].Type);
            callArgs.Add(ConvertExpr($"GdValue.FromVariant({pNames[i]})", "GdValue", pt));
        }
        var callExpr = $"{ownerCsClass}.{SanitizeMethodId(fn.Name)}({string.Join(", ", callArgs)})";
        if (IsVoidReturn(fn))
        {
            var typeArgs = n == 0 ? "" : "<" + string.Join(", ", Enumerable.Repeat("Variant", n)) + ">";
            return $"global::Godot.Callable.From{typeArgs}(({string.Join(", ", pNames)}) => {callExpr})";
        }
        var retCs = CallResultType(fn);
        var rTypeArgs = "<" + string.Join(", ", Enumerable.Repeat("Variant", n + 1)) + ">";
        return $"global::Godot.Callable.From{rTypeArgs}(({string.Join(", ", pNames)}) => {ToVariantExpr(callExpr, retCs)})";
    }

    private string EmitNewCallableExpr(CompiledClassInfo cls)
    {
        var initFn = cls.Script.Functions.FirstOrDefault(f => f.Name == "_init");
        int n = initFn?.Params.Count ?? 0;
        var pNames = Enumerable.Range(0, n).Select(i => $"_na{i}").ToList();
        var ctorArgs = new List<string>(n);
        if (initFn != null)
        {
            for (int i = 0; i < n; i++)
            {
                var pt = MapCsType(initFn.Params[i].Type);
                ctorArgs.Add(ConvertExpr($"GdValue.FromVariant({pNames[i]})", "GdValue", pt));
            }
        }
        var typeArgs = "<" + string.Join(", ", Enumerable.Repeat("Variant", n + 1)) + ">";
        return $"GdRuntime.Describe(global::Godot.Callable.From{typeArgs}(({string.Join(", ", pNames)}) => global::Godot.Variant.From((global::Godot.GodotObject)new {cls.CsClassName}({string.Join(", ", ctorArgs)}))), \"new\", {n}, \"GDScript::new\")";
    }

    private void AssignResult(StringBuilder sb, string ind, GdirAddress? target, string expr, string exprType, AddrResolver addr)
    {
        if (target == null || target.Mode == "nil")
        {
            sb.AppendLine($"{ind}{expr};");
            return;
        }
        var dst = addr(target, out var dt);
        sb.AppendLine($"{ind}{dst} = {ConvertExpr(expr, exprType, dt)};");
    }

    private static bool IsNativeGodotObjectCsType(string csType)
    {
        if (!csType.StartsWith("global::Godot.", StringComparison.Ordinal)) return false;
        if (csType.StartsWith("global::Godot.Collections.", StringComparison.Ordinal)) return false;
        return csType is not (
            "global::Godot.Variant" or "global::Godot.StringName" or "global::Godot.NodePath" or
            "global::Godot.Vector2" or "global::Godot.Vector2I" or "global::Godot.Vector3" or "global::Godot.Vector3I" or
            "global::Godot.Vector4" or "global::Godot.Vector4I" or "global::Godot.Color" or "global::Godot.Rect2" or
            "global::Godot.Rect2I" or "global::Godot.Transform2D" or "global::Godot.Transform3D" or "global::Godot.Basis" or
            "global::Godot.Quaternion" or "global::Godot.Aabb" or "global::Godot.Plane" or "global::Godot.Projection" or
            "global::Godot.Rid" or "global::Godot.Callable" or "global::Godot.Signal");
    }

    private string EmitGetNamed(string src, string srcType, string name, out string resultType)
    {
        if (srcType == "global::Godot.Vector2")
        {
            if (name == "x") { resultType = "double"; return $"(double){src}.X"; }
            if (name == "y") { resultType = "double"; return $"(double){src}.Y"; }
        }
        if (srcType == "global::Godot.Vector3")
        {
            if (name == "x") { resultType = "double"; return $"(double){src}.X"; }
            if (name == "y") { resultType = "double"; return $"(double){src}.Y"; }
            if (name == "z") { resultType = "double"; return $"(double){src}.Z"; }
        }
        if (srcType == "global::Godot.Node2D" && KnownNativePropertyMap.TryGetValue(name, out var propName))
        {
            resultType = name is "position" or "global_position" or "scale" ? "global::Godot.Vector2"
                : name is "rotation" or "global_rotation" ? "double"
                : "bool";
            return $"{src}.{propName}";
        }
        // Check if srcType is a compiled script class with a known member/static/constant/signal/method.
        var compiled = _classesByKey.Values.FirstOrDefault(c => c.CsClassName == srcType);
        if (compiled != null)
        {
            var memInfo = FindMemberInHierarchy(compiled, name);
            if (memInfo != null)
            {
                resultType = MapCsType(memInfo.Type);
                if (!string.IsNullOrEmpty(memInfo.Getter))
                    return $"{src}.{SanitizeMethodId(memInfo.Getter)}()";
                return $"{src}.@{name}";
            }
            if (HasScriptMember(compiled, name, out var memCsType))
            {
                resultType = memCsType;
                return $"{src}.@{name}";
            }
            var sv = FindStaticVarInHierarchy(compiled, name, out var svOwner);
            if (sv != null && svOwner != null)
            {
                resultType = MapCsType(sv.Type);
                return $"{svOwner.CsClassName}.@{name}";
            }
            var c = FindConstantInHierarchy(compiled, name);
            if (c?.Value != null)
                return ConstantExpr(c.Value, out resultType);
            var sig = compiled.Script.Signals.FirstOrDefault(sg => sg.Name == name);
            if (sig != null)
            {
                resultType = "global::Godot.Signal";
                return $"new global::Godot.Signal({src}, \"{EscapeString(name)}\")";
            }
            var fn = FindMethodInHierarchy(compiled, name, includeStatic: true, out var fnOwner);
            if (fn != null)
            {
                resultType = "global::Godot.Callable";
                if (fn.IsStatic && fnOwner != null)
                    return EmitStaticMethodCallableExpr(fnOwner.CsClassName, fn);
                return $"new global::Godot.Callable({src}, \"{EscapeString(name)}\")";
            }
        }
        resultType = "GdValue";
        return $"GdRuntime.GetNamed({ConvertExpr(src, srcType, "GdValue")}, \"{EscapeString(name)}\")";
    }

    private void EmitSetNamed(StringBuilder sb, string ind, string tgt, string tgtType, string name, string val, string valType)
    {
        if (tgt == "GdValue.Nil") return;
        if (tgtType == "global::Godot.Vector2")
        {
            if (name == "x") { sb.AppendLine($"{ind}{tgt}.X = (GdReal)({ConvertExpr(val, valType, "double")});"); return; }
            if (name == "y") { sb.AppendLine($"{ind}{tgt}.Y = (GdReal)({ConvertExpr(val, valType, "double")});"); return; }
        }
        if (tgtType == "global::Godot.Vector3")
        {
            if (name == "x") { sb.AppendLine($"{ind}{tgt}.X = (GdReal)({ConvertExpr(val, valType, "double")});"); return; }
            if (name == "y") { sb.AppendLine($"{ind}{tgt}.Y = (GdReal)({ConvertExpr(val, valType, "double")});"); return; }
            if (name == "z") { sb.AppendLine($"{ind}{tgt}.Z = (GdReal)({ConvertExpr(val, valType, "double")});"); return; }
        }
        if (tgtType == "global::Godot.Node2D" && KnownNativePropertyMap.TryGetValue(name, out var propName))
        {
            if (name is "position" or "global_position" or "scale")
            {
                sb.AppendLine($"{ind}{tgt}.{propName} = {ConvertExpr(val, valType, "global::Godot.Vector2")};");
                return;
            }
            if (name is "rotation" or "global_rotation")
            {
                sb.AppendLine($"{ind}{tgt}.{propName} = (GdReal)({ConvertExpr(val, valType, "double")});");
                return;
            }
            if (name == "visible")
            {
                sb.AppendLine($"{ind}{tgt}.{propName} = {ToBoolExpr(val, valType)};");
                return;
            }
        }
        var compiled = _classesByKey.Values.FirstOrDefault(c => c.CsClassName == tgtType);
        if (compiled != null)
        {
            var memInfo = FindMemberInHierarchy(compiled, name);
            if (memInfo != null)
            {
                if (valType == "GdValue")
                    sb.AppendLine($"{ind}{tgt}.__gd_set_{name}({val});");
                else
                    sb.AppendLine($"{ind}{WriteProperty(memInfo, ConvertExpr(val, valType, MapCsType(memInfo.Type)), tgt)};");
                return;
            }
            if (HasScriptMember(compiled, name, out var mtFallback))
            {
                sb.AppendLine($"{ind}{tgt}.@{name} = {ConvertExpr(val, valType, mtFallback)};");
                return;
            }
            var sv = FindStaticVarInHierarchy(compiled, name, out var svOwner);
            if (sv != null && svOwner != null)
            {
                EmitStaticWrite(sb, ind, svOwner, sv, val, valType);
                return;
            }
        }
        if (tgtType == "GdValue" && !tgt.StartsWith("GdValue.", StringComparison.Ordinal) && tgt != "this")
        {
            sb.AppendLine($"{ind}GdRuntime.SetNamed(ref {tgt}, \"{EscapeString(name)}\", {ConvertExpr(val, valType, "GdValue")});");
        }
        else if (IsNativeGodotObjectCsType(tgtType) || _classesByKey.Values.Any(c => c.CsClassName == tgtType))
        {
            sb.AppendLine($"{ind}{tgt}.Set(\"{EscapeString(name)}\", {ToVariantExpr(val, valType)});");
        }
        else
        {
            sb.AppendLine($"{ind}{{ var __sn_t = {ConvertExpr(tgt, tgtType, "GdValue")}; GdRuntime.SetNamed(ref __sn_t, \"{EscapeString(name)}\", {ConvertExpr(val, valType, "GdValue")}); {tgt} = {ConvertExpr("__sn_t", "GdValue", tgtType)}; }}");
        }
    }

    private string EmitConstructBuiltin(string builtin, List<GdirAddress> args, AddrResolver addr, out string resultType)
    {
        switch (builtin)
        {
            case "Vector2":
                resultType = "global::Godot.Vector2";
                if (args.Count == 0) return "global::Godot.Vector2.Zero";
                if (args.Count == 2)
                    return $"new global::Godot.Vector2((GdReal)({ConvertExpr(addr(args[0], out var t0), t0, "double")}), (GdReal)({ConvertExpr(addr(args[1], out var t1), t1, "double")}))";
                break;
            case "Vector2i":
                resultType = "global::Godot.Vector2I";
                if (args.Count == 0) return "global::Godot.Vector2I.Zero";
                if (args.Count == 2)
                    return $"new global::Godot.Vector2I((int)({ConvertExpr(addr(args[0], out var t0), t0, "long")}), (int)({ConvertExpr(addr(args[1], out var t1), t1, "long")}))";
                break;
            case "Vector3":
                resultType = "global::Godot.Vector3";
                if (args.Count == 0) return "global::Godot.Vector3.Zero";
                if (args.Count == 3)
                    return $"new global::Godot.Vector3((GdReal)({ConvertExpr(addr(args[0], out var t0), t0, "double")}), (GdReal)({ConvertExpr(addr(args[1], out var t1), t1, "double")}), (GdReal)({ConvertExpr(addr(args[2], out var t2), t2, "double")}))";
                break;
            case "float":
                resultType = "double";
                return args.Count == 0 ? "0.0" : ConvertExpr(addr(args[0], out var ft), ft, "double");
            case "int":
                resultType = "long";
                return args.Count == 0 ? "0L" : ConvertExpr(addr(args[0], out var it), it, "long");
            case "bool":
                resultType = "bool";
                return args.Count == 0 ? "false" : ToBoolExpr(addr(args[0], out var bt), bt);
            case "String":
                resultType = "string";
                return args.Count == 0 ? "\"\"" : ConvertExpr(addr(args[0], out var st), st, "string");
            case "Array":
                resultType = "global::Godot.Collections.Array";
                return "new global::Godot.Collections.Array()";
            case "Dictionary":
                resultType = "global::Godot.Collections.Dictionary";
                return "new global::Godot.Collections.Dictionary()";
        }
        var gvArgs = args.Select(a => ConvertExpr(addr(a, out var at), at, "GdValue")).ToList();
        var spanExpr = gvArgs.Count == 0 ? "ReadOnlySpan<GdValue>.Empty" : $"[{string.Join(", ", gvArgs)}]";
        resultType = "GdValue";
        return $"GdRuntime.ConstructBuiltin(\"{EscapeString(builtin)}\", {spanExpr})";
    }

    private string EmitUnary(string opName, string left, string lt, out string resultType)
    {
        switch (opName)
        {
            case "not":
                resultType = "bool";
                return $"!({ToBoolExpr(left, lt)})";
            case "-":
                if (lt is "long" or "double" or "global::Godot.Vector2" or "global::Godot.Vector3")
                {
                    resultType = lt;
                    return $"(-{left})";
                }
                resultType = "GdValue";
                return $"GdValue.Neg({ConvertExpr(left, lt, "GdValue")})";
            case "+":
                resultType = lt;
                return left;
            case "~":
                if (lt == "long") { resultType = "long"; return $"(~{left})"; }
                resultType = "GdValue";
                return $"GdValue.BitNot({ConvertExpr(left, lt, "GdValue")})";
            default:
                resultType = lt;
                return left;
        }
    }

    private string EmitBinary(string opName, string l, string lt, string r, string rt, out string resultType)
    {
        // Typed numeric fast paths (long, double).
        bool lNum = lt is "long" or "double";
        bool rNum = rt is "long" or "double";
        if (lNum && rNum)
        {
            bool bothLong = lt == "long" && rt == "long";
            string numT = bothLong ? "long" : "double";
            string le = bothLong ? l : ConvertExpr(l, lt, "double");
            string re = bothLong ? r : ConvertExpr(r, rt, "double");
            switch (opName)
            {
                case "+": resultType = numT; return $"({le} + {re})";
                case "-": resultType = numT; return $"({le} - {re})";
                case "*": resultType = numT; return $"({le} * {re})";
                case "/": resultType = numT; return numT == "long" ? $"GdValue.Divide({le}, {re})" : $"({le} / {re})";
                case "%": resultType = "long"; return $"GdValue.Modulo({ConvertExpr(l, lt, "long")}, {ConvertExpr(r, rt, "long")})";
                case "**": resultType = "double"; return $"global::System.Math.Pow({ConvertExpr(l, lt, "double")}, {ConvertExpr(r, rt, "double")})";
                case "==": resultType = "bool"; return $"({le} == {re})";
                case "!=": resultType = "bool"; return $"({le} != {re})";
                case "<": resultType = "bool"; return $"({le} < {re})";
                case "<=": resultType = "bool"; return $"({le} <= {re})";
                case ">": resultType = "bool"; return $"({le} > {re})";
                case ">=": resultType = "bool"; return $"({le} >= {re})";
                case "&": resultType = "long"; return $"({ConvertExpr(l, lt, "long")} & {ConvertExpr(r, rt, "long")})";
                case "|": resultType = "long"; return $"({ConvertExpr(l, lt, "long")} | {ConvertExpr(r, rt, "long")})";
                case "^": resultType = "long"; return $"({ConvertExpr(l, lt, "long")} ^ {ConvertExpr(r, rt, "long")})";
                case "<<": resultType = "long"; return $"({ConvertExpr(l, lt, "long")} << (int)({ConvertExpr(r, rt, "long")}))";
                case ">>": resultType = "long"; return $"({ConvertExpr(l, lt, "long")} >> (int)({ConvertExpr(r, rt, "long")}))";
            }
        }

        // Typed Vector2 fast paths.
        if (lt == "global::Godot.Vector2" && rt == "global::Godot.Vector2")
        {
            switch (opName)
            {
                case "+": resultType = lt; return $"({l} + {r})";
                case "-": resultType = lt; return $"({l} - {r})";
                case "*": resultType = lt; return $"({l} * {r})";
                case "/": resultType = lt; return $"({l} / {r})";
                case "==": resultType = "bool"; return $"({l} == {r})";
                case "!=": resultType = "bool"; return $"({l} != {r})";
            }
        }
        if (lt == "global::Godot.Vector2" && rNum && opName is "*" or "/")
        {
            resultType = lt;
            return $"({l} {opName} (GdReal)({ConvertExpr(r, rt, "double")}))";
        }
        if (lNum && rt == "global::Godot.Vector2" && opName == "*")
        {
            resultType = rt;
            return $"((GdReal)({ConvertExpr(l, lt, "double")}) * {r})";
        }

        // Typed string concat & equality.
        if (lt == "string" && rt == "string")
        {
            if (opName == "+") { resultType = "string"; return $"({l} + {r})"; }
            if (opName == "==") { resultType = "bool"; return $"string.Equals({l}, {r}, StringComparison.Ordinal)"; }
            if (opName == "!=") { resultType = "bool"; return $"!string.Equals({l}, {r}, StringComparison.Ordinal)"; }
        }

        // General GdValue operator dispatch.
        var gl = ConvertExpr(l, lt, "GdValue");
        var gr = ConvertExpr(r, rt, "GdValue");
        switch (opName)
        {
            case "+": resultType = "GdValue"; return $"GdValue.Add({gl}, {gr})";
            case "-": resultType = "GdValue"; return $"GdValue.Sub({gl}, {gr})";
            case "*": resultType = "GdValue"; return $"GdValue.Mul({gl}, {gr})";
            case "/": resultType = "GdValue"; return $"GdValue.Div({gl}, {gr})";
            case "%": resultType = "GdValue"; return $"GdValue.Mod({gl}, {gr})";
            case "**": resultType = "GdValue"; return $"GdValue.Pow({gl}, {gr})";
            case "==": resultType = "bool"; return $"GdValue.Eq({gl}, {gr})";
            case "!=": resultType = "bool"; return $"!GdValue.Eq({gl}, {gr})";
            case "<": resultType = "bool"; return $"GdValue.Less({gl}, {gr})";
            case "<=": resultType = "bool"; return $"GdValue.LessEq({gl}, {gr})";
            case ">": resultType = "bool"; return $"GdValue.Greater({gl}, {gr})";
            case ">=": resultType = "bool"; return $"GdValue.GreaterEq({gl}, {gr})";
            case "and": resultType = "bool"; return $"({ToBoolExpr(l, lt)} && {ToBoolExpr(r, rt)})";
            case "or": resultType = "bool"; return $"({ToBoolExpr(l, lt)} || {ToBoolExpr(r, rt)})";
            case "xor": resultType = "bool"; return $"({ToBoolExpr(l, lt)} ^ {ToBoolExpr(r, rt)})";
            case "in": resultType = "bool"; return $"GdValue.In({gl}, {gr})";
            case "&": resultType = "GdValue"; return $"GdValue.BitAnd({gl}, {gr})";
            case "|": resultType = "GdValue"; return $"GdValue.BitOr({gl}, {gr})";
            case "^": resultType = "GdValue"; return $"GdValue.BitXor({gl}, {gr})";
            case "<<": resultType = "GdValue"; return $"GdValue.ShiftLeft({gl}, {gr})";
            case ">>": resultType = "GdValue"; return $"GdValue.ShiftRight({gl}, {gr})";
            default:
                resultType = "GdValue";
                return "GdValue.Nil";
        }
    }

    private string EmitTypeTest(string src, string srcType, GdirType testType)
    {
        if (testType.Kind == "gdscript" && !string.IsNullOrEmpty(testType.ScriptKey) &&
            _classesByKey.TryGetValue(testType.ScriptKey, out var cls))
        {
            var objExpr = srcType == "GdValue" ? $"{src}.AsObject()" : $"(object?){src}";
            return $"({objExpr} is {cls.CsClassName})";
        }
        if (testType.Kind == "native" && !string.IsNullOrEmpty(testType.Native))
        {
            var nt = MapNativeType(testType.Native);
            var objExpr = srcType == "GdValue" ? $"{src}.AsObject()" : $"(object?){src}";
            if (testType.Extension)
                return $"(({objExpr} as global::Godot.GodotObject)?.IsClass(\"{EscapeString(testType.Native)}\") == true)";
            if (testType.Native == "GDScript" && srcType == "GdValue")
                return $"({objExpr} is {nt} || ({src}.AsClassRef()?.IsCompiledScript == true))";
            return $"({objExpr} is {nt})";
        }
        if (testType.Kind == "builtin" && !string.IsNullOrEmpty(testType.Builtin))
        {
            return $"({ConvertExpr(src, srcType, "GdValue")}).GodotType == global::Godot.Variant.Type.{MapVariantTypeEnum(testType.Builtin)}";
        }
        return "false";
    }

    private void EmitContractImplementation(
        StringBuilder sb,
        CompiledClassInfo info,
        Dictionary<string, (GdirMember Member, string CsType)> declaredMembers,
        List<GdirFunction> userMethods)
    {
        var iface = info.ContractInterfaceName!;
        var contract = _contracts[info.Script.Path];
        foreach (var prop in contract.Properties)
        {
            if (!declaredMembers.TryGetValue(prop.GdName, out var entry))
            {
                _diagnostics.Add($"{contract.ResPath}({prop.Line},1): error TDGD006: missing property '{prop.GdName}'.");
                continue;
            }
            sb.AppendLine($"    {prop.TypeName} {iface}.{prop.CsName}");
            sb.AppendLine("    {");
            sb.AppendLine($"        get => {ConvertToContractExpr(ReadProperty(entry.Member), entry.CsType, prop.TypeName)};");
            sb.AppendLine($"        set => {WriteProperty(entry.Member, ConvertFromContractExpr("value", prop.TypeName, entry.CsType))};");
            sb.AppendLine("    }");
        }
        foreach (var method in contract.Methods.Where(m => !m.IsStatic))
        {
            var fn = userMethods.FirstOrDefault(f => f.Name == method.GdName);
            if (fn == null || fn.Params.Count != method.Params.Count)
            {
                _diagnostics.Add($"{contract.ResPath}({method.Line},1): error TDGD006: mismatched method '{method.GdName}'.");
                continue;
            }
            for (int arity = ContractEmitter.GetRequiredParamCount(method.Params); arity <= fn.Params.Count; arity++)
            {
                var prms = string.Join(", ", method.Params.Take(arity).Select(p => $"{p.TypeName} @{p.Name}"));
                var args = string.Join(", ", method.Params.Take(arity).Select((p, i) =>
                    ConvertFromContractExpr($"@{p.Name}", p.TypeName, MapCsType(fn.Params[i].Type))));
                var call = $"this.{SanitizeMethodId(fn.Name)}({args})";
                sb.AppendLine($"    {(method.Coroutine ? "async " : "")}{method.ApiReturnType} {iface}.{method.CsName}({prms})");
                if (method.Coroutine && !IsVoidReturn(fn))
                    ContractEmitter.EmitAwaitBody(sb, method, "this", ConvertExpr(call, CallResultType(fn), "GdValue"));
                else if (method.ReturnType == "void")
                    sb.AppendLine($"        => {call};");
                else if (IsVoidReturn(fn))
                    sb.AppendLine($"        {{ {call}; return default; }}");
                else
                    sb.AppendLine($"        => {ConvertToContractExpr(call, CallResultType(fn), method.ReturnType)};");
            }
        }
        foreach (var signal in contract.Signals)
        {
            var sig = (Name: signal.GdName, Args: signal.Args);
            var cleanCsName = signal.CsName;
            sb.AppendLine($"    global::Godot.Signal {iface}.{cleanCsName}Signal => new global::Godot.Signal(this, __sig_{sig.Name});");
            if (sig.Args.Count <= 4)
            {
                var eventType = ContractEmitter.GetSignalEventType(sig.Args);
                var callableExpr = ContractEmitter.BuildSignalCallableExpr("value", sig.Args);
                sb.AppendLine($"    event {eventType}? {iface}.{cleanCsName}");
                sb.AppendLine("    {");
                sb.AppendLine($"        add => GdSignalEvents.Add(this, __sig_{sig.Name}, value, {callableExpr});");
                sb.AppendLine($"        remove => GdSignalEvents.Remove(this, __sig_{sig.Name}, value);");
                sb.AppendLine("    }");
            }
        }
    }

    private static string ReadProperty(GdirMember m) =>
        string.IsNullOrEmpty(m.Getter) ? $"this.@{m.Name}" : $"this.{SanitizeMethodId(m.Getter)}()";

    private static string WriteProperty(GdirMember m, string value, string target = "this") =>
        string.IsNullOrEmpty(m.Setter) ? $"{target}.@{m.Name} = {value}" : $"{target}.{SanitizeMethodId(m.Setter)}({value})";

    // Match GDScriptInstance::set before invoking a user setter, including for GdValue-backed builtins.
    private void EmitPropertySetter(StringBuilder sb, string name, GdirType? type, string assignment, bool isStatic = false)
    {
        sb.AppendLine($"    internal {(isStatic ? "static " : "")}bool __gd_set_{name}(GdValue value)");
        sb.AppendLine("    {");
        if (type is { Kind: "builtin" })
        {
            var expected = $"Variant.Type.{MapVariantTypeForGdir(type)}";
            sb.AppendLine($"        if (value.GodotType != {expected} && !GdNativeBridge.TryVariantConstruct({expected}, [value], out value)) return false;");
            if (type.Elements is { Count: > 0 } elements)
            {
                if (type.Builtin == "Array")
                    EmitElementCheck(sb, elements[0], "");
                else if (type.Builtin == "Dictionary")
                {
                    sb.AppendLine("        if (!GdRuntime.CallBuiltinValue(value, \"is_typed\", []).IsTruthy()) return false;");
                    EmitElementCheck(sb, elements[0], "key");
                    EmitElementCheck(sb, elements.ElementAtOrDefault(1), "value");
                }
            }
        }
        else if (type is { Kind: "native" or "gdscript" })
        {
            var test = EmitTypeTest("value", "GdValue", type);
            if (type.Native == "Resource") test = $"({test} || value.AsClassRef()?.IsCompiledScript == true)";
            sb.AppendLine($"        if (value.Kind != GdValueKind.Nil && !{test}) return false;");
        }
        sb.AppendLine($"        {assignment};");
        sb.AppendLine("        return true;");
        sb.AppendLine("    }");
    }

    private void EmitElementCheck(StringBuilder sb, GdirType? element, string part)
    {
        string Metadata(string key) => $"GdRuntime.CallBuiltinValue(value, \"get_typed_{(part == "" ? "" : part + "_")}{key}\", [])";
        var (variant, cls) = DescribeContainerType(element);
        // A dictionary can constrain just its keys or just its values.
        var skip = part == "" ? "" : $"GdRuntime.CallBuiltinValue(value, \"is_typed_{part}\", []).IsTruthy() && ";
        var test = $"{Metadata("builtin")}.AsLong() != (long)Variant.Type.{variant}";
        if (element?.ScriptKey != null && _classesByKey.TryGetValue(element.ScriptKey, out var script))
            test += $" || {Metadata("script")}.AsObject() != {script.CsClassName}.__GdClassRef.Script";
        else if (cls.Length > 0)
            test += $" || {Metadata("class_name")}.AsString() != \"{EscapeString(cls)}\" || {Metadata("script")}.AsObject() != null";
        sb.AppendLine($"        if ({skip}({test})) return false;");
    }

    private void EmitDynamicDispatch(
        StringBuilder sb,
        CompiledClassInfo info,
        Dictionary<string, (GdirMember Member, string CsType)> declaredMembers,
        List<GdirFunction> userMethods)
    {
        var instMethods = userMethods.Where(f => !f.IsStatic).ToList();
        var emittedDn = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fn in instMethods)
        {
            var safe = SanitizeId(fn.Name);
            if (!emittedDn.Add(safe)) continue;
            sb.AppendLine($"    private static readonly GdCachedName __dn_{safe}_cache = new(\"{EscapeString(fn.Name)}\");\n    private static StringName __dn_{safe} => __dn_{safe}_cache.Value;");
            sb.AppendLine($"    private static readonly GdDispatchDelegate __dd_{safe} = static (GodotObject t, ReadOnlySpan<GdValue> a) =>");
            sb.AppendLine("    {");
            sb.AppendLine($"        var self = ({info.CsClassName})t;");
            var callArgs = new List<string>();
            for (int i = 0; i < fn.Params.Count; i++)
            {
                var pt = MapCsType(fn.Params[i].Type);
                callArgs.Add($"a.Length > {i} ? {ConvertExpr($"a[{i}]", "GdValue", pt)} : {DefaultValueExpr(pt)}");
            }
            var targetCallName = HasDefaultParamOps(fn) ? $"{SanitizeMethodId(fn.Name)}__impl" : SanitizeMethodId(fn.Name);
            if (HasDefaultParamOps(fn)) callArgs.Add("a.Length");
            if (fn.Vararg) callArgs.Add($"a[global::System.Math.Min(a.Length, {fn.Params.Count})..]");
            if (IsVoidReturn(fn))
            {
                sb.AppendLine($"        self.{targetCallName}({string.Join(", ", callArgs)});");
                sb.AppendLine("        return GdValue.Nil;");
            }
            else
            {
                var rt = CallResultType(fn);
                sb.AppendLine($"        return {ConvertExpr($"self.{targetCallName}({string.Join(", ", callArgs)})", rt, "GdValue")};");
            }
            sb.AppendLine("    };");
        }

        sb.AppendLine("    GdDispatchDelegate? IGdDynamicDispatch.ResolveGdMethod(StringName method)");
        sb.AppendLine("    {");
        emittedDn.Clear();
        foreach (var fn in instMethods)
        {
            var safe = SanitizeId(fn.Name);
            if (!emittedDn.Add(safe)) continue;
            sb.AppendLine($"        if (method == __dn_{safe}) return __dd_{safe};");
        }
        var allStaticForDispatch = CollectHierarchyStaticMethods(info);
        foreach (var (sfn, sOwner) in allStaticForDispatch)
        {
            var safe = SanitizeId(sfn.Name);
            if (!emittedDn.Add(safe)) continue;
            var sCallArgs = new List<string>();
            for (int i = 0; i < sfn.Params.Count; i++)
            {
                var pt = MapCsType(sfn.Params[i].Type);
                sCallArgs.Add($"a.Length > {i} ? {ConvertExpr($"a[{i}]", "GdValue", pt)} : {DefaultValueExpr(pt)}");
            }
            var targetCall = HasDefaultParamOps(sfn) ? $"{SanitizeMethodId(sfn.Name)}__impl" : SanitizeMethodId(sfn.Name);
            if (HasDefaultParamOps(sfn)) sCallArgs.Add("a.Length");
            if (sfn.Vararg) sCallArgs.Add($"a[global::System.Math.Min(a.Length, {sfn.Params.Count})..]");
            if (IsVoidReturn(sfn))
                sb.AppendLine($"        if (method == \"{EscapeString(sfn.Name)}\") return static (_, a) => {{ {sOwner.CsClassName}.{targetCall}({string.Join(", ", sCallArgs)}); return GdValue.Nil; }};");
            else
                sb.AppendLine($"        if (method == \"{EscapeString(sfn.Name)}\") return static (_, a) => {ConvertExpr($"{sOwner.CsClassName}.{targetCall}({string.Join(", ", sCallArgs)})", CallResultType(sfn), "GdValue")};");
        }
        sb.AppendLine("        return null;");
        sb.AppendLine("    }");

        var allHierarchyMembers = CollectHierarchyMembers(info);
        var allHierarchyStatics = CollectHierarchyStaticVars(info);
        var allHierarchyConsts = CollectHierarchyConstants(info);

        sb.AppendLine("    bool IGdDynamicDispatch.TryGdGet(StringName property, out GdValue result)");
        sb.AppendLine("    {");
        foreach (var member in allHierarchyMembers)
        {
            var readExpr = ConvertExpr(ReadProperty(member), MapCsType(member.Type), "GdValue");
            sb.AppendLine($"        if (property == \"{EscapeString(member.Name)}\") {{ result = {readExpr}; return true; }}");
        }
        foreach (var (sv, svOwner) in allHierarchyStatics)
            sb.AppendLine($"        if (property == \"{EscapeString(sv.Name)}\") {{ result = {ConvertExpr(ReadStatic(svOwner, sv.Name), MapCsType(sv.Type), "GdValue")}; return true; }}");
        foreach (var c in allHierarchyConsts)
        {
            if (c.Value == null) continue;
            var ce = ConstantExpr(c.Value, out var ct);
            sb.AppendLine($"        if (property == \"{EscapeString(c.Name)}\") {{ result = {ConvertExpr(ce, ct, "GdValue")}; return true; }}");
        }
        sb.AppendLine("        result = GdValue.Nil; return false;");
        sb.AppendLine("    }");

        foreach (var (member, csType) in declaredMembers.Values)
            EmitPropertySetter(sb, member.Name, member.Type, WriteProperty(member, ConvertExpr("value", "GdValue", csType)));
        foreach (var sv in info.Script.StaticVars)
            EmitPropertySetter(sb, sv.Name, sv.Type, WriteStatic(info, sv.Name, ConvertExpr("value", "GdValue", MapCsType(sv.Type))), true);

        sb.AppendLine("    bool IGdDynamicDispatch.TryGdSet(StringName property, in GdValue value)");
        sb.AppendLine("    {");
        // Only unknown names may fall through to GodotObject.Set. SetNamed reports rejected values as script errors.
        foreach (var member in allHierarchyMembers)
            sb.AppendLine($"        if (property == \"{EscapeString(member.Name)}\") return __gd_set_{member.Name}(value) ? true : throw new global::System.InvalidCastException();");
        foreach (var (sv, svOwner) in allHierarchyStatics)
            sb.AppendLine($"        if (property == \"{EscapeString(sv.Name)}\") return {svOwner.CsClassName}.__gd_set_{sv.Name}(value) ? true : throw new global::System.InvalidCastException();");
        sb.AppendLine("        return false;");
        sb.AppendLine("    }");
    }

    private void EmitClassRef(StringBuilder sb, CompiledClassInfo info, List<GdirFunction> userMethods)
    {
        var allStatics = CollectHierarchyStaticVars(info);
        var allConsts = CollectHierarchyConstants(info);
        var allStaticFns = CollectHierarchyStaticMethods(info);
        var initFn = info.Script.Functions.FirstOrDefault(f => f.Name == "_init");

        sb.AppendLine($"    public static readonly GdCompiledClassRef __GdClassRef = new GdCompiledClassRef(");
        sb.AppendLine($"        \"{EscapeString(info.CsClassName)}\",");
        sb.AppendLine("        static (StringName name) =>");
        sb.AppendLine("        {");
        foreach (var (sv, svOwner) in allStatics)
            sb.AppendLine($"            if (name == \"{EscapeString(sv.Name)}\") return (true, {ConvertExpr(ReadStatic(svOwner, sv.Name), MapCsType(sv.Type), "GdValue")});");
        foreach (var c in allConsts)
        {
            if (c.Value == null) continue;
            var ce = ConstantExpr(c.Value, out var ct);
            sb.AppendLine($"            if (name == \"{EscapeString(c.Name)}\") return (true, {ConvertExpr(ce, ct, "GdValue")});");
        }
        sb.AppendLine($"            if (name == \"new\") return (true, GdValue.From({EmitNewCallableExpr(info)}));");
        foreach (var (sfn, sOwner) in allStaticFns)
            sb.AppendLine($"            if (name == \"{EscapeString(sfn.Name)}\") return (true, GdValue.From({EmitStaticMethodCallableExpr(sOwner.CsClassName, sfn)}));");
        sb.AppendLine("            return (false, GdValue.Nil);");
        sb.AppendLine("        },");
        sb.AppendLine("        static (StringName name, GdValue value) =>");
        sb.AppendLine("        {");
        foreach (var (sv, svOwner) in allStatics)
            sb.AppendLine($"            if (name == \"{EscapeString(sv.Name)}\") return {svOwner.CsClassName}.__gd_set_{sv.Name}(value);");
        sb.AppendLine("            return false;");
        sb.AppendLine("        },");
        sb.AppendLine("        static (StringName method, ReadOnlySpan<GdValue> a) =>");
        sb.AppendLine("        {");
        if (initFn != null && initFn.Params.Count > 0)
        {
            var ctorArgs = new List<string>();
            for (int i = 0; i < initFn.Params.Count; i++)
            {
                var pt = MapCsType(initFn.Params[i].Type);
                ctorArgs.Add($"a.Length > {i} ? {ConvertExpr($"a[{i}]", "GdValue", pt)} : {DefaultValueExpr(pt)}");
            }
            sb.AppendLine($"            if (method == \"new\") return (true, GdValue.From((global::Godot.GodotObject)new {info.CsClassName}({string.Join(", ", ctorArgs)})));");
        }
        else
        {
            sb.AppendLine($"            if (method == \"new\") return (true, GdValue.From((global::Godot.GodotObject)new {info.CsClassName}()));");
        }
        foreach (var (sfn, sOwner) in allStaticFns)
        {
            var sCallArgs = new List<string>();
            for (int i = 0; i < sfn.Params.Count; i++)
            {
                var pt = MapCsType(sfn.Params[i].Type);
                sCallArgs.Add($"a.Length > {i} ? {ConvertExpr($"a[{i}]", "GdValue", pt)} : {DefaultValueExpr(pt)}");
            }
            var targetCall = HasDefaultParamOps(sfn) ? $"{SanitizeMethodId(sfn.Name)}__impl" : SanitizeMethodId(sfn.Name);
            if (HasDefaultParamOps(sfn)) sCallArgs.Add("a.Length");
            if (sfn.Vararg) sCallArgs.Add($"a[global::System.Math.Min(a.Length, {sfn.Params.Count})..]");
            if (IsVoidReturn(sfn))
                sb.AppendLine($"            if (method == \"{EscapeString(sfn.Name)}\") {{ {sOwner.CsClassName}.{targetCall}({string.Join(", ", sCallArgs)}); return (true, GdValue.Nil); }}");
            else
                sb.AppendLine($"            if (method == \"{EscapeString(sfn.Name)}\") return (true, {ConvertExpr($"{sOwner.CsClassName}.{targetCall}({string.Join(", ", sCallArgs)})", CallResultType(sfn), "GdValue")});");
        }
        sb.AppendLine("            return (false, GdValue.Nil);");
        sb.AppendLine($"        }}, \"{EscapeString(info.Script.Path)}\", \"{EscapeString(info.Script.NativeBase)}\", GdRuntime.ScriptFor<{info.CsClassName}>);");
    }

    private GdirMember? FindMemberInHierarchy(CompiledClassInfo info, string name)
    {
        var cur = info;
        while (cur != null)
        {
            var m = cur.Script.Members.FirstOrDefault(x => x.Name == name);
            if (m != null) return m;
            if (!string.IsNullOrEmpty(cur.Script.BaseScriptKey) && _classesByKey.TryGetValue(cur.Script.BaseScriptKey, out var parent))
                cur = parent;
            else break;
        }
        return null;
    }

    private List<GdirMember> CollectHierarchyMembers(CompiledClassInfo info)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<GdirMember>();
        var cur = info;
        while (cur != null)
        {
            foreach (var m in cur.Script.Members)
            {
                if (seen.Add(m.Name))
                    list.Add(m);
            }
            if (!string.IsNullOrEmpty(cur.Script.BaseScriptKey) && _classesByKey.TryGetValue(cur.Script.BaseScriptKey, out var parent))
                cur = parent;
            else break;
        }
        return list;
    }

    private List<(GdirStaticVar Var, CompiledClassInfo Owner)> CollectHierarchyStaticVars(CompiledClassInfo info)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<(GdirStaticVar, CompiledClassInfo)>();
        var cur = info;
        while (cur != null)
        {
            foreach (var sv in cur.Script.StaticVars)
            {
                if (seen.Add(sv.Name))
                    list.Add((sv, cur));
            }
            if (!string.IsNullOrEmpty(cur.Script.BaseScriptKey) && _classesByKey.TryGetValue(cur.Script.BaseScriptKey, out var parent))
                cur = parent;
            else break;
        }
        return list;
    }

    private List<GdirNamedConstant> CollectHierarchyConstants(CompiledClassInfo info)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<GdirNamedConstant>();
        var cur = info;
        while (cur != null)
        {
            foreach (var c in cur.Script.Constants)
            {
                if (seen.Add(c.Name))
                    list.Add(c);
            }
            if (!string.IsNullOrEmpty(cur.Script.BaseScriptKey) && _classesByKey.TryGetValue(cur.Script.BaseScriptKey, out var parent))
                cur = parent;
            else break;
        }
        return list;
    }

    private List<(GdirFunction Fn, CompiledClassInfo Owner)> CollectHierarchyStaticMethods(CompiledClassInfo info)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<(GdirFunction, CompiledClassInfo)>();
        var cur = info;
        while (cur != null)
        {
            foreach (var fn in cur.Script.Functions)
            {
                if (fn.IsStatic && !fn.Name.StartsWith('@') && fn.Name != "<anonymous lambda>" && seen.Add(fn.Name))
                    list.Add((fn, cur));
            }
            if (!string.IsNullOrEmpty(cur.Script.BaseScriptKey) && _classesByKey.TryGetValue(cur.Script.BaseScriptKey, out var parent))
                cur = parent;
            else break;
        }
        return list;
    }

    private static (string VariantTypeName, string ClassName) DescribeContainerType(GdirType? t)
    {
        if (t == null || t.Kind == "variant") return ("Nil", "");
        if (t.Kind == "builtin" && !string.IsNullOrEmpty(t.Builtin))
            return (MapVariantTypeEnum(t.Builtin), "");
        if (t.Kind == "native" && !string.IsNullOrEmpty(t.Native))
            return ("Object", t.Native);
        if (t.Kind == "gdscript")
            return ("Object", "");
        return ("Nil", "");
    }

    private void EmitGodotBridge(
        StringBuilder sb,
        CompiledClassInfo info,
        Dictionary<string, (GdirMember Member, string CsType)> declaredMembers,
        List<GdirFunction> userMethods)
    {
        var s = info.Script;
        var instMethods = userMethods.Where(f => !f.IsStatic).ToList();
        var staticMethods = userMethods.Where(f => f.IsStatic).ToList();

        // A script with only @onready fields still needs Godot's _ready callback.
        bool implicitReadyOnly = HasImplicitReadyInHierarchy(info) && instMethods.All(f => f.Name != "_ready");
        if (implicitReadyOnly)
            sb.AppendLine("    private static readonly GdCachedName __gd_ready = new(\"_ready\");");

        // InvokeGodotClassMethod
        sb.AppendLine("    protected override bool InvokeGodotClassMethod(in godot_string_name method, NativeVariantPtrArgs args, out godot_variant ret)");
        sb.AppendLine("    {");
        if (implicitReadyOnly)
            sb.AppendLine("        if (method == __gd_ready.Value) { _Ready(); ret = default; return true; }");
        var seenInst = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fn in instMethods)
        {
            var safe = SanitizeId(fn.Name);
            if (!seenInst.Add(safe)) continue;
            sb.AppendLine($"        if (method == __dn_{safe})");
            sb.AppendLine("        {");
            if (fn.Name == "_notification" && FindBaseMethodInHierarchy(info, fn.Name) != null)
            {
                sb.AppendLine("            bool reversed = args.Count > 1 && VariantUtils.ConvertToBool(args[1]);");
                sb.AppendLine("            if (!reversed) base.InvokeGodotClassMethod(in method, args, out _);");
                sb.AppendLine($"            this._notification({FromNativeVariantExpr("args[0]", MapCsType(fn.Params[0].Type))});");
                sb.AppendLine("            if (reversed) base.InvokeGodotClassMethod(in method, args, out _);");
                sb.AppendLine("            ret = default; return true;");
                sb.AppendLine("        }");
                continue;
            }
            var callArgs = new List<string>();
            for (int i = 0; i < fn.Params.Count; i++)
            {
                var pt = MapCsType(fn.Params[i].Type);
                callArgs.Add($"args.Count > {i} ? {FromNativeVariantExpr($"args[{i}]", pt)} : {DefaultValueExpr(pt)}");
            }
            var targetCallName = HasDefaultParamOps(fn) ? $"{SanitizeMethodId(fn.Name)}__impl" : SanitizeMethodId(fn.Name);
            if (HasDefaultParamOps(fn)) callArgs.Add("args.Count");
            if (fn.Vararg) callArgs.Add($"GdRuntime.RestArgs(args, {fn.Params.Count})");
            if (IsVoidReturn(fn))
            {
                sb.AppendLine($"            this.{targetCallName}({string.Join(", ", callArgs)});");
                sb.AppendLine("            ret = default; return true;");
            }
            else
            {
                var rt = CallResultType(fn);
                sb.AppendLine($"            var __r = this.{targetCallName}({string.Join(", ", callArgs)});");
                sb.AppendLine($"            ret = {ToNativeVariantExpr("__r", rt)}; return true;");
            }
            sb.AppendLine("        }");
        }
        sb.AppendLine("        return base.InvokeGodotClassMethod(in method, args, out ret);");
        sb.AppendLine("    }");

        var constants = CollectHierarchyConstants(info);
        if (staticMethods.Count > 0 || constants.Count > 0)
        {
            sb.AppendLine("    private static readonly GdCachedName __gd_constants = new(\"@gd_constants\");");
            var seenStatic = new HashSet<string>(StringComparer.Ordinal);
            foreach (var fn in staticMethods)
            {
                var safe = SanitizeId(fn.Name);
                if (!seenStatic.Add(safe)) continue;
                sb.AppendLine($"    private static readonly GdCachedName __sn_{safe}_cache = new(\"{EscapeString(fn.Name)}\");\n    private static StringName __sn_{safe} => __sn_{safe}_cache.Value;");
            }

            sb.AppendLine("    internal new static bool InvokeGodotClassStaticMethod(in godot_string_name method, NativeVariantPtrArgs args, out godot_variant ret)");
            sb.AppendLine("    {");
            sb.AppendLine("        if (method == __gd_constants.Value)");
            sb.AppendLine("        {");
            sb.AppendLine("            using var map = new global::Godot.Collections.Dictionary();");
            foreach (var constant in constants)
            {
                if (constant.Value == null) continue;
                var expr = ConstantExpr(constant.Value, out var type);
                sb.AppendLine($"            map[\"{EscapeString(constant.Name)}\"] = {ToVariantExpr(expr, type)};");
            }
            sb.AppendLine("            ret = VariantUtils.CreateFrom(map); return true;");
            sb.AppendLine("        }");
            seenStatic.Clear();
            foreach (var fn in staticMethods)
            {
                var safe = SanitizeId(fn.Name);
                if (!seenStatic.Add(safe)) continue;
                sb.AppendLine($"        if (method == __sn_{safe})");
                sb.AppendLine("        {");
                var callArgs = new List<string>();
                for (int i = 0; i < fn.Params.Count; i++)
                {
                    var pt = MapCsType(fn.Params[i].Type);
                    callArgs.Add($"args.Count > {i} ? {FromNativeVariantExpr($"args[{i}]", pt)} : {DefaultValueExpr(pt)}");
                }
                if (IsVoidReturn(fn))
                {
                    sb.AppendLine($"            {SanitizeMethodId(fn.Name)}({string.Join(", ", callArgs)});");
                    sb.AppendLine("            ret = default; return true;");
                }
                else
                {
                    var rt = CallResultType(fn);
                    sb.AppendLine($"            var __r = {SanitizeMethodId(fn.Name)}({string.Join(", ", callArgs)});");
                    sb.AppendLine($"            ret = {ToNativeVariantExpr("__r", rt)}; return true;");
                }
                sb.AppendLine("        }");
            }
            sb.AppendLine("        ret = default; return false;");
            sb.AppendLine("    }");
        }

        // HasGodotClassMethod
        sb.AppendLine("    protected override bool HasGodotClassMethod(in godot_string_name method)");
        sb.AppendLine("    {");
        if (implicitReadyOnly)
            sb.AppendLine("        if (method == __gd_ready.Value) return true;");
        seenInst.Clear();
        foreach (var fn in instMethods)
        {
            var safe = SanitizeId(fn.Name);
            if (!seenInst.Add(safe)) continue;
            sb.AppendLine($"        if (method == __dn_{safe}) return true;");
        }
        sb.AppendLine("        return base.HasGodotClassMethod(in method);");
        sb.AppendLine("    }");

        // Property bridge (cached StringNames + Get/Set/Has)
        foreach (var mName in declaredMembers.Keys)
            sb.AppendLine($"    private static readonly GdCachedName __pn_{mName}_cache = new(\"{EscapeString(mName)}\");\n    private static StringName __pn_{mName} => __pn_{mName}_cache.Value;");

        sb.AppendLine("    protected override bool SetGodotClassPropertyValue(in godot_string_name name, in godot_variant value)");
        sb.AppendLine("    {");
        foreach (var mName in declaredMembers.Keys)
            sb.AppendLine($"        if (name == __pn_{mName}) return __gd_set_{mName}(GdValue.FromNativeVariant(value));");
        sb.AppendLine("        return base.SetGodotClassPropertyValue(in name, in value);");
        sb.AppendLine("    }");

        sb.AppendLine("    protected override bool GetGodotClassPropertyValue(in godot_string_name name, out godot_variant value)");
        sb.AppendLine("    {");
        foreach (var (mName, (member, csType)) in declaredMembers)
            sb.AppendLine($"        if (name == __pn_{mName}) {{ value = {ToNativeVariantExpr(ReadProperty(member), csType)}; return true; }}");
        sb.AppendLine("        return base.GetGodotClassPropertyValue(in name, out value);");
        sb.AppendLine("    }");

        sb.AppendLine("    protected override bool HasGodotClassSignal(in godot_string_name signal)");
        sb.AppendLine("    {");
        foreach (var sig in s.Signals)
            sb.AppendLine($"        if (signal == __sig_{sig.Name}) return true;");
        sb.AppendLine("        return base.HasGodotClassSignal(in signal);");
        sb.AppendLine("    }");

        // GetGodotMethodList
        sb.AppendLine("    internal new static List<global::Godot.Bridge.MethodInfo> GetGodotMethodList()");
        sb.AppendLine("    {");
        sb.AppendLine($"        var list = new List<global::Godot.Bridge.MethodInfo>({userMethods.Count});");
        foreach (var fn in userMethods)
        {
            var flags = fn.IsStatic ? "(MethodFlags.Normal | MethodFlags.Static)" : "MethodFlags.Normal";
            if (fn.Vararg) flags += " | MethodFlags.Vararg";
            var defaults = new List<string>();
            foreach (var op in fn.Ops.Where(o => o.Op == "assign_default_param"))
            {
                var value = op.Source?.Mode == "constant" ? fn.Constants.FirstOrDefault(c => c.Slot == op.Source.Slot)?.Value : null;
                defaults.Add(value == null ? "default" : ToVariantExpr(ConstantExpr(value, out var type), type));
            }
            var defaultList = defaults.Count == 0 ? "null" : $"new List<Variant> {{ {string.Join(", ", defaults)} }}";
            var retVType = MapVariantTypeForGdir(fn.ReturnType);
            var argList = fn.Params.Count == 0
                ? "null"
                : "new List<global::Godot.Bridge.PropertyInfo> { " + string.Join(", ", fn.Params.Select(p =>
                    $"new global::Godot.Bridge.PropertyInfo(Variant.Type.{MapVariantTypeForGdir(p.Type)}, \"{EscapeString(p.Name)}\", PropertyHint.None, \"\", PropertyUsageFlags.Default, false)")) + " }";
            sb.AppendLine($"        list.Add(new global::Godot.Bridge.MethodInfo(\"{EscapeString(fn.Name)}\", new global::Godot.Bridge.PropertyInfo(Variant.Type.{retVType}, \"\", PropertyHint.None, \"\", PropertyUsageFlags.Default, false), {flags}, {argList}, {defaultList}));");
        }
        sb.AppendLine("        return list;");
        sb.AppendLine("    }");

        // GetGodotPropertyList
        sb.AppendLine("    internal new static List<global::Godot.Bridge.PropertyInfo> GetGodotPropertyList()");
        sb.AppendLine("    {");
        sb.AppendLine($"        var list = new List<global::Godot.Bridge.PropertyInfo>({declaredMembers.Count});");
        foreach (var (mName, (m, _)) in declaredMembers)
        {
            var vtype = MapVariantTypeForGdir(m.Type);
            var usage = m.Exported ? "(PropertyUsageFlags.Default | PropertyUsageFlags.ScriptVariable)" : "PropertyUsageFlags.ScriptVariable";
            sb.AppendLine($"        list.Add(new global::Godot.Bridge.PropertyInfo(Variant.Type.{vtype}, __pn_{mName}, (PropertyHint){m.Hint}, \"{EscapeString(m.HintString)}\", {usage}, {(m.Exported ? "true" : "false")}));");
        }
        sb.AppendLine("        return list;");
        sb.AppendLine("    }");

        // GetGodotSignalList
        sb.AppendLine("    internal new static List<global::Godot.Bridge.MethodInfo> GetGodotSignalList()");
        sb.AppendLine("    {");
        sb.AppendLine($"        var list = new List<global::Godot.Bridge.MethodInfo>({s.Signals.Count});");
        foreach (var sig in s.Signals)
        {
            var argList = sig.Args.Count == 0
                ? "null"
                : "new List<global::Godot.Bridge.PropertyInfo> { " + string.Join(", ", sig.Args.Select(a =>
                    $"new global::Godot.Bridge.PropertyInfo(Variant.Type.{MapVariantTypeEnum(a.Type)}, \"{EscapeString(a.Name)}\", PropertyHint.None, \"\", PropertyUsageFlags.Default, false)")) + " }";
            sb.AppendLine($"        list.Add(new global::Godot.Bridge.MethodInfo(__sig_{sig.Name}, new global::Godot.Bridge.PropertyInfo(Variant.Type.Nil, \"\", PropertyHint.None, \"\", PropertyUsageFlags.Default, false), MethodFlags.Normal, {argList}, null));");
        }
        sb.AppendLine("        return list;");
        sb.AppendLine("    }");
    }

    private string ConstantExpr(GdirVariant cv, out string csType)
    {
        switch (cv.Type)
        {
            case "Nil":
                csType = "GdValue";
                return "GdValue.Nil";
            case "bool":
                csType = "bool";
                return cv.Value is { } bv && bv.GetBoolean() ? "true" : "false";
            case "int":
                csType = "long";
                return $"{(cv.Value is { } iv ? iv.GetInt64() : 0L)}L";
            case "float":
                csType = "double";
                return FormatDouble(cv.Value is { } fv ? fv.GetDouble() : 0.0);
            case "String":
                csType = "string";
                return $"\"{EscapeString(cv.Value is { } sv ? sv.GetString() ?? "" : "")}\"";
            case "StringName":
                csType = "global::Godot.StringName";
                return $"new global::Godot.StringName(\"{EscapeString(cv.Value is { } sn ? sn.GetString() ?? "" : "")}\")";
            case "NodePath":
                csType = "global::Godot.NodePath";
                return $"new global::Godot.NodePath(\"{EscapeString(cv.Value is { } np ? np.GetString() ?? "" : "")}\")";
            case "Vector2":
                csType = "global::Godot.Vector2";
                if (cv.Value is { ValueKind: JsonValueKind.Array } v2 && v2.GetArrayLength() == 2)
                    return $"new global::Godot.Vector2({FormatReal(v2[0].GetDouble())}, {FormatReal(v2[1].GetDouble())})";
                return "global::Godot.Vector2.Zero";
            case "Vector2i":
                csType = "global::Godot.Vector2I";
                if (cv.Value is { ValueKind: JsonValueKind.Array } v2i && v2i.GetArrayLength() == 2)
                    return $"new global::Godot.Vector2I({v2i[0].GetInt32()}, {v2i[1].GetInt32()})";
                return "global::Godot.Vector2I.Zero";
            case "Vector3":
                csType = "global::Godot.Vector3";
                if (cv.Value is { ValueKind: JsonValueKind.Array } v3 && v3.GetArrayLength() == 3)
                    return $"new global::Godot.Vector3({FormatReal(v3[0].GetDouble())}, {FormatReal(v3[1].GetDouble())}, {FormatReal(v3[2].GetDouble())})";
                return "global::Godot.Vector3.Zero";
            case "Vector3i":
                csType = "global::Godot.Vector3I";
                if (cv.Value is { ValueKind: JsonValueKind.Array } v3i && v3i.GetArrayLength() == 3)
                    return $"new global::Godot.Vector3I({v3i[0].GetInt32()}, {v3i[1].GetInt32()}, {v3i[2].GetInt32()})";
                return "global::Godot.Vector3I.Zero";
            case "Color":
                csType = "global::Godot.Color";
                if (cv.Value is { ValueKind: JsonValueKind.Array } col && col.GetArrayLength() == 4)
                    return $"new global::Godot.Color({FormatFloat((float)col[0].GetDouble())}, {FormatFloat((float)col[1].GetDouble())}, {FormatFloat((float)col[2].GetDouble())}, {FormatFloat((float)col[3].GetDouble())})";
                return "global::Godot.Colors.Black";
            case "Array":
            {
                csType = "global::Godot.Collections.Array";
                var elems = new List<string>();
                if (cv.Value is { ValueKind: JsonValueKind.Array } arr)
                {
                    foreach (var el in arr.EnumerateArray())
                    {
                        var ev = el.Deserialize<GdirVariant>();
                        if (ev != null)
                        {
                            var expr = ConstantExpr(ev, out var et);
                            elems.Add(ConvertExpr(expr, et, "GdValue"));
                        }
                    }
                }
                var args = elems.Count > 0 ? ", " + string.Join(", ", elems) : "";
                return $"GdRuntime.MakeConstArray((Variant.Type){cv.ElementBuiltin}, \"{EscapeString(cv.ElementClass)}\"{args})";
            }
            case "Dictionary":
            {
                csType = "global::Godot.Collections.Dictionary";
                var kvArgs = new List<string>();
                if (cv.Value is { ValueKind: JsonValueKind.Array } pairs)
                {
                    foreach (var pair in pairs.EnumerateArray())
                    {
                        if (pair.TryGetProperty("k", out var kEl) && pair.TryGetProperty("v", out var vEl))
                        {
                            var kv = kEl.Deserialize<GdirVariant>();
                            var vv = vEl.Deserialize<GdirVariant>();
                            if (kv != null && vv != null)
                            {
                                var ke = ConstantExpr(kv, out var kt);
                                var ve = ConstantExpr(vv, out var vt);
                                kvArgs.Add(ConvertExpr(ke, kt, "GdValue"));
                                kvArgs.Add(ConvertExpr(ve, vt, "GdValue"));
                            }
                        }
                    }
                }
                return kvArgs.Count == 0
                    ? "GdRuntime.MakeConstDict()"
                    : $"GdRuntime.MakeConstDict({string.Join(", ", kvArgs)})";
            }
            case "Callable" when !string.IsNullOrEmpty(cv.Name):
                csType = "GdValue";
                return $"GdNativeBridge.UtilityCallable(\"{EscapeString(cv.Name)}\")";
            case "Object":
                if (cv.Kind == "resource" && !string.IsNullOrEmpty(cv.Path))
                {
                    csType = "global::Godot.Resource";
                    return $"global::Godot.ResourceLoader.Load(\"{EscapeString(cv.Path)}\")";
                }
                if (cv.Kind == "gdscript" && !string.IsNullOrEmpty(cv.ScriptKey) &&
                    _classesByKey.TryGetValue(cv.ScriptKey, out var scriptCls))
                {
                    csType = "GdValue";
                    return $"GdValue.FromClassRef({scriptCls.CsClassName}.__GdClassRef)";
                }
                if (cv.Kind == "gdscript" && !string.IsNullOrEmpty(cv.ScriptPath))
                {
                    csType = "GdValue";
                    return $"GdValue.From(global::Godot.ResourceLoader.Load<global::Godot.Script>(\"{EscapeString(cv.ScriptPath)}\"))";
                }
                if (cv.Kind == "object" && !string.IsNullOrEmpty(cv.Class))
                {
                    csType = "GdValue";
                    return $"GdRuntime.GetGlobal(\"{EscapeString(cv.Class)}\")";
                }
                if (cv.Kind == "native_class")
                {
                    var nCls = cv.Name ?? cv.Class;
                    if (!string.IsNullOrEmpty(nCls))
                    {
                        csType = "GdValue";
                        return $"GdValue.FromClassRef(GdRuntime.GetNativeClassRef(\"{EscapeString(nCls)}\"))";
                    }
                }
                csType = "GdValue";
                return "GdValue.Nil";
            default:
                csType = "GdValue";
                if (!string.IsNullOrEmpty(cv.Type) && cv.Type != "Nil")
                {
                    var reprLit = cv.Repr != null ? $"\"{EscapeString(cv.Repr)}\"" : "null";
                    return $"GdRuntime.ParseConstVariant(\"{EscapeString(cv.Type)}\", {reprLit})";
                }
                return "GdValue.Nil";
        }
    }

    private string MapCsType(GdirType? t)
    {
        if (t == null || t.Kind == "variant") return "GdValue";
        if (t.Kind == "builtin")
        {
            return t.Builtin switch
            {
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
                "Callable" => "GdValue",
                "Signal" => "global::Godot.Signal",
                _ => "GdValue",
            };
        }
        if (t.Extension) return "global::Godot.GodotObject";
        if (t.Kind == "native" && t.Native is "GDScript" or "Resource") return "GdValue";
        if (t.Kind == "native" && !string.IsNullOrEmpty(t.Native))
            return MapNativeType(t.Native);
        if (t.Kind == "gdscript" && !string.IsNullOrEmpty(t.ScriptKey) && _classesByKey.TryGetValue(t.ScriptKey, out var cls))
            return cls.CsClassName;
        return "GdValue";
    }

    private static readonly Dictionary<string, string> GodotSharpNativeTypes = BuildGodotSharpTypeMap();

    private static Dictionary<string, string> BuildGodotSharpTypeMap()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Object"] = "global::Godot.GodotObject",
            ["JSON"] = "global::Godot.Json",
            ["AABB"] = "global::Godot.Aabb",
            ["RID"] = "global::Godot.Rid",
            ["OS"] = "global::Godot.OS",
            ["IP"] = "global::Godot.IP",
            ["HTTPRequest"] = "global::Godot.HttpRequest",
            ["HTTPClient"] = "global::Godot.HttpClient",
            ["TCPServer"] = "global::Godot.TcpServer",
            ["UDPServer"] = "global::Godot.UdpServer",
            ["AESContext"] = "global::Godot.AesContext",
            ["TLSOptions"] = "global::Godot.TlsOptions",
            ["UPNP"] = "global::Godot.Upnp",
            ["CSGBox3D"] = "global::Godot.CsgBox3D",
            ["CPUParticles2D"] = "global::Godot.CpuParticles2D",
            ["CPUParticles3D"] = "global::Godot.CpuParticles3D",
            ["GPUParticles2D"] = "global::Godot.GpuParticles2D",
            ["GPUParticles3D"] = "global::Godot.GpuParticles3D",
            ["XMLParser"] = "global::Godot.XmlParser",
            ["ZIPReader"] = "global::Godot.ZipReader",
            ["ZIPPacker"] = "global::Godot.ZipPacker",
        };
        return map;
    }

    private static string MapNativeType(string nativeName)
    {
        if (string.IsNullOrEmpty(nativeName)) return "global::Godot.GodotObject";
        if (GodotSharpNativeTypes.TryGetValue(nativeName, out var mapped))
            return mapped;
        return $"global::Godot.{nativeName}";
    }

    private readonly HashSet<GdirFunction> _canSuspend = [];

    private string CallResultType(GdirFunction fn) =>
        _canSuspend.Contains(fn) ? "GdValue" : MapCsType(fn.ReturnType);

    private bool IsVoidReturn(GdirFunction fn) => !_canSuspend.Contains(fn) && (
        fn.Name is "@implicit_new" or "@implicit_ready" or "@static_initializer" or "_init" or "_ready" ||
        (fn.ReturnType?.Kind == "builtin" && fn.ReturnType.Builtin == "Nil" && fn.Ops.All(o => o.Op != "return" || o.ValueAddr == null || o.ValueAddr.Mode is "nil" or "constant")));

    private static string ConvertExpr(string expr, string from, string to)
    {
        if (from == to) return expr;
        if (to == "GdValue")
        {
            if (from is "bool" or "long" or "double" or "string" or "global::Godot.StringName" or "global::Godot.NodePath"
                or "global::Godot.Vector2" or "global::Godot.Vector2I" or "global::Godot.Vector3" or "global::Godot.Vector3I"
                or "global::Godot.Color" or "global::Godot.Collections.Array" or "global::Godot.Collections.Dictionary"
                or "global::Godot.Callable" or "global::Godot.Signal")
                return $"GdValue.From({expr})";
            return $"GdValue.From((global::Godot.GodotObject?){expr})";
        }
        if (from == "GdValue")
        {
            return to switch
            {
                "bool" => $"({expr}).IsTruthy()",
                "long" => $"({expr}).AsLong()",
                "double" => $"({expr}).AsDouble()",
                "string" => $"({expr}).AsString()",
                "global::Godot.StringName" => $"new global::Godot.StringName(({expr}).AsString())",
                "global::Godot.NodePath" => $"new global::Godot.NodePath(({expr}).AsString())",
                "global::Godot.Vector2" => $"({expr}).AsVector2()",
                "global::Godot.Vector2I" => $"({expr}).AsVector2I()",
                "global::Godot.Vector3" => $"({expr}).AsVector3()",
                "global::Godot.Vector3I" => $"({expr}).AsVector3I()",
                "global::Godot.Color" => $"({expr}).AsColor()",
                "global::Godot.Collections.Array" => $"({expr}).AsArray()",
                "global::Godot.Collections.Dictionary" => $"({expr}).AsDictionary()",
                "global::Godot.Callable" => $"({expr}).AsCallable()",
                "global::Godot.Signal" => $"({expr}).AsSignal()",
                _ => $"GdRuntime.AssignObject<{to}>({expr})!",
            };
        }
        if (from == "long" && to == "double") return $"(double)({expr})";
        if (from == "double" && to == "long") return $"(long)({expr})";
        if (to == "bool") return ToBoolExpr(expr, from);
        if (to == "string") return $"GdValue.From({expr}).AsString()";
        if (from is "long" or "double" or "bool" or "string" or "global::Godot.StringName" or "global::Godot.NodePath")
            return ConvertExpr($"GdValue.From({expr})", "GdValue", to);
        return $"({to})({expr})";
    }

    private static string ConvertToContractExpr(string expr, string from, string contractType)
    {
        if (from == contractType) return expr;
        if (contractType == "global::Godot.Variant") return ToVariantExpr(expr, from);
        return ContractEmitter.FromVariantExpr(ToVariantExpr(expr, from), contractType);
    }

    private static string ConvertFromContractExpr(string expr, string contractType, string to)
    {
        if (contractType == to) return expr;
        if (contractType == "global::Godot.Variant")
        {
            if (to == "GdValue") return $"GdValue.FromVariant({expr})";
            return ConvertExpr($"GdValue.FromVariant({expr})", "GdValue", to);
        }
        return ConvertExpr($"GdValue.FromVariant({ToVariantExpr(expr, contractType)})", "GdValue", to);
    }

    private static string ToBoolExpr(string expr, string type) => type switch
    {
        "bool" => expr,
        "long" => $"({expr} != 0L)",
        "double" => $"({expr} != 0.0)",
        "string" => $"!string.IsNullOrEmpty({expr})",
        "GdValue" => $"({expr}).IsTruthy()",
        "global::Godot.Collections.Array" or "global::Godot.Collections.Dictionary" => $"({expr} is {{ Count: > 0 }})",
        _ => $"({expr} != null)",
    };

    private static string ToVariantExpr(string expr, string type) => type switch
    {
        "GdValue" => $"({expr}).ToVariant()",
        "global::Godot.Variant" => expr,
        _ => $"global::Godot.Variant.From({expr})",
    };

    private static string FromNativeVariantExpr(string expr, string csType) => csType switch
    {
        "GdValue" => $"GdValue.FromNativeVariant({expr})",
        "bool" => $"VariantUtils.ConvertToBool({expr})",
        "long" => $"VariantUtils.ConvertToInt64({expr})",
        "double" => $"VariantUtils.ConvertToFloat64({expr})",
        "string" => $"VariantUtils.ConvertToString({expr})",
        "global::Godot.StringName" => $"VariantUtils.ConvertToStringName({expr})",
        "global::Godot.NodePath" => $"VariantUtils.ConvertToNodePath({expr})",
        "global::Godot.Vector2" => $"VariantUtils.ConvertToVector2({expr})",
        "global::Godot.Vector2I" => $"VariantUtils.ConvertToVector2I({expr})",
        "global::Godot.Vector3" => $"VariantUtils.ConvertToVector3({expr})",
        "global::Godot.Vector3I" => $"VariantUtils.ConvertToVector3I({expr})",
        "global::Godot.Color" => $"VariantUtils.ConvertToColor({expr})",
        "global::Godot.Collections.Array" => $"VariantUtils.ConvertToArray({expr})",
        "global::Godot.Collections.Dictionary" => $"VariantUtils.ConvertToDictionary({expr})",
        "global::Godot.Callable" => $"VariantUtils.ConvertToCallable({expr})",
        "global::Godot.Signal" => $"VariantUtils.ConvertToSignal({expr})",
        _ => $"({csType})VariantUtils.ConvertToGodotObject({expr})",
    };

    private static string ToNativeVariantExpr(string expr, string csType) => csType switch
    {
        "GdValue" => $"({expr}).ToNativeVariant()",
        _ => $"VariantUtils.CreateFrom({expr})",
    };

    private static string DefaultValueExpr(string csType, GdirType? type)
    {
        if (type?.Elements is not { Count: > 0 } elements || csType != $"global::Godot.Collections.{type.Builtin}")
            return DefaultValueExpr(csType);
        var args = Enumerable.Range(0, type.Builtin == "Dictionary" ? 2 : 1).Select(index =>
        {
            var (variant, cls) = DescribeContainerType(elements.ElementAtOrDefault(index));
            return $"global::Godot.Variant.Type.{variant}, \"{EscapeString(cls)}\"";
        });
        return $"GdRuntime.ConstructTyped{type.Builtin}({string.Join(", ", args)}, [])";
    }

    private static string DefaultValueExpr(string csType) => csType switch
    {
        "GdValue" => "GdValue.Nil",
        "bool" => "false",
        "long" => "0L",
        "double" => "0.0",
        "string" => "\"\"",
        "global::Godot.Collections.Array" => "new global::Godot.Collections.Array()",
        "global::Godot.Collections.Dictionary" => "new global::Godot.Collections.Dictionary()",
        _ => "default!",
    };

    private static string MapVariantTypeForGdir(GdirType? t)
    {
        if (t == null || t.Kind == "variant") return "Nil";
        if (t.Kind == "builtin") return MapVariantTypeEnum(t.Builtin ?? "Nil");
        return "Object";
    }

    private static string MapVariantTypeEnum(string gdType) => gdType switch
    {
        "bool" => "Bool",
        "int" => "Int",
        "float" => "Float",
        "String" => "String",
        "StringName" => "StringName",
        "NodePath" => "NodePath",
        "Vector2" => "Vector2",
        "Vector2i" => "Vector2I",
        "Rect2" => "Rect2",
        "Rect2i" => "Rect2I",
        "Vector3" => "Vector3",
        "Vector3i" => "Vector3I",
        "Transform2D" => "Transform2D",
        "Vector4" => "Vector4",
        "Vector4i" => "Vector4I",
        "Plane" => "Plane",
        "Quaternion" => "Quaternion",
        "AABB" => "Aabb",
        "Basis" => "Basis",
        "Transform3D" => "Transform3D",
        "Projection" => "Projection",
        "Color" => "Color",
        "RID" => "Rid",
        "Object" => "Object",
        "Callable" => "Callable",
        "Signal" => "Signal",
        "Dictionary" => "Dictionary",
        "Array" => "Array",
        "PackedByteArray" => "PackedByteArray",
        "PackedInt32Array" => "PackedInt32Array",
        "PackedInt64Array" => "PackedInt64Array",
        "PackedFloat32Array" => "PackedFloat32Array",
        "PackedFloat64Array" => "PackedFloat64Array",
        "PackedStringArray" => "PackedStringArray",
        "PackedVector2Array" => "PackedVector2Array",
        "PackedVector3Array" => "PackedVector3Array",
        "PackedColorArray" => "PackedColorArray",
        "PackedVector4Array" => "PackedVector4Array",
        _ => "Nil",
    };

    private static string DeriveNameFromPath(string path)
    {
        var clean = path.Replace("res://", "", StringComparison.Ordinal);
        if (clean.Contains("::")) clean = clean[..clean.IndexOf("::", StringComparison.Ordinal)];
        var file = Path.GetFileNameWithoutExtension(clean);
        return GdContractParser.ToPascalCase(file);
    }

    private static string SanitizeId(string id)
    {
        var sb = new StringBuilder(id.Length);
        foreach (char c in id) sb.Append(char.IsLetterOrDigit(c) || c == '_' ? c : '_');
        if (sb.Length == 0 || char.IsDigit(sb[0])) sb.Insert(0, '_');
        return sb.ToString();
    }

    private static string SanitizeMethodId(string name) => name switch
    {
        "new" or "base" or "object" or "string" or "params" or "ref" or "out" or "in" or "event" or "class" => "@" + name,
        _ => SanitizeId(name),
    };

    private static string EscapeString(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
    private static string FormatDouble(double d) => double.IsNaN(d) ? "double.NaN" : double.IsPositiveInfinity(d) ? "double.PositiveInfinity" : double.IsNegativeInfinity(d) ? "double.NegativeInfinity" : d.ToString("R", CultureInfo.InvariantCulture) + (d.ToString("R", CultureInfo.InvariantCulture).Contains('.') || d.ToString("R", CultureInfo.InvariantCulture).Contains('E') ? "" : ".0");
    private string FormatReal(double d) => DoublePrecision ? FormatDouble(d) : FormatFloat((float)d);
    private static string FormatFloat(float f) => f.ToString("R", CultureInfo.InvariantCulture) + "f";

    private delegate string AddrResolver(GdirAddress addr, out string csType);

    private sealed class ForFrame(bool isRange, GdirType? iterType, GdirType? listType)
    {
        public bool IsRange { get; } = isRange;
        public GdirType? IterType { get; } = iterType;
        public GdirType? ListType { get; } = listType;
        public string FromExpr { get; set; } = "0L";
        public string ToExpr { get; set; } = "0L";
        public string StepExpr { get; set; } = "1L";
        public string ListExpr { get; set; } = "GdValue.Nil";
        public string ListCsType { get; set; } = "GdValue";
    }
}
