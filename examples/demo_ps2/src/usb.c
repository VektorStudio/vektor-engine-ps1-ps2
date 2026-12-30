#include "usb.h"

#include <stdio.h>
#include <string.h>
#include <kernel.h>
#include <sifrpc.h>
#include <loadfile.h>
#include <libpad.h>
#include <libkbd.h>
#include <libmouse.h>

/* os módulos, dentro do ELF (Makefile: bin2c dos .irx do ps2sdk) */
extern unsigned char usbd_irx[], ps2kbd_irx[], ps2mouse_irx[];
extern unsigned int size_usbd_irx, size_ps2kbd_irx, size_ps2mouse_irx;

/* teclas do padrão USB HID (HID Usage Tables 1.12, página 0x07) */
#define HID_A 0x04
#define HID_C 0x06
#define HID_D 0x07
#define HID_E 0x08
#define HID_Q 0x14
#define HID_S 0x16
#define HID_W 0x1A
#define HID_Z 0x1D
#define HID_ENTER 0x28
#define HID_ESC 0x29
#define HID_ESPACO 0x2C
#define HID_DIREITA 0x4F
#define HID_ESQUERDA 0x50
#define HID_BAIXO 0x51
#define HID_CIMA 0x52

static char s_erro[96];
static int s_pronto, s_teclado, s_mouse;
static u8 s_teclas[256];
static int s_mdx, s_mdy, s_mbotoes;

static int UsbIniciar(void);

static int Carregar(const char *nome, unsigned char *irx, unsigned int tam)
{
    int r = 0, id = SifExecModuleBuffer(irx, tam, 0, NULL, &r);
    if (id < 0 || r == 1) { /* r = 1: o módulo terminou sem ficar residente */
        snprintf(s_erro, sizeof s_erro, "%s nao carregou (id %d, resultado %d)", nome, id, r);
        return 0;
    }
    return 1;
}

static int s_iniciou = -1; /* o resultado da 1ª vez (o disco no mass:, item 55 E6, pode chamar antes do main) */

int Usb_Iniciar(void)
{
    if (s_iniciou >= 0) return s_iniciou;
    s_iniciou = UsbIniciar();
    return s_iniciou;
}

static int UsbIniciar(void)
{
    /* rodando pelo OPL (do pendrive), o driver USB do loader já está no IOP: o nosso usbd.irx não fica residente
     * (resultado 1; no PS2 do usuário, "id 29, resultado 1") e o USB fica com o loader: sem teclado e mouse, sem erro */
    int r = 0, id = SifExecModuleBuffer(usbd_irx, size_usbd_irx, 0, NULL, &r);
    if (id >= 0 && r == 1) {
        snprintf(s_erro, sizeof s_erro, "o USB ja esta com o loader (OPL): o usbd.irx da engine nao ficou residente (id %d)", id);
        return 2;
    }
    if (id < 0) {
        snprintf(s_erro, sizeof s_erro, "usbd.irx nao carregou (id %d, resultado %d)", id, r);
        return 0;
    }
    if (!Carregar("ps2kbd.irx", ps2kbd_irx, size_ps2kbd_irx)) return 0;
    if (!Carregar("ps2mouse.irx", ps2mouse_irx, size_ps2mouse_irx)) return 0;
    s_pronto = 1;
    if (PS2KbdInit() == 1) {
        s_teclado = 1;
        PS2KbdSetReadmode(PS2KBD_READMODE_RAW);
        PS2KbdSetBlockingMode(PS2KBD_NONBLOCKING);
    }
    if (PS2MouseInit() == 1) {
        s_mouse = 1;
        PS2MouseSetReadMode(PS2MOUSE_READMODE_DIFF);
    }
    if (!s_teclado && !s_mouse) snprintf(s_erro, sizeof s_erro, "PS2KbdInit e PS2MouseInit falharam");
    return 1;
}

const char *Usb_Erro(void) { return s_erro; }
int Usb_TecladoAberto(void) { return s_teclado; }
int Usb_Mouses(void) { return s_mouse ? (int)PS2MouseEnum() : 0; }
int Usb_Tecla(int hid) { return hid >= 0 && hid < 256 && s_teclas[hid]; }

void Usb_Mouse(int *dx, int *dy, int *botoes)
{
    *dx = s_mdx;
    *dy = s_mdy;
    *botoes = s_mbotoes;
}

u32 Usb_Ler(void)
{
    s_mdx = s_mdy = 0;
    if (!s_pronto) return 0;
    if (s_teclado) {
        PS2KbdRawKey k;
        for (int n = 0; n < 32 && PS2KbdReadRaw(&k) > 0; n++) {
            if (k.state == PS2KBD_RAWKEY_DOWN) s_teclas[k.key] = 1;
            else if (k.state == PS2KBD_RAWKEY_UP) s_teclas[k.key] = 0;
        }
    }
    if (s_mouse && PS2MouseEnum() > 0) {
        PS2MouseData d;
        if (PS2MouseRead(&d) > 0) {
            s_mdx = d.x;
            s_mdy = d.y;
            s_mbotoes = (int)(d.buttons & 7);
        }
    }
    u32 b = 0;
    if (s_teclas[HID_W] || s_teclas[HID_CIMA]) b |= PAD_UP;
    if (s_teclas[HID_S] || s_teclas[HID_BAIXO]) b |= PAD_DOWN;
    if (s_teclas[HID_A] || s_teclas[HID_ESQUERDA]) b |= PAD_LEFT;
    if (s_teclas[HID_D] || s_teclas[HID_DIREITA]) b |= PAD_RIGHT;
    if (s_teclas[HID_ESPACO]) b |= PAD_CROSS;
    if (s_teclas[HID_Q] || (s_mbotoes & 2)) b |= PAD_L1;
    if (s_teclas[HID_E] || (s_mbotoes & 1)) b |= PAD_R1;
    if (s_teclas[HID_Z]) b |= PAD_L2;
    if (s_teclas[HID_C]) b |= PAD_R2;
    if (s_teclas[HID_ENTER]) b |= PAD_START;
    if (s_teclas[HID_ESC]) b |= PAD_SELECT;
    return b;
}
