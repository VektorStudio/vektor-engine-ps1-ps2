using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O TIM2 (.tm2) do item 51b: a ida e volta (gravar → ler → os mesmos pixels, e ler → gravar → os mesmos bytes) em 4, 8,
/// 16 e 32 bits, um arquivo montado à mão byte a byte (sem o gravador) lido certo, a ordem CSM1 da paleta e os arquivos de
/// conferência de <c>tools/verify/tests/dados_tim2</c>, que o leitor independente em Python (<c>tools/ps2_gs/tim2.py</c>,
/// gate pytools) também lê.
/// </summary>
public sealed class Ps2Tim2Tests
{
    const int W = 23, H = 20;

    /// <summary>A imagem de teste de cada profundidade: só cores que a profundidade guarda exatas.</summary>
    internal static RgbaColor[] Imagem(int bits)
    {
        var px = new RgbaColor[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                bool furo = (x + y) % 7 == 0;
                RgbaColor c = bits switch
                {
                    4 => new RgbaColor((byte)((x % 5) * 60), (byte)((y % 3) * 120), 77),
                    8 => new RgbaColor((byte)(x * 11), (byte)((y % 10) * 25), 0),
                    16 => new RgbaColor(E5(x), E5(y), E5((x + y) % 32)),
                    _ => new RgbaColor((byte)(x * 11), (byte)(y * 13), (byte)(x ^ y), (byte)(x < 10 ? 255 : 2 * (x * 9 % 128))),
                };
                px[y * W + x] = furo ? new RgbaColor(0, 0, 0, 0) : c;
            }
        return px;
    }

    static byte E5(int v) => (byte)((v << 3) | (v >> 2));

