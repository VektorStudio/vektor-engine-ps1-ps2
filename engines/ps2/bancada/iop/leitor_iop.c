/* leitor_iop.irx: o leitor medido no IOP (BC6, a bancada de diagnóstico do PS2).
 *
 * Por que no IOP: no EE, o tempo de uma leitura inclui a ida do pedido pelo SIF até o cdvdfsv e as consultas do fim
 * pelo SIF de volta (a bancada mede essa ida e volta à parte: "SIF: 300 pedidos"). Aqui o pedido vai direto ao cdvdman
 * e o relógio é o do IOP (GetSystemTime, convertido pelo SysClock2USec do próprio thbase: nenhuma frequência escrita à
 * mão). Só lê: sceCdRead e sceCdSeek, com prazo (sceCdBreak no fim do prazo); nenhum comando cru ao Mechacon, nenhum
 * registrador. Os dados lidos ficam num buffer do IOP e só a assinatura (FNV-1a de 32 bits, a mesma do EE) volta.
 * Código próprio sobre o ps2sdk (AFL-2.0). */
#include "irx_imports.h"
#include "leitor_iop.h"

#define MODNAME "bancada_leitor"
IRX_ID(MODNAME, 1, 0);

static SifRpcDataQueue_t s_fila;
static SifRpcServerData_t s_servidor;
static unsigned int s_rpc[16] __attribute__((aligned(64)));
static unsigned char *s_buf; /* LEITOR_IOP_MAX setores de 2048 bytes */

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

static unsigned int Assinatura(const unsigned char *p, unsigned int n)
{
    unsigned int h = 2166136261u;
    for (unsigned int i = 0; i < n; i++) {
        h ^= p[i];
        h *= 16777619u;
    }
    return h;
}

/* espera o fim do comando com prazo: 1 = terminou; 0 = o prazo estourou (sceCdBreak e mais 2 s para o leitor parar) */
static int Esperar(unsigned long long inicio, unsigned long long *fim, unsigned int *consultas)
{
    unsigned long long prazo = Ciclos(LEITOR_IOP_PRAZO_US);
    *consultas = 0;
    for (;;) {
        (*consultas)++;
        if (!sceCdSync(1)) {
            *fim = Relogio();
            return 1;
        }
        if (Relogio() - inicio > prazo) break;
        DelayThread(LEITOR_IOP_PASSO_US);
    }
    sceCdBreak();
    unsigned long long b = Relogio(), parar = Ciclos(LEITOR_IOP_PARAR_US);
    while (sceCdSync(1) && Relogio() - b < parar) DelayThread(1000);
    *fim = Relogio();
    return 0;
}

/* BC18: a RAM livre do IOP. Reserva o maior bloco livre menos a folga (LEITOR_IOP_RAM_FOLGA), escreve em cada palavra um
 * valor que depende do endereço, confere, escreve o inverso, confere e devolve o bloco (o conteúdo não importa a
 * ninguém: a memória era livre). O valor pelo endereço acha bit preso e endereço trocado; o inverso acha bit que não
 * troca. O acesso é pelo segmento sem cache (kseg1 do MIPS: o endereço com 0xA0000000), para cada leitura ir à RAM */
static void TestarRam(LeitorIopResposta *r)
{
    r->livre_kb = (unsigned int)QueryTotalFreeMemSize() / 1024u;
    int maior = QueryMaxFreeMemSize();
    if (maior <= (int)(LEITOR_IOP_RAM_FOLGA + 64u * 1024u)) return; /* ok = 0: pouca memória livre */
    unsigned int tam = ((unsigned int)maior - LEITOR_IOP_RAM_FOLGA) & ~4095u;
    void *bloco = AllocSysMemory(ALLOC_FIRST, (int)tam, NULL);
    if (!bloco) return;
    volatile unsigned int *v = (volatile unsigned int *)((unsigned int)bloco | 0xA0000000u);
    unsigned int n = tam / 4u, erros = 0, primeiro = 0xFFFFFFFFu;
    unsigned long long t0 = Relogio();
    for (int passada = 0; passada < 2; passada++) {
        unsigned int inv = passada ? 0xFFFFFFFFu : 0u;
        for (unsigned int i = 0; i < n; i++) v[i] = ((i * 4u) ^ 0x5A5A5A5Au) ^ inv;
        for (unsigned int i = 0; i < n; i++) {
            if (v[i] != (((i * 4u) ^ 0x5A5A5A5Au) ^ inv)) {
                if (primeiro == 0xFFFFFFFFu) primeiro = i * 4u;
                erros++;
            }
        }
    }
    r->us = Us(Relogio() - t0);
    r->base = (unsigned int)bloco & 0x1FFFFFFFu;
    FreeSysMemory(bloco);
    r->kb = tam / 1024u;
    r->erro = (int)erros;
    r->primeiro = primeiro;
    r->ok = 1;
}

