/*
 * O "Doutor" do PS2: confere o que o emulador perdoa e o console não, e mede o tempo do quadro no console de verdade.
 *
 * 1. O validador da cadeia de DMA (antes de cada envio pela VIF1 ou pelo GIF). Percorre as tags de DMA (CNT, NEXT, REF,
 *    REFS, END, REFE) e, com a VIF1, os comandos VIF dentro delas (UNPACK, DIRECT, MSCAL, BASE, OFFSET...). Os erros:
 *    - ERR_ALIGN_16: uma tag ou os dados de uma REF fora do alinhamento de 16 bytes;
 *    - ERR_CACHE_HAZARD: dados em memória com cache sem o FlushCache antes do envio;
 *    - ERR_VU1_OVERFLOW: um UNPACK que passa da metade do buffer duplo da VU1 ou que escreve, fora do buffer, na área dele;
 *    - ERR_VIF: um comando VIF que a engine não manda (a cadeia está corrompida) ou um MSCAL fora da memória de microprograma;
 *    - ERR_CADEIA: uma tag de DMA que a engine não usa, ou a cadeia sem fim;
 *    - ERR_GS_GUARD_BAND: uma matriz com um número fora do que o GS aguenta (|v| > 1e15, ou o padrão de infinito/NaN);
 *    - ERR_VRAM_OVERLAP: uma textura ou paleta em cima da tela ou do zbuffer.
 *    Uma cadeia com erro não é enviada (o console não trava; o quadro fica sem aquele desenho). Cada erro vai uma vez
 *    para o registro (PS2ENGINE:DOUTOR FAIL ...) e aparece na tela com a contagem.
 * 2. As barras do tempo do quadro (100% = 1/60 s no NTSC, 1/50 s no PAL), no alto da tela: azul = o EE (lógica e
 *    montagem dos pacotes), amarelo = a transferência do DMA, roxo = a VU1 trabalhando, vermelho = o GS até o FINISH.
 *    Com as barras ligadas, a cor de fundo do GS (BGCOLOR) também muda a cada etapa (aparece na borda da TV).
 * L1 + R1 + Select liga e desliga as barras (o validador fica sempre ligado).
 */
#ifndef PS2_DOUTOR_H
#define PS2_DOUTOR_H

#include <tamtypes.h>
#include <math3d.h>
#include <draw.h>

enum {
    DOUTOR_ALIGN_16,
    DOUTOR_CACHE_HAZARD,
    DOUTOR_VU1_OVERFLOW,
    DOUTOR_VIF,
    DOUTOR_CADEIA,
    DOUTOR_GS_GUARD_BAND,
    DOUTOR_VRAM_OVERLAP,
    DOUTOR_ERROS
};

/* A memória da VU1 que a engine usa: o buffer duplo (cada metade com "metade" qwords, desde 0) e a área fixa do fim
 * (a paleta de ossos), que só um UNPACK absoluto pode escrever. */
typedef struct {
    int metade;    /* qwords de cada metade do buffer duplo */
    int area_fixa; /* o 1º qword da área fixa (até 1023) */
    int programa;  /* instruções de 64 bits do microprograma */
    int tabela;    /* as primeiras instruções são a tabela de entradas (dados: um MSCAL ali é erro) */
} DoutorVu1;

/* Liga o doutor: o registro e a tela/zbuffer (para o ERR_VRAM_OVERLAP; frame e z podem ser NULL no ps2gl). */
void Doutor_Iniciar(void (*log)(const char *fmt, ...), const framebuffer_t *frame, const zbuffer_t *z);
/* A memória da VU1 (o vu1.c chama no Vu1_Iniciar). */
void Doutor_Vu1(const DoutorVu1 *vu1);
/* Confere a cadeia que começa em "inicio". tte = 1 para a VIF1 (os comandos VIF nos 64 bits de cima de cada tag);
 * cache_limpo = 1 quando o envio faz o FlushCache. Devolve 1 se pode enviar. */
int Doutor_ValidarCadeia(const void *inicio, int tte, int cache_limpo);
/* Confere uma matriz que vai para a VU1 ou para o recorte; 1 = boa. */
int Doutor_Matriz(const char *qual, const float *m);
/* Liga (1) ou desliga (0) o silêncio: os erros achados não contam nem vão para o registro (os testes que provocam erros
 * de propósito, como o ESTRESSEFLOAT). */
void Doutor_Silencio(int ligar);
/* Confere uma textura (endereço e tamanho em palavras de 32 bits, como o graph_vram_allocate) contra a tela e o zbuffer. */
int Doutor_Vram(const char *qual, int endereco, int palavras);

