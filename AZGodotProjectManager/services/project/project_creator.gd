extends RefCounted

const ProjectReader = preload("res://services/project/project_reader.gd")
const GodotVersion = preload("res://services/godot/godot_version.gd")

class Creation:
	var root: String
	var error: String

	func _init(path: String, problem := "") -> void:
		root = path
		error = problem

static func write_text(path: String, text: String) -> Error:
	var err := DirAccess.make_dir_recursive_absolute(path.get_base_dir())
	if err != OK:
		return err
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		return FileAccess.get_open_error()
	return OK if f.store_string(text) else ERR_FILE_CANT_WRITE

static func create(parent: String, title: String, cpp: bool, api: String) -> Creation:
	title = title.strip_edges()
	if title.is_empty() or not title.is_valid_filename() or title in [".", ".."]:
		return Creation.new("", "Enter a valid project name.")
	if not parent.is_absolute_path() or not DirAccess.dir_exists_absolute(parent):
		return Creation.new("", "Select a parent folder for the project.")
	var root := ProjectReader.normalize(parent.path_join(title))
	if DirAccess.dir_exists_absolute(root) or FileAccess.file_exists(root):
		return Creation.new("", "The destination already exists. Choose another project name.")
	if api not in GodotVersion.supported_apis:
		return Creation.new("", "Select a compatible Godot editor first.")
	var config := "config_version=5\n\n[application]\nconfig/name=%s\nrun/main_scene=\"res://Main.tscn\"\nconfig/features=PackedStringArray(\"%s\", \"GL Compatibility\")\n\n[rendering]\nrenderer/rendering_method=\"gl_compatibility\"\n" % [JSON.stringify(title), api]
	var scene := '[gd_scene format=3]\n\n[node name="Main" type="Node"]\n'
	if cpp:
		scene += '\n[node name="ProjectNode" type="ProjectNode" parent="."]\n'
	var stage := parent.path_join(".azgodotprojectmanager-new-%d-%d" % [OS.get_process_id(), Time.get_ticks_usec()])
	var err := write_text(stage.path_join("Main.tscn"), scene.replace("\n", "\r\n"))
	if err == OK:
		err = write_text(ProjectReader.settings(stage), config.replace("\n", "\r\n"))
	if err == OK:
		err = DirAccess.rename_absolute(stage, root)
	if err != OK and DirAccess.dir_exists_absolute(stage):
		for file in DirAccess.get_files_at(stage):
			DirAccess.remove_absolute(stage.path_join(file))
		DirAccess.remove_absolute(stage)
	if err != OK:
		return Creation.new("", TranslationServer.translate("Could not create project: %s") % error_string(err))
	return Creation.new(root)
