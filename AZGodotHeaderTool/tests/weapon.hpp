#pragma once
#include <azreflect/markers.hpp>
#define COMBAT_STAT(...)

namespace sample {
GD_CLASS()
class ReflectorTestWeapon {
public:
    GD_GENERATED_BODY()
private:
    COMBAT_STAT(Min = 0)
    int health = 100;

    GD_PROPERTY(EditAnywhere, Replicated)
    int armor = 10;

    GD_FUNCTION(Server)
    bool can_upgrade(int cost) const { return cost <= armor; }

#if AZ_TEST_DEBUG
    GD_PROPERTY()
    int debug_only = 2;
#else
    GD_PROPERTY()
    int release_only = 3;
#endif
#if defined(__clang__)
    GD_PROPERTY() int clang_only = 4;
#elif defined(_MSC_VER)
    GD_PROPERTY() int msvc_only = 5;
#else
    GD_PROPERTY() int gcc_only = 6;
#endif
    int ignored = 0;
};
}
