namespace Ps1Engine.Core.Video;

/// <summary>O que tem num .STR (setores de 2336 bytes, como o psxavenc "-t str" grava).</summary>
public sealed record StrInfo(int Sectors, int VideoSectors, int AudioSectors, int Frames, int Width, int Height, int AudioRate, bool Stereo,
    IReadOnlyList<string> Problems)
{
    /// <summary>Duração tocando em velocidade dupla (150 setores por segundo).</summary>
    public double Seconds => Sectors / 150.0;

    /// <summary>Tamanho no CD (setores de 2048 no diretório).</summary>
    public long CdBytes => (long)Sectors * 2048;

    public bool Ok => Problems.Count == 0;
}

/// <summary>
/// Leitor e conferência do .STR (psx-spx, "CDROM File Video STR Streaming and BS Picture Compression"): cada setor tem
/// o subcabeçalho XA (8 bytes: arquivo, canal, submodo, codificação, repetidos) e os dados. Setor de vídeo (Form 1,
/// submodo com o bit de dados 0x08): cabeçalho de 32 bytes (magic 0x0160, tipo 0x8001, pedaço, total de pedaços,
/// número do quadro, tamanho, largura, altura) + 2016 bytes do quadro. Setor de som (Form 2, submodo com o bit de
/// áudio 0x04): XA ADPCM, a codificação diz a taxa (bit 2: 18900 Hz) e se é estéreo (bit 0).
/// </summary>
public static class StrFile
{
    public const int SectorSize = 2336;

    public static StrInfo Read(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var p = new List<string>();
        if (data.Length == 0 || data.Length % SectorSize != 0)
        {
            p.Add($"{data.Length} bytes não é um múltiplo de 2336 (setores Mode 2 do psxavenc -t str)");
            return new StrInfo(0, 0, 0, 0, 0, 0, 0, false, p);
        }
        int n = data.Length / SectorSize, video = 0, audio = 0, w = 0, h = 0, rate = 0;
        bool stereo = false;
        uint maxFrame = 0, lastFrame = 0;
        int chunksSeen = 0, chunksWanted = 0;
        for (int i = 0; i < n; i++)
        {
            int o = i * SectorSize;
            if (data[o] != data[o + 4] || data[o + 1] != data[o + 5] || data[o + 2] != data[o + 6] || data[o + 3] != data[o + 7])
            {
                p.Add($"setor {i}: as duas cópias do subcabeçalho diferem");
                break;
            }
            byte submode = data[o + 2], coding = data[o + 3];
            if ((submode & 0x04) != 0 && (submode & 0x20) != 0)
            {
                audio++;
                rate = (coding & 0x04) != 0 ? 18900 : 37800;
                stereo = (coding & 0x01) != 0;
                continue;
            }
            ushort magic = BitConverter.ToUInt16(data, o + 8), type = BitConverter.ToUInt16(data, o + 10);
            if (magic != 0x0160) continue; // setor de dados vazio (enchimento)
            if (type != 0x8001)
            {
                p.Add($"setor {i}: tipo 0x{type:X4} (só o vídeo do MDEC, 0x8001, é tocado)");
                continue;
            }
            video++;
            ushort chunk = BitConverter.ToUInt16(data, o + 12), chunks = BitConverter.ToUInt16(data, o + 14);
            uint frame = BitConverter.ToUInt32(data, o + 16);
            if (frame != lastFrame)
            {
                if (lastFrame != 0 && chunksSeen != chunksWanted) p.Add($"quadro {lastFrame}: {chunksSeen} de {chunksWanted} pedaços");
                if (frame != lastFrame + 1) p.Add($"setor {i}: quadro {frame} depois do {lastFrame} (fora de ordem)");
                lastFrame = frame;
                chunksSeen = 0;
                chunksWanted = chunks;
            }
            if (chunk != chunksSeen) p.Add($"quadro {frame}: pedaço {chunk} fora de ordem");
            if (chunks > 16) p.Add($"quadro {frame}: {chunks} pedaços (o jogo guarda até 16 = 32 KB por quadro)");
            chunksSeen++;
            maxFrame = Math.Max(maxFrame, frame);
            w = BitConverter.ToUInt16(data, o + 24);
            h = BitConverter.ToUInt16(data, o + 26);
        }
        if (lastFrame != 0 && chunksSeen != chunksWanted) p.Add($"quadro {lastFrame}: {chunksSeen} de {chunksWanted} pedaços");
        if (video == 0) p.Add("nenhum setor de vídeo do MDEC");
        if (w > 320 || h > 240) p.Add($"{w}x{h} é maior que a tela do jogo (320x240)");
        return new StrInfo(n, video, audio, (int)maxFrame, w, h, rate, stereo, p.Distinct().Take(8).ToList());
    }
}