    static void Iguais(RgbaColor[] a, RgbaColor[] b)
    {
        Assert.Equal(a.Length, b.Length);
        for (int i = 0; i < a.Length; i++)
        {
            // o transparente não tem cor: só o alfa conta
            if (a[i].A == 0 && b[i].A == 0) continue;
            Assert.True(a[i].R == b[i].R && a[i].G == b[i].G && a[i].B == b[i].B && a[i].A == b[i].A,
                $"pixel {i}: {a[i].R},{a[i].G},{a[i].B},{a[i].A} != {b[i].R},{b[i].G},{b[i].B},{b[i].A}");
        }
    }

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(32)]
    public void IdaEVoltaDosPixelsEDosBytes(int bits)
    {
        RgbaColor[] orig = Imagem(bits);
        byte[] arq = Ps2Tim2.Gravar([Ps2Tim2.DeRgba(W, H, orig, bits)]);
        List<Tim2Imagem> lidas = Ps2Tim2.Ler(arq);
        Tim2Imagem im = Assert.Single(lidas);
        Assert.Equal((W, H, bits), (im.Largura, im.Altura, im.Bits));
        Iguais(orig, Ps2Tim2.ParaRgba(im));
        Assert.Equal(arq, Ps2Tim2.Gravar(lidas));
    }

    [Fact]
    public void CabecalhoComoNoFormato()
    {
        byte[] arq = Ps2Tim2.Gravar([Ps2Tim2.DeRgba(W, H, Imagem(8), 8)]);
        Assert.Equal("TIM2"u8.ToArray(), arq[..4]);
        Assert.Equal(4, arq[4]);
        Assert.Equal(0, arq[5]);
        Assert.Equal(1, BitConverter.ToUInt16(arq, 6));
        int p = 16;
        int tamPal = BitConverter.ToInt32(arq, p + 4), tamImg = BitConverter.ToInt32(arq, p + 8);
        Assert.Equal(1024, tamPal);
        Assert.Equal(W * H, tamImg);
        Assert.Equal(0x30 + tamImg + tamPal, BitConverter.ToInt32(arq, p));
        Assert.Equal(0x30, BitConverter.ToUInt16(arq, p + 12));
        Assert.Equal(256, BitConverter.ToUInt16(arq, p + 14));
        Assert.Equal(3, arq[p + 18]); // paleta de 32 bits, ordem CSM1 (bit 0x80 apagado)
        Assert.Equal(5, arq[p + 19]); // 8 bits
        ulong tex0 = BitConverter.ToUInt64(arq, p + 0x18);
        Assert.Equal(19UL, (tex0 >> 20) & 63); // PSMT8
        Assert.Equal(5UL, (tex0 >> 26) & 15); // 32 >= 23
        Assert.Equal(5UL, (tex0 >> 30) & 15); // 32 >= 20
        Assert.Equal(1UL, (tex0 >> 34) & 1); // tem transparente
        Assert.Equal(16 + 0x30 + tamImg + tamPal, arq.Length);
    }

    [Fact]
    public void ArquivoMontadoAMaoBitABit()
    {
        // 3x1 de 4 bits, 16 cores de 16 bits, ordem linear: bytes 0x21 0x03 = pixels 1, 2, 3 (o 1º nos 4 bits de baixo)
        var b = new List<byte>();
        b.AddRange("TIM2"u8.ToArray());
        b.AddRange([4, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        int tamImg = 2, tamPal = 32;
        b.AddRange(BitConverter.GetBytes(0x30 + tamImg + tamPal));
        b.AddRange(BitConverter.GetBytes(tamPal));
        b.AddRange(BitConverter.GetBytes(tamImg));
        b.AddRange(BitConverter.GetBytes((ushort)0x30));
        b.AddRange(BitConverter.GetBytes((ushort)16));
        b.AddRange([0, 1, 0x81, 4]); // formato, mipmaps, paleta 16 bits linear, imagem 4 bits
        b.AddRange(BitConverter.GetBytes((ushort)3));
        b.AddRange(BitConverter.GetBytes((ushort)1));
        b.AddRange(new byte[24]);
        b.AddRange([0x21, 0x03]);
        for (int i = 0; i < 16; i++)
        {
            // cor i: vermelho = i (5 bits), alfa ligado
            ushort c = (ushort)(i | 0x8000);
            b.AddRange(BitConverter.GetBytes(c));
        }
        Tim2Imagem im = Assert.Single(Ps2Tim2.Ler([.. b]));
        RgbaColor[] px = Ps2Tim2.ParaRgba(im);
        Assert.Equal([E5(1), E5(2), E5(3)], px.Select(p => p.R));
        Assert.All(px, p => Assert.Equal(255, p.A));
        Assert.True(im.PaletaLinear);
    }

    [Fact]
    public void PaletaDe256NaOrdemCsm1()
    {
        for (int i = 0; i < 256; i++) Assert.Equal(i, Ps2Tim2.PosicaoCsm1(Ps2Tim2.PosicaoCsm1(i)));
        Assert.Equal(16, Ps2Tim2.PosicaoCsm1(8));
        Assert.Equal(15 + 8, Ps2Tim2.PosicaoCsm1(15));
        Assert.Equal(8, Ps2Tim2.PosicaoCsm1(16));
        Assert.Equal(7, Ps2Tim2.PosicaoCsm1(7));
        Assert.Equal(40, Ps2Tim2.PosicaoCsm1(48)); // 48..55 é o bloco 16..23 do 2º grupo de 32
        // a cor de índice 8 fica, no arquivo, na posição 16
        var px = new RgbaColor[16 * 16];
        for (int i = 0; i < px.Length; i++) px[i] = new RgbaColor((byte)i, 0, 0);
        Tim2Imagem im = Ps2Tim2.DeRgba(16, 16, px, 8);
        int idx = im.Dados[200];
        int pos = Ps2Tim2.PosicaoCsm1(idx);
        Assert.Equal(200, im.Paleta[pos * 4]);
        Assert.Equal(0x80, im.Paleta[pos * 4 + 3]); // o alfa na escala do GS
    }

    [Fact]
    public void RecusaOQueNaoDaParaLer()
    {
        Assert.Throws<InvalidDataException>(() => Ps2Tim2.Ler([1, 2, 3]));
        byte[] arq = Ps2Tim2.Gravar([Ps2Tim2.DeRgba(W, H, Imagem(32), 32)]);
        arq[16 + 17] = 3; // 3 níveis de mipmap
        var e = Assert.Throws<InvalidDataException>(() => Ps2Tim2.Ler(arq));
        Assert.Contains("mipmap", e.Message);
        Assert.Throws<InvalidDataException>(() => Ps2Tim2.Ler(arq[..40]));
    }

    [Fact]
    public void VariasImagensNoMesmoArquivo()
    {
        byte[] arq = Ps2Tim2.Gravar([Ps2Tim2.DeRgba(W, H, Imagem(4), 4), Ps2Tim2.DeRgba(W, H, Imagem(32), 32)]);
        List<Tim2Imagem> l = Ps2Tim2.Ler(arq);
        Assert.Equal([4, 32], l.Select(i => i.Bits));
        Iguais(Imagem(32), Ps2Tim2.ParaRgba(l[1]));
    }

    /// <summary>
    /// Os arquivos de conferência que o leitor em Python lê (gate pytools): o gravador tem de dar os mesmos bytes. Com
    /// PS2_TIM2_GERAR=1 eles são (re)gravados.
    /// </summary>
    [Fact]
    public void ArquivosDeConferenciaBatemComOGravador()
    {
        string dir = Path.Combine(Raiz.Repo(), "tools", "verify", "tests", "dados_tim2");
        bool gerar = Environment.GetEnvironmentVariable("PS2_TIM2_GERAR") == "1";
        if (gerar) Directory.CreateDirectory(dir);
        foreach (int bits in new[] { 4, 8, 16, 32 })
        {
            RgbaColor[] px = Imagem(bits);
            byte[] arq = Ps2Tim2.Gravar([Ps2Tim2.DeRgba(W, H, px, bits)]);
            // o esperado: RGBA de 8 bits, o transparente como 0,0,0,0
            byte[] rgba = [.. Ps2Tim2.ParaRgba(Ps2Tim2.Ler(arq)[0]).SelectMany(c => c.A == 0 ? new byte[4] : [c.R, c.G, c.B, c.A])];
            string a = Path.Combine(dir, $"img{bits}.tm2"), r = Path.Combine(dir, $"img{bits}.rgba");
            if (gerar)
            {
                File.WriteAllBytes(a, arq);
                File.WriteAllBytes(r, rgba);
            }
            Assert.Equal(File.ReadAllBytes(a), arq);
            Assert.Equal(File.ReadAllBytes(r), rgba);
        }
    }

    [Fact]
    public void ImportarComoSpriteGravaOsQuadrosQueOAtlasLe()
    {
        string proj = Path.Combine(Path.GetTempPath(), "tim2spr_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(proj);
            string tm2 = Path.Combine(proj, "Nave Azul.tm2");
            File.WriteAllBytes(tm2, Ps2Tim2.Gravar([Ps2Tim2.DeRgba(W, H, Imagem(8), 8), Ps2Tim2.DeRgba(W, H, Imagem(4), 4)]));
            string pasta = Ps2Tim2.ImportarComoSprite(proj, tm2);
            Assert.Equal("nave_azul", Path.GetFileName(pasta));
            Assert.Equal(2, Directory.GetFiles(pasta, "*.png").Length);
            var atlas = Ps1Engine.Core.Sprites.SpriteAtlas.DaPasta(pasta);
            Assert.Equal(2, atlas.Quadros.Count);
            Assert.Equal((W, H), (atlas.Quadros[0].Largura, atlas.Quadros[0].Altura));
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(32)]
    public void MipmapsIdaEVoltaEHeaderOficialDt320(int bits)
    {
        const int L = 64;
        var px = new RgbaColor[L * L];
        for (int y = 0; y < L; y++)
            for (int x = 0; x < L; x++)
            {
                bool q = ((x / 8) + (y / 8)) % 2 == 0;
                px[y * L + x] = q ? new RgbaColor(200, 40, 40, 255) : new RgbaColor(40, 200, 40, 255);
            }

        Tim2Imagem im = Ps2Tim2.DeRgbaComMipmaps(L, L, px, bits);
        // 64 -> 32 -> 16 -> 8 -> 4 = 5 níveis
        Assert.Equal(5, im.NiveisMipmap);
        Assert.Equal(4UL, (im.GsTex1 >> 2) & 7UL); // MXL = 4 (niveis - 1)
        Assert.Equal(5UL, (im.GsTex1 >> 6) & 7UL); // MMIN = 5 (trilinear)

        byte[] arq = Ps2Tim2.Gravar([im]);
        Assert.Equal(5, arq[16 + 17]); // MipMapTextures = 5
        Assert.Equal(0x30 + ((16 + 5 * 4 + 15) & ~15), BitConverter.ToUInt16(arq, 16 + 12)); // tamCab = 0x30 + 0x30 = 0x60

        Tim2Imagem lida = Assert.Single(Ps2Tim2.Ler(arq));
        Assert.Equal(5, lida.NiveisMipmap);
        Assert.Equal(im.GsMiptbp1, lida.GsMiptbp1);
        Assert.Equal(im.GsMiptbp2, lida.GsMiptbp2);
        Assert.Equal(arq, Ps2Tim2.Gravar([lida]));

        // Verifica que o menor nível (4x4) decodifica com 16 pixels válidos
        RgbaColor[] n4 = Ps2Tim2.ParaRgbaNivel(lida, 4);
        Assert.Equal(16, n4.Length);
        Assert.All(n4, c => Assert.Equal(255, c.A));
    }
}