/* Uma vez por quadro, com os botões (L1 + R1 + Select liga e desliga as barras). */
void Doutor_Quadro(u32 botoes);
/* Liga ou desliga as barras (a ISO de teste começa com elas ligadas). */
void Doutor_Barras(int ligadas);
/* As marcas de tempo: o começo do quadro (o EE começa) e o envio (o EE acabou; a cadeia foi para o DMA). */
void Doutor_Comeco(void);
/* DT-303 (o quadro em paralelo): o fim do trabalho do EE, antes da barreira que espera o quadro anterior (sem ele, o EE
 * conta até o Doutor_Envio). Com o quadro em paralelo, o DMA, a VU1 e o GS contam do envio até o fim do quadro
 * (FimDoQuadro): quando o EE chega lá com o desenho já pronto, o número é o teto, não a medida. */
void Doutor_FimEE(void);
void Doutor_Envio(void);
/* No lugar do draw_wait_finish: espera o DMA (canal 1 da VIF1 ou 2 do GIF), a VU1 e o FINISH do GS, medindo cada um. */
void Doutor_EsperarQuadro(int canal_vif1);
/*
 * FR5 (21/11/2026, a pesquisa do kit da Sony, item 6, proposta 2): a linha do tempo de um quadro. Pedida, a próxima espera
 * do fim do quadro (o Doutor_EsperarQuadro) anota a cada 5 µs, até 512 amostras: o DMA dos canais 1 (VIF1) e 2 (GIF)
 * andando (o bit STR do CHCR), a VU1 trabalhando (o VBS1), e o GIF_STAT: o OPH (bit 9, o GIF mandando dados), o APATH
 * (bits 10 e 11, o caminho ativo, gravado como o número cru) e o FQC (bits 24 a 28, as quadwords na fila do GIF), nas
 * posições do PCSX2 (pcsx2/Gif.h) e do ps2tek (a struct GIFSTAT do gif_registers.h do ps2sdk não tem o bit 4 reservado
 * e erra as posições a partir dele: não usar). A amostragem ocupa o EE: serve para ver o desenho, não a lógica. O
 * emulador pode não ter o tempo certo do GIF; o número que vale é o do console.
 */
void Doutor_LinhaPedir(void);
/* As amostras do último quadro pedido (0 = nenhum ainda). */
int Doutor_LinhaAmostras(void);
/* Grava o CSV (o tempo em µs desde o envio e as colunas de cada unidade) em "arquivo" (host:linha.csv); 1 = gravou. */
int Doutor_LinhaGravar(const char *arquivo);
/* O resumo: a parte do tempo em que cada unidade estava ocupada e a fila média do GIF. */
void Doutor_LinhaResumo(char *msg, int max);

/* As barras e as linhas de erro, no pacote do quadro (fora do ps2gl). */
qword_t *Doutor_Desenhar(qword_t *q, const framebuffer_t *frame);

/* Os números do último quadro, em microssegundos (o autoteste e o registro). */
void Doutor_Tempos(int *ee, int *dma, int *vu1, int *gs);
int Doutor_ErrosTotal(void);
/* O autoteste DOUTORTEST: cadeias de teste com cada erro (e uma certa) passam pelo validador, sem contar nos erros do
 * jogo. 1 = todas deram o resultado esperado. */
int Doutor_Teste(char *msg, int max);
/* MEMMAPA (item 43e, DT-105): onde o programa termina na RAM (o _end do linkfile), quanto sobra para o heap e a pilha
 * e o maior bloco que o malloc dá agora. 1 = o mapa faz sentido e o malloc ainda dá pelo menos 1 MB. */
int Doutor_Memoria(char *msg, int max);
/* O tanto do heap do newlib que o jogo já pediu ao sistema (o sbrk(0) menos o _end; o newlib não devolve): o pico. */
u32 Doutor_HeapUsado(void);
/* F12: o monitor de hardware na tela (ps2.monitor): liga ou desliga e o limite do alerta da folga do heap em KB
 * (0 = o padrão de 1 MB; o Farol roda com o heap quase cheio, por isso é configurável) */
void Doutor_Monitor(int ligar, int limite_kb);
int Doutor_MonitorLigado(void);
/* F12: a folga do heap (do topo do sbrk ao EndOfHeap) e a da pilha (o tamanho menos o pior uso) agora */
void Doutor_Folgas(u32 *heap, u32 *pilha);
/* F12: a linha do monitor com os números dados; 1 = o alerta (a folga do heap abaixo do limite) */
int Doutor_MonitorTexto(char *t, int max, u32 heap_livre, u32 pilha_livre, int tri_vu1, int tri_ee, int vozes, unsigned spu_usada,
                        unsigned spu_total);
/* MONITORTEST (F12): a linha com números conhecidos, o alerta dos dois lados do limite e o limite configurado. */
int Doutor_TesteMonitor(char *msg, int max);

#endif
