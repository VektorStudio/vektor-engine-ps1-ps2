using System;
using System.Collections.Generic;

namespace Ps1Engine.Core.Director;

/// <summary>
/// Perfis de compressão FMV MDEC calibrados em taxas reais para PS1.
/// </summary>
public enum FmvCompressionProfile
{
    Economy = 0,       // ~120 KB/s |  960 kbps | ~7,2 MB/min
    Standard = 1,      // ~180 KB/s | 1440 kbps | ~10,8 MB/min - Padrão de mercado PS1
    High = 2,          // ~250 KB/s | 2000 kbps | ~15,0 MB/min
    SquareCinema = 3   // ~290 KB/s | 2320 kbps | ~17,4 MB/min - Nível Final Fantasy VIII/IX
}

/// <summary>
/// Resoluções de vídeo compatíveis com decodificador MDEC PS1.
/// </summary>
public enum FmvResolution
{
    Res320x240 = 0, // 320x240 (Padrão 4:3)
    Res320x224 = 1, // 320x224 (Letterbox NTSC)
    Res368x240 = 2, // 368x240 (Estendida)
    Res384x240 = 3  // 384x240 (Máxima)
}

/// <summary>
/// Modos de áudio CD-XA ADPCM intercalado (Mode 2 Form 2).
/// </summary>
public enum FmvAudioMode
{
    None = 0,        // Sem áudio XA
    LevelBMono = 1,  // Level B Mono (37.8 kHz, 4-bit) ~18.9 KB/s
    LevelBStereo = 2,// Level B Estéreo (37.8 kHz, 4-bit) ~37.8 KB/s
    LevelCMono = 3,  // Level C Mono (18.9 kHz, 4-bit) ~9.45 KB/s
    LevelCStereo = 4 // Level C Estéreo (18.9 kHz, 4-bit) ~18.9 KB/s
}

/// <summary>
/// Configuração de entrada para dimensionamento de FMV.
/// </summary>
public sealed class FmvBudgetConfig
{
    public FmvCompressionProfile Profile { get; set; } = FmvCompressionProfile.Standard;
    public FmvResolution Resolution { get; set; } = FmvResolution.Res320x240;
    public FmvAudioMode AudioMode { get; set; } = FmvAudioMode.LevelBStereo;
    public int Fps { get; set; } = 24;
    public float DurationSec { get; set; } = 60.0f;
    public uint DiscCapacityMb { get; set; } = 650;
    public uint ReservedAssetsMb { get; set; } = 300;
}

/// <summary>
/// Resultado do cálculo de telemetria de silício do leitor 2x e orçamento de disco.
/// </summary>
public sealed class FmvBudgetCalculation
{
    public float TotalDurationSec { get; set; }
    public ulong TotalVideoBytes { get; set; }
    public ulong TotalAudioBytes { get; set; }
    public ulong TotalProjectBytes { get; set; }
    public float VideoDataRateKbs { get; set; }
    public float AudioDataRateKbs { get; set; }
    public float DriveReadRateKbs { get; set; }
    public float DriveReadRateKbps { get; set; }
    public float DriveBandwidthUtilPct { get; set; }
    public float CdRemainingCapacityMb { get; set; }
    public float CdUsedForFmvMb { get; set; }
    public float CdMaxFmvAllowanceMb { get; set; }
    public uint VideoSectorsCount { get; set; }
    public uint AudioSectorsCount { get; set; }
    public uint TotalSectorsCount { get; set; }
    public uint TotalFramesCount { get; set; }
    public float BytesPerFrameAvg { get; set; }
    public bool IsBandwidthSafe { get; set; }
    public bool IsDiscOverflow { get; set; }
}

/// <summary>
/// Registro histórico de referência de jogos clássicos de PS1.
/// </summary>
public sealed class FmvHistoricalBenchmark
{
    public string Title { get; set; } = string.Empty;
    public uint DiscCount { get; set; }
    public float TotalFmvMinutes { get; set; }
    public float AvgMinutesPerDisc { get; set; }
    public float AvgMbPerDisc { get; set; }
    public float AvgRateKbs { get; set; }
    public string ResolutionStr { get; set; } = string.Empty;
    public string AudioSpec { get; set; } = string.Empty;
    public string HistoricalNotes { get; set; } = string.Empty;
    public FmvCompressionProfile Profile { get; set; }
    public FmvResolution Resolution { get; set; }
    public FmvAudioMode AudioMode { get; set; }
}

