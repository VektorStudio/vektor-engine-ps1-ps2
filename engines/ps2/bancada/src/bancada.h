/*
 * Bancada de diagnóstico do PS2 (P77): o BANCADA.ELF, um programa à parte da engine (make bancada), aberto pela aba
 * Apps do OPL, pelo LaunchELF ou pelo disco da suíte (P81). Mede só o que o software enxerga; o que só o técnico vê é
 * pergunta na tela; o que não foi medido sai "não medido". O laudo vem do motor do P75 (bancada_laudo.c).
 *
 * Relógio: o Count do COP0 (o cpu_ticks do ps2sdk: 294,912 MHz, 32 bits, dá a volta em 14,56 s), pela diferença sem
 * sinal nas medidas curtas. As medidas que podem passar disso somam os intervalos num u64 (o Cronometro do sondas.c: o
 * leitor, a varredura; a velocidade do pendrive soma cada write/read). O tempo de cada sonda usa o relógio de 64 bits do
 * kernel (GetTimerSystemTime), que não dá a volta. Nunca o T0 de 16 bits (o erro 7 da auditoria do DIAG_CORE).
 */
#ifndef PS2_BANCADA_H
#define PS2_BANCADA_H

#include <tamtypes.h>
#include "bancada_laudo.h"

/* 1.1 (BM2 a BM6, 28/11/2026): o prazo do IOP, a linha de fim do RELATORIO.TXT (BANCADA_FIM, que o analisador confere) */
#define BANCADA_VERSAO "1.1 (BM, 28/11/2026)"
#define BANCADA_FIM "FIM DO RELATÓRIO DA BANCADA"

/* o relógio: ciclos do EE (294.912.000 por segundo) */
#define BANCADA_CICLOS_POR_MS 294912u
u32 Bancada_Ciclos(void);
/* microssegundos de um intervalo de ciclos (até 14,5 s) */
u32 Bancada_Us(u32 ciclos);

/* o registro: printf com "PS2ENGINE:" (o gate lê pelo console do EE do PCSX2) */
void Bancada_Log(const char *fmt, ...) __attribute__((format(printf, 1, 2)));

/* o estado de cada sonda na fila */
enum { SONDA_FORA = 0, SONDA_NA_FILA, SONDA_RODANDO, SONDA_FEITA, SONDA_PULADA, SONDA_CANCELADA, SONDA_NAO_DISPONIVEL, SONDA_FORA_DO_MODO,
       SONDA_NAO_SE_APLICA };
/* como a sonda que acabou de terminar quer ser marcada na fila (SONDA_FEITA se ninguém disser nada): as guiadas que o
 * técnico pulou e as que não se aplicam ao console (a bandeja num Slim) não saem como "feita" (a revisão de 14/11) */
void Sonda_FimComo(int estado);
/* todas as sondas voltam ao passo 0 e as medidas do Geral são zeradas (a cada fila nova) */
void Sondas_Reiniciar(void);

/* as sondas (a ordem da fila do Checkup geral, P77 Fase B2) */
enum {
    SONDA_IDENT = 0, SONDA_CONTROLE, SONDA_CARTAO, SONDA_RDRAM, SONDA_SCRATCH, SONDA_VU, SONDA_GS, SONDA_LEITOR,
    SONDA_CARGA, SONDA_EXPANSAO, SONDA_ESTRESSE, SONDA_VIDEO,
    SONDA_VARREDURA, /* BC10: a varredura completa do disco (só no modo Varredura e no Escolher) */
    /* as novas vão no fim: o DURACOES.CSV guarda o tempo de cada sonda pelo número dela */
    SONDA_IOPRAM, /* BC18: a RAM livre do IOP (no Rápido e no Geral) */
    SONDA_SOM,    /* BC17: a memória de som (SPU2) e o tom na esquerda e na direita, guiado (só no Geral) */
    SONDA_CARTAO_TODO, /* BC19: todos os arquivos do cartão do slot 1 lidos, sem gravar (só no Geral) */
    SONDA_REDE,        /* BC20: a porta de rede (o MAC do chip e o link com o cabo; só no Geral, depois da Expansão) */
    SONDA_INFRAVERMELHO, /* BC21: o receptor do controle remoto embutido (SCPH-5x0xx e Slim; guiado, só no Geral) */
    SONDA_PORTAS_USB,    /* BC22: as duas portas USB, uma de cada vez, com um pendrive (guiado, só no Geral) */
    SONDA_BANDEJA,       /* BC24: a bandeja das FAT abre e fecha, com os tempos (guiado, só no Geral) */
    SONDAS
};

