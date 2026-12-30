using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.CdRom;

/// <summary>Faixa lida de um arquivo .cue para montar a TOC do .VCD (POPStarter / POPS no PS2).</summary>
public sealed record FaixaCue(int Numero, bool DadosMode2, int Index01Setores);

/// <summary>
/// Resultado da conversão de uma imagem .bin/.cue do PS1 para .VCD (Virtual CD do POPS/POPStarter no PS2).
/// </summary>
public sealed record ResultadoVcd(string CaminhoVcd, long TamanhoBytes, uint TotalSetores, int TotalFaixas, string GuiaPs2);

/// <summary>
/// Conversor nativo de imagem .BIN/.CUE (2352 bytes/setor) para .VCD compatível com POPStarter / POPS no PS2:
/// - Cabeçalho de 1 MiB (0x100000 bytes):
///   - 0x0000..0x03FF: entradas TOC de 10 bytes (descritores Red Book A0, A1, A2 e faixas 01..N em BCD + pregap 150);
///   - 0x0400: assinatura "kHn" (compatibilidade POPStarter);
///   - 0x0408 e 0x040C: quantidade total de setores da imagem (uint32 little-endian);
/// - 0x100000 em diante: setores brutos (2352 bytes) copiados diretamente do .BIN.
/// </summary>
public static partial class PopstarterVcd
{
    public const int HeaderBytes = 0x100000; // 1 MiB
    public const int SectorRawBytes = 2352;
    private const int InitialPregapFrames = 150; // 00:02:00

    [GeneratedRegex(@"^\s*FILE\s+(?:""([^""]+)""|(\S+))\s+BINARY", RegexOptions.IgnoreCase)]
    private static partial Regex RegexFile();

    [GeneratedRegex(@"^\s*TRACK\s+(\d+)\s+(MODE2/2352|MODE1/2352|AUDIO)", RegexOptions.IgnoreCase)]
    private static partial Regex RegexTrack();

    [GeneratedRegex(@"^\s*INDEX\s+01\s+(\d+):(\d+):(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex RegexIndex01();

    private static byte ToBcd(int value)
    {
        int clamped = Math.Clamp(value, 0, 99);
        return (byte)(((clamped / 10) << 4) | (clamped % 10));
    }

    private static (byte M, byte S, byte F) SectorsToMsfBcd(uint lbaPlusPregap)
    {
        int totalFrames = checked((int)lbaPlusPregap);
        int m = totalFrames / (75 * 60);
        int rem = totalFrames % (75 * 60);
        int s = rem / 75;
        int f = rem % 75;
        return (ToBcd(m), ToBcd(s), ToBcd(f));
    }

    public static (string BinPath, List<FaixaCue> Faixas) LerCue(string cuePath)
    {
        if (!File.Exists(cuePath)) throw new FileNotFoundException($"Arquivo .cue não encontrado: {cuePath}", cuePath);
        string dir = Path.GetDirectoryName(Path.GetFullPath(cuePath))!;
        string? binPath = null;
        var faixas = new List<FaixaCue>();
        int curTrack = -1;
        bool curMode2 = true;
        bool curRecorded = false;

        foreach (string raw in File.ReadLines(cuePath))
        {
            Match mf = RegexFile().Match(raw);
            if (mf.Success && binPath == null)
            {
                string rel = mf.Groups[1].Success ? mf.Groups[1].Value : mf.Groups[2].Value;
                binPath = Path.IsPathRooted(rel) ? rel : Path.Combine(dir, rel);
                continue;
            }
            Match mt = RegexTrack().Match(raw);
            if (mt.Success)
            {
                curTrack = int.Parse(mt.Groups[1].Value, CultureInfo.InvariantCulture);
                curMode2 = !mt.Groups[2].Value.Equals("AUDIO", StringComparison.OrdinalIgnoreCase);
                curRecorded = false;
                continue;
            }
            Match mi = RegexIndex01().Match(raw);
            if (mi.Success && curTrack > 0 && !curRecorded)
            {
                int m = int.Parse(mi.Groups[1].Value, CultureInfo.InvariantCulture);
                int s = int.Parse(mi.Groups[2].Value, CultureInfo.InvariantCulture);
                int f = int.Parse(mi.Groups[3].Value, CultureInfo.InvariantCulture);
                int lba = ((m * 60) + s) * 75 + f;
                faixas.Add(new FaixaCue(curTrack, curMode2, lba));
                curRecorded = true;
            }
        }

        if (binPath == null || !File.Exists(binPath))
            throw new FileNotFoundException($"Arquivo .bin referenciado pelo .cue não encontrado: {binPath ?? "(nenhum FILE)"}");
        if (faixas.Count == 0)
            faixas.Add(new FaixaCue(1, true, 0));

        return (binPath, faixas);
    }

    /// <summary>Monta o cabeçalho de 1 MiB do formato .VCD a partir das faixas e do número total de setores de 2352 bytes.</summary>
    public static byte[] CriarCabecalho(IReadOnlyList<FaixaCue> faixas, uint totalSectors)
    {
        if (faixas.Count == 0) throw new ArgumentException("Pelo menos 1 faixa é obrigatória.", nameof(faixas));
        var h = new byte[HeaderBytes];

        void WriteTocEntry(int slot, byte ctrlAdr, byte point, byte pm, byte ps, byte pf)
        {
            int off = slot * 10;
            if (off + 10 > 0x400) return;
            h[off + 0] = ctrlAdr;
            h[off + 1] = 0x00;
            h[off + 2] = point;
            h[off + 3] = 0x00;
            h[off + 4] = 0x00;
            h[off + 5] = 0x00;
            h[off + 6] = 0x00;
            h[off + 7] = pm;
            h[off + 8] = ps;
            h[off + 9] = pf;
        }

        FaixaCue first = faixas[0];
        FaixaCue last = faixas[^1];
        byte ctrlFirst = first.DadosMode2 ? (byte)0x41 : (byte)0x01;
        byte ctrlLast = last.DadosMode2 ? (byte)0x41 : (byte)0x01;

        // A0: 1a faixa + tipo de disco (0x20 = XA Mode 2 / PlayStation)
        WriteTocEntry(0, ctrlFirst, 0xA0, ToBcd(first.Numero), first.DadosMode2 ? (byte)0x20 : (byte)0x00, 0x00);
        // A1: ultima faixa
        WriteTocEntry(1, ctrlLast, 0xA1, ToBcd(last.Numero), 0x00, 0x00);
        // A2: Lead-Out (totalSectors + pregap 150)
        var (lm, ls, lf) = SectorsToMsfBcd(checked(totalSectors + InitialPregapFrames));
        WriteTocEntry(2, ctrlLast, 0xA2, lm, ls, lf);

        int slot = 3;
        foreach (FaixaCue t in faixas)
        {
            byte ctrl = t.DadosMode2 ? (byte)0x41 : (byte)0x01;
            var (tm, ts, tf) = SectorsToMsfBcd(checked((uint)t.Index01Setores + InitialPregapFrames));
            WriteTocEntry(slot++, ctrl, ToBcd(t.Numero), tm, ts, tf);
        }

        // 0x0400: assinatura POPStarter ("kHn\0") + contagem total de setores em 0x0408 e 0x040C
        h[0x0400] = (byte)'k';
        h[0x0401] = (byte)'H';
        h[0x0402] = (byte)'n';
        h[0x0403] = 0x00;
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(0x0408), totalSectors);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(0x040C), totalSectors);
        return h;
    }

