extends RefCounted

const ProcessRunner = preload("res://services/process_runner.gd")
const BuildRequest = preload("res://models/build_request.gd")
const BuildResult = preload("res://models/build_result.gd")

var _runner: ProcessRunner
var _path: String
var path: String:
	get:
		return _path

func _init(runner: ProcessRunner, dll_path := "") -> void:
	_runner = runner
	_path = locate() if dll_path.is_empty() else dll_path

static func locate() -> String:
	var bundled := OS.get_executable_path().get_base_dir().path_join("BuildTool/AZGodotBuildTool.dll")
	if FileAccess.file_exists(bundled):
		return bundled
	return ProjectSettings.globalize_path("res://").path_join("../AZGodotBuildTool/bin/Debug/net10.0/AZGodotBuildTool.dll").simplify_path()

func generate(request: BuildRequest, output := Callable()) -> BuildResult:
	# An omitted format lets the tool choose its host default.
	var command := PackedStringArray(["generate"])
	for format in request.project_formats:
		command.append("--ide")
		command.append(format)
	return await _execute(request, BuildResult.Stage.GENERATE, command, output)

func build(request: BuildRequest, output := Callable()) -> BuildResult:
	return await _execute(request, BuildResult.Stage.BUILD, ["build"], output)

func rebuild(request: BuildRequest, output := Callable()) -> BuildResult:
	return await _execute(request, BuildResult.Stage.REBUILD, ["rebuild"], output)

func clean(request: BuildRequest, output := Callable()) -> BuildResult:
	return await _execute(request, BuildResult.Stage.CLEAN, ["clean"], output)

func _execute(request: BuildRequest, stage: BuildResult.Stage, command: PackedStringArray, output: Callable) -> BuildResult:
	var configuration := request.configuration
	if configuration.is_empty():
		configuration = "debug"
	command.append_array(["--target", "editor", "--config", configuration])
	if output.is_valid():
		output.call("> AZGodotBuildTool " + " ".join(command) + "\n")
	var args := PackedStringArray([path]) + command
	var result := await _runner.run("dotnet", args, request.project_path, output)
	if result.code == 0 or not result.issue.is_empty():
		return BuildResult.new(stage, result.issue, result.args, result.code)
	var failure := BuildResult.new(stage, "Build command exited with code %s", [result.code], result.code)
	failure.message = result.text.right(3000)
	return failure
