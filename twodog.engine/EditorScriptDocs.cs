using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using GodotDictionary = Godot.Collections.Dictionary;

namespace twodog;

/// <summary>
/// Gives a hosted editor docs for C# scripts, which Godot's C# module does not generate. 2dog.godotsharp.editor's
/// generator embeds them in Debug/Editor game assemblies; this relay adds them to the class reference and points the
/// inspector tooltips of non-global scripts, which name the native class, at the script's doc.
/// </summary>
internal sealed class EditorScriptDocs : IDisposable
{
    private const string MetadataKey = "2dog.scriptdocs";
    private const string MetadataAttribute = "System.Reflection.AssemblyMetadataAttribute";
    private const string PropertyTooltip = "property|";
    // EditorHelp loads last session's docs from this cache after the first scan, then deletes it.
    private const string ScriptDocCache = "res://.godot/editor/editor_script_doc_cache.res";

    private readonly SceneTree _tree;
    private readonly GodotObject _editor;
    private readonly GodotObject _fileSystem;
    private readonly GodotObject _scriptEditor;
    private readonly Callable _sourcesChanged;
    private readonly ConcurrentQueue<(string Assembly, string[] Docs)> _loaded = new();
    private readonly Dictionary<string, List<ScriptDoc>> _byAssembly = [];
    private readonly Dictionary<string, ScriptDoc> _byPath = [];
    private readonly List<Control> _newProperties = [];
    private bool _scanned;
    private bool _ready;
    private bool _cacheLoadPending;
    private bool _retargetQueued;

    private EditorScriptDocs(SceneTree tree, GodotObject editor, GodotObject fileSystem, GodotObject scriptEditor)
    {
        _tree = tree;
        _editor = editor;
        _fileSystem = fileSystem;
        _scriptEditor = scriptEditor;
        _sourcesChanged = Callable.From((bool _) => { _scanned = true; });
        _fileSystem.Connect("sources_changed", _sourcesChanged);
        AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            Collect(assembly);
        _tree.ProcessFrame += OnProcessFrame;
        _tree.NodeAdded += OnNodeAdded;
    }

    /// <summary>Starts relaying when the running instance is the editor; returns null otherwise.</summary>
    internal static EditorScriptDocs? TryInstall()
    {
        if (OperatingSystem.IsBrowser() || !Godot.Engine.Singleton.IsEditorHint()
            || !Godot.Engine.Singleton.HasSingleton("EditorInterface")
            || Godot.Engine.Singleton.GetMainLoop() is not SceneTree tree)
            return null;
        try
        {
            var editor = Godot.Engine.Singleton.GetSingleton("EditorInterface");
            if (editor.Call("get_resource_filesystem").AsGodotObject() is not { } fileSystem
                || editor.Call("get_script_editor").AsGodotObject() is not { } scriptEditor)
                return null;
            return new EditorScriptDocs(tree, editor, fileSystem, scriptEditor);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Engine: C# script docs are unavailable in the editor: {error.Message}");
            return null;
        }
    }

    public void Dispose()
    {
        AppDomain.CurrentDomain.AssemblyLoad -= OnAssemblyLoad;
        if (GodotObject.IsInstanceValid(_tree))
        {
            _tree.ProcessFrame -= OnProcessFrame;
            _tree.NodeAdded -= OnNodeAdded;
        }
        if (GodotObject.IsInstanceValid(_fileSystem) && _fileSystem.IsConnected("sources_changed", _sourcesChanged))
            _fileSystem.Disconnect("sources_changed", _sourcesChanged);
        _newProperties.Clear();
    }

    // Runs on the loading thread: reads the docs now, so no reference keeps a collectible game assembly alive.
    private void OnAssemblyLoad(object? sender, AssemblyLoadEventArgs args) => Collect(args.LoadedAssembly);

    private void Collect(Assembly assembly)
    {
        if (assembly.IsDynamic) return;
        string[] docs;
        try
        {
            docs = assembly.GetCustomAttributesData()
                .Where(a => a.AttributeType.FullName == MetadataAttribute && a.ConstructorArguments.Count == 2
                            && a.ConstructorArguments[0].Value as string == MetadataKey)
                .Select(a => a.ConstructorArguments[1].Value as string)
                .OfType<string>()
                .ToArray();
        }
        catch (Exception)
        {
            return;
        }
        // Empty too: a reloaded game whose last script class is gone must clear the pages it published before.
        _loaded.Enqueue((assembly.GetName().Name ?? "", docs));
    }

    private void OnProcessFrame()
    {
        if (!_ready)
        {
            if (!_scanned || _fileSystem.Call("is_scanning").AsBool())
                return;
            _ready = true;
            // Headless editors run in command-line mode, which never loads the cache.
            _cacheLoadPending = DisplayServer.GetName() != "headless" && Godot.FileAccess.FileExists(ScriptDocCache);
        }
        else if (_cacheLoadPending && !Godot.FileAccess.FileExists(ScriptDocCache))
        {
            _cacheLoadPending = false;
            Send("update_docs_from_script", _byAssembly.Values.SelectMany(docs => docs).Select(doc => doc.Data));
        }
        PublishPendingDocs();
    }

    private void PublishPendingDocs()
    {
        while (_loaded.TryDequeue(out var loaded))
            Publish(loaded.Assembly, loaded.Docs);
    }

