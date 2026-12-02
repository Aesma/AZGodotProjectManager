#pragma once

#include <godot_cpp/classes/node.hpp>
#include <azreflect/binding.hpp>

GD_CLASS()
class DemoGameNode : public azreflect::Object<godot::Node> {
    GDCLASS(DemoGameNode, godot::Node)

protected:
    static void _bind_methods() {}

public:
    GD_GENERATED_BODY()
    void _ready() override;

private:
    GD_PROPERTY()
    int hidden_score = 10;

    GD_PROPERTY(EditDefaultsOnly)
    int damage = 20;

    GD_PROPERTY(EditAnywhere)
    int bonus = 0;

    GD_PROPERTY(VisibleDefaultsOnly)
    int base_level = 1;

    GD_PROPERTY(VisibleAnywhere, Transient)
    int current_combo = 0;
};
