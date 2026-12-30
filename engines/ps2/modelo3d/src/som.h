/*
 * Som do jogo de PS2: o SPU2 pelo audsrv do ps2sdk (módulo aberto do IOP, AFL-2.0), o equivalente aberto ao "ADX" das
 * bibliotecas comerciais. Os sons são ADPCM do SPU (o mesmo corpo do VAG que a Produção IA gera), com o cabeçalho
 * "APCM" de 16 bytes do audsrv; a tabela vem de src/sons_ia.c, gerado a cada build (Ps2Projeto.GerarSons).
 */
#ifndef PS2_SOM_H
#define PS2_SOM_H

#define SONS_MAX 64 /* sons no jogo (o Ps2Projeto.MaxSons do Studio) */

typedef struct {
    const char *nome;            /* "objeto/fala" */
    const unsigned char *dados;  /* cabeçalho APCM (16 bytes) + blocos ADPCM de 16 bytes */
    int tamanho;                 /* em bytes, com o cabeçalho */
    int taxa;                    /* amostras por segundo */
    int amostras;
} Ps2SomIa;

extern const Ps2SomIa g_SonsIa[];      /* os embutidos no ELF (src/sons_ia.c) */
extern const int g_SonsIaCount;
extern const Ps2SomIa *g_Sons;         /* os que o jogo usa: os embutidos ou os do pacote do disco (pacote.c) */
extern int g_SonsCount;

/* Carrega no IOP o libsd e o audsrv (os dois embutidos no ELF) e liga o ADPCM. 1 = pronto. */
int Som_Iniciar(void);
/* Manda os sons da tabela para a RAM do SPU2. Devolve quantos foram; bytes = RAM de som usada. */
int Som_Carregar(int *bytes);
/* Toca o som (índice da tabela) num canal livre, no volume 0..100. Devolve o canal ou < 0. */
int Som_Tocar(int som, int volume);
/* F33 (04/12/2026): a prioridade do próximo Som_Tocar (volta à padrão depois dele). Com as vozes cheias, o som novo toma a
 * voz de menor prioridade e, nela, a mais baixa; nunca uma de prioridade maior. */
enum { SOM_PRIO_AMBIENTE = 0, SOM_PRIO_INIMIGO = 1, SOM_PRIO_JOGADOR = 2, SOM_PRIO_INTERFACE = 3, SOM_PRIO_PADRAO = SOM_PRIO_INIMIGO };
void Som_Prioridade(int prio);
/* a voz que o som novo (volume, prioridade p) toma entre as n (a 0 fica fora); -1 = nenhuma */
int Som_EscolherRoubo(const int *vol, const unsigned char *prio, int n, int volume, int p);
/* PRIOSOMTEST (F33): a escolha da voz roubada pela prioridade, sem o SPU2. 1 = ok */
int Som_TestePrioridade(char *msg, int max);
/* O volume geral dos efeitos (0..100, as opções do jogo): multiplica o volume de cada Som_Tocar. */
void Som_VolumeGeral(int pct);
/* VZ6: cada Som_Tocar sorteia o tom entre -1 e +1 semitom (ligado no começo; 0 desliga, como para a fala) */
void Som_VariarTom(int ligado);
/* DT-482 (o P28 do PS1): o Doppler dos sons com lugar, desligado por padrão. A cada Som_Quadro3d o tom da voz que toca
 * vira tom * Som_DopplerFator(v), v = os metros por segundo que a distância à câmera encurtou (pelo ps2snd.irx, o
 * mesmo pedido do VZ6). No Lua: ps2.doppler(true). */
void Som_Doppler(int ligar);
float Som_DopplerFator(float v);
int Som_TesteDoppler(char *msg, int max);
/* 1 enquanto o canal ainda toca aquele som. */
int Som_Tocando(int canal, int som);
/* F12: as vozes tocando agora (24 consultas ao audsrv: só para o monitor) */
int Som_VozesAtivas(void);
/* F12: os bytes dos sons na RAM do SPU2 e o espaço deles (até a área do reverb) */
void Som_Ram(unsigned *usada, unsigned *total);
/* A mensagem do último erro do audsrv. */
/* O formato do fluxo de som em PCM de 16 bits do audsrv (a música e o som dos vídeos usam o mesmo fluxo): troca só
 * quando muda. 1 = ok. */
int Som_FormatoFluxo(int taxa, int canais);
/* O fluxo foi parado (audsrv_stop_audio, ex.: o fim do som de um vídeo): o próximo Som_FormatoFluxo manda o formato de
 * novo mesmo igual, o que religa o fluxo no audsrv (sem isso, o fluxo não esvazia e a música fica muda). */
void Som_FluxoParado(void);
const char *Som_Erro(void);
/* O som 3D (item 29a, som3d.h): toca o som num ponto do mundo (x, y, z) com o alcance em metros; o volume e o lado são
 * refeitos a cada quadro pela câmera (Som_Quadro3d, com a world_view do quadro). Som_Mover3d muda o ponto de um canal
 * que ainda toca (o carro passando). Devolve o canal ou < 0. */
