/* projects/MeuJogoPS1/src/hotreload.c — atualização ao vivo pelo PCDrv (ver include/hotreload.h). */
#include "hotreload.h"
#include <stdio.h>
#include <psxapi.h>

#ifdef PS1_HOTRELOAD

static int s_on;
static uint32_t s_version, s_acc;

int HotReload_ReadFile(const char *pc_name, void *buf, int max_bytes) {
    if (!s_on || !pc_name) return -1;
    int fd = PCopen(pc_name, 0);
    if (fd < 0) return -1;
    int n = PClseek(fd, 0, 2);
    PClseek(fd, 0, 0);
    if (n <= 0 || n > max_bytes) {
        PCclose(fd);
        return n > max_bytes ? -2 : -1;
    }
    int r = PCread(fd, buf, n);
    PCclose(fd);
    return r == n ? n : -1;
}

static uint32_t read_version(void) {
    char b[12] = { 0 };
    int n = HotReload_ReadFile("VIVO.TXT", b, (int)sizeof(b) - 1);
    uint32_t v = 0;
    for (int i = 0; i < n && b[i] >= '0' && b[i] <= '9'; i++) v = v * 10u + (uint32_t)(b[i] - '0');
    return v;
}

int HotReload_Init(void) {
    s_on = PCinit() >= 0;
    s_version = s_on ? read_version() : 0;
    printf("PS1ENGINE:HOTRELOAD %s versao=%u\n", s_on ? "PCDrv ligado" : "sem PCDrv (ligue no emulador)", (unsigned)s_version);
    return s_on;
}

int HotReload_Active(void) { return s_on; }
uint32_t HotReload_Version(void) { return s_version; }

int HotReload_ReadCdFile(const char *cd_path, void *buf, int max_bytes) {
    if (!s_on || !cd_path) return -1;
    char p[64];
    int j = 0;
    for (int i = cd_path[0] == '\\' ? 1 : 0; cd_path[i] && cd_path[i] != ';' && j < 63; i++) p[j++] = cd_path[i];
    p[j] = 0;
    return HotReload_ReadFile(p, buf, max_bytes);
}

int HotReload_Poll(uint32_t vblanks) {
    if (!s_on) return 0;
    s_acc += vblanks;
    if (s_acc < 30u) return 0;
    s_acc = 0;
    uint32_t v = read_version();
    if (v == 0 || v == s_version) return 0;
    s_version = v;
    return 1;
}

int HotReload_WriteFile(const char *pc_name, const void *data, int bytes) {
    if (!s_on) return -1;
    int fd = PCcreat(pc_name);
    if (fd < 0) return -1;
    int w = PCwrite(fd, data, bytes);
    PCclose(fd);
    return w;
}

#else /* build normal: só o CD */

int HotReload_Init(void) { return 0; }
int HotReload_Active(void) { return 0; }
uint32_t HotReload_Version(void) { return 0; }
int HotReload_ReadCdFile(const char *cd_path, void *buf, int max_bytes) {
    (void)cd_path;
    (void)buf;
    (void)max_bytes;
    return -1;
}
int HotReload_ReadFile(const char *pc_name, void *buf, int max_bytes) {
    (void)pc_name;
    (void)buf;
    (void)max_bytes;
    return -1;
}
int HotReload_Poll(uint32_t vblanks) {
    (void)vblanks;
    return 0;
}
int HotReload_WriteFile(const char *pc_name, const void *data, int bytes) {
    (void)pc_name;
    (void)data;
    (void)bytes;
    return -1;
}

#endif
