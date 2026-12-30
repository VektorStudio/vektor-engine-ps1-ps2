using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.Assets.Save;

/// <summary>Dados do cabeçalho "SC" (primeiros 512 bytes do primeiro bloco de um save).</summary>
public sealed record SaveHeaderInfo(string Title, ushort[] ClutBgr555, byte[][] IconFrames, int BlockCount = 1);

/// <summary>Arquivo de save para montar ou listar uma imagem de memory card.</summary>
public sealed record MemoryCardFile(string FileName, byte[] Data);

/// <summary>
/// Formato do memory card do PS1 (DT-11), conforme a documentação pública do hardware (nocash psx-spx,
/// "Memory Card Data Format"). Substitui os exportadores antigos, que gravavam o título em ASCII, inventavam
/// um "checksum XOR" no cabeçalho do save e geravam imagens .mcr com a lista de setores defeituosos zerada
/// (o que marca o setor 0 como defeituoso) e entradas de diretório apontando para blocos vazios.
/// <para>
/// Cartão: 128 KB = 16 blocos de 8 KB; bloco = 64 quadros de 128 bytes. O bloco 0 é o cabeçalho:
/// quadro 0 "MC", quadros 1..15 diretório (um por bloco de dados), 16..35 lista de setores defeituosos,
/// 36..55 dados de reposição, 63 cópia do quadro 0. Cada quadro de diretório/lista termina com o XOR dos
/// 127 bytes anteriores. Os blocos 1..15 guardam os arquivos; o primeiro bloco de cada arquivo começa com o
/// cabeçalho "SC": tipo 0x11..0x13 (quadros do ícone), nº de blocos, título Shift-JIS (64 bytes), paleta
/// BGR555 em 0x60 e quadros do ícone 16x16 4 bpp em 0x80, 0x100 e 0x180.
/// </para>
/// </summary>
public static class MemoryCardFormat
{
    public const int CardSize = 128 * 1024;
    public const int BlockSize = 8192;
    public const int FrameSize = 128;
    public const int HeaderSize = 512;
    public const int DataBlocks = 15;
    public const int MaxFileNameLength = 20;

    private const byte DirFirst = 0x51, DirMiddle = 0x52, DirLast = 0x53, DirFree = 0xA0;

    /// <summary>
    /// Tabela oficial da Sony ASCII → Shift-JIS para os símbolos (exemplo memcard/DONGLE/ASC2SJIS.C da
    /// Runtime Library 4.4), na ordem " !\"#$%&'()*+,-./" ":;<=>?@" "[\\]^_`" "{|}~". Dígitos começam em 0x824F,
    /// A-Z em 0x8260 e a-z em 0x8281. Antes o projeto usava o codepage 932, que diverge em 7 símbolos e manda
    /// " e ' para 0xEEFC/0xEEFB (extensões NEC/IBM, proibidas pelo TRC) — DT-51.
    /// </summary>
    private static readonly ushort[] s_sonySymbols =
    [
        0x8140, 0x8149, 0x8168, 0x8194, 0x8190, 0x8193, 0x8195, 0x8166, 0x8169, 0x816A, 0x8196, 0x817B, 0x8143, 0x817C, 0x8144, 0x815E,
        0x8146, 0x8147, 0x8171, 0x8181, 0x8172, 0x8148, 0x8197,
        0x816D, 0x818F, 0x816E, 0x814F, 0x8151, 0x8165,
        0x816F, 0x8162, 0x8170, 0x8150,
    ];

    /// <summary>
    /// P32 (12/11/2026, a análise Reversa): o save do jogo de PS1 em duas cópias alternadas (o memcard.c). A sequência e o
    /// CRC32 ficam nos últimos <see cref="TrailerSize"/> bytes do bloco: "SEQ2", a sequência, os bytes cobertos e o CRC32
    /// (polinômio 0xEDB88320) do bloco de 0 até o fim. Um save sem o fim (de antes) vale com sequência 0.
    /// </summary>
    public const int TrailerSize = 16;
    public const uint TrailerMagic = 0x32514553; // "SEQ2"

