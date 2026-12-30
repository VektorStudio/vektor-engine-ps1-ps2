namespace Ps1Engine.Core.Silicon;

/// <summary>
/// Mapeamento de registradores de silício, barramentos e interrupções do PlayStation 1.
/// Conforme documentação de serviço SCPH-7501/9001 e manual R3000A.
/// </summary>
public static class Ps1HardwareRegisters
{
    // Regiões de Memória
    public const uint RamBase = 0x00000000;
    public const uint RamSize = 2 * 1024 * 1024;
    public const uint ScratchpadBase = 0x1F800000;
    public const uint ScratchpadSize = 1024;
    public const uint IoBase = 0x1F801000;
    public const uint BiosBase = 0xBFC00000;
    public const uint BiosSize = 512 * 1024;

    // Registradores de Controle de Interrupção
    public const uint RegIStat = 0x1F801070;
    public const uint RegIMask = 0x1F801074;

    // Máscaras de Bits IRQ
    public const uint IrqVBlank = 1u << 0;
    public const uint IrqGpu = 1u << 1;
    public const uint IrqCdRom = 1u << 2;
    public const uint IrqDma = 1u << 3;
    public const uint IrqTimer0 = 1u << 4;
    public const uint IrqTimer1 = 1u << 5;
    public const uint IrqTimer2 = 1u << 6;
    public const uint IrqPad = 1u << 7;
    public const uint IrqSio = 1u << 8;
    public const uint IrqSpu = 1u << 9;
    public const uint IrqPio = 1u << 10;

    // Registradores DMA
    public const uint RegDpcr = 0x1F8010F0;
    public const uint RegDicr = 0x1F8010F4;

    // Canais DMA
    public const int DmaChannelMdecIn = 0;
    public const int DmaChannelMdecOut = 1;
    public const int DmaChannelGpu = 2;
    public const int DmaChannelCdRom = 3;
    public const int DmaChannelSpu = 4;
    public const int DmaChannelPio = 5;
    public const int DmaChannelOtc = 6;

    // Timers
    public const uint RegTimer0Current = 0x1F801100;
    public const uint RegTimer1Current = 0x1F801110;
    public const uint RegTimer2Current = 0x1F801120;

    // GPU e SPU
    public const uint RegGp0 = 0x1F801810;
    public const uint RegGp1 = 0x1F801814;
    public const uint RegSpuBase = 0x1F801C00;
}
