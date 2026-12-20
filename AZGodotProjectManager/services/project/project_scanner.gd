extends RefCounted

const ProjectReader = preload("res://services/project/project_reader.gd")

static func scan(root: String) -> PackedStringArray:
	var found := PackedStringArray()
	var pending := PackedStringArray([ProjectReader.normalize(root)])
	while not pending.is_empty():
		var dir: String = pending[pending.size() - 1]
		pending.resize(pending.size() - 1)
		var access := DirAccess.open(dir)
		if access == null or FileAccess.file_exists(dir.path_join(".gdignore")):
			continue
		if FileAccess.file_exists(ProjectReader.settings(dir)):
			found.append(dir)
		for child in access.get_directories():
			if not child.begins_with(".") and not access.is_link(child):
				pending.append(dir.path_join(child))
	return found
