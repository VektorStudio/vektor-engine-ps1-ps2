using System.Buffers.Binary;
using System.IO.Compression;

namespace Ps1Engine.Core.Ps2.Modelagem;

/// <summary>O relevo lido: a grade de alturas em metros (linha a linha, do norte para o sul), o tamanho e o pixel.</summary>
public sealed record Relevo(int Largura, int Altura, float[] Metros, double PixelX, double PixelY, bool EmGraus, double Latitude);

/// <summary>
/// O leitor próprio de GeoTIFF (item 38, a seção 1 da aba Modelagem 3D): o relevo SRTM ou Copernicus GLO-30 (uso
/// comercial com a atribuição) vira o mapa de altura do <see cref="Ps2Terreno"/>. Lê o TIFF de uma banda (as duas ordens
/// de bytes) em faixas ou em ladrilhos, sem compressão, LZW ou Deflate, com o preditor 1, 2 (horizontal) ou 3 (o de
/// ponto flutuante), e as amostras de 8 ou 16 bits (com ou sem sinal) e float de 32 bits; o "sem dado" (a marca 42113
/// do GDAL, ou abaixo de -1000 m) vira a altura mais baixa. O tamanho do pixel vem da marca 33550 (o ModelPixelScale);
/// em graus, a latitude vem do 33922 (o ModelTiepoint).
/// </summary>
public static class GeoTiff
{
    private sealed class Leitor(byte[] d, bool be)
    {
        public readonly byte[] D = d;
        public readonly bool Be = be;
        public ushort U16(long o) => Be ? BinaryPrimitives.ReadUInt16BigEndian(D.AsSpan((int)o)) : BinaryPrimitives.ReadUInt16LittleEndian(D.AsSpan((int)o));
        public uint U32(long o) => Be ? BinaryPrimitives.ReadUInt32BigEndian(D.AsSpan((int)o)) : BinaryPrimitives.ReadUInt32LittleEndian(D.AsSpan((int)o));
        public double F64(long o) => BitConverter.Int64BitsToDouble(Be ? BinaryPrimitives.ReadInt64BigEndian(D.AsSpan((int)o)) : BinaryPrimitives.ReadInt64LittleEndian(D.AsSpan((int)o)));
    }

    private static int TamanhoTipo(int tipo) => tipo switch { 1 or 2 or 6 or 7 => 1, 3 or 8 => 2, 4 or 9 or 11 => 4, 5 or 10 or 12 => 8, _ => 1 };

