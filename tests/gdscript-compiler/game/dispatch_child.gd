extends "res://dispatch_base.gd"

func widen(value: Variant) -> int:
	return value + 1

func extra(value: int, amount: int = 9) -> int:
	return value + amount

func _notification(what: int) -> void:
	if what == 1010:
		order += "B"
