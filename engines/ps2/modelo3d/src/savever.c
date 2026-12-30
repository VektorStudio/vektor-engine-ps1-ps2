#include "savever.h"

#include <stdio.h>
#include <string.h>

int Save_Montar(char *out, int max, int versao, const char *texto, int n)
{
    if (!out || max <= 0 || n < 0 || versao < 0) return -1;
    int h = snprintf(out, (size_t)max, "PS2V%d\n", versao);
    if (h < 0 || h + n > max) return -1;
    if (n > 0) memcpy(out + h, texto, (size_t)n);
    return h + n;
}

int Save_Ler(const char *buf, int n, int *versao)
{
    if (versao) *versao = 0;
    if (!buf || n < 6 || memcmp(buf, "PS2V", 4) != 0) return 0;
    int v = 0, i = 4;
    while (i < n && i < 14 && buf[i] >= '0' && buf[i] <= '9') v = v * 10 + (buf[i++] - '0');
    if (i == 4 || i >= n || buf[i] != '\n') return 0; /* não é o cabeçalho: o texto inteiro */
    if (versao) *versao = v;
    return i + 1;
}

int Save_LugarBom(const Caixa *caixas, int n, float raio, float *x, float *z)
{
    int mudou = 0;
    for (int passada = 0; passada < 8; passada++) {
        int dentro = 0;
        for (int i = 0; i < n; i++) {
            const Caixa *c = &caixas[i];
            if (c->max[1] < 0.3f) continue; /* o chão e o degrau baixo não barram */
            float x0 = c->min[0] - raio, x1 = c->max[0] + raio, z0 = c->min[2] - raio, z1 = c->max[2] + raio;
            if (*x <= x0 || *x >= x1 || *z <= z0 || *z >= z1) continue;
            /* o lado mais perto (com 1 cm a mais, para não ficar encostado na borda) */
            float d[4] = { *x - x0, x1 - *x, *z - z0, z1 - *z };
            int m = 0;
            for (int k = 1; k < 4; k++)
                if (d[k] < d[m]) m = k;
            if (m == 0) *x = x0 - 0.01f;
            else if (m == 1) *x = x1 + 0.01f;
            else if (m == 2) *z = z0 - 0.01f;
            else *z = z1 + 0.01f;
            dentro = mudou = 1;
        }
        if (!dentro) break;
    }
    return mudou;
}

int Save_Teste(char *msg, int max)
{
    char buf[64];
    int t = Save_Montar(buf, (int)sizeof buf, 7, "x=1;y=2", 7), v = -1;
    int ini = t > 0 ? Save_Ler(buf, t, &v) : -1;
    int volta = t == 13 && v == 7 && ini == 6 && memcmp(buf + ini, "x=1;y=2", 7) == 0;
    int v0 = -1, ini0 = Save_Ler("x=1;y=2", 7, &v0);
    int antigo = v0 == 0 && ini0 == 0;
    int cabe = Save_Montar(buf, 8, 1, "texto longo demais", 18) == -1;
    /* a parede de 4 m de x = 0 a 0,2 e uma caixa colada nela (0,2 a 1,0): o ponto em x = 0,15 sai pelo lado de x < 0 */
    Caixa c[3] = { { { 0.0f, 0.0f, -2.0f }, { 0.2f, 2.5f, 2.0f }, 0 }, { { 0.2f, 0.0f, -0.5f }, { 1.0f, 1.0f, 0.5f }, 0 },
                   { { -5.0f, -0.1f, -5.0f }, { 5.0f, 0.0f, 5.0f }, 0 } };
    float x = 0.15f, z = 0.0f;
    int saiu = Save_LugarBom(c, 3, 0.3f, &x, &z);
    int fora = saiu && x < -0.3f;
    /* dentro da caixa colada, mais perto do lado de x = 1: sai para x > 1,3 */
    float x2 = 0.9f, z2 = 0.0f;
    int saiu2 = Save_LugarBom(c, 3, 0.3f, &x2, &z2) && x2 > 1.3f;
    float xb = 3.0f, zb = 3.0f;
    int bom = !Save_LugarBom(c, 3, 0.3f, &xb, &zb) && xb == 3.0f && zb == 3.0f;
    int ok = volta && antigo && cabe && fora && saiu2 && bom;
    if (msg)
        snprintf(msg, (size_t)max, "cabecalho volta %d (versao %d), save antigo versao 0 %d, sem espaco %d; dentro da parede -> x=%.0f cm %d, na caixa -> x=%.0f cm %d, o lugar bom fica %d%s",
                 volta, v, antigo, cabe, (double)(x * 100.0f), fora, (double)(x2 * 100.0f), saiu2, bom, ok ? "" : " falhou");
    return ok;
}

/* ---------------- Auto-save de checkpoint com cooldown e checksum FNV-1a ---------------- */

static int s_chk_cooldown = SAVE_CHECKPOINT_COOLDOWN_PADRAO;
static int s_chk_ultimo_quadro = -SAVE_CHECKPOINT_COOLDOWN_PADRAO;

static uint32_t s_fnv1a(const char *dados, int n)
{
    uint32_t h = 2166136261u;
    for (int i = 0; i < n; i++) {
        h ^= (unsigned char)dados[i];
        h *= 16777619u;
    }
    return h;
}