/* os modos (P77 Fase B2; a Varredura, BC10) */
enum { MODO_RAPIDO = 0, MODO_GERAL, MODO_DERIVA, MODO_VARREDURA, MODO_ESCOLHER, MODOS };

/* a varredura completa do disco (BC10): o mapa do disco em 256 faixas e os setores ilegíveis agrupados */
#define VAR_MAPA 256
#define VAR_FAIXAS 64

/* a origem do ELF (argv[0]) */
enum { ORIGEM_DESCONHECIDA = 0, ORIGEM_PENDRIVE, ORIGEM_HD, ORIGEM_REDE, ORIGEM_DISCO, ORIGEM_CARTAO, ORIGEM_HOST };

/* uma zona do leitor */
typedef struct {
    int medida;            /* 1 = medida */
    u32 lba;               /* o primeiro setor do bloco */
    int setores;
    u32 us_leitura;        /* a 1ª leitura do bloco (com a busca até ele) */
    u32 us_leitura2;       /* a 2ª leitura (dupla leitura), 0 = não feita */
    u32 crc1, crc2;
    int dupla;             /* 1 = dupla leitura feita */
    int erro1, erro2;      /* o sceCdGetError de cada passada (0 = sem erro) */
    u32 us_leitura3, crc3; /* a 3ª passada (só no Geral): três leituras dão a mediana e mais uma comparação */
    int erro3, tripla;
    u32 us_quente;         /* a leitura depois da carga (o modo Geral + deriva); 0 = não feita */
    int erro_quente, diverge_quente;
    u32 us_iop;            /* BC6: a leitura medida no IOP (o leitor_iop.irx, sem o SIF no meio); 0 = não feita */
    int erro_iop, diverge_iop;
} BancadaZona;

