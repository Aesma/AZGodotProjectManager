extends RefCounted

enum BuildStatus { IDLE, QUEUED, BUILDING, SUCCEEDED, FAILED }

var root: String
var status := BuildStatus.IDLE
var issue := ""
var args: Array = []
var message := ""

func _init(path: String) -> void:
	root = path
