#include <azreflect/plugin.h>
#include "options.hpp"

extern "C" AZREFLECT_EXPORT void azreflect_process(const AzDeclaration *decl, const AzResult *out) {
    for (size_t i = 0; i < decl->annotation_count; ++i) {
        const AzAnnotation &a = decl->annotations[i];
        each_option(a.arguments, [&](std::string_view name, std::string_view) {
            if (std::string_view(a.name) == "GD_PROPERTY" && name == "Replicated") {
                out->metadata(out->context, "network.replicated", "true");
            }
            if (std::string_view(a.name) == "GD_FUNCTION" && name == "Server") {
                out->metadata(out->context, "network.server", "true");
            }
        });
    }
}
