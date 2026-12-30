/* O protocolo entre a bancada (no EE) e o módulo som_iop.irx (no IOP), BC17: o teste da memória de som (SPU2).
 * O IOP escreve um padrão na memória do SPU2 pelo DMA do libsd (sceSdVoiceTrans), lê de volta e confere; depois o
 * inverso. Só a faixa que o projeto já usa para os sons (de SOM_IOP_INI ao começo da área do reverb da engine,
 * engines/ps2/modelo3d/src/reverb.h): o começo da memória é das áreas fixas do SPU2 e o fim, do reverb. */
#ifndef BANCADA_SOM_IOP_H
#define BANCADA_SOM_IOP_H

#define SOM_IOP_RPC 0x42534F4D /* "BSOM" */
#define SOM_IOP_VERSAO 1

#define SOM_IOP_PING 0
#define SOM_IOP_RAM 1

/* a faixa testada: de 0x5040 (o 1º múltiplo de 64 depois de 0x5010, onde o audsrv põe o 1º som) até o reverb da engine
 * (0x200000 - 0x1804 * 16, reverb.h). As duas pontas são múltiplas de 64 (o DMA do libsd anda em blocos de 64 bytes) */
#define SOM_IOP_INI 0x5040u
#define SOM_IOP_FIM (0x200000u - 0x1804u * 16u)
#define SOM_IOP_BLOCO (64u * 1024u)
#define SOM_IOP_PRAZO_US 2000000u /* cada transferência de 64 KB: 2 s no máximo */

typedef struct {
    unsigned int funcao, pad[3];
} SomIopPedido;

typedef struct {
    int ok;                /* 1 = testada; 0 = não (sem memória no IOP); -2 = uma transferência passou do prazo */
    unsigned int erros;    /* palavras de 32 bits erradas */
    unsigned int kb;       /* KB testados */
    unsigned int primeiro; /* o endereço no SPU2 da primeira palavra errada */
    unsigned int us;
    unsigned int versao;
    unsigned int pad[2];
} SomIopResposta;

#endif
