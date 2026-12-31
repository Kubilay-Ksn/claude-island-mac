// Echtes macOS-Milchglas (NSVisualEffectView) in Pillenform, direkt hinter dem Inhalt des Island-Fensters.
// Bewusst reines C über die Objective-C-Laufzeit und ohne Apple-Header: So lässt es sich auch unter Linux für den Mac bauen.
#include <stddef.h>
#include <stdint.h>
#include <stdbool.h>

typedef void *id; typedef void *SEL;
typedef struct { double x, y, w, h; } Rect;          // CGRect
extern id objc_getClass(const char *);
extern SEL sel_registerName(const char *);
extern void objc_msgSend(void);
#define SENDE(R, ...) ((R (*)(id, SEL, ##__VA_ARGS__))objc_msgSend)
#define S(n) sel_registerName(n)

typedef void *napi_env, *napi_value, *napi_callback_info; typedef int napi_status;
typedef napi_value (*napi_callback)(napi_env, napi_callback_info);
extern napi_status napi_get_cb_info(napi_env, napi_callback_info, size_t *, napi_value *, napi_value *, void **);
extern napi_status napi_get_value_double(napi_env, napi_value, double *);
extern napi_status napi_get_buffer_info(napi_env, napi_value, void **, size_t *);
extern napi_status napi_get_boolean(napi_env, bool, napi_value *);
extern napi_status napi_create_function(napi_env, const char *, size_t, napi_callback, void *, napi_value *);
extern napi_status napi_set_named_property(napi_env, napi_value, const char *, napi_value);

static id glas;

static id text(const char *t) { return SENDE(id, const char *)(objc_getClass("NSString"), S("stringWithUTF8String:"), t); }
static napi_value wahr(napi_env e, bool b) { napi_value v = NULL; napi_get_boolean(e, b, &v); return v; }

// an(fensterHandle): legt die Glasscheibe unter den Inhalt
static napi_value An(napi_env e, napi_callback_info i)
{
    size_t n = 1, l = 0; napi_value a[1]; void *p = NULL;
    if (glas || napi_get_cb_info(e, i, &n, a, NULL, NULL) || n < 1 || napi_get_buffer_info(e, a[0], &p, &l) || l < sizeof(id)) return wahr(e, glas != NULL);
    id ansicht = *(id *)p, klasse = objc_getClass("NSVisualEffectView");
    if (!ansicht || !klasse) return wahr(e, false);
    Rect r = { 0, 0, 10, 10 };
    id g = SENDE(id, Rect)(SENDE(id)(klasse, S("alloc")), S("initWithFrame:"), r);
    if (!g) return wahr(e, false);
    SENDE(void, long)(g, S("setMaterial:"), 13);         // HUDWindow
    SENDE(void, long)(g, S("setBlendingMode:"), 0);      // hinter dem Fenster
    SENDE(void, long)(g, S("setState:"), 1);             // immer aktiv, auch ohne Fokus
    id dunkel = SENDE(id, id)(objc_getClass("NSAppearance"), S("appearanceNamed:"), text("NSAppearanceNameVibrantDark"));
    if (dunkel) SENDE(void, id)(g, S("setAppearance:"), dunkel);
    SENDE(void, signed char)(g, S("setWantsLayer:"), 1);
    id ebene = SENDE(id)(g, S("layer"));
    if (ebene) { SENDE(void, signed char)(ebene, S("setMasksToBounds:"), 1); }
    SENDE(void, signed char)(g, S("setHidden:"), 1);
    SENDE(void, id, long, id)(ansicht, S("addSubview:positioned:relativeTo:"), g, -1, NULL);
    glas = g;
    return wahr(e, true);
}

// form(x, vonUnten, breite, hoehe, radius, deckkraft)
static napi_value Form(napi_env e, napi_callback_info i)
{
    size_t n = 6; napi_value a[6]; double z[6];
    if (!glas || napi_get_cb_info(e, i, &n, a, NULL, NULL) || n < 6) return wahr(e, false);
    for (int k = 0; k < 6; k++) if (napi_get_value_double(e, a[k], &z[k]) || z[k] != z[k]) return wahr(e, false);
    Rect r = { z[0], z[1], z[2] < 1 ? 1 : z[2], z[3] < 1 ? 1 : z[3] };
    SENDE(void, signed char)(glas, S("setHidden:"), z[5] < .02);
    SENDE(void, Rect)(glas, S("setFrame:"), r);
    SENDE(void, double)(glas, S("setAlphaValue:"), z[5]);
    id ebene = SENDE(id)(glas, S("layer"));
    if (ebene) SENDE(void, double)(ebene, S("setCornerRadius:"), z[4]);
    return wahr(e, true);
}

__attribute__((visibility("default"))) napi_value napi_register_module_v1(napi_env e, napi_value x)
{
    napi_value f;
    if (!napi_create_function(e, "an", (size_t)-1, An, NULL, &f)) napi_set_named_property(e, x, "an", f);
    if (!napi_create_function(e, "form", (size_t)-1, Form, NULL, &f)) napi_set_named_property(e, x, "form", f);
    return x;
}
