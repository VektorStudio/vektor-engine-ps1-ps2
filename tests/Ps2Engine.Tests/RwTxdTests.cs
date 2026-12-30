using System.Buffers.Binary;
using System.Text;
using Ps1Engine.Core.Ps2;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O leitor próprio de dicionários de textura RenderWare (.txd de PC). Os blocos DXT e os pixels são montados aqui pela
/// especificação (sem nenhum arquivo do SDK); se as pastas de documentação do usuário estiverem na máquina, os .txd de PC
/// delas são lidos (os de PC e os de PS2).
/// </summary>
public sealed class RwTxdTests
{
    private static readonly string[] Pastas = ["PS2 documentação", "ps2 documentação 2", "ps2 documentação 3"];

    [Fact]
    public void DecodesDxt1FourAndThreeColorBlocksAndDxt5Alpha()
    {
        // DXT1, c0 > c1: 4 cores (vermelho, azul e as 2 misturas); índices 0,1,2,3 na 1ª linha
        var b = new byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(b, 0xF800); // vermelho puro (565)
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), 0x001F); // azul puro
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), 0b11_10_01_00);
        byte[] o = RwTxd.Dxt(b, 4, 4, 1);
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, o[0..4]);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, o[4..8]);
        Assert.Equal(new byte[] { 170, 0, 85, 255 }, o[8..12]); // 2/3 vermelho + 1/3 azul
        Assert.Equal(new byte[] { 85, 0, 170, 255 }, o[12..16]);
        // DXT1, c0 <= c1: 3 cores e o índice 3 transparente
        BinaryPrimitives.WriteUInt16LittleEndian(b, 0x001F);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), 0xF800);
        o = RwTxd.Dxt(b, 4, 4, 1);
        Assert.Equal(new byte[] { 127, 0, 127, 255 }, o[8..12]); // a média
        Assert.Equal(0, o[15]); // transparente
        // DXT5: alfa 255 e 0 com 8 níveis; o índice 2 é 6/7 do primeiro
        var b5 = new byte[16];
        b5[0] = 255;
        b5[1] = 0;
        b5[2] = 0b10_001_000; // índices 0, 1, 2 nos 3 primeiros pixels
        BinaryPrimitives.WriteUInt16LittleEndian(b5.AsSpan(8), 0xFFFF);
        BinaryPrimitives.WriteUInt16LittleEndian(b5.AsSpan(10), 0xFFFF);
        o = RwTxd.Dxt(b5, 4, 4, 5);
        Assert.Equal((255, 0, 6 * 255 / 7), (o[3], o[7], o[11]));
    }

    /// <summary>Um .txd de D3D9 com 2 texturas: X8R8G8B8 2x2 e 565 1x1, montado pela descrição pública do formato.</summary>
    internal static byte[] TxdDeTeste()
    {
        static byte[] Bloco(uint tipo, byte[] corpo)
        {
            var r = new byte[12 + corpo.Length];
            BinaryPrimitives.WriteUInt32LittleEndian(r, tipo);
            BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(4), corpo.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(8), 0x1C02000A);
            corpo.CopyTo(r, 12);
            return r;
        }
        static byte[] Textura(string nome, int raster, uint d3d, int w, int h, byte[] px)
        {
            var s = new byte[88 + 4 + px.Length];
            BinaryPrimitives.WriteUInt32LittleEndian(s, RwTxd.PlataformaD3D9);
            Encoding.ASCII.GetBytes(nome).CopyTo(s, 8);
            BinaryPrimitives.WriteInt32LittleEndian(s.AsSpan(72), raster);
            BinaryPrimitives.WriteUInt32LittleEndian(s.AsSpan(76), d3d);
            BinaryPrimitives.WriteUInt16LittleEndian(s.AsSpan(80), (ushort)w);
            BinaryPrimitives.WriteUInt16LittleEndian(s.AsSpan(82), (ushort)h);
            s[84] = 32;
            s[85] = 1;
            s[86] = 4;
            BinaryPrimitives.WriteInt32LittleEndian(s.AsSpan(88), px.Length);
            px.CopyTo(s, 92);
            return Bloco(RwTxd.TipoTexturaNativa, [.. Bloco(1, s), .. Bloco(3, [])]);
        }
        byte[] t1 = Textura("tijolo", 0x600, 22, 2, 2, [10, 20, 30, 0, 40, 50, 60, 0, 70, 80, 90, 0, 1, 2, 3, 0]); // B,G,R,X
        byte[] t2 = Textura("verde", 0x200, 23, 1, 1, [0xE0, 0x07]); // 565: verde puro
        var cab = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(cab, 2);
        BinaryPrimitives.WriteUInt16LittleEndian(cab.AsSpan(2), 2);
        return Bloco(RwTxd.TipoDicionario, [.. Bloco(1, cab), .. t1, .. t2, .. Bloco(3, [])]);
    }

    [Fact]
    public void ReadsADictionaryWithTwoFormats()
    {
        List<RwTextura> t = RwTxd.Ler(TxdDeTeste());
        Assert.Equal(["tijolo", "verde"], t.Select(x => x.Nome));
        Assert.Equal((2, 2), (t[0].Largura, t[0].Altura));
        Assert.Equal(new byte[] { 30, 20, 10, 255, 60, 50, 40, 255, 90, 80, 70, 255, 3, 2, 1, 255 }, t[0].Rgba);
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, t[1].Rgba);
        Assert.Throws<InvalidDataException>(() => RwTxd.Ler(RwDffTests.DffDeTeste())); // um .dff não é .txd
    }

    [Fact]
    public void ImporterTakesTheTextureFromATxdNextToTheModel()
    {
        string dir = Path.Combine(Path.GetTempPath(), "rwtxd_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            string projeto = Ps2Projeto.Criar(new Ps2Ferramentas(Raiz.Repo()), dir, "JogoTxd");
            string fora = Path.Combine(dir, "fora");
            Directory.CreateDirectory(fora);
            File.WriteAllBytes(Path.Combine(fora, "parede.dff"), RwDffTests.DffDeTeste());
            File.WriteAllBytes(Path.Combine(fora, "parede.txd"), TxdDeTeste()); // o material pede "tijolo"
            Ps2Importacao r = Ps2Importar.Dff(projeto, Path.Combine(fora, "parede.dff"), "Parede", 2f);
            Assert.Empty(r.Avisos);
            Assert.Equal(1, r.Texturas);
            using SKBitmap png = SKBitmap.Decode(Path.Combine(r.Pasta, "textura.png"));
            Assert.Equal(8, png.Width); // 2x2 vai para o mínimo de 8 (o GS pede potência de 2)
        }
        finally
        {
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
                // pasta temporária
            }
        }
    }

    /// <summary>
    /// Um .txd de PS2 montado aqui: uma imagem de 256x128 de 8 bits, enviada "como 32 bits" (128x64), com cada texel no
    /// lugar que a tabela do GS (Ps2GsTabelas.T8) dá; e uma paleta de 256 cores na ordem CSM1. O leitor tem de devolver
    /// os índices certos com as cores certas (e o alfa do PS2, 0 a 128, vira 0 a 255).
    /// </summary>
    [Fact]
    public void ReadsAPs2SwizzledPal8Texture()
    {
        const int w = 256, h = 128, rrw = 128, rrh = 64;
        byte Indice(int u, int v) => (byte)((u * 7 + v * 13) & 0xFF);
        var px = new byte[rrw * rrh * 4];
        int ppl = w / 128;
        for (int v = 0; v < h; v++)
            for (int u = 0; u < w; u++)
            {
                int p = (v / 64) * ppl + u / 128, pos = Ps2GsTabelas.T8[(v % 64) * 128 + u % 128];
                int x = (p % ppl) * 64 + (pos >> 2) % 64, y = (p / ppl) * 32 + (pos >> 2) / 64;
                px[(y * rrw + x) * 4 + (pos & 3)] = Indice(u, v);
            }
        var pal = new byte[256 * 4];
        for (int c = 0; c < 256; c++)
        {
            int m = (c & ~0x18) | ((c & 0x08) << 1) | ((c & 0x10) >> 1); // a cor c fica na posição CSM1
            pal[4 * m] = (byte)c;
            pal[4 * m + 1] = (byte)(255 - c);
            pal[4 * m + 2] = 7;
            pal[4 * m + 3] = 0x80;
        }
        byte[] Cabecalho(int rw, int rh, int bytes)
        {
            var b = new byte[80];
            BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(0), 0x1000000000000003);
            BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(8), 0xE);
            BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(24), 0x51);
            BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(32), (ulong)(uint)rw | ((ulong)(uint)rh << 32));
            BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(40), 0x52);
            BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(56), 0x53);
            BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(64), (ulong)(uint)(bytes / 16) | (2ul << 58) | (1ul << 15));
            return b;
        }
        byte[] texels = [.. Cabecalho(rrw, rrh, px.Length), .. px], paleta = [.. Cabecalho(16, 16, pal.Length), .. pal];
        var raster = new byte[64];
        BinaryPrimitives.WriteInt32LittleEndian(raster.AsSpan(0), w);
        BinaryPrimitives.WriteInt32LittleEndian(raster.AsSpan(4), h);
        BinaryPrimitives.WriteInt32LittleEndian(raster.AsSpan(8), 8);
        BinaryPrimitives.WriteInt32LittleEndian(raster.AsSpan(12), 0x22504);
        BinaryPrimitives.WriteUInt64LittleEndian(raster.AsSpan(16), 0x13ul << 20);
        BinaryPrimitives.WriteInt32LittleEndian(raster.AsSpan(48), texels.Length);
        BinaryPrimitives.WriteInt32LittleEndian(raster.AsSpan(52), paleta.Length);
        byte[] Bloco(uint tipo, byte[] corpo)
        {
            var b = new byte[12 + corpo.Length];
            BinaryPrimitives.WriteUInt32LittleEndian(b, tipo);
            BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), corpo.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), 0x310);
            corpo.CopyTo(b, 12);
            return b;
        }
        byte[] nativa = Bloco(0x15, [.. Bloco(1, [.. "PS2\0"u8, 0x01, 0x11, 0, 0]), .. Bloco(2, [.. "tex1\0\0\0\0"u8]), .. Bloco(2, new byte[4]),
            .. Bloco(1, [.. Bloco(1, raster), .. Bloco(1, [.. texels, .. paleta])]), .. Bloco(3, [])]);
        byte[] txd = Bloco(0x16, [.. Bloco(1, [1, 0, 0, 0]), .. nativa]);
        RwTextura t = Assert.Single(RwTxd.Ler(txd));
        Assert.Equal(("tex1", w, h), (t.Nome, t.Largura, t.Altura));
        for (int v = 0; v < h; v += 7)
            for (int u = 0; u < w; u += 5)
            {
                int c = Indice(u, v), i = (v * w + u) * 4;
                Assert.Equal(new byte[] { (byte)c, (byte)(255 - c), 7, 255 }, t.Rgba[i..(i + 4)]);
            }
    }

    /// <summary>Os .txd de verdade das pastas do usuário (se estiverem nesta máquina).</summary>
    [Fact]
    [Trait("Category", "Integration")]
    public void ReadsTheUsersPcAndPs2Dictionaries()
    {
        string raiz = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        var arquivos = Pastas.Select(p => Path.Combine(raiz, p))
            .Where(Directory.Exists).SelectMany(p => Directory.EnumerateFiles(p, "*.txd", SearchOption.AllDirectories)).ToList();
        if (arquivos.Count == 0)
        {
            Assert.Empty(arquivos);
            return;
        }
        int pc = 0, ps2 = 0, texturas = 0;
        string saida = Path.Combine(Path.GetTempPath(), "rwtxd_usuario");
        Directory.CreateDirectory(saida);
        foreach (string f in arquivos)
        {
            try
            {
                List<RwTextura> t = RwTxd.Ler(f);
                pc++;
                texturas += t.Count;
                RwTextura a = t[0];
                using var bmp = new SKBitmap(new SKImageInfo(a.Largura, a.Altura, SKColorType.Rgba8888, SKAlphaType.Unpremul));
                System.Runtime.InteropServices.Marshal.Copy(a.Rgba, 0, bmp.GetPixels(), a.Rgba.Length);
                using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(Path.Combine(saida, $"{pc}_{a.Nome}.png"), png.ToArray());
            }
            catch (InvalidDataException e) when (e.Message.Contains("PS2", StringComparison.Ordinal))
            {
                ps2++;
                File.AppendAllText(Path.Combine(saida, "recusados.txt"), $"{f}: {e.Message}\n");
            }
        }
        Assert.True(pc > 0 && texturas > 0, $"{pc} .txd lidos, {texturas} texturas");
        Assert.Equal(0, ps2);
        File.WriteAllText(Path.Combine(saida, "resumo.txt"), $"{pc} .txd lidos (PC e PS2), {texturas} texturas, {ps2} recusados");
    }
}
