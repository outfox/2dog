using Godot;
using Godot.Collections;

namespace twodog;

/// <summary>
/// A script that only carries class docs: <c>ScriptEditor.update_docs_from_script</c> adds whatever its
/// <c>get_documentation()</c> returns to the editor's class reference. Godot's generators make the override callable.
/// </summary>
internal sealed partial class ScriptDocCarrier : ScriptExtension
{
    public Array<Dictionary> Docs = [];

    public override Array<Dictionary> _GetDocumentation() => Docs;
}
