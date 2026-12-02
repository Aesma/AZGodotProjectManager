extends SceneTree

var failures := 0

func check(condition: bool, what: String) -> void:
	if not condition:
		push_error(what)
		failures += 1

func _initialize() -> void:
	var damage = ClassDB.instantiate("DemoDamage")
	var node = ClassDB.instantiate("DemoGameNode")
	if damage == null or node == null:
		push_error("The NativeDemo reflection classes must be loaded.")
		quit(1)
		return
	damage.maximum = 47
	check(damage.maximum == 47 and damage.exceeds(48) and not damage.exceeds(47), "struct field and const method")
	node.hidden_score = 61
	node.damage = 62
	node.bonus = 7
	node.base_level = 63
	node.current_combo = 64
	check(
		node.hidden_score == 61
		and node.damage == 62
		and node.bonus == 7
		and node.base_level == 63
		and node.current_combo == 64,
		"script read/write"
	)
	var scene := PackedScene.new()
	check(scene.pack(node) == OK, "pack reflected node")
	var path := "user://azreflect-property-test.tscn"
	check(ResourceSaver.save(scene, path) == OK, "save reflected node")
	var reloaded = ResourceLoader.load(path, "", ResourceLoader.CACHE_MODE_IGNORE).instantiate()
	check(reloaded.hidden_score == 61 and reloaded.damage == 62 and reloaded.base_level == 63, "stored values after disk reload")
	check(reloaded.current_combo == 0, "transient field after disk reload")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(path))
	node.free()
	reloaded.free()
	if failures == 0:
		print("AZReflect GDScript and scene round-trip passed")
	quit(int(failures != 0))
