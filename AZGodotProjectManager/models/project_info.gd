extends RefCounted

enum Availability { AVAILABLE, MISSING, INVALID }
enum NativeStatus { PLAIN, NATIVE, MANAGED }

var root: String
var name: String
var version := ""
var icon := ""
var time := 0
var availability := Availability.AVAILABLE
var native_status := NativeStatus.PLAIN

func _init(path: String) -> void:
	root = path
	name = path.get_file()
