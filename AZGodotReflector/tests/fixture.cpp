#include <godot_cpp/godot.hpp>
#include <godot_cpp/core/defs.hpp>

void reflection_fixture_register_reflection();

static void initialize(godot::ModuleInitializationLevel level) {
    if (level == godot::MODULE_INITIALIZATION_LEVEL_SCENE) {
        reflection_fixture_register_reflection();
    }
}

static void terminate(godot::ModuleInitializationLevel) {}

extern "C" GDExtensionBool GDE_EXPORT reflection_fixture_init(
    GDExtensionInterfaceGetProcAddress get_proc_address,
    GDExtensionClassLibraryPtr library,
    GDExtensionInitialization *initialization
) {
    godot::GDExtensionBinding::InitObject init(get_proc_address, library, initialization);
    init.register_initializer(initialize);
    init.register_terminator(terminate);
    init.set_minimum_library_initialization_level(godot::MODULE_INITIALIZATION_LEVEL_SCENE);
    return init.init();
}
