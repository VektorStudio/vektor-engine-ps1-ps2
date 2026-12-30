/*
 * O caderno do jogador (o porte do caderno e do mapa do PS1; reescrito pelo Claude Code em 08/11/2026, regra 18):
 *   - as notas achadas (o número, o título e o texto), na ordem em que foram achadas;
 *   - as salas já vistas (o número da sala, o hash do nome);
 *   - o mapa: as caixas do mundo vistas de cima, encaixadas num retângulo da tela (para a camada 2D desenhar).
 * O arquivo do cartão (CADERNO.BIN): "CAD2", u16 notas, u16 salas, as notas (u16 número, u8 tamanho do título,
 * u16 tamanho do texto, os bytes), as salas (u32 cada) e no fim a soma FNV-1a de 32 bits de tudo o que veio antes.
 */
#ifndef PS2_CADERNO_H
#define PS2_CADERNO_H

#define CADERNO_NOTAS 32
#define CADERNO_TITULO 40 /* bytes, com o 0 do fim */
#define CADERNO_TEXTO 256
#define CADERNO_SALAS 64

/* Guarda a nota n (> 0); devolve 1 se é nova, 0 se já estava e -1 se não cabe ou n é inválido. O título e o texto
 * longos demais são cortados. */
int Caderno_Nota(int n, const char *titulo, const char *texto);
int Caderno_Notas(void);
/* A nota i (0 = a primeira achada); 0 se i está fora. */
int Caderno_NotaInfo(int i, int *numero, const char **titulo, const char **texto);
/* Marca a sala como vista; Caderno_SalaVista diz se já foi. */
void Caderno_VerSala(int sala);
int Caderno_SalaVista(int sala);
void Caderno_Limpar(void);
/* Põe o arquivo em buf; devolve o tamanho ou -1 se não cabe. */
int Caderno_Gravar(unsigned char *buf, int max);
/* Lê o arquivo de volta; devolve as notas lidas ou -1 se ele está estragado (o caderno fica como estava). */
int Caderno_Ler(const unsigned char *buf, int n);
/* O mapa: n caixas (x0, z0, x1, z1 em metros) e o jogador (px, pz) encaixados no retângulo (x, y, l, a) da tela,
 * com a mesma escala nos dois eixos e o +z para cima; põe até max retângulos {x, y, l, a} em ret (cada um com pelo
 * menos 1 pixel) e o ponto do jogador em *jx, *jy. Devolve os retângulos postos. */
int Caderno_MapaRetangulos(const float (*caixas)[4], int n, float px, float pz, int x, int y, int l, int a, int (*ret)[4], int max, int *jx, int *jy);
/* CADERNOTEST: a nota nova e a repetida, a ordem, o corte do texto, as salas vistas, o arquivo de volta, o estragado
 * recusado e o mapa dentro do retângulo com o jogador no lugar certo. */
int Caderno_Teste(char *msg, int max);

#endif
