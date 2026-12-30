/*
 * Bancada de diagnóstico do PS1/PSone (P76): o BANCADA.EXE, um programa à parte do jogo (make em
 * projects/MeuJogoPS1/bancada), num disco próprio com o PADRAO.BIN (o disco de teste: cada setor com o próprio LBA e um
 * CRC32). Mede só o que o software enxerga; o que só o técnico vê é pergunta na tela; o que não foi medido sai
 * "não medido". O laudo é o motor do P75 (../src/bancada_laudo.c, o mesmo arquivo do PS2).
 *
 * Relógio: o root counter 1 contando as linhas (hblank: 63,6 us por tique no NTSC; psx-spx, "Timers"), 16 bits, que dá a
 * volta em 4,16 s: Relogio_Agora soma as voltas (32 bits, ~75 h) e precisa ser chamado ao menos a cada 4 s durante uma
 * medida (as esperas da bancada chamam). O root counter 2 (relógio do sistema / 8) dava a volta antes de um quadro e
 * ficou só para a medida fina do VSync. Nada de float. (O comentário antigo descrevia o root counter 2: o baixo 6.)
 */
#ifndef BANCADA_PS1_H
#define BANCADA_PS1_H

#include <stdint.h>
#include "bancada_laudo.h"

#define BANCADA_PS1_VERSAO "1.0 (P76, 13/11/2026)"

/* ---- relógio ---- */
void Relogio_Iniciar(void);
uint32_t Relogio_Agora(void);        /* tiques do root counter 1 (uma linha, ~63,6 us) desde o Relogio_Iniciar (32 bits: ~75 h) */
uint32_t Relogio_Us(uint32_t tiques);

void Bancada_Log(const char *fmt, ...) __attribute__((format(printf, 1, 2)));

/* ---- a fila ---- */
enum { SONDA_FORA = 0, SONDA_NA_FILA, SONDA_RODANDO, SONDA_FEITA, SONDA_PULADA, SONDA_CANCELADA, SONDA_NAO_DISPONIVEL, SONDA_FORA_DO_MODO };
enum { SONDA_IDENT = 0, SONDA_CONTROLE, SONDA_CARTAO, SONDA_RAM, SONDA_SCRATCH, SONDA_VRAM, SONDA_LEITOR, SONDA_RELOGIO, SONDA_GTE, SONDA_SPU,
       SONDA_VIDEO, SONDA_CDA /* BC25b: o áudio do CD (as faixas do YEDS-18), guiado, só no Geral */,
       SONDA_TAMPA /* BC25c: a chave da tampa do leitor (abrir, fechar e o disco lido de novo), guiada, só no Geral */,
       SONDA_DERIVA /* BC29: o leitor quente, só no modo "Geral + deriva" (no gate, dentro do Geral com a espera curta) */, SONDAS };
enum { MODO_RAPIDO = 0, MODO_GERAL, MODO_DERIVA, MODO_ESCOLHER, MODOS };

/* os botões (o buffer do controle: ativo em 0, invertidos aqui para 1 = apertado) */
#define BT_SELECT   0x0001u
#define BT_START    0x0008u
#define BT_CIMA     0x0010u
#define BT_DIREITA  0x0020u
#define BT_BAIXO    0x0040u
#define BT_ESQUERDA 0x0080u
#define BT_L2       0x0100u
#define BT_R2       0x0200u
#define BT_L1       0x0400u
#define BT_R1       0x0800u
#define BT_TRIANGULO 0x1000u
#define BT_CIRCULO  0x2000u
#define BT_X        0x4000u
#define BT_QUADRADO 0x8000u

/* BC26: a leitura medida setor a setor de um bloco (a chegada de cada setor) */
typedef struct {
    uint32_t us_primeiro, us_medio, us_pior, kb_s;
    int releituras, erro;
} LeituraFundo;