    private static readonly uint[] s_crcNibble =
    [
        0x00000000u, 0x1DB71064u, 0x3B6E20C8u, 0x26D930ACu, 0x76DC4190u, 0x6B6B51F4u, 0x4DB26158u, 0x5005713Cu,
        0xEDB88320u, 0xF00F9344u, 0xD6D6A3E8u, 0xCB61B38Cu, 0x9B64C2B0u, 0x86D3D2D4u, 0xA00AE278u, 0xBDBDF21Cu,
    ];

    /// <summary>P32: o CRC32 por nibble do memcard.c (a tabela de 16 entradas; o resultado é o CRC32 padrão).</summary>
    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint c = 0xFFFFFFFFu;
        foreach (byte b in data)
        {
            c ^= b;
            c = (c >> 4) ^ s_crcNibble[c & 15u];
            c = (c >> 4) ^ s_crcNibble[c & 15u];
        }
        return ~c;
    }

    /// <summary>P32: o nome da cópia B do save (o nome com um "B" no fim, ou a última letra trocada por "B" quando ele já
    /// tem as 20 letras do cartão), igual ao BuildPath do memcard.c.</summary>
    public static string CopyBName(string fileName)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        if (fileName.Length < MaxFileNameLength) return fileName + "B";
        return fileName[..^1] + (fileName[^1] == 'B' ? "C" : "B");
    }

    /// <summary>P32: a sequência do fim do bloco do save (0 = sem o fim, um save de antes; null = o CRC32 não confere).</summary>
    public static uint? SaveSequence(ReadOnlySpan<byte> block)
    {
        if (block.Length != BlockSize) return null;
        int ofs = BlockSize - TrailerSize;
        if (BinaryPrimitives.ReadUInt32LittleEndian(block[ofs..]) != TrailerMagic) return 0;
        uint seq = BinaryPrimitives.ReadUInt32LittleEndian(block[(ofs + 4)..]);
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(block[(ofs + 8)..]);
        uint crc = BinaryPrimitives.ReadUInt32LittleEndian(block[(ofs + 12)..]);
        if (size != (uint)ofs || seq == 0 || seq > 0x7FFFFFFFu || Crc32(block[..ofs]) != crc) return null;
        return seq;
    }

    /// <summary>Código Shift-JIS da Sony para um caractere ASCII imprimível (0x20..0x7E).</summary>
    public static ushort AsciiToSonySjis(char c)
    {
        if (c >= '0' && c <= '9') return (ushort)(0x824F + (c - '0'));
        if (c >= 'A' && c <= 'Z') return (ushort)(0x8260 + (c - 'A'));
        if (c >= 'a' && c <= 'z') return (ushort)(0x8281 + (c - 'a'));
        int i = c switch
        {
            >= ' ' and <= '/' => c - ' ',
            >= ':' and <= '@' => 16 + (c - ':'),
            >= '[' and <= '`' => 23 + (c - '['),
            >= '{' and <= '~' => 29 + (c - '{'),
            _ => -1,
        };
        if (i < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(c), "Só ASCII imprimível (0x20..0x7E).");
        }
        return s_sonySymbols[i];
    }

    /// <summary>
    /// Converte o título para Shift-JIS só com caracteres de 2 bytes permitidos pelo Technical Requirements
    /// Checklist da Sony (TRC 1.3, item 12.2.6): até 32 caracteres, sem ASCII, só "não-Kanji" (0x8140..0x84BE) e
    /// Kanji nível 1 (0x889F..0x9872). ASCII usa a tabela oficial da Sony; acentos são removidos antes (ç → c);
    /// qualquer outro caractere vira "？" (0x8148).
    /// </summary>
    public static byte[] EncodeTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Encoding sjis = Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
        var result = new byte[64];
        int len = 0;
        foreach (char c in title.Normalize(NormalizationForm.FormD))
        {
            if (len == 64) break;
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            ushort code = 0x8148; // "？"
            if (c >= ' ' && c <= '~')
            {
                code = AsciiToSonySjis(c);
            }
            else
            {
                try
                {
                    byte[] e = sjis.GetBytes(c.ToString());
                    if (e.Length == 2)
                    {
                        ushort v = (ushort)((e[0] << 8) | e[1]);
                        if ((v >= 0x8140 && v <= 0x84BE) || (v >= 0x889F && v <= 0x9872)) code = v;
                    }
                }
                catch (EncoderFallbackException)
                {
                    // sem representação: fica "？"
                }
            }
            result[len] = (byte)(code >> 8);
            result[len + 1] = (byte)code;
            len += 2;
        }
        return result;
    }

    /// <summary>Monta os 512 bytes do cabeçalho "SC" de um save.</summary>
    public static byte[] BuildSaveHeader(SaveHeaderInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (info.IconFrames.Length is < 1 or > 3)
        {
            throw new ArgumentException("O ícone precisa ter de 1 a 3 quadros.", nameof(info));
        }
        if (info.ClutBgr555.Length != 16)
        {
            throw new ArgumentException("A paleta do ícone precisa ter 16 cores.", nameof(info));
        }
        if (info.BlockCount is < 1 or > DataBlocks)
        {
            throw new ArgumentException("O save ocupa de 1 a 15 blocos.", nameof(info));
        }
        var h = new byte[HeaderSize];
        h[0] = (byte)'S';
        h[1] = (byte)'C';
        h[2] = (byte)(0x10 + info.IconFrames.Length);
        h[3] = (byte)info.BlockCount;
        EncodeTitle(info.Title).CopyTo(h, 4);
        for (int i = 0; i < 16; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(0x60 + i * 2), info.ClutBgr555[i]);
        }
        for (int f = 0; f < info.IconFrames.Length; f++)
        {
            if (info.IconFrames[f].Length != 128)
            {
                throw new ArgumentException("Cada quadro do ícone tem 128 bytes (16x16 a 4 bpp).", nameof(info));
            }
            info.IconFrames[f].CopyTo(h, 0x80 + f * 128);
        }
        return h;
    }

    /// <summary>Monta uma imagem de cartão (.mcr/.mcd, 128 KB) formatada e com os arquivos informados.</summary>
    public static byte[] BuildCardImage(IEnumerable<MemoryCardFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        byte[] card = new byte[CardSize];
        card[0] = (byte)'M';
        card[1] = (byte)'C';
        SealFrame(card, 0);
        for (int i = 1; i <= DataBlocks; i++)
        {
            int f = i * FrameSize;
            card[f] = DirFree;
            card[f + 8] = 0xFF;
            card[f + 9] = 0xFF;
            SealFrame(card, f);
        }
        for (int i = 16; i <= 35; i++)
        {
            int f = i * FrameSize;
            BinaryPrimitives.WriteUInt32LittleEndian(card.AsSpan(f), 0xFFFFFFFF); // nenhum setor defeituoso
            card[f + 8] = 0xFF;
            card[f + 9] = 0xFF;
            SealFrame(card, f);
        }
        Array.Copy(card, 0, card, 63 * FrameSize, FrameSize);

        int nextBlock = 1;
        foreach (MemoryCardFile file in files)
        {
            ValidateFileName(file.FileName);
            if (file.Data.Length == 0 || file.Data.Length % BlockSize != 0)
            {
                throw new ArgumentException($"{file.FileName}: o tamanho precisa ser múltiplo de 8192 bytes.", nameof(files));
            }
            int blocks = file.Data.Length / BlockSize;
            if (nextBlock + blocks - 1 > DataBlocks)
            {
                throw new ArgumentException($"{file.FileName}: não cabe no cartão (15 blocos).", nameof(files));
            }
            for (int b = 0; b < blocks; b++)
            {
                int blk = nextBlock + b;
                int f = blk * FrameSize;
                Array.Clear(card, f, FrameSize);
                card[f] = blocks == 1 || b == 0 ? DirFirst : (b == blocks - 1 ? DirLast : DirMiddle);
                if (b == 0)
                {
                    BinaryPrimitives.WriteUInt32LittleEndian(card.AsSpan(f + 4), (uint)file.Data.Length);
                    Encoding.ASCII.GetBytes(file.FileName).CopyTo(card, f + 10);
                }
                BinaryPrimitives.WriteUInt16LittleEndian(card.AsSpan(f + 8), b == blocks - 1 ? (ushort)0xFFFF : (ushort)(blk)); // próximo = índice 0-based
                SealFrame(card, f);
                Array.Copy(file.Data, b * BlockSize, card, blk * BlockSize, BlockSize);
            }
            nextBlock += blocks;
        }
        return card;
    }

    private static void ValidateFileName(string name)
    {
        // TRC 1.3, item 12.1.1: "?" e "*" são curingas da BIOS e não podem aparecer no nome
        if (string.IsNullOrEmpty(name) || name.Length > MaxFileNameLength || name.Any(c => c < 0x20 || c > 0x7E || c == '?' || c == '*'))
        {
            throw new ArgumentException($"Nome de arquivo do cartão inválido: '{name}' (ASCII, 1 a 20 caracteres, sem '?' nem '*').", nameof(name));
        }
    }

    private static void SealFrame(byte[] card, int offset)
    {
        byte x = 0;
        for (int i = 0; i < FrameSize - 1; i++)
        {
            x ^= card[offset + i];
        }
        card[offset + FrameSize - 1] = x;
    }

    /// <summary>
    /// Confere uma imagem de cartão: assinatura, checksums dos quadros, encadeamento dos blocos e o cabeçalho
    /// "SC" de cada arquivo. Devolve os problemas encontrados e os arquivos lidos.
    /// </summary>
    public static (List<string> Problems, List<MemoryCardFile> Files) Validate(ReadOnlySpan<byte> card)
    {
        var problems = new List<string>();
        var files = new List<MemoryCardFile>();
        if (card.Length != CardSize)
        {
            problems.Add(string.Create(CultureInfo.InvariantCulture, $"tamanho {card.Length} (esperado {CardSize})"));
            return (problems, files);
        }
        if (card[0] != 'M' || card[1] != 'C')
        {
            problems.Add("quadro 0 sem a assinatura \"MC\" (cartão não formatado)");
            return (problems, files);
        }
        for (int i = 0; i <= 35; i++)
        {
            byte x = 0;
            for (int k = 0; k < FrameSize - 1; k++)
            {
                x ^= card[i * FrameSize + k];
            }
            if (x != card[i * FrameSize + FrameSize - 1])
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"quadro {i}: checksum incorreto"));
            }
        }
        for (int i = 1; i <= DataBlocks; i++)
        {
            ReadOnlySpan<byte> dir = card.Slice(i * FrameSize, FrameSize);
            if (dir[0] != DirFirst)
            {
                continue;
            }
            int size = (int)BinaryPrimitives.ReadUInt32LittleEndian(dir[4..]);
            string name = Encoding.ASCII.GetString(dir.Slice(10, 21)).TrimEnd('\0');
            int end = name.IndexOf('\0', StringComparison.Ordinal);
            if (end >= 0) name = name[..end];
            if (size <= 0 || size % BlockSize != 0 || size > DataBlocks * BlockSize)
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: tamanho inválido {size}"));
                continue;
            }
            var data = new byte[size];
            int blk = i;
            bool ok = true;
            for (int b = 0; b < size / BlockSize; b++)
            {
                if (blk < 1 || blk > DataBlocks)
                {
                    problems.Add($"{name}: encadeamento de blocos quebrado");
                    ok = false;
                    break;
                }
                card.Slice(blk * BlockSize, BlockSize).CopyTo(data.AsSpan(b * BlockSize));
                ushort next = BinaryPrimitives.ReadUInt16LittleEndian(card[(blk * FrameSize + 8)..]);
                blk = next == 0xFFFF ? -1 : next + 1;
            }
            if (!ok) continue;
            if (data[0] != 'S' || data[1] != 'C')
            {
                problems.Add($"{name}: primeiro bloco sem o cabeçalho \"SC\"");
            }
            else if (data[2] is < 0x11 or > 0x13)
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: tipo de ícone 0x{data[2]:X2} inválido"));
            }
            files.Add(new MemoryCardFile(name, data));
        }
        return (problems, files);
    }

    /// <summary>
    /// Gera o código C com o cabeçalho "SC" pronto (512 bytes) para o jogo gravar no início do save, mais o nome
    /// do arquivo no cartão e o título em ASCII para exibição.
    /// </summary>
    public static string GenerateCSource(string fileName, string title, byte[] header)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(title);
        ValidateFileName(fileName);
        if (header.Length != HeaderSize)
        {
            throw new ArgumentException("O cabeçalho SC tem 512 bytes.", nameof(header));
        }
        var sb = new StringBuilder();
        sb.AppendLine("/* Gerado pelo PS1 Engine Studio (MemoryCardFormat). Não edite à mão. */");
        sb.AppendLine("#include \"save_mc_data.h\"");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"const char g_SaveMcFileName[] = \"{EscapeC(fileName)}\";");
        sb.AppendLine(CultureInfo.InvariantCulture, $"const char g_SaveMcTitle[] = \"{EscapeC(new string(title.Where(c => c >= 0x20 && c < 0x7F).ToArray()))}\";");
        sb.AppendLine();
        sb.AppendLine("/* Cabeçalho \"SC\": tipo, blocos, título Shift-JIS, paleta do ícone (0x60) e quadros do ícone (0x80) */");
        sb.AppendLine("const uint8_t g_SaveMcHeader[SAVE_MC_HEADER_SIZE] = {");
        for (int i = 0; i < header.Length; i += 16)
        {
            sb.Append("   ");
            for (int k = i; k < i + 16; k++)
            {
                sb.Append(CultureInfo.InvariantCulture, $" 0x{header[k]:X2}{(k == header.Length - 1 ? "" : ",")}");
            }
            sb.AppendLine();
        }
        sb.AppendLine("};");
        return sb.ToString();
    }

    /// <summary>Cabeçalho C correspondente a <see cref="GenerateCSource"/>.</summary>
    public static string GenerateCHeader() =>
        "/* Gerado pelo PS1 Engine Studio (MemoryCardFormat). Não edite à mão. */\n" +
        "#ifndef SAVE_MC_DATA_H\n#define SAVE_MC_DATA_H\n\n#include <stdint.h>\n\n" +
        "#define SAVE_MC_HEADER_SIZE 512\n\n" +
        "/* Nome do arquivo no cartão (ex.: \"BASLUS-01001SAVE\"); o caminho na BIOS é \"bu00:\" + nome */\n" +
        "extern const char g_SaveMcFileName[];\n" +
        "/* Título em ASCII, só para exibição no jogo (no cabeçalho ele vai em Shift-JIS) */\n" +
        "extern const char g_SaveMcTitle[];\n" +
        "/* Cabeçalho \"SC\" pronto: os primeiros 512 bytes do save */\n" +
        "extern const uint8_t g_SaveMcHeader[SAVE_MC_HEADER_SIZE];\n\n" +
        "#endif /* SAVE_MC_DATA_H */\n";

    private static string EscapeC(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
}
