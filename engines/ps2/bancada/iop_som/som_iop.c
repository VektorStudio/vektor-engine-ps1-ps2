/* som_iop.irx: o teste da memória de som (SPU2) da bancada de diagnóstico do PS2 (BC17).
 *
 * Usa o libsd.irx do ps2sdk (carregado antes pela bancada): sceSdVoiceTrans no canal de DMA 0 escreve 64 KB de cada vez
 * na memória do SPU2 e lê de volta; sceSdVoiceTransStatus(0, 0) é consultado com prazo (no libsd, o 0 não espera: devolve
 * 0 enquanto a transferência corre e na consulta que vê o fim; a seguinte devolve 1). Duas passadas: um valor que
 * depende do endereço (acha bit preso e endereço trocado) e o inverso (bit que não troca). Só a faixa SOM_IOP_INI a
 * SOM_IOP_FIM (som_iop.h). Nenhum som toca aqui; o que estava na faixa (o tom do audsrv de uma sessão anterior) é perdido,
 * e a bancada recarrega o tom depois de cada teste (sondas_geral.c, SomCarregarTom).
 * Código próprio sobre o ps2sdk (AFL-2.0). */
#include "irx_imports.h"
#include "som_iop.h"

#define MODNAME "bancada_som"
IRX_ID(MODNAME, 1, 0);

static SifRpcDataQueue_t s_fila;
static SifRpcServerData_t s_servidor;
static unsigned int s_rpc[16] __attribute__((aligned(64)));
static unsigned int *s_buf; /* SOM_IOP_BLOCO bytes */
/* BM3 (28/11): a DMA que estourou o prazo pode seguir escrevendo no s_buf; parado o canal (SD_VOICE_TRANS_STOP do
 * libsd-common.h; a fonte do libsd não está no ps2dev instalado para confirmar que ele para), o buffer não volta a ser usado */
static int s_dma_presa;
static int s_sd_ok;

static unsigned long long Relogio(void)
{
    iop_sys_clock_t c;
    GetSystemTime(&c);
    return ((unsigned long long)c.hi << 32) | c.lo;
}

static unsigned int Us(unsigned long long ciclos)
{
    iop_sys_clock_t c;
    u32 s = 0, us = 0;
    c.lo = (u32)ciclos;
    c.hi = (u32)(ciclos >> 32);
    SysClock2USec(&c, &s, &us);
    if (s >= 4294u) return 0xFFFFFFFFu;
    return s * 1000000u + us;
}

static unsigned long long Ciclos(unsigned int us)
{
    iop_sys_clock_t c;
    USec2SysClock(us, &c);
    return ((unsigned long long)c.hi << 32) | c.lo;
}

static unsigned int Valor(unsigned int endereco, unsigned int inv) { return (endereco ^ 0xA5C35A3Cu) ^ inv; }

/* uma transferência de n bytes entre o buffer e a memória do SPU2, com prazo; 1 = terminou */
static int Transferir(int ler, unsigned int spu, unsigned int n)
{
    if (sceSdVoiceTrans(0, (u16)((ler ? SD_TRANS_READ : SD_TRANS_WRITE) | SD_TRANS_MODE_DMA), (u8 *)s_buf, (u32 *)spu, n) < 0) return 0;
    unsigned long long t0 = Relogio(), prazo = Ciclos(SOM_IOP_PRAZO_US);
    while (sceSdVoiceTransStatus(0, 0) == 0) {
        if (Relogio() - t0 > prazo) {
            sceSdVoiceTrans(0, SD_VOICE_TRANS_STOP, NULL, NULL, 0);
            s_dma_presa = 1;
            return 0;
        }
        DelayThread(50);
    }
    return 1;
}

static void TestarRam(SomIopResposta *r)
{
    if (!s_buf || !s_sd_ok) return;
    if (s_dma_presa) { /* BM3: o buffer de uma DMA que não parou no prazo não é reaproveitado */
        r->ok = -2;
        return;
    }
    unsigned long long t0 = Relogio();
    r->primeiro = 0xFFFFFFFFu;
    for (int passada = 0; passada < 2; passada++) {
        unsigned int inv = passada ? 0xFFFFFFFFu : 0u;
        for (unsigned int spu = SOM_IOP_INI; spu < SOM_IOP_FIM; spu += SOM_IOP_BLOCO) {
            unsigned int n = SOM_IOP_FIM - spu < SOM_IOP_BLOCO ? SOM_IOP_FIM - spu : SOM_IOP_BLOCO;
            for (unsigned int i = 0; i < n / 4u; i++) s_buf[i] = Valor(spu + i * 4u, inv);
            if (!Transferir(0, spu, n)) {
                r->ok = -2;
                return;
            }
            for (unsigned int i = 0; i < n / 4u; i++) s_buf[i] = ~Valor(spu + i * 4u, inv); /* o que não for lido fica errado */
            if (!Transferir(1, spu, n)) {
                r->ok = -2;
                return;
            }
            for (unsigned int i = 0; i < n / 4u; i++) {
                if (s_buf[i] != Valor(spu + i * 4u, inv)) {
                    if (r->primeiro == 0xFFFFFFFFu) r->primeiro = spu + i * 4u;
                    r->erros++;
                }
            }
        }
    }
    r->kb = (SOM_IOP_FIM - SOM_IOP_INI) / 1024u;
    r->us = Us(Relogio() - t0);
    r->ok = 1;
}

static void *Servir(int funcao, void *dados, int tamanho)
{
    (void)funcao;
    SomIopResposta r;
    memset(&r, 0, sizeof r);
    r.versao = SOM_IOP_VERSAO;
    if (tamanho < (int)sizeof(SomIopPedido)) { /* BM3: o pacote menor que o pedido não é lido (a resposta sai com ok 0) */
        memcpy(dados, &r, sizeof r);
        return dados;
    }
    SomIopPedido ped = *(const SomIopPedido *)dados;
    if (ped.funcao == SOM_IOP_PING) r.ok = s_buf != NULL && s_sd_ok;
    else if (ped.funcao == SOM_IOP_RAM) TestarRam(&r);
    memcpy(dados, &r, sizeof r);
    return dados;
}

static void Servidor(void *arg)
{
    (void)arg;
    sceSifInitRpc(0);
    sceSifSetRpcQueue(&s_fila, GetThreadId());
    sceSifRegisterRpc(&s_servidor, SOM_IOP_RPC, Servir, s_rpc, NULL, NULL, &s_fila);
    sceSifRpcLoop(&s_fila);
}

int _start(int argc, char *argv[])
{
    (void)argc;
    (void)argv;
    iop_thread_t t;
    s_sd_ok = sceSdInit(0) >= 0; /* BM3: sem o libsd ligado, o PING diz não (antes o retorno era ignorado) */
    s_buf = AllocSysMemory(ALLOC_FIRST, (int)SOM_IOP_BLOCO, NULL);
    t.attr = TH_C;
    t.option = 0;
    t.thread = Servidor;
    t.stacksize = 0x1000;
    t.priority = 0x40;
    int id = CreateThread(&t);
    if (id <= 0) return MODULE_NO_RESIDENT_END;
    if (StartThread(id, NULL) < 0) { /* BM3: a thread que não começou não serve o RPC (o PING do EE espera com prazo) */
        DeleteThread(id);
        return MODULE_NO_RESIDENT_END;
    }
    return MODULE_RESIDENT_END;
}
