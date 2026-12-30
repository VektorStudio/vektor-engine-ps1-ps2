/*
 * Central PRDS (ES16/ES15): as medidas do hardware, feitas só quando o usuário pede (a Central parada não mexe em nada).
 *
 * Cada valor diz a classe (a Unidade 0 do PRDS): MEDIDO (lido ou cronometrado no aparelho), CALCULADO (conta sobre um
 * valor medido) ou INDISPONÍVEL (o aparelho não respondeu; no PCSX2 o Mechacon não tem o sensor de temperatura).
 * Cada medida também sai numa linha "PRDS:HW <nome> <valor> <classe>" para o PC (tools/prds/telemetria.py).
 */
#ifndef CENTRAL_MEDIDAS_H
#define CENTRAL_MEDIDAS_H

#include <tamtypes.h>

enum { CLASSE_NAO_MEDIDO, CLASSE_MEDIDO, CLASSE_CALCULADO, CLASSE_INDISPONIVEL };

typedef struct {
    /* a BIOS (rom0:ROMVER, os 14 primeiros caracteres) */
    char romver[16];
    int romver_classe;
    /* a RAM do EE (32 MB): onde o programa acaba, o maior bloco que o malloc ainda dá */
    u32 ram_fim_programa, ram_maior_bloco;
    int ram_classe;
    /* a VRAM do GS (4 MB): o que a Central reservou */
    u32 vram_usada;
    /* o EE: milhões de somas inteiras e de contas de float por segundo */
    float ee_mips, ee_mflops;
    int ee_classe;
    /* a VU0 (modo macro, COP2): o resultado conferido e milhões de somas de vetor por segundo */
    int vu0_ok;
    float vu0_mvec;
    int vu0_classe;
    /* a memória da VU0 e da VU1 (os bytes escritos e lidos de volta) e o DMA da VIF1 (o canal 1) para a VU1 */
    int vu0_mem_ok, vu1_mem_ok, vif1_ok;
    float vif1_mbs;
    int vu1_classe;
    /* o GIF (o DMA do canal 2 até o GS): uma imagem de 128 KB, em MB/s */
    float gif_mbs;
    int gif_classe;
    /* a temperatura do Mechacon (o comando 0x03/0xEF, só leitura), em graus; sem resposta: o retorno e o stat da última
     * tentativa (para a falha dizer o porquê) */
    float temperatura;
    int temperatura_classe;
    int temp_retorno, temp_stat, temp_tentativas;
    /* a versão do Mechacon (o comando 0x03/0x00, só leitura, como o PS2Temps): os bytes 1 e 2 da resposta */
    int mecha_ok, mecha_maior, mecha_menor;
    /* PRDS8: o maior bloco livre do IOP (2 MB de RAM) pelo SifAllocIopHeap, o tempo médio de uma chamada pelo SIF e o
     * registrador CSR do GS (a revisão e o id) */
    u32 iop_maior_bloco;
    float sif_rpc_us;
    int sif_chamadas, iop_classe;
    int gs_rev, gs_id;
} Medidas;

/* A medição em passos, um por quadro (a tela mostra o andamento; antes, a tela ficava parada em "Medindo..." até o fim,
 * no SCPH-90006, 20/11). Medidas_Passo(m, i, ...) faz o passo i (0 zera m) e devolve o nome do passo seguinte, ou NULL
 * quando acabou. MEDIDAS_PASSOS é o total. */
#define MEDIDAS_PASSOS 8
const char *Medidas_NomePasso(int i);
void Medidas_Passo(Medidas *m, int i, int vram_teste);

/* As linhas PRDS:HW de uma medida feita, uma por vez (i a partir de 0); 0 = acabou. */
int Medidas_Linha(const Medidas *m, int i, char *l, int max);

const char *Medidas_Classe(int c);

#endif
