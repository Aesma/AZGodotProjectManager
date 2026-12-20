extends Node

const BuildRequest = preload("res://models/build_request.gd")
const BuildResult = preload("res://models/build_result.gd")
const ProjectRecord = preload("res://models/project_record.gd")
const EnvironmentSettings = preload("res://models/environment_settings.gd")
const BuildToolClient = preload("res://services/build/build_tool_client.gd")
const ProjectInfo = preload("res://models/project_info.gd")
const ProjectReader = preload("res://services/project/project_reader.gd")
const Stage = BuildResult.Stage
const CppProjectSetup = preload("res://services/project/cpp_project_setup.gd")

signal task_queued(request: BuildRequest)
signal task_started(request: BuildRequest)
signal stage_changed(request: BuildRequest, stage: BuildResult.Stage)
signal task_output(request: BuildRequest, text: String)
signal task_finished(request: BuildRequest, result: BuildResult)

var _pending: Array[BuildRequest] = []
var _current: BuildRequest
var _logs: Dictionary[String, String] = {}
var _environment: EnvironmentSettings
var _tool: BuildToolClient

func _init(environment: EnvironmentSettings, tool: BuildToolClient) -> void:
	_environment = environment
	_tool = tool

func request_for(path: String) -> BuildRequest:
	if _current != null and _current.project_path == path:
		return _current
	for request in _pending:
		if request.project_path == path:
			return request
	return null

func status(path: String) -> ProjectRecord.BuildStatus:
	var request := request_for(path)
	if request == null:
		return ProjectRecord.BuildStatus.IDLE
	return ProjectRecord.BuildStatus.BUILDING if request == _current else ProjectRecord.BuildStatus.QUEUED

func log_for(path: String, fallback := "") -> String:
	return _logs.get(path, fallback)

func enqueue(request: BuildRequest) -> void:
	if status(request.project_path) != ProjectRecord.BuildStatus.IDLE:
		return
	_pending.append(request)
	task_queued.emit(request)
	if _current == null and _pending.size() == 1:
		_run_next.call_deferred()

func _run_next() -> void:
	if _current != null or _pending.is_empty():
		return
	_current = _pending.pop_front()
	_logs[_current.project_path] = ""
	task_started.emit(_current)
	var result := await _execute(_current)
	var finished := _current
	_current = null
	task_finished.emit(finished, result)
	if not _pending.is_empty():
		_run_next.call_deferred()

func _execute(request: BuildRequest) -> BuildResult:
	var output := _append.bind(request)
	var result: BuildResult
	for stage in request.steps:
		if result != null:
			stage_changed.emit(request, stage)
		if stage == Stage.PREPARE:
			result = CppProjectSetup.prepare(request.project_path, _environment.sdk_path, _tool.path)
		else:
			# A queued project can disappear. The CLI otherwise searches parent directories.
			var info := ProjectReader.read(request.project_path)
			if info.availability != ProjectInfo.Availability.AVAILABLE:
				return BuildResult.new(stage, "Could not read %s", [ProjectReader.settings(request.project_path)])
			if info.native_status != ProjectInfo.NativeStatus.MANAGED:
				return BuildResult.new(stage, "This project no longer has C++ enabled.")
			result = await _run_command(stage, request, output)
		if not result.success:
			break
	return result

func _run_command(stage: BuildResult.Stage, request: BuildRequest, output: Callable) -> BuildResult:
	match stage:
		Stage.GENERATE:
			return await _tool.generate(request, output)
		Stage.BUILD:
			return await _tool.build(request, output)
		Stage.REBUILD:
			return await _tool.rebuild(request, output)
		Stage.CLEAN:
			return await _tool.clean(request, output)
	return BuildResult.new(stage, "Unsupported build operation.")

func _append(text: String, request: BuildRequest) -> void:
	var path := request.project_path
	_logs[path] = (_logs[path] + text).right(40000)
	task_output.emit(request, text)