typedef struct {
    /* ---- de onde foi aberta (Fase B2) ---- */
    char origem[160];
    int origem_tipo;
    int modo_jogo_opl;          /* 1 = aberta como jogo pelo OPL: a sonda do leitor fica desligada */
    char modo_jogo_motivo[160];

    /* ---- identificação (Fase A) ---- */
    int romver_ok;
    char romver[20];            /* "0230AC20080220" */
    int mecha_ok;
    int mecha_major, mecha_minor, mecha_regiao, mecha_tipo, mecha_bytes;
    int ilink_ok;
    u8 ilink[8];
    int modelo_ok;
    char modelo[24];            /* sceCdRM: "SCPH-90001" (só nos módulos novos de CDVD) */
    int video_regiao;           /* o graph_get_region do ps2sdk: GRAPH_MODE_NTSC (1) ou GRAPH_MODE_PAL (2); 0 = não lido */
    u32 prid, fcr0;
    u32 gs_csr;                 /* o CSR do GS: o ID e a revisão nos bits altos */
    int familia_mecha;          /* pelo Mechacon (a regra do P75); -1 = sem regra */
    int familia_rom;            /* pela versão do ROMVER (o PS2Ident); -1 = sem regra */
    int ident_conflito;         /* 1 = o Mechacon e o ROMVER apontam famílias diferentes (vale o ROMVER) */
    int familia_provavel;       /* a que a tela propõe ao técnico; -1 = nenhuma */
    int regra;                  /* o índice da regra usada */
    int familia;                /* a confirmada pelo técnico (-1 = não confirmada) */
    /* a NVM do Mechacon, só lida (sceCdReadNVM; 512 palavras = 1 KB, o PS2 Dev Wiki): o backup vai para o relatório */
    u16 nvm[512];
    /* o relógio do Mechacon (BC7, a sonda do relógio e da bateria): lido na Identificação, em todos os modos */
    /* a varredura completa do disco (BC10) */
    int var_medida;             /* 1 = a varredura rodou (inteira ou parada) */
    int var_parada;             /* 1 = parou antes do fim (setores ruins seguidos demais); a cancelada pelo SELECT sai pelos lidos < total */
    char var_motivo[96];
    u32 var_total, var_lidos;   /* setores do disco (o PVD) e setores já passados */
    u32 var_ruins;              /* setores que não leram nem sozinhos */
    u32 var_padrao_conferidos, var_padrao_errados; /* DT-469: os setores do PADRAO.BIN conferidos na varredura */
    u32 var_blocos, var_lentos; /* blocos lidos e blocos lentos (mais de 4 vezes a mediana dos 31 anteriores) */
    u32 var_ms;                 /* o tempo da varredura */
    u32 var_us_mediana;         /* a mediana do tempo por bloco de 32 setores (us) */
    int var_nfaixas, var_faixas_cheias;
    u32 var_faixa_ini[VAR_FAIXAS], var_faixa_fim[VAR_FAIXAS]; /* setores ilegíveis, agrupados em faixas seguidas */
    u32 var_mapa_soma_us[VAR_MAPA], var_mapa_max_us[VAR_MAPA];
    u16 var_mapa_blocos[VAR_MAPA], var_mapa_lentos[VAR_MAPA], var_mapa_ruins[VAR_MAPA];
    int rtc_medido;             /* 1 = a Identificação leu o relógio nesta sessão (0 = não chegou nela: nada do relógio vale) */
    int rtc_lido;               /* 1 = o sceCdReadClock respondeu (devolveu 1) */
    int rtc_stat;               /* o stat da leitura; os bits (ps2sdk, libcdvd-common.h, CdlRTCStat*): 1 = o relógio parou desde a
                                 * última vez, 2 = problema na tensão da bateria, 4 = problema no registrador de controle,
                                 * 128 = erro de comando (M4, 13/11) */
    int rtc_valido;             /* 1 = a data é possível (BCD certo, mês 1..12, dia 1..31, hora < 24, minuto e segundo < 60) */
    int rtc_andando;            /* 1 = o segundo virou em até 2,5 s; 0 = parado; -1 = não medido */
    int rtc_ano, rtc_mes, rtc_dia, rtc_hora, rtc_min, rtc_seg; /* a hora crua do relógio (a do Japão, como o PS2 guarda) */
    u32 rtc_segundos;           /* a hora crua em segundos desde 2000-01-01 00:00: a comparação entre sessões */
    int rtc_anterior_tem;       /* 1 = o índice tinha a hora do relógio da sessão anterior deste console */
    u32 rtc_anterior;           /* essa hora (segundos desde 2000) */
    int rtc_voltou;             /* 1 = o relógio está ANTES da sessão anterior: perdeu a hora com o console desligado */
    int nvm_lidas;              /* palavras lidas (para na 1ª resposta de erro) */
    int nvm_erro;               /* o resultado da palavra que falhou (0 = leu todas) */
    char placa[16];             /* o técnico digita (GH-xxx); "" = não informada */
    char serie[16];             /* o número de série da etiqueta */

    /* ---- controle ---- */
    int ctrl_medido, ctrl_presente, ctrl_modo, ctrl_pressao, ctrl_motores;
    int ctrl_centro_medido;
    int ctrl_lx, ctrl_ly, ctrl_rx, ctrl_ry;     /* o centro medido, em milésimos (-1000..1000) */
    int ctrl_ruido;                             /* a maior variação no repouso, em milésimos */

    /* ---- cartão ---- */
    int mc_medido[2], mc_tipo[2], mc_formatado[2], mc_livre_kb[2];
    int mc_teste_ok;            /* gravar, ler e apagar BANCADA/TESTE.TMP no slot 1: 1 ok, 0 falhou, -1 não feito */
    int mc_sem_espaco;          /* 1 = o teste não foi feito porque o slot 1 tem menos de 32 KB livres */
    u32 mc_us_gravar, mc_us_ler;

    /* ---- RDRAM, scratchpad e GS ---- */
    int ram_medida;
    u32 ram_kb_testados, ram_kb_livres;
    int temp_ok, temp_mc;       /* BC11: a temperatura do Mechacon (o PS2Temps) no começo da sessão, em milésimos de grau C */
    int ram_tm_feito;           /* BC11: o padrão do rom0:TESTMODE (o PS2 RDRAM Test do krat0s) */
    u32 ram_tm_palavras;        /* palavras conferidas */
    u16 ram_tm_erros[2][8];     /* erros por canal (A, B) e por faixa de 4 MB: qual chip */
    int ram_erros;
    u32 ram_primeiro_erro;      /* o endereço físico */
    u32 ram_us;
    int spr_medida, spr_erros;
    u32 spr_primeiro_erro;
    int gs_medido;
    int gs_paginas_testadas, gs_paginas_livres, gs_erros;
    int gs_primeira_pagina_erro;

    /* ---- leitor ---- */
    int cd_medido;              /* 1 = medido; 0 = não; -1 = desligado (modo jogo do OPL) */
    int cd_tipo;                /* sceCdGetDiskType */
    int cd_sem_disco;
    int cd_disco_audio;         /* 1 = era um CD de música (sem setores de dados): o técnico pulou, não medido */
    int cd_disco_recusado;      /* 1 = o console recusou o disco (IllegalMedia): o técnico pulou, não medido (M9) */
    int cd_prazos;              /* comandos do leitor que passaram de 20 s e foram interrompidos (sceCdBreak) */
    u32 cd_setores;             /* o tamanho do disco (do PVD ISO9660) */
    u32 cd_camada1;
    u32 cd_us_pronto;           /* do sceCdStandby até o disco pronto */
    u32 cd_us_busca_ida, cd_us_busca_volta;
    int cd_erros_leitura;       /* leituras que voltaram com erro */
    int cd_status_tampa;        /* o sceCdStatus no começo */
    int cd_blocos_divergentes;  /* dupla leitura com CRC diferente */
    int cd_blocos_duplos;
    int cd_tentativa_feita, cd_tentativa_lidas, cd_tentativa_erros, cd_tentativa_divergentes; /* a passada com trycount 1 */
    /* BC6, o leitor medido no IOP: o módulo leitor_iop.irx (carregado? o id e o retorno), as buscas e a resolução (a
     * espera entre duas consultas do fim do comando, em us) */
    int cd_iop_feito, cd_iop_medido, cd_iop_id, cd_iop_ret;
    /* BC23, as camadas do DVD: lidas? 2 camadas? o 1º setor da camada 1, a troca de camada e a busca de referência (us),
     * a leitura no começo da camada 1 (us e o erro) */
    int dvd_camadas_lidas, dvd_dupla, dvd_l1_erro;
    /* BC24, a bandeja das FAT: 0 = não medida, 1 = abriu e fechou, 2 = não abriu ou não fechou em 10 s, 3 = pulada,
     * 4 = não se aplica (Slim), 5 = fechou mas o disco não ficou pronto em 20 s; os tempos em ms */
    int ban_resultado;
    u32 ban_abrir_ms, ban_fechar_ms, ban_pronto_ms;
    u32 dvd_l1, dvd_troca_us, dvd_busca_ref_us, dvd_l1_us;
    /* DT-469, o disco de teste (BANCADA_PS2.iso): o PADRAO.BIN achado no disco (o primeiro setor e quantos) e os setores
     * conferidos nas zonas do leitor ("PADR", o índice e o CRC32 de cada setor: o "dado errado" de verdade) */
    /* BC18, a RAM livre do IOP: testada? os KB testados, os livres no começo, as palavras erradas, a primeira (deslocamento
     * no bloco), o endereço do bloco e o tempo */
    /* BC19, o cartão inteiro só lido (slot 1): pastas, arquivos e bytes lidos, os que falharam (os primeiros MCT_RUINS) */
#define MCT_RUINS 6
    int mct_feito, mct_medido, mct_cheio;
    u32 mct_pastas, mct_arquivos, mct_erros, mct_ms;
    u64 mct_bytes, mct_t0;
    char mct_ruins[MCT_RUINS][48];
    int iop_ram_feita, iop_ram_medida;
    u32 iop_ram_kb, iop_ram_livre_kb, iop_ram_erros, iop_ram_primeiro, iop_ram_base, iop_ram_us;
    int cd_padrao;
    u32 padrao_lba, padrao_setores, padrao_conferidos, padrao_errados, padrao_primeiro_errado;
    u32 cd_iop_busca_ida, cd_iop_busca_volta, cd_iop_passo_us;
    BancadaZona zona[3];        /* interna, média, externa */

    /* o mapa da superfície (Checkup geral): MAPA_PONTOS posições do começo ao fim do disco; em cada uma, o tempo da busca
     * até ela (com a 1ª leitura) e o de uma leitura sequencial logo depois (a velocidade naquele raio) */
#define MAPA_PONTOS 128
#define MAPA_SETORES 16
    int mapa_n;
    u32 mapa_lba[MAPA_PONTOS];
    u32 mapa_us_busca[MAPA_PONTOS];
    u32 mapa_us_seq[MAPA_PONTOS];
    unsigned char mapa_erro[MAPA_PONTOS];
} BancadaMedidas;

