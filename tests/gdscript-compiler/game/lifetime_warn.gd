extends RefCounted

func write_and_close(path: String) -> void:
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f != null:
		f.store_string("hello")
		f.close()

func encrypted_round_trip(path: String) -> bool:
	var writer := FileAccess.open_encrypted_with_pass(path, FileAccess.WRITE, "fixture")
	if writer == null:
		return false
	writer.store_string("saved")
	writer.close()
	var reader := FileAccess.open_encrypted_with_pass(path, FileAccess.READ, "fixture")
	if reader == null:
		return false
	var text := reader.get_as_text()
	reader.close()
	return text == "saved"
