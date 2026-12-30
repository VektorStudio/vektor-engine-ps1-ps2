/*
 * As câmeras por zona e em trilho (item 26c da fila do documento mestre, o grupo B do blueprint).
 * Sem zona, a câmera é a de sempre: segue o jogador por trás (o yaw e a distância do L1/R1/L2/R2). Cada zona é uma caixa
 * no mundo; com o jogador dentro, a câmera passa para o modo dela:
 *   - fixa: parada num ponto, virada para o jogador (a câmera de canto);
 *   - trilho: anda por uma curva (Catmull-Rom pelos pontos dados) no ponto mais perto do jogador e olha para ele.
 * Na troca de modo a câmera desliza (a posição e o alvo se aproximam 15% por quadro), sem pular. As zonas são da sala:
 * somem na troca de sala. O direcional anda em relação à câmera do momento.
 */
#ifndef PS2_CAMERA_H
#define PS2_CAMERA_H

#include <tamtypes.h>
#include "jogador.h"

#define CAMERA_ZONAS 16
#define CAMERA_PONTOS 16

enum { CAMERA_SEGUE, CAMERA_FIXA, CAMERA_TRILHO, CAMERA_LUTA, CAMERA_FUNDO, CAMERA_PRIMEIRA };

/* HE18 (22/11/2026): a primeira pessoa. Ligada (altura > 0, em metros acima dos pés), a câmera que segue vira os olhos
 * do jogador: em j + (0, altura, 0), com o yaw do jogo e o pitch dado (radianos, + olha para cima, limitado a
 * ±CAMERA_PITCH_MAX); o jogador não é desenhado (mundo.c). As zonas fixas, de trilho, de fundo e a luta continuam valendo
 * por cima dela. 0 = desliga (a terceira pessoa de sempre). */
#define CAMERA_PITCH_MAX 1.4835299f /* 85 graus */
void Camera_PrimeiraPessoa(float altura);
float Camera_PrimeiraAltura(void);
void Camera_Pitch(float pitch);
int Camera_TestePrimeira(char *msg, int max);

/* RV1 (08/12/2026): a câmera sobre o ombro. Ligada (distancia > 0), a câmera que segue fica distancia metros atrás do
 * jogador, altura metros acima dos pés e lado metros para a direita da vista (negativo = o ombro esquerdo), com o yaw do
 * jogo e o pitch do Camera_Pitch; o braço (Camera_Braco) encolhe na parede sem mudar para onde ela olha. As zonas e a
 * primeira pessoa valem por cima. distancia 0 = desliga. */
void Camera_Ombro(float distancia, float altura, float lado);
int Camera_OmbroLigada(void);
/* RV1: o laser da mira. O ponto para onde a câmera (pos, rot) aponta, até max metros, pelo raio contra o mundo
 * (raio(de, dir, max, normal): a distância até a 1ª caixa ou < 0); depois, da origem (o cano) até esse ponto, o 1º
 * colisor no caminho. Devolve a distância da origem ao ponto e diz em bateu (pode ser 0) se ele está num colisor. */
float Camera_Laser(const float *pos, const float *rot, const float *origem, float max,
                   float (*raio)(const float *de, const float *dir, float max, float *normal), float *ponto, int *bateu);
int Camera_TesteOmbro(char *msg, int max);

/* HE17 (22/11/2026): a zona do fundo pré-renderizado (fundo.c): a câmera parada em pos, olhando para alvo (não para o
 * jogador), e entra cortando, sem deslizar (a imagem só vale na pose exata). fundo = o id do fundo.c. 0 = não cabe.
 * Camera_FundoAtual: o fundo da zona em que a câmera está agora, ou -1. */
int Camera_FundoZona(const float *min, const float *max, const float *pos, const float *alvo, int fundo);
int Camera_FundoAtual(void);

/* Uma zona fixa (a câmera em ponto) ou de trilho (n pontos x, y, z). 0 = não cabe. */
int Camera_Fixa(const float *min, const float *max, const float *ponto);
int Camera_Trilho(const float *min, const float *max, const float *pontos, int n);
void Camera_Limpar(void);
/* A câmera do quadro: o jogador em j (x, y, z), o yaw e a distância da câmera que segue. Sai a posição e a rotação
 * (pitch, yaw, 0) para o create_world_view, e o modo; yaw_efetivo = para onde a câmera olha (o direcional). */
