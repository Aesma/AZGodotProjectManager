extends RefCounted

class Result:
	var code: int
	var text: String
	var issue: String
	var args: Array

	func _init(exit_code: int, content: String, problem := "", values: Array = []) -> void:
		code = exit_code
		text = content
		issue = problem
		args = values

var _tree: SceneTree

func _init(tree: SceneTree) -> void:
	_tree = tree

func run(
	executable: String,
	arguments: PackedStringArray,
	working_directory := "",
	output := Callable(),
	timeout_ms := 0
) -> Result:
	if working_directory.is_empty():
		return await _execute(executable, arguments, output, timeout_ms)

	# Change directory only in the child. Quote each argument independently.
	if OS.get_name() == "Windows":
		var quoted := PackedStringArray()
		for argument in PackedStringArray([executable]) + arguments:
			quoted.append("'" + argument.replace("'", "''") + "'")
		var script := "\n".join([
			"[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)",
			"$ErrorActionPreference='Stop'",
			"$ProgressPreference='SilentlyContinue'",
			"Set-Location -LiteralPath '%s'" % working_directory.replace("'", "''"),
			"& " + " ".join(quoted),
			"exit $LASTEXITCODE"
		])
		var encoded := Marshalls.raw_to_base64(script.to_utf16_buffer())
		var options := PackedStringArray([
			"-NoLogo", "-NoProfile", "-NonInteractive", "-OutputFormat", "Text", "-EncodedCommand", encoded
		])
		return await _execute("powershell.exe", options, output, timeout_ms)

	var args := PackedStringArray(["-c", 'cd "$1" && shift && exec "$@"', "AZGodotProjectManager", working_directory, executable])
	args.append_array(arguments)
	return await _execute("/bin/sh", args, output, timeout_ms)

# Drain stdout and stderr on each frame so a full pipe never blocks the child.
func _execute(executable: String, arguments: PackedStringArray, output: Callable, timeout_ms: int) -> Result:
	var child := OS.execute_with_pipe(executable, arguments, false)
	if child.is_empty():
		var issue := "Could not start %s"
		return Result.new(-1, TranslationServer.translate(issue) % executable, issue, [executable])
	var started := Time.get_ticks_msec()
	var streams := [child.stdio, child.stderr]
	var partial := [PackedByteArray(), PackedByteArray()]
	var text := ""
	while true:
		var running := OS.is_process_running(child.pid)
		for i in streams.size():
			var pipe: FileAccess = streams[i]
			var bytes: PackedByteArray = partial[i]
			# Reading a nonblocking pipe yields an empty buffer at EOF. Windows
			# cannot query its length after the child closes the write handle.
			while true:
				var block := pipe.get_buffer(16384)
				bytes.append_array(block)
				if block.size() < 16384:
					break
			var boundary := bytes.size() if not running else bytes.rfind(10) + 1
			if boundary > 0:
				var chunk := bytes.slice(0, boundary).get_string_from_utf8()
				text = (text + chunk).right(40000)
				if output.is_valid():
					output.call(chunk)
				bytes = bytes.slice(boundary)
			partial[i] = bytes
		if not running:
			return Result.new(OS.get_process_exit_code(child.pid), text)
		if timeout_ms > 0 and Time.get_ticks_msec() - started > timeout_ms:
			OS.kill(child.pid)
			var issue := "Reading engine information timed out."
			return Result.new(-1, TranslationServer.translate(issue), issue)
		await _tree.process_frame
	return null
