namespace Ps1Engine.Core.Director;

/// <summary>
/// Parâmetros de um vídeo Sony .STR (MDEC + áudio CD-XA) para a ESTIMATIVA de orçamento de disco.
/// </summary>
public sealed class Ps1StrEncoderConfig
{
    public uint Width { get; set; } = 320;
    public uint Height { get; set; } = 240;
    public uint Fps { get; set; } = 15;
    public float DurationSec { get; set; } = 10.0f;
    public FmvCompressionProfile Profile { get; set; } = FmvCompressionProfile.Standard;
    public bool EnableAudioXa { get; set; } = true;
}

/// <summary>
/// Estimativa de setores de um .STR (DT-04).
/// <para>
/// A engine NÃO codifica vídeo MDEC: a versão anterior desta classe gravava setores com padrões sintéticos
/// (bytes derivados do índice do quadro) e anunciava "STR compilado com sucesso". Isso foi removido. Para gerar
/// um .STR real use um codificador externo (por exemplo, psxavenc) e importe o arquivo no projeto.
/// Os números abaixo são uma aproximação por perfil (setores de vídeo por quadro), não o resultado de uma codificação.
/// </para>
/// </summary>
public static class Ps1StrEncoderService
{
    public const int SectorSizeRaw = 2352;

    /// <summary>Taxa de leitura em velocidade dupla (2x) do CD-ROM, em KB/s.</summary>
    public const float SafeStreamKbs = 300.0f;

    /// <summary>Setores de vídeo por quadro estimados para cada perfil (resoluções acima de 320 somam 2).</summary>
    public static uint GetChunksPerFrame(FmvCompressionProfile profile, uint width)
    {
        uint chunks = profile switch
        {
            FmvCompressionProfile.Economy => 5,
            FmvCompressionProfile.Standard => 7,
            FmvCompressionProfile.High => 10,
            FmvCompressionProfile.SquareCinema => 12,
            _ => 7
        };
        if (width > 320) chunks += 2;
        return chunks;
    }

    /// <summary>Estima quadros e setores de vídeo/áudio (áudio XA: ~8 setores por segundo).</summary>
    public static void CalculateSectors(Ps1StrEncoderConfig config, out uint videoSectors, out uint audioSectors, out uint frames)
    {
        ArgumentNullException.ThrowIfNull(config);
        frames = (uint)Math.Max(1, (int)(config.DurationSec * config.Fps));
        uint chunksPerFrame = GetChunksPerFrame(config.Profile, config.Width);
        videoSectors = frames * chunksPerFrame;
        audioSectors = config.EnableAudioXa ? (uint)Math.Max(1, (int)(config.DurationSec * 8.0f)) : 0;
    }
}
