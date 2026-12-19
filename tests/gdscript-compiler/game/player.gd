class_name Player
extends Node2D

signal died(reason)

@export var speed: float = 1.0
var health: int = 100
var hits: int = 0

func take_damage(amount: int) -> int:
	health -= amount
	if health <= 0:
		died.emit("enemy")
	return health

func _on_enemy_hit() -> void:
	hits += 1
