extends RefCounted

enum Stage { PREPARE, GENERATE, BUILD, REBUILD, CLEAN }

var stage: Stage
var exit_code: int
var issue: String
var args: Array
var message := ""

var success: bool:
	get:
		return exit_code == 0 and issue.is_empty()

func _init(step: Stage, problem := "", values: Array = [], code := 0) -> void:
	stage = step
	issue = problem
	args = values
	exit_code = code
