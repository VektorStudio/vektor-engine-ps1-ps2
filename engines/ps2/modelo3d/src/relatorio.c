#include "relatorio.h"

#include <stdio.h>
#include <string.h>
#include <fcntl.h>
#include <unistd.h>
#include <sys/stat.h>
#include <libpad.h>
#include "doutor.h"

#define TICKS_MS 294912u            /* o relógio do EE: 294,912 MHz */
#define LENTO (20u * TICKS_MS)      /* acima de 20 ms: um quadro lento */
#define MUITO_LENTO (40u * TICKS_MS) /* acima de 40 ms: a foto do quadro lento */
#define A_CADA 1800                 /* 30 s a 60 quadros: o resumo e o registro gravado */

static RelAcoes s_a;
static char s_dir[200];
static int s_ok, s_fotos, s_foto_em = -1, s_lento_fotografado;
static int s_gravados;
static u32 s_ant, s_botoes_antes;
static RelSala s_sala;

/* Soma um quadro de dt ticks na sala; 1 = foi lento (acima de 20 ms). */
static int Rel_Somar(RelSala *s, u32 dt)
{
    s->quadros++;
    s->soma += dt;
    if (dt > s->pior) s->pior = dt;
    if (dt > LENTO) {
        s->lentos++;
        return 1;
    }
    return 0;
}

/* O FPS médio em décimos (600 = 60,0) e o pior quadro em décimos de ms. */
static void Rel_Medidas(const RelSala *s, int *fps10, int *pior_ms10)
{
    /* fps = quadros / segundos = quadros * TICKS_MS * 1000 / soma; em décimos, sem estourar 32 bits */
    *fps10 = s->soma ? (int)((u64)s->quadros * TICKS_MS * 10000u / s->soma) : 0;
    *pior_ms10 = (int)(s->pior / (TICKS_MS / 10u));
}

static void Arquivo(char *out, int max, const char *nome) { snprintf(out, (size_t)max, "%s/%s", s_dir, nome); }

/* Grava o REGISTRO.TXT agora (se mudou). */
static void Rel_Gravar(void)
{
    if (!s_ok) return;
    int n = 0;
    const char *t = s_a.registro(&n);
    char arq[240];
    Arquivo(arq, sizeof arq, "REGISTRO.TXT");
    int fd = open(arq, O_WRONLY | O_CREAT | O_TRUNC);
    if (fd < 0) return;
    write(fd, t, (size_t)n);
    close(fd);
    s_gravados++;
}

int Rel_Iniciar(const RelAcoes *a, const char *raiz)
{
    s_a = *a;
    /* a raiz é a pasta do ELF ("mass:/APPS/X/", "host:"); no disco (cdrom0:) não se grava */
    if (!raiz || !*raiz || strncmp(raiz, "cdrom", 5) == 0) {
        s_a.log("RELAT:SEM o relatorio: o jogo veio do disco (%s); pela aba Apps do OPL ele grava no pendrive", raiz ? raiz : "?");
        return 0;
    }
    snprintf(s_dir, sizeof s_dir, "%sRELATORIO", raiz);
    mkdir(s_dir, 0777); /* (se já existe, falha calado) */
    s_ok = 1;
    Rel_Gravar();
    s_ok = s_gravados > 0;
    s_a.log(s_ok ? "RELAT:PASTA %s (o registro, o FPS por sala e as fotos; L1+R1+L2+R2 tira uma foto)"
                 : "RELAT:SEM o relatorio: %s nao aceitou o arquivo", s_dir);
    if (s_ok) Rel_Gravar();
    return s_ok;
}

void Rel_Marco(const char *nome)
{
    if (!s_ok) return;
    s_a.log("RELAT:MARCO %s (heap %u KB)", nome, (unsigned)(Doutor_HeapUsado() / 1024u));
    Rel_Gravar();
}

static void ResumoSala(int quadro, const char *porque)
{
    if (s_sala.quadros == 0) return;
    int fps10, pior10;
    Rel_Medidas(&s_sala, &fps10, &pior10);
    s_a.log("RELAT:FPS sala %s (%s, quadro %d): %d quadros, media %d.%d fps, pior quadro %d.%d ms, %d lentos (acima de 20 ms); heap %u KB",
            s_sala.sala[0] ? s_sala.sala : "-", porque, quadro, s_sala.quadros, fps10 / 10, fps10 % 10, pior10 / 10, pior10 % 10, s_sala.lentos,
            (unsigned)(Doutor_HeapUsado() / 1024u));
}

