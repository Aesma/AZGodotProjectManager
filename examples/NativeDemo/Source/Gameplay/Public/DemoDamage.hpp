#pragma once
#include <azreflect/markers.hpp>

GD_STRUCT()
struct DemoDamage {
    GD_GENERATED_BODY()

private:
    GD_PROPERTY(EditAnywhere)
    int maximum = 20;

    GD_FUNCTION()
    bool exceeds(int amount) const { return amount > maximum; }
};
