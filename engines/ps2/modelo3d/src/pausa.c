#include "pausa.h"

#include <stdio.h>
#ifdef PAUSA_SEM_PAD
#define PAD_START 0x0008
#define PAD_TRIANGLE 0x1000
#else
#include <libpad.h>
#endif

/* ligada por padrão só com o menu (MENU=sim): sem ele, o Start pode ser do jogo */
#ifdef PS2_MENU
static int s_ligada = 1;
#else
static int s_ligada = 0;
#endif
static int s_estado = PAUSA_FORA, s_item = -1;
static u32 s_antes;
static float s_angulo;
static int s_foto = 1; /* o modo foto (item 52d) */

void Pausa_Ligar(int ligada)
{
    s_ligada = ligada != 0;
    if (!s_ligada) Pausa_Fechar();
}

int Pausa_Ligada(void) { return s_ligada; }
void Pausa_Item(int id) { s_item = id; }
int Pausa_QualItem(void) { return s_item; }
int Pausa_Estado(void) { return s_estado; }
float Pausa_Angulo(void) { return s_angulo; }

void Pausa_Fechar(void)
{
    s_estado = PAUSA_FORA;
}

void Pausa_FotoLigar(int ligado)
{
    s_foto = ligado != 0;
    if (!s_foto && s_estado == PAUSA_FOTO) s_estado = PAUSA_CAPTURAR;
}

int Pausa_FotoLigada(void) { return s_foto; }

int Pausa_Quadro(u32 botoes)
{
    u32 novos = botoes & ~s_antes;
    s_antes = botoes;
    if (!s_ligada) return s_estado = PAUSA_FORA;
    if (s_estado == PAUSA_CAPTURAR) s_estado = PAUSA_ABERTA;
    if (novos & PAD_START) {
        if (s_estado == PAUSA_FORA) {
            s_estado = PAUSA_CAPTURAR;
            s_angulo = 0.0f;
        } else
            s_estado = PAUSA_FORA; /* da pausa ou do modo foto: volta para o jogo */
    } else if ((novos & PAD_TRIANGLE) && s_foto) {
        /* o modo foto (item 52d): da pausa entra; do modo foto volta para a pausa (a tela é guardada de novo) */
        if (s_estado == PAUSA_ABERTA) s_estado = PAUSA_FOTO;
        else if (s_estado == PAUSA_FOTO) s_estado = PAUSA_CAPTURAR;
    }
    if (s_estado == PAUSA_ABERTA) s_angulo += PAUSA_GIRO;
    return s_estado;
}

int Pausa_Teste(char *msg, int max)
{
    int erros = 0, ligada = s_ligada, item = s_item;
    Pausa_Ligar(1);
    Pausa_Fechar();
    s_antes = 0;
    /* o roteiro: nada, Start (captura), Start segurado 3 quadros (aberta, não fecha), solto, Start (fecha) */
    static const u32 b[] = { 0, PAD_START, PAD_START, PAD_START, PAD_START, 0, 0, PAD_START, 0 };
    static const int esperado[] = { PAUSA_FORA, PAUSA_CAPTURAR, PAUSA_ABERTA, PAUSA_ABERTA, PAUSA_ABERTA, PAUSA_ABERTA, PAUSA_ABERTA, PAUSA_FORA, PAUSA_FORA };
    int n = (int)(sizeof b / sizeof b[0]), abertos = 0;
    float ang = 0.0f;
    for (int i = 0; i < n; i++) {
        int e = Pausa_Quadro(b[i]);
        if (e != esperado[i]) erros++;
        if (e == PAUSA_ABERTA) {
            abertos++;
            ang = Pausa_Angulo();
        }
    }
    /* o ângulo andou um passo por quadro aberto */
    if (ang < (float)abertos * PAUSA_GIRO - 1e-4f || ang > (float)abertos * PAUSA_GIRO + 1e-4f) erros++;
    /* desligada: o Start não pausa */
    Pausa_Ligar(0);
    if (Pausa_Quadro(PAD_START) != PAUSA_FORA) erros++;
    Pausa_Quadro(0);
    Pausa_Ligar(ligada);
    Pausa_Item(item);
    Pausa_Fechar();
    s_antes = 0;
    snprintf(msg, (size_t)max, "o Start abre (1 quadro de captura), segurado nao fecha, outro Start fecha; %d quadros abertos girando %.2f rad; desligada nao pausa%s",
             abertos, (double)ang, erros ? " ERRADO" : "");
    return erros == 0;
}
int Pausa_TesteFoto(char *msg, int max)
{
    int erros = 0, ligada = s_ligada, foto = s_foto, item = s_item;
    Pausa_Ligar(1);
    Pausa_FotoLigar(1);
    Pausa_Fechar();
    s_antes = 0;
    /* Start (captura), aberta, Triângulo (foto), segurado não volta, solto, Triângulo (volta: captura), aberta, Triângulo
     * (foto), Start (o jogo) */
    static const u32 b[] = { PAD_START, 0, PAD_TRIANGLE, PAD_TRIANGLE, 0, PAD_TRIANGLE, 0, PAD_TRIANGLE, 0, PAD_START, 0 };
    static const int esperado[] = { PAUSA_CAPTURAR, PAUSA_ABERTA, PAUSA_FOTO, PAUSA_FOTO, PAUSA_FOTO, PAUSA_CAPTURAR, PAUSA_ABERTA, PAUSA_FOTO,
                                    PAUSA_FOTO, PAUSA_FORA, PAUSA_FORA };
    int n = (int)(sizeof b / sizeof b[0]), fotos = 0;
    float ang_antes = 0.0f, ang_foto = 0.0f;
    for (int i = 0; i < n; i++) {
        int e = Pausa_Quadro(b[i]);
        if (i == 2) ang_antes = s_angulo;
        if (i == 4) ang_foto = s_angulo;
        if (e != esperado[i]) erros++;
        if (e == PAUSA_FOTO) fotos++;
    }
    /* no modo foto o item não gira */
    if (ang_foto != ang_antes) erros++;
    /* desligado: o Triângulo não faz nada na pausa */
    Pausa_FotoLigar(0);
    s_antes = 0;
    Pausa_Quadro(PAD_START);
    Pausa_Quadro(0);
    if (Pausa_Quadro(PAD_TRIANGLE) != PAUSA_ABERTA) erros++;
    Pausa_Quadro(0);
    Pausa_Fechar();
    Pausa_FotoLigar(foto);
    Pausa_Ligar(ligada);
    Pausa_Item(item);
    s_antes = 0;
    snprintf(msg, (size_t)max, "Start abre, Triangulo vai para o modo foto (%d quadros nele, o item parado), Triangulo volta guardando a tela de novo, Start no modo foto volta ao jogo; desligado, o Triangulo nao faz nada%s",
             fotos, erros ? " ERRADO" : "");
    return erros == 0;
}
