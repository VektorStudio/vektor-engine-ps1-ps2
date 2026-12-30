/* O protocolo entre a bancada (no EE) e o módulo leitor_iop.irx (no IOP), BC6.
 * O EE pede uma leitura ou uma busca por SIF RPC; o IOP chama o cdvdman direto e mede o tempo com o relógio do próprio IOP
 * (GetSystemTime e SysClock2USec do thbase), sem a ida e volta pelo SIF no meio da medida. Os dados lidos não voltam ao
 * EE: o IOP devolve só o tempo, o erro e a assinatura (o mesmo FNV-1a de 32 bits da bancada), que o EE compara com a 1ª
 * passada. Este arquivo é incluído pelos dois lados: só tipos de tamanho fixo. */
#ifndef BANCADA_LEITOR_IOP_H
#define BANCADA_LEITOR_IOP_H

/* o número do servidor de RPC: "BANC" em ASCII */
#define LEITOR_IOP_RPC 0x42414E43
#define LEITOR_IOP_VERSAO 2

#define LEITOR_IOP_PING 0  /* responde a versão */
#define LEITOR_IOP_LER 1   /* lê setores (até LEITOR_IOP_MAX) */
#define LEITOR_IOP_BUSCAR 2
#define LEITOR_IOP_RAM 3 /* BC18: a RAM livre do IOP testada (a resposta: kb, livre_kb, erro = palavras erradas, primeiro) */
#define LEITOR_IOP_CAMADAS 4 /* BC23: sceCdReadDvdDualInfo (a resposta: ok = o retorno, kb = 1 se o DVD tem 2 camadas, base = o 1º setor da camada 1) */

/* BC18: o teste deixa esta folga livre para os outros módulos do IOP (o leitor, o cartão, o USB e o controle continuam
 * podendo pedir memória enquanto ele roda) */
#define LEITOR_IOP_RAM_FOLGA (256u * 1024u)

#define LEITOR_IOP_MAX 64 /* setores por pedido: o buffer do IOP tem 128 KB */

/* os prazos: os mesmos do EE (20 s por comando; depois do sceCdBreak, mais 2 s para o leitor parar) */
#define LEITOR_IOP_PRAZO_US 20000000u
#define LEITOR_IOP_PARAR_US 2000000u

typedef struct {
    unsigned int funcao, lba, setores, trycount;
} LeitorIopPedido;

typedef struct {
    int ok;                 /* 1 = o comando terminou sem erro; 0 = falhou; -2 = o prazo estourou */
    int erro;               /* o sceCdGetError no IOP */
    unsigned int us;        /* o tempo medido no IOP, do pedido ao fim do comando */
    unsigned int assinatura;
    unsigned int consultas; /* quantas vezes o sceCdSync(1) foi consultado (a resolução: uma espera de LEITOR_IOP_PASSO_US) */
    unsigned int versao;
    unsigned int kb, livre_kb; /* BC18: a RAM testada e a livre do IOP no começo (KB) */
    unsigned int primeiro;     /* BC18: o deslocamento (bytes) da primeira palavra errada no bloco testado */
    unsigned int base;         /* BC18: o endereço físico do bloco testado no IOP */
} LeitorIopResposta;

/* a espera entre duas consultas do fim do comando, em us: o DelayThread devolve o IOP às outras threads (o cdvdman
 * termina o comando na interrupção dele); a medida fica com esse passo de resolução */
#define LEITOR_IOP_PASSO_US 20u

#endif
