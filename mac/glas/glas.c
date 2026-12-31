// Echtes macOS-Glas in Pillenform, direkt hinter dem Inhalt des Island-Fensters. Zwei Stile zur Wahl:
//   Liquid Glass      Milchglas (NSVisualEffectView)
//   Prism Wrap Glass  ab macOS 26 Apples klares Glas (NSGlassEffectView), dessen Kante live bricht, was dahinter liegt.
//                     Davor: freie Mitte, und nur ein schmaler Rand aus Milchglas nimmt die Farben des Schreibtischs auf.
// Dazu die Glastropfen für Start und Ende in einem eigenen, durchlässigen Fenster.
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

extern void *dlopen(const char *, int); extern void *dlsym(void *, const char *);

typedef void *napi_env, *napi_value, *napi_callback_info; typedef int napi_status;
typedef napi_value (*napi_callback)(napi_env, napi_callback_info);
extern napi_status napi_get_cb_info(napi_env, napi_callback_info, size_t *, napi_value *, napi_value *, void **);
extern napi_status napi_get_value_double(napi_env, napi_value, double *);
extern napi_status napi_get_buffer_info(napi_env, napi_value, void **, size_t *);
extern napi_status napi_get_value_string_utf8(napi_env, napi_value, char *, size_t, size_t *);
extern napi_status napi_get_value_bool(napi_env, napi_value, bool *);
extern napi_status napi_get_boolean(napi_env, bool, napi_value *);
extern napi_status napi_create_function(napi_env, const char *, size_t, napi_callback, void *, napi_value *);
extern napi_status napi_set_named_property(napi_env, napi_value, const char *, napi_value);

static id glas, milch, klar; static bool prisma, echt; enum { TROPFEN = 32 }; static id fenster, tropfen[TROPFEN]; static bool sichtbar[TROPFEN];

static id text(const char *t) { return SENDE(id, const char *)(objc_getClass("NSString"), S("stringWithUTF8String:"), t); }
static napi_value wahr(napi_env e, bool b) { napi_value v = NULL; napi_get_boolean(e, b, &v); return v; }

static id neu(const char *klasse, Rect r) { id k = objc_getClass(klasse); return k ? SENDE(id, Rect)(SENDE(id)(k, S("alloc")), S("initWithFrame:"), r) : NULL; }
static void ohneBewegung(bool an) { id k = objc_getClass("CATransaction"); if (!k) return; if (an) { SENDE(void)(k, S("begin")); SENDE(void, signed char)(k, S("setDisableActions:"), 1); } else SENDE(void)(k, S("commit")); }

static id milchglas(Rect r, long stoff)
{
    id g = neu("NSVisualEffectView", r); if (!g) return NULL;
    SENDE(void, long)(g, S("setMaterial:"), stoff);
    SENDE(void, long)(g, S("setBlendingMode:"), 0);      // hinter dem Fenster
    SENDE(void, long)(g, S("setState:"), 1);             // immer aktiv, auch ohne Fokus
    id dunkel = SENDE(id, id)(objc_getClass("NSAppearance"), S("appearanceNamed:"), text("NSAppearanceNameVibrantDark"));
    if (dunkel) SENDE(void, id)(g, S("setAppearance:"), dunkel);
    SENDE(void, signed char)(g, S("setWantsLayer:"), 1);
    id ebene = SENDE(id)(g, S("layer"));
    if (ebene) SENDE(void, signed char)(ebene, S("setMasksToBounds:"), 1);
    return g;
}
static id klarglas(Rect r)
{
    id g = neu("NSGlassEffectView", r); if (!g) return NULL;
    SENDE(void, long)(g, S("setStyle:"), 1);             // clear
    return g;
}
static bool istKlar(id g) { id k = objc_getClass("NSGlassEffectView"); return k && SENDE(signed char, id)(g, S("isKindOfClass:"), k); }
static void forme(id g, Rect r, double radius)
{
    SENDE(void, Rect)(g, S("setFrame:"), r);
    if (istKlar(g)) { SENDE(void, double)(g, S("setCornerRadius:"), radius); return; }
    id ebene = SENDE(id)(g, S("layer")); if (ebene) SENDE(void, double)(ebene, S("setCornerRadius:"), radius);
}

