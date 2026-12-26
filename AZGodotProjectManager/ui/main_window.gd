extends Control

const UI = preload("res://ui/ui.gd")
const Mark = preload("res://ui/mark.gd")
const ProjectList = preload("res://ui/project_list.gd")
const BuildOutputPanel = preload("res://ui/build_output_panel.gd")
const EnvironmentDialog = preload("res://ui/environment_dialog.gd")
const CreateProjectDialog = preload("res://ui/create_project_dialog.gd")
const EnableCppDialog = preload("res://ui/enable_cpp_dialog.gd")
const ProjectInfo = preload("res://models/project_info.gd")
const ProjectController = preload("res://application/project_controller.gd")
const SettingsManager = preload("res://application/settings_manager.gd")

var _controller: ProjectController
var projects: ProjectList
var output := BuildOutputPanel.new()
var environment: EnvironmentDialog
var create_dialog: CreateProjectDialog
var language_menu: MenuButton
var summary: Label
var env_status: Label
var _scanning := false
var _focus_refresh_pending := false

func _init(controller: ProjectController) -> void:
	_controller = controller

func _ready() -> void:
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	var window := get_window()
	var start_minimized := (
		OS.has_feature("windows") and not OS.has_feature("embedded_in_editor")
		and window.mode == Window.MODE_MINIMIZED
	)
	_size_window(true, start_minimized)
	window.title = "AZGodotProjectManager · Project Manager"
	theme = UI.theme()
	environment = EnvironmentDialog.new(_controller.environment)
	add_child(environment)
	_build_ui()
	_controller.environment.changed.connect(_update_environment)
	_controller.notice.connect(_notice)
	_controller.conversion_offered.connect(_offer_conversion)
	_controller.environment_required.connect(_request_environment)
	_controller.scan_changed.connect(_scan_changed)
	_controller.build_started.connect(output.show)
	_controller.output_changed.connect(_show_log)
	_update_environment()
	projects.refresh()

	if start_minimized:
		# Prepare the first frame while minimized, when the normal render loop may be paused.
		await get_tree().process_frame
		if not is_inside_tree():
			return
		if window.mode == Window.MODE_MINIMIZED:
			RenderingServer.force_draw(false)
			window.mode = Window.MODE_WINDOWED
		# Windows restores the original bounds. Reapply the size using the actual frame margins.
		_size_window(true)
		RenderingServer.force_draw()
	window.focus_entered.connect(_refresh_after_activation)

func _refresh_after_activation() -> void:
	if _focus_refresh_pending:
		return
	_focus_refresh_pending = true
	# Windows can activate the window before delivering the mouse press.
	# Keep the original control alive through release, even for a long click.
	await get_tree().process_frame
	while is_inside_tree() and Input.is_mouse_button_pressed(MOUSE_BUTTON_LEFT):
		await get_tree().process_frame
	_focus_refresh_pending = false
	if is_inside_tree():
		_controller.refresh_metadata()

func _notification(what: int) -> void:
	if what in [NOTIFICATION_WM_DPI_CHANGE, NOTIFICATION_WM_POSITION_CHANGED] and is_node_ready() and is_inside_tree():
		_size_window(false)

func _size_window(initial: bool, before_show := false) -> void:
	var window := get_window()
	var screen := window.current_screen
	var usable := DisplayServer.screen_get_usable_rect(screen).size
	if usable.x <= 0 or usable.y <= 0:
		return
	var available := usable if before_show else usable - (window.get_size_with_decorations() - window.size)
	var minimum := Vector2(720, 450)
	var scale_factor := minf(UI.display_scale(screen), minf(available.x / minimum.x, available.y / minimum.y))
	var previous := window.content_scale_factor
	if not initial and is_equal_approx(scale_factor, previous):
		return
	var logical := Vector2(window.size) / previous
	window.content_scale_factor = scale_factor
	window.min_size = Vector2i((minimum * scale_factor).floor())
	if (window.mode == Window.MODE_WINDOWED or before_show) and not OS.has_feature("embedded_in_editor"):
		if initial and "--resolution" not in OS.get_cmdline_args():
			logical = Vector2(1152, 800)
		elif initial:
			return
		window.size = Vector2i((logical * scale_factor).round()).min(available)
		if initial and not before_show:
			window.move_to_center()

