#include "pose_ao_vivo.h"

#ifdef PS2_FPS
#include <fcntl.h>
#include <string.h>
#include <unistd.h>

/* o arquivo inteiro (o cabeçalho e até 128 ossos) e a pose: a de agora (misturada) e a última lida */
static unsigned char s_buf[POSEVIVO_CABECALHO + POSEVIVO_MAX_OSSOS * 48] __attribute__((aligned(16)));
static float s_alvo[POSEVIVO_MAX_OSSOS][12] __attribute__((aligned(16)));
static float s_agora[POSEVIVO_MAX_OSSOS][12] __attribute__((aligned(16)));
static int s_n;          /* os ossos da última pose lida (0 = nenhuma) */
static int s_tem_seq;    /* já leu uma sequência */
static unsigned s_seq;   /* a sequência da última pose lida */
static int s_achou;      /* a última procura abriu o arquivo */
static int s_quadro;     /* as voltas do laço (PoseAoVivo_Quadro) */
static int s_quando;     /* a volta em que chegou a última pose nova */
static int s_misturando; /* s_agora já tem uma pose (senão a 1ª vai direto) */

void PoseAoVivo_Zerar(void)
{
    s_n = s_tem_seq = s_achou = s_misturando = 0;
    s_seq = 0;
    s_quando = s_quadro;
}

int PoseAoVivo_Ossos(void) { return s_n; }

void PoseAoVivo_Passar(int quadros) { s_quadro += quadros; }

static int Int(const unsigned char *p) { return (int)((unsigned)p[0] | (unsigned)p[1] << 8 | (unsigned)p[2] << 16 | (unsigned)p[3] << 24); }

int PoseAoVivo_Ler(const char *arq)
{
    int fd = open(arq, O_RDONLY);
    if (fd < 0) return -1;
    int lidos = 0;
    while (lidos < (int)sizeof s_buf) {
        int r = read(fd, s_buf + lidos, sizeof s_buf - (unsigned)lidos);
        if (r <= 0) break;
        lidos += r;
    }
    close(fd);
    if (lidos < POSEVIVO_CABECALHO || memcmp(s_buf, "POSV", 4) != 0 || Int(s_buf + 4) != 1) return -2;
    int n = Int(s_buf + 12);
    if (n <= 0 || n > POSEVIVO_MAX_OSSOS || lidos != POSEVIVO_CABECALHO + n * 48) return -3;
    unsigned seq = (unsigned)Int(s_buf + 8);
    if (s_tem_seq && seq == s_seq && n == s_n) return 0;
    memcpy(s_alvo, s_buf + POSEVIVO_CABECALHO, (size_t)n * 48u);
    if (n != s_n) s_misturando = 0;
    s_n = n;
    s_seq = seq;
    s_tem_seq = 1;
    s_quando = s_quadro;
    return 1;
}

int PoseAoVivo_Quadro(void)
{
    s_quadro++;
    if (s_quadro % (s_achou ? POSEVIVO_A_CADA : POSEVIVO_PROCURA) != 0) return 0;
    int antes = s_achou, r = PoseAoVivo_Ler(POSEVIVO_ARQ);
    s_achou = r != -1;
    if (!s_achou) {
        /* o Studio apagou o arquivo (desligou o ao vivo): os clipes voltam na hora */
        s_n = s_tem_seq = s_misturando = 0;
        return 0;
    }
    return antes ? 1 : 2;
}

int PoseAoVivo_Aplicar(float (*ossos)[12], int n)
{
    if (s_n <= 0 || n != s_n || s_quadro - s_quando > POSEVIVO_VALIDADE) return 0;
    if (!s_misturando) {
        memcpy(s_agora, s_alvo, (size_t)n * 48u);
        s_misturando = 1;
    } else {
        /* metade do caminho por quadro: entre 2 poses (4 quadros), ~94% do caminho, sem os saltos de 15 por segundo */
        for (int o = 0; o < n; o++)
            for (int k = 0; k < 12; k++) s_agora[o][k] += (s_alvo[o][k] - s_agora[o][k]) * 0.5f;
    }
    memcpy(ossos, s_agora, (size_t)n * 48u);
    return 1;
}
#else
typedef int PoseAoVivoDesligada; /* a ISO final (FPS=nao): nada daqui entra */
#endif
