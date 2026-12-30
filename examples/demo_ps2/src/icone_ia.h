/*
 * O ícone 3D do save no navegador do cartão da BIOS (src/icone_ia.c, gerado pelo Ps2Icone do Studio a partir do personagem
 * do projeto, ou um cubo): o arquivo JOGO.ICN inteiro e o título do icon.sys em Shift-JIS de largura cheia (68 bytes, a
 * 1ª linha até g_IconeQuebra bytes). O cartao.c grava os dois na pasta do save.
 */
#ifndef PS2_ICONE_IA_H
#define PS2_ICONE_IA_H

extern const int g_IconeIcnTam;
extern const unsigned char g_IconeIcn[];
extern const unsigned char g_IconeTitulo[68];
extern const int g_IconeQuebra;
/* o nome do jogo na tela de título (o "nome" do ps2projeto.json, em maiúsculas, em UTF-8) */
extern const char g_TituloJogo[];
/* o ícone de apagar (item 40d): o APAGAR.ICN, o mesmo modelo em cinza (o "triste"); 0 = sem ele (o icon.sys usa o JOGO.ICN) */
extern const int g_IconeApagarTam;
extern const unsigned char g_IconeApagar[];

#endif
