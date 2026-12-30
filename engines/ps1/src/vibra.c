/*
 * C1 (27/10): a vibração do DualShock (ver vibra.h). A conversa com o controle, byte a byte, pelos registradores do
 * SIO0 (psx-spx, "Serial Interfaces"): o DR (1F801040h) manda e recebe um byte; o SR (1F801044h) diz que chegou um
 * byte (bit 1) e, com o CR.12 ligado, guarda o pedido de interrupção do /ACK do controle (bit 9) até ser confirmado
 * pelo CR.4; o CR (1F80104Ah) liga a transmissão (bit 0), baixa o /CS da porta (bit 1; a porta no bit 13) e liga o
 * aviso do /ACK (bit 12). O modo (1F801048h) em 8 bits com o fator 1 e a taxa (1F80104Eh) 0088h, os ~250 kHz que os
 * controles e cartões esperam. Sem interrupção: a CPU espera cada byte (um pacote de 9 bytes leva ~0,3 ms).
 */
#include "vibra.h"
#include <psxapi.h>
#include <psxgpu.h>
#include <hwregs_c.h>
#include <string.h>

#define CR_TXEN   0x0001u
#define CR_DTR    0x0002u  /* o /CS da porta baixo */
#define CR_ACK    0x0010u  /* confirma o pedido do /ACK (SR.9) */
#define CR_RESET  0x0040u
#define CR_DSRIEN 0x1000u  /* o /ACK do controle vira o pedido do SR.9 */
#define SR_RXRDY  0x0002u
#define SR_IRQ    0x0200u

/* FR7 (21/11/2026, a revisão dos agy): volatile, porque o VBlank (no_vblank -> Vibra_Quadro) e o laço do jogo leem e
 * escrevem as mesmas; sem ele o compilador pode guardar uma cópia num registrador e perder a escrita do outro lado */
static volatile bool s_on, s_destravou, s_precisa_destravar, s_pedir_modelo;
static volatile int s_modelo = -1; /* BC34: o Typ do 45h; -1 = não pedido, -2 = sem resposta */
static volatile uint8_t s_ultimo_id, s_grande, s_pequeno;
static volatile uint32_t s_ms_grande, s_ultimo_vbl;
static uint8_t *volatile s_buf;

/* no VBlank, como o leitor da BIOS: a leitura não depende de o jogo estar no laço principal (cenas, esperas) */
static void no_vblank(void) { Vibra_Quadro(s_buf); }

static void espera(uint32_t n) {
    for (volatile uint32_t i = 0; i < n; i++) {
    }
}

/* um pacote: n bytes de tx, a resposta em rx; devolve quantos bytes voltaram (para quando o controle não confirma) */
static uint32_t troca(const uint8_t *tx, uint8_t *rx, uint32_t n) {
    SIO_CTRL(0) = CR_TXEN | CR_DTR | CR_DSRIEN | CR_ACK; /* a porta 1 (bit 13 em 0), o /CS baixo */
    espera(300);
    uint32_t got = 0;
    for (uint32_t i = 0; i < n; i++) {
        SIO_DATA(0) = tx[i];
        uint32_t t = 20000;
        while (!(SIO_STAT(0) & SR_RXRDY) && --t) {
        }
        if (!t) break;
        rx[i] = SIO_DATA(0);
        got++;
        if (i + 1 == n) break;
        /* o controle confirma cada byte com um pulso no /ACK, menos o último */
        t = 2000;
        while (!(SIO_STAT(0) & SR_IRQ) && --t) {
        }
        if (!t) break;
        SIO_CTRL(0) = CR_TXEN | CR_DTR | CR_DSRIEN | CR_ACK;
    }
    SIO_CTRL(0) = 0; /* o /CS de volta para cima */
    espera(300);
    return got;
}

