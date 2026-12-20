extends Node

const EnvironmentSettings = preload("res://models/environment_settings.gd")
const GodotVersion = preload("res://services/godot/godot_version.gd")
const GodotLauncher = preload("res://services/godot/godot_launcher.gd")
const SDK = preload("res://services/godot/godot_cpp_sdk.gd")
const Installer = preload("res://services/sdk_installer.gd")
const ProcessRunner = preload("res://services/process_runner.gd")

signal changed
signal install_progress(message: String)
signal install_failed(message: String)

var settings: EnvironmentSettings
var _runner: ProcessRunner
var _installer := Installer.new()

var installing: bool:
	get:
		return _installer.busy

func _init(initial: EnvironmentSettings, runner: ProcessRunner) -> void:
	settings = initial
	_runner = runner
	add_child(_installer)
	_installer.progress.connect(install_progress.emit)
	_installer.finished.connect(_installed)

func choose_engine(path: String) -> String:
	var binary := GodotLauncher.engine_binary(path)
	var result := await GodotVersion.check(_runner, binary)
	if result.code != 0:
		return tr(result.issue) % result.args
	settings.engine_path = binary
	settings.engine_version = result.text
	changed.emit()
	return ""

func sdk_available() -> bool:
	return SDK.valid(settings.sdk_path)

func choose_sdk(path: String) -> bool:
	var normalized := path.replace("\\", "/").simplify_path()
	if not SDK.valid(normalized):
		return false
	settings.sdk_path = normalized
	changed.emit()
	return true

func install_sdk(parent: String, version: String) -> void:
	_installer.start(parent, version)

func _installed(path: String, error: String) -> void:
	if not error.is_empty():
		install_failed.emit(error)
	elif not choose_sdk(path):
		install_failed.emit(tr("Compatible godot-cpp not found"))
