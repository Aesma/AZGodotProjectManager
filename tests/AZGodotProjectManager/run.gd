extends SceneTree

const EnvironmentManager = preload("res://application/environment_manager.gd")
const Catalog = preload("res://application/project_catalog.gd")
const Settings = preload("res://application/settings_manager.gd")
const Queue = preload("res://application/build_queue.gd")
const Controller = preload("res://application/project_controller.gd")
const Request = preload("res://models/build_request.gd")
const Action = Request.Action
const BuildResult = preload("res://models/build_result.gd")
const ProjectInfo = preload("res://models/project_info.gd")
const Record = preload("res://models/project_record.gd")
const Runner = preload("res://services/process_runner.gd")
const Client = preload("res://services/build/build_tool_client.gd")
const Creator = preload("res://services/project/project_creator.gd")
const Reader = preload("res://services/project/project_reader.gd")
const Setup = preload("res://services/project/cpp_project_setup.gd")
const Scanner = preload("res://services/project/project_scanner.gd")
const SDK = preload("res://services/godot/godot_cpp_sdk.gd")
const Installer = preload("res://services/sdk_installer.gd")
const EnableDialog = preload("res://ui/enable_cpp_dialog.gd")
const ProjectRow = preload("res://ui/project_row.gd")
const MainWindow = preload("res://ui/main_window.gd")

class FakeRunner extends Runner:
	var calls: Array[PackedStringArray] = []
	var directories := PackedStringArray()
	var codes: Array[int] = []
	var version := "4.7.2.stable.official"
	var help := "--project-manager"

	func run(executable: String, arguments: PackedStringArray, working_directory := "", output := Callable(), _timeout_ms := 0) -> Result:
		if arguments[0] == "--version":
			return Result.new(0, version)
		if arguments[0] == "--help":
			return Result.new(0, help)
		calls.append(PackedStringArray([executable]) + arguments)
		directories.append(working_directory)
		var code: int = codes.pop_front() if not codes.is_empty() else 0
		await _tree.process_frame
		if code == -1:
			return Result.new(-1, "", "Could not start %s", [executable])
		var text := working_directory.get_file() + " " + arguments[1] + " output"
		output.call(text)
		return Result.new(code, text)

# Record UI dispatch without opening an editor or changing the fixture projects.
class FocusController extends Controller:
	var calls: Array[String] = []

	func open_project(path: String) -> void:
		calls.append("open " + path.get_file())

	func request_enable(path: String) -> void:
		calls.append("enable " + path.get_file())

	func retry(path: String) -> void:
		calls.append("retry " + path.get_file())

var _checks := 0
var _failed := 0
var _dir := ""
var _sdk := ""
var _dll := ""
var _notices: Array[String] = []
var _offered := PackedStringArray()

func _initialize() -> void:
	if "--output-test" in OS.get_cmdline_user_args():
		print("行".repeat(18000))
		printerr("child stderr")
		printraw("最后一行")
		quit(0)
		return
	_run.call_deferred()

func _check(condition: bool, label: String) -> void:
	_checks += 1
	if not condition:
		_failed += 1
		push_error("FAIL " + label)

func _file(path: String, content := "") -> void:
	_check(Creator.write_text(path, content) == OK, "write fixture " + path)

func _run() -> void:
	_dir = ProjectSettings.globalize_path("res://.build/项目 Test's Folder")
	_sdk = _dir.path_join("sdk")
	_dll = _dir.path_join("tools/Build Tool.dll")
	if "--build-targets-only" in OS.get_cmdline_user_args():
		await _test_processes(true)
		if _failed == 0:
			print("PASS manager build targets (", _checks, " checks)")
		quit(0 if _failed == 0 else 1)
		return
	_file(_dll)
	_file(_sdk.path_join("CMakeLists.txt"))
	_file(_sdk.path_join("gdextension/extension_api-4-7.json"), "{}")
	_check(SDK.valid(_sdk) and not SDK.valid(_sdk, "4.6"), "SDK needs project API")
	_test_files()
	await _test_sdk_install()
	await _test_processes()
	await _test_focus_refresh()
	await _test_application()
	if _failed == 0:
		print("PASS manager tests (", _checks, " checks)")
	quit(0 if _failed == 0 else 1)

