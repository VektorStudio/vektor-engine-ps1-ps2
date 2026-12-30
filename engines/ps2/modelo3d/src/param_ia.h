/*
 * CP1 (03/12/2026): os parâmetros do jogo (o parametros.json do projeto). O ps1cli gera o param_ia.c com o bloco no formato
 * do ParametrosDoJogo.cs ("PRM1", a versão, os ids, o global e as salas em float, o nome de cada sala em 16 bytes);
 * g_ParamBlocoTam 0 = o projeto não tem parâmetros (o jogo fica com os padrões). Quem lê é o Jogador_Param* (jogador.h).
 */
#ifndef PS2_PARAM_IA_H
#define PS2_PARAM_IA_H

extern const unsigned char g_ParamBloco[];
extern const unsigned int g_ParamBlocoTam;

#endif