extern BancadaMedidas g_Med;
/* a mediana do tempo por setor de uma zona (das passadas feitas), em us; 0 = não medida */
u32 Bancada_ZonaMediana(const BancadaZona *zn);

/* as medidas do Checkup geral (sondas_geral.c) */
typedef struct {
    int vu_mem_medida, vu_erros, vu_area_erros[4]; /* VU0 micro, VU0 dados, VU1 micro, VU1 dados */
    u32 vu_primeiro_erro;
    int calc_medido;
    u32 vu0_crc1, vu0_crc2, fpu_crc1, fpu_crc2;   /* duas execuções iguais = estável */
    int dev9_medido, dev9_ok, dev9_id, dev9_ret;
    int dev9_alheio;                              /* 1 = um "dev9" já estava no IOP antes da bancada (o loader): não medido */
    int dev9_resposta;                            /* 0 sem pergunta, 1 tem adaptador, 2 não tem, 3 Slim (interno) */
    int usb_vel_medida, usb_vel_errados;          /* BC12: a velocidade do pendrive (como o PS2 RW Speed) */
    u32 usb_kbs_grava, usb_kbs_le;
    int usb_medido, usb_estado;                  /* o Usb_Iniciar: 1 pronto, 2 do loader, 0 erro; 3 = abriu do pendrive */
    int sif_medido, sif_acima_05ms;
    u32 sif_min, sif_mediana, sif_p95, sif_max;
    int vib_medida, vib_resultado;                /* 1 vibrou; 2 o 1º controle falha; 3 os dois falham; 4 sem 2º controle */
    int vid_medido, vid_barras, vid_grade, vid_cabo; /* 1 certo, 2 errado; o cabo (Bancada_NomeCabo) */
    /* os dois relógios: o contador do EE (o cristal do EE) contra os segundos do relógio do Mechacon (um cristal de relógio
     * separado), e a variação do intervalo entre VSyncs medida pelo contador do EE */
    int relogio_medido, relogio_segundos;
    int relogio_ppm;              /* (ciclos medidos / ciclos esperados - 1) em partes por milhão */
    u32 vsync_us_media, vsync_ns_desvio, vsync_us_min, vsync_us_max;
    int vsync_quadros;
    /* a estabilidade sob carga (o modo Geral + deriva): VU0, FPU e RDRAM repetidos; 10 intervalos iguais do período */
#define CARGA_INTERVALOS 10
    int carga_medida, carga_segundos, carga_voltas;
    u32 carga_us_vu0[CARGA_INTERVALOS];          /* o tempo médio de um núcleo da VU0 em cada intervalo */
    int carga_erros[CARGA_INTERVALOS];           /* erros de cálculo ou de memória em cada intervalo */
    int carga_erros_total;
    int carga_temp_ok;                           /* BC11: a temperatura do Mechacon antes e depois da carga (a deriva térmica) */
    int carga_temp_antes_mc, carga_temp_depois_mc;
    /* a referência do cálculo de um console bom do mesmo BIOS e Mechacon (BANCADA/REFERENCIAS.CSV) */
    int ref_tem, ref_vu0_igual, ref_fpu_igual;
    int gravar_referencia;                        /* o técnico marcou "este console é bom" (TRIÂNGULO no destino) */
    /* BC17, o som: a memória do SPU2 testada pelo som_iop.irx (1 = testada; 0 = não; -2 = prazo) e o tom guiado (0 = não
     * tocado, 1 = ouviu só daquele lado, 2 = não ouviu ou ouviu dos dois, 3 = o técnico pulou) */
    int som_ram_resultado;
    u32 som_ram_kb, som_ram_erros, som_ram_primeiro, som_ram_ms;
    int som_esq, som_dir;
    int som_tocou_esq, som_tocou_dir; /* a voz tocando no SPU2 (audsrv_is_adpcm_playing): 1 = sim, 2 = não, 0 = não conferida */
    char som_motivo[80];
    /* BC20, a porta de rede (o DEV9 com o SMAP: a rede embutida dos Slim e o adaptador das FAT). resultado: 0 = não
     * medida, 1 = link no ar, 2 = sem link com o cabo ligado, 3 = o técnico pulou (sem cabo); o MAC lido do chip */
    int rede_resultado, rede_modo, rede_mac_ok;
    u8 rede_mac[6];
    u32 rede_ms;
    char rede_motivo[80];
    /* BC21, o receptor infravermelho embutido: 0 = não medido, 1 = recebeu uma tecla, 2 = nada em 20 s, 3 = pulado,
     * 4 = não se aplica (o modelo não tem o receptor embutido) */
    int ir_resultado;
    u32 ir_tecla;
    char ir_motivo[64];
    /* BC22, as duas portas USB (uma de cada vez): 0 = não medida, 1 = achou o pendrive, 2 = não achou em 15 s, 3 = pulada */
    int usbp_a, usbp_b;
    char usbp_motivo[64];
} BancadaGeral;