func _test_files() -> void:
	var parent := _dir.path_join("files")
	DirAccess.make_dir_recursive_absolute(parent)
	var project := Creator.create(parent, "Plain", false, "4.7")
	_check(project.error.is_empty(), "create plain project")
	var path := project.root
	_check(Reader.read(path).native_status == ProjectInfo.NativeStatus.PLAIN, "plain status")
	_check(not Creator.create(parent, "Plain", false, "4.7").error.is_empty(), "refuse existing project")
	var scene := FileAccess.get_file_as_string(path.path_join("Main.tscn"))
	var cfg := Reader.settings(path)
	_file(cfg, FileAccess.get_file_as_string(cfg) + "\r\n[unrelated]\r\nkeep=123\r\n")
	_file(path.path_join("Source/Gameplay/notes.txt"), "keep")
	var result := Setup.prepare(path, _sdk, _dll)
	_check(result.success, "prepare plain project")
	var cpp := path.path_join("Source/ProjectNative/Private/ProjectNode.cpp")
	_check(FileAccess.file_exists(cpp), "fallback module avoids occupied Gameplay")
	_file(cpp, "// User edit\r\n")
	var before := FileAccess.get_file_as_string(cfg)
	_check(not before.replace("\r\n", "").contains("\n") and not before.contains("\r\r"), "consistent CRLF")
	_check(before.contains("keep=123") and before.count("[AZGodotBuildTool]") == 1, "preserve unrelated section")
	_check(Setup.prepare(path, _sdk, _dll).success, "prepare a second time")
	_check(FileAccess.get_file_as_string(cfg) == before, "config update is idempotent")
	_check(FileAccess.get_file_as_string(cpp).contains("User edit"), "retry preserves edited source")
	_check(FileAccess.get_file_as_string(path.path_join("Main.tscn")) == scene, "preserve existing scene")
	var addon := Creator.create(parent, "Addon", false, "4.7").root
	_file(addon.path_join("addons/tool/Source/Mod/Public/Existing.hpp"))
	_check(Reader.read(addon).native_status == ProjectInfo.NativeStatus.NATIVE, "addon-only module")
	_check(Setup.prepare(addon, _sdk, _dll).success and not DirAccess.dir_exists_absolute(addon.path_join("Source")), "reuse addon")
	var loose := Creator.create(parent, "Loose", false, "4.6").root
	_file(loose.path_join("other/loose.cpp"))
	_check(Reader.read(loose).native_status == ProjectInfo.NativeStatus.NATIVE and not Reader.modules_exist(loose), "loose source")
	_check(not Setup.prepare(loose, _sdk, _dll).success and not DirAccess.dir_exists_absolute(loose.path_join("Source")), "reject mismatched SDK before writing")
	_file(parent.path_join("ignored/.gdignore"))
	_file(parent.path_join("ignored/project.godot"))
	_file(parent.path_join(".hidden/project.godot"))
	_check(Scanner.scan(parent).size() == 3, "skip hidden and ignored folders")
	_check(Reader.read(_dir.path_join("missing")).availability == ProjectInfo.Availability.MISSING, "missing project")

func _test_sdk_install() -> void:
	var archive := _dir.path_join("sdk.zip")
	var zip := ZIPPacker.new()
	_check(zip.open(archive) == OK, "create SDK fixture")
	for file in ["CMakeLists.txt", "gdextension/extension_api-4-7.json"]:
		zip.start_file("godot-cpp/" + file)
		zip.write_file("{}".to_utf8_buffer())
		zip.close_file()
	zip.close()
	var dest := _dir.path_join("installed")
	var error := await Installer.extract(self, archive, _dir.path_join("stage"), dest)
	_check(error.is_empty() and SDK.valid(dest, "4.7"), "offline SDK extraction")

func _editor_command(command: String, config := "debug") -> PackedStringArray:
	return PackedStringArray(["dotnet", _dll, command, "--target", "editor", "--config", config])

