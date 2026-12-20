extends RefCounted

const ProcessRunner = preload("res://services/process_runner.gd")
const API_RANGE: JSON = preload("res://scripts/godot_api_range.json")
static var supported_apis := _supported_apis()
static var feature_version := RegEx.create_from_string(r"^([0-9]+\.[0-9]+)(?:\.[0-9]+)?$")
static var stable_version := RegEx.create_from_string(r"^([0-9]+\.[0-9]+)(?:\.[0-9]+)?\.stable(?:\.|$)")

static func _supported_apis() -> PackedStringArray:
	var versions := PackedStringArray()
	for minor in range(int(API_RANGE.data.MinMinor), int(API_RANGE.data.MaxMinor) + 1):
		versions.append("%d.%d" % [API_RANGE.data.Major, minor])
	return versions

static func api_range_text() -> String:
	return "%s–%s" % [supported_apis[0], supported_apis[-1]]

static func project_api(cfg: ConfigFile) -> String:
	for feature in cfg.get_value("application", "config/features", PackedStringArray()):
		var matched := feature_version.search(str(feature))
		if matched:
			return matched.get_string(1)
	return ""

static func engine_api(version: String) -> String:
	var matched := stable_version.search(version.strip_edges())
	return matched.get_string(1) if matched else ""

static func engine_supported(version: String) -> bool:
	return engine_api(version) in supported_apis

static func new_project_api(editor_version: String) -> String:
	if not editor_version.is_empty():
		return engine_api(editor_version)
	var host := Engine.get_version_info()
	return "%d.%d" % [host.major, host.minor]

static func check(runner: ProcessRunner, binary: String) -> ProcessRunner.Result:
	if not FileAccess.file_exists(binary):
		return ProcessRunner.Result.new(-1, "", "File not found")
	var result := await runner.run(binary, ["--version"], "", Callable(), 8000)
	var version := result.text.strip_edges()
	if result.code != 0 or not engine_supported(version):
		var detail: String = TranslationServer.translate("Unknown") if version.is_empty() else version.left(150)
		return ProcessRunner.Result.new(-1, "", "Selected version: %s\nSupported versions: Godot %s stable.", [detail, api_range_text()])
	var help := await runner.run(binary, ["--help"], "", Callable(), 8000)
	if help.code != 0 or not help.text.contains("--project-manager"):
		return ProcessRunner.Result.new(-1, "", "This program does not include the project manager. Select the Godot editor.")
	return ProcessRunner.Result.new(0, version)
