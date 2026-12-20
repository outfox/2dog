extends Node

signal tick(value: int)
var answer := 0

func wait_for_tick(offset: int = 2) -> int:
	var value: int = await tick
	return value + offset

func listen(other) -> void:
	answer = await other.wait_for_tick()

func twice() -> void:
	var first: int = await tick
	var second: int = await tick
	answer = first + second

func listen_signal(source: Signal) -> void:
	answer = await source

func seconds(amount: float):
	await get_tree().create_timer(amount).timeout

func after_timer() -> void:
	await seconds(0.0)
	answer = 42

func until(source: Signal, expected: int) -> void:
	while true:
		var value = await source
		if value == expected:
			break
	answer = expected
