/*
 * Memory card do PS2 (o save do jogo) pelo libmc do ps2sdk (AFL-2.0) e os módulos MCMAN/MCSERV da ROM. Cada save são
 * dois arquivos (as cópias A e B, P32) na pasta CARTAO_PASTA do cartão da porta 0, com um cabeçalho próprio: "PS2S",
 * versão, tamanho, soma de conferência (FNV-1a de 32 bits) dos dados e, na versão 2, a sequência; um save com a soma
 * errada não é carregado.
 */
#ifndef PS2_CARTAO_H
#define PS2_CARTAO_H

#define CARTAO_PASTA "/PS2ENGINE"
#define CARTAO_MAX 8192 /* bytes de dados por save */

/* Erros (negativos); 0 ou mais = sucesso */
#define CARTAO_SEM_CARTAO   -1  /* não há cartão de PS2 formatado na porta 0 */
#define CARTAO_NAO_EXISTE   -2
#define CARTAO_CORROMPIDO   -3  /* cabeçalho ou soma de conferência errados */
#define CARTAO_ERRO_ES      -4  /* o cartão recusou abrir, ler ou gravar */
#define CARTAO_GRANDE       -5  /* mais que CARTAO_MAX */
#define CARTAO_OCUPADO      -6  /* um save sem travar ainda está andando */
#define CARTAO_ICONE "JOGO.ICN" /* o ícone 3D do navegador da BIOS (icone_ia.c), ao lado do icon.sys */
#define CARTAO_ICONE_APAGAR "APAGAR.ICN" /* o ícone que a BIOS mostra ao apagar o save (item 40d) */

/* Carrega MCMAN e MCSERV (o SIO2MAN já foi carregado pelo controle) e liga o libmc. 1 = pronto. */
int Cartao_Iniciar(void);
/* EF3 (21/11/2026): a frase para o jogador de cada código de erro acima (vazia para o que não é erro) */
const char *Cartao_Mensagem(int codigo);
/* Grava o save "nome" (até 31 letras). Devolve os bytes gravados ou um erro. */
int Cartao_Salvar(const char *nome, const void *dados, int tamanho);
/* O save sem travar o jogo: começa (0 = começou; CARTAO_OCUPADO se outro está andando) e anda um passo por quadro com
 * Cartao_Passo, que devolve CARTAO_OCUPADO enquanto não acaba e depois os bytes gravados ou um erro. Os dados são
 * copiados na hora (o jogo pode mudar os dele). Na 1ª gravação de cada sessão, a pasta ganha o icon.sys e o JOGO.ICN deste jogo. */
int Cartao_SalvarComecar(const char *nome, const void *dados, int tamanho);
int Cartao_Passo(void);
/* Grava o icon.sys e o JOGO.ICN deste jogo se ainda não foram gravados nesta sessão (esperando). 0 = pronto. */
int Cartao_GarantirIcone(void);
/* Lê um arquivo da pasta como está (sem o cabeçalho de save). Devolve os bytes lidos ou um erro. */
int Cartao_LerArquivo(const char *nome, void *dados, int max);
/* Lê o save para dados (até max bytes). Devolve o tamanho dos dados ou um erro. */
int Cartao_Carregar(const char *nome, void *dados, int max);
/* Grava um arquivo de texto puro (sem o cabeçalho de save) na pasta CARTAO_PASTA: o registro dos autotestes
 * (REGISTRO.TXT) quando o jogo roda pelo disco, sem o host: do PC. Devolve os bytes gravados ou um erro. */
int Cartao_GravarTexto(const char *nome, const char *texto, int tamanho);
/* Apaga o save (as duas cópias, P32). 0 = apagado. */
int Cartao_Apagar(const char *nome);
/*
 * P32 (12/11/2026): o save à prova de desligamento. Cada save são duas cópias (o nome e o nome com um "B"), gravadas
 * alternadas com uma sequência no cabeçalho da versão 2 e relidas para conferir; o Cartao_Carregar fica com a válida mais
 * nova. Os saves de antes (versão 1, só o nome) continuam lidos. 1 = a última carga achou a outra cópia estragada (a
 * última gravação foi interrompida): avise o jogador.
 */
int Cartao_CopiaRecuperada(void);
/* Espaço livre no cartão (em KB), ou um erro. */
int Cartao_Livre(void);

#endif
