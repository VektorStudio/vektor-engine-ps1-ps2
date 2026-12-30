namespace Ps1Engine.Core.Common;

/// <summary>
/// Telemetria de Silício e Topologia do SoC Sony CXD8530BQ e Barramentos (Capítulo 1).
/// Modela a concorrência entre o Barramento Principal de 32-bit e o Sub-Barramento BIU de 16/8-bit.
/// </summary>
public sealed class Ps1SocBusTelemetry
{
    public uint SocId { get; set; } = 0x8530B0;
    public uint MainBusCycles32Bit { get; set; }
    public uint MainBusBytesTransferred { get; set; }
    public uint SubBusBiuCycles { get; set; }
    public uint SubBusBytesTransferred { get; set; }
    public uint BusContentionStalls { get; set; }
    public uint StallsAvoidedScratchpad { get; set; }
    public bool IsScratchpadIsolated { get; set; }
    public bool IsDmaBurstActive { get; set; }

    /// <summary>
    /// Eficiência de Concorrência de Barramento em Escala Percentual (0 a 100%).
    /// </summary>
    public double ConcurrencyEfficiencyPercent
    {
        get
        {
            uint totalOps = BusContentionStalls + StallsAvoidedScratchpad;
            if (totalOps == 0) return 100.0;
            return ((double)StallsAvoidedScratchpad / totalOps) * 100.0;
        }
    }
}
