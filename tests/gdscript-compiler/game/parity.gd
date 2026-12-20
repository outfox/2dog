extends Node3D

enum Flags { FIRST = 1 << 2, SECOND = FIRST << 1 }
const MAX_HP = 100
signal changed(amount: int)

var samples: Array[int] = [1, 2]
var scores: Dictionary[String, int] = {"first": 1}
var bindings: Dictionary[String, Variant] = {"first": 1}
var active := true
var weight := 0.15
var title := "initial"
var tag := &"initial"
var location := ^"Start"
var offset_3d := Vector3(1, 2, 3)
var tint := Color.RED
var packed := PackedByteArray([1, 2])
var target_node: Node3D
var asset: Resource
var anything: Variant = 42
var checks := 0
@export var hp: int = 0:
	set(value):
		hp = clampi(value, 0, MAX_HP)
		changed.emit(hp)
	get:
		return hp + 1

func move_to(
	target: Vector3 = Vector3(1, 2, 3),
	offset: int = 7
) -> int:
	position = target
	return int(position.y) + offset

func capture() -> int:
	var value := 5
	var read := func(): return value
	value = 9
	return read.call()

func unicode_count() -> int:
	var text := "a😀z"
	var size := text.length()
	for letter in text:
		size += len(letter)
	return size + text.find("z")

func _check() -> bool:
	checks += 1
	return true

func check_assert() -> int:
	assert(_check())
	return checks

func precise_vector() -> Vector2:
	return Vector2(1.0000000001, -2.0000000002)
