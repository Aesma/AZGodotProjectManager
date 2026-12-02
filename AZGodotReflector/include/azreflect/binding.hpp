#pragma once

#include "markers.hpp"
#include <godot_cpp/classes/editor_interface.hpp>
#include <godot_cpp/classes/engine.hpp>
#include <godot_cpp/classes/node.hpp>
#include <godot_cpp/classes/resource.hpp>
#include <godot_cpp/core/class_db.hpp>
#include <type_traits>
#include <string_view>
#include <utility>
#include <vector>

namespace azreflect {
enum class Inspector {
    Hidden,
    EditAnywhere,
    EditDefaultsOnly,
    VisibleAnywhere,
    VisibleDefaultsOnly
};

struct Metadata {
    std::string_view declaration, key, value;
};

inline auto &metadata_entries() {
    static std::vector<Metadata> entries;
    return entries;
}

inline void add_metadata(const char *declaration, const char *key, const char *value) {
    metadata_entries().push_back({declaration, key, value});
}

inline const Metadata *find_metadata(std::string_view declaration, std::string_view key) {
    for (const auto &entry : metadata_entries()) {
        if (entry.declaration == declaration && entry.key == key) {
            return &entry;
        }
    }
    return nullptr;
}

inline uint32_t editor_usage(Inspector mode, bool instance) {
    using namespace godot;
    switch (mode) {
        case Inspector::EditAnywhere:
            return PROPERTY_USAGE_EDITOR;
        case Inspector::EditDefaultsOnly:
            return PROPERTY_USAGE_EDITOR | (instance ? PROPERTY_USAGE_READ_ONLY : 0);
        case Inspector::VisibleAnywhere:
            return PROPERTY_USAGE_EDITOR | PROPERTY_USAGE_READ_ONLY;
        case Inspector::VisibleDefaultsOnly:
            return instance ? 0 : PROPERTY_USAGE_EDITOR | PROPERTY_USAGE_READ_ONLY;
        default:
            return 0;
    }
}

namespace detail {
struct ContextProperty {
    const char *type;
    const char *name;
    Inspector mode;
};

inline auto &context_properties() {
    static std::vector<ContextProperty> properties;
    return properties;
}

inline bool is_scene_instance(const godot::Object *object) {
    using namespace godot;
    const auto *editor = EditorInterface::get_singleton();
    const Node *root = editor ? editor->get_edited_scene_root() : nullptr;
    if (!root) {
        return false;
    }
    auto *node = Object::cast_to<Node>(object);
    if (!node) {
        const auto *resource = Object::cast_to<Resource>(object);
        if (!resource) {
            return false;
        }
        node = resource->get_local_scene();
        if (!node) {
            const String path = resource->get_path();
            return path.contains("::") && path.get_slice("::", 0) != root->get_scene_file_path();
        }
    }
    bool nested = false;
    // Children added beneath an instance can still be owned by the open scene.
    for (; node && node != root; node = node->get_owner()) {
        nested |= !node->get_scene_file_path().is_empty();
    }
    return node == root && nested;
}

template<class Base> struct NativeStorage : Base {
    template<class Owner> Owner &az_value() {
        return static_cast<Owner &>(*this);
    }

    template<class Owner> const Owner &az_value() const {
        return static_cast<const Owner &>(*this);
    }
};

template<class Value> struct ResourceStorage : godot::Resource {
    Value value{};

    template<class> Value &az_value() {
        return value;
    }

    template<class> const Value &az_value() const {
        return value;
    }
};
template<class> struct Member;

template<class T, class C> struct Member<T C::*> {
    using Type = T;
    using Owner = C;
};

template<class Storage> class Access : public Storage {
protected:
    void _validate_property(godot::PropertyInfo &info) const {
        Storage::_validate_property(info);
        if (!godot::Engine::get_singleton()->is_editor_hint()) {
            return;
        }
        for (const auto &prop : context_properties()) {
            if (info.name != godot::StringName(prop.name) || !this->is_class(prop.type)) {
                continue;
            }
            info.usage &= ~(godot::PROPERTY_USAGE_EDITOR | godot::PROPERTY_USAGE_READ_ONLY);
            info.usage |= editor_usage(prop.mode, is_scene_instance(this));
            return;
        }
    }

public:
    template<auto Field> auto az_get() const {
        return this->template az_value<typename Member<decltype(Field)>::Owner>().*Field;
    }

    template<auto Field> void az_set(typename Member<decltype(Field)>::Type value) {
        this->template az_value<typename Member<decltype(Field)>::Owner>().*Field = value;
    }

    template<auto Fn, class R, class... A> R az_call(A... args) {
        return (this->template az_value<typename Member<decltype(Fn)>::Owner>().*Fn)(
            std::forward<A>(args)...
        );
    }

    template<auto Fn, class R, class... A> R az_call_const(A... args) const {
        return (this->template az_value<typename Member<decltype(Fn)>::Owner>().*Fn)(
            std::forward<A>(args)...
        );
    }
};
} // namespace detail

// GDCLASS still names the real Godot parent, for example GDCLASS(Weapon, godot::Node).
template<class Base> using Object = detail::Access<detail::NativeStorage<Base>>;
template<class Value> using ValueResource = detail::Access<detail::ResourceStorage<Value>>;

template<class Host, auto Field>
void bind_property(
    const char *type, const char *name, const char *setter, const char *getter, Inspector mode, bool transient
) {
    using T = typename detail::Member<decltype(Field)>::Type;
    using namespace godot;
    ClassDB::bind_method(D_METHOD(getter), static_cast<T (Host::*)() const>(&Host::template az_get<Field>));
    ClassDB::bind_method(
        D_METHOD(setter, "value"), static_cast<void (Host::*)(T)>(&Host::template az_set<Field>)
    );
    auto info = GetTypeInfo<T>::get_class_info();
    info.name = name;
    info.usage &= ~(PROPERTY_USAGE_STORAGE | PROPERTY_USAGE_EDITOR | PROPERTY_USAGE_READ_ONLY);
    info.usage |= editor_usage(mode, false) | (transient ? 0 : PROPERTY_USAGE_STORAGE);
    ClassDB::add_property(Host::get_class_static(), info, setter, getter);
    if (mode == Inspector::EditDefaultsOnly || mode == Inspector::VisibleDefaultsOnly) {
        detail::context_properties().push_back({type, name, mode});
    }
}

template<class Host, auto Fn, class R, class C, class... A>
void bind_function(const godot::MethodDefinition &method, R (C::*)(A...)) {
    auto bound = static_cast<R (Host::*)(A...)>(&Host::template az_call<Fn, R, A...>);
    godot::ClassDB::bind_method(method, bound);
}

template<class Host, auto Fn, class R, class C, class... A>
void bind_function(const godot::MethodDefinition &method, R (C::*)(A...) const) {
    auto bound = static_cast<R (Host::*)(A...) const>(&Host::template az_call_const<Fn, R, A...>);
    godot::ClassDB::bind_method(method, bound);
}
} // namespace azreflect
