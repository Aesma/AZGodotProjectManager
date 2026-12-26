extends Node

const SettingsManager = preload("res://application/settings_manager.gd")
const EnvironmentManager = preload("res://application/environment_manager.gd")
const ProjectCatalog = preload("res://application/project_catalog.gd")
const BuildQueue = preload("res://application/build_queue.gd")
const ProjectRecord = preload("res://models/project_record.gd")
const ProjectInfo = preload("res://models/project_info.gd")
const BuildRequest = preload("res://models/build_request.gd")
const BuildResult = preload("res://models/build_result.gd")
const ProjectReader = preload("res://services/project/project_reader.gd")
const ProjectScanner = preload("res://services/project/project_scanner.gd")
const ProjectCreator = preload("res://services/project/project_creator.gd")
const GodotLauncher = preload("res://services/godot/godot_launcher.gd")
const GodotVersion = preload("res://services/godot/godot_version.gd")
const SDK = preload("res://services/godot/godot_cpp_sdk.gd")
const BuildToolClient = preload("res://services/build/build_tool_client.gd")

const Action = BuildRequest.Action
const Stage = BuildResult.Stage

signal projects_changed(preferred_path: String)
signal scan_changed(scanning: bool)
signal conversion_offered(candidates: Array[ProjectInfo])
signal notice(title: String, message: String)
signal environment_required(engine: bool, message: String)
signal build_started
signal output_changed(path: String)

var settings: SettingsManager
var environment: EnvironmentManager
var catalog: ProjectCatalog
var _queue: BuildQueue
var _tool: BuildToolClient
var _scan: Thread
var _listed_metadata: Array = []

func _init(store: SettingsManager, env: EnvironmentManager, projects: ProjectCatalog, queue: BuildQueue, tool: BuildToolClient) -> void:
	settings = store
	environment = env
	catalog = projects
	_queue = queue
	_tool = tool
	environment.changed.connect(_save)
	_queue.task_queued.connect(func(request: BuildRequest): projects_changed.emit(request.project_path))
	_queue.task_started.connect(_started)
	_queue.stage_changed.connect(_stage_changed)
	_queue.task_output.connect(func(request: BuildRequest, _text: String): output_changed.emit(request.project_path))
	_queue.task_finished.connect(_finished)

func _save() -> void:
	var error := settings.save(catalog.records, environment.settings)
	if error != OK:
		notice.emit("Could not save settings", error_string(error))

func change_language(locale: String) -> void:
	settings.language = locale
	TranslationServer.set_locale(locale)
	_save()

func _metadata(projects: Array[ProjectInfo]) -> Array:
	var snapshot := []
	for info in projects:
		var icon_time := 0
		if not info.icon.is_empty() and FileAccess.file_exists(info.icon):
			icon_time = FileAccess.get_modified_time(info.icon)
		snapshot.append([info.root, info.name, info.version, info.time, info.icon, icon_time,
			info.availability, info.native_status])
	return snapshot

func get_projects() -> Array[ProjectInfo]:
	var projects := catalog.get_projects()
	_listed_metadata = _metadata(projects)
	return projects

func refresh_metadata() -> void:
	catalog.invalidate()
	if _metadata(catalog.get_projects()) != _listed_metadata:
		projects_changed.emit("")

func open_project(path: String) -> void:
	if path.is_empty():
		return
	if not FileAccess.file_exists(ProjectReader.settings(path)):
		notice.emit("Could not open project", tr("File not found: %s") % ProjectReader.settings(path))
		return
	_launch(path)

func open_manager() -> void:
	_launch("")

func _launch(path: String) -> void:
	if not GodotLauncher.available(environment.settings):
		environment_required.emit(true, "Select a compatible Godot editor first.")
	elif GodotLauncher.launch(environment.settings, path) < 0:
		notice.emit("Could not launch Godot", environment.settings.engine_path)

func create_project(parent: String, title: String, cpp: bool) -> bool:
	var api := GodotVersion.new_project_api(environment.settings.engine_version)
	if cpp:
		var check := SDK.check_api(api, environment.settings.sdk_path)
		if not check.success:
			notice.emit("C++ tools are not ready", tr(check.issue) % check.args)
			return false
		if not FileAccess.file_exists(_tool.path):
			notice.emit("C++ tools are not ready", tr("Build tool not found: %s") % _tool.path)
			return false
	parent = ProjectReader.normalize(parent.strip_edges())
	var result := ProjectCreator.create(parent, title, cpp, api)
	if not result.error.is_empty():
		notice.emit("Could not create project", result.error)
		return false
	settings.last_parent = parent
	_register_paths([result.root], false)
	if cpp:
		request_enable(result.root)
	return true

func import_path(path: String) -> void:
	var is_dir := DirAccess.dir_exists_absolute(path)
	var root := path if is_dir else path.get_base_dir()
	if (not is_dir and path.get_file() != "project.godot") or not FileAccess.file_exists(ProjectReader.settings(root)):
		notice.emit("Could not import project", "Select project.godot or the folder containing it.")
		return
	_register_paths([root], true)

