extends RefCounted

const GodotVersion = preload("res://services/godot/godot_version.gd")
const BuildResult = preload("res://models/build_result.gd")
const TAG := "10.0.0-stable"
const URL := "https://codeload.github.com/godotengine/godot-cpp/zip/refs/tags/" + TAG

static func valid(path: String, api := "") -> bool:
	if path.is_empty() or not FileAccess.file_exists(path.path_join("CMakeLists.txt")):
		return false
	for version in GodotVersion.supported_apis:
		if (
			(api.is_empty() or api == version)
			and FileAccess.file_exists(path.path_join("gdextension/extension_api-%s.json" % version.replace(".", "-")))
		):
			return true
	return false

static func check_api(api: String, sdk: String) -> BuildResult:
	if api.is_empty():
		return BuildResult.new(BuildResult.Stage.PREPARE, "No Godot version in project.godot [application] config/features.")
	if api not in GodotVersion.supported_apis:
		return BuildResult.new(BuildResult.Stage.PREPARE, "Project uses Godot %s. Supported versions: %s.", [api, GodotVersion.api_range_text()])
	if not valid(sdk, api):
		return BuildResult.new(BuildResult.Stage.PREPARE, "Select godot-cpp with the Godot %s API in Environment Settings.", [api])
	return BuildResult.new(BuildResult.Stage.PREPARE)
