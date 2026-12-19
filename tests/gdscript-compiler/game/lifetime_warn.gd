extends RefCounted

func write_and_close(path: String) -> void:
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f != null:
		f.store_string("hello")
		f.close()