extern BancadaGeral g_Geral;
extern int g_VideoTela;
int Sonda_VuPasso(int modo);
int Sonda_ExpansaoPasso(int modo, u32 novos);
int Sonda_SifPasso(int modo);
int Sonda_VibracaoPasso(u32 novos);
int Sonda_VideoPasso(u32 novos);
const char *Bancada_NomeCabo(int c);
void SondasGeral_Reiniciar(void);
int Sonda_CargaPasso(int modo);
/* o leitor de novo depois da carga: as 3 zonas lidas uma vez (us_quente) e comparadas com a 1ª passada */
void Sonda_LeitorQuente(void);
/* a referência do cálculo: lê da pasta grande (ou do cartão) a linha deste BIOS + Mechacon; 1 = achou */
int Bancada_LerReferencia(u32 *vu0, u32 *fpu);
/* as durações medidas das sondas (BANCADA/DURACOES.CSV): lidas no começo, gravadas no fim de cada sessão */
void Bancada_LerDuracoes(u32 *rapido, u32 *geral);
/* os apps de APPS/<pasta>/title.cfg na raiz do aparelho de origem (title= e boot=); devolve quantos */
int Bancada_ListarApps(char nome[][48], char caminho[][160], int max);

/* o estado da fila */
typedef struct {
    int estado[SONDAS];
    u32 ms_estimado[SONDAS];
    u32 ms_medido[SONDAS];
    int modo;
    int atual;                  /* a sonda rodando (-1 = nenhuma) */
    int cancelada;              /* SELECT: a fila parou e o parcial foi salvo */
    u32 inicio_ciclos;
} BancadaFila;

