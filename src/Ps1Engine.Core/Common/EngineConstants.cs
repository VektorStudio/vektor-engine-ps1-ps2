namespace Ps1Engine.Core.Common;

/// <summary>
/// Constantes de hardware e orçamentos de memória de silício para PS1 e PS2.
/// </summary>
public static class EngineConstants
{
    // Limites de Hardware do PlayStation 1
    public const long Ps1RamMaxBytes = 2 * 1024 * 1024; // 2 MB
    public const long Ps1VramMaxBytes = 1 * 1024 * 1024; // 1 MB
    public const long Ps1SpuRamMaxBytes = 512 * 1024; // 512 KB
    public const int Ps1ScratchpadBytes = 1024; // 1 KB SRAM
    public const int Ps1PrimitiveBufferBytes = 128 * 1024; // 128 KB por buffer
    public const int Ps1OrderingTableSlots = 4096;

    // Topologia do SoC Sony CXD8530BQ e Barramentos (Capítulo 1)
    public const uint SonyCxd8530BqSocId = 0x8530B0;
    public const long Ps1CpuFrequencyHz = 33868800; // 33.8688 MHz
    public const int Ps1MainBusWidthBits = 32; // Barramento Principal 32-bit
    public const int Ps1SecondaryBusWidthBits8 = 8; // Barramento Secundário 8-bit (CD-ROM, BIOS, SIO)
    public const int Ps1SecondaryBusWidthBits16 = 16; // Barramento Secundário 16-bit (SPU)
    public const long Ps1MainBusPeakBandwidthBytesPerSec = 135475200; // ~135.47 MB/s

    // Sistema de Arquivos Contíguo (VFS)
    public const int CdSectorSizeBytes = 2048; // CD-ROM Mode 2 Form 1
}
