@tool
extends EditorPlugin

class Probe extends EditorExportPlugin:
    func _get_name() -> String:
        return "BakeProbe"

    func _export_file(path: String, _type: String, _features: PackedStringArray) -> void:
        if path != "res://main.tscn":
            return
        push_error("Unrelated exporter error")
        if OS.get_environment("TWODOG_TEST_BAD_SHADER") == "1":
            var shader := Shader.new()
            shader.code = "shader_type spatial; void fragment() { ALBEDO = invalid_probe_value; }"
            shader.get_shader_uniform_list()

var probe := Probe.new()

func _enter_tree():
    add_export_plugin(probe)

func _exit_tree():
    remove_export_plugin(probe)
