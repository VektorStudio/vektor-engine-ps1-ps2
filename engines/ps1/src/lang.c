/* E3: os idiomas (ver lang.h). */
#include "lang.h"
#include <stddef.h>

uint8_t g_Lang = LANG_PT;

uint32_t Lang_Hash(const char *s) {
    uint32_t h = 2166136261u;
    for (const uint8_t *p = (const uint8_t *)s; *p; p++) h = (h ^ *p) * 16777619u;
    return h;
}

const char *Lang_Text(const char *pt) {
    if (g_Lang != LANG_EN || !pt || !pt[0] || g_LangEnCount == 0u) return pt;
    uint32_t h = Lang_Hash(pt), lo = 0, hi = g_LangEnCount;
    while (lo < hi) {
        uint32_t mid = (lo + hi) / 2u;
        if (g_LangEn[mid].hash < h) lo = mid + 1u;
        else hi = mid;
    }
    return lo < g_LangEnCount && g_LangEn[lo].hash == h ? g_LangEn[lo].text : pt;
}
