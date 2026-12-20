extends RefCounted

class Pt:
	var x: int = 0
	var y: int = 0

static var counter: int = 0

func write_point(point: Pt, value: Variant) -> void:
	point.x = value

func typed_loop(n: int) -> float:
	var acc: float = 0.0
	for i: int in n:
		acc += sqrt(float(i)) * 0.5
		if i % 3 == 0:
			acc -= 1.0
	return acc

func untyped_loop(n):
	var acc = 0.0
	for i in n:
		acc += sqrt(float(i)) * 0.5
		if i % 3 == 0:
			acc -= 1.0
	return acc

func vec_loop(n: int) -> Vector2:
	var v := Vector2(1.0, 0.5)
	var p := Vector2.ZERO
	for i: int in n:
		p += v * 0.016
		if p.x > 10.0:
			p.x = 0.0
	return p

func engine_loop(node: Node2D, n: int) -> void:
	for i: int in n:
		node.position = node.position + Vector2(0.1, 0.1)

func alloc_loop(n: int) -> int:
	var s: int = 0
	for i: int in n:
		var p := Pt.new()
		p.x = i
		s += p.x
	return s

func array_loop(n: int) -> int:
	var a: Array = []
	for i: int in n:
		a.append(i)
	var s: int = 0
	for i: int in n:
		s += a[i]
	return s

func string_loop(n: int) -> int:
	var total: int = 0
	for i: int in n:
		var s: String = "item_" + str(i)
		total += s.length()
	return total

func dyn_call_loop(obj, n):
	var r = 0
	for i in n:
		r = obj.bump(1)
	return r

func match_test(val) -> String:
	match val:
		0:
			return "zero"
		1, 2:
			return "small"
		[var a, var b]:
			return "pair:" + str(a) + "," + str(b)
		{"k": var v}:
			return "dict:" + str(v)
		_:
			return "other"

func lambda_test(base: int) -> int:
	var add := func(x: int) -> int:
		return base + x * 2
	return add.call(5) + add.call(10)

func dict_and_ops_test() -> int:
	var d := {"a": 10, "b": 20}
	var ok := ("a" in d) and not ("z" in d)
	var pick := 100 if ok else 0
	return pick + d["a"] + d["b"]

func static_counter_test() -> int:
	counter += 1
	return counter