void Save_CheckpointReset(void)
{
    s_chk_ultimo_quadro = -s_chk_cooldown;
}

void Save_CheckpointConfig(int cooldown_quadros)
{
    if (cooldown_quadros < 60) cooldown_quadros = 60;
    if (cooldown_quadros > 36000) cooldown_quadros = 36000;
    s_chk_cooldown = cooldown_quadros;
}

int Save_CheckpointPodeGravar(int quadro_atual)
{
    return (quadro_atual - s_chk_ultimo_quadro) >= s_chk_cooldown;
}

int Save_CheckpointGravar(const char *sala, float x, float y, float z, float yaw, uint32_t flags,
                          int quadro_atual, int forcar, char *out_buf, int out_max)
{
    if (!out_buf || out_max < 64) return -1;
    if (!forcar && !Save_CheckpointPodeGravar(quadro_atual)) return 0; /* respeita cooldown */
    char corpo[192];
    char sala_limpa[32];
    int si = 0;
    if (sala) {
        for (; sala[si] && si < 31; si++) {
            char c = sala[si];
            sala_limpa[si] = (c == ' ' || c == '\n' || c == '\r' || c == '\t') ? '_' : c;
        }
    }
    sala_limpa[si] = 0;
    if (si == 0) { sala_limpa[0] = 's'; sala_limpa[1] = 0; }

    int ncorpo = snprintf(corpo, sizeof corpo, "%s %.3f %.3f %.3f %.3f %u %d",
                          sala_limpa, (double)x, (double)y, (double)z, (double)yaw, (unsigned int)flags, quadro_atual);
    if (ncorpo <= 0 || ncorpo >= (int)sizeof corpo) return -1;
    uint32_t crc = s_fnv1a(corpo, ncorpo);
    int total = snprintf(out_buf, (size_t)out_max, "PS2CHK1\n%s\n%08X\n", corpo, (unsigned int)crc);
    if (total <= 0 || total >= out_max) return -1;
    s_chk_ultimo_quadro = quadro_atual;
    return total;
}

int Save_CheckpointLer(const char *buf, int n, SaveCheckpoint *out)
{
    if (!buf || n < 18 || !out) return 0;
    if (memcmp(buf, "PS2CHK1\n", 8) != 0) return 0;
    const char *p1 = buf + 8;
    const char *nl1 = (const char *)memchr(p1, '\n', (size_t)(n - 8));
    if (!nl1) return 0;
    int lcorpo = (int)(nl1 - p1);
    if (lcorpo <= 0 || lcorpo >= 192) return 0;
    const char *p2 = nl1 + 1;
    int resta = n - (int)(p2 - buf);
    if (resta < 8) return 0;

    unsigned int crc_lido = 0u;
    if (sscanf(p2, "%08X", &crc_lido) != 1) return 0;
    uint32_t crc_calc = s_fnv1a(p1, lcorpo);
    if (crc_calc != (uint32_t)crc_lido) return 0;

    char corpo[192];
    memcpy(corpo, p1, (size_t)lcorpo);
    corpo[lcorpo] = 0;
    memset(out, 0, sizeof *out);
    unsigned int fl = 0u;
    if (sscanf(corpo, "%31s %f %f %f %f %u %d",
               out->sala, &out->x, &out->y, &out->z, &out->yaw, &fl, &out->quadro) != 7)
        return 0;
    out->flags = (uint32_t)fl;
    return 1;
}

int Save_TesteCheckpoint(char *msg, int max)
{
    char buf[256];
    SaveCheckpoint cp;
    Save_CheckpointConfig(120);
    Save_CheckpointReset();

    int n1 = Save_CheckpointGravar("galpao_norte", 3.5f, 0.0f, -4.25f, 1.57f, 0xA5u, 200, 0, buf, sizeof buf);
    int n_bloqueado = Save_CheckpointGravar("galpao_norte", 4.0f, 0.0f, -4.0f, 0.0f, 1u, 250, 0, buf, sizeof buf);
    int ler_ok = n1 > 0 && Save_CheckpointLer(buf, n1, &cp)
                 && strcmp(cp.sala, "galpao_norte") == 0
                 && cp.x > 3.49f && cp.x < 3.51f
                 && cp.z < -4.24f && cp.z > -4.26f
                 && cp.flags == 0xA5u && cp.quadro == 200;
    /* Corrompe 1 byte -> checksum deve rejeitar */
    char buf_ruim[256];
    memcpy(buf_ruim, buf, (size_t)n1);
    buf_ruim[10] ^= 0x01;
    int rejeita = !Save_CheckpointLer(buf_ruim, n1, &cp);
    int n2 = Save_CheckpointGravar("patio", 1.0f, 0.0f, 2.0f, 0.0f, 3u, 330, 0, buf, sizeof buf);
    int ok = n1 > 0 && n_bloqueado == 0 && ler_ok && rejeita && n2 > 0;
    Save_CheckpointConfig(SAVE_CHECKPOINT_COOLDOWN_PADRAO);
    Save_CheckpointReset();
    if (msg)
        snprintf(msg, (size_t)max, "grava=%d cooldown_blk=%d roundtrip=%d crc_rejeita=%d apos_cd=%d",
                 n1 > 0, n_bloqueado == 0, ler_ok, rejeita, n2 > 0);
    return ok;
}
