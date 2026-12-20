extends ConfirmationDialog

const UI = preload("res://ui/ui.gd")
const ProjectInfo = preload("res://models/project_info.gd")

signal enable_requested(paths: PackedStringArray)

var _checks: Array[CheckBox] = []
var _paths := PackedStringArray()

func _init(candidates: Array[ProjectInfo]) -> void:
	for info in candidates:
		_paths.append(info.root)
	title = "Enable C++"
	get_cancel_button().text = "Keep as is"
	if candidates.size() == 1:
		dialog_text = tr("Enable C++ for “%s” and run its first build?\n%s") % [candidates[0].name, _paths[0]]
		dialog_autowrap = true
		get_ok_button().text = "Enable C++"
	else:
		get_ok_button().text = "Enable for selected projects"
		var scroll := ScrollContainer.new()
		scroll.custom_minimum_size.y = 145
		add_child(scroll)
		var list := VBoxContainer.new()
		scroll.add_child(list)
		list.add_child(UI.label("Select projects to enable C++ for", 14, UI.MUTED))
		for info in candidates:
			var check := CheckBox.new()
			check.text = "%s  ·  %s" % [info.name, info.root]
			check.tooltip_text = info.root
			list.add_child(check)
			_checks.append(check)
	confirmed.connect(_confirm_selection)

func open() -> void:
	popup_centered_clamped(Vector2i(610, 255 if _paths.size() > 1 else 175), 0.9)

func _confirm_selection() -> void:
	var chosen := PackedStringArray()
	for i in _paths.size():
		if _paths.size() == 1 or _checks[i].button_pressed:
			chosen.append(_paths[i])
	if not chosen.is_empty():
		enable_requested.emit(chosen)