static void Foto(void *frame, const char *porque, int quadro)
{
    if (s_fotos >= REL_FOTOS_MAX) return;
    char nome[24], arq[240];
    snprintf(nome, sizeof nome, "FOTO_%03d.PPM", ++s_fotos);
    Arquivo(arq, sizeof arq, nome);
    s_a.foto(frame, arq);
    s_a.log("RELAT:FOTO %s na sala %s, quadro %d (%s)", nome, s_sala.sala[0] ? s_sala.sala : "-", quadro, porque);
    s_ant = 0; /* (o tempo da gravação não conta como quadro lento) */
}

void Rel_Quadro(u32 agora, const char *sala, int quadro, u32 botoes, void *frame)
{
    if (!s_ok) return;
    if (!sala || !*sala) sala = "-";
    if (strncmp(sala, s_sala.sala, sizeof s_sala.sala) != 0) {
        ResumoSala(quadro, "saiu da sala");
        memset(&s_sala, 0, sizeof s_sala);
        snprintf(s_sala.sala, sizeof s_sala.sala, "%s", sala);
        s_a.log("RELAT:SALA %s no quadro %d", s_sala.sala, quadro);
        s_foto_em = quadro + 120;
        s_lento_fotografado = 0;
        Rel_Gravar();
        s_ant = 0;
    }
    if (s_ant) {
        u32 dt = agora - s_ant;
        Rel_Somar(&s_sala, dt);
        if (dt > MUITO_LENTO && !s_lento_fotografado && quadro > s_foto_em) {
            s_lento_fotografado = 1;
            int ms10 = (int)(dt / (TICKS_MS / 10u));
            char p[48];
            snprintf(p, sizeof p, "quadro lento de %d.%d ms", ms10 / 10, ms10 % 10);
            Foto(frame, p, quadro);
        }
    }
    s_ant = agora;
    if (quadro > 0 && quadro % 30 == 0) { /* 22/11: onde o quadro gasta no console (us): o EE monta, o DMA, a VU1 e o GS desenham */
        int ee, dma, vu, gs;
        Doutor_Tempos(&ee, &dma, &vu, &gs);
        s_a.log("RELAT:TEMPOS q=%d sala=%s ee=%d dma=%d vu1=%d gs=%d", quadro, s_sala.sala, ee, dma, vu, gs);
    }
    if (quadro == 2 || quadro == 10 || quadro == 60 || quadro == 300) { /* 22/11: o jogo vivo nos primeiros quadros (o console parou cedo) */
        s_a.log("RELAT:VIVO quadro %d na sala %s", quadro, s_sala.sala);
        Rel_Gravar();
    }
    if (quadro == s_foto_em) Foto(frame, "2 s depois de entrar", quadro);
    const u32 combo = PAD_L1 | PAD_R1 | PAD_L2 | PAD_R2;
    if ((botoes & combo) == combo && (s_botoes_antes & combo) != combo) Foto(frame, "pedida pelo jogador (L1+R1+L2+R2)", quadro);
    s_botoes_antes = botoes;
    if (quadro > 0 && quadro % A_CADA == 0) {
        ResumoSala(quadro, "a cada 30 s");
        Rel_Gravar();
    }
}

int Rel_Teste(char *msg, int max)
{
    RelSala s;
    memset(&s, 0, sizeof s);
    const u32 q60 = TICKS_MS * 1000u / 60u; /* 16,7 ms */
    int lentos = 0;
    for (int i = 0; i < 60; i++) lentos += Rel_Somar(&s, q60);
    lentos += Rel_Somar(&s, 50u * TICKS_MS);
    lentos += Rel_Somar(&s, 50u * TICKS_MS);
    int fps10, pior10;
    Rel_Medidas(&s, &fps10, &pior10);
    /* 62 quadros em 1 s + 100 ms = 1,1 s: 56,4 fps; o pior 50,0 ms; 2 lentos */
    int ok = s.quadros == 62 && lentos == 2 && s.lentos == 2 && pior10 == 500 && fps10 >= 562 && fps10 <= 566;
    /* 30 s a 60 fps: a soma passa de 2^32 ticks (8,8 bilhões) e o FPS tem de continuar 60,0 */
    RelSala l;
    memset(&l, 0, sizeof l);
    for (int i = 0; i < 1800; i++) Rel_Somar(&l, q60);
    int fps_longo, pior_longo;
    Rel_Medidas(&l, &fps_longo, &pior_longo);
    ok = ok && fps_longo == 600 && l.lentos == 0;
    snprintf(msg, (size_t)max, "62 quadros (60 de 16,7 ms e 2 de 50 ms): %d.%d fps, pior %d.%d ms, %d lentos (esperado ~56,4 fps, 50,0 ms, 2); 30 s a 60 fps: %d.%d fps",
             fps10 / 10, fps10 % 10, pior10 / 10, pior10 % 10, s.lentos, fps_longo / 10, fps_longo % 10);
    return ok;
}
