using System.Text.Json;
using System.Text.Json.Serialization;

namespace twodog.GdScript.Compiler;

public sealed class GdirDocument
{
    [JsonPropertyName("format")] public string Format { get; set; } = "";
    [JsonPropertyName("godot_version")] public string GodotVersion { get; set; } = "";
    [JsonPropertyName("scripts")] public List<GdirScript> Scripts { get; set; } = [];
    [JsonPropertyName("errors")] public List<JsonElement> Errors { get; set; } = [];
}

public sealed class GdirScript
{
    [JsonPropertyName("warnings")] public List<string> Warnings { get; set; } = [];
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("path")] public string Path { get; set; } = "";
    [JsonPropertyName("global_name")] public string GlobalName { get; set; } = "";
    [JsonPropertyName("local_name")] public string LocalName { get; set; } = "";
    [JsonPropertyName("owner_key")] public string OwnerKey { get; set; } = "";
    [JsonPropertyName("is_tool")] public bool IsTool { get; set; }
    [JsonPropertyName("extension_base")] public bool ExtensionBase { get; set; }
    [JsonPropertyName("is_abstract")] public bool IsAbstract { get; set; }
    [JsonPropertyName("native_base")] public string NativeBase { get; set; } = "RefCounted";
    [JsonPropertyName("base_script_key")] public string BaseScriptKey { get; set; } = "";
    [JsonPropertyName("base_script_path")] public string BaseScriptPath { get; set; } = "";
    [JsonPropertyName("members")] public List<GdirMember> Members { get; set; } = [];
    [JsonPropertyName("member_slots")] public List<GdirMemberSlot> MemberSlots { get; set; } = [];
    [JsonPropertyName("static_vars")] public List<GdirStaticVar> StaticVars { get; set; } = [];
    [JsonPropertyName("constants")] public List<GdirNamedConstant> Constants { get; set; } = [];
    [JsonPropertyName("signals")] public List<GdirSignal> Signals { get; set; } = [];
    [JsonPropertyName("subclasses")] public List<GdirSubclassRef> Subclasses { get; set; } = [];
    [JsonPropertyName("onready_members")] public List<string> OnreadyMembers { get; set; } = [];
    [JsonPropertyName("functions")] public List<GdirFunction> Functions { get; set; } = [];
}

public sealed class GdirMember
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("index")] public int Index { get; set; }
    [JsonPropertyName("type")] public GdirType? Type { get; set; }
    [JsonPropertyName("getter")] public string Getter { get; set; } = "";
    [JsonPropertyName("setter")] public string Setter { get; set; } = "";
    [JsonPropertyName("usage")] public long Usage { get; set; }
    [JsonPropertyName("hint")] public long Hint { get; set; }
    [JsonPropertyName("hint_string")] public string HintString { get; set; } = "";
    [JsonPropertyName("exported")] public bool Exported { get; set; }
    [JsonPropertyName("default")] public GdirVariant? Default { get; set; }
}

public sealed class GdirMemberSlot
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("index")] public int Index { get; set; }
    [JsonPropertyName("type")] public GdirType? Type { get; set; }
}

public sealed class GdirStaticVar
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("index")] public int Index { get; set; }
    [JsonPropertyName("type")] public GdirType? Type { get; set; }
}

public sealed class GdirNamedConstant
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("value")] public GdirVariant? Value { get; set; }
}

public sealed class GdirSignal
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("args")] public List<GdirSignalArg> Args { get; set; } = [];
}

public sealed class GdirSignalArg
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = "Nil";
    [JsonPropertyName("class_name")] public string ClassName { get; set; } = "";
}

public sealed class GdirSubclassRef
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("key")] public string Key { get; set; } = "";
}

public sealed class GdirFunction
{
    [JsonPropertyName("vararg")] public bool Vararg { get; set; }
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("is_static")] public bool IsStatic { get; set; }
    [JsonPropertyName("signature")] public string Signature { get; set; } = "";
    [JsonPropertyName("initial_line")] public int InitialLine { get; set; }
    [JsonPropertyName("return_type")] public GdirType? ReturnType { get; set; }
    [JsonPropertyName("params")] public List<GdirParam> Params { get; set; } = [];
    [JsonPropertyName("locals")] public List<GdirLocal> Locals { get; set; } = [];
    [JsonPropertyName("local_constants")] public List<GdirLocalConstant> LocalConstants { get; set; } = [];
    [JsonPropertyName("constants")] public List<GdirConstantSlot> Constants { get; set; } = [];
    [JsonPropertyName("temporaries")] public List<GdirTemporary> Temporaries { get; set; } = [];
    [JsonPropertyName("ops")] public List<GdirOp> Ops { get; set; } = [];
}

public sealed class GdirParam
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("slot")] public long Slot { get; set; }
    [JsonPropertyName("optional")] public bool Optional { get; set; }
    [JsonPropertyName("type")] public GdirType? Type { get; set; }
}

public sealed class GdirLocal
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("slot")] public long Slot { get; set; }
    [JsonPropertyName("type")] public GdirType? Type { get; set; }
}

public sealed class GdirLocalConstant
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("slot")] public long Slot { get; set; }
    [JsonPropertyName("value")] public GdirVariant? Value { get; set; }
}

public sealed class GdirConstantSlot
{
    [JsonPropertyName("slot")] public long Slot { get; set; }
    [JsonPropertyName("value")] public GdirVariant? Value { get; set; }
}

