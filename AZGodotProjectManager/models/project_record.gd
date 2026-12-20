extends RefCounted

const BuildRequest = preload("res://models/build_request.gd")
const BuildResult = preload("res://models/build_result.gd")

enum BuildStatus { IDLE, QUEUED, BUILDING, SUCCEEDED, FAILED }

var root: String
var status := BuildStatus.IDLE
var request: BuildRequest
var stage := BuildResult.Stage.PREPARE
var issue := ""
var args: Array = []
var message := ""

func _init(path: String) -> void:
	root = path