/// <summary>
/// Serviço determinístico de cálculo de telemetria de silício FMV e leitor de CD-ROM 2x.
/// </summary>
public static class Ps1FmvBudgetService
{
    public const float Cdrom2xMaxBandwidthKbs = 348.6f;
    public const float Cdrom2xSafeStreamKbs = 300.0f;
    public const int CdromSectorSizeMode2Form2 = 2324;

    public static FmvBudgetCalculation Calculate(FmvBudgetConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        float videoRateKbs = config.Profile switch
        {
            FmvCompressionProfile.Economy => 120.0f,
            FmvCompressionProfile.Standard => 180.0f,
            FmvCompressionProfile.High => 250.0f,
            FmvCompressionProfile.SquareCinema => 290.0f,
            _ => 180.0f
        };

        float audioRateKbs = config.AudioMode switch
        {
            FmvAudioMode.None => 0.0f,
            FmvAudioMode.LevelBMono => 18.9f,
            FmvAudioMode.LevelBStereo => 37.8f,
            FmvAudioMode.LevelCMono => 9.45f,
            FmvAudioMode.LevelCStereo => 18.9f,
            _ => 0.0f
        };

        float combinedRateKbs = videoRateKbs + audioRateKbs;
        float combinedRateKbps = combinedRateKbs * 8.0f;
        float driveUtilPct = (combinedRateKbs / Cdrom2xMaxBandwidthKbs) * 100.0f;
        if (driveUtilPct > 100.0f) driveUtilPct = 100.0f;

        float duration = Math.Max(0.1f, config.DurationSec);
        ulong totalVideoBytes = (ulong)(videoRateKbs * 1024.0f * duration);
        ulong totalAudioBytes = (ulong)(audioRateKbs * 1024.0f * duration);
        ulong totalProjectBytes = totalVideoBytes + totalAudioBytes;

        float fmvUsedMb = (float)totalProjectBytes / (1024.0f * 1024.0f);
        float discCapacity = config.DiscCapacityMb > 0 ? config.DiscCapacityMb : 650.0f;
        float reservedAssets = config.ReservedAssetsMb;
        float maxFmvAllowance = Math.Max(0.0f, discCapacity - reservedAssets);
        float cdRemainingMb = discCapacity - reservedAssets - fmvUsedMb;

        bool isBandwidthSafe = combinedRateKbs <= Cdrom2xSafeStreamKbs;
        bool isDiscOverflow = fmvUsedMb > maxFmvAllowance;

        uint videoSectors = (uint)((totalVideoBytes + CdromSectorSizeMode2Form2 - 1) / CdromSectorSizeMode2Form2);
        uint audioSectors = (uint)((totalAudioBytes + CdromSectorSizeMode2Form2 - 1) / CdromSectorSizeMode2Form2);
        uint totalSectors = videoSectors + audioSectors;

        int fps = config.Fps > 0 ? config.Fps : 24;
        uint totalFrames = (uint)Math.Ceiling(duration * fps);
        float bytesPerFrame = totalFrames > 0 ? (float)totalVideoBytes / totalFrames : 0.0f;

        return new FmvBudgetCalculation
        {
            TotalDurationSec = duration,
            TotalVideoBytes = totalVideoBytes,
            TotalAudioBytes = totalAudioBytes,
            TotalProjectBytes = totalProjectBytes,
            VideoDataRateKbs = videoRateKbs,
            AudioDataRateKbs = audioRateKbs,
            DriveReadRateKbs = combinedRateKbs,
            DriveReadRateKbps = combinedRateKbps,
            DriveBandwidthUtilPct = driveUtilPct,
            CdRemainingCapacityMb = cdRemainingMb,
            CdUsedForFmvMb = fmvUsedMb,
            CdMaxFmvAllowanceMb = maxFmvAllowance,
            VideoSectorsCount = videoSectors,
            AudioSectorsCount = audioSectors,
            TotalSectorsCount = totalSectors,
            TotalFramesCount = totalFrames,
            BytesPerFrameAvg = bytesPerFrame,
            IsBandwidthSafe = isBandwidthSafe,
            IsDiscOverflow = isDiscOverflow
        };
    }