    private void Publish(string assembly, string[] jsons)
    {
        var docs = jsons.Select(ScriptDoc.Parse).OfType<ScriptDoc>().ToList();
        if (docs.Count == 0 && !_byAssembly.ContainsKey(assembly))
            return;
        var previous = _byAssembly.GetValueOrDefault(assembly) ?? [];
        foreach (var doc in previous)
            _byPath.Remove(doc.Path);
        foreach (var doc in docs)
        {
            AddDefaultValues(doc);
            _byPath[doc.Path] = doc;
        }
        _byAssembly[assembly] = docs;

        var removed = previous.Where(old => docs.All(doc => doc.Name != old.Name))
            .Select(old => new GodotDictionary { ["name"] = old.Name });
        Send("clear_docs_from_script", removed);
        Send("update_docs_from_script", docs.Select(doc => doc.Data));
    }

    private void Send(string method, IEnumerable<GodotDictionary> docs)
    {
        using var carrier = new ScriptDocCarrier();
        foreach (var doc in docs)
            carrier.Docs.Add(doc);
        if (carrier.Docs.Count > 0)
            _scriptEditor.Call(method, carrier);
    }

    // The generator cannot evaluate initializers; the editor knows each export's default once the script is loaded.
    private static void AddDefaultValues(ScriptDoc doc)
    {
        if (!ResourceLoader.Exists(doc.Path) || ResourceLoader.Load(doc.Path) is not Script script)
            return;
        foreach (var property in doc.Properties.Values)
        {
            var value = script.GetPropertyDefaultValue(property["name"].AsStringName());
            if (value.VariantType is not (Variant.Type.Nil or Variant.Type.Object or Variant.Type.Callable
                or Variant.Type.Signal or Variant.Type.Rid))
                property["default_value"] = GD.VarToStr(value).Replace("\n", " ");
        }
    }

    private void OnNodeAdded(Node node)
    {
        if (node is not Control control || !node.IsClass("EditorProperty"))
            return;
        _newProperties.Add(control);
        if (_retargetQueued) return;
        _retargetQueued = true;
        // The inspector sets the tooltip after adding the property editor.
        Callable.From(RetargetNewProperties).CallDeferred();
    }

    private void RetargetNewProperties()
    {
        // A reload can rebuild the Inspector before the next ProcessFrame publishes the new exports.
        if (_ready)
            PublishPendingDocs();
        _retargetQueued = false;
        foreach (var property in _newProperties)
        {
            if (GodotObject.IsInstanceValid(property) && property.TooltipText.StartsWith(PropertyTooltip, StringComparison.Ordinal))
                Retarget(property);
        }
        _newProperties.Clear();
    }

    private void Retarget(Control property)
    {
        var name = property.Call("get_edited_property").AsString();
        var target = property.Call("get_edited_object").AsGodotObject();
        if (target is null || name.Length == 0)
            return;
        // Several selected nodes are edited through a scriptless MultiNodeEdit: use their doc when they all agree.
        var docs = target.IsClass("MultiNodeEdit")
            ? SelectedNodes().Select(node => DocWithProperty(node, name)).Distinct().ToList()
            : [DocWithProperty(target, name)];
        if (docs is [{ } doc])
            property.TooltipText = PropertyTooltip + doc + "|" + name;
    }

    private IEnumerable<GodotObject> SelectedNodes()
    {
        if (_editor.Call("get_selection").AsGodotObject() is not { } selection)
            return [];
        return selection.Call("get_selected_nodes").AsGodotArray().Select(node => node.AsGodotObject()).OfType<GodotObject>();
    }

    /// <summary>The doc name of the nearest script in the object's script chain that documents the property.</summary>
    private string? DocWithProperty(GodotObject target, string name)
    {
        for (var script = target.GetScript().AsGodotObject() as Script; script is not null; script = script.GetBaseScript())
        {
            if (_byPath.TryGetValue(script.ResourcePath, out var doc) && doc.Properties.ContainsKey(name))
                return doc.Name;
        }
        return null;
    }

    private sealed class ScriptDoc(string name, string path, GodotDictionary data, Dictionary<string, GodotDictionary> properties)
    {
        public string Name { get; } = name;
        public string Path { get; } = path;
        public GodotDictionary Data { get; } = data;
        public Dictionary<string, GodotDictionary> Properties { get; } = properties;

        public static ScriptDoc? Parse(string json)
        {
            var parsed = Json.ParseString(json);
            if (parsed.VariantType != Variant.Type.Dictionary)
                return null;
            var data = parsed.AsGodotDictionary();
            if (Text(data, "name") is not { Length: > 0 } name || Text(data, "script_path") is not { Length: > 0 } path)
                return null;
            var properties = new Dictionary<string, GodotDictionary>();
            if (data.TryGetValue("properties", out var list) && list.VariantType == Variant.Type.Array)
            {
                foreach (var property in list.AsGodotArray())
                {
                    if (property.VariantType == Variant.Type.Dictionary)
                        properties[Text(property.AsGodotDictionary(), "name")] = property.AsGodotDictionary();
                }
            }
            return new ScriptDoc(name, path, data, properties);
        }

        private static string Text(GodotDictionary data, string key) =>
            data.TryGetValue(key, out var value) ? value.AsString() : "";
    }
}
