extends RefCounted

var v: int = 0

func bump(by: int) -> int:
	v += by
	return v