func _test_processes(build_targets_only := false) -> void:
	var runner := FakeRunner.new(self)
	var client := Client.new(runner, _dll)
	var request := Request.new(_dir, Action.GENERATE, ["vs", "vscode"])
	var ignore := func(_text): pass
	await client.generate(request, ignore)
	await client.build(request, ignore)
	_check(runner.calls[0] == PackedStringArray([
		"dotnet", _dll, "generate", "--ide", "vs", "--ide", "vscode", "--target", "editor", "--config", "debug"
	]), "multiple explicit formats with Editor Debug")
	_check(runner.calls[1] == _editor_command("build"), "formats only affect generate")

	var enable := Request.new(_dir, Action.ENABLE_CPP)
	await client.generate(enable, ignore)
	await client.build(enable, ignore)
	await client.rebuild(Request.new(_dir, Action.REBUILD), ignore)
	await client.clean(Request.new(_dir, Action.CLEAN), ignore)
	_check(runner.calls[2] == _editor_command("generate"), "enable generates for Editor Debug")
	_check(runner.calls[3] == _editor_command("build"), "enable builds for Editor Debug")
	_check(runner.calls[4] == _editor_command("rebuild"), "rebuild targets Editor Debug")
	_check(runner.calls[5] == _editor_command("clean"), "clean targets Editor Debug")
	_check(enable.configuration.is_empty(), "default leaves the request unchanged")

	var settings := Settings.new(_dir.path_join("manager.cfg"))
	var restored := Record.new(_dir)
	settings._restore_request(restored, {"action": "BUILD"})
	await client.build(restored.request, ignore)
	_check(runner.calls[-1] == _editor_command("build"), "old requests default to Editor Debug")
	settings._restore_request(restored, {"action": "BUILD", "configuration": "release"})
	await client.build(restored.request, ignore)
	_check(runner.calls[-1] == _editor_command("build", "release"), "explicit Release still targets Editor")
	if build_targets_only:
		return

	runner.codes = [-1]
	var missing := await client.generate(request, ignore)
	_check(not missing.success and missing.stage == BuildResult.Stage.GENERATE and missing.args == ["dotnet"], "launch error")
	var probe := await Runner.new(self).run(OS.get_executable_path(), ["--version"], "", Callable(), 8000)
	_check(probe.code == 0 and probe.text.begins_with("4."), "real engine process")

	var args := PackedStringArray([
		"--headless", "--path", ProjectSettings.globalize_path("res://"),
		"--log-file", _dir.path_join("child.log"), "--script", "res://run.gd", "--", "--output-test"
	])
	var child := await Runner.new(self).run(OS.get_executable_path(), args, "", Callable(), 8000)
	_check(child.code == 0 and child.text.count("行") == 18001, "UTF-8 across pipe blocks")
	_check(child.text.contains("最后一行") and child.text.contains("child stderr"), "EOF and stderr output")

func _settle_layout() -> void:
	for i in 4:
		await process_frame

func _hover(surface: SubViewport, point: Vector2) -> void:
	var motion := InputEventMouseMotion.new()
	motion.position = point
	motion.global_position = point
	surface.push_input(motion, true)

func _mouse_button(surface: SubViewport, point: Vector2, down: bool, double := false) -> void:
	var event := InputEventMouseButton.new()
	event.position = point
	event.global_position = point
	event.button_index = MOUSE_BUTTON_LEFT
	event.button_mask = MOUSE_BUTTON_MASK_LEFT if down else 0
	event.pressed = down
	event.double_click = double
	# push_input routes to the test viewport but does not update the Input singleton.
	Input.parse_input_event(event.duplicate())
	Input.flush_buffered_events()
	surface.push_input(event, true)

