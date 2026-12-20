extends Node

const Helper = preload("res://addons/interop/helper.gd")
const MAGIC_NUMBER = 42
@onready var answer: int = Helper.double_it(21)
@export var follow_position := true
@export var angular_smooth_time: float = 0.15

func compiled_marker() -> int:
	return answer

func _get(property: StringName) -> Variant:
	if property == &"dynamic_answer":
		return answer
	return null

func probe() -> bool:
	var queue: Array[int] = []
	var lookup: Dictionary[String, int] = {}
	if queue or lookup:
		return false
	queue.append(1)
	lookup["item"] = 2
	return queue and lookup and Engine.get_process_frames() >= 0
