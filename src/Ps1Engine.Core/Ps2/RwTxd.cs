using System.Buffers.Binary;
using System.Text;

namespace Ps1Engine.Core.Ps2;

/// <summary>Uma textura de um dicionário RenderWare, já em RGBA de 8 bits por canal (linha a linha, de cima para baixo).</summary>
public sealed record RwTextura(string Nome, int Largura, int Altura, byte[] Rgba);

/// <summary>
/// Leitor próprio de dicionários de textura RenderWare (<c>.txd</c>) de PC (Direct3D 8 e 9), escrito a partir da
/// descrição pública do formato: o dicionário (bloco 0x16) tem as texturas nativas (0x15), cada uma com a plataforma,
/// o nome, o formato do raster, o tamanho e os níveis de mipmap; só o nível 0 é lido. Formatos: 8888, 888 (X8R8G8B8),
/// 565, 1555, 4444, paleta de 8 e de 4 bits e DXT1/3/5. O <c>.txd</c> de PS2 (dados reorganizados para o GS) é lido pelo
/// <see cref="RwTxdPs2"/>.
/// </summary>
public static class RwTxd
{
    public const uint TipoDicionario = 0x16, TipoTexturaNativa = 0x15;
    public const uint PlataformaD3D8 = 8, PlataformaD3D9 = 9, PlataformaPs2 = 0x00325350; // "PS2\0"

    // os formatos do raster (bits 8 a 11) e os bits de paleta
    private const int Fmt1555 = 0x100, Fmt565 = 0x200, Fmt4444 = 0x300, FmtLum8 = 0x400, Fmt8888 = 0x500, Fmt888 = 0x600, Fmt555 = 0xA00;
    private const int Pal8 = 0x2000, Pal4 = 0x4000;

    public static List<RwTextura> Ler(string arquivo) => Ler(File.ReadAllBytes(arquivo));

