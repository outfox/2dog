using System.Diagnostics;
using System.Runtime.Loader;
using Godot;

namespace showcase;

/// <summary>
/// Opens annotations.tscn and selects its Beacon. With <c>--2dog-smoke-markers</c> it then checks what the editor
/// shows: inspector tooltips of a plain script (one and two beacons selected) and a <c>[GlobalClass]</c> script,
/// their class reference pages, and that the game loaded where the editor can reload it.
/// </summary>
internal sealed class AnnotationsTour(bool smoke)
{
    private const string ScenePath = "res://annotations/annotations.tscn";
    // Scripts without [GlobalClass] are documented under their quoted path, like GDScript files.
    private const string BeaconDoc = "\"annotations/Beacon.cs\"";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(120);

    private static readonly string[] BeaconPage =
    [
        "A light that pulses or blinks", // class <summary>
        "Pulses per second.", // [Description]
        "Lowest energy of a pulse", // the project's [Tooltip]
        "XML remarks are still appended", // <remarks> after an attribute's text
        "Hard on/off steps", // enum member
        "Emitted each time", // [Signal] delegate
        "Set Frequency instead.", // <deprecated>
        "Phase sync may move", // <experimental>
        "C# exported properties", // <seealso href> tutorial
    ];

    private static readonly string[] StylePage =
    [
        "shareable between beacons",
        "A [GlobalClass], so Godot", // <c> text stays verbatim
        "Energy multiplier",
        "keeps the light's own energy", // <value>
        "[default: 1.0]", // read from the loaded script
    ];

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly EditorInterface _editor = EditorInterface.Singleton;
    private bool _scanned;
    private bool _subscribed;
    private Node? _beacon;
    private int _stage;
    private string _waiting = "the first filesystem scan";
    private string _lastHelp = "";
    private double _nextHelpRequest;

    /// <summary>Advances one frame; returns the exit code when the smoke checks are over.</summary>
    public int? Step()
    {
        if (!_subscribed)
        {
            _subscribed = true;
            _editor.GetResourceFilesystem().SourcesChanged += _ => _scanned = true;
        }
        if (_stage < 0)
            return null;
        if (_clock.Elapsed > Timeout)
        {
            Console.Error.WriteLine($"2DOG_EDITOR_DOCS_SMOKE_FAILED: timed out waiting for {_waiting}.");
            if (_lastHelp.Length > 0)
                Console.Error.WriteLine($"Last help page text:\n{_lastHelp}");
            return 1;
        }

        switch (_stage)
        {
            case 0 when _scanned && !_editor.GetResourceFilesystem().IsScanning():
                _waiting = $"{ScenePath} to open";
                Advance();
                break;
            case 1:
                SelectBeacon();
                break;
            case 2:
                ExpectTooltip("Frequency", $"property|{BeaconDoc}|Frequency");
                break;
            case 3:
                // Both beacons: the inspector edits their shared properties through a MultiNodeEdit.
                _editor.GetSelection().AddNode(_beacon!.GetParent().GetNode("Beacon2"));
                Advance();
                break;
            case 4:
                ExpectTooltip("Frequency", $"property|{BeaconDoc}|Frequency", editedClass: "MultiNodeEdit");
                break;
            case 5:
                // A [GlobalClass] needs no retargeting: the inspector names its doc by class name.
                _editor.InspectObject(_beacon!.Get("Style").AsGodotObject());
                Advance();
                break;
            case 6:
                ExpectTooltip("Energy", "property|BeaconStyle|Energy");
                break;
            case 7:
                ExpectHelpPage(BeaconDoc, BeaconPage);
                break;
            case 8 when _lastHelp.Contains("Not shown", StringComparison.Ordinal):
                Console.Error.WriteLine("2DOG_EDITOR_DOCS_SMOKE_FAILED: an XML summary replaced an attribute's description.");
                return 1;
            case 8:
                ExpectHelpPage("BeaconStyle", StylePage);
                break;
            case 9 when GameAssemblyProblem() is { } problem:
                Console.Error.WriteLine($"2DOG_EDITOR_DOCS_SMOKE_FAILED: {problem}");
                return 1;
            case 9:
                Console.WriteLine("2DOG_EDITOR_DOCS_SMOKE_PASSED");
                return 0;
        }
        return null;
    }