extern BancadaFila g_Fila;

/* nomes */
const char *Bancada_NomeSonda(int s);
const char *Bancada_NomeModo(int m);
const char *Bancada_NomeOrigem(int o);
const char *Bancada_NomeEstado(int e);

/* ---- as sondas: cada uma anda um passo por quadro; devolve 1 quando acabou ---- */
/* o modo muda a extensão (o Rápido mede uma amostra; o Geral, tudo o que estiver livre) */
void Sonda_Ident(void);                 /* bloqueante e curta */
int Sonda_ControlePasso(int modo, u32 botoes_novos);
int Sonda_CartaoPasso(int modo);
int Sonda_RdramPasso(int modo);
int Sonda_ScratchPasso(int modo);
int Sonda_GsPasso(int modo);
int Sonda_LeitorPasso(int modo, u32 botoes_novos);
int Sonda_VarreduraPasso(void);
int Sonda_IopRamPasso(int modo);
int Sonda_SomPasso(int modo, u32 novos);
int Sonda_CartaoTodoPasso(int modo);
int Sonda_RedePasso(int modo, u32 novos);
int Sonda_InfravermelhoPasso(int modo, u32 novos);
int Sonda_PortasUsbPasso(int modo, u32 novos);
int Sonda_BandejaPasso(int modo, u32 novos);
/* o RPC com prazo (sondas.c): cliente = um SifRpcClientData_t ligado; 1 = respondeu, 0 = o envio falhou, -1 = o prazo */
int Bancada_RpcComPrazo(void *cliente, void *tx, int txs, void *rx, int rxs, u32 prazo_ms);
/* BC16: o vídeo (bancada.c): a saída do console está em RGB? a bancada está em 480p? */
int Bancada_VideoSaidaRgb(void);
int Bancada_VideoProgressivo(void);
void Bancada_EsperarGif(void); /* a espera do canal do GIF com prazo (bancada.c) */
int Bancada_IconeCartao(void); /* grava o icon.sys e o ícone na pasta /BANCADA do cartão do slot 1 */
int Bancada_Temperatura(int *mili_c); /* BC11: a temperatura do Mechacon (consulta 0x03/0xEF); 1 = lida */ /* BC10: um pedaço da varredura completa (até ~30 ms por quadro); 1 = acabou */
/* o texto que a sonda quer mostrar agora (uma pergunta ou o que está medindo) */
const char *Sonda_Mensagem(void);
void Sonda_DefinirMensagem(const char *fmt, ...) __attribute__((format(printf, 1, 2)));
/* H7 (a revisão de 14/11): mostra o texto na tela e no log JÁ (desenha um quadro antes de voltar). Para chamar antes de um
 * bloco de comandos S do leitor ou do Mechacon, que bloqueiam o EE sem prazo: se o console travar ali, a tela diz onde.
 * Só de dentro de uma sonda (a tela da fila); nunca dentro de um laço por quadro */
