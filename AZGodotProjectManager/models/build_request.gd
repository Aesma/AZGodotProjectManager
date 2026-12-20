extends RefCounted

# One project setup and its first generate/build pair share these options.
var project_path: String
var project_formats: PackedStringArray
var configuration: String

func _init(path: String, formats := PackedStringArray(), config := "") -> void:
	project_path = path
	project_formats = formats.duplicate()
	configuration = config