    // The editor reloads the game after a rebuild only if it loaded it collectible, from where Build writes it.
    private static string? GameAssemblyProblem()
    {
        var games = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == "showcase").ToArray();
        if (games is not [var game])
            return $"expected one loaded game assembly, found {games.Length}";
        var context = AssemblyLoadContext.GetLoadContext(game);
        if (context?.IsCollectible != true)
            return "the game loaded into a context the editor cannot unload";
        // GodotPlugins loads the game from memory, so only its load context knows the file.
        var path = context.GetType().GetProperty("AssemblyLoadedPath")?.GetValue(context) as string;
        var buildDir = Path.GetFullPath(
            Path.Combine(ProjectSettings.GlobalizePath("res://"), ".godot", "mono", "temp", "bin", "Debug"));
        return string.Equals(Path.GetDirectoryName(path), buildDir, StringComparison.OrdinalIgnoreCase)
            ? null
            : $"the game loaded from {path}, not from {buildDir}";
    }

    private void Advance() => _stage++;

    private void SelectBeacon()
    {
        var root = _editor.GetEditedSceneRoot();
        if (root?.SceneFilePath != ScenePath)
        {
            // Also wins over the scenes the editor restores from its last session.
            _editor.OpenSceneFromPath(ScenePath);
            return;
        }
        _beacon = root.GetNode("Beacon");
        _editor.GetSelection().Clear();
        _editor.GetSelection().AddNode(_beacon);
        _editor.EditNode(_beacon);
        if (!smoke)
        {
            Console.WriteLine("Beacon selected: hover its properties in the inspector, or press F1 and search for Beacon.");
            _stage = -1;
            return;
        }
        Advance();
    }

    private void ExpectTooltip(string property, string expected, string? editedClass = null)
    {
        _waiting = $"the inspector tooltip '{expected}'" + (editedClass is null ? "" : $" on a {editedClass}");
        foreach (var node in _editor.GetInspector().FindChildren("*", "EditorProperty", true, false))
        {
            if (node is EditorProperty editorProperty && editorProperty.GetEditedProperty().ToString() == property
                && editorProperty.TooltipText == expected
                && (editedClass is null || editorProperty.GetEditedObject()?.IsClass(editedClass) == true))
            {
                Console.WriteLine($"Inspector tooltip for {property}" + (editedClass is null ? "" : $" on a {editedClass}")
                                  + $": {expected}");
                Advance();
                return;
            }
        }
    }

    private void ExpectHelpPage(string docName, string[] expected)
    {
        _waiting = $"the class reference page {docName} to show its docs";
        var now = _clock.Elapsed.TotalSeconds;
        if (now >= _nextHelpRequest)
        {
            // Retried: the editor adds C# docs once its own script doc cache has loaded.
            _nextHelpRequest = now + 1;
            _editor.GetScriptEditor().GotoHelp($"class_name:{docName}");
        }
        foreach (var page in _editor.GetScriptEditor().FindChildren("*", "RichTextLabel", true, false))
        {
            if (page.GetParent()?.IsClass("EditorHelp") != true || page is not RichTextLabel label)
                continue;
            var text = label.GetParsedText();
            if (!text.Contains(expected[0], StringComparison.Ordinal))
                continue;
            _lastHelp = text;
            if (expected.All(snippet => text.Contains(snippet, StringComparison.Ordinal)))
            {
                Console.WriteLine($"Class reference page {docName}: {expected.Length} doc snippets found");
                _nextHelpRequest = 0;
                Advance();
            }
            return;
        }
    }
}
