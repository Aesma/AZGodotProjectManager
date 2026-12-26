#pragma once

#if !AZ_WITH_EDITOR
#error GameplayEditor must not participate in a Game build.
#endif

#include <godot_cpp/classes/editor_plugin.hpp>
#include <godot_cpp/variant/utility_functions.hpp>

class DemoEditorPlugin : public godot::EditorPlugin {
    GDCLASS(DemoEditorPlugin, godot::EditorPlugin)

protected:
    static void _bind_methods() {}

public:
    void _enter_tree() override {
        godot::UtilityFunctions::print("NativeDemo: DemoEditorPlugin enabled");
    }
};
