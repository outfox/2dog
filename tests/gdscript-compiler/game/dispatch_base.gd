extends Node

var order := ""

func widen(value: int) -> int:
	return value

func extra(value: int) -> int:
	return value

func invoke() -> int:
	return widen(10) + extra(1)

func _notification(what: int) -> void:
	if what == 1010:
		order += "A"