static void *Servir(int funcao, void *dados, int tamanho)
{
    (void)funcao;
    LeitorIopResposta r;
    memset(&r, 0, sizeof r);
    r.versao = LEITOR_IOP_VERSAO;
    if (tamanho < (int)sizeof(LeitorIopPedido)) { /* BM3: o pacote menor que o pedido não é lido (a resposta sai com ok 0) */
        memcpy(dados, &r, sizeof r);
        return dados;
    }
    LeitorIopPedido ped = *(const LeitorIopPedido *)dados;
    if (ped.funcao == LEITOR_IOP_PING) {
        r.ok = s_buf != NULL;
    } else if (ped.funcao == LEITOR_IOP_LER && s_buf && ped.setores >= 1u && ped.setores <= LEITOR_IOP_MAX) {
        sceCdRMode modo;
        modo.trycount = (u8)ped.trycount;
        modo.spindlctrl = SCECdSpinNom;
        modo.datapattern = SCECdSecS2048;
        modo.pad = 0;
        unsigned long long t0 = Relogio(), t1 = t0;
        int pediu = sceCdRead(ped.lba, ped.setores, s_buf, &modo);
        int no_prazo = pediu ? Esperar(t0, &t1, &r.consultas) : 1;
        r.erro = sceCdGetError();
        r.us = Us(t1 - t0);
        if (!no_prazo) r.ok = -2;
        else r.ok = pediu && !r.erro;
        if (r.ok == 1) r.assinatura = Assinatura(s_buf, ped.setores * 2048u);
    } else if (ped.funcao == LEITOR_IOP_RAM) {
        TestarRam(&r);
    } else if (ped.funcao == LEITOR_IOP_CAMADAS) {
        /* BC23: as camadas do DVD (o comando que o libcdvd do EE do ps2sdk não traz) */
        int dupla = 0;
        unsigned int l1 = 0;
        r.ok = sceCdReadDvdDualInfo(&dupla, &l1);
        r.kb = (unsigned int)dupla;
        r.base = l1;
    } else if (ped.funcao == LEITOR_IOP_BUSCAR) {
        unsigned long long t0 = Relogio(), t1 = t0;
        int pediu = sceCdSeek(ped.lba);
        int no_prazo = pediu ? Esperar(t0, &t1, &r.consultas) : 1;
        r.erro = sceCdGetError();
        r.us = Us(t1 - t0);
        if (!no_prazo) r.ok = -2;
        else r.ok = pediu && !r.erro;
    }
    memcpy(dados, &r, sizeof r);
    return dados;
}

static void Servidor(void *arg)
{
    (void)arg;
    sceSifInitRpc(0);
    sceSifSetRpcQueue(&s_fila, GetThreadId());
    sceSifRegisterRpc(&s_servidor, LEITOR_IOP_RPC, Servir, s_rpc, NULL, NULL, &s_fila);
    sceSifRpcLoop(&s_fila);
}

int _start(int argc, char *argv[])
{
    (void)argc;
    (void)argv;
    iop_thread_t t;
    s_buf = AllocSysMemory(ALLOC_FIRST, LEITOR_IOP_MAX * 2048, NULL); /* sem memória: o PING diz não, e o EE mede só no EE */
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