func _build_ui() -> void:
	var bg := ColorRect.new()
	bg.color = UI.BG
	bg.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	add_child(bg)
	var layout := VBoxContainer.new()
	layout.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	layout.add_theme_constant_override("separation", 0)
	add_child(layout)
	var header := PanelContainer.new()
	header.custom_minimum_size.y = 44
	header.add_theme_stylebox_override("panel", UI.box(UI.BG, 0, Color.TRANSPARENT, 12, 4))
	layout.add_child(header)
	var bar := HBoxContainer.new()
	header.add_child(bar)
	var identity := HBoxContainer.new()
	identity.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	bar.add_child(identity)
	var mark := Mark.new()
	mark.custom_minimum_size = Vector2(24, 24)
	identity.add_child(mark)
	var brand := UI.label("AZGodotProjectManager", 19)
	brand.theme_type_variation = &"ManagerHeading"
	brand.text_overrun_behavior = TextServer.OVERRUN_TRIM_ELLIPSIS
	brand.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	identity.add_child(brand)
	var project_icon := TextureRect.new()
	project_icon.texture = UI.icon("projects")
	project_icon.modulate = UI.BLUE
	project_icon.stretch_mode = TextureRect.STRETCH_KEEP_CENTERED
	bar.add_child(project_icon)
	summary = UI.label("Projects", 16, UI.BLUE)
	summary.theme_type_variation = &"ManagerHeading"
	bar.add_child(summary)
	var godot_button := UI.button("Open Godot", _controller.open_manager, "launch")
	godot_button.flat = true
	bar.add_child(godot_button)
	var preferences := HBoxContainer.new()
	preferences.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	preferences.alignment = BoxContainer.ALIGNMENT_END
	bar.add_child(preferences)
	language_menu = MenuButton.new()
	language_menu.name = "LanguageMenu"
	language_menu.flat = true
	language_menu.mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND
	language_menu.tooltip_text = "Interface language"
	preferences.add_child(language_menu)
	var options := language_menu.get_popup()
	options.add_radio_check_item("简体中文", 0)
	options.add_radio_check_item("English", 1)
	_update_language_button(SettingsManager.LANGUAGES.find(TranslationServer.get_locale()))
	options.id_pressed.connect(_change_language)
	var settings := UI.button("Settings", open_settings, "settings")
	settings.flat = true
	preferences.add_child(settings)
	var content := UI.padding(layout, 4, 0)
	content.size_flags_vertical = Control.SIZE_EXPAND_FILL
	var panel := PanelContainer.new()
	panel.add_theme_stylebox_override("panel", UI.box(UI.SURFACE, 5, Color.TRANSPARENT, 6, 6))
	content.add_child(panel)
	var body := VBoxContainer.new()
	body.add_theme_constant_override("separation", 4)
	panel.add_child(body)
	projects = ProjectList.new(_controller, output)
	projects.create_requested.connect(_new_project)
	projects.import_requested.connect(_import_project)
	projects.scan_requested.connect(_scan_projects)
	projects.output_requested.connect(_toggle_output)
	projects.selection_changed.connect(_selection_changed)
	body.add_child(projects)
	var footer := PanelContainer.new()
	footer.add_theme_stylebox_override("panel", UI.box(UI.BG, 0, Color.TRANSPARENT, 12, 4))
	layout.add_child(footer)
	var foot := HBoxContainer.new()
	footer.add_child(foot)
	UI.spacer(foot)
	env_status = UI.label("", 14, UI.MUTED)
	foot.add_child(env_status)

func _update_language_button(index: int) -> void:
	var options := language_menu.get_popup()
	language_menu.text = options.get_item_text(index)
	for i in SettingsManager.LANGUAGES.size():
		options.set_item_checked(i, i == index)

func _change_language(index: int) -> void:
	_controller.change_language(SettingsManager.LANGUAGES[index])
	_update_language_button(index)
	_update_environment()
	environment.refresh()
	_update_summary()
	_show_log(projects.selected)

func _update_environment() -> void:
	var settings := _controller.environment.settings
	var engine := (
		tr("Godot not configured")
		if settings.engine_version.is_empty()
		else "Godot " + settings.engine_version.get_slice(".stable", 0)
	)
	env_status.text = engine + "    ·    " + (
		"godot-cpp · " + tr("SDK detected")
		if _controller.environment.sdk_available()
		else tr("godot-cpp not configured")
	)

func open_settings() -> void:
	environment.refresh()
	environment.popup_centered_clamped(Vector2i(680, 370), 0.94)

func _request_environment(engine: bool, message: String) -> void:
	open_settings()
	var note := environment.engine_note if engine else environment.sdk_note
	note.text = message

func _notice(caption: String, message: String) -> void:
	var creating := is_instance_valid(create_dialog) and create_dialog.visible
	UI.notice(create_dialog if creating else self, caption, message)

func _scan_changed(scanning: bool) -> void:
	_scanning = scanning
	_update_summary()

func _update_summary() -> void:
	summary.text = "Scanning for projects…" if _scanning else tr("Projects  ·  %d") % projects.rows.get_child_count()

func _selection_changed(path: String) -> void:
	_update_summary()
	_show_log(path)

func _toggle_output() -> void:
	output.visible = not output.visible
	_show_log(projects.selected)

func _show_log(path: String) -> void:
	if output.visible and path == projects.selected:
		output.display(path, _controller.build_log(path))

func _new_project() -> void:
	create_dialog = CreateProjectDialog.new(_controller.settings.last_parent)
	create_dialog.create_requested.connect(_create)
	_attach(create_dialog)
	create_dialog.open()

func _create(parent: String, title: String, cpp: bool) -> void:
	if _controller.create_project(parent, title, cpp):
		create_dialog.hide()

func _import_project() -> void:
	UI.picker(self, "Import Godot Project", FileDialog.FILE_MODE_OPEN_ANY, _controller.import_path)

func _scan_projects() -> void:
	if not _scanning:
		UI.picker(self, "Scan Folder", FileDialog.FILE_MODE_OPEN_DIR, _controller.scan_path)

func _offer_conversion(candidates: Array[ProjectInfo]) -> void:
	var dialog := EnableCppDialog.new(candidates)
	dialog.enable_requested.connect(_controller.enable_selected)
	_attach(dialog)
	dialog.open()

func _attach(dialog: AcceptDialog) -> void:
	add_child(dialog)
	dialog.visibility_changed.connect(func():
		if not dialog.visible:
			dialog.queue_free()
	)