int Camera_Calcular(const float *j, float yaw, float distancia, float *pos, float *rot, float *yaw_efetivo);
/* A rotação (pitch, yaw) que olha de olho para alvo, na convenção do create_world_view da engine. */
void Camera_Olhar(const float *olho, const float *alvo, float *pitch, float *yaw);
/* CAMERATEST: sem zona, a mesma câmera de antes; na zona fixa, parada no ponto e olhando para o jogador (o jogador no
 * eixo da vista pela world_view de verdade); no trilho reto, a câmera no ponto do trilho mais perto do jogador; a troca
 * desliza e chega. 1 = certo. */
/* a câmera que segue não entra no chão (DT-110): abaixo de chao + 0,5 m ela sobe até lá e vira para o jogador */
void Camera_AcimaDoChao(float *pos, float *rot, const float *j, float chao);
int Camera_Teste(char *msg, int max);

/* ------------------------------------------------------------------ item 52d (2.7): a câmera que segue, melhor
 * - o amortecimento e o olhar adiante: a câmera segue um ponto que corre atrás do jogador (amortecimento: a fração que
 *   fica por quadro, 0 = presa nele, até 0,95) e vai à frente dele pela velocidade (adiante: segundos, até 1,5; no máximo
 *   2,5 m). O enquadramento é o de sempre (a mesma altura, distância e inclinação), só o ponto muda. 0 e 0 = a câmera de
 *   antes, exata (o padrão). Um salto de mais de 5 m (troca de sala) não desliza: a câmera vai junto.
 * - o braço que encosta na parede: do pivô (1,5 m acima dos pés) até a câmera, a 1ª caixa do mundo que o braço cruza
 *   (aumentada de CAMERA_FOLGA_PAREDE) encurta o braço na hora; quando a parede sai, ele volta a crescer 5% por quadro. A
 *   câmera vira para o jogador. Desligado por padrão.
 * - o tremor por "trauma": cada golpe soma trauma (até 1), que cai 1 por segundo; o tremor é trauma² em senos de
 *   frequências diferentes (o giro, a inclinação, o rolar e a altura). Sem trauma, nada muda.
 * - o modo foto (na pausa): a câmera solta pelo direcional (andar), L1/R1 (virar), L2/R2 (descer e subir) e
 *   Quadrado/Círculo (olhar para cima e para baixo), até CAMERA_FOTO_RAIO do jogador e acima do chão. O jogo fica parado. */
#define CAMERA_FOLGA_PAREDE 0.2f
#define CAMERA_FOTO_RAIO 12.0f
void Camera_Suave(float amortecimento, float adiante);
void Camera_Parede(int ligar);
/* O braço contra as n caixas: pos e rot da câmera que segue entram e saem; j = os pés do jogador. Devolve a fração do
 * braço que ficou (1 = inteiro: pos e rot não mudam). */
float Camera_Braco(float *pos, float *rot, const float *j, const Caixa *caixas, int n);
void Camera_Tremor(float quanto);
float Camera_Trauma(void);
/* Um quadro do tremor na câmera pronta (depois de tudo): aplica e decai. */
void Camera_TremorQuadro(float *pos, float *rot);
void Camera_FotoComecar(const float *pos, const float *rot);
void Camera_FotoPosicao(float *pos); /* onde a câmera solta está */
/* Um quadro do modo foto com os botões segurados: a câmera solta sai em pos e rot; j = os pés do jogador, chao = o chão
 * embaixo da câmera. */
void Camera_FotoQuadro(u32 botoes, const float *j, float chao, float *pos, float *rot);
/* SUAVETEST: o amortecimento (desliza e chega na câmera exata), o olhar adiante (vai à frente da velocidade), o salto
 * de sala (não desliza) e o tremor (para no máximo, treme, volta a zero em 1 s e então a câmera é exata). 1 = OK. */
