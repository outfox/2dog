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
        ["name"] = "Name",
        ["modulate"] = "Modulate",
        ["self_modulate"] = "SelfModulate",
        ["z_index"] = "ZIndex",
        ["velocity"] = "Velocity",
        ["text"] = "Text",
        ["process_mode"] = "ProcessMode",
    };

    private static readonly Dictionary<string, (string CsName, bool IsVoid)> KnownNativeMethodMap = new(StringComparer.Ordinal)
    {
        ["emit_signal"] = ("EmitSignal", false),
        ["queue_free"] = ("QueueFree", true),
        ["free"] = ("Free", true),
        ["add_child"] = ("AddChild", true),
        ["remove_child"] = ("RemoveChild", true),
        ["get_node"] = ("GetNode", false),
        ["get_parent"] = ("GetParent", false),
        ["get_tree"] = ("GetTree", false),
        ["get_position"] = ("GetPosition", false),
        ["set_position"] = ("SetPosition", true),
        ["store_string"] = ("StoreString", false),
        ["store_line"] = ("StoreLine", false),
        ["get_as_text"] = ("GetAsText", false),
        ["flush"] = ("Flush", true),
        ["close"] = ("Close", true),
        ["connect"] = ("Connect", false),
        ["call"] = ("Call", false),
        ["get"] = ("Get", false),
        ["set"] = ("Set", true),
    };

    private readonly GdirDocument _doc;
    private readonly string _ns;
    private readonly string _projectDir;
    private readonly string _outputDir;
    private readonly Dictionary<string, CompiledClassInfo> _classesByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CompiledClassInfo> _classesByGlobal = new(StringComparer.Ordinal);
    private readonly List<string> _diagnostics = [];

    public IReadOnlyList<string> Diagnostics => _diagnostics;

    private sealed record CompiledClassInfo(
        GdirScript Script,
        string CsClassName,
        string BaseCsType,
        bool IsRoot,
        string? ContractInterfaceName);

    public CSharpCompiler(GdirDocument doc, string ns, string projectDir, string outputDir)
    {
        _doc = doc;
        _ns = ns;
        _projectDir = Path.GetFullPath(projectDir);
        _outputDir = outputDir;
    }

    public int Compile()
    {
        Directory.CreateDirectory(_outputDir);

        // 1. Assign unique C# class names (flattening inner classes so ScriptManagerBridge registers them).
        var usedNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in _doc.Scripts)
        {
            bool isRoot = string.IsNullOrEmpty(s.OwnerKey);
            string rawName;
            if (!string.IsNullOrEmpty(s.GlobalName))
                rawName = s.GlobalName;
            else if (!isRoot && !string.IsNullOrEmpty(s.LocalName))
                rawName = $"{DeriveNameFromPath(s.OwnerKey)}__{s.LocalName}";
            else
                rawName = DeriveNameFromPath(s.Path.Length > 0 ? s.Path : s.Key);

            var csName = ContractEmitter.Deduplicate(SanitizeId(rawName), usedNames);
            string? iface = isRoot ? "I" + csName : null;
            var info = new CompiledClassInfo(s, csName, "global::Godot.RefCounted", isRoot, iface);
            _classesByKey[s.Key] = info;
            if (!string.IsNullOrEmpty(s.GlobalName))
                _classesByGlobal[s.GlobalName] = info;
        }

        // Resolve base C# types now that every compiled class name is known.
        foreach (var key in _classesByKey.Keys.ToList())
        {
            var info = _classesByKey[key];
            var s = info.Script;
            string baseCs;
            if (!string.IsNullOrEmpty(s.BaseScriptKey) && _classesByKey.TryGetValue(s.BaseScriptKey, out var baseCls))
                baseCs = baseCls.CsClassName;
            else
                baseCs = MapNativeType(string.IsNullOrEmpty(s.NativeBase) ? "RefCounted" : s.NativeBase);
            _classesByKey[key] = info with { BaseCsType = baseCs };
        }

        // 2. Emit M1 contracts for every root script (with proxies still registered for fallback/interpreted objects).
        var contractScripts = new List<GdContractParser.ContractScript>();
        foreach (var info in _classesByKey.Values.Where(c => c.IsRoot))
            contractScripts.Add(BuildContractModel(info));
        ContractEmitter.EmitContracts(contractScripts, _ns, _outputDir, emitRegistrationModuleInitializer: false);

        // 3. Emit each compiled GDScript class.
        var registeredScriptTypes = new List<string>();
        var staticResetTypes = new List<string>();
        var contractProxies = new List<(string Iface, string Proxy)>();

        foreach (var info in _classesByKey.Values)
        {
            var csCode = EmitClass(info, out bool hasStaticInit);
            File.WriteAllText(Path.Combine(_outputDir, $"{info.CsClassName}.Compiled.g.cs"), csCode);
            if (info.IsRoot && !string.IsNullOrEmpty(info.Script.Path))
                registeredScriptTypes.Add($"typeof({info.CsClassName})");
            if (hasStaticInit)
                staticResetTypes.Add(info.CsClassName);
            if (info.IsRoot && info.ContractInterfaceName != null)
                contractProxies.Add((info.ContractInterfaceName, info.CsClassName + "Proxy"));
        }

        // 4. Emit assembly-level registration (AssemblyHasScriptsAttribute, metadata tag, ModuleInitializer).
        EmitAssemblyGlue(registeredScriptTypes, staticResetTypes, contractProxies);
        return 0;
    }

    private GdContractParser.ContractScript BuildContractModel(CompiledClassInfo info)
    {
        var s = info.Script;
        var props = new List<GdContractParser.ContractProperty>();
        foreach (var m in s.Members)
        {
            if (m.Name.StartsWith('_')) continue;
            props.Add(new(m.Name, GdContractParser.ToPascalCase(m.Name), MapContractType(m.Type), m.Exported));
        }

        var signals = new List<GdContractParser.ContractSignal>();
        foreach (var sig in s.Signals)
        {
            var args = sig.Args.Select(a => (a.Name, GdContractParser.MapGdTypeNameToCs(a.Type))).ToList();
            signals.Add(new(sig.Name, GdContractParser.ToPascalCase(sig.Name), args));
        }

        var methods = new List<GdContractParser.ContractMethod>();
        foreach (var fn in s.Functions)
        {
            if (fn.IsStatic || fn.Name.StartsWith('@') || fn.Name.StartsWith('_') || fn.Name == "<anonymous lambda>")
                continue;
            var prms = fn.Params.Select(p => (p.Name, MapContractType(p.Type), p.Optional)).ToList();
            var ret = IsVoidReturn(fn) ? "void" : MapContractType(fn.ReturnType, isReturn: true);
            methods.Add(new(fn.Name, GdContractParser.ToPascalCase(fn.Name), ret, prms, fn.IsStatic));
        }

        return new(s.Path, info.CsClassName, s.NativeBase, props, signals, methods);
    }

    private void EmitAssemblyGlue(
        List<string> registeredTypes,
        List<string> staticResetTypes,
        List<(string Iface, string Proxy)> contractProxies)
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
        sb.AppendLine();
        sb.AppendLine("internal static class GdScriptCompiledAssemblyInit");
        sb.AppendLine("{");
        sb.AppendLine("    [ModuleInitializer]");
        sb.AppendLine("    internal static void Initialize()");
        sb.AppendLine("    {");
        foreach (var (iface, proxy) in contractProxies)
            sb.AppendLine($"        GdScriptRuntime.RegisterProxy<{iface}>(static obj => new {proxy}(obj));");
        foreach (var t in staticResetTypes)
            sb.AppendLine($"        GdScriptRuntime.RegisterStaticReset({t}.__GdResetStatics);");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        File.WriteAllText(Path.Combine(_outputDir, "GdScriptCompiled.Assembly.g.cs"), sb.ToString());
    }

    private string EmitClass(CompiledClassInfo info, out bool hasStaticInit)
    {
        var s = info.Script;
        var sb = new StringBuilder();
        var callSites = new List<(string FieldName, string MethodName)>();
        var lambdasById = new Dictionary<int, GdirFunction>();
        foreach (var fn in s.Functions)
        {
            if (fn.Name == "<anonymous lambda>" && fn.Id != 0)
                lambdasById[fn.Id] = fn;
        }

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
        sb.AppendLine("using twodog.GdScript;");
        sb.AppendLine();
        sb.AppendLine($"namespace {_ns};");
        sb.AppendLine();

        if (info.IsRoot && !string.IsNullOrEmpty(s.Path))
            sb.AppendLine($"[global::Godot.ScriptPathAttribute(\"{EscapeString(s.Path)}\")]");

        var interfaces = new List<string> { "IGdDynamicDispatch" };
        if (info.ContractInterfaceName != null)
            interfaces.Add(info.ContractInterfaceName);

        sb.AppendLine($"public partial class {info.CsClassName} : {info.BaseCsType}, {string.Join(", ", interfaces)}");
        sb.AppendLine("{");

        if (info.ContractInterfaceName != null)
            sb.AppendLine("    GodotObject IGdScriptContract.Target => this;");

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
            sb.AppendLine($"    private static readonly StringName __sig_{sig.Name} = \"{EscapeString(sig.Name)}\";");

        // Constructor calling @implicit_new (and parameterless _init if defined).
        var implicitNew = s.Functions.FirstOrDefault(f => f.Name == "@implicit_new");
        var implicitReady = s.Functions.FirstOrDefault(f => f.Name == "@implicit_ready");
        var staticInit = s.Functions.FirstOrDefault(f => f.Name == "@static_initializer");
        var userInit = s.Functions.FirstOrDefault(f => f.Name == "_init");
        hasStaticInit = staticInit != null || s.StaticVars.Count > 0;

        sb.AppendLine($"    public {info.CsClassName}()");
        sb.AppendLine("    {");
        if (implicitNew != null)
            sb.AppendLine("        __gd_implicit_new();");
        if (userInit != null && userInit.Params.All(p => p.Optional))
        {
            var defArgs = string.Join(", ", userInit.Params.Select(p => DefaultValueExpr(MapCsType(p.Type))));
            sb.AppendLine($"        _init({defArgs});");
        }
        sb.AppendLine("    }");

        if (userInit != null && userInit.Params.Count > 0)
        {
            var ctorParams = string.Join(", ", userInit.Params.Select(p => $"{MapCsType(p.Type)} @{p.Name}"));
            var callArgs = string.Join(", ", userInit.Params.Select(p => $"@{p.Name}"));
            sb.AppendLine($"    public {info.CsClassName}({ctorParams})");
            sb.AppendLine("    {");
            if (implicitNew != null)
                sb.AppendLine("        __gd_implicit_new();");
            sb.AppendLine($"        _init({callArgs});");
            sb.AppendLine("    }");
        }

        if (hasStaticInit)
        {
            sb.AppendLine($"    static {info.CsClassName}() => __GdResetStatics();");
            sb.AppendLine("    public static void __GdResetStatics()");
            sb.AppendLine("    {");
            foreach (var sv in s.StaticVars)
                sb.AppendLine($"        @{sv.Name} = {DefaultValueExpr(MapCsType(sv.Type))};");
            if (staticInit != null)
                sb.AppendLine("        __gd_static_initializer();");
            sb.AppendLine("    }");
        }

        // Emit all functions (methods, @implicit_new, @implicit_ready, @static_initializer, lambdas).
        var userMethods = new List<GdirFunction>();
        var userReady = s.Functions.FirstOrDefault(f => f.Name == "_ready");

        foreach (var fn in s.Functions)
        {
            if (fn.Name == "<anonymous lambda>")
            {
                EmitFunction(sb, info, fn, $"__gd_lambda_{fn.Id}", isPrivate: true, isOverride: false, memberByIndex, callSites, lambdasById);
                continue;
            }
            if (fn.Name == "@implicit_new")
            {
                EmitFunction(sb, info, fn, "__gd_implicit_new", isPrivate: true, isOverride: false, memberByIndex, callSites, lambdasById);
                continue;
            }
            if (fn.Name == "@implicit_ready")
            {
                EmitFunction(sb, info, fn, "__gd_implicit_ready", isPrivate: true, isOverride: false, memberByIndex, callSites, lambdasById);
                continue;
            }
            if (fn.Name == "@static_initializer")
            {
                EmitFunction(sb, info, fn, "__gd_static_initializer", isPrivate: true, isOverride: false, memberByIndex, callSites, lambdasById);
                continue;
            }
            userMethods.Add(fn);
            EmitFunction(sb, info, fn, fn.Name, isPrivate: false, isOverride: false, memberByIndex, callSites, lambdasById);
        }

        // Hook _Ready() when @onready or _ready() exists on a Node subclass.
        if (implicitReady != null || userReady != null)
        {
            sb.AppendLine("    public override void _Ready()");
            sb.AppendLine("    {");
            if (implicitReady != null) sb.AppendLine("        __gd_implicit_ready();");
            if (userReady != null) sb.AppendLine("        _ready();");
            sb.AppendLine("    }");
        }

        // Emit M1 explicit interface implementation so compiled classes directly satisfy I<ClassName>.
        if (info.ContractInterfaceName != null)
            EmitContractImplementation(sb, info, declaredMembers, userMethods);

        // Emit IGdDynamicDispatch for fast AOT-safe inline-cached dynamic calls between compiled GDScript classes.
        EmitDynamicDispatch(sb, info, declaredMembers, userMethods);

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
            foreach (var op in fn.Ops)
            {
                if (op.Op is "call_native_static" or "call_native_static_validated")
                {
                    var clsName = op.ClassField?.ValueKind == JsonValueKind.String ? op.ClassField.Value.GetString() : null;
                    if (clsName != null && LifetimeSensitiveNativeTypes.Contains(clsName) && flagged.Add(clsName))
                    {
                        _diagnostics.Add(
                            $"warning TDGD001: {s.Path}: compiled script uses '{clsName}' under GC lifetime; call close()/flush() explicitly.");
                    }
                }
            }
        }
    }

    private void EmitFunction(
        StringBuilder sb,
        CompiledClassInfo info,
        GdirFunction fn,
        string methodName,
        bool isPrivate,
        bool isOverride,
        Dictionary<int, (string Name, string CsType, GdirType? GdType)> memberByIndex,
        List<(string FieldName, string MethodName)> callSites,
        Dictionary<int, GdirFunction> lambdasById)
    {
        var s = info.Script;
        var retCs = IsVoidReturn(fn) ? "void" : MapCsType(fn.ReturnType);
        bool isVoid = retCs == "void";

        // Map parameter slots, local slots, constant slots, and temporary slots.
        var paramBySlot = new Dictionary<long, (string CsVar, string CsType, GdirParam Param)>();
        var localBySlot = new Dictionary<long, (string CsVar, string CsType)>();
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
            var varName = $"_l{l.Slot}_{SanitizeId(l.Name)}";
            if (!usedVarNames.Add(varName)) varName += $"_{localBySlot.Count}";
            localBySlot[l.Slot] = (varName, csType);
        }

        // Collect all temporary (slot, csType) pairs referenced in ops so reused temp slots never clash.
        var tempDecls = new Dictionary<(long Slot, string CsType), string>();
        void RegisterAddr(GdirAddress? a)
        {
            if (a == null || a.Mode != "temp") return;
            var t = MapCsType(a.Type);
            var key = (a.Slot, t);
            if (!tempDecls.ContainsKey(key))
                tempDecls[key] = $"_t{a.Slot}_{tempDecls.Count}";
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
        var ovr = isOverride ? " override" : "";
        var safeMethod = SanitizeMethodId(methodName);
        sb.AppendLine($"    {vis}{stat}{ovr} {retCs} {safeMethod}({string.Join(", ", paramDecls)})");
        sb.AppendLine("    {");

        foreach (var (_, (varName, csType)) in localBySlot)
            sb.AppendLine($"        {csType} {varName} = {DefaultValueExpr(csType)};");
        foreach (var ((_, csType), varName) in tempDecls)
            sb.AppendLine($"        {csType} {varName} = {DefaultValueExpr(csType)};");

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
                    if (localBySlot.TryGetValue(a.Slot, out var lv))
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
            if (string.IsNullOrEmpty(s.Path) || !s.Path.StartsWith("res://", StringComparison.Ordinal))
                return "";
            return Path.Combine(_projectDir, s.Path["res://".Length..].Replace('/', Path.DirectorySeparatorChar));
        }

        var sourceFile = ResolveSourceFilePath();
        var indent = 2;
        string Ind() => new string(' ', indent * 4);

        var shortCircuitStack = new Stack<string>();
        var ternaryStack = new Stack<(GdirAddress Target, string TargetExpr, string TargetType)>();
        var forStack = new Stack<ForFrame>();
        int tmpCounter = 0;

        bool inParametersSection = false;

        foreach (var op in fn.Ops)
        {
            switch (op.Op)
            {
                case "start_parameters":
                    inParametersSection = true;
                    break;
                case "end_parameters":
                    inParametersSection = false;
                    break;
                case "assign_default_param":
                    // Default parameters are handled via overloads / bridge dispatch; skip inside direct typed body.
                    if (!inParametersSection && op.Target != null && op.Source != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        var src = AddrExpr(op.Source, out var st);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(src, st, dt)};");
                    }
                    break;
                case "line":
                    if (op.Line > 0 && !string.IsNullOrEmpty(sourceFile))
                        sb.AppendLine($"#line {op.Line} \"{EscapeString(sourceFile)}\"");
                    break;
                case "start_block":
                case "end_block":
                case "jump_if_shared":
                case "end_jump_if_shared":
                case "breakpoint":
                    break;
                case "clear_address":
                    if (op.Addr != null && op.Addr.Mode is "local" or "temp")
                    {
                        var dst = AddrExpr(op.Addr, out var dt);
                        sb.AppendLine($"{Ind()}{dst} = {DefaultValueExpr(dt)};");
                    }
                    break;
                case "assign":
                case "assign_conv":
                    if (op.Target != null && op.Source != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        var src = AddrExpr(op.Source, out var st);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(src, st, dt)};");
                    }
                    break;
                case "assign_null":
                    if (op.Target != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        sb.AppendLine($"{Ind()}{dst} = {DefaultValueExpr(dt)};");
                    }
                    break;
                case "assign_true":
                    if (op.Target != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr("true", "bool", dt)};");
                    }
                    break;
                case "assign_false":
                    if (op.Target != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr("false", "bool", dt)};");
                    }
                    break;
                case "type_adjust":
                    break;
                case "unary":
                    if (op.Target != null && op.Left != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        var l = AddrExpr(op.Left, out var lt);
                        var expr = EmitUnary(op.Operator ?? "", l, lt, out var rt);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(expr, rt, dt)};");
                    }
                    break;
                case "binary":
                    if (op.Target != null && op.Left != null && op.Right != null)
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
                        var mType = LookupMemberType(s, op.Name);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr($"this.@{op.Name}", mType, dt)};");
                    }
                    break;
                case "set_member":
                    if (op.ValueAddr != null && op.Name != null)
                    {
                        var v = AddrExpr(op.ValueAddr, out var vt);
                        var mType = LookupMemberType(s, op.Name);
                        sb.AppendLine($"{Ind()}this.@{op.Name} = {ConvertExpr(v, vt, mType)};");
                    }
                    break;
                case "get_named":
                    if (op.Target != null && op.Source != null && op.Name != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        var src = AddrExpr(op.Source, out var st);
                        var expr = EmitGetNamed(src, st, op.Name, out var rt);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(expr, rt, dt)};");
                    }
                    break;
                case "set_named":
                    if (op.Target != null && op.Source != null && op.Name != null)
                    {
                        var tgt = AddrExpr(op.Target, out var tt);
                        var val = AddrExpr(op.Source, out var vt);
                        EmitSetNamed(sb, Ind(), tgt, tt, op.Name, val, vt);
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
                            sb.AppendLine($"{Ind()}{dst} = {ConvertExpr($"GdValue.FromVariant({src}[{idxInt}])", "GdValue", dt)};");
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
                        var sv = s.StaticVars.FirstOrDefault(v => v.Index == op.IndexInt);
                        if (sv != null)
                            sb.AppendLine($"{Ind()}{dst} = {ConvertExpr($"{info.CsClassName}.@{sv.Name}", MapCsType(sv.Type), dt)};");
                    }
                    break;
                case "set_static":
                    if (op.ValueAddr != null)
                    {
                        var v = AddrExpr(op.ValueAddr, out var vt);
                        var sv = s.StaticVars.FirstOrDefault(x => x.Index == op.IndexInt);
                        if (sv != null)
                            sb.AppendLine($"{Ind()}{info.CsClassName}.@{sv.Name} = {ConvertExpr(v, vt, MapCsType(sv.Type))};");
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
                        var dst = AddrExpr(op.Target, out var dt);
                        var expr = EmitConstructBuiltin(op.Builtin, op.Args ?? [], AddrExpr, out var rt);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(expr, rt, dt)};");
                    }
                    break;
                case "construct_array":
                case "construct_typed_array":
                    if (op.Target != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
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
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(aVar, "global::Godot.Collections.Array", dt)};");
                    }
                    break;
                case "construct_dict":
                case "construct_typed_dict":
                    if (op.Target != null)
                    {
                        var dst = AddrExpr(op.Target, out var dt);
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
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(dVar, "global::Godot.Collections.Dictionary", dt)};");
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
                    EmitSuperCall(sb, Ind(), op, AddrExpr);
                    break;
                case "call":
                case "call_async":
                    EmitCallGeneral(sb, Ind(), info, op, constBySlot, AddrExpr, callSites);
                    break;
                case "lambda":
                    if (op.Target != null && lambdasById.TryGetValue(op.LambdaId, out var lfn))
                    {
                        var dst = AddrExpr(op.Target, out var dt);
                        var capList = (op.Captures ?? []).Select(c =>
                        {
                            var ce = AddrExpr(c, out var ct);
                            return (Expr: ce, Type: ct);
                        }).ToList();
                        var expr = EmitLambdaExpr(lfn, capList);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(expr, "global::Godot.Callable", dt)};");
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
                        var dst = AddrExpr(op.Target, out var dt);
                        var src = AddrExpr(op.Source, out var st);
                        var targetCs = MapCsType(op.Type);
                        sb.AppendLine($"{Ind()}{dst} = {ConvertExpr(ConvertExpr(src, st, targetCs), targetCs, dt)};");
                    }
                    break;
                case "assert":
                    if (op.Test != null)
                    {
                        var test = AddrExpr(op.Test, out var tt);
                        var msg = op.Message != null && op.Message.Mode != "nil"
                            ? ConvertExpr(AddrExpr(op.Message, out var mt), mt, "string")
                            : "\"Assertion failed\"";
                        sb.AppendLine("#if DEBUG");
                        sb.AppendLine($"{Ind()}if (!({ToBoolExpr(test, tt)})) throw new InvalidOperationException({msg});");
                        sb.AppendLine("#endif");
                    }
                    break;
                case "return":
                    if (isVoid)
                    {
                        sb.AppendLine($"{Ind()}return;");
                    }
                    else if (op.ValueAddr != null && op.ValueAddr.Mode != "nil")
                    {
                        var val = AddrExpr(op.ValueAddr, out var vt);
                        sb.AppendLine($"{Ind()}return {ConvertExpr(val, vt, retCs)};");
                    }
                    else
                    {
                        sb.AppendLine($"{Ind()}return {DefaultValueExpr(retCs)};");
                    }
                    break;
            }
        }

        if (!string.IsNullOrEmpty(sourceFile))
            sb.AppendLine("#line default");

        if (!isVoid && (fn.Ops.Count == 0 || fn.Ops[^1].Op != "return"))
            sb.AppendLine($"        return {DefaultValueExpr(retCs)};");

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

        var lambdaParamNames = Enumerable.Range(0, callParamCount).Select(i => $"_la{i}").ToList();
        var callArgs = new List<string>(capDecls);
        for (int i = 0; i < callParamCount; i++)
        {
            var pt = MapCsType(lfn.Params[capCount + i].Type);
            callArgs.Add(ConvertExpr($"GdValue.FromVariant({lambdaParamNames[i]})", "GdValue", pt));
        }

        bool isVoid = IsVoidReturn(lfn);
        var callExpr = $"__gd_lambda_{lfn.Id}({string.Join(", ", callArgs)})";
        if (isVoid)
        {
            var typeArgs = callParamCount == 0 ? "" : "<" + string.Join(", ", Enumerable.Repeat("Variant", callParamCount)) + ">";
            return $"global::Godot.Callable.From{typeArgs}(({string.Join(", ", lambdaParamNames)}) => {callExpr})";
        }
        else
        {
            var retCs = MapCsType(lfn.ReturnType);
            var typeArgs = "<" + string.Join(", ", Enumerable.Repeat("Variant", callParamCount + 1)) + ">";
            return $"global::Godot.Callable.From{typeArgs}(({string.Join(", ", lambdaParamNames)}) => {ToVariantExpr(callExpr, retCs)})";
        }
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
            var spanExpr = gvArgs.Count == 0 ? "ReadOnlySpan<GdValue>.Empty" : $"new GdValue[] {{ {string.Join(", ", gvArgs)} }}";
            directExpr = $"GdRuntime.CallUtility(\"{EscapeString(name)}\", {spanExpr})";
            directType = "GdValue";
        }

        AssignResult(sb, ind, op.Target, directExpr, directType, addr);
    }

    private void EmitCallGdUtility(StringBuilder sb, string ind, GdirOp op, AddrResolver addr)
    {
        var name = op.Name ?? "";
        var args = op.Args ?? [];
        if (name == "len" && args.Count == 1)
        {
            var a0 = addr(args[0], out var t0);
            if (t0 == "global::Godot.Collections.Array") { AssignResult(sb, ind, op.Target, $"(long){a0}.Count", "long", addr); return; }
            if (t0 == "global::Godot.Collections.Dictionary") { AssignResult(sb, ind, op.Target, $"(long){a0}.Count", "long", addr); return; }
            if (t0 == "string") { AssignResult(sb, ind, op.Target, $"(long){a0}.Length", "long", addr); return; }
        }
        var gvArgs = args.Select(a => ConvertExpr(addr(a, out var at), at, "GdValue")).ToList();
        var spanExpr = gvArgs.Count == 0 ? "ReadOnlySpan<GdValue>.Empty" : $"new GdValue[] {{ {string.Join(", ", gvArgs)} }}";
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
                AssignResult(sb, ind, op.Target, $"(long){b}.Length", "long", addr);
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
        var spanExpr = gvArgs.Count == 0 ? "ReadOnlySpan<GdValue>.Empty" : $"new GdValue[] {{ {string.Join(", ", gvArgs)} }}";
        AssignResult(sb, ind, op.Target, $"GdRuntime.CallBuiltinValue({ConvertExpr(b, bt, "GdValue")}, \"{EscapeString(m)}\", {spanExpr})", "GdValue", addr);
    }

    private void EmitCallNativeStatic(StringBuilder sb, string ind, GdirOp op, AddrResolver addr)
    {
        var clsName = op.ClassField?.ValueKind == JsonValueKind.String ? op.ClassField.Value.GetString() ?? "" : "";
        var m = op.Name ?? "";
        var args = op.Args ?? [];
        var gvArgs = args.Select(a => ConvertExpr(addr(a, out var at), at, "GdValue")).ToList();
        var spanExpr = gvArgs.Count == 0 ? "ReadOnlySpan<GdValue>.Empty" : $"new GdValue[] {{ {string.Join(", ", gvArgs)} }}";
        AssignResult(sb, ind, op.Target, $"GdRuntime.CallNativeStatic(\"{EscapeString(clsName)}\", \"{EscapeString(m)}\", {spanExpr})", "GdValue", addr);
    }

    private void EmitCallMethodBind(StringBuilder sb, string ind, GdirOp op, Dictionary<long, GdirVariant> constBySlot, AddrResolver addr)
    {
        if (op.Base == null) return;
        var m = op.Name ?? "";
        var args = op.Args ?? [];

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

        // General GodotObject.Call fallback for method binds.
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
                AssignResult(sb, ind, op.Target, callExpr, MapCsType(targetFn.ReturnType), addr);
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

    private void EmitSuperCall(StringBuilder sb, string ind, GdirOp op, AddrResolver addr)
    {
        var m = op.Name ?? "";
        var args = op.Args ?? [];
        var callArgs = args.Select(a => addr(a, out _)).ToList();
        var callExpr = $"base.{SanitizeMethodId(m)}({string.Join(", ", callArgs)})";
        if (op.Target != null && op.Target.Mode != "nil")
            AssignResult(sb, ind, op.Target, callExpr, "GdValue", addr);
        else
            sb.AppendLine($"{ind}{callExpr};");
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

        // 1. Check for `SomeCompiledClass.new(...)` or `InnerClass.new(...)` on a GDScript constant!
        if (m == "new" && op.Base.Mode == "constant" && constBySlot.TryGetValue(op.Base.Slot, out var cv))
        {
            if (cv.Type == "Object" && cv.Kind == "gdscript" && !string.IsNullOrEmpty(cv.ScriptKey) &&
                _classesByKey.TryGetValue(cv.ScriptKey, out var targetCls))
            {
                var initFn = targetCls.Script.Functions.FirstOrDefault(f => f.Name == "_init");
                var ctorArgs = initFn != null ? BuildMatchedArgs(initFn, args, addr) : [];
                AssignResult(sb, ind, op.Target, $"new {targetCls.CsClassName}({string.Join(", ", ctorArgs)})", targetCls.CsClassName, addr);
                return;
            }
        }

        // 2. Check for static method call on a compiled script constant!
        if (op.Base.Mode == "constant" && constBySlot.TryGetValue(op.Base.Slot, out var scv) &&
            scv.Type == "Object" && scv.Kind == "gdscript" && !string.IsNullOrEmpty(scv.ScriptKey) &&
            _classesByKey.TryGetValue(scv.ScriptKey, out var staticCls))
        {
            var staticFn = staticCls.Script.Functions.FirstOrDefault(f => f.Name == m && f.IsStatic);
            if (staticFn != null)
            {
                var callArgs = BuildMatchedArgs(staticFn, args, addr);
                var callExpr = $"{staticCls.CsClassName}.{SanitizeMethodId(m)}({string.Join(", ", callArgs)})";
                if (IsVoidReturn(staticFn)) sb.AppendLine($"{ind}{callExpr};");
                else AssignResult(sb, ind, op.Target, callExpr, MapCsType(staticFn.ReturnType), addr);
                return;
            }
        }

        // 3. Direct typed call when base has a known compiled GDScript type!
        if (op.Base.Type?.Kind == "gdscript" && !string.IsNullOrEmpty(op.Base.Type.ScriptKey) &&
            _classesByKey.TryGetValue(op.Base.Type.ScriptKey, out var recvCls))
        {
            var directFn = FindMethodInHierarchy(recvCls, m);
            if (directFn != null)
            {
                var b = addr(op.Base, out var bt);
                var recvExpr = bt == recvCls.CsClassName ? b : $"(({recvCls.CsClassName}){ConvertExpr(b, bt, recvCls.CsClassName)})";
                var callArgs = BuildMatchedArgs(directFn, args, addr);
                var callExpr = $"{recvExpr}.{SanitizeMethodId(m)}({string.Join(", ", callArgs)})";
                if (IsVoidReturn(directFn)) sb.AppendLine($"{ind}{callExpr};");
                else AssignResult(sb, ind, op.Target, callExpr, MapCsType(directFn.ReturnType), addr);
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
        callSites.Add((siteField, m));
        var gvArgs = args.Select(a => ConvertExpr(addr(a, out var at), at, "GdValue")).ToList();
        var spanArg = gvArgs.Count == 0
            ? "ReadOnlySpan<GdValue>.Empty"
            : $"stackalloc GdValue[] {{ {string.Join(", ", gvArgs)} }}";
        // stackalloc works only for unmanaged; GdValue contains object?, so use inline array / Span helper.
        spanArg = gvArgs.Count == 0
            ? "ReadOnlySpan<GdValue>.Empty"
            : $"new GdValue[] {{ {string.Join(", ", gvArgs)} }}";
        if (gvArgs.Count == 1)
        {
            var argVar = $"_ca_{callSites.Count}";
            sb.AppendLine($"{ind}var {argVar} = {gvArgs[0]};");
            var callExpr = $"{siteField}.Invoke({ConvertExpr(baseExpr, baseType, "GdValue")}, new ReadOnlySpan<GdValue>(in {argVar}))";
            AssignResult(sb, ind, op.Target, callExpr, "GdValue", addr);
            return;
        }
        AssignResult(sb, ind, op.Target, $"{siteField}.Invoke({ConvertExpr(baseExpr, baseType, "GdValue")}, {spanArg})", "GdValue", addr);
    }

    private List<string> BuildMatchedArgs(GdirFunction fn, List<GdirAddress> args, AddrResolver addr)
    {
        var result = new List<string>();
        for (int i = 0; i < fn.Params.Count; i++)
        {
            var pt = MapCsType(fn.Params[i].Type);
            if (i < args.Count)
            {
                var ae = addr(args[i], out var at);
                result.Add(ConvertExpr(ae, at, pt));
            }
            else
            {
                result.Add(DefaultValueExpr(pt));
            }
        }
        return result;
    }

    private GdirFunction? FindMethodInHierarchy(CompiledClassInfo info, string methodName)
    {
        var cur = info;
        while (cur != null)
        {
            var fn = cur.Script.Functions.FirstOrDefault(f => f.Name == methodName && !f.IsStatic);
            if (fn != null) return fn;
            if (!string.IsNullOrEmpty(cur.Script.BaseScriptKey) && _classesByKey.TryGetValue(cur.Script.BaseScriptKey, out var parent))
                cur = parent;
            else
                break;
        }
        return null;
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
        if (srcType.StartsWith("global::Godot.", StringComparison.Ordinal) && KnownNativePropertyMap.TryGetValue(name, out var propName))
        {
            resultType = name is "position" or "global_position" or "scale" or "velocity" ? "global::Godot.Vector2"
                : name is "rotation" or "global_rotation" ? "double"
                : name is "visible" ? "bool"
                : name is "text" ? "string"
                : "GdValue";
            if (resultType == "GdValue")
                return $"GdValue.FromVariant({src}.Get(\"{EscapeString(name)}\"))";
            return $"{src}.{propName}";
        }
        // Check if srcType is a compiled script class with a known member.
        var compiled = _classesByKey.Values.FirstOrDefault(c => c.CsClassName == srcType);
        if (compiled != null)
        {
            var mem = compiled.Script.Members.FirstOrDefault(m => m.Name == name);
            if (mem != null)
            {
                resultType = MapCsType(mem.Type);
                return $"{src}.@{name}";
            }
            var sig = compiled.Script.Signals.FirstOrDefault(sg => sg.Name == name);
            if (sig != null)
            {
                resultType = "global::Godot.Signal";
                return $"new global::Godot.Signal({src}, \"{EscapeString(name)}\")";
            }
        }
        resultType = "GdValue";
        return $"GdRuntime.GetNamed({ConvertExpr(src, srcType, "GdValue")}, \"{EscapeString(name)}\")";
    }

    private void EmitSetNamed(StringBuilder sb, string ind, string tgt, string tgtType, string name, string val, string valType)
    {
        if (tgtType == "global::Godot.Vector2")
        {
            if (name == "x") { sb.AppendLine($"{ind}{tgt}.X = (float)({ConvertExpr(val, valType, "double")});"); return; }
            if (name == "y") { sb.AppendLine($"{ind}{tgt}.Y = (float)({ConvertExpr(val, valType, "double")});"); return; }
        }
        if (tgtType == "global::Godot.Vector3")
        {
            if (name == "x") { sb.AppendLine($"{ind}{tgt}.X = (float)({ConvertExpr(val, valType, "double")});"); return; }
            if (name == "y") { sb.AppendLine($"{ind}{tgt}.Y = (float)({ConvertExpr(val, valType, "double")});"); return; }
            if (name == "z") { sb.AppendLine($"{ind}{tgt}.Z = (float)({ConvertExpr(val, valType, "double")});"); return; }
        }
        if (tgtType.StartsWith("global::Godot.", StringComparison.Ordinal) && KnownNativePropertyMap.TryGetValue(name, out var propName))
        {
            if (name is "position" or "global_position" or "scale" or "velocity")
            {
                sb.AppendLine($"{ind}{tgt}.{propName} = {ConvertExpr(val, valType, "global::Godot.Vector2")};");
                return;
            }
            if (name is "rotation" or "global_rotation")
            {
                sb.AppendLine($"{ind}{tgt}.{propName} = (float)({ConvertExpr(val, valType, "double")});");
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
            var mem = compiled.Script.Members.FirstOrDefault(m => m.Name == name);
            if (mem != null)
            {
                var mt = MapCsType(mem.Type);
                sb.AppendLine($"{ind}{tgt}.@{name} = {ConvertExpr(val, valType, mt)};");
                return;
            }
        }
        if (tgtType == "GdValue")
        {
            sb.AppendLine($"{ind}GdRuntime.SetNamed(ref {tgt}, \"{EscapeString(name)}\", {ConvertExpr(val, valType, "GdValue")});");
        }
        else
        {
            sb.AppendLine($"{ind}{tgt}.Set(\"{EscapeString(name)}\", {ToVariantExpr(val, valType)});");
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
                    return $"new global::Godot.Vector2((float)({ConvertExpr(addr(args[0], out var t0), t0, "double")}), (float)({ConvertExpr(addr(args[1], out var t1), t1, "double")}))";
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
                    return $"new global::Godot.Vector3((float)({ConvertExpr(addr(args[0], out var t0), t0, "double")}), (float)({ConvertExpr(addr(args[1], out var t1), t1, "double")}), (float)({ConvertExpr(addr(args[2], out var t2), t2, "double")}))";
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
        var spanExpr = gvArgs.Count == 0 ? "ReadOnlySpan<GdValue>.Empty" : $"new GdValue[] {{ {string.Join(", ", gvArgs)} }}";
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
                case "/": resultType = numT; return $"({le} / {re})";
                case "%": resultType = "long"; return $"({ConvertExpr(l, lt, "long")} % {ConvertExpr(r, rt, "long")})";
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
            return $"({l} {opName} (float)({ConvertExpr(r, rt, "double")}))";
        }
        if (lNum && rt == "global::Godot.Vector2" && opName == "*")
        {
            resultType = rt;
            return $"((float)({ConvertExpr(l, lt, "double")}) * {r})";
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
        var used = new HashSet<string>(StringComparer.Ordinal) { "Target" };
        foreach (var (mName, (m, mCsType)) in declaredMembers)
        {
            if (mName.StartsWith('_')) continue;
            var csProp = GdContractParser.ToPascalCase(mName);
            if (!used.Add(csProp)) continue;
            var contractType = MapContractType(m.Type);
            sb.AppendLine($"    {contractType} {iface}.{csProp}");
            sb.AppendLine("    {");
            sb.AppendLine($"        get => {ConvertToContractExpr($"this.@{mName}", mCsType, contractType)};");
            sb.AppendLine($"        set => this.@{mName} = {ConvertFromContractExpr("value", contractType, mCsType)};");
            sb.AppendLine("    }");
        }
        foreach (var fn in userMethods)
        {
            if (fn.IsStatic || fn.Name.StartsWith('_')) continue;
            var csName = GdContractParser.ToPascalCase(fn.Name);
            if (!used.Add(csName)) continue;
            var retContract = IsVoidReturn(fn) ? "void" : MapContractType(fn.ReturnType, isReturn: true);
            var prms = string.Join(", ", fn.Params.Select(p => $"{MapContractType(p.Type)} @{p.Name}"));
            var args = string.Join(", ", fn.Params.Select(p => ConvertFromContractExpr($"@{p.Name}", MapContractType(p.Type), MapCsType(p.Type))));
            sb.AppendLine($"    {retContract} {iface}.{csName}({prms})");
            if (retContract == "void")
                sb.AppendLine($"        => this.{SanitizeMethodId(fn.Name)}({args});");
            else
                sb.AppendLine($"        => {ConvertToContractExpr($"this.{SanitizeMethodId(fn.Name)}({args})", MapCsType(fn.ReturnType), retContract)};");
        }
        foreach (var sig in info.Script.Signals)
        {
            var sigProp = GdContractParser.ToPascalCase(sig.Name) + "Signal";
            if (!used.Add(sigProp)) continue;
            sb.AppendLine($"    global::Godot.Signal {iface}.{sigProp} => new global::Godot.Signal(this, __sig_{sig.Name});");
        }
    }

    private void EmitDynamicDispatch(
        StringBuilder sb,
        CompiledClassInfo info,
        Dictionary<string, (GdirMember Member, string CsType)> declaredMembers,
        List<GdirFunction> userMethods)
    {
        var instMethods = userMethods.Where(f => !f.IsStatic).ToList();
        foreach (var fn in instMethods)
        {
            sb.AppendLine($"    private static readonly StringName __dn_{fn.Name} = \"{EscapeString(fn.Name)}\";");
            sb.AppendLine($"    private static readonly GdDispatchDelegate __dd_{fn.Name} = static (GodotObject t, ReadOnlySpan<GdValue> a) =>");
            sb.AppendLine("    {");
            sb.AppendLine($"        var self = ({info.CsClassName})t;");
            var callArgs = new List<string>();
            for (int i = 0; i < fn.Params.Count; i++)
            {
                var pt = MapCsType(fn.Params[i].Type);
                callArgs.Add($"a.Length > {i} ? {ConvertExpr($"a[{i}]", "GdValue", pt)} : {DefaultValueExpr(pt)}");
            }
            if (IsVoidReturn(fn))
            {
                sb.AppendLine($"        self.{SanitizeMethodId(fn.Name)}({string.Join(", ", callArgs)});");
                sb.AppendLine("        return GdValue.Nil;");
            }
            else
            {
                var rt = MapCsType(fn.ReturnType);
                sb.AppendLine($"        return {ConvertExpr($"self.{SanitizeMethodId(fn.Name)}({string.Join(", ", callArgs)})", rt, "GdValue")};");
            }
            sb.AppendLine("    };");
        }

        sb.AppendLine("    GdDispatchDelegate? IGdDynamicDispatch.ResolveGdMethod(StringName method)");
        sb.AppendLine("    {");
        foreach (var fn in instMethods)
            sb.AppendLine($"        if (method == __dn_{fn.Name}) return __dd_{fn.Name};");
        sb.AppendLine("        return null;");
        sb.AppendLine("    }");

        sb.AppendLine("    bool IGdDynamicDispatch.TryGdGet(StringName property, out GdValue result)");
        sb.AppendLine("    {");
        foreach (var (mName, (_, csType)) in declaredMembers)
            sb.AppendLine($"        if (property == \"{EscapeString(mName)}\") {{ result = {ConvertExpr($"this.@{mName}", csType, "GdValue")}; return true; }}");
        sb.AppendLine("        result = GdValue.Nil; return false;");
        sb.AppendLine("    }");

        sb.AppendLine("    bool IGdDynamicDispatch.TryGdSet(StringName property, in GdValue value)");
        sb.AppendLine("    {");
        foreach (var (mName, (_, csType)) in declaredMembers)
            sb.AppendLine($"        if (property == \"{EscapeString(mName)}\") {{ this.@{mName} = {ConvertExpr("value", "GdValue", csType)}; return true; }}");
        sb.AppendLine("        return false;");
        sb.AppendLine("    }");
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

        // InvokeGodotClassMethod
        sb.AppendLine("    protected override bool InvokeGodotClassMethod(in godot_string_name method, NativeVariantPtrArgs args, out godot_variant ret)");
        sb.AppendLine("    {");
        foreach (var fn in instMethods)
        {
            sb.AppendLine($"        if (method == __dn_{fn.Name})");
            sb.AppendLine("        {");
            var callArgs = new List<string>();
            for (int i = 0; i < fn.Params.Count; i++)
            {
                var pt = MapCsType(fn.Params[i].Type);
                callArgs.Add($"args.Count > {i} ? {FromNativeVariantExpr($"args[{i}]", pt)} : {DefaultValueExpr(pt)}");
            }
            if (IsVoidReturn(fn))
            {
                sb.AppendLine($"            this.{SanitizeMethodId(fn.Name)}({string.Join(", ", callArgs)});");
                sb.AppendLine("            ret = default; return true;");
            }
            else
            {
                var rt = MapCsType(fn.ReturnType);
                sb.AppendLine($"            var __r = this.{SanitizeMethodId(fn.Name)}({string.Join(", ", callArgs)});");
                sb.AppendLine($"            ret = {ToNativeVariantExpr("__r", rt)}; return true;");
            }
            sb.AppendLine("        }");
        }
        sb.AppendLine("        return base.InvokeGodotClassMethod(in method, args, out ret);");
        sb.AppendLine("    }");

        if (staticMethods.Count > 0)
        {
            foreach (var fn in staticMethods)
                sb.AppendLine($"    private static readonly StringName __sn_{fn.Name} = \"{EscapeString(fn.Name)}\";");

            sb.AppendLine("    internal new static bool InvokeGodotClassStaticMethod(in godot_string_name method, NativeVariantPtrArgs args, out godot_variant ret)");
            sb.AppendLine("    {");
            foreach (var fn in staticMethods)
            {
                sb.AppendLine($"        if (method == __sn_{fn.Name})");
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
                    var rt = MapCsType(fn.ReturnType);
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
        foreach (var fn in instMethods)
            sb.AppendLine($"        if (method == __dn_{fn.Name}) return true;");
        sb.AppendLine("        return base.HasGodotClassMethod(in method);");
        sb.AppendLine("    }");

        // Property bridge (cached StringNames + Get/Set/Has)
        foreach (var mName in declaredMembers.Keys)
            sb.AppendLine($"    private static readonly StringName __pn_{mName} = \"{EscapeString(mName)}\";");

        sb.AppendLine("    protected override bool SetGodotClassPropertyValue(in godot_string_name name, in godot_variant value)");
        sb.AppendLine("    {");
        foreach (var (mName, (_, csType)) in declaredMembers)
            sb.AppendLine($"        if (name == __pn_{mName}) {{ this.@{mName} = {FromNativeVariantExpr("value", csType)}; return true; }}");
        sb.AppendLine("        return base.SetGodotClassPropertyValue(in name, in value);");
        sb.AppendLine("    }");

        sb.AppendLine("    protected override bool GetGodotClassPropertyValue(in godot_string_name name, out godot_variant value)");
        sb.AppendLine("    {");
        foreach (var (mName, (_, csType)) in declaredMembers)
            sb.AppendLine($"        if (name == __pn_{mName}) {{ value = {ToNativeVariantExpr($"this.@{mName}", csType)}; return true; }}");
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
            var retVType = MapVariantTypeForGdir(fn.ReturnType);
            var argList = fn.Params.Count == 0
                ? "null"
                : "new List<global::Godot.Bridge.PropertyInfo> { " + string.Join(", ", fn.Params.Select(p =>
                    $"new global::Godot.Bridge.PropertyInfo(Variant.Type.{MapVariantTypeForGdir(p.Type)}, \"{EscapeString(p.Name)}\", PropertyHint.None, \"\", PropertyUsageFlags.Default, false)")) + " }";
            sb.AppendLine($"        list.Add(new global::Godot.Bridge.MethodInfo(\"{EscapeString(fn.Name)}\", new global::Godot.Bridge.PropertyInfo(Variant.Type.{retVType}, \"\", PropertyHint.None, \"\", PropertyUsageFlags.Default, false), {flags}, {argList}, null));");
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
                    return $"new global::Godot.Vector2({FormatFloat((float)v2[0].GetDouble())}, {FormatFloat((float)v2[1].GetDouble())})";
                return "global::Godot.Vector2.Zero";
            case "Vector3":
                csType = "global::Godot.Vector3";
                if (cv.Value is { ValueKind: JsonValueKind.Array } v3 && v3.GetArrayLength() == 3)
                    return $"new global::Godot.Vector3({FormatFloat((float)v3[0].GetDouble())}, {FormatFloat((float)v3[1].GetDouble())}, {FormatFloat((float)v3[2].GetDouble())})";
                return "global::Godot.Vector3.Zero";
            case "Object":
                if (cv.Kind == "resource" && !string.IsNullOrEmpty(cv.Path))
                {
                    csType = "global::Godot.Resource";
                    return $"global::Godot.ResourceLoader.Load(\"{EscapeString(cv.Path)}\")";
                }
                csType = "GdValue";
                return "GdValue.Nil";
            default:
                csType = "GdValue";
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
                "Callable" => "global::Godot.Callable",
                "Signal" => "global::Godot.Signal",
                _ => "GdValue",
            };
        }
        if (t.Kind == "native" && !string.IsNullOrEmpty(t.Native))
            return MapNativeType(t.Native);
        if (t.Kind == "gdscript" && !string.IsNullOrEmpty(t.ScriptKey) && _classesByKey.TryGetValue(t.ScriptKey, out var cls))
            return cls.CsClassName;
        return "GdValue";
    }

    private string MapContractType(GdirType? t, bool isReturn = false)
    {
        if (t == null || t.Kind == "variant") return "global::Godot.Variant";
        if (t.Kind == "builtin" && t.Builtin == "Nil") return isReturn ? "void" : "global::Godot.Variant";
        var cs = MapCsType(t);
        if (cs == "GdValue") return "global::Godot.Variant";
        if (_classesByKey.Values.Any(c => c.CsClassName == cs)) return "global::Godot.GodotObject";
        return cs;
    }

    private static string MapNativeType(string nativeName) => nativeName switch
    {
        "Object" => "global::Godot.GodotObject",
        _ => $"global::Godot.{nativeName}",
    };

    private string LookupMemberType(GdirScript s, string name)
    {
        var slot = s.MemberSlots.FirstOrDefault(m => m.Name == name);
        return slot != null ? MapCsType(slot.Type) : "GdValue";
    }

    private static bool IsVoidReturn(GdirFunction fn) =>
        fn.Name is "@implicit_new" or "@implicit_ready" or "@static_initializer" or "_init" or "_ready" ||
        (fn.ReturnType?.Kind == "builtin" && fn.ReturnType.Builtin == "Nil" && fn.Ops.All(o => o.Op != "return" || o.ValueAddr == null || o.ValueAddr.Mode is "nil" or "constant"));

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
                _ => $"({to})(({expr}).AsObject()!)",
            };
        }
        if (from == "long" && to == "double") return $"(double)({expr})";
        if (from == "double" && to == "long") return $"(long)({expr})";
        if (to == "bool") return ToBoolExpr(expr, from);
        if (to == "string") return $"GdValue.From({expr}).AsString()";
        return $"({to})({expr})";
    }

    private static string ConvertToContractExpr(string expr, string from, string contractType)
    {
        if (from == contractType) return expr;
        if (contractType == "global::Godot.Variant") return ToVariantExpr(expr, from);
        return ConvertExpr(expr, from, contractType);
    }

    private static string ConvertFromContractExpr(string expr, string contractType, string to)
    {
        if (contractType == to) return expr;
        if (contractType == "global::Godot.Variant")
        {
            if (to == "GdValue") return $"GdValue.FromVariant({expr})";
            return ConvertExpr($"GdValue.FromVariant({expr})", "GdValue", to);
        }
        return ConvertExpr(expr, contractType, to);
    }

    private static string ToBoolExpr(string expr, string type) => type switch
    {
        "bool" => expr,
        "long" => $"({expr} != 0L)",
        "double" => $"({expr} != 0.0)",
        "string" => $"!string.IsNullOrEmpty({expr})",
        "GdValue" => $"({expr}).IsTruthy()",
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
        "Vector3" => "Vector3",
        "Vector3i" => "Vector3I",
        "Color" => "Color",
        "Array" => "Array",
        "Dictionary" => "Dictionary",
        "Callable" => "Callable",
        "Signal" => "Signal",
        "Object" => "Object",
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
