using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace twodog.ScriptDocs;

/// <summary>Maps C# symbols to the names Godot's class reference uses.</summary>
internal static class GodotTypes
{
    private const string GlobalClassAttribute = "Godot.GlobalClassAttribute";
    private const string GodotClassNameAttribute = "Godot.GodotClassNameAttribute";
    private const string ScriptPathAttribute = "Godot.ScriptPathAttribute";

    // C# names of Godot structs whose Variant type name differs; the rest keep their C# name.
    private static readonly Dictionary<string, string> RenamedStructs = new()
    {
        ["Aabb"] = "AABB", ["Rid"] = "RID", ["Rect2I"] = "Rect2i", ["Vector2I"] = "Vector2i",
        ["Vector3I"] = "Vector3i", ["Vector4I"] = "Vector4i",
    };

    private static readonly HashSet<string> Structs =
    [
        "Basis", "Callable", "Color", "NodePath", "Plane", "Projection", "Quaternion", "Rect2", "Signal", "StringName",
        "Transform2D", "Transform3D", "Variant", "Vector2", "Vector3", "Vector4",
    ];

    private static readonly Dictionary<string, string> PackedArrays = new()
    {
        ["byte"] = "PackedByteArray", ["int"] = "PackedInt32Array", ["long"] = "PackedInt64Array",
        ["float"] = "PackedFloat32Array", ["double"] = "PackedFloat64Array", ["string"] = "PackedStringArray",
        ["Godot.Vector2"] = "PackedVector2Array", ["Godot.Vector3"] = "PackedVector3Array",
        ["Godot.Vector4"] = "PackedVector4Array", ["Godot.Color"] = "PackedColorArray",
    };

    public static bool InheritsFrom(ITypeSymbol? type, INamedTypeSymbol baseType)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, baseType))
                return true;
        }

        return false;
    }

    public static bool HasAttribute(ISymbol symbol, string fullName) =>
        symbol.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == fullName);

    /// <summary>
    /// Godot names global classes by their class name and other scripts like GDScript does: the quoted path without
    /// <c>res://</c>, whose colon would split help links such as <c>class_property:Class:member</c>.
    /// </summary>
    public static string ScriptDocName(INamedTypeSymbol type, string path)
    {
        const string resPrefix = "res://";
        if (HasAttribute(type, GlobalClassAttribute))
            return type.Name;
        return "\"" + (path.StartsWith(resPrefix, StringComparison.Ordinal) ? path.Substring(resPrefix.Length) : path) + "\"";
    }

    public static bool IsEngineClass(INamedTypeSymbol type) =>
        type.ContainingAssembly?.Name is "GodotSharp" or "GodotSharpEditor";

    public static string NativeName(INamedTypeSymbol type) =>
        type.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == GodotClassNameAttribute)
            ?.ConstructorArguments.FirstOrDefault().Value as string ?? type.Name;

    /// <summary>The doc name of a script class compiled into another assembly, from its generated ScriptPath.</summary>
    public static string? ReferencedScriptDocName(INamedTypeSymbol type)
    {
        var path = type.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == ScriptPathAttribute)
            ?.ConstructorArguments.FirstOrDefault().Value as string;
        return path is null ? null : ScriptDocName(type, path);
    }

    /// <summary>The class a script's doc names as its parent: a base script, else the native class.</summary>
    public static string Inherits(INamedTypeSymbol script, IReadOnlyDictionary<INamedTypeSymbol, ScriptClass> scripts)
    {
        for (var type = script.BaseType; type is not null; type = type.BaseType)
        {
            if (IsEngineClass(type))
                return NativeName(type);
            if (scripts.TryGetValue(type.OriginalDefinition, out var baseScript))
                return baseScript.DocName;
            if (ReferencedScriptDocName(type) is { } referenced)
                return referenced;
        }

        return "Object";
    }

    /// <summary>
    /// The Variant type name Godot's docs use for a member, such as <c>float</c>, <c>Node[]</c> (a typed array, which
    /// the help page shows as <c>Array[Node]</c>) or <c>Dictionary[String, int]</c>.
    /// </summary>
    public static string TypeName(ITypeSymbol type, IReadOnlyDictionary<INamedTypeSymbol, ScriptClass> scripts)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
            type = nullable.TypeArguments[0];

        switch (type.SpecialType)
        {
            case SpecialType.System_Boolean:
                return "bool";
            case SpecialType.System_Char or SpecialType.System_SByte or SpecialType.System_Byte
                or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Int32
                or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64:
                return "int";
            case SpecialType.System_Single or SpecialType.System_Double:
                return "float";
            case SpecialType.System_String:
                return "String";
        }

        if (type.TypeKind == TypeKind.Enum)
            return "int";

        if (type is IArrayTypeSymbol array)
        {
            return PackedArrays.TryGetValue(array.ElementType.ToDisplayString(), out var packed)
                ? packed
                : TypeName(array.ElementType, scripts) + "[]";
        }

        if (type is not INamedTypeSymbol named)
            return "Variant";

        var ns = named.ContainingNamespace?.ToDisplayString();
        if (ns == "Godot.Collections" && named.Name is "Array" or "Dictionary")
        {
            if (named.TypeArguments.Length == 0)
                return named.Name;
            return named.Name == "Array"
                ? TypeName(named.TypeArguments[0], scripts) + "[]"
                : "Dictionary[" + string.Join(", ", named.TypeArguments.Select(t => TypeName(t, scripts))) + "]";
        }

        if (ns == "Godot" && named.IsValueType || named.Name is "StringName" or "NodePath")
        {
            if (RenamedStructs.TryGetValue(named.Name, out var renamed))
                return renamed;
            if (Structs.Contains(named.Name))
                return named.Name;
        }

        return ObjectTypeName(named, scripts) ?? "Variant";
    }

    // Global scripts are types in their own right; others show the closest class the editor knows.
    private static string? ObjectTypeName(INamedTypeSymbol type, IReadOnlyDictionary<INamedTypeSymbol, ScriptClass> scripts)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (IsEngineClass(current))
                return NativeName(current);
            if (HasAttribute(current, GlobalClassAttribute)
                && (scripts.ContainsKey(current.OriginalDefinition) || ReferencedScriptDocName(current) is not null))
                return current.Name;
        }

        return null;
    }
}
