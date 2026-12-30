namespace Ps1Engine.Cli.Contracts;

/// <summary>
/// Telemetria de consumo de recursos de hardware nos consoles PS1 e PS2.
/// </summary>
public sealed class HardwareTelemetry
{
    public long RamUsedBytes { get; set; }
    public long RamMaxBytes { get; set; }
    public long VramTexturesUsedBytes { get; set; }
    public long VramMaxBytes { get; set; }
    public int ActivePolyCount { get; set; }
    public int MaxRecommendedPolys { get; set; }
}