    public static List<RwTextura> Ler(byte[] d)
    {
        if (d.Length < 24 || BinaryPrimitives.ReadUInt32LittleEndian(d) != TipoDicionario)
            throw new InvalidDataException("Não é um dicionário de texturas RenderWare (.txd): o 1º bloco não é o 0x16.");
        int fim = Math.Min(d.Length, 12 + BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(4)));
        if (fim < d.Length) fim = d.Length; // o mesmo defeito de tamanho declarado menor dos exportadores antigos
        var r = new List<RwTextura>();
        for (int o = 12; o + 12 <= fim;)
        {
            uint tipo = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(o));
            int tam = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(o + 4));
            if (tam < 0 || o + 12 + tam > d.Length) throw new InvalidDataException($"Bloco 0x{tipo:X} na posição {o} passa do fim.");
            if (tipo == TipoTexturaNativa) r.Add(Textura(d, o + 12, o + 12 + tam));
            o += 12 + tam;
        }
        return r;
    }

    private static RwTextura Textura(byte[] d, int ini, int fim)
    {
        // o 1º filho é o struct (bloco 0x01) com os dados
        if (BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(ini)) != 1) throw new InvalidDataException("Textura nativa sem o struct.");
        int s = ini + 12, sfim = s + BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(ini + 4));
        if (sfim > fim) throw new InvalidDataException("O struct da textura passa do bloco.");
        uint plat = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(s));
        string Nome(int o) => Encoding.ASCII.GetString(d, o, 32).Split('\0')[0];
        string nome = Nome(s + 8);
        if (plat == PlataformaPs2) return RwTxdPs2.Ler(d, ini, fim); // o nome, a imagem e a paleta ficam em outros blocos
        if (plat != PlataformaD3D8 && plat != PlataformaD3D9) throw new InvalidDataException($"A textura '{nome}' é da plataforma 0x{plat:X}, que não é lida.");
        int raster = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(s + 72));
        uint fmt9 = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(s + 76));
        int w = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(s + 80)), h = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(s + 82));
        int compressao = plat == PlataformaD3D8 ? d[s + 87] : 0; // D3D8: 1, 3 ou 5 = DXT; D3D9: pelo FourCC
        string fourcc = plat == PlataformaD3D9 && fmt9 > 0xFF ? Encoding.ASCII.GetString(d, s + 76, 4) : "";
        if (fourcc.StartsWith("DXT", StringComparison.Ordinal)) compressao = fourcc[3] - '0';
        if (w <= 0 || h <= 0 || w > 4096 || h > 4096) throw new InvalidDataException($"A textura '{nome}' tem tamanho {w}x{h}.");
        int o = s + 88;
        byte[]? paleta = null;
        if ((raster & (Pal8 | Pal4)) != 0)
        {
            int n = (raster & Pal8) != 0 ? 256 : 16;
            paleta = d.AsSpan(o, n * 4).ToArray(); // RGBA
            o += n * 4;
        }
        int tamanho = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(o));
        o += 4;
        if (tamanho < 0 || o + tamanho > sfim) throw new InvalidDataException($"Os pixels da textura '{nome}' passam do bloco.");
        ReadOnlySpan<byte> px = d.AsSpan(o, tamanho);
        byte[] rgba = compressao switch
        {
            1 or 3 or 5 => Dxt(px, w, h, compressao),
            0 => SemCompressao(px, w, h, raster & 0xF00, paleta, (raster & Pal4) != 0, nome),
            _ => throw new InvalidDataException($"A textura '{nome}' usa a compressão DXT{compressao}, que não existe."),
        };
        return new RwTextura(nome, w, h, rgba);
    }

    private static byte[] SemCompressao(ReadOnlySpan<byte> p, int w, int h, int fmt, byte[]? paleta, bool pal4, string nome)
    {
        var o = new byte[w * h * 4];
        if (paleta != null)
        {
            int precisa = pal4 ? (w * h + 1) / 2 : w * h;
            if (p.Length < precisa) throw new InvalidDataException($"A textura '{nome}' tem menos pixels que {w}x{h}.");
            for (int i = 0; i < w * h; i++)
            {
                int k = pal4 ? (p[i / 2] >> (i % 2 * 4)) & 0xF : p[i];
                paleta.AsSpan(k * 4, 4).CopyTo(o.AsSpan(i * 4));
            }
            return o;
        }
        int bpp = fmt is Fmt8888 or Fmt888 ? 4 : fmt == FmtLum8 ? 1 : 2;
        if (p.Length < w * h * bpp) throw new InvalidDataException($"A textura '{nome}' tem menos pixels que {w}x{h}.");
        for (int i = 0; i < w * h; i++)
        {
            byte r, g, b, a = 255;
            if (bpp == 4)
            {
                // A8R8G8B8 / X8R8G8B8 em little-endian: bytes B, G, R, A
                b = p[i * 4];
                g = p[i * 4 + 1];
                r = p[i * 4 + 2];
                if (fmt == Fmt8888) a = p[i * 4 + 3];
            }
            else if (bpp == 1)
            {
                r = g = b = p[i];
            }
            else
            {
                int v = BinaryPrimitives.ReadUInt16LittleEndian(p[(i * 2)..]);
                switch (fmt)
                {
                    case Fmt565:
                        (r, g, b) = (Cinco(v >> 11), Seis(v >> 5), Cinco(v));
                        break;
                    case Fmt1555:
                    case Fmt555:
                        (r, g, b) = (Cinco(v >> 10), Cinco(v >> 5), Cinco(v));
                        if (fmt == Fmt1555) a = (byte)((v & 0x8000) != 0 ? 255 : 0);
                        break;
                    case Fmt4444:
                        (a, r, g, b) = ((byte)((v >> 12 & 15) * 17), (byte)((v >> 8 & 15) * 17), (byte)((v >> 4 & 15) * 17), (byte)((v & 15) * 17));
                        break;
                    default:
                        throw new InvalidDataException($"A textura '{nome}' usa o formato de raster 0x{fmt:X}, que não é lido.");
                }
            }
            o[i * 4] = r;
            o[i * 4 + 1] = g;
            o[i * 4 + 2] = b;
            o[i * 4 + 3] = a;
        }
        return o;
    }

    private static byte Cinco(int v) => (byte)(((v & 31) * 255 + 15) / 31);

    private static byte Seis(int v) => (byte)(((v & 63) * 255 + 31) / 63);

    /// <summary>DXT1/3/5 (blocos de 4x4): as 2 cores 565 e os índices de 2 bits; DXT3 com alfa de 4 bits; DXT5 com alfa interpolado.</summary>
    public static byte[] Dxt(ReadOnlySpan<byte> p, int w, int h, int tipo)
    {
        int bloco = tipo == 1 ? 8 : 16, bw = (w + 3) / 4, bh = (h + 3) / 4;
        if (p.Length < bw * bh * bloco) throw new InvalidDataException($"DXT{tipo}: faltam blocos para {w}x{h}.");
        var o = new byte[w * h * 4];
        Span<byte> cor = stackalloc byte[16];
        Span<byte> alfa = stackalloc byte[16];
        for (int by = 0; by < bh; by++)
        {
            for (int bx = 0; bx < bw; bx++)
            {
                ReadOnlySpan<byte> b = p.Slice((by * bw + bx) * bloco, bloco);
                ReadOnlySpan<byte> c = tipo == 1 ? b : b[8..];
                int c0 = BinaryPrimitives.ReadUInt16LittleEndian(c), c1 = BinaryPrimitives.ReadUInt16LittleEndian(c[2..]);
                (int R, int G, int B)[] k = new (int, int, int)[4];
                k[0] = (Cinco(c0 >> 11), Seis(c0 >> 5), Cinco(c0));
                k[1] = (Cinco(c1 >> 11), Seis(c1 >> 5), Cinco(c1));
                bool quatro = tipo != 1 || c0 > c1;
                if (quatro)
                {
                    k[2] = ((2 * k[0].R + k[1].R) / 3, (2 * k[0].G + k[1].G) / 3, (2 * k[0].B + k[1].B) / 3);
                    k[3] = ((k[0].R + 2 * k[1].R) / 3, (k[0].G + 2 * k[1].G) / 3, (k[0].B + 2 * k[1].B) / 3);
                }
                else
                {
                    k[2] = ((k[0].R + k[1].R) / 2, (k[0].G + k[1].G) / 2, (k[0].B + k[1].B) / 2);
                    k[3] = (0, 0, 0);
                }
                uint idx = BinaryPrimitives.ReadUInt32LittleEndian(c[4..]);
                for (int i = 0; i < 16; i++)
                {
                    cor[i] = (byte)((idx >> (2 * i)) & 3);
                    alfa[i] = (byte)(tipo == 1 && !quatro && cor[i] == 3 ? 0 : 255);
                }
                if (tipo == 3)
                {
                    for (int i = 0; i < 16; i++) alfa[i] = (byte)(((b[i / 2] >> (i % 2 * 4)) & 15) * 17);
                }
                else if (tipo == 5)
                {
                    int a0 = b[0], a1 = b[1];
                    ulong bits = 0;
                    for (int i = 0; i < 6; i++) bits |= (ulong)b[2 + i] << (8 * i);
                    for (int i = 0; i < 16; i++)
                    {
                        int j = (int)((bits >> (3 * i)) & 7);
                        alfa[i] = (byte)(j == 0 ? a0 : j == 1 ? a1
                            : a0 > a1 ? ((8 - j) * a0 + (j - 1) * a1) / 7
                            : j == 6 ? 0 : j == 7 ? 255 : ((6 - j) * a0 + (j - 1) * a1) / 5);
                    }
                }
                for (int i = 0; i < 16; i++)
                {
                    int x = bx * 4 + i % 4, y = by * 4 + i / 4;
                    if (x >= w || y >= h) continue;
                    int t = (y * w + x) * 4;
                    var (r, g, bb) = k[cor[i]];
                    o[t] = (byte)r;
                    o[t + 1] = (byte)g;
                    o[t + 2] = (byte)bb;
                    o[t + 3] = alfa[i];
                }
            }
        }
        return o;
    }
}
