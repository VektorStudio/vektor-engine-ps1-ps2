/*
 * Arquivos do disco do jogo (CD ou DVD), pelo dispositivo cdrom0: do IOP. O disco é gravado pelo ps1cli ps2 iso
 * (Ps2Iso, ISO9660): o que estiver na pasta disco/ do projeto vai para o disco com o mesmo caminho, em maiúsculas
 * (nomes 8.3). Ex.: disco/SONS/PORTA.ADP vira Disco_Ler("SONS/PORTA.ADP", ...).
 *
 * Fora do disco (item 55, E6): o mesmo ELF rodando pela aba Apps do OPL (o pendrive, mass:) ou de qualquer pasta
 * (host: do PC, o HDD já montado pelo loader) lê os mesmos arquivos ao lado dele: a raiz é a pasta do argv[0]
 * (ex.: "mass:/APPS/MESHDEPTH/JOGO.ELF" -> "mass:/APPS/MESHDEPTH/ASSETS/PACOTE.BIN"). O ps1cli ps2 opl monta essa pasta
 * (o ELF, o title.cfg do OPL e os mesmos arquivos da ISO). No mass:, se o arquivo não abre, a engine carrega a pilha
 * USB de armazenamento do ps2sdk (usbd, bdm, bdmfs_fatfs e usbmass_bd, dentro do ELF) e espera o pendrive.
 */
#ifndef PS2_DISCO_H
#define PS2_DISCO_H

#define DISCO_ERRO_ABRIR  -1 /* o arquivo não existe no disco (ou não há disco) */
#define DISCO_ERRO_LER    -2
#define DISCO_GRANDE      -3 /* maior que o espaço dado */

/* 1 se o jogo deu boot pelo disco (o argv[0] do main começa com "cdrom0:"). */
int Disco_NoDisco(const char *origem);
/* A raiz dos arquivos pelo argv[0] (chamar uma vez no começo do main): cdrom0: = o disco; outro aparelho = a pasta do
 * ELF. Devolve 1 se há uma raiz (o disco ou uma pasta); 0 = sem argv[0] com aparelho (os arquivos do disco não abrem). */
int Disco_Origem(const char *argv0);
/* 1 = os arquivos vêm de uma pasta (não do disco); a raiz (ex.: "mass:/APPS/MESHDEPTH/", "cdrom0:\") para o registro. */
int Disco_NaPasta(void);
const char *Disco_Raiz(void);
/* No mass: (pendrive): a pilha USB de armazenamento, se o loader não deixou uma no IOP. Devolve 1 = o arquivo de prova
 * abriu (já abria, ou abriu depois de carregar os módulos); 0 = não abriu (Disco_ErroUsb diz o que houve). */
int Disco_PrepararPasta(const char *arquivo_prova);
const char *Disco_ErroUsb(void);
/* O tamanho do arquivo do disco, ou um erro. caminho: "PASTA/ARQUIVO.EXT" (barras normais, sem ";1"). */
int Disco_Tamanho(const char *caminho);
/* Lê o arquivo inteiro para dados (até max bytes). Devolve o tamanho lido ou um erro. */
int Disco_Ler(const char *caminho, void *dados, int max);
/* O mesmo com o caminho inteiro do aparelho (ex.: "host:vu1.bin", o PC pelo ps2link; a recarga da DT-103). */
int Disco_LerArquivo(const char *caminho_completo, void *dados, int max);
/* EF4 (21/11/2026): a função que mostra o aviso enquanto a leitura do DVD que falhou no meio tenta de novo (o main.c põe
 * a da tela de crash, sem parar o jogo) */
void Disco_AvisoFuncao(void (*f)(const char *linha1, const char *linha2));
/* MJ1 (24/11/2026): a função chamada a cada pedaço lido (DISCO_PEDACO), para a vigia de trava saber que a leitura anda
 * (o main.c põe o Vigia_Bater na versão de teste). */
void Disco_BatidaFuncao(void (*f)(void));
/* Lê n bytes do arquivo a partir do byte inicio (o PACOTE.BIN v2: cada entrada começa num setor de 2048). Devolve n ou
 * um erro. */
int Disco_LerParte(const char *caminho, int inicio, void *dados, int n);
/* O caminho inteiro do aparelho para um arquivo do jogo (o mesmo que o Disco_Ler abre). 0 = não cabe. */
int Disco_Caminho(char *out, int max, const char *caminho);
/* PASTATEST: as contas da raiz (cdrom0:, mass:, mass0:, host:, pfs0:, sem barra, com "\") e o caminho de cada uma. 1 = OK. */
int Disco_TesteRaiz(char *msg, int max);

#endif
