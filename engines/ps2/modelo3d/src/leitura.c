/* o fileXio direto, só aqui (o ps2sdk pede o aviso: o resto do jogo lê pelo POSIX do newlib, o disco.c) */
#define NEWLIB_PORT_AWARE
#include "leitura.h"
#include "disco.h"

#include <stdio.h>
#include <kernel.h>
#include <sifrpc.h>
#include <loadfile.h>
#include <timer.h>
#include <io_common.h>
#include <fileXio_rpc.h>

extern unsigned char iomanX_irx[];
extern unsigned int size_iomanX_irx;
extern unsigned char fileXio_irx[];
extern unsigned int size_fileXio_irx;

static int s_pronto, s_fd = -1, s_pedido;

int Leitura_Iniciar(void)
{
    if (s_pronto) return s_pronto > 0;
    int r = 0;
    s_pronto = -1;
    if (SifExecModuleBuffer(iomanX_irx, size_iomanX_irx, 0, NULL, &r) < 0 || r < 0) return 0;
    if (SifExecModuleBuffer(fileXio_irx, size_fileXio_irx, 0, NULL, &r) < 0 || r < 0) return 0;
    if (fileXioInit() < 0) return 0;
    fileXioSetBlockMode(FXIO_WAIT);
    s_pronto = 1;
    return 1;
}

int Leitura_Comecar(const char *caminho, int inicio, void *dados, int n)
{
    char c[200];
    if (s_pronto <= 0 || s_fd >= 0 || n <= 0 || !Disco_Caminho(c, sizeof c, caminho)) return 0;
    int fd = fileXioOpen(c, FIO_O_RDONLY);
    if (fd < 0) return 0;
    if (fileXioLseek(fd, inicio, FIO_SEEK_SET) != inicio) {
        fileXioClose(fd);
        return 0;
    }
    s_fd = fd;
    s_pedido = n;
    /* o modo sem esperar fica até a leitura acabar (o fileXioWaitAsync só consulta nele) e volta no Leitura_Passo */
    fileXioSetBlockMode(FXIO_NOWAIT);
    fileXioRead(fd, dados, n);
    return 1;
}

int Leitura_Passo(void)
{
    if (s_fd < 0) return LEITURA_PARADA;
    int lido = 0;
    if (fileXioWaitAsync(FXIO_NOWAIT, &lido) != FXIO_COMPLETE) return LEITURA_LENDO;
    fileXioSetBlockMode(FXIO_WAIT);
    fileXioClose(s_fd);
    s_fd = -1;
    return lido == s_pedido ? lido : (lido < 0 ? lido : DISCO_ERRO_LER);
}

int Leitura_Teste(const char *arquivo, unsigned char *buf, int tamanho, char *msg, int max)
{
    if (!Leitura_Iniciar()) {
        snprintf(msg, (size_t)max, "o iomanX ou o fileXio nao carregou");
        return 0;
    }
    for (int k = 0; k < tamanho; k++) buf[k] = 0;
    u32 t0 = cpu_ticks();
    if (!Leitura_Comecar(arquivo, 0, buf, tamanho)) {
        snprintf(msg, (size_t)max, "o fileXio nao abriu %s%s", Disco_Raiz(), arquivo);
        return 0;
    }
    u32 pedido = cpu_ticks() - t0, pior = 0;
    int r = LEITURA_LENDO, quadros = 0;
    /* o laço do jogo: 1 ms de trabalho e a consulta, até 2000 vezes */
    while (r == LEITURA_LENDO && quadros < 2000) {
        u32 w = cpu_ticks();
        while (cpu_ticks() - w < 294912u) {
        }
        u32 c = cpu_ticks();
        r = Leitura_Passo();
        c = cpu_ticks() - c;
        if (c > pior) pior = c;
        quadros++;
    }
    u32 total = cpu_ticks() - t0;
    int erros = 0;
    for (int k = 0; k < tamanho && r == tamanho; k++)
        if (buf[k] != (unsigned char)((k * 31 + 7) ^ (k >> 8))) erros++;
    snprintf(msg, (size_t)max, "%d bytes de %s%s sem esperar: o pedido voltou em %u us, %d consulta(s) com o laco seguindo (a pior %u us), "
             "pronto em %u ms; %d bytes errados",
             r, Disco_Raiz(), arquivo, (unsigned)(pedido / 295u), quadros, (unsigned)(pior / 295u), (unsigned)(total / 294912u), erros);
    return r == tamanho && erros == 0 && pior < 295u * 1000u;
}
