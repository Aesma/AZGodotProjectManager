extends RefCounted

const EnvironmentSettings = preload("res://models/environment_settings.gd")
const GodotVersion = preload("res://services/godot/godot_version.gd")

static func engine_binary(path: String) -> String:
	path = path.replace("\\", "/").simplify_path()
	if OS.get_name() == "macOS" and path.ends_with(".app"):
		return path.path_join("Contents/MacOS/Godot")
	return path

static func available(settings: EnvironmentSettings) -> bool:
	return FileAccess.file_exists(settings.engine_path) and GodotVersion.engine_supported(settings.engine_version)

static func launch(settings: EnvironmentSettings, project_path := "") -> int:
	var args := PackedStringArray(["--project-manager"]) if project_path.is_empty() else PackedStringArray(["--editor", "--path", project_path])
	return OS.create_process(settings.engine_path, args)