    public static IReadOnlyList<FmvHistoricalBenchmark> GetHistoricalBenchmarks()
    {
        return new List<FmvHistoricalBenchmark>
        {
            new FmvHistoricalBenchmark
            {
                Title = "Final Fantasy VII (Square, 1997)",
                DiscCount = 3,
                TotalFmvMinutes = 45.0f,
                AvgMinutesPerDisc = 15.0f,
                AvgMbPerDisc = 162.0f,
                AvgRateKbs = 180.0f,
                ResolutionStr = "320x224 (NTSC Letterbox)",
                AudioSpec = "CD-XA Level B Estéreo (37.8 kHz)",
                HistoricalNotes = "Primeiro épico em 3 CDs. Utilizou padrão estável de 180 KB/s para evitar engasgos no leitor 2x original.",
                Profile = FmvCompressionProfile.Standard,
                Resolution = FmvResolution.Res320x224,
                AudioMode = FmvAudioMode.LevelBStereo
            },
            new FmvHistoricalBenchmark
            {
                Title = "Final Fantasy VIII / IX (Square, 1999-2000)",
                DiscCount = 4,
                TotalFmvMinutes = 60.0f,
                AvgMinutesPerDisc = 15.0f,
                AvgMbPerDisc = 261.0f,
                AvgRateKbs = 290.0f,
                ResolutionStr = "320x224 (Alta Qualidade Square Cinema)",
                AudioSpec = "CD-XA Level B Estéreo (37.8 kHz)",
                HistoricalNotes = "Ápice da engenharia MDEC no PS1. Taxa próxima do limite seguro de 300 KB/s com DCT otimizado.",
                Profile = FmvCompressionProfile.SquareCinema,
                Resolution = FmvResolution.Res320x224,
                AudioMode = FmvAudioMode.LevelBStereo
            },
            new FmvHistoricalBenchmark
            {
                Title = "Xenogears (Square, 1998)",
                DiscCount = 2,
                TotalFmvMinutes = 30.0f,
                AvgMinutesPerDisc = 15.0f,
                AvgMbPerDisc = 162.0f,
                AvgRateKbs = 180.0f,
                ResolutionStr = "320x224 (Animação Cel Shading / Anime)",
                AudioSpec = "CD-XA Level B Estéreo (37.8 kHz)",
                HistoricalNotes = "Cinemáticas no estilo animação tradicional japonesa compactadas com perfil balanceado de 180 KB/s.",
                Profile = FmvCompressionProfile.Standard,
                Resolution = FmvResolution.Res320x224,
                AudioMode = FmvAudioMode.LevelBStereo
            },
            new FmvHistoricalBenchmark
            {
                Title = "Resident Evil 2 (Capcom, 1998)",
                DiscCount = 2,
                TotalFmvMinutes = 18.0f,
                AvgMinutesPerDisc = 9.0f,
                AvgMbPerDisc = 135.0f,
                AvgRateKbs = 250.0f,
                ResolutionStr = "320x240 (Tela Cheia 4:3)",
                AudioSpec = "CD-XA Level B Estéreo (37.8 kHz)",
                HistoricalNotes = "Vídeos mais curtos porém com taxa elevada de 250 KB/s para preservar detalhes de textura e iluminação escura.",
                Profile = FmvCompressionProfile.High,
                Resolution = FmvResolution.Res320x240,
                AudioMode = FmvAudioMode.LevelBStereo
            },
            new FmvHistoricalBenchmark
            {
                Title = "Silent Hill (Konami, 1999)",
                DiscCount = 1,
                TotalFmvMinutes = 12.0f,
                AvgMinutesPerDisc = 12.0f,
                AvgMbPerDisc = 130.0f,
                AvgRateKbs = 180.0f,
                ResolutionStr = "320x240 (Tela Cheia 4:3 com Granulação)",
                AudioSpec = "CD-XA Level B Estéreo (37.8 kHz)",
                HistoricalNotes = "Jogo completo em 1 único CD mantendo 180 KB/s para conciliar espaço com cenários 3D em tempo real.",
                Profile = FmvCompressionProfile.Standard,
                Resolution = FmvResolution.Res320x240,
                AudioMode = FmvAudioMode.LevelBStereo
            }
        };
    }
}