typedef struct {
    int medida;
    uint32_t lba;
    int setores;
    uint32_t us1, us2, crc1, crc2;
    int erro1, erro2, dupla;
} ZonaPs1;

typedef struct {
    /* identificação */
    int bios_ok;
    char bios[40];               /* "System ROM Version 4.1 12/16/97 A" */
    int bios_maior, bios_menor;
    char bios_regiao;
    int ps2_modo_ps1;            /* 1 = a BIOS é a do PS2 em modo PS1 (versão 5.x) */
    /* BC36: o CRC32 dos 512 KB da BIOS contra a tabela do psx-spx (1 confere, 2 não confere com a versão lida, 3 bate com
     * outra versão, 0 fora da tabela) */
    uint32_t bios_crc;
    int bios_conferida, bios_tabela;
    char bios_tabela_txt[8], bios_tabela_onde[28];
    int familia_provavel, familia; /* índices da base; -1 = sem */
    char placa[16], serie[16];

    /* controle */
    int ctrl_medido, ctrl_presente, ctrl_tipo; /* o 2º byte do buffer: 0x41 digital, 0x73 analógico */
    int ctrl_centro_medido, ctrl_lx, ctrl_ly, ctrl_rx, ctrl_ry, ctrl_ruido; /* 0..255 (128 = centro) */
    int vib_medida, vib_resultado; /* 1 vibrou; 2 o 1º controle falha; 3 os dois falham; 4 sem 2º controle */
    int ctrl_modelo;               /* BC34: o Typ do 45h (1 DualShock, 3 DualShock 2; negativo = sem resposta; 0 = não medido) */
    int ctrl_digital_ficou;        /* BC27: a bancada pediu o analógico e o técnico seguiu com o digital */
    /* BC30: botão por botão (máscaras com os bits do controle: os pedidos, os que responderam, os que apareceram apertados
     * sem ninguém apertar) e o curso de cada eixo das alavancas (0..255; a ordem do buffer: RX, RY, LX, LY) */
    int bt_medido, an_medido;
    uint32_t bt_pedidos, bt_ok, bt_presos;
    int an_min[4], an_max[4];

    /* cartão */
    int mc_medido, mc_presente, mc_teste_ok, mc_livres; /* mc_livres -1 = não lido (cartão ausente ou sem formato) */
    int mc_cheio;                                       /* 1 = o cartão respondeu mas não tem bloco livre: o teste de gravar não foi feito */
    uint32_t mc_us_gravar, mc_us_ler;
    /* BC31: o cartão inteiro só lendo (cada arquivo pela BIOS, bloco a bloco) */
    int mc_tudo_medido, mc_tudo_blocos, mc_tudo_falhas;
    uint32_t mc_tudo_pior_us;
    char mc_tudo_pior[32];
    /* BC35: os 1.024 setores lidos direto no cartão (o 52h; psx-spx, "Memory Card Read"): certos (a soma e o 47h no fim), os
     * que o cartão disse estragados (o endereço FFFFh), com a soma errada, sem o 47h e sem resposta */
    int mc_cru_medido, mc_cru_ok, mc_cru_ruins, mc_cru_soma, mc_cru_fim, mc_cru_mudo;
    int mc_cru_primeiro; /* o 1º setor com problema; -1 = nenhum */

    /* memórias */
    int ram_medida, ram_erros;
    uint32_t ram_kb_testados, ram_kb_livres, ram_primeiro_erro;
    int spr_medida, spr_erros;
    int vram_medida, vram_erros, vram_blocos;

    /* leitor */
    int cd_medido;               /* 1 medido, 0 não, -1 desligado (leitor emulado) */
    int cd_sem_disco, cd_padrao; /* cd_padrao = o disco de teste com o PADRAO.BIN */
    uint32_t cd_setores, cd_us_pronto, cd_us_busca_ida, cd_us_busca_volta;
    int cd_erros, cd_divergentes, cd_relidos;
    ZonaPs1 zona[3];
    uint32_t padrao_lba, padrao_setores;
    int padrao_conferidos, padrao_errados;
    uint32_t padrao_primeiro_errado;
    char cd_aviso[96];

    /* relógio e região */
    int relogio_medido;
    uint32_t vsync_hz_mil;       /* VSyncs por segundo x 1000 */
    /* BC25c: as linhas por quadro x 100 (o hblank) e o relógio de pixel do GPU contado contra o da CPU */
    uint32_t linhas_quadro_cem, pixel_contados, pixel_esperados;
    int pixel_medido;

    /* vídeo */
    int vid_medido, vid_barras, vid_grade;
    int vid_pluge, vid_borda, vid_nitidez; /* BC13 (o 240p Test Suite): 1 = certo, 2 = o técnico disse que não */

    /* o som (DT-471): a memória do SPU (1 = testada, -2 = uma transferência passou do prazo) e o tom guiado (1 = ouviu
     * só daquele lado, 2 = não, 3 = pulado) */
    int spu_resultado, spu_esq, spu_dir; /* spu_resultado 5 = não confiável: quase tudo errado (a leitura por DMA, DT-481) */
    uint32_t spu_kb, spu_erros, spu_primeiro;
    int spu_amostras;
    uint32_t spu_lida[4], spu_esperada[4];

    /* o áudio do CD (BC25b): 1 = feito, 4 = o disco não tem as faixas; as respostas (dois lados, esquerda, direita: 1
     * ouviu, 2 não, 3 pulado) e se o subcanal Q mostrou a faixa pedida */
    int cda_resultado, cda_resp[3], cda_faixa_ok[3];

    /* BC25c (do ps1-tests, reescrito): a versão do GPU pelo GP1(10h) (psx-spx, "GPU Versions": 0 = o antigo de 160 pinos
     * dos primeiros PU-7/PU-8, 1 = desconhecido, 2 = o novo de 208 pinos; -1 = não lida) e o GPUSTAT na identificação */
    int gpu_versao;
    uint32_t gpustat;
    /* o mouse na porta 2 (do padtest, reescrito): 1 = testado; o movimento nos dois eixos e os dois botões vistos */
    int mouse_medido, mouse_x, mouse_y, mouse_esq, mouse_dir;
    /* a tampa (o disc-swap do ps1-tests, reescrito): 1 = abriu, fechou e o disco voltou a ler; 2 = não viu abrir; 3 = pulada;
     * 4 = fechou mas o disco não voltou a ler; 5 = não viu fechar. Os tempos em ms */
    int tampa_resultado;
    uint32_t tampa_ms_abrir, tampa_ms_ler;

    /* BC26: o leitor mais fundo (só no Geral). Por zona (dentro, meio, fora) e velocidade (1x, 2x): o tempo de cada setor
     * medido na chegada (o pior intervalo, a média, quantos passaram do dobro do normal: o leitor releu ali) e a taxa */
    LeituraFundo fundo[3][2];
    int fundo_medido;
    /* BC28: o mesmo num jogo ORIGINAL trocado pela tampa (1 = medido, 2 = o original não leu, 3 = pulado); o original volta
     * para o disco da bancada no fim (orig_volta 1 = o disco da bancada voltou e foi reconhecido) */
    int orig_medido, orig_volta, orig_scex_medido, orig_scex_total, orig_scex_ok;
    uint32_t orig_setores;
    LeituraFundo fundo_orig[3][2];
    /* BC29: o teste fundo do leitor de novo depois de ler o disco por deriva_min minutos (o laser quente) */
    int deriva_medida, deriva_min;
    LeituraFundo fundo_quente[3][2];
    uint32_t busca_us[6];          /* as 6 buscas: dentro->fora, fora->dentro, dentro->meio, meio->fora, curta +, curta - */
    int scex_medido, scex_total, scex_ok; /* o comando de teste 19h,04h/05h no começo do disco; scex_medido -1 = sem resposta */
    uint8_t cd_versao[4];          /* o 19h,20h: aa, mm, dd (BCD) e a versão do controlador do leitor; 0 = não lida */
    /* BC32: a região do controlador do leitor (19h,22h: "for U/C"...) e a 2ª resposta do GetID (o INT2, DT-483): o status, o
     * recusado (bit 7 do 2º byte), o tipo e a região "SCEx" nos bytes 4 a 7; cd_getid_n 0 = sem resposta */
    char cd_regiao_leitor[24];
    uint8_t cd_getid[8];
    int cd_getid_n;
    int cd_veredito;               /* 1 bom, 2 atenção (releituras), 3 ruim (erros ou buscas que falharam) */
    char cd_veredito_txt[160];
} MedidasPs1;

