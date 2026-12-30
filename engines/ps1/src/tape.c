/*
 * FITA: gravar e repetir uma partida (ver include/tape.h).
 *
 * P2 (30/10): a fita 2 ("PS1FITA2") guarda o controle em trechos: o mesmo controle e os mesmos VSyncs por N quadros
 * viram um registro só (o count, nos bytes que a fita 1 deixava em zero: o leitor é um só para as duas). A gravação
 * escreve na pasta do PC pelo PCDrv aos pedaços de TAPE_RUN_BUF trechos (sem limite de quadros); a repetição lê do PC
 * aos pedaços quando o PCDrv está ligado (a partida inteira) ou do CD inteira (até TAPE_MAX_FRAMES trechos).
 */
#include <string.h>
#include <psxapi.h>
#include "tape.h"
#include "assets.h"
#include "hotreload.h"

#if defined(PS1_RECORD)
static TapeHeader s_h;
#endif
#if defined(PS1_RECORD) || defined(PS1_REPLAY)
static uint32_t s_pos;            /* próximo quadro */
#endif
#if defined(PS1_RECORD)
static TapeFrame s_runs[TAPE_RUN_BUF] __attribute__((aligned(4)));
static uint32_t s_nrun, s_runs_total;
static int s_fd = -1;
static bool s_recording_open = true;
#endif
#if defined(PS1_REPLAY)
/* o cabeçalho e os trechos: o FITA.BIN do CD inteiro, ou o pedaço lido do PC (6 KB, só no build de repetição) */
static struct {
    TapeHeader h;
    TapeFrame f[TAPE_MAX_FRAMES];
} s_tape __attribute__((aligned(4)));
#define s_h s_tape.h
#define s_buf s_tape.f
static uint32_t s_buf_n, s_buf_i, s_left;
static int s_pc_fd = -1;          /* >= 0: lendo do PC aos pedaços */
static PADTYPE s_out;             /* o controle entregue na repetição */
static const TapeFrame *s_run;    /* o trecho em uso */
#endif

#if defined(PS1_RECORD) || defined(PS1_REPLAY) || defined(PS1_DEMO)
/* quantos quadros o trecho vale (a fita 1 tem 0 aqui: 1 quadro) */
static uint32_t run_count(const TapeFrame *t) {
    uint32_t c = (uint32_t)t->spare[1] | ((uint32_t)t->spare[2] << 8);
    return c ? c : 1u;
}

#endif
#if defined(PS1_REPLAY) || defined(PS1_DEMO)
static bool magic_ok(const TapeHeader *h) {
    return memcmp(h->magic, TAPE_MAGIC, 8) == 0 || memcmp(h->magic, TAPE_MAGIC2, 8) == 0;
}
#endif

int Tape_Mode(void) {
#if defined(PS1_RECORD)
    return 1;
#elif defined(PS1_REPLAY)
    return 2;
#else
    return 0;
#endif
}

uint32_t Tape_Hash(const uint32_t *values, uint32_t count) {
    uint32_t h = 2166136261u;
    for (uint32_t i = 0; i < count; i++) {
        for (int b = 0; b < 4; b++) {
            h ^= (values[i] >> (8 * b)) & 0xFFu;
            h *= 16777619u;
        }
    }
    return h;
}

#if defined(PS1_REPLAY)
/* o próximo pedaço da fita no PC (até TAPE_RUN_BUF trechos) */
static bool refill_pc(void) {
    if (s_pc_fd < 0) return false;
    int n = PCread(s_pc_fd, s_buf, (int)(TAPE_RUN_BUF * sizeof(TapeFrame)));
    s_buf_n = n > 0 ? (uint32_t)n / (uint32_t)sizeof(TapeFrame) : 0u;
    s_buf_i = 0;
    return s_buf_n > 0;
}
#endif