public sealed class GdirTemporary
{
    [JsonPropertyName("slot")] public long Slot { get; set; }
    [JsonPropertyName("type")] public GdirType? Type { get; set; }
}

public sealed class GdirType
{
    [JsonPropertyName("extension")] public bool Extension { get; set; }
    [JsonPropertyName("kind")] public string Kind { get; set; } = "variant";
    [JsonPropertyName("builtin")] public string? Builtin { get; set; }
    [JsonPropertyName("native")] public string? Native { get; set; }
    [JsonPropertyName("script_key")] public string? ScriptKey { get; set; }
    [JsonPropertyName("script_path")] public string? ScriptPath { get; set; }
    [JsonPropertyName("global_name")] public string? GlobalName { get; set; }
    [JsonPropertyName("elements")] public List<GdirType>? Elements { get; set; }
}

public sealed class GdirAddress
{
    [JsonPropertyName("mode")] public string Mode { get; set; } = "nil";
    [JsonPropertyName("slot")] public long Slot { get; set; }
    [JsonPropertyName("type")] public GdirType? Type { get; set; }
}

public sealed class GdirVariant
{
    [JsonPropertyName("element_builtin")] public int ElementBuiltin { get; set; }
    [JsonPropertyName("element_class")] public string ElementClass { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = "Nil";
    [JsonPropertyName("value")] public JsonElement? Value { get; set; }
    [JsonPropertyName("kind")] public string? Kind { get; set; }
    [JsonPropertyName("script_key")] public string? ScriptKey { get; set; }
    [JsonPropertyName("script_path")] public string? ScriptPath { get; set; }
    [JsonPropertyName("global_name")] public string? GlobalName { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("path")] public string? Path { get; set; }
    [JsonPropertyName("class")] public string? Class { get; set; }
    [JsonPropertyName("repr")] public string? Repr { get; set; }
}

public sealed class GdirOp
{
    [JsonPropertyName("op")] public string Op { get; set; } = "";
    [JsonPropertyName("line")] public int Line { get; set; }
    [JsonPropertyName("target")] public GdirAddress? Target { get; set; }
    [JsonPropertyName("source")] public GdirAddress? Source { get; set; }
    [JsonPropertyName("addr")] public GdirAddress? Addr { get; set; }
    [JsonPropertyName("left")] public GdirAddress? Left { get; set; }
    [JsonPropertyName("right")] public GdirAddress? Right { get; set; }
    [JsonPropertyName("base")] public GdirAddress? Base { get; set; }
    [JsonPropertyName("index")] public JsonElement? IndexField { get; set; }
    [JsonIgnore] public GdirAddress? IndexAddr => IndexField is { ValueKind: JsonValueKind.Object } e ? e.Deserialize<GdirAddress>() : null;
    [JsonIgnore] public int IndexInt => IndexField is { ValueKind: JsonValueKind.Number } e ? e.GetInt32() : 0;
    [JsonPropertyName("value")] public GdirAddress? ValueAddr { get; set; }
    [JsonPropertyName("class")] public JsonElement? ClassField { get; set; }
    [JsonPropertyName("condition")] public GdirAddress? Condition { get; set; }
    [JsonPropertyName("expr")] public GdirAddress? Expr { get; set; }
    [JsonPropertyName("operand")] public GdirAddress? Operand { get; set; }
    [JsonPropertyName("list")] public GdirAddress? List { get; set; }
    [JsonPropertyName("from")] public GdirAddress? From { get; set; }
    [JsonPropertyName("to")] public GdirAddress? To { get; set; }
    [JsonPropertyName("step")] public GdirAddress? Step { get; set; }
    [JsonPropertyName("variable")] public GdirAddress? Variable { get; set; }
    [JsonPropertyName("test")] public GdirAddress? Test { get; set; }
    [JsonPropertyName("message")] public GdirAddress? Message { get; set; }
    [JsonPropertyName("args")] public List<GdirAddress>? Args { get; set; }
    [JsonPropertyName("captures")] public List<GdirAddress>? Captures { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("operator")] public string? Operator { get; set; }
    [JsonPropertyName("op_code")] public int OpCode { get; set; }
    [JsonPropertyName("builtin")] public string? Builtin { get; set; }
    [JsonPropertyName("new_type")] public string? NewType { get; set; }
    [JsonPropertyName("type")] public GdirType? Type { get; set; }
    [JsonPropertyName("iterator_type")] public GdirType? IteratorType { get; set; }
    [JsonPropertyName("list_type")] public GdirType? ListType { get; set; }
    [JsonPropertyName("element_type")] public GdirType? ElementType { get; set; }
    [JsonPropertyName("key_type")] public GdirType? KeyType { get; set; }
    [JsonPropertyName("value_type")] public GdirType? ValueType { get; set; }
    [JsonPropertyName("convert")] public bool Convert { get; set; }
    [JsonPropertyName("is_range")] public bool IsRange { get; set; }
    [JsonPropertyName("has_return")] public bool HasReturn { get; set; }
    [JsonPropertyName("use_self")] public bool UseSelf { get; set; }
    [JsonPropertyName("lambda_id")] public int LambdaId { get; set; }
    [JsonPropertyName("global_index")] public int GlobalIndex { get; set; }
    [JsonPropertyName("global_name")] public string? GlobalName { get; set; }
}