int Camera_TesteSuave(char *msg, int max);
/* BRACOTEST: numa sala de 4 paredes, de vários pontos e em 36 giros, o braço nunca fica do outro lado de uma parede nem
 * fora da sala; sem parede no caminho nada muda; ele volta a crescer aos poucos; desligado, nada muda. 1 = OK. */
int Camera_TesteBraco(char *msg, int max);
/* FOTOTEST (a câmera): anda para a frente, não passa do raio nem do chão. 1 = OK. */
int Camera_TesteFoto(char *msg, int max);

/* ------------------------------------------------------------------ item 55, E2: a câmera lateral da luta 2.5D
 * Ligada, ela manda (no lugar da que segue e das zonas): fica de lado para o plano da luta (o z dos lutadores), no meio
 * deles, e afasta ou chega pela distância entre eles para todos caberem na tela (a margem em metros em volta dos corpos),
 * entre dist_min e dist_max; altura = quanto acima do meio ela fica (olha um pouco para baixo); frente = +1 a câmera em z
 * menor que o plano, olhando para +z (-1, do outro lado). Desliza como as outras (15% por quadro). Os alvos são os pés dos
 * lutadores (o lutador.c põe a cada quadro); a escala é a da tela (os pixels por metro a 1 m, a view_screen do mundo). */
#define CAMERA_LUTA_ALVOS 8
#define CAMERA_LUTA_ALTURA_CORPO 1.9f /* metros acima dos pés que têm de caber */
void Camera_Luta(int ligar, float dist_min, float dist_max, float margem, float altura, int frente);
int Camera_LutaLigada(void);
void Camera_LutaEscala(float px_por_m_x, float px_por_m_y);
void Camera_LutaAlvos(const float (*pes)[3], int n);
/* Onde a câmera da luta quer ficar com estes alvos (sem deslizar): a posição e o ponto para onde olha. 0 = sem alvos.
 * Fica fora do static de propósito (AEC2): static, o GCC a põe em linha e acusa o luta_pos "maybe-uninitialized". */
int Camera_LutaQuer(float *pos, float *alvo);
/* CAMERALUTA: com a tela do jogo (a view_screen), 2 e 4 lutadores perto, longe, no ar e nas pontas da arena: depois de
 * deslizar, os pés e as cabeças de todos dentro da tela (com folga), a câmera afasta quando eles se afastam, fica entre os
 * limites e de lado para o plano. 1 = OK. */
int Camera_TesteLuta(const float *view_screen, char *msg, int max);

/* ------------------------------------------------------------------ Lock-On, Tremor Direcional, Curva Analógico & Game Feel
 * Zero malloc, zero double, pronto para FPS/TPS/Action-RPG modernos no PS2. */
#define GAMEFEEL_MAX_ACOES 8

void  Camera_LockOn(const float *alvo, float altura_alvo);
void  Camera_LockOff(void);
int   Camera_LockAtivo(void);
int   Camera_LockAplicar(const float *pos_cam, float *rot, float suavizacao);

void  Camera_TremorDirecional(float dx, float dy, float dz, float forca);
void  Camera_TremorDirQuadro(float *pos, float *rot);

/* Mapeamento exponencial sem powf: deadzone remapeado para 0..1, expoente 1.0..3.0 (padrão 2.0 = quadrático) */
float Camera_CurvaAnalogico(float eixo, float zona_morta, float expoente, float sensibilidade);

/* Hitstop (freeze-frames de impacto) */
void  GameFeel_Hitstop(int quadros);
int   GameFeel_HitstopPasso(void);
int   GameFeel_EmHitstop(void);

/* Input Buffering (lembra botão apertado alguns quadros antes de a ação ficar disponível) */
void  GameFeel_BufferMarcar(int acao, int quadros);
int   GameFeel_BufferConsumir(int acao);
void  GameFeel_BufferPasso(void);

/* Coyote Time (permite pular poucos quadros após sair de uma borda) */
void  GameFeel_CoyoteAtualizar(int no_chao, int janela_quadros);
int   GameFeel_PodePular(int no_chao);
void  GameFeel_CoyoteConsumir(void);

void  GameFeel_Limpar(void);
int   GameFeel_Teste(char *msg, int max);

#endif