extern MedidasPs1 g_M;

typedef struct {
    int estado[SONDAS];
    uint32_t ms_estimado[SONDAS], ms_medido[SONDAS];
    int modo, atual, cancelada;
} FilaPs1;
extern FilaPs1 g_F;
extern int g_VideoTela;

const char *Sonda_Nome(int s);
const char *Sonda_NomeEstado(int e);
const char *Modo_Nome(int m);
void Sonda_Msg(const char *fmt, ...) __attribute__((format(printf, 1, 2)));
const char *Sonda_Mensagem(void);
void Sondas_Reiniciar(void);

/* cada sonda: um passo por quadro; 1 = acabou. novos = os botões apertados neste quadro; pad = o buffer do controle */
void Sonda_Ident(void);
int Sonda_Controle(int modo, uint32_t novos, const uint8_t *pad);
int Sonda_Cartao(int modo);
int Sonda_Ram(int modo);
int Sonda_Scratch(int modo);
int Sonda_Vram(int modo);
int Sonda_Leitor(int modo, uint32_t novos);
int Sonda_Relogio(int modo);
int Sonda_Video(uint32_t novos);
int Sonda_Spu(int modo, uint32_t novos);
int Sonda_CdAudio(int modo, uint32_t novos);
int Sonda_Mouse(const uint8_t *pad2);
int Sonda_ControleQuerSelect(void); /* BC30: 1 = o teste dos botões está pedindo o SELECT (a fila não cancela) */
int Sonda_Tampa(uint32_t novos);
int Sonda_Deriva(void);
void Sonda_SpuQuadro(void);
/* BC25: a lista do menu Ferramentas (o FERRAM.TXT do disco); devolve os bytes lidos */
int Ferramentas_Ler(char *buf, int max);

uint32_t Crc32(uint32_t crc, const void *dados, uint32_t n);
int MarchC(volatile uint32_t *p, uint32_t n, uint32_t *primeiro);

/* o cartão pela BIOS (com a troca de dono das interrupções que o memcard.c do jogo usa: DT-423) */
void Cartao_Iniciar(void);
int Cartao_Gravar(const char *nome, const uint8_t *bloco);   /* 8192 bytes; 1 = gravou */
int Cartao_Ler(const char *nome, uint8_t *bloco);            /* 1 = leu */
int Cartao_Apagar(const char *nome);
/* quantos arquivos começam com o prefixo; livres = blocos livres; maior = o maior número no fim do nome entre eles (0 se
 * nenhum); arquivos = quantos arquivos o cartão tem ao todo (qualquer nome) */
int Cartao_Contar(const char *prefixo, int *livres, int *maior, int *arquivos);

/* o relatório (P78 Fase B): 1 bloco por sessão + o índice */
void Relatorio_Id(char *out, int max);
int Relatorio_Salvar(char *resumo, int max);
void Bancada_SintomasPs1(BancadaSintomas *s);

/* autotestes */
int Teste_Crc(char *msg, int max);
int Teste_March(char *msg, int max);

#endif