func _test_focus_refresh() -> void:
	var surface := SubViewport.new()
	surface.size = Vector2i(1152, 800)
	root.add_child(surface)
	surface.notify_mouse_entered()
	var settings := Settings.new(_dir.path_join("focus.cfg"))
	var runner := FakeRunner.new(self)
	var env := EnvironmentManager.new(settings.read_environment(), runner)
	var tool := Client.new(runner, _dll)
	var queue := Queue.new(env.settings, tool)
	var catalog := Catalog.new(settings.read_projects())
	var controller := FocusController.new(settings, env, catalog, queue, tool)
	for service in [env, queue, controller]:
		surface.add_child(service)
	var a := Creator.create(_dir, "Alpha", false, "4.7").root
	var b := Creator.create(_dir, "Bravo", false, "4.7").root
	catalog.register_project(a)
	catalog.register_project(b)
	var window := MainWindow.new(controller)
	surface.add_child(window)
	var list := window.projects
	list.order.select(1)
	list.refresh(a)
	await _settle_layout()

	var row: ProjectRow = list.rows.get_child(1)
	var point := row.get_global_rect().get_center()
	_hover(surface, point)
	root.focus_entered.emit()
	_mouse_button(surface, point, true)
	_mouse_button(surface, point, false)
	await _settle_layout()
	_check(list.selected == b, "activation click selects the hovered project")
	_check(list.rows.get_child(1) == row and row.has_focus(), "unchanged project keeps its row and keyboard focus")
	_mouse_button(surface, point, true, true)
	_mouse_button(surface, point, false)
	_check(controller.calls == ["open Bravo"], "double click opens the selected project exactly once")

	point = list.open_button.get_global_rect().get_center()
	_hover(surface, point)
	root.focus_entered.emit()
	_mouse_button(surface, point, true)
	_mouse_button(surface, point, false)
	await _settle_layout()
	_check(controller.calls == ["open Bravo", "open Bravo"], "sidebar activation click runs once")

	# A change on disk must not move the button under a held mouse press.
	controller.calls.clear()
	row = list.rows.get_child(1)
	point = row.toggle.get_global_rect().get_center()
	_hover(surface, point)
	var file := Reader.settings(b)
	var original := FileAccess.get_file_as_string(file)
	_file(file, original.replace("Bravo", "Aardvark"))
	root.focus_entered.emit()
	_mouse_button(surface, point, true)
	await _settle_layout()
	_check(list.rows.get_child(1) == row, "no reorder while the activation click is held")
	_mouse_button(surface, point, false)
	await _settle_layout()
	_check(controller.calls == ["enable Bravo"], "activation click enables only the hovered project")
	_check(list.rows.get_child(0).root == b and list.selected == b, "refresh after release keeps the selected path")

	controller.calls.clear()
	catalog.records[b].status = Record.BuildStatus.FAILED
	list.refresh(b)
	await _settle_layout()
	var retry: Button = list.rows.get_child(0).find_children("*", "Button", true, false)[0]
	point = retry.get_global_rect().get_center()
	_hover(surface, point)
	_mouse_button(surface, point, true)
	root.focus_entered.emit()
	_mouse_button(surface, point, false)
	await _settle_layout()
	_check(controller.calls == ["retry Bravo"], "activation during button press keeps retry working")

	_file(file, original)
	root.focus_entered.emit()
	await _settle_layout()
	_check(list.rows.get_child(1).root == b and catalog.get_project(b).name == "Bravo", "keyboard focus return refreshes metadata")
	_check(controller.calls == ["retry Bravo"], "focus alone never replays an action")
	surface.queue_free()
	await process_frame