    public static Relevo Ler(byte[] d)
    {
        if (d.Length < 8) throw new InvalidDataException("não é um TIFF");
        bool be = d[0] == 'M' && d[1] == 'M';
        if (!be && !(d[0] == 'I' && d[1] == 'I')) throw new InvalidDataException("não é um TIFF");
        var r = new Leitor(d, be);
        if (r.U16(2) != 42) throw new InvalidDataException("o TIFF grande (BigTIFF) não é aceito: exporte o recorte como TIFF comum");
        long ifd = r.U32(4);
        int n = r.U16(ifd);
        var tags = new Dictionary<int, (int Tipo, uint Qtd, long Valor)>();
        for (int i = 0; i < n; i++)
        {
            long e = ifd + 2 + i * 12;
            int tag = r.U16(e), tipo = r.U16(e + 2);
            uint qtd = r.U32(e + 4);
            long valor = (long)TamanhoTipo(tipo) * qtd <= 4 ? e + 8 : r.U32(e + 8);
            tags[tag] = (tipo, qtd, valor);
        }
        long[] Valores(int tag)
        {
            if (!tags.TryGetValue(tag, out var t)) return [];
            var v = new long[t.Qtd];
            for (int i = 0; i < t.Qtd; i++) v[i] = t.Tipo == 3 ? r.U16(t.Valor + i * 2) : r.U32(t.Valor + i * 4);
            return v;
        }
        long Um(int tag, long padrao) => Valores(tag) is { Length: > 0 } v ? v[0] : padrao;
        int w = (int)Um(256, 0), h = (int)Um(257, 0);
        int bits = (int)Um(258, 8), comp = (int)Um(259, 1), amostras = (int)Um(277, 1), pred = (int)Um(317, 1), formato = (int)Um(339, 1);
        if (w <= 0 || h <= 0 || (long)w * h > 64L * 1024 * 1024) throw new InvalidDataException($"o tamanho {w}x{h} não vale");
        if (amostras != 1) throw new InvalidDataException("o relevo tem de ter uma banda só (a altura)");
        if (bits is not (8 or 16 or 32) || (bits == 32 && formato != 3 && formato != 2 && formato != 1)) throw new InvalidDataException($"amostras de {bits} bits não são aceitas");
        if (comp is not (1 or 5 or 8 or 32946)) throw new InvalidDataException($"a compressão {comp} não é aceita (use sem compressão, LZW ou Deflate)");
        int bpa = bits / 8;
        var metros = new float[w * h];
        bool ladrilhos = tags.ContainsKey(322);
        int lw = ladrilhos ? (int)Um(322, w) : w, lh = ladrilhos ? (int)Um(323, h) : (int)Math.Min(Um(278, h), h);
        long[] offs = ladrilhos ? Valores(324) : Valores(273), tams = ladrilhos ? Valores(325) : Valores(279);
        int porLinha = ladrilhos ? (w + lw - 1) / lw : 1;
        for (int b = 0; b < offs.Length; b++)
        {
            byte[] bruto = d.AsSpan((int)offs[b], (int)Math.Min(tams.Length > b ? tams[b] : d.Length - offs[b], d.Length - offs[b])).ToArray();
            byte[] dados = comp switch
            {
                5 => Lzw(bruto, lw * lh * bpa),
                8 or 32946 => Inflar(bruto),
                _ => bruto,
            };
            int x0 = ladrilhos ? (b % porLinha) * lw : 0, y0 = ladrilhos ? (b / porLinha) * lh : b * lh;
            int linhas = Math.Min(lh, h - y0);
            if (linhas <= 0) continue;
            for (int yy = 0; yy < linhas; yy++)
            {
                int ini = yy * lw * bpa;
                if (ini + lw * bpa > dados.Length) break;
                var linha = dados.AsSpan(ini, lw * bpa);
                if (pred == 2) DesfazerHorizontal(linha, lw, bpa, be);
                else if (pred == 3) DesfazerFlutuante(linha, lw, bpa);
                for (int xx = 0; xx < lw && x0 + xx < w; xx++)
                {
                    float v;
                    int o = xx * bpa;
                    if (pred == 3) v = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32BigEndian(linha[o..]));
                    else if (bits == 8) v = formato == 2 ? (sbyte)linha[o] : linha[o];
                    else if (bits == 16) { ushort u = be ? BinaryPrimitives.ReadUInt16BigEndian(linha[o..]) : BinaryPrimitives.ReadUInt16LittleEndian(linha[o..]); v = formato == 2 ? (short)u : u; }
                    else
                    {
                        uint u = be ? BinaryPrimitives.ReadUInt32BigEndian(linha[o..]) : BinaryPrimitives.ReadUInt32LittleEndian(linha[o..]);
                        v = formato == 3 ? BitConverter.Int32BitsToSingle((int)u) : formato == 2 ? (int)u : u;
                    }
                    metros[(y0 + yy) * w + x0 + xx] = v;
                }
            }
        }
        // o "sem dado": a marca do GDAL ou valores absurdos viram a menor altura de verdade
        float? semDado = null;
        if (tags.TryGetValue(42113, out var nd))
        {
            string s = System.Text.Encoding.ASCII.GetString(d, (int)nd.Valor, (int)nd.Qtd).Trim('\0', ' ');
            if (float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float sv)) semDado = sv;
        }
        bool Valido(float v) => !float.IsNaN(v) && v > -1000f && v < 10000f && (semDado is not { } sd || v != sd);
        float minimo = metros.Where(Valido).DefaultIfEmpty(0f).Min();
        for (int i = 0; i < metros.Length; i++) if (!Valido(metros[i])) metros[i] = minimo;
        double px = 1, py = 1, lat = 0;
        if (tags.TryGetValue(33550, out var esc) && esc.Qtd >= 2)
        {
            px = r.F64(esc.Valor);
            py = r.F64(esc.Valor + 8);
        }
        if (tags.TryGetValue(33922, out var tp) && tp.Qtd >= 6) lat = r.F64(tp.Valor + 32);
        bool graus = px < 0.01 && py < 0.01; // o pixel em graus (1 segundo = 0,000278°); em metros ele é bem maior
        return new Relevo(w, h, metros, px, py, graus, lat);
    }

    private static byte[] Inflar(byte[] d)
    {
        using var entrada = new MemoryStream(d);
        using var z = new ZLibStream(entrada, CompressionMode.Decompress);
        using var saida = new MemoryStream();
        z.CopyTo(saida);
        return saida.ToArray();
    }

    /// <summary>O LZW do TIFF: os códigos de 9 a 12 bits, o mais significativo primeiro, o 256 limpa e o 257 acaba; o
    /// tamanho do código cresce um código antes (a "troca adiantada" do TIFF).</summary>
    public static byte[] Lzw(byte[] d, int esperado)
    {
        var saida = new List<byte>(esperado);
        var tabela = new List<byte[]>(4096);
        void Zerar()
        {
            tabela.Clear();
            for (int i = 0; i < 256; i++) tabela.Add([(byte)i]);
            tabela.Add([]);
            tabela.Add([]);
        }
        Zerar();
        int bitPos = 0, largura = 9;
        byte[]? anterior = null;
        int Ler()
        {
            int v = 0;
            for (int k = 0; k < largura; k++)
            {
                int bit = bitPos >> 3 < d.Length ? (d[bitPos >> 3] >> (7 - (bitPos & 7))) & 1 : 0;
                v = (v << 1) | bit;
                bitPos++;
            }
            return v;
        }
        while (bitPos + largura <= d.Length * 8)
        {
            int c = Ler();
            if (c == 257) break;
            if (c == 256)
            {
                Zerar();
                largura = 9;
                anterior = null;
                continue;
            }
            byte[] item;
            if (c < tabela.Count) item = tabela[c];
            else if (anterior != null && c == tabela.Count) item = [.. anterior, anterior[0]];
            else throw new InvalidDataException("o LZW do TIFF está quebrado");
            saida.AddRange(item);
            if (anterior != null && tabela.Count < 4096) tabela.Add([.. anterior, item[0]]);
            anterior = item;
            if (tabela.Count + 1 >= (1 << largura) && largura < 12) largura++;
        }
        return [.. saida];
    }

    private static void DesfazerHorizontal(Span<byte> linha, int n, int bpa, bool be)
    {
        if (bpa == 1)
        {
            for (int i = 1; i < n; i++) linha[i] += linha[i - 1];
            return;
        }
        for (int i = 1; i < n; i++)
        {
            if (bpa == 2)
            {
                ushort a = be ? BinaryPrimitives.ReadUInt16BigEndian(linha[((i - 1) * 2)..]) : BinaryPrimitives.ReadUInt16LittleEndian(linha[((i - 1) * 2)..]);
                ushort b = be ? BinaryPrimitives.ReadUInt16BigEndian(linha[(i * 2)..]) : BinaryPrimitives.ReadUInt16LittleEndian(linha[(i * 2)..]);
                ushort s = (ushort)(a + b);
                if (be) BinaryPrimitives.WriteUInt16BigEndian(linha[(i * 2)..], s);
                else BinaryPrimitives.WriteUInt16LittleEndian(linha[(i * 2)..], s);
            }
            else
            {
                uint a = be ? BinaryPrimitives.ReadUInt32BigEndian(linha[((i - 1) * 4)..]) : BinaryPrimitives.ReadUInt32LittleEndian(linha[((i - 1) * 4)..]);
                uint b = be ? BinaryPrimitives.ReadUInt32BigEndian(linha[(i * 4)..]) : BinaryPrimitives.ReadUInt32LittleEndian(linha[(i * 4)..]);
                if (be) BinaryPrimitives.WriteUInt32BigEndian(linha[(i * 4)..], a + b);
                else BinaryPrimitives.WriteUInt32LittleEndian(linha[(i * 4)..], a + b);
            }
        }
    }

    /// <summary>O preditor 3 (ponto flutuante): a soma dos bytes da linha e os bytes de cada amostra de volta juntos
    /// (eles vêm separados: o byte mais significativo de todas as amostras, depois o seguinte...). Fica em big-endian.</summary>
    private static void DesfazerFlutuante(Span<byte> linha, int n, int bpa)
    {
        for (int i = 1; i < linha.Length; i++) linha[i] += linha[i - 1];
        byte[] tmp = linha.ToArray();
        for (int i = 0; i < n; i++)
            for (int k = 0; k < bpa; k++) linha[i * bpa + k] = tmp[k * n + i];
    }

    /// <summary>
    /// O mapa de altura do terreno: a grade reduzida para no máximo <paramref name="lado"/> de lado, em tons de cinza
    /// (o mais baixo preto, o mais alto branco), e as medidas: o tamanho do lado e a diferença de altura em metros.
    /// </summary>
    public static (byte[] Png, float TamanhoMetros, float AlturaMetros) MapaDeAltura(Relevo r, int lado = 256)
    {
        int n = Math.Min(lado, Math.Max(r.Largura, r.Altura));
        float min = r.Metros.Min(), max = r.Metros.Max(), faixa = MathF.Max(max - min, 0.01f);
        using var bmp = new SkiaSharp.SKBitmap(n, n, SkiaSharp.SKColorType.Gray8, SkiaSharp.SKAlphaType.Opaque);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int sx = Math.Min(r.Largura - 1, x * r.Largura / n), sy = Math.Min(r.Altura - 1, y * r.Altura / n);
                byte v = (byte)Math.Clamp((int)MathF.Round((r.Metros[sy * r.Largura + sx] - min) / faixa * 255f), 0, 255);
                bmp.SetPixel(x, y, new SkiaSharp.SKColor(v, v, v));
            }
        using SkiaSharp.SKData png = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        double mx = r.EmGraus ? r.PixelX * 111_320.0 * Math.Cos(r.Latitude * Math.PI / 180) : r.PixelX;
        float tamanho = (float)(mx * Math.Max(r.Largura, r.Altura));
        return (png.ToArray(), tamanho, max - min);
    }
}