func scan_path(path: String) -> void:
	if _scan != null:
		return
	_scan = Thread.new()
	var error := _scan.start(ProjectScanner.scan.bind(path))
	if error != OK:
		_scan = null
		notice.emit("Could not scan folder", error_string(error))
		return
	scan_changed.emit(true)
	while _scan.is_alive():
		await get_tree().process_frame
	var paths: PackedStringArray = _scan.wait_to_finish()
	_scan = null
	scan_changed.emit(false)
	if paths.is_empty():
		notice.emit("Scan complete", "No project.godot files were found in this folder.")
	else:
		_register_paths(paths, true)

func _register_paths(paths: PackedStringArray, offer_cpp: bool) -> void:
	var candidates: Array[ProjectInfo] = []
	var preferred := ""
	for path in paths:
		var info := catalog.register_project(path)
		if info.availability != ProjectInfo.Availability.AVAILABLE:
			notice.emit("Could not read project", ProjectReader.settings(info.root))
			continue
		if info.native_status != ProjectInfo.NativeStatus.MANAGED and _queue.status(info.root) == ProjectRecord.BuildStatus.IDLE:
			candidates.append(info)
		preferred = info.root
	_save()
	projects_changed.emit(preferred)
	if offer_cpp and not candidates.is_empty():
		conversion_offered.emit(candidates)

func _setup_problem() -> String:
	if not environment.sdk_available():
		return "A compatible godot-cpp is required to enable C++."
	if not FileAccess.file_exists(_tool.path):
		return tr("Build tool not found: %s") % _tool.path
	return ""

func enable_selected(paths: PackedStringArray) -> void:
	if not _setup_problem().is_empty():
		environment_required.emit(false, "After setup, click Enable C++ on the project's row.")
		return
	for path in paths:
		request_enable(path)

func _available(path: String) -> bool:
	return (
		catalog.records.has(path)
		and _queue.request_for(path) == null
		and catalog.get_project(path).availability == ProjectInfo.Availability.AVAILABLE
	)

func can_run_action(path: String) -> bool:
	return _available(path) and catalog.get_project(path).native_status == ProjectInfo.NativeStatus.MANAGED

func request_action(path: String, action: BuildRequest.Action) -> void:
	path = catalog.key(path)
	if action == Action.ENABLE_CPP or not can_run_action(path):
		return
	_submit(BuildRequest.new(path, action))

func request_enable(path: String) -> void:
	path = catalog.key(path)
	if not _available(path) or catalog.get_project(path).native_status == ProjectInfo.NativeStatus.MANAGED:
		return
	_submit(BuildRequest.new(path, Action.ENABLE_CPP))

func retry(path: String) -> void:
	path = catalog.key(path)
	if not _available(path):
		return
	var record := catalog.records[path]
	if record.status != ProjectRecord.BuildStatus.FAILED:
		return
	var last := record.request
	# Older records only had the enable workflow and no saved stage.
	if last == null:
		last = BuildRequest.new(path, Action.ENABLE_CPP)
	var request := BuildRequest.new(path, last.action, last.project_formats, last.configuration)
	if request.action == Action.ENABLE_CPP:
		if can_run_action(path):
			request.resume_from(Stage.BUILD if record.stage == Stage.BUILD else Stage.GENERATE)
	elif not can_run_action(path):
		return
	_submit(request)

func _submit(request: BuildRequest) -> void:
	if request.steps[0] == Stage.PREPARE:
		var problem := _setup_problem()
		if not problem.is_empty():
			projects_changed.emit("")
			environment_required.emit(false, problem)
			return
	elif not FileAccess.file_exists(_tool.path):
		notice.emit("C++ tools are not ready", tr("Build tool not found: %s") % _tool.path)
		return
	_queue.enqueue(request)

func build_action(path: String) -> BuildRequest.Action:
	var request := _queue.request_for(path)
	if request == null:
		request = catalog.records[path].request
	return request.action if request != null else Action.ENABLE_CPP

func build_status(path: String) -> ProjectRecord.BuildStatus:
	var status := _queue.status(path)
	return catalog.records[path].status if status == ProjectRecord.BuildStatus.IDLE else status

func build_log(path: String) -> String:
	if not catalog.records.has(path):
		return ""
	var record := catalog.records[path]
	var text := _queue.log_for(path, record.message)
	if not record.issue.is_empty():
		var issue := tr(record.issue)
		if not record.args.is_empty():
			issue = issue % record.args
		text = (text + "\n" + issue).strip_edges()
	return text

func _started(request: BuildRequest) -> void:
	catalog.record_started(request)
	_save()
	build_started.emit()
	projects_changed.emit("")

func _stage_changed(request: BuildRequest, stage: BuildResult.Stage) -> void:
	catalog.records[request.project_path].stage = stage
	_save()

func _finished(request: BuildRequest, result: BuildResult) -> void:
	catalog.record_finished(request.project_path, result)
	_save()
	projects_changed.emit("")

func _exit_tree() -> void:
	if _scan != null and _scan.is_started():
		_scan.wait_to_finish()
