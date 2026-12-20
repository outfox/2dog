extends "res://reflection_base.gd"

var answer: int = 42

func read_answer() -> int:
	return answer if has_script_properties() else 0