func _test_application() -> void:
	var a := Creator.create(_dir, "First", false, "4.7").root
	var b := Creator.create(_dir, "Second", false, "4.7").root
	var cfg := _dir.path_join("manager.cfg")
	var old := ConfigFile.new()
	old.set_value("ui", "language", "en")
	old.set_value("custom", "untouched", 42)
	old.set_value("projects", "items", {a: {"build": "building", "custom": "user"}, b: {}})
	old.save(cfg)
	var settings := Settings.new(cfg)
	var runner := FakeRunner.new(self)
	var env := EnvironmentManager.new(settings.read_environment(), runner)
	var catalog := Catalog.new(settings.read_projects())
	var client := Client.new(runner, _dll)
	var queue := Queue.new(env.settings, client)
	var controller := Controller.new(settings, env, catalog, queue, client)
	root.add_child(env)
	root.add_child(queue)
	root.add_child(controller)
	controller.notice.connect(func(caption, _text): _notices.append(caption))
	controller.conversion_offered.connect(func(items):
		for info in items:
			_offered.append(info.root)
	)
	_check(catalog.records[a].status == Record.BuildStatus.FAILED and catalog.records[a].issue.contains("interrupted") and not controller.build_log(a).is_empty(), "restore interrupted build")
	_check(env.choose_sdk(_sdk) and not env.choose_sdk(_dir) and env.settings.sdk_path == _sdk, "invalid SDK preserves selection")
	_check((await env.choose_engine(_dll)).is_empty(), "valid editor")
	runner.version = "4.9.0.stable"
	_check(not (await env.choose_engine(_dll)).is_empty() and env.settings.engine_version.begins_with("4.7"), "reject unsupported editor")
	runner.version = "4.7.1.stable"
	runner.help = ""
	_check(not (await env.choose_engine(_dll)).is_empty() and env.settings.engine_version.begins_with("4.7.2"), "reject non-editor")
	controller.import_path(Reader.settings(a))
	controller.import_path(b)
	_check(catalog.records.size() == 2 and _offered.size() == 2 and runner.calls.is_empty(), "import does not modify unconfirmed projects")
	if OS.get_name() == "Windows":
		_check(catalog.key(a.to_upper()) == a, "case-insensitive registration")
	var window := MainWindow.new(controller)
	root.add_child(window)
	_check(window.projects.rows.get_child_count() == 2, "project rows loaded")
	_check(window.projects.action_buttons.size() == 4 and _buttons_disabled(window), "plain project has no build actions")
	controller.request_action(a, Action.CLEAN)
	_check(queue.request_for(a) == null, "plain projects reject standalone commands")
	runner.codes = [5, 0, 0]
	controller.request_enable(a)
	controller.request_enable(a)
	controller.request_enable(b)
	_check(controller.build_status(b) == Record.BuildStatus.QUEUED, "pending status")
	await queue.task_finished
	_check(controller.build_status(a) == Record.BuildStatus.FAILED, "failed generate")
	_check(catalog.get_project(a).native_status == ProjectInfo.NativeStatus.MANAGED, "managed despite failure")
	await queue.task_finished
	_check(runner.directories == PackedStringArray([a, b, b]), "serialized A A B and stop after generation failure")
	_check(runner.calls[0] == _editor_command("generate"), "default generate omits IDE")
	_check(runner.calls[2] == _editor_command("build"), "default build")
	_check(controller.build_status(b) == Record.BuildStatus.SUCCEEDED, "next task succeeds")
	_check(controller.build_log(a).contains("First generate") and not controller.build_log(a).contains("Second"), "per-project log")
	var restored := Settings.new(cfg).read_projects()
	_check(restored[a].message.contains("First generate") and restored[b].status == Record.BuildStatus.SUCCEEDED, "restore failure and success")
	_check(restored[a].request.action == Action.ENABLE_CPP and restored[a].stage == BuildResult.Stage.GENERATE, "remember first generation failure")
	catalog.records[a] = restored[a]
	env.settings.sdk_path = ""
	runner.codes = [0, 12]
	controller.retry(a)
	var failed: Array = await queue.task_finished
	var result: BuildResult = failed[1]
	_check(result.stage == BuildResult.Stage.BUILD and result.exit_code == 12, "compile failure")
	_check(runner.calls.size() == 5 and runner.calls[3] == _editor_command("generate") and runner.calls[4] == _editor_command("build"), "retry generation resumes first build without setup")
	catalog.records[a] = Settings.new(cfg).read_projects()[a]
	controller.retry(a)
	await queue.task_finished
	_check(controller.build_status(a) == Record.BuildStatus.SUCCEEDED, "retry succeeds")
	_check(runner.calls.size() == 6 and runner.calls[-1] == _editor_command("build"), "retry initial compilation only")
	controller.request_enable(a)
	_check(queue.request_for(a) == null, "managed projects cannot be initialized again")
	env.settings.sdk_path = _sdk
	_check(controller.create_project(_dir, "Third", true), "create C++ project")
	await queue.task_finished
	_check(runner.calls[-2] == _editor_command("generate") and runner.calls[-1] == _editor_command("build"), "new C++ project targets Editor Debug")
	_check(FileAccess.get_file_as_string(_dir.path_join("Third/Main.tscn")).contains("ProjectNode"), "C++ scene")
	window.projects.filter.text = "First"
	window.projects.refresh()
	_check(window.projects.selected == a and window.projects.rows.get_child_count() == 1, "filter and selection")
	_check(window.output.visible, "output panel opens on build")
	window.projects.output_requested.emit()
	_check(not window.output.visible, "hide output")
	window.projects.output_requested.emit()
	_check(window.output.visible and window.output.log_text.text.contains("First build"), "selected output")
	window.language_menu.get_popup().id_pressed.emit(0)
	_check(Settings.new(cfg).language == "zh_CN", "language persistence")
	window.projects.filter.clear()
	await controller.scan_path(_dir.path_join("files"))
	_check(catalog.records.size() == 6 and window.projects.rows.get_child_count() == 6, "threaded scan updates UI")
	var saved := ConfigFile.new()
	saved.load(cfg)
	_check(saved.get_value("custom", "untouched") == 42 and saved.get_value("projects", "items")[a].custom == "user", "unknown keys survive")
	_check(not FileAccess.get_file_as_string(cfg).contains('&"build"'), "legacy config keys remain strings")
	var loose := _dir.path_join("files/Loose")
	var count := runner.calls.size()
	controller.request_enable(loose)
	var rejected: Array = await queue.task_finished
	_check(rejected[1].stage == BuildResult.Stage.PREPARE and not rejected[1].success and runner.calls.size() == count, "prepare failure skips both commands")
	_check(_notices.is_empty(), "no unexpected errors")
	await process_frame
	for child in window.get_children():
		if child is EnableDialog:
			child.hide()
	await process_frame
	window.projects.create_requested.emit()
	window.create_dialog.new_name.text = "Fourth"
	window.create_dialog.new_parent.text = _dir
	window.create_dialog.confirmed.emit()
	_check(Reader.read(_dir.path_join("Fourth")).native_status == ProjectInfo.NativeStatus.PLAIN and runner.calls.size() == count, "ordinary project via create dialog")
	await process_frame
	window.open_settings()
	_check(window.environment.visible and window.environment.sdk_line.text == _sdk, "settings display active environment")
	window.environment.hide()
	window.projects.order.select(1)
	window.projects.refresh()
	_check(window.projects.rows.get_child(0).root.get_file() == "Addon", "sort by name")
	var first := Creator.create(_dir, "BatchOne", false, "4.7").root
	var second := Creator.create(_dir, "BatchTwo", false, "4.7").root
	var candidates: Array[ProjectInfo] = [catalog.register_project(first), catalog.register_project(second)]
	var dialog := EnableDialog.new(candidates)
	root.add_child(dialog)
	dialog.enable_requested.connect(controller.enable_selected)
	dialog._checks[1].button_pressed = true
	dialog.confirmed.emit()
	await queue.task_finished
	_check(runner.calls.size() == count + 2 and runner.directories[-1] == second, "batch selection enqueues checked paths only")
	dialog.queue_free()
	await _test_actions(window, controller, queue, runner, a, b, cfg)
	window.queue_free()
	await process_frame

