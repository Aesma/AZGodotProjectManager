#include <azreflect/plugin.h>
#include "options.hpp"
#include <string>

extern "C" AZREFLECT_EXPORT void azreflect_process(const AzDeclaration *decl, const AzResult *out) {
    for (size_t i = 0; i < decl->annotation_count; ++i) {
        const AzAnnotation &a = decl->annotations[i];
        if (decl->kind == AZ_FIELD && std::string_view(a.name) == "COMBAT_STAT") {
            out->reflect(out->context);
            each_option(a.arguments, [&](std::string_view name, std::string_view value) {
                if (name == "Min" && !value.empty()) {
                    out->metadata(out->context, "combat.min", std::string(value).c_str());
                }
            });
        }
    }
}
