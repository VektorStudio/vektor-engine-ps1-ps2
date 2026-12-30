/* AUTO-GERADO PELO PS1 ENGINE (GameControls) a partir de controls.json: não edite à mão (Studio → aba 🎮 Controles). */
#include "input_map.h"

const ControlsConfig g_Controls = {
    {
        PAD_UP, /* ACT_FRENTE: Andar para a frente */
        PAD_DOWN, /* ACT_TRAS: Andar para trás */
        PAD_LEFT, /* ACT_GIRAR_ESQ: Girar para a esquerda */
        PAD_RIGHT, /* ACT_GIRAR_DIR: Girar para a direita */
        PAD_L1, /* ACT_LADO_ESQ: Andar de lado (esquerda) */
        PAD_R1, /* ACT_LADO_DIR: Andar de lado (direita) */
        PAD_CIRCLE, /* ACT_CORRER: Correr */
        PAD_R2, /* ACT_MIRAR: Mirar */
        PAD_CROSS, /* ACT_ATIRAR: Atirar */
        PAD_START | PAD_TRIANGLE, /* ACT_SALVAR: Salvar no memory card */
        PAD_START | PAD_SQUARE, /* ACT_CARREGAR: Carregar o save */
        PAD_START | PAD_SELECT, /* ACT_TITULO: Voltar ao título */
        PAD_SQUARE, /* ACT_INTERAGIR: Interagir (examinar, pegar, abrir) */
        PAD_L2, /* ACT_LANTERNA: Ligar/desligar a lanterna */
        PAD_TRIANGLE, /* ACT_PULAR: Pular */
        PAD_START | PAD_R1, /* ACT_FOTO: Modo foto */
    },
    1, /* analógico */
    32, /* zona morta (25%) */
    1, /* correr empurrando até o fim */
    1, /* atirar só mirando */
    { AXIS_GIRAR, AXIS_ANDAR, AXIS_LADO, AXIS_NADA }
};

#ifdef PS1_SELFTEST_GAMEPLAY
/* INPUTTEST: o controle (botões no formato do hardware, 0 = apertado) e o que o Studio calculou para ele */
const InputTestCase g_InputTestCases[] = {
    { 0xFFFF, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0000, 0, 0, 0, 0, 0 },
    { 0xFFEF, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0001, 4096, 0, 0, 8, 1 },
    { 0xFFBF, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0002, -4096, 0, 0, 8, 1 },
    { 0xFF7F, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0004, 0, 0, -4096, 0, 0 },
    { 0xFFDF, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0008, 0, 0, 4096, 0, 0 },
    { 0xFBFF, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0010, 0, -4096, 0, 8, 1 },
    { 0xF7FF, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0020, 0, 4096, 0, 8, 1 },
    { 0xDFFF, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0040, 0, 0, 0, 0, 0 },
    { 0xFDFF, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0080, 0, 0, 0, 2, 3 },
    { 0xBFFF, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0100, 0, 0, 0, 0, 0 },
    { 0xEFF7, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0200, 0, 0, 0, 0, 0 },
    { 0x7FF7, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0400, 0, 0, 0, 0, 0 },
    { 0xFFF6, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0800, 0, 0, 0, 0, 0 },
    { 0x7FFF, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x1000, 0, 0, 0, 0, 0 },
    { 0xFEFF, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x2000, 0, 0, 0, 0, 0 },
    { 0xEFFF, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x4000, 0, 0, 0, 0, 0 },
    { 0xF7F7, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x8000, 0, 0, 0, 0, 0 },
    { 0xDFEF, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0041, 4096, 0, 0, 9, 2 },
    { 0xBDFF, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0180, 0, 0, 0, 6, 4 },
    { 0xFBCF, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0019, 4096, -4096, 4096, 8, 1 },
    { 0xEFE7, PAD_ID_DIGITAL, 128, 128, 128, 128, 0x0201, 4096, 0, 0, 8, 1 },
    { 0xFFFF, PAD_ID_ANALOG, 128, 128, 128, 0, 0x0000, 4096, 0, 0, 9, 2 },
    { 0xFFFF, PAD_ID_ANALOG, 128, 128, 128, 64, 0x0000, 1379, 0, 0, 8, 1 },
    { 0xFFFF, PAD_ID_ANALOG, 128, 128, 140, 118, 0x0000, 0, 0, 0, 0, 0 },
    { 0xFFFF, PAD_ID_ANALOG, 0, 128, 255, 128, 0x0000, 0, -4096, 4096, 8, 1 },
    { 0xFFFF, PAD_ID_ANALOG, 128, 255, 128, 255, 0x0000, -4096, 0, 0, 8, 1 },
    { 0xDFFF, PAD_ID_ANALOG, 128, 128, 128, 30, 0x0040, 2845, 0, 0, 9, 2 },
    { 0xFFFF, PAD_ID_DIGITAL, 128, 128, 128, 0, 0x0000, 0, 0, 0, 0, 0 },
};
const uint32_t g_InputTestCaseCount = 28;
#endif
