/*
 * Teclado e mouse USB no jogo de PS2, pelos módulos do ps2sdk (AFL-2.0): usbd.irx (a pilha USB), ps2kbd.irx e
 * ps2mouse.irx, que vão dentro do ELF (como os do som). O teclado vira botões do controle, para jogar sem o controle:
 *   W A S D ou as setas = direcional, espaço = X (pula), Q/E = L1/R1 (gira a câmera), Z/C = L2/R2, Enter = Start,
 *   Esc = Select;
 * o mouse gira a câmera (o movimento em X) e os botões viram R1 (esquerdo) e L1 (direito).
 * Os códigos das teclas são os do padrão USB HID (HID Usage Tables, página 0x07 "Keyboard/Keypad").
 * O Lua lê tudo também: ps2.tecla(codigo_hid) e ps2.mouse() (ver script.h).
 */
#ifndef PS2_USB_H
#define PS2_USB_H

#include <tamtypes.h>

/* Carrega os módulos e abre o teclado e o mouse. Devolve 1 se a pilha USB subiu (mesmo sem nada ligado). */
int Usb_Iniciar(void); /* 1 = pronto; 2 = o USB é do loader (OPL), sem teclado e mouse; 0 = erro (Usb_Erro) */
/* O motivo de não ter subido, para o registro. */
const char *Usb_Erro(void);
/* Lê o que chegou do teclado e do mouse neste quadro e devolve os botões do controle que eles apertam (1 = apertado). */
u32 Usb_Ler(void);
/* Quantos mouses a pilha USB enxerga e se o teclado foi aberto. */
int Usb_Mouses(void);
int Usb_TecladoAberto(void);
/* Tecla HID apertada agora (0..255). */
int Usb_Tecla(int hid);
/* O mouse: o quanto andou neste quadro e os botões (bit 0 esquerdo, 1 direito, 2 do meio). */
void Usb_Mouse(int *dx, int *dy, int *botoes);

#endif
