/*
 * Música MIDI com instrumentos de SoundFont no jogo de PS2 (código próprio; o FluidSynth não roda no PS2). O Studio
 * (Ps2Musica.cs) lê o MIDI (.mid) e o SoundFont 2 (.sf2) da pasta assets/musica do projeto (ou o FluidR3_GM de
 * tools/soundfonts, se o projeto não tiver um .sf2) e gera src/musica_ia.c: os eventos (no tempo de 48000 amostras por
 * segundo), as zonas dos instrumentos usados (com os geradores do SoundFont nas unidades da especificação), os
 * moduladores (os padrão da especificação e os do arquivo) e as amostras em PCM de 16 bits. Aqui:
 * - o sequenciador anda pelos eventos no tempo certo (nota liga/desliga, programa, controles, pressão do canal, pitch
 *   bend com a faixa do RPN 0; o canal 10 é a bateria, o banco 128 do SoundFont);
 * - cada nota avalia os moduladores da zona (velocidade, nota, controles, pitch bend) somados aos geradores, de novo a
 *   cada controle que muda;
 * - o mixer toca até MUSICA_VOZES vozes: a amostra no tom da nota (nota-raiz, afinação e escala, interpolação linear), o
 *   laço (e o "laço até soltar"), o envelope de volume (atraso, ataque, segura, decai, sustenta, solta, com a escala pela
 *   nota), o envelope de modulação, os dois LFOs (o de modulação e o de vibrato) no tom, no filtro e no volume, o filtro
 *   passa-baixa ressonante, o pan, a classe exclusiva (o chimbal fechado corta o aberto) e o envio ao reverb e ao chorus;
 * - o som sai em 24000 Hz estéreo para o SPU2 pelo audsrv (PCM em fluxo), a cada quadro do jogo.
 */
#ifndef PS2_MUSICA_H
#define PS2_MUSICA_H

#define MUSICA_TAXA 24000 /* a taxa de saída (o audsrv converte para o SPU2) */
#define MUSICA_VOZES 24
#define MUSICA_GENS 61    /* os geradores do SoundFont 2 (0..60) */

typedef struct {
    unsigned int amostra; /* no tempo de 48000 por segundo */
    unsigned char tipo, canal, d1, d2;
} MusicaEvento;

typedef struct {
    int ini, n, taxa; /* em g_MusicaPcm */
} MusicaAmostra;

/* um modulador do SoundFont (8.2 da especificação): valor = quantia x fonte x fonte da quantia (com a transformação) */
typedef struct {
    unsigned short fonte, destino; /* a fonte (índice, CC, direção, polaridade, curva) e o gerador que ele muda */
    short quantia;
    unsigned short fonte_quantia, transformacao;
} MusicaMod;

typedef struct {
    unsigned char programa, nota_min, nota_max, vel_min, vel_max; /* programa 128 = a bateria */
    unsigned char modo;   /* 0 sem laço, 1 laço, 3 laço até soltar a nota */
    unsigned char classe; /* classe exclusiva (0 = nenhuma) */
    unsigned char _livre;
    int amostra, raiz, laco_ini, laco_fim;
    int mod_ini, mod_n;   /* os moduladores da zona em g_MusicaMods */
    short g[MUSICA_GENS]; /* os geradores (instrumento + preset), nas unidades do SoundFont, com os padrões */
} MusicaZona;

#define MUSICA_EV_LIGA 1
#define MUSICA_EV_DESLIGA 2
#define MUSICA_EV_PROGRAMA 3
#define MUSICA_EV_CONTROLE 4
#define MUSICA_EV_PITCH 5
#define MUSICA_EV_FIM 6
#define MUSICA_EV_PRESSAO 7 /* pressão do canal (aftertouch) */

/* uma faixa (item 49i): cada .mid de assets/musica é uma faixa com o nome do arquivo; os eventos dela ficam juntos em
 * g_MusicaEventos (de ev_ini, ev_n deles, o tempo começando do 0 e o último o fim); os instrumentos são de todas */
typedef struct {
    const char *nome;
    int ev_ini, ev_n;
    const unsigned char *ogg; /* a faixa em áudio (item 42a, musica_audio.h): o Ogg Vorbis de 24000 Hz; 0 = a faixa é MIDI */
    int ogg_tam;
    unsigned int compasso; /* F45: um compasso em amostras de 48000 (do andamento e da fórmula do MIDI); 0 = não se sabe */
} MusicaFaixa;

/* a música do projeto (src/musica_ia.c) */
extern const MusicaFaixa g_MusicaFaixas[];
extern const int g_MusicaFaixasCount;
extern const MusicaEvento g_MusicaEventos[];
extern const int g_MusicaEventosCount;
extern const short g_MusicaPcm[];
extern const MusicaAmostra g_MusicaAmostras[];
extern const int g_MusicaAmostrasCount;
extern const MusicaZona g_MusicaZonas[];
extern const int g_MusicaZonasCount;
extern const MusicaMod g_MusicaMods[];
extern const int g_MusicaModsCount;

