extends PanelContainer

const UI = preload("res://ui/ui.gd")

var log_text: TextEdit
var log_title: Label

func _init() -> void:
	add_theme_stylebox_override("panel", UI.box(UI.LIST, 4, UI.LINE))
	visible = false
	var log_box := VBoxContainer.new()
	add_child(log_box)
	var log_header := HBoxContainer.new()
	log_box.add_child(log_header)
	log_title = UI.label("Build Output", 14, UI.MUTED)
	log_title.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
	log_title.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	log_header.add_child(log_title)
	log_header.add_child(UI.button("Hide", func(): hide()))
	log_text = TextEdit.new()
	log_text.auto_translate_mode = Node.AUTO_TRANSLATE_MODE_DISABLED
	log_text.editable = false
	log_text.custom_minimum_size.y = 104
	log_text.wrap_mode = TextEdit.LINE_WRAPPING_BOUNDARY
	log_text.add_theme_font_size_override("font_size", 14)
	log_box.add_child(log_text)

func display(path: String, text: String) -> void:
	log_title.text = "Build Output" if path.is_empty() else tr("Build Output  ·  %s") % path.get_file()
	log_text.text = tr("No build output yet") if text.is_empty() else text
	log_text.scroll_vertical = log_text.get_line_count()
