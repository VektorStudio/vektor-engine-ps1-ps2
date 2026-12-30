/*
 * A pose ao vivo (a captura do celular no personagem do jogo; aval de 2026-10-17, a opção 1 da
 * docs/ps2/ANALISE_CAPTURA_AO_VIVO.md). Só nos builds de teste (PS2_FPS, o mesmo do FPS na tela; FPS=nao, a ISO final,
 * tira tudo): o Studio recebe os 32 pontos do celular, faz as matrizes dos ossos do personagem e grava
 * host:pose_ao_vivo.bin; o jogo lê esse arquivo a cada 4 quadros e põe a pose nos ossos no lugar do clipe.
 *
 * O arquivo (little-endian, o Ps2PoseAoVivo do C#):
 *   0  "POSV"
 *   4  int   a versão (1)
 *   8  u32   o número de sequência (muda a cada pose nova)
 *   12 int   os ossos (tem de ser igual aos do personagem do jogo)
 *   16 float o tempo da pose no celular (segundos)
 *   20 12 bytes zerados
 *   32 os ossos x 12 floats: a matriz de cada osso em 3 linhas de 4 (a mesma de g_PersIa.mat: leva o vértice do espaço
 *      de ligação direto para o espaço do jogo, em volta dos pés, sem o giro do corpo)
 *
 * Sem o arquivo, o jogo procura 1 vez por segundo e usa os clipes. Com o arquivo, a pose vale enquanto o número de
 * sequência muda; parado por 3 segundos (o Studio fechou sem apagar), os clipes voltam.
 */
#ifndef PS2_POSE_AO_VIVO_H
#define PS2_POSE_AO_VIVO_H

#define POSEVIVO_ARQ "host:pose_ao_vivo.bin"
#define POSEVIVO_CABECALHO 32
#define POSEVIVO_MAX_OSSOS 128 /* o PERS_MAX_OSSOS */
#define POSEVIVO_A_CADA 4       /* com o arquivo: lê a cada 4 quadros (o celular manda ~15 poses por segundo) */
#define POSEVIVO_PROCURA 60     /* sem o arquivo: procura 1 vez por segundo */
#define POSEVIVO_VALIDADE 180   /* quadros sem pose nova até os clipes voltarem (3 s) */

#ifdef PS2_FPS
/* Uma volta do laço do jogo. Devolve 2 no quadro em que achou o arquivo (antes não tinha), 1 se leu, 0 se não leu. */
int PoseAoVivo_Quadro(void);
/* Lê um arquivo de pose: 1 = pose nova, 0 = a mesma de antes (a sequência igual), -1 = não abre, -2 = o cabeçalho
 * errado, -3 = o tamanho errado. */
int PoseAoVivo_Ler(const char *arq);
/* Põe a pose nos n ossos (a mistura com a de antes, para o movimento de ~15 por segundo não andar aos saltos). 1 = pôs;
 * 0 = sem pose valendo (sem arquivo, outro número de ossos ou parada há mais de 3 s). */
int PoseAoVivo_Aplicar(float (*ossos)[12], int n);
/* Esquece a pose e o arquivo (o autoteste). */
void PoseAoVivo_Zerar(void);
/* Os ossos da última pose lida (0 = nenhuma). */
int PoseAoVivo_Ossos(void);
/* Passa quadros sem ler o arquivo (o autoteste da pose parada). */
void PoseAoVivo_Passar(int quadros);
#else
static inline int PoseAoVivo_Ossos(void) { return 0; }
static inline int PoseAoVivo_Quadro(void) { return 0; }
static inline int PoseAoVivo_Aplicar(float (*ossos)[12], int n)
{
    (void)ossos;
    (void)n;
    return 0;
}
#endif

#endif