// an(fensterHandle): legt beide Glasscheiben unter den Inhalt
static napi_value An(napi_env e, napi_callback_info i)
{
    size_t n = 1, l = 0; napi_value a[1]; void *p = NULL;
    if (glas || napi_get_cb_info(e, i, &n, a, NULL, NULL) || n < 1 || napi_get_buffer_info(e, a[0], &p, &l) || l < sizeof(id)) return wahr(e, glas != NULL);
    id ansicht = *(id *)p; Rect r = { 0, 0, 10, 10 };
    if (!ansicht || !(milch = milchglas(r, 13))) return wahr(e, false);      // 13 = HUDWindow
    klar = klarglas(r); echt = klar != NULL; if (!klar) klar = milchglas(r, 13);
    id beide[2] = { milch, klar };
    for (int k = 0; k < 2; k++) if (beide[k]) { SENDE(void, signed char)(beide[k], S("setHidden:"), 1); SENDE(void, id, long, id)(ansicht, S("addSubview:positioned:relativeTo:"), beide[k], -1, NULL); }
    glas = milch;
    return wahr(e, true);
}

// stil(prisma): wechselt die Scheibe.  Antwort: true, wenn macOS das klare Glas selbst kann
static napi_value Stil(napi_env e, napi_callback_info i)
{
    size_t n = 1; napi_value a[1]; bool p = false;
    if (!glas || napi_get_cb_info(e, i, &n, a, NULL, NULL) || n < 1 || napi_get_value_bool(e, a[0], &p)) return wahr(e, echt);
    if (p != prisma && klar) { SENDE(void, signed char)(glas, S("setHidden:"), 1); prisma = p; glas = p ? klar : milch; }
    return wahr(e, echt);
}

// rand(png, ecke): Form des Randes für macOS vor 26. Das Bild ist nur die Schablone, die Farben kommen vom Glas dahinter
static napi_value Rand(napi_env e, napi_callback_info i)
{
    size_t n = 2, l = 0; napi_value a[2]; void *p = NULL; double ecke; typedef struct { double o, l, u, r; } Rahmen; typedef struct { double b, h; } Mass;
    if (echt || !klar || napi_get_cb_info(e, i, &n, a, NULL, NULL) || n < 2 || napi_get_buffer_info(e, a[0], &p, &l) || napi_get_value_double(e, a[1], &ecke)) return wahr(e, false);
    id daten = SENDE(id, const void *, unsigned long)(objc_getClass("NSData"), S("dataWithBytes:length:"), p, l), b = SENDE(id, id)(SENDE(id)(objc_getClass("NSImage"), S("alloc")), S("initWithData:"), daten);
    if (!b) return wahr(e, false);
    Rahmen rahmen = { ecke, ecke, ecke, ecke }; Mass m = { ecke * 2 + 2, ecke * 2 + 2 };
    SENDE(void, Mass)(b, S("setSize:"), m); SENDE(void, Rahmen)(b, S("setCapInsets:"), rahmen); SENDE(void, long)(b, S("setResizingMode:"), 1);      // strecken
    SENDE(void, id)(klar, S("setMaskImage:"), b); SENDE(void)(b, S("release"));
    return wahr(e, true);
}

// form(x, vonUnten, breite, hoehe, radius, deckkraft)
static napi_value Form(napi_env e, napi_callback_info i)
{
    size_t n = 6; napi_value a[6]; double z[6];
    if (!glas || napi_get_cb_info(e, i, &n, a, NULL, NULL) || n < 6) return wahr(e, false);
    for (int k = 0; k < 6; k++) if (napi_get_value_double(e, a[k], &z[k]) || z[k] != z[k]) return wahr(e, false);
    Rect r = { z[0], z[1], z[2] < 1 ? 1 : z[2], z[3] < 1 ? 1 : z[3] };
    ohneBewegung(true);
    SENDE(void, signed char)(glas, S("setHidden:"), z[5] < .02);
    forme(glas, r, z[4]); SENDE(void, double)(glas, S("setAlphaValue:"), z[5]);
    ohneBewegung(false);
    return wahr(e, true);
}

