extends RefCounted

const BuildResult = preload("res://models/build_result.gd")
const Stage = BuildResult.Stage

enum Action { ENABLE_CPP, GENERATE, BUILD, REBUILD, CLEAN }

const STEPS := {
	Action.ENABLE_CPP: [Stage.PREPARE, Stage.GENERATE, Stage.BUILD],
	Action.GENERATE: [Stage.GENERATE],
	Action.BUILD: [Stage.BUILD],
	Action.REBUILD: [Stage.REBUILD],
	Action.CLEAN: [Stage.CLEAN],
}

var project_path: String
var action: Action
var project_formats: PackedStringArray
var configuration: String
var steps: Array[BuildResult.Stage] = []

func _init(path: String, operation: Action, formats := PackedStringArray(), config := "") -> void:
	project_path = path
	action = operation
	project_formats = formats.duplicate()
	configuration = config
	steps.assign(STEPS[action])

# Only the initial C++ setup has a completed prefix to skip on retry.
func resume_from(stage: BuildResult.Stage) -> void:
	var index := steps.find(stage)
	if index > 0:
		steps = steps.slice(index)
