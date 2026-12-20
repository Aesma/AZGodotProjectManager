extends VBoxContainer

const UI = preload("res://ui/ui.gd")
const Row = preload("res://ui/project_row.gd")
const ProjectController = preload("res://application/project_controller.gd")
const ProjectInfo = preload("res://models/project_info.gd")

const BuildRequest = preload("res://models/build_request.gd")
const Action = BuildRequest.Action

signal create_requested
signal import_requested
signal scan_requested
signal output_requested
signal selection_changed(path: String)

var selected := ""
var rows: VBoxContainer
var empty: CenterContainer
var empty_title: Label
var empty_hint: Label
var empty_actions: HBoxContainer
var filter: LineEdit
var order: OptionButton
var open_button: Button
var output_button: Button
var action_buttons: Dictionary[BuildRequest.Action, Button] = {}
var _controller: ProjectController

func _init(controller: ProjectController, output_panel: Control) -> void:
	_controller = controller
	size_flags_vertical = Control.SIZE_EXPAND_FILL
	add_theme_constant_override("separation", 4)
	var tools := HBoxContainer.new()
	add_child(tools)
	tools.add_child(UI.button("Create", create_requested.emit, "create"))
	tools.add_child(UI.button("Import…", import_requested.emit, "folder"))
	tools.add_child(UI.button("Scan…", scan_requested.emit, "search"))
	filter = LineEdit.new()
	filter.placeholder_text = "Filter projects"
	filter.right_icon = UI.icon("search")
	filter.clear_button_enabled = true
	filter.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	filter.text_changed.connect(func(_text): refresh())
	tools.add_child(filter)
	tools.add_child(UI.label("Sort by", 15, UI.MUTED))
	order = OptionButton.new()
	order.custom_minimum_size = Vector2(196, 34)
	order.add_item("Last modified")
	order.add_item("Project name")
	order.item_selected.connect(func(_index): refresh())
	tools.add_child(order)
	var workspace := HBoxContainer.new()
	workspace.size_flags_vertical = Control.SIZE_EXPAND_FILL
	add_child(workspace)
	# Keep the full action bar accessible while the output panel is expanded.
	var column := VBoxContainer.new()
	column.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	workspace.add_child(column)
	var list_area := PanelContainer.new()
	list_area.add_theme_stylebox_override("panel", UI.box(UI.LIST, 4, Color.TRANSPARENT, 5, 5))
	list_area.size_flags_vertical = Control.SIZE_EXPAND_FILL
	column.add_child(list_area)
	column.add_child(output_panel)
	var scroll := ScrollContainer.new()
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	list_area.add_child(scroll)
	rows = VBoxContainer.new()
	rows.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	rows.add_theme_constant_override("separation", 2)
	scroll.add_child(rows)
	empty = CenterContainer.new()
	empty.mouse_filter = Control.MOUSE_FILTER_IGNORE
	list_area.add_child(empty)
	var center := VBoxContainer.new()
	center.mouse_filter = Control.MOUSE_FILTER_IGNORE
	center.add_theme_constant_override("separation", 5)
	empty.add_child(center)
	empty_title = UI.label("", 16)
	empty_title.theme_type_variation = &"ManagerHeading"
	empty_title.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	center.add_child(empty_title)
	empty_hint = UI.label("", 15)
	empty_hint.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	center.add_child(empty_hint)
	empty_actions = HBoxContainer.new()
	empty_actions.alignment = BoxContainer.ALIGNMENT_CENTER
	var action_margin := UI.padding(center, 0, 9)
	action_margin.add_child(empty_actions)
	empty_actions.add_child(UI.button("Create New Project", create_requested.emit, "create"))
	empty_actions.add_child(UI.button("Import Existing Project", import_requested.emit, "folder"))
	var sidebar := VBoxContainer.new()
	sidebar.custom_minimum_size.x = 108
	workspace.add_child(sidebar)
	open_button = UI.button("Open Project", func(): _controller.open_project(selected), "edit")
	sidebar.add_child(open_button)
	sidebar.add_child(HSeparator.new())
	_add_action(sidebar, Action.GENERATE, "Generate Project", "generate")
	_add_action(sidebar, Action.BUILD, "Build", "build")
	_add_action(sidebar, Action.REBUILD, "Rebuild", "rebuild")
	_add_action(sidebar, Action.CLEAN, "Clean", "clean")
	sidebar.add_child(HSeparator.new())
	output_button = UI.button("Build Output", output_requested.emit, "output")
	sidebar.add_child(output_button)
	_controller.projects_changed.connect(refresh)

func _add_action(sidebar: VBoxContainer, action: BuildRequest.Action, caption: String, icon: String) -> void:
	var button := UI.button(caption, func(): _controller.request_action(selected, action), icon)
	button.disabled = true
	action_buttons[action] = button
	sidebar.add_child(button)

func refresh(preferred_path := "") -> void:
	if not preferred_path.is_empty():
		selected = preferred_path
	for child in rows.get_children():
		rows.remove_child(child)
		child.queue_free()
	var listed: Array[ProjectInfo] = []
	var query := filter.text.strip_edges().to_lower()
	var projects := _controller.catalog.get_projects()
	for info in projects:
		if query.is_empty() or (info.name + " " + info.root).to_lower().contains(query):
			listed.append(info)
	listed.sort_custom(func(a, b):
		if order.selected == 0 and a.time != b.time:
			return a.time > b.time
		return a.name.naturalnocasecmp_to(b.name) < 0)
	if not listed.any(func(item): return item.root == selected):
		selected = "" if listed.is_empty() else str(listed[0].root)
	for info in listed:
		var row := Row.new()
		row.setup(info, _controller.build_status(info.root), _controller.build_action(info.root), selected == info.root)
		row.selected.connect(_select)
		row.open_requested.connect(_controller.open_project)
		row.enable_requested.connect(_controller.request_enable)
		row.retry_requested.connect(_controller.retry)
		rows.add_child(row)
	empty.visible = listed.is_empty()
	empty_actions.get_parent().visible = projects.is_empty()
	empty_title.text = "No projects yet" if projects.is_empty() else "No matching projects"
	empty_hint.text = (
		"Create a project or import an existing project.godot."
		if projects.is_empty()
		else "Try a different name or path."
	)
	_update_actions()

func _update_actions() -> void:
	open_button.disabled = selected.is_empty() or _missing(selected)
	output_button.disabled = selected.is_empty()
	var allowed := _controller.can_run_action(selected)
	for button in action_buttons.values():
		button.disabled = not allowed
	selection_changed.emit(selected)

func _missing(path: String) -> bool:
	return _controller.catalog.get_project(path).availability == ProjectInfo.Availability.MISSING

func _select(path: String) -> void:
	selected = path
	for row in rows.get_children():
		row.set_active(row.root == path)
	_update_actions()