func _buttons_disabled(window: MainWindow) -> bool:
	return window.projects.action_buttons.values().all(func(button): return button.disabled)

func _test_actions(window: MainWindow, controller: Controller, queue: Queue, runner: FakeRunner, a: String, b: String, cfg: String) -> void:
	var list := window.projects
	list.filter.text = "no matches"
	list.refresh()
	_check(list.selected.is_empty() and _buttons_disabled(window), "empty selection disables actions")
	list.filter.clear()
	list.refresh(a)
	_check(list.action_buttons.values().all(func(button): return not button.disabled), "all actions enabled on a managed project")
	var config_path := Reader.settings(a)
	var source := a.path_join("Source/Gameplay/Private/ProjectNode.cpp")
	var config_bytes := FileAccess.get_file_as_bytes(config_path)
	_file(source, "// existing code\r\n")
	controller.environment.settings.sdk_path = ""
	var commands := {
		Action.GENERATE: "generate",
		Action.BUILD: "build",
		Action.REBUILD: "rebuild",
		Action.CLEAN: "clean",
	}
	for action in commands:
		var command: String = commands[action]
		var start := runner.calls.size()
		var button: Button = list.action_buttons[action]
		button.pressed.emit()
		_check(_buttons_disabled(window) and controller.build_action(a) == action, "queued " + command)
		controller.request_action(a, Action.BUILD)
		await queue.task_started
		_check(controller.build_status(a) == Record.BuildStatus.BUILDING and _buttons_disabled(window), "running " + command)
		var interrupted := Settings.new(cfg).read_projects()[a]
		_check(interrupted.status == Record.BuildStatus.FAILED and interrupted.request.action == action, "interrupted " + command)
		var completed: Array = await queue.task_finished
		_check(completed[1].success and completed[1].stage == BuildResult.Stage[command.to_upper()], "finished " + command)
		_check(runner.calls.size() == start + 1 and runner.calls[-1] == _editor_command(command), "one command only for " + command)
		_check(not button.disabled and runner.directories[-1] == a, "correct project for " + command)
		_check(window.output.log_text.text.contains("> AZGodotBuildTool " + command + " --target editor --config debug"), "output for " + command)
		_check(FileAccess.get_file_as_bytes(config_path) == config_bytes and FileAccess.get_file_as_string(source) == "// existing code\r\n", "preserve config and template on " + command)

		runner.codes = [13]
		button.pressed.emit()
		await queue.task_finished
		controller.catalog.records[a] = Settings.new(cfg).read_projects()[a]
		list.refresh(a)
		_check(controller.build_status(a) == Record.BuildStatus.FAILED and controller.build_action(a) == action, "restore failed " + command)
		var row: ProjectRow = list.rows.get_children().filter(func(item): return item.root == a)[0]
		var retry: Button = row.find_children("*", "Button", true, false)[0]
		_check(retry.text == ProjectRow.FAILED[action], "retry caption identifies " + command)
		retry.pressed.emit()
		await queue.task_finished
		_check(runner.calls.size() == start + 3 and runner.calls[-1] == _editor_command(command), "retry only " + command)

	var prior := runner.calls.size()
	list.action_buttons[Action.BUILD].pressed.emit()
	list.refresh(b)
	_check(not list.action_buttons[Action.REBUILD].disabled, "can queue a second project")
	list.action_buttons[Action.CLEAN].pressed.emit()
	_check(_buttons_disabled(window) and controller.build_action(b) == Action.CLEAN, "selection tracks pending action")
	await queue.task_finished
	await queue.task_finished
	_check(runner.calls.size() == prior + 2 and runner.directories.slice(prior) == PackedStringArray([a, b]), "serialize independent commands across projects")
	_check(controller.build_log(a).contains("First build") and controller.build_log(b).contains("Second clean"), "separate logs")

	# A queued clean must never fall back to the parent project if its target disappears.
	var vanished := Creator.create(_dir, "Vanished", false, "4.7").root
	_check(Setup.prepare(vanished, _sdk, _dll).success, "prepare stale selection fixture")
	controller.catalog.register_project(vanished)
	var before := runner.calls.size()
	controller.request_action(vanished, Action.CLEAN)
	var file := Reader.settings(vanished)
	_check(DirAccess.rename_absolute(file, file + ".moved") == OK, "move pending project's settings")
	var rejected: Array = await queue.task_finished
	_check(not rejected[1].success and runner.calls.size() == before, "do not invoke clean on missing project")

	var missing := _dir.path_join("NoSuchProject")
	controller.catalog.records[missing] = Record.new(missing)
	list.refresh(missing)
	_check(_buttons_disabled(window), "unavailable project disables all actions")
	controller.request_action(missing, Action.CLEAN)
	_check(queue.request_for(missing) == null, "reject unavailable project in controller")
