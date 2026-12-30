/*
 * O painel de diagnóstico da ISO de teste do console (SÓ do jogo de teste: o Ps2TesteConsole do Studio copia este arquivo
 * para projects_ps2/TesteConsole/src e remenda a cópia do main.c, do mundo.c e do mundo.h; a engine em engines/ps2 não
 * tem nada disto). Mostra, à direita da tela, a contagem dos autotestes, um código curto por falha, o estado ao vivo do
 * console e as chaves de teste (segurando Select):
 *   Select + Quadrado  : o skin do personagem no EE em vez da VU1
 *   Select + Triângulo : o personagem sem textura
 *   Select + Bola      : o personagem inteiro pelo recorte do EE (sem a VU1)
 * (a troca Select + X, uma tela ou duas, provou no console que o bloco preto era a tela única: desde 2026-10-14 a
 * engine usa sempre duas telas)
 * Cada troca vai para o registro (PS2ENGINE:DIAGCHAVE) e aparece no painel. A tabela dos códigos está em
 * docs/ps2/TESTE_NO_CONSOLE.md.
 */
#ifndef PS2_DIAGNOSTICO_H
#define PS2_DIAGNOSTICO_H

#include <tamtypes.h>
#include <draw.h>

/* as chaves de teste (o mundo.c remendado lê) e o que o personagem usou no último quadro (o mundo.c remendado escreve) */
extern int g_DiagSkinEE, g_DiagSemTex, g_DiagPersEE;
extern int g_DiagVuJog, g_DiagSkinVu;

/* Cada linha do registro passa por aqui (conta OK/FAIL/SKIP e guarda o código de cada falha). */
void Diag_Linha(const char *linha);
/* Uma vez por quadro, antes do Mundo_Atualizar: as chaves (com Select apertado, os botões não vão para o jogo) e o painel.
 * mundo é o Mundo* do jogo. Devolve os botões que seguem para o jogo. */
u32 Diag_Quadro(void *mundo, u32 botoes, int quadro);
/* Liga o painel (o Log do jogo, para as linhas DIAG e DIAGCHAVE). */
void Diag_Iniciar(void (*log)(const char *fmt, ...));

#endif