static void destravar(void) {
    static const uint8_t entra[9] = { 0x01, 0x43, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00 };
    static const uint8_t motores[9] = { 0x01, 0x4D, 0x00, 0x00, 0x01, 0xFF, 0xFF, 0xFF, 0xFF };
    static const uint8_t sai[9] = { 0x01, 0x43, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
    uint8_t rx[9];
    troca(entra, rx, 9);
    memset(rx, 0, sizeof(rx));
    uint32_t n = troca(motores, rx, 9);
    s_destravou = n >= 3 && rx[1] == 0xF3 && rx[2] == 0x5A; /* no modo de configuração o id é F3h 5Ah */
    if (s_pedir_modelo) {
        /* BC34 (só a pedido da bancada; o jogo nunca pede): o 45h do modo de configuração (psx-spx, "Controllers": a resposta
         * F3h 5Ah Typ ...; Typ 01h = o analógico/DualShock, 03h = o DualShock 2) */
        static const uint8_t estado[9] = { 0x01, 0x45, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
        memset(rx, 0, sizeof(rx));
        n = troca(estado, rx, 9);
        s_modelo = (n >= 4 && rx[1] == 0xF3 && rx[2] == 0x5A) ? rx[3] : -2;
        s_pedir_modelo = false;
    }
    troca(sai, rx, 9);
    s_precisa_destravar = false;
}

void Vibra_Iniciar(uint8_t *pad_buf) { s_buf = pad_buf; }

/* F52: o leitor próprio fica ligado com a vibração ou com o multitap */
static volatile bool s_tap, s_tap_visto, s_leitor;
static uint8_t s_tap_buf[4][8];

static void leitor(bool on) {
    if (on == s_leitor) return;
    s_leitor = on;
    if (on) {
        StopPAD(); /* o leitor da BIOS para: daqui em diante, o jogo lê pelo Vibra_Quadro */
        SIO_CTRL(0) = CR_RESET;
        SIO_MODE(0) = 0x000D; /* fator 1, 8 bits, sem paridade */
        SIO_BAUD(0) = 0x0088; /* ~250 kHz */
        s_precisa_destravar = true;
        s_ultimo_vbl = (uint32_t)VSync(-1);
        VSyncCallback(no_vblank);
    } else {
        VSyncCallback(NULL);
        StartPAD(); /* o leitor da BIOS de volta (os motores param: sem leitura com força, o controle desliga) */
        ChangeClearPAD(0);
    }
}

void Vibra_Ligar(bool on) {
    if (on == s_on || (on && !s_buf)) return;
    s_on = on;
    s_grande = s_pequeno = 0;
    s_ms_grande = 0;
    if (on) s_precisa_destravar = true;
    leitor(s_on || s_tap);
}

void Multitap_Ligar(bool on) {
    if (on == s_tap || (on && !s_buf)) return;
    s_tap = on;
    s_tap_visto = false;
    memset(s_tap_buf, 0xFF, sizeof(s_tap_buf));
    leitor(s_on || s_tap);
}

bool Multitap_Presente(void) { return s_tap && s_tap_visto; }

const uint8_t *Multitap_Pad(int i) { return i >= 0 && i < 4 ? s_tap_buf[i] : NULL; }

bool Vibra_Ligada(void) { return s_on; }

void Vibra_DepoisDoCartao(void) {
    if (!s_leitor) return;
    StopPAD();
    s_precisa_destravar = true;
}

void Vibra_Pulso(uint8_t forca, uint32_t ms, bool pequeno) {
    if (!s_on) return;
    if (forca >= s_grande || s_ms_grande == 0) {
        s_grande = forca;
        s_ms_grande = ms;
    }
    if (pequeno) s_pequeno = 1;
}

void Vibra_Quadro(uint8_t *pad_buf) {
    if (!s_leitor || !pad_buf) return;
    uint32_t agora = (uint32_t)VSync(-1);
    /* mais de 40 VBlanks sem conversa (uma carga, o cartão): o controle pode ter reiniciado e travado os motores */
    if (s_on && (s_precisa_destravar || agora - s_ultimo_vbl > 40u)) destravar();
    uint32_t passou = (agora - s_ultimo_vbl) * 1000u / 60u;
    s_ultimo_vbl = agora;
    if (s_ms_grande > passou) s_ms_grande -= passou;
    else {
        s_ms_grande = 0;
        s_grande = 0;
    }
    if (s_tap) {
        /* F52: o multitap (o PadRequest do psxpad.h do PSn00bSDK: o 3o byte 01h pede os 4; a resposta tem o id 80h, o 5Ah e
         * 4 x 8 bytes, cada um como a resposta de um controle: o id, o 5Ah, os botões e o analógico). A vibração vai para o
         * controle A nos bytes de cada um; aqui os motores ficam parados no modo do multitap. */
        uint8_t tx[35], rx[35];
        memset(tx, 0, sizeof(tx));
        tx[0] = 0x01;
        tx[1] = 0x42;
        tx[2] = 0x01;
        memset(rx, 0xFF, sizeof(rx));
        uint32_t n = troca(tx, rx, 35);
        s_pequeno = 0;
        s_ultimo_id = n >= 2 ? rx[1] : 0xFF;
        if (n >= 35 && rx[1] == 0x80 && rx[2] == 0x5A) {
            s_tap_visto = true;
            for (int k = 0; k < 4; k++) {
                const uint8_t *s = rx + 3 + 8 * k;
                s_tap_buf[k][0] = s[1] == 0x5A ? 0x00 : 0xFF; /* no formato do leitor da BIOS: o estado, o id, ... */
                s_tap_buf[k][1] = s[0];
                memcpy(&s_tap_buf[k][2], s + 2, 6);
            }
            memcpy(pad_buf, s_tap_buf[0], 8); /* o jogador 1 é o controle A */
            return;
        }
        /* sem o multitap na porta: a resposta é a de um controle comum (segue abaixo) */
        s_tap_visto = false;
        bool ok = n >= 5 && rx[2] == 0x5A;
        pad_buf[0] = ok ? 0x00 : 0xFF;
        pad_buf[1] = rx[1];
        for (uint32_t i = 3; i < 9; i++) pad_buf[i - 1] = rx[i];
        return;
    }
    uint8_t tx[9] = { 0x01, 0x42, 0x00, s_pequeno, s_grande, 0x00, 0x00, 0x00, 0x00 };
    uint8_t rx[9];
    memset(rx, 0xFF, sizeof(rx));
    uint32_t n = troca(tx, rx, 9);
    s_pequeno = 0; /* o motor pequeno só no quadro do pulso */
    s_ultimo_id = n >= 2 ? rx[1] : 0xFF;
    /* o buffer do jogo no formato do leitor da BIOS: o estado (0 = ok), o id, os botões e o analógico */
    bool ok = n >= 5 && rx[2] == 0x5A;
    pad_buf[0] = ok ? 0x00 : 0xFF;
    pad_buf[1] = rx[1];
    for (uint32_t i = 3; i < 9; i++) pad_buf[i - 1] = rx[i];
}

uint8_t Vibra_UltimoId(void) { return s_ultimo_id; }

bool Vibra_Destravou(void) { return s_destravou; }

void Vibra_PedirModelo(void) {
    s_modelo = -1;
    s_pedir_modelo = true;
    s_precisa_destravar = true; /* o pedido vai na próxima entrada no modo de configuração, no VBlank */
}

int Vibra_Modelo(void) { return s_modelo; }

uint8_t Vibra_MotorGrande(void) { return s_grande; }