// tropfen(breite, hoehe, zahlen): zeigt Glastropfen auf dem Hauptbildschirm, je fünf Zahlen: x, vonUnten, breite, hoehe, radius.  Ohne Zahlen: Fenster weg
static napi_value TropfenBild(napi_env e, napi_callback_info i)
{
    size_t n = 3, l = 0; napi_value a[3]; double b, h; void *p = NULL;
    if (napi_get_cb_info(e, i, &n, a, NULL, NULL) || n < 2 || napi_get_value_double(e, a[0], &b) || napi_get_value_double(e, a[1], &h) || !(b > 0 && h > 0)) return wahr(e, false);
    if (n < 3 || napi_get_buffer_info(e, a[2], &p, &l)) { if (fenster) SENDE(void, id)(fenster, S("orderOut:"), NULL); return wahr(e, true); }
    Rect alles = { 0, 0, b, h };
    if (!fenster) {
        id f = SENDE(id, Rect, unsigned long, unsigned long, signed char)(SENDE(id)(objc_getClass("NSPanel"), S("alloc")), S("initWithContentRect:styleMask:backing:defer:"), alles, 128, 2, 0);      // 128 = nimmt nie den Fokus
        if (!f) return wahr(e, false);
        SENDE(void, signed char)(f, S("setOpaque:"), 0); SENDE(void, id)(f, S("setBackgroundColor:"), SENDE(id)(objc_getClass("NSColor"), S("clearColor"))); SENDE(void, signed char)(f, S("setHasShadow:"), 0);
        SENDE(void, signed char)(f, S("setIgnoresMouseEvents:"), 1); SENDE(void, signed char)(f, S("setHidesOnDeactivate:"), 0); SENDE(void, long)(f, S("setLevel:"), 1000); SENDE(void, unsigned long)(f, S("setCollectionBehavior:"), 1 | 256);      // auf allen Schreibtischen, auch über Vollbild
        id flaeche = neu("NSView", alles), behaelter = neu("NSGlassEffectContainerView", alles), ganz = SENDE(id)(f, S("contentView")); SENDE(void, signed char)(ganz, S("setWantsLayer:"), 1);
        // Der Behälter lässt nahe Tropfen ineinanderfließen
        if (behaelter) { SENDE(void, double)(behaelter, S("setSpacing:"), 16); SENDE(void, id)(behaelter, S("setContentView:"), flaeche); SENDE(void, id)(ganz, S("addSubview:"), behaelter); } else SENDE(void, id)(ganz, S("addSubview:"), flaeche);
        for (int k = 0; k < TROPFEN; k++) { Rect r = { 0, 0, 10, 10 }; id t = klarglas(r); if (!t) t = milchglas(r, 13); if (!t) return wahr(e, false); SENDE(void, signed char)(t, S("setHidden:"), 1); SENDE(void, id)(flaeche, S("addSubview:"), t); tropfen[k] = t; }
        fenster = f;
    }
    const double *z = p; int zahl = (int)(l / 40); if (zahl > TROPFEN) zahl = TROPFEN;
    ohneBewegung(true);
    for (int k = 0; k < TROPFEN; k++) {
        bool da = k < zahl; if (da) { const double *t = z + k * 5; Rect r = { t[0], t[1], t[2] < 1 ? 1 : t[2], t[3] < 1 ? 1 : t[3] }; forme(tropfen[k], r, t[4]); }
        if (da != sichtbar[k]) { SENDE(void, signed char)(tropfen[k], S("setHidden:"), !da); sichtbar[k] = da; }
    }
    ohneBewegung(false);
    if (!SENDE(signed char)(fenster, S("isVisible"))) SENDE(void)(fenster, S("orderFrontRegardless"));
    return wahr(e, true);
}

// ton(nr, wavDatei): lässt den Tondienst von macOS spielen. Spielt die App selbst, fragt macOS bei manchen Geräten nach dem Mikrofon.
static napi_value Ton(napi_env e, napi_callback_info i)
{
    static uint32_t kennung[4]; static int (*erstelle)(id, uint32_t *); static void (*spiele)(uint32_t);
    size_t n = 2, l = 0; napi_value a[2]; double nr; char pfad[1024];
    if (napi_get_cb_info(e, i, &n, a, NULL, NULL) || n < 2 || napi_get_value_double(e, a[0], &nr) || !(nr >= 0 && nr < 4) || napi_get_value_string_utf8(e, a[1], pfad, sizeof pfad, &l)) return wahr(e, false);
    if (!spiele) {
        void *b = dlopen("/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox", 1);
        if (!b) return wahr(e, false);
        erstelle = (int (*)(id, uint32_t *))dlsym(b, "AudioServicesCreateSystemSoundID"); spiele = (void (*)(uint32_t))dlsym(b, "AudioServicesPlaySystemSound");
        if (!erstelle || !spiele) { spiele = NULL; return wahr(e, false); }
    }
    int k = (int)nr;
    if (!kennung[k] && erstelle(SENDE(id, id)(objc_getClass("NSURL"), S("fileURLWithPath:"), text(pfad)), &kennung[k])) { kennung[k] = 0; return wahr(e, false); }
    spiele(kennung[k]); return wahr(e, true);
}

__attribute__((visibility("default"))) napi_value napi_register_module_v1(napi_env e, napi_value x)
{
    static const struct { const char *name; napi_callback f; } alle[] = { { "an", An }, { "stil", Stil }, { "rand", Rand }, { "form", Form }, { "tropfen", TropfenBild }, { "ton", Ton } };
    napi_value f;
    for (int k = 0; k < 6; k++) if (!napi_create_function(e, alle[k].name, (size_t)-1, alle[k].f, NULL, &f)) napi_set_named_property(e, x, alle[k].name, f);
    return x;
}