int Som_Tocar3d(int som, int volume, const float *pos, float alcance, const float *vista);
/* F7: o som 3D com a vista do último Som_Quadro3d e o alcance padrão (quem toca não tem a câmera: os sons do clipe) */
int Som_Tocar3dAqui(int som, int volume, const float *pos);
/* F7: o tom extra (centésimos de semitom) dos próximos toques; 0 volta ao normal */
void Som_TomExtra(int cents);
void Som_Mover3d(int canal, const float *pos);
/* A identidade do toque para o Lua (regra 84 da conferência): o canal mais a geração dele; Som_CanalDe devolve o canal
 * só se ele ainda é o mesmo toque (o pedido velho não mexe no som novo do mesmo canal), senão -1. */
int Som_Identidade(int canal);
int Som_CanalDe(int id);
void Som_Quadro3d(const float *vista);
/* O ponto do mundo no espaço da câmera (vista = a world_view do libmath3d: saída = entrada * M). */
void Som_NaVista(const float *vista, const float *pos, float *v);
/*
 * O som atrás da parede (item 52b): a cada quadro, Som_Quadro3d lança até SOM_RAIOS_QUADRO raios (um por canal com
 * posição, em rodízio) entre a câmera e o som, pela função do mundo (as caixas de colisão pela octree: Mundo_Linha). Com a
 * parede no meio, o volume do canal vai para SOM_ABAFADO do normal, aos poucos (um quarto do caminho por quadro, para não
 * estalar); sem parede, volta. O SPU2 não tem filtro por voz (o audsrv só muda o volume e o lado), então é só o volume.
 * SOM_ABAFADO é escolha da engine (uns 8 dB a menos), não valor de hardware. O custo de cada raio é medido (cpu_ticks).
 */
#define SOM_RAIOS_QUADRO 4
#define SOM_ABAFADO 0.4f
/*
 * O abafado mais grave (DT-181): como o SPU2 não filtra por voz, o build grava uma CÓPIA do som com o passa-baixa
 * ("sonsAbafados" no ps2projeto.json; na tabela, "<nome>~"). Se o 1º raio do Som_Tocar3d acha parede e o som tem a
 * cópia, o canal toca a cópia (com o SOM_ABAFADO de volume, como sempre). Os pontos de ambiente já filtram no mix do
 * processador (ambiente.c) e não precisam da cópia.
 */
/* ABAFADOSOM: com o oclusor de teste (sempre parede / nunca parede), o som com a cópia toca a cópia atrás da parede e o
 * som à vista. 1 = passou, 0 = falhou, -1 = nenhum som tem a cópia. */
int Som_TesteAbafado(char *msg, int max);
/* livre(de, ate) = 1 se a linha está livre, 0 se há parede no meio; NULL desliga. */
void Som_Oclusor(int (*livre)(const float *de, const float *ate));
/* Oclusor acústico gradual (AbafaSom + multi-parede): ganho_fn(de, ate, &paredes) devolve ganho em [0.10..1.0]. */
void Som_OclusorGradual(float (*ganho_fn)(const float *de, const float *ate, int *paredes));
/* Avalia oclusão acústica gradual entre dois pontos (medindo e contando o raio). Devolve ganho em [0.10..1.0]. */
float Som_OclusaoLinha(const float *de, const float *ate, int *paredes);
/* OCLUSAOREAL: valida oclusão gradual ponderada multi-parede (transparente=1.0, madeira~0.65, concreto~0.40, 2 paredes~0.16) e zero malloc. */
int Som_TesteOclusaoReal(char *msg, int max);
/* A posição da câmera no mundo pela world_view (a vista é um giro com a posição: a câmera = -t · Rᵀ). */
void Som_CameraDaVista(const float *vista, float *cam);
/* O volume e o lado de um som com o ganho da parede (1 = à vista, SOM_ABAFADO = atrás da parede). */
void Som_Volume3d(const float *vista, const float *pos, float alcance, int volume, float ganho, int *vol, int *pan);
/* O limite do quadro é dividido com os pontos de ambiente (ambiente.c, misturados no EE: lá o som atrás da parede também
 * passa por um filtro passa-baixa). Som_PedirRaio: 1 = ainda há raio neste quadro (e gasta um). Som_Linha: o raio (medido
 * e contado): 1 livre, 0 parede, -1 sem a função do mundo. */
int Som_PedirRaio(void);
int Som_Linha(const float *de, const float *ate);
/* Os raios desde o começo, os que acharam parede, o pior e a soma dos ciclos do EE (294,912 MHz) de um raio. */
void Som_Raios(int *raios, int *abafados, unsigned *pior, unsigned long long *soma);
/* SPU2CHEIO (item 48f): as vozes de ADPCM do audsrv pedidas uma por quadro (no volume 0) até acabarem, com a música em
 * fluxo e o reverb ligados: cada uma num canal diferente, pelo menos SOM_VOZES_MIN e no máximo 24 juntas (algum som do
 * jogo pode estar num canal), a seguinte recusada como o audsrv documenta (-AUDSRV_ERR_NO_MORE_CHANNELS); e os sons na
 * RAM do SPU2 entre 0x5010 e a área do reverb (REVERB_RAM_INICIO), sem um encostar no outro. 1 = certo, 0 = falhou,
 * -1 = sem sons. Som_TesteVozesComecar liga (-1 sem sons), Som_TesteVozesPasso pede uma voz (um por quadro) e
 * Som_TesteVozes confere. */
#define SOM_VOZES_MIN 20
int Som_TesteVozesComecar(void);
void Som_TesteVozesPasso(void);
int Som_TesteVozes(char *msg, int max);

#endif
