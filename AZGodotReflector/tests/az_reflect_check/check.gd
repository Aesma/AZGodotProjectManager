@tool
extends EditorPlugin

func _enter_tree() -> void:
	if "--azreflect-check" in OS.get_cmdline_user_args():
		call_deferred("run")

func run() -> void:
	var passed := true
	# The editor restores its last scene tabs after enabling plugins on startup.
	for frame in range(20):
		await get_tree().process_frame
	while EditorInterface.get_resource_filesystem().is_scanning():
		await get_tree().process_frame
	for instance in [false, true]:
		var scene := "Level.tscn" if instance else "Weapon.tscn"
		var path: String = get_script().resource_path.get_base_dir().path_join(scene)
		var root: Node
		for frame in range(300):
			if frame % 30 == 0:
				EditorInterface.open_scene_from_path(path)
			await get_tree().process_frame
			root = EditorInterface.get_edited_scene_root()
			if root and root.scene_file_path == path:
				break
		if not root or root.scene_file_path != path:
			push_error("Could not open " + path)
			get_tree().quit(1)
			return
		var obj := root.get_node("Weapon") if instance else root
		EditorInterface.edit_node(obj)
		var expected := {
			"hidden_score": PROPERTY_USAGE_STORAGE,
			"bonus": PROPERTY_USAGE_DEFAULT,
			"damage": PROPERTY_USAGE_DEFAULT | (PROPERTY_USAGE_READ_ONLY if instance else 0),
			"base_level": PROPERTY_USAGE_STORAGE if instance else PROPERTY_USAGE_DEFAULT | PROPERTY_USAGE_READ_ONLY,
			"current_combo": PROPERTY_USAGE_EDITOR | PROPERTY_USAGE_READ_ONLY,
		}
		for property in obj.get_property_list():
			var key: String = property.name
			if not expected.has(key):
				continue
			var usage: int = property.usage & (PROPERTY_USAGE_DEFAULT | PROPERTY_USAGE_READ_ONLY)
			if usage != expected[key]:
				push_error("%s / %s: expected %d, got %d" % [scene, key, expected[key], usage])
				passed = false
			expected.erase(key)
		passed = passed and expected.is_empty()
		obj.set("damage", 57)
		passed = passed and obj.get("damage") == 57
	print("AZReflect Inspector source and instance: ", passed)
	get_tree().quit(int(not passed))
