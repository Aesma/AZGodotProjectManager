extends ConfirmationDialog

const UI = preload("res://ui/ui.gd")

signal create_requested(parent: String, project_name: String, cpp: bool)

var new_name: LineEdit
var new_parent: LineEdit
var new_cpp: CheckBox

func _init(last_parent: String) -> void:
	title = "Create Project"
	dialog_hide_on_ok = false
	get_ok_button().text = "Create"
	get_cancel_button().text = "Cancel"
	var form := VBoxContainer.new()
	add_child(form)
	var line := UI.field(form, "Project name")
	new_name = LineEdit.new()
	new_name.placeholder_text = "MyGame"
	new_name.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	line.add_child(new_name)
	line = UI.field(form, "Parent folder (the project will have its own subfolder)")
	new_parent = LineEdit.new()
	new_parent.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	new_parent.text = last_parent
	line.add_child(new_parent)
	line.add_child(UI.button(
		"Browse…",
		func():
			UI.picker(
				self,
				"Select Parent Folder",
				FileDialog.FILE_MODE_OPEN_DIR,
				func(p): new_parent.text = p
			)
	))
	new_cpp = CheckBox.new()
	new_cpp.text = "Use C++ (AZGodotBuildTool)"
	form.add_child(new_cpp)
	confirmed.connect(func(): create_requested.emit(new_parent.text, new_name.text, new_cpp.button_pressed))

func open() -> void:
	popup_centered_clamped(Vector2i(540, 270), 0.9)
	new_name.grab_focus()
