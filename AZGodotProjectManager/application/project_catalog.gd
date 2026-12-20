extends RefCounted

const ProjectInfo = preload("res://models/project_info.gd")
const ProjectRecord = preload("res://models/project_record.gd")
const ProjectReader = preload("res://services/project/project_reader.gd")
const BuildRequest = preload("res://models/build_request.gd")
const BuildResult = preload("res://models/build_result.gd")

var records: Dictionary[String, ProjectRecord]
var _cache: Dictionary[String, ProjectInfo] = {}

func _init(existing: Dictionary[String, ProjectRecord]) -> void:
	records = existing

func key(path: String) -> String:
	var normalized := ProjectReader.normalize(path)
	if OS.get_name() == "Windows":
		for existing in records:
			if normalized.nocasecmp_to(existing) == 0:
				return existing
	return normalized

func register_project(path: String) -> ProjectInfo:
	var root := key(path)
	var info := ProjectReader.read(root)
	if info.availability == ProjectInfo.Availability.AVAILABLE:
		if not records.has(root):
			records[root] = ProjectRecord.new(root)
		_cache[root] = info
	return info

func get_project(path: String) -> ProjectInfo:
	if not _cache.has(path):
		_cache[path] = ProjectReader.read(path)
	return _cache[path]

func get_projects() -> Array[ProjectInfo]:
	var listed: Array[ProjectInfo] = []
	for path in records:
		listed.append(get_project(path))
	return listed

func invalidate() -> void:
	_cache.clear()

func record_started(request: BuildRequest) -> void:
	var record := ProjectRecord.new(request.project_path)
	record.status = ProjectRecord.BuildStatus.BUILDING
	record.request = request
	record.stage = request.steps[0]
	records[record.root] = record

func record_finished(path: String, result: BuildResult) -> void:
	var record := records[path]
	record.status = ProjectRecord.BuildStatus.SUCCEEDED if result.success else ProjectRecord.BuildStatus.FAILED
	record.stage = result.stage
	record.issue = result.issue
	record.args = result.args
	record.message = result.message
	_cache.erase(path)
