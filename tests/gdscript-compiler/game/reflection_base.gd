extends RefCounted

func has_script_properties() -> bool:
	return not get_script().get_script_property_list().is_empty()