uint32_t Tape_Init(void) {
#if defined(PS1_REPLAY)
    memset(&s_h, 0, sizeof(s_h));
    /* com o PCDrv (o build de repetição ao vivo): a fita do PC, aos pedaços: a partida inteira */
    if (HotReload_Active()) {
        int fd = PCopen("FITA.BIN", 0);
        if (fd >= 0) {
            if (PCread(fd, &s_h, (int)sizeof(s_h)) == (int)sizeof(s_h) && magic_ok(&s_h)) {
                s_pc_fd = fd;
                refill_pc();
                return s_h.frames;
            }
            PCclose(fd);
            memset(&s_h, 0, sizeof(s_h));
        }
    }
    /* sem ele: o FITA.BIN do CD inteiro (até TAPE_MAX_FRAMES trechos) */
    int n = Assets_ReadCdFile("\\FITA.BIN;1", &s_tape, (uint32_t)sizeof(s_tape));
    if (n < (int)sizeof(TapeHeader) || !magic_ok(&s_h)) {
        s_h.frames = 0;
        return 0;
    }
    s_buf_n = (uint32_t)(n - (int)sizeof(TapeHeader)) / (uint32_t)sizeof(TapeFrame);
    s_buf_i = 0;
    return s_h.frames;
#elif defined(PS1_RECORD)
    memset(&s_h, 0, sizeof(s_h));
    memcpy(s_h.magic, TAPE_MAGIC2, 8);
    /* o arquivo do PC fica aberto: os trechos vão aos pedaços; o cabeçalho é reescrito no fim (Tape_Stop) */
    if (HotReload_Active()) {
        s_fd = PCcreat("FITA.BIN");
        if (s_fd >= 0) PCwrite(s_fd, &s_h, (int)sizeof(s_h));
    }
    return 0;
#else
    return 0;
#endif
}

#if defined(PS1_RECORD)
static void flush_runs(void) {
    if (s_fd >= 0 && s_nrun) PCwrite(s_fd, s_runs, (int)(s_nrun * sizeof(TapeFrame)));
    s_runs_total += s_nrun;
    s_nrun = 0;
}
#endif

const PADTYPE *Tape_Pad(const PADTYPE *effective, uint32_t *vblanks) {
#if defined(PS1_RECORD)
    if (s_recording_open) {
        uint8_t vb = (uint8_t)(*vblanks > 255u ? 255u : *vblanks);
        TapeFrame *u = s_nrun ? &s_runs[s_nrun - 1u] : NULL;
        uint32_t c = u ? run_count(u) : 0u;
        if (u && c < 65535u && u->vblanks == vb && memcmp(u->pad, effective, 8) == 0) {
            c++;
            u->spare[1] = (uint8_t)(c & 0xFFu);
            u->spare[2] = (uint8_t)(c >> 8);
        } else {
            if (s_nrun == TAPE_RUN_BUF) flush_runs(); /* os trechos do pedaço estão fechados: vão para o PC */
            TapeFrame *t = &s_runs[s_nrun++];
            memset(t, 0, sizeof(*t));
            memcpy(t->pad, effective, 8);
            t->vblanks = vb;
        }
        s_pos++;
    }
    return effective;
#elif defined(PS1_REPLAY)
    if (s_pos < s_h.frames) {
        if (!s_left) {
            if (s_buf_i >= s_buf_n && !refill_pc()) {
                s_h.frames = s_pos; /* a fita acabou antes do que dizia o cabeçalho */
                goto solto;
            }
            s_run = &s_buf[s_buf_i++];
            s_left = run_count(s_run);
        }
        s_left--;
        s_pos++;
        memcpy(&s_out, s_run->pad, 8);
        *vblanks = s_run->vblanks ? s_run->vblanks : 1u;
        return &s_out;
    }
solto:
    /* acabou a fita: controle solto */
    memset(&s_out, 0, sizeof(s_out));
    s_out.btn = 0xFFFF;
    s_pos++;
    (void)effective;
    return &s_out;
#else
    (void)vblanks;
    return effective;
#endif
}

uint32_t Tape_Frame(void) {
#if defined(PS1_RECORD) || defined(PS1_REPLAY)
    return s_pos;
#else
    return 0;
#endif
}

int Tape_Stop(uint32_t state_hash) {
#if defined(PS1_RECORD)
    if (!s_recording_open) return -1;
    s_recording_open = false;
    if (s_fd < 0) return -1;
    flush_runs();
    s_h.frames = s_pos;
    s_h.end_frame = s_pos;
    s_h.end_hash = state_hash;
    s_h.spare = s_runs_total; /* quantos trechos */
    PClseek(s_fd, 0, 0);
    PCwrite(s_fd, &s_h, (int)sizeof(s_h));
    PCclose(s_fd);
    s_fd = -1;
    return (int)(sizeof(TapeHeader) + s_runs_total * sizeof(TapeFrame));
#else
    (void)state_hash;
    return -1;
#endif
}

