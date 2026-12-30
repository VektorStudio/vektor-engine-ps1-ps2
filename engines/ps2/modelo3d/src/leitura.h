/* F25: a leitura grande do disco sem esperar. O fileXio (iomanX.irx e fileXio.irx do ps2sdk, dentro do ELF) no modo
 * FXIO_NOWAIT: o pedido volta na hora, o IOP lê enquanto o jogo segue e o laço consulta a cada quadro. Só no build do
 * disco (PS2_ASSETS_DISCO). A leitura de sempre (disco.c) continua: esta é para o pacote e as falas grandes. */
#ifndef PS2_LEITURA_H
#define PS2_LEITURA_H

#define LEITURA_LENDO (-100) /* a leitura ainda corre */
#define LEITURA_PARADA (-101) /* nenhuma leitura pedida */

/* Carrega o iomanX e o fileXio (uma vez). 1 = pronto. */
int Leitura_Iniciar(void);
/* Pede n bytes do arquivo (o caminho de dentro do jogo, "ASSETS/PACOTE.BIN") a partir de inicio, para dados. Abre e
 * posiciona esperando (rápido); a leitura corre sem esperar. 1 = pedida; 0 = não abriu ou já há uma correndo. */
int Leitura_Comecar(const char *caminho, int inicio, void *dados, int n);
/* A consulta do quadro (não espera): LEITURA_LENDO, os bytes lidos (fecha o arquivo) ou um erro (< 0). */
int Leitura_Passo(void);
/* LEITURATEST: o TESTE.BIN do disco lido sem esperar, com o laço seguindo e consultando a cada "quadro" de 1 ms de
 * trabalho; os bytes conferidos pela fórmula do Ps2Iso e o tempo do EE em cada consulta. 1 = certo. */
int Leitura_Teste(const char *arquivo, unsigned char *buf, int tamanho, char *msg, int max);

#endif
