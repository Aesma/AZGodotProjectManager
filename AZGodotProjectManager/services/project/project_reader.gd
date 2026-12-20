extends RefCounted

const ProjectInfo = preload("res://models/project_info.gd")
const GodotVersion = preload("res://services/godot/godot_version.gd")
const SECTION := "AZGodotBuildTool"

static func normalize(path: String) -> String:
	return path.replace("\\", "/").simplify_path()

static func settings(root: String) -> String:
	return root.path_join("project.godot")

static func modules_exist(root: String) -> bool:
	var dirs := PackedStringArray([root.path_join("Source")])
	var addons := root.path_join("addons")
	if DirAccess.dir_exists_absolute(addons):
		for addon in DirAccess.get_directories_at(addons):
			dirs.append(addons.path_join(addon).path_join("Source"))
	for dir in dirs:
		if DirAccess.dir_exists_absolute(dir):
			for module in DirAccess.get_directories_at(dir):
				if _has_cpp(dir.path_join(module), true):
					return true
	return false

static func _has_cpp(root: String, headers: bool) -> bool:
	var access := DirAccess.open(root)
	if access == null:
		return false
	for file in access.get_files():
		var ext := file.get_extension().to_lower()
		if ext in ["cpp", "cc", "cxx"] or (headers and ext in ["hpp", "hxx", "hh", "h"]):
			return true
	for part in access.get_directories():
		var child := root.path_join(part)
		if (
			part.begins_with(".")
			or part.to_lower() in ["thirdparty", "third_party", "godot-cpp", "build", "bin", "obj"]
			or access.is_link(part)
		):
			continue
		if not FileAccess.file_exists(settings(child)) and _has_cpp(child, headers):
			return true
	return false

static func read(root: String) -> ProjectInfo:
	var info := ProjectInfo.new(root)
	var cfg := ConfigFile.new()
	var path := settings(root)
	if not FileAccess.file_exists(path):
		info.availability = ProjectInfo.Availability.MISSING
		return info
	if cfg.load(path) != OK:
		info.availability = ProjectInfo.Availability.INVALID
		return info
	info.name = str(cfg.get_value("application", "config/name", info.name))
	info.version = GodotVersion.project_api(cfg)
	info.time = FileAccess.get_modified_time(path)
	var icon := str(cfg.get_value("application", "config/icon", ""))
	if icon.begins_with("res://"):
		info.icon = root.path_join(icon.trim_prefix("res://"))
	var modules := modules_exist(root)
	if modules and cfg.has_section(SECTION):
		info.native_status = ProjectInfo.NativeStatus.MANAGED
	elif modules or _has_cpp(root, false):
		info.native_status = ProjectInfo.NativeStatus.NATIVE
	return info