/* Liga a saída em fluxo do audsrv (carrega o som se ainda não estiver). 1 = pronto. */
int Musica_Iniciar(void);
/* Começa a música do projeto (a primeira faixa; repete no fim se repetir = 1). */
void Musica_Tocar(int repetir);
/* Troca para a faixa n (item 49i): com fade (em quadros de 1/60 s) a que toca abaixa até sumir e a nova sobe do zero;
 * sem fade (0), na hora. 0 = a faixa não existe. */
int Musica_TocarFaixa(int n, int repetir, int fade);
/* F45: o mesmo, esperando a virada do próximo compasso da faixa MIDI que toca (a de áudio, sem música ou sem o compasso
 * conhecido: na hora). Um pedido novo troca o que esperava. */
int Musica_TocarFaixaNoCompasso(int n, int repetir, int fade);
/* F45: a troca no compasso: o 1º pedido espera a virada, a troca cai num múltiplo do compasso e a faixa sem compasso troca
 * na hora. 1 = certo. */
int Musica_TesteCompasso(char *msg, int max);
/* F32: as 3 camadas da faixa no mesmo tempo (a calma, a tensão, a perseguição), cada uma por uma máscara dos canais MIDI
 * (bit c = canal c); as 3 em 0 desligam. troca_s: o tempo da troca de volume (1 a 2 s); raio_m: a distância em que um
 * inimigo começa a pôr a tensão. */
void Musica_Camadas(unsigned int calma, unsigned int tensao, unsigned int persegue, float troca_s, float raio_m);
/* F32: o raio das camadas (0 = desligadas) */
float Musica_CamadasRaio(void);
/* F32: a ameaça de 0 a 1 (0,5 = a tensão cheia; 1 = a perseguição): o alvo do volume de cada camada */
void Musica_Ameaca(float a);
/* F32: o volume de agora da camada k (0..2) */
float Musica_CamadaVolume(int k);
/* F32: a ameaça de 0 a 1 move os volumes das 3 camadas, suaves no tempo da troca. 1 = certo. */
int Musica_TesteCamadas(char *msg, int max);
/* Para a música (com fade em quadros, ou na hora com 0). */
void Musica_Parar(int fade);
/* A faixa pelo nome (o do arquivo .mid sem a extensão); -1 = não tem. */
int Musica_FaixaPorNome(const char *nome);
/* A faixa que toca (ou a que vai entrar depois do fade); -1 = nenhuma. */
int Musica_Faixa(void);
int Musica_Faixas(void);
const char *Musica_NomeFaixa(int n);
/* O volume da música (0..100, as opções do jogo), na mistura final. */
void Musica_Volume(int pct);
/* 09/11 (a opção mono): 1 = o fluxo (a música, a voz e o ambiente) sai com os dois lados somados ao meio. */
void Musica_Mono(int mono);
/* O volume da cena (0..100: a cinemática abaixa a música, item 49h), vezes o das opções. */
void Musica_VolumeCena(int pct);
/* A cada quadro: gera e manda o som que falta para o audsrv. */
void Musica_Quadro(void);
/* Notas tocadas, o máximo de vozes juntas, o maior nível (0..32767) e os blocos gerados. */
void Musica_Estado(int *notas, int *vozes_max, int *nivel, int *blocos);
/* MUSICATEST: senos de teste no mixer, fora da linha (sem som): o tom das notas, o silêncio no fim, o filtro, o vibrato,
 * o pitch bend com a faixa do RPN, a velocidade, o reverb, a classe exclusiva e o custo do mixer. 1 = OK. */
int Musica_Teste(char *msg, int max);
/* MUSICAFAIXA (item 49i): duas faixas de teste fora da linha: a troca pelo nome, o fade que abaixa a primeira até o zero,
 * a segunda que entra e sobe até o volume cheio, o volume da cena (metade = o nível pela metade) e o parar com fade. */
int Musica_TesteFaixas(char *msg, int max);
/* MUSICAUDIO (item 42a): uma faixa em áudio (o Ogg dado, o lá 440 Hz de 1 s do clipe de teste) tocada pelas faixas: o
 * nível, o tom pelos cruzamentos do zero, o laço que volta ao começo e, sem repetir, o fim. */
/* MUSICACOMBATE (item 50g): a música de combate automática (musica_combate.h) com as duas faixas de teste, fora da
 * linha: a troca com o fade quando um inimigo persegue, a espera sem ninguém, a volta com o fade, o script que manda. */
int Musica_TesteCombate(char *msg, int max);
int Musica_TesteAudio(const unsigned char *ogg, int tamanho, char *msg, int max);
/* Prepara as faixas em áudio do projeto (no carregamento: ~80 ms cada). Devolve quantas (-1 se alguma falhou). */
int Musica_PrepararAudio(char *msg, int max);

#endif
