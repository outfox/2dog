using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace twodog.ScriptDocs;

/// <summary>Builds one script's class doc as JSON for <c>DocData::ClassDoc::from_dict</c>.</summary>
internal sealed class ClassDocBuilder(
    Compilation compilation,
    INamedTypeSymbol godotObject,
    IReadOnlyDictionary<INamedTypeSymbol, ScriptClass> scripts,
    ScriptClass script)
{
    private const string ExportAttribute = "Godot.ExportAttribute";
    private const string ExportToolButtonAttribute = "Godot.ExportToolButtonAttribute";
    private const string SignalAttribute = "Godot.SignalAttribute";
    private const string ObsoleteAttribute = "System.ObsoleteAttribute";
    private const string ExperimentalAttribute = "System.Diagnostics.CodeAnalysis.ExperimentalAttribute";
    private const string FlagsAttribute = "System.FlagsAttribute";

    private readonly JsonWriter _json = new();
    private readonly List<(INamedTypeSymbol Type, string Name)> _enums = [];

    public string Build()
    {
        var type = script.Symbol;
        var doc = Read(type);
        // The script's own enums come first, so they keep their names when an exported enum from elsewhere clashes.
        foreach (var nested in type.GetTypeMembers().Where(t => t.TypeKind == TypeKind.Enum))
            AddEnum(nested);
        _json.BeginObject()
            .Property("name", script.DocName)
            .Property("inherits", GodotTypes.Inherits(type, scripts))
            .Property("is_script_doc", true)
            .Property("script_path", script.Path)
            .Property("brief_description", AttributeText(type) ?? doc.Section("summary"))
            .Property("description", Join(doc.Section("remarks"), doc.Section("example")));
        WriteStatus(type, doc);

        _json.BeginArray("tutorials");
        foreach (var (link, title) in doc.Links())
            _json.BeginObject().Property("link", link).Property("title", title).EndObject();
        _json.EndArray();

        WriteProperties(type);
        WriteSignals(type);
        WriteEnums();
        _json.EndObject();
        return _json.ToString();
    }

    private void WriteProperties(INamedTypeSymbol type)
    {
        _json.BeginArray("properties");
        foreach (var member in type.GetMembers().Where(m => !m.IsImplicitlyDeclared && IsExported(m)))
        {
            var memberType = member is IPropertySymbol property ? property.Type : ((IFieldSymbol)member).Type;
            _json.BeginObject()
                .Property("name", member.Name)
                .Property("type", GodotTypes.TypeName(memberType, scripts))
                .Property("description", Description(member));
            if (EnumOf(memberType) is { } enumType)
            {
                _json.Property("enumeration", script.DocName + "." + AddEnum(enumType))
                    .Property("is_bitfield", GodotTypes.HasAttribute(enumType, FlagsAttribute));
            }

            WriteStatus(member, Read(member));
            _json.EndObject();
        }

        _json.EndArray();
    }

    private void WriteSignals(INamedTypeSymbol type)
    {
        _json.BeginArray("signals");
        foreach (var signal in type.GetTypeMembers()
                     .Where(t => t.TypeKind == TypeKind.Delegate && GodotTypes.HasAttribute(t, SignalAttribute)))
        {
            var doc = Read(signal);
            var parameters = signal.DelegateInvokeMethod?.Parameters ?? ImmutableArray<IParameterSymbol>.Empty;
            var details = parameters.Select(p => (p.Name, Text: doc.Param(p.Name))).Where(p => p.Text.Length > 0)
                .Select(p => "[param " + p.Name + "]: " + p.Text);
            _json.BeginObject()
                .Property("name", SignalName(signal))
                .Property("description", Join(new[] { Description(signal) }.Concat(details).ToArray()));
            _json.BeginArray("arguments");
            foreach (var parameter in parameters)
            {
                _json.BeginObject().Property("name", parameter.Name)
                    .Property("type", GodotTypes.TypeName(parameter.Type, scripts)).EndObject();
            }

            _json.EndArray();
            WriteStatus(signal, doc);
            _json.EndObject();
        }

        _json.EndArray();
    }

    // Nested enums belong to the script; enums declared elsewhere are listed so exported values get descriptions.
    private void WriteEnums()
    {
        _json.BeginArray("constants");
        foreach (var (enumType, enumName) in _enums)
        {
            var bitfield = GodotTypes.HasAttribute(enumType, FlagsAttribute);
            foreach (var field in enumType.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue))
            {
                _json.BeginObject()
                    .Property("name", field.Name)
                    .Property("value", Convert.ToString(field.ConstantValue, CultureInfo.InvariantCulture) ?? "")
                    .Property("is_value_valid", true)
                    .Property("enumeration", enumName)
                    .Property("is_bitfield", bitfield)
                    .Property("description", Description(field));
                WriteStatus(field, Read(field));
                _json.EndObject();
            }
        }

        _json.EndArray();

        _json.BeginObject("enums");
        foreach (var (enumType, enumName) in _enums)
        {
            _json.BeginObject(enumName).Property("description", Description(enumType));
            WriteStatus(enumType, Read(enumType));
            _json.EndObject();
        }

        _json.EndObject();
    }

    /// <summary>
    /// Lists an enum once and returns its doc name. A different enum with a taken name is qualified by its containing
    /// types, joined without dots: help links split class and enum at the last dot.
    /// </summary>
    private string AddEnum(INamedTypeSymbol enumType)
    {
        foreach (var (listed, listedName) in _enums)
        {
            if (SymbolEqualityComparer.Default.Equals(listed, enumType))
                return listedName;
        }

        var name = enumType.Name;
        for (var outer = enumType.ContainingType; outer is not null && IsTaken(name); outer = outer.ContainingType)
            name = outer.Name + "_" + name;
        var unique = name;
        for (var n = 2; IsTaken(unique); n++)
            unique = name + n.ToString(CultureInfo.InvariantCulture);
        _enums.Add((enumType, unique));
        return unique;
    }

    private bool IsTaken(string name) => _enums.Any(e => e.Name == name);

    private static INamedTypeSymbol? EnumOf(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
            type = nullable.TypeArguments[0];
        return type.TypeKind == TypeKind.Enum ? (INamedTypeSymbol)type : null;
    }

    private static bool IsExported(ISymbol member) =>
        member is IFieldSymbol or IPropertySymbol
        && (GodotTypes.HasAttribute(member, ExportAttribute) || GodotTypes.HasAttribute(member, ExportToolButtonAttribute));

    private static string SignalName(INamedTypeSymbol signal) =>
        signal.Name.EndsWith("EventHandler", StringComparison.Ordinal)
            ? signal.Name.Substring(0, signal.Name.Length - "EventHandler".Length)
            : signal.Name;

    private string Description(ISymbol symbol)
    {
        var doc = Read(symbol);
        return Join(AttributeText(symbol) ?? doc.Section("summary"), doc.Section("remarks"), doc.Section("value"));
    }

    /// <summary>
    /// Text from the first attribute with a <c>description</c> or <c>tooltip</c> constructor parameter or named
    /// argument: <c>[Description]</c>, project attributes, or a future GodotSharp <c>[Export]</c> overload alike.
    /// </summary>
    private static string? AttributeText(ISymbol symbol)
    {
        foreach (var attribute in symbol.GetAttributes())
        {
            var parameters = attribute.AttributeConstructor?.Parameters ?? ImmutableArray<IParameterSymbol>.Empty;
            for (var i = 0; i < parameters.Length && i < attribute.ConstructorArguments.Length; i++)
            {
                if (IsDescriptionName(parameters[i].Name) && attribute.ConstructorArguments[i].Value is string { Length: > 0 } text)
                    return DocComment.Escape(text);
            }

            foreach (var named in attribute.NamedArguments)
            {
                if (IsDescriptionName(named.Key) && named.Value.Value is string { Length: > 0 } text)
                    return DocComment.Escape(text);
            }
        }

        return null;
    }

    private static bool IsDescriptionName(string name) =>
        name.Equals("description", StringComparison.OrdinalIgnoreCase) || name.Equals("tooltip", StringComparison.OrdinalIgnoreCase);

    // [Obsolete]/[Experimental] win over the GDScript-style <deprecated>/<experimental> doc tags.
    private void WriteStatus(ISymbol symbol, DocComment doc)
    {
        var obsolete = symbol.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == ObsoleteAttribute);
        var deprecated = obsolete is null
            ? doc.Tag("deprecated")
            : obsolete.ConstructorArguments.FirstOrDefault().Value as string ?? "";
        if (deprecated is not null)
            _json.Property("is_deprecated", true).Property("deprecated", deprecated);

        var experimentalAttribute = symbol.GetAttributes()
            .FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == ExperimentalAttribute);
        var experimental = experimentalAttribute is null
            ? doc.Tag("experimental")
            : experimentalAttribute.NamedArguments.FirstOrDefault(n => n.Key == "Message").Value.Value as string ?? "";
        if (experimental is not null)
            _json.Property("is_experimental", true).Property("experimental", experimental);
    }

    private DocComment Read(ISymbol symbol)
    {
        var doc = DocComment.Read(symbol, ResolveCref);
        // <inheritdoc/> follows overrides and base scripts declared in this compilation.
        for (var depth = 0; doc.InheritsDoc && depth < 8; depth++)
        {
            ISymbol? inherited = symbol switch
            {
                IPropertySymbol property => property.OverriddenProperty,
                INamedTypeSymbol type => type.BaseType,
                _ => null,
            };
            if (inherited is null)
                break;
            symbol = inherited;
            doc = DocComment.Read(symbol, ResolveCref);
        }

        return doc;
    }

    // Raw crefs are as written, so resolve them by name: own members link within the page, engine classes to theirs.
    private string? ResolveCref(string cref)
    {
        var parts = DocComment.CrefDisplay(cref).Split('.');
        var name = parts[parts.Length - 1];
        var owner = parts.Length > 1 ? parts[parts.Length - 2] : null;
        var type = script.Symbol;

        if (owner is null || owner == type.Name)
        {
            switch (type.GetMembers(name).FirstOrDefault())
            {
                case ISymbol member when IsExported(member):
                    return "[member " + name + "]";
                case INamedTypeSymbol { TypeKind: TypeKind.Delegate } signal when GodotTypes.HasAttribute(signal, SignalAttribute):
                    return "[signal " + SignalName(signal) + "]";
                case INamedTypeSymbol { TypeKind: TypeKind.Enum }:
                    return "[enum " + name + "]";
            }

            // Godot's generator declares a signal's event, which other generators cannot see.
            if (type.GetTypeMembers(name + "EventHandler").FirstOrDefault() is { TypeKind: TypeKind.Delegate } handler
                && GodotTypes.HasAttribute(handler, SignalAttribute))
                return "[signal " + name + "]";
        }
        else if (type.GetTypeMembers(owner).FirstOrDefault() is { TypeKind: TypeKind.Enum })
        {
            return "[constant " + name + "]";
        }

        if (owner is null or "Godot" && compilation.GetTypeByMetadataName("Godot." + name) is { } godotType
            && GodotTypes.IsEngineClass(godotType) && GodotTypes.InheritsFrom(godotType, godotObject))
            return "[" + GodotTypes.NativeName(godotType) + "]";

        var global = scripts.Values.FirstOrDefault(s => s.Symbol.Name == name && s.DocName == name);
        return global is null ? null : "[" + global.DocName + "]";
    }

    private static string Join(params string[] parts) =>
        string.Join("\n", parts.Where(p => !string.IsNullOrEmpty(p)));
}