void Bancada_PassoAgora(const char *texto);

/* a origem pelo argv[0] (Fase B2) */
void Bancada_Origem(const char *argv0);

/* o GS: a VRAM ocupada pela tela e pela fonte (o teste de VRAM só mexe no resto) */
void BancadaGs_Reservada(u32 fim_palavras);
/* o laudo da sessão (os sintomas que as medidas apontam, com quem confirmou) */
void Bancada_SintomasDaSessao(BancadaSintomas *s);

/* ---- os testes de memória (também no autoteste) ---- */
/* March C- em n palavras de 32 bits; devolve os erros e o primeiro endereço com erro */
int Bancada_MarchC(volatile u32 *p, u32 n, u32 *primeiro);
/* CRC32 (o polinômio 0xEDB88320 do zlib/PNG) */
u32 Bancada_Crc32(u32 crc, const void *dados, u32 n);

/* ---- o relatório (P78 Fase C) ---- */
enum { DESTINO_CARTAO = 0, DESTINO_PENDRIVE, DESTINO_OS_DOIS };
const char *Bancada_NomeDestino(int d);
/* o destino padrão pela origem: "Os dois" quando a origem é gravável; senão só o cartão */
int Bancada_DestinoPadrao(void);
/* a pasta grande (pendrive/HD/host) conforme a origem: "mass:/OPL/BANCADA" ou "mass:/BANCADA"; "" = sem pasta */
const char *Bancada_PastaGrande(void);
/* BC12: a velocidade do pendrive (4 MB gravados, lidos e conferidos em BANCADA/VELOCIDADE.TMP); 1 = medida, 0 = sem
 * pendrive gravável, -1 = havia pendrive e a gravação ou a leitura falhou */
int Bancada_VelocidadePendrive(u32 *kbs_grava, u32 *kbs_le, int *blocos_errados);
/* grava a sessão (sincrono): devolve 1 se ao menos um destino recebeu tudo; texto com o que ficou onde */
int Bancada_Salvar(int destino, char *resumo, int max);

/* a ficha do console (BC8, bancada_console.c): o modelo, a série, FAT ou Slim, a região, o vídeo, a data da BIOS */
typedef struct {
    int numero;                 /* 90006 (do "SCPH-90006"); -1 = o modelo não foi lido */
    int sufixo;                 /* os 2 últimos dígitos (a região de venda); -1 = sem modelo */
    int serie;                  /* 90000; 0 = série sem tabela */
    const char *tipo;           /* "FAT" ou "Slim"; NULL = não identificado */
    int tipo_pela_familia;      /* 1 = o tipo veio da família (sem o modelo) */
    const char *lancamento, *nota;
    const char *regiao_modelo;  /* pelo sufixo; NULL = sufixo sem tabela */
    const char *regiao_bios;    /* pela letra do ROMVER; NULL = letra sem tabela */
    char letra_bios;
    char data_bios[12];         /* "2008-02-20" */
    const char *video;          /* "NTSC (60 Hz)" ou "PAL (50 Hz)" pelo graph_get_region; NULL = não lido */
    int vsync_mhz;              /* a frequência medida do VSync em milésimos de Hz (0 = não medida) */
} BancadaConsoleFicha;
void Bancada_ConsoleTexto(char *b, int cap, int *p);
void Bancada_ConsoleResumo(char *out, int max);
int Bancada_TesteConsole(char *msg, int max);
/* uma fila nova: o próximo Bancada_Salvar abre uma sessão nova (antes disso, "salvar de novo" regrava na mesma) */
void Bancada_RelatorioNovaSessao(void);

/* autotestes rodados no começo (o gate) */
int Bancada_TesteMemoria(char *msg, int max);
int Bancada_TesteCrc(char *msg, int max);
int Bancada_TesteOrigem(char *msg, int max);

#endif
