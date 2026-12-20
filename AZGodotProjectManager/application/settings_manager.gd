extends RefCounted

const EnvironmentSettings = preload("res://models/environment_settings.gd")
const ProjectRecord = preload("res://models/project_record.gd")
const Status = ProjectRecord.BuildStatus
const LANGUAGES := ["zh_CN", "en"]

var language: String
var last_parent: String
var _path: String
var _config := ConfigFile.new()

func _init(path: String) -> void:
	_path = path
	if FileAccess.file_exists(path):
		_config.load(path)
	language = _config.get_value("ui", "language", "")
	if language not in LANGUAGES:
		language = "zh_CN" if OS.get_locale_language() == "zh" else "en"
	last_parent = _config.get_value("projects", "last_parent", "")

func read_environment() -> EnvironmentSettings:
	var settings := EnvironmentSettings.new()
	settings.engine_path = _config.get_value("environment", "engine_path", "")
	settings.engine_version = _config.get_value("environment", "engine_version", "")
	settings.sdk_path = _config.get_value("environment", "sdk_path", "")
	return settings

func read_projects() -> Dictionary[String, ProjectRecord]:
	var records: Dictionary[String, ProjectRecord] = {}
	var items: Dictionary = _config.get_value("projects", "items", {})
	for path in items:
		var record := ProjectRecord.new(path)
		var entry: Dictionary = items[path]
		match entry.get("build", ""):
			"building":
				record.status = Status.FAILED
				record.issue = "The last build was interrupted. Retry to continue."
			"failed":
				record.status = Status.FAILED
				record.issue = entry.get("issue", "")
				record.args = entry.get("args", [])
				record.message = entry.get("message", "")
			"ready":
				record.status = Status.SUCCEEDED
		records[path] = record
	return records

func save(records: Dictionary[String, ProjectRecord], environment: EnvironmentSettings) -> Error:
	_config.set_value("ui", "language", language)
	_config.set_value("projects", "last_parent", last_parent)
	_config.set_value("environment", "engine_path", environment.engine_path)
	_config.set_value("environment", "engine_version", environment.engine_version)
	_config.set_value("environment", "sdk_path", environment.sdk_path)

	# Keep unknown fields intact when changing the build record.
	var items: Dictionary = _config.get_value("projects", "items", {})
	for path in records:
		var record := records[path]
		var entry: Dictionary = items.get(path, {})
		for key in ["build", "issue", "args", "message"]:
			entry.erase(key)
		match record.status:
			Status.BUILDING:
				entry["build"] = "building"
			Status.SUCCEEDED:
				entry["build"] = "ready"
			Status.FAILED:
				entry["build"] = "failed"
				entry["issue"] = record.issue
				if not record.args.is_empty():
					entry["args"] = record.args
				if not record.message.is_empty():
					entry["message"] = record.message
		items[path] = entry
	_config.set_value("projects", "items", items)
	return _config.save(_path)
