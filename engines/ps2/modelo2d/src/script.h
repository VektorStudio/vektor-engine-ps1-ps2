/*
 * O Lua do jogo 2D do PS2 (item 51e): o scripts/jogo.lua do projeto (embutido em src/script_jogo.c pelo Studio,
 * Ps2Projeto.GerarScript), numa memória fixa de 512 KB (nada de malloc no laço). O jogo chama iniciar() uma vez e
 * quadro(n) a cada quadro. A tabela PERCURSO do jogo.lua diz por onde a rodada do FPS do gate anda (teste/percurso2d.lua).
 * As funções do ps2 no Lua:
 *   ps2.log(texto)               uma linha "PS2ENGINE:LUA texto" no registro
 *   ps2.fps()                    os quadros do último segundo, o pior quadro dele e o último (em ms)
 *   ps2.fps_mostrar(sim)         o FPS no canto da tela (nos builds de teste ele já vem ligado)
 *   ps2.tempos()                 0, 0, 0, 0 (os tempos do Doutor são da engine 3D; a rodada do percurso pede a função)
 *   ps2.ir(fase, x)              vai para a fase (o nome ou o número, de 1) com o jogador (ou a câmera, na navinha) em x
 *   ps2.fase()                   o nome da fase de agora (ou nil no título)
 *   ps2.estado()                 "titulo", "jogo", "pausa", "fim" ou "vitoria"
 *   ps2.pontos()                 os pontos e as vidas
 *   ps2.jogador()                x, y do jogador (pixels do mapa), ou nil
 *   ps2.apertar(botoes)          botões fingidos neste quadro (o texto com "esq dir cima baixo a b start select")
 */
#ifndef PS2_SCRIPT2D_H
#define PS2_SCRIPT2D_H

#include "nucleo2d.h"

extern const char g_ScriptJogo[];
extern const int g_ScriptJogoTamanho;

typedef void (*ScriptLog)(const char *fmt, ...);

/* liga o Lua e roda o jogo.lua (e o iniciar dele); 0 = sem script ou com erro (já registrado) */
int Script_Iniciar(N2Mundo *m, ScriptLog log);
/* chama o quadro(n) do jogo.lua; devolve os botões que o script apertou (N2B_*) */
unsigned int Script_Quadro(int n);
/* LUATEST: um script de teste com as funções do ps2; 1 = OK */
int Script_Teste(char *msg, int max);

#endif