uint32_t Tape_EndFrame(void) {
#if defined(PS1_REPLAY)
    return s_h.end_frame;
#else
    return 0;
#endif
}

uint32_t Tape_EndHash(void) {
#if defined(PS1_REPLAY)
    return s_h.end_hash;
#else
    return 0;
#endif
}

uint32_t Tape_Frames(void) {
#if defined(PS1_RECORD) || defined(PS1_REPLAY)
    return s_h.frames;
#else
    return 0;
#endif
}

uint32_t Tape_FromPc(void) {
#if defined(PS1_REPLAY)
    return s_pc_fd >= 0 ? 1u : 0u;
#else
    return 0;
#endif
}

/* O modo demonstração (item 58, 4b): o DEMO.BIN do disco, tocado como a repetição. Só com a fita no disco (o Makefile
 * liga PS1_DEMO quando há cd/DEMO.BIN): sem ela, o buffer de 43 KB não existe e o jogo segue sem demonstração. P2: a
 * fita 2 (em trechos) vira quadros na carga: os trechos lidos no fim do buffer e abertos do começo para a frente (a
 * escrita nunca passa a leitura: cada trecho vale pelo menos um quadro e o total cabe). */
#ifdef PS1_DEMO
static struct {
    TapeHeader h;
    TapeFrame f[DEMO_MAX_FRAMES];
} s_demo __attribute__((aligned(4)));
static uint32_t s_demo_pos;
static PADTYPE s_demo_out;

uint32_t Demo_Load(void) {
    int n = Assets_ReadCdFile("\\DEMO.BIN;1", &s_demo, (uint32_t)sizeof(s_demo));
    if (n < (int)sizeof(TapeHeader) || !magic_ok(&s_demo.h) || s_demo.h.frames > DEMO_MAX_FRAMES) {
        s_demo.h.frames = 0;
        return 0;
    }
    uint32_t trechos = (uint32_t)(n - (int)sizeof(TapeHeader)) / (uint32_t)sizeof(TapeFrame);
    if (memcmp(s_demo.h.magic, TAPE_MAGIC2, 8) == 0) {
        uint32_t ini = DEMO_MAX_FRAMES - trechos, total = 0;
        memmove(&s_demo.f[ini], &s_demo.f[0], trechos * sizeof(TapeFrame));
        for (uint32_t k = 0; k < trechos; k++) {
            TapeFrame t = s_demo.f[ini + k];
            uint32_t c = run_count(&t);
            if (total + c > DEMO_MAX_FRAMES) {
                s_demo.h.frames = 0;
                return 0;
            }
            t.spare[1] = t.spare[2] = 0;
            for (uint32_t j = 0; j < c; j++) s_demo.f[total++] = t;
        }
        if (total != s_demo.h.frames) {
            s_demo.h.frames = 0;
            return 0;
        }
    } else if (trechos < s_demo.h.frames) {
        s_demo.h.frames = 0;
        return 0;
    }
    return s_demo.h.frames;
}

void Demo_Begin(void) { s_demo_pos = 0; }

const PADTYPE *Demo_Pad(uint32_t *vblanks) {
    if (s_demo_pos >= s_demo.h.frames) return NULL;
    const TapeFrame *t = &s_demo.f[s_demo_pos++];
    memcpy(&s_demo_out, t->pad, 8);
    *vblanks = t->vblanks ? t->vblanks : 1u;
    return &s_demo_out;
}

uint32_t Demo_Frame(void) { return s_demo_pos; }
uint32_t Demo_EndFrame(void) { return s_demo.h.end_frame; }
uint32_t Demo_EndHash(void) { return s_demo.h.end_hash; }
#else
uint32_t Demo_Load(void) { return 0; }
void Demo_Begin(void) {}
const PADTYPE *Demo_Pad(uint32_t *vblanks) {
    (void)vblanks;
    return NULL;
}
uint32_t Demo_Frame(void) { return 0; }
uint32_t Demo_EndFrame(void) { return 0; }
uint32_t Demo_EndHash(void) { return 0; }
#endif
