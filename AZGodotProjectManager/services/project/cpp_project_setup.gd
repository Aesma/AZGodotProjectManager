extends RefCounted

const BuildResult = preload("res://models/build_result.gd")
const ProjectReader = preload("res://services/project/project_reader.gd")
const ProjectCreator = preload("res://services/project/project_creator.gd")
const GodotVersion = preload("res://services/godot/godot_version.gd")
const SDK = preload("res://services/godot/godot_cpp_sdk.gd")

static func prepare(root: String, sdk: String, build_tool_path: String) -> BuildResult:
	var cfg := ConfigFile.new()
	var path := ProjectReader.settings(root)
	if cfg.load(path) != OK:
		return BuildResult.new(BuildResult.Stage.PREPARE, "Could not read %s", [path])
	var check := SDK.check_api(GodotVersion.project_api(cfg), sdk)
	if not check.success:
		return check
	if not FileAccess.file_exists(build_tool_path):
		return BuildResult.new(BuildResult.Stage.PREPARE, "AZGodotBuildTool.dll not found: %s", [build_tool_path])

	var text := FileAccess.get_file_as_string(path)
	var updated := _update_settings(text, sdk, build_tool_path)
	if not ProjectReader.modules_exist(root):
		var result := _create_module(root)
		if not result.success:
			return result
	if updated != text:
		var temp := path + ".azgodotprojectmanager-" + str(Time.get_ticks_usec()) + ".tmp"
		var err := ProjectCreator.write_text(temp, updated)
		if err == OK:
			err = DirAccess.rename_absolute(temp, path)
		if err != OK:
			DirAccess.remove_absolute(temp)
			return BuildResult.new(BuildResult.Stage.PREPARE, "Could not update project.godot: %s", [error_string(err)])
	return BuildResult.new(BuildResult.Stage.PREPARE)

static func _create_module(root: String) -> BuildResult:
	var module := root.path_join("Source/Gameplay")
	# Stage the pair together. A retry cannot mistake a half-written module for an existing one.
	var staged := root.path_join(".build/launcher-template-" + str(Time.get_ticks_usec()))
	for spec in [
		["Public/ProjectNode.hpp", "ProjectNode.hpp.txt"],
		["Private/ProjectNode.cpp", "ProjectNode.cpp.txt"]
	]:
		var dest := staged.path_join(spec[0])
		var content := FileAccess.get_file_as_string("res://templates/" + str(spec[1]))
		if content.is_empty() or ProjectCreator.write_text(dest, content.replace("\r\n", "\n").replace("\n", "\r\n")) != OK:
			return BuildResult.new(BuildResult.Stage.PREPARE, "Could not create C++ source file: %s", [dest])
	if DirAccess.dir_exists_absolute(module):
		# Leave an existing, non-native Gameplay directory intact.
		module = root.path_join("Source/ProjectNative")
	if (
		DirAccess.make_dir_recursive_absolute(module.get_base_dir()) != OK
		or DirAccess.rename_absolute(staged, module) != OK
	):
		return BuildResult.new(BuildResult.Stage.PREPARE, "Could not create C++ module: %s", [module])
	return BuildResult.new(BuildResult.Stage.PREPARE)

# Replace only the two tool paths, preserving all unrelated project settings.
static func _update_settings(text: String, sdk: String, build_tool_path: String) -> String:
	var newline := "\r\n" if text.contains("\r\n") else "\n"
	var lines := text.replace("\r\n", "\n").trim_suffix("\n").split("\n")
	var begin := -1
	var end := lines.size()
	for i in lines.size():
		var line := lines[i].get_slice(";", 0).strip_edges()
		if line == "[" + ProjectReader.SECTION + "]":
			begin = i
		elif begin >= 0 and line.begins_with("["):
			end = i
			break
	var keys := {"tool_path": build_tool_path, "godot_cpp_path": sdk}
	if begin < 0:
		lines.append("")
		lines.append("[" + ProjectReader.SECTION + "]")
		end = lines.size()
	else:
		for i in range(begin + 1, end):
			var key := lines[i].get_slice("=", 0).strip_edges()
			if keys.has(key):
				lines[i] = key + "=" + JSON.stringify(keys[key])
				keys.erase(key)
	for key in keys:
		lines.insert(end, str(key) + "=" + JSON.stringify(keys[key]))
		end += 1
	return newline.join(lines) + newline
