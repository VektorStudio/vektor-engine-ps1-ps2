/*
 * O reverb da SPU2 por sala (item 29b do Anexo C, blueprint E). Os modos e a conta da área de trabalho são do libsd do
 * ps2sdk (aberto, AFL-2.0): ROOM, STUDIO 1-3, HALL, SPACE, ECHO, DELAY e PIPE. O EE fala com ele pelo ps2snd.irx (do
 * ps2sdk, embutido no ELF) com um cliente próprio da RPC dele: o cliente do libps2snd só liga ao servidor dentro do
 * sceSdInit, que reiniciaria a SPU2 do audsrv. Aqui não há sceSdInit: só o SetEffectAttr (o modo e a profundidade, no
 * núcleo 1, o das vozes ADPCM do audsrv), a limpeza da área (pelo DMA 0; a música do audsrv usa o 1) e o liga/desliga
 * do efeito no núcleo. As vozes já mandam para o efeito desde o sceSdInit a frio do audsrv (o VMIXEL/R de todas).
 *
 * A área de trabalho fica no topo da RAM de som (até 0x1FFFFF): o maior modo (ECHO e DELAY, 0x1804 * 16 = 98.368
 * bytes) cabe acima de REVERB_RAM_INICIO, e os sons do jogo não passam dali (som.c).
 */
#ifndef PS2_REVERB_H
#define PS2_REVERB_H

#define REVERB_RAM_INICIO (0x200000 - 0x1804 * 16) /* os sons ADPCM ficam abaixo disto */

/* Liga o ps2snd.irx (depois do Som_Iniciar). 1 = pronto. */
int Reverb_Iniciar(void);
/* EF5 (21/11/2026): toca a amostra (o tom e o começo na RAM do SPU2) numa voz do núcleo 1 mesmo ocupada: o roubo de voz */
int Spu2_TocarNaVoz(int voz, int tom, unsigned endereco);
/* VZ6 (28/11/2026): o registrador PITCH de uma voz do núcleo 1: muda (1 = mandou) e lê (-1 sem o ps2snd) */
int Spu2_TomDaVoz(int voz, int tom);
int Spu2_LerTom(int voz);
/* O modo pelo nome ("desligado", "sala", "estudio1", "estudio2", "estudio3", "salao", "espaco", "eco", "atraso", "cano")
 * e a profundidade de 0 a 100. 1 = certo; 0 = o nome não existe ou o ps2snd não está pronto. */
int Reverb_Modo(const char *nome, int profundidade);
int Reverb_Atual(void); /* o modo do libsd (SD_EFFECT_MODE_*) */
/* O nome e a profundidade do último Reverb_Modo que deu certo ("desligado" no começo; o ambiente volta a eles). */
const char *Reverb_Nome(void);
int Reverb_Profundidade(void);
/*
 * O reverb automático pela sala (item 52b). Na troca de sala (Reverb_SalaNova) a escolha fica pendente; quando os objetos
 * da sala nova já viraram caixas de colisão (o quadro seguinte), Reverb_Auto mede a caixa que cabe todas elas e liga o modo
 * pelo volume: as mesmas faixas do PS1 (SpuReverbPresets.FaixasAuto do Studio: até 40 m³ "estudio1", até 150 "sala", até
 * 500 "estudio2", até 1.500 "estudio3", até 6.000 "salao", mais que isso "espaco"; os modos de sala do libsd na ordem do
 * tamanho da área de trabalho), na profundidade REVERB_AUTO_PROF. As faixas são escolha da engine, não valor de hardware.
 * A escolha à mão vale mais: o ps2.reverb no entrar_sala (Reverb_MarcarManual) cancela o automático daquela sala.
 */
#define REVERB_AUTO_PROF 40 /* a mesma profundidade padrão do ps2.reverb */
void Reverb_SalaNova(void);
void Reverb_MarcarManual(void);
int Reverb_AutoPendente(void);
/* caixas = n caixas de 6 floats (min x, y, z; max x, y, z). Liga o modo e devolve o nome; volume = os m³ medidos. */
const char *Reverb_Auto(const float *caixas, int n, float *volume);
/* REVERBAUTO: a sala de 3 x 3 x 3 m pega "estudio1", a de 8 x 8 x 3 "estudio2", a de 20 x 20 x 8 "salao" e a de 60 x 60 x 20
 * "espaco" (pelas caixas das paredes), o modo ligado lido de volta do libsd; e a escolha à mão não é trocada. 1 = certo. */
int Reverb_TesteAuto(char *msg, int max);
/* REVERBTEST: o salão a 50% lido de volta (o modo e a profundidade guardados no libsd, o efeito ligado no núcleo 1, a
 * área no topo da RAM pela tabela do libsd), depois desligado. 1 = certo, -1 = o ps2snd não carregou. */
int Reverb_Teste(char *msg, int max);

/* Interpolacao automatica de reverb por zonas ao cruzar portas/corredores (evita estalo na SPU2) */
#define REVERB_ZONAS_MAX 12
void ReverbZona_Limpar(void);
int  ReverbZona_Adicionar(float min_x, float min_y, float min_z, float max_x, float max_y, float max_z,
                          const char *modo, int profundidade, float borda);
/* Atualiza suavemente a profundidade conforme a distancia ate a zona ativa. Devolve a profundidade interpolada (0..100). */
int  ReverbZona_Atualizar(float px, float py, float pz, float dt, char *modo_ativo, int modo_max);
int  ReverbZona_Ativas(void);
int  Reverb_TesteZonas(char *msg, int max);

#endif
