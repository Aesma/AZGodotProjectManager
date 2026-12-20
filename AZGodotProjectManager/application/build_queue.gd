extends Node

const BuildRequest = preload("res://models/build_request.gd")
const BuildResult = preload("res://models/build_result.gd")
const ProjectRecord = preload("res://models/project_record.gd")
const EnvironmentSettings = preload("res://models/environment_settings.gd")
const BuildToolClient = preload("res://services/build/build_tool_client.gd")
const CppProjectSetup = preload("res://services/project/cpp_project_setup.gd")

signal task_queued(request: BuildRequest)
signal task_started(request: BuildRequest)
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

func status(path: String) -> ProjectRecord.BuildStatus:
	if _current != null and _current.project_path == path:
		return ProjectRecord.BuildStatus.BUILDING
	for request in _pending:
		if request.project_path == path:
			return ProjectRecord.BuildStatus.QUEUED
	return ProjectRecord.BuildStatus.IDLE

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
	var setup := CppProjectSetup.prepare(request.project_path, _environment.sdk_path, _tool.path)
	if not setup.success:
		return setup
	var output := _append.bind(request)
	var generated := await _tool.generate(request, output)
	if not generated.success:
		return generated
	return await _tool.build(request, output)

func _append(text: String, request: BuildRequest) -> void:
	var path := request.project_path
	_logs[path] = (_logs[path] + text).right(40000)
	task_output.emit(request, text)
