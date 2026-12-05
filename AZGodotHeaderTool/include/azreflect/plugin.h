#pragma once

#include <stddef.h>

#ifdef __cplusplus
extern "C" {
#endif

#ifdef _WIN32
#define AZREFLECT_EXPORT __declspec(dllexport)
#else
#define AZREFLECT_EXPORT __attribute__((visibility("default")))
#endif

typedef enum {
    AZ_CLASS,
    AZ_STRUCT,
    AZ_FIELD,
    AZ_METHOD
} AzDeclarationKind;

typedef struct {
    const char *name;
    const char *arguments; /* Original text between the parentheses. */
} AzAnnotation;

typedef struct {
    AzDeclarationKind kind;
    const char *name;
    const char *qualified_name;
    const char *type; /* Field type or complete C++ method type. */
    const AzAnnotation *annotations;
    size_t annotation_count;
} AzDeclaration;

/* UTF-8 strings and callbacks are borrowed for this synchronous call only. */
typedef struct {
    void *context;
    void (*reflect)(void *context);
    void (*metadata)(void *context, const char *key, const char *value);
} AzResult;

AZREFLECT_EXPORT void azreflect_process(const AzDeclaration *declaration, const AzResult *result);

#ifdef __cplusplus
}
#endif
