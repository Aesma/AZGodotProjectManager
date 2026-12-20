extends Control

const SettingsManager = preload("res://application/settings_manager.gd")
const EnvironmentManager = preload("res://application/environment_manager.gd")
const ProjectCatalog = preload("res://application/project_catalog.gd")
const BuildQueue = preload("res://application/build_queue.gd")
const ProjectController = preload("res://application/project_controller.gd")
const ProcessRunner = preload("res://services/process_runner.gd")
const BuildToolClient = preload("res://services/build/build_tool_client.gd")
const MainWindow = preload("res://ui/main_window.gd")

@export var settings_file := "user://manager.cfg"

func _ready() -> void:
	var settings := SettingsManager.new(settings_file)
	TranslationServer.set_locale(settings.language)

	var runner := ProcessRunner.new(get_tree())
	var tool := BuildToolClient.new(runner)
	var environment := EnvironmentManager.new(settings.read_environment(), runner)
	var catalog := ProjectCatalog.new(settings.read_projects())
	var queue := BuildQueue.new(environment.settings, tool)
	var controller := ProjectController.new(settings, environment, catalog, queue, tool)

	add_child(environment)
	add_child(queue)
	add_child(controller)
	add_child(MainWindow.new(controller))
