extends SceneTree

const EnvironmentManager = preload("res://application/environment_manager.gd")
const Catalog = preload("res://application/project_catalog.gd")
const Settings = preload("res://application/settings_manager.gd")
const Queue = preload("res://application/build_queue.gd")
const Controller = preload("res://application/project_controller.gd")
const Request = preload("res://models/build_request.gd")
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
	_file(_dll)
	_file(_sdk.path_join("CMakeLists.txt"))
	_file(_sdk.path_join("gdextension/extension_api-4-7.json"), "{}")
	_check(SDK.valid(_sdk) and not SDK.valid(_sdk, "4.6"), "SDK needs project API")
	_test_files()
	await _test_sdk_install()
	await _test_processes()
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

func _test_processes() -> void:
	var runner := FakeRunner.new(self)
	var client := Client.new(runner, _dll)
	var request := Request.new(_dir, ["vs", "vscode"])
	var ignore := func(_text): pass
	await client.generate(request, ignore)
	await client.build(request, ignore)
	_check(runner.calls[0] == PackedStringArray(["dotnet", _dll, "generate", "--ide", "vs", "--ide", "vscode"]), "multiple explicit formats")
	_check(runner.calls[1] == PackedStringArray(["dotnet", _dll, "build"]), "formats only affect generate")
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
	_check(runner.calls[0] == PackedStringArray(["dotnet", _dll, "generate"]), "default generate omits IDE")
	_check(runner.calls[2] == PackedStringArray(["dotnet", _dll, "build"]), "default build")
	_check(controller.build_status(b) == Record.BuildStatus.SUCCEEDED, "next task succeeds")
	_check(controller.build_log(a).contains("First generate") and not controller.build_log(a).contains("Second"), "per-project log")
	var restored := Settings.new(cfg).read_projects()
	_check(restored[a].message.contains("First generate") and restored[b].status == Record.BuildStatus.SUCCEEDED, "restore failure and success")
	runner.codes = [0, 12]
	controller.request_enable(a)
	var failed: Array = await queue.task_finished
	var result: BuildResult = failed[1]
	_check(result.stage == BuildResult.Stage.BUILD and result.exit_code == 12, "compile failure")
	controller.request_enable(a)
	await queue.task_finished
	_check(controller.build_status(a) == Record.BuildStatus.SUCCEEDED, "retry succeeds")
	_check(controller.create_project(_dir, "Third", true), "create C++ project")
	await queue.task_finished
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
	var candidates: Array[ProjectInfo] = [catalog.get_project(a), catalog.get_project(b)]
	var dialog := EnableDialog.new(candidates)
	root.add_child(dialog)
	dialog.enable_requested.connect(controller.enable_selected)
	dialog._checks[1].button_pressed = true
	dialog.confirmed.emit()
	await queue.task_finished
	_check(runner.calls.size() == count + 2 and runner.directories[-1] == b, "batch selection enqueues checked paths only")
	dialog.queue_free()
	window.queue_free()
	await process_frame