    public static ResultadoVcd ConverterCueParaVcd(string cuePath, string vcdOutputPath)
    {
        var (binPath, faixas) = LerCue(cuePath);
        long binSize = new FileInfo(binPath).Length;
        if (binSize == 0 || binSize % SectorRawBytes != 0)
            throw new InvalidDataException($"O arquivo .bin ({binSize} bytes) não é múltiplo exato de {SectorRawBytes} bytes.");

        uint sectors = checked((uint)(binSize / SectorRawBytes));
        byte[] header = CriarCabecalho(faixas, sectors);

        string outFull = Path.GetFullPath(vcdOutputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(outFull)!);
        using (var dst = new FileStream(outFull, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
        {
            dst.Write(header, 0, header.Length);
            using var src = new FileStream(binPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
            src.CopyTo(dst, 65536);
        }

        string nomeVcd = Path.GetFileName(outFull);
        string nomeBase = Path.GetFileNameWithoutExtension(outFull);
        string guiaPath = Path.Combine(Path.GetDirectoryName(outFull)!, "LEIA_PS2_POPSTARTER.txt");
        string guia = $"""
            COMO TESTAR SEU JOGO DE PS1 NO PS2 VIA POPSTARTER / OPL
            ======================================================
            Arquivo gerado: {nomeVcd} ({sectors} setores, {faixas.Count} faixa(s))

            1) VIA PENDRIVE USB NO OPL:
               - Crie na raiz do pendrive FAT32 a pasta: POPS\
               - Copie para dentro de POPS\:
                 * {nomeVcd}
                 * POPS_IOX.PAK  (arquivo do sistema POPS, obtido separadamente pelo usuário)
                 * POPSTARTER.ELF renomeado para XX.{nomeBase}.ELF
               - Abra o OPL no PS2 (aba PS1 Games) e inicie o jogo.

            2) VIA REDE SMB (PASTA COMPARTILHADA DO OPL):
               - Copie {nomeVcd} para a pasta POPS\ do compartilhamento SMB
               - Renomeie POPSTARTER.ELF para SB.{nomeBase}.ELF dentro da mesma pasta POPS\.

            3) DIAGNÓSTICO NA TELA DURANTE O JOGO:
               - No controle do PS2/PS1, aperte L1 + R1 + SELECT ao mesmo tempo para abrir/fechar
                 os contadores em tempo real (FPS, CPU, GPU, Cache de VRAM, Stack e Sala atual).

            OBSERVAÇÃO DE FIDELIDADE:
               - O POPStarter é ótimo para testar jogabilidade, controles, câmeras e puzzles direto na TV.
               - Para testar precisão de CD-DA/XA streaming 2x real, grave também o .BIN/.CUE em CD-R
                 ou confira no DuckStation.
            """;
        File.WriteAllText(guiaPath, guia, new UTF8Encoding(false));
        return new ResultadoVcd(outFull, HeaderBytes + binSize, sectors, faixas.Count, guiaPath);
    }
}
