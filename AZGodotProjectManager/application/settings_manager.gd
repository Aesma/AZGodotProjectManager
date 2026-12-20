extends RefCounted

const EnvironmentSettings = preload("res://models/environment_settings.gd")
const ProjectRecord = preload("res://models/project_record.gd")
const BuildRequest = preload("res://models/build_request.gd")
const BuildResult = preload("res://models/build_result.gd")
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
		if record.status == Status.FAILED:
			_restore_request(record, entry.get("build_request", {}))
		records[path] = record
	return records

# Persist names so enum order can change without changing the file format.
func _restore_request(record: ProjectRecord, data: Dictionary) -> void:
	var action: String = data.get("action", "")
	if not BuildRequest.Action.has(action):
		return
	record.request = BuildRequest.new(
		record.root, BuildRequest.Action[action],
		data.get("formats", PackedStringArray()), data.get("configuration", "")
	)
	var stage: String = data.get("stage", "")
	record.stage = BuildResult.Stage.get(stage, record.request.steps[0])

func _encode_request(record: ProjectRecord) -> Dictionary:
	var request := record.request
	var data := {
		"action": BuildRequest.Action.find_key(request.action),
		"stage": BuildResult.Stage.find_key(record.stage)
	}
	if not request.project_formats.is_empty():
		data["formats"] = request.project_formats
	if not request.configuration.is_empty():
		data["configuration"] = request.configuration
	return data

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
		for key in ["build", "issue", "args", "message", "build_request"]:
			entry.erase(key)
		if record.request != null and record.status in [Status.BUILDING, Status.FAILED]:
			entry["build_request"] = _encode_request(record)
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
