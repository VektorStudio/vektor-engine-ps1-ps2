using System.Numerics;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// HE17 (22/11/2026): o lado do PC do fundo pré-renderizado (docs/ps2/FUNDO_PRE_RENDERIZADO.md). A conta da câmera contra
/// números feitos à mão, o rasterizador do Z num quadrado e no chão que passa atrás da câmera, o .FND e o LZ4 de ida e volta.
/// </summary>
public sealed class FundoTests
{
    private static readonly Vector3 Cam = new(0, 1.5f, 5);
    private static readonly Vector3 Alvo = new(0, 1.5f, 0);
    private const double DoisA30 = 1073741824.0;

    // a 5 m: z/w = -(2001/1999) + 4000/(1999 · 5) = -6005/9995
    private static double ZA(double d) => (-(2001.0 / 1999.0) + 4000.0 / (1999.0 * d) + 1) * DoisA30;

    [Fact]
    public void FundoViewScreenIgualAoPs2sdk()
    {
        double[] vs = Ps2Fundo.ViewScreen(false);
        Assert.Equal(2.0 / (6.0 * (4.0 / 3.0 * 448.0 / 640.0)), vs[0], 12);
        Assert.Equal(5.0 / 14.0, vs[0], 12); // aspecto 14/15
        Assert.Equal(1.0 / 3.0, vs[5], 12);
        Assert.Equal(2001.0 / 1999.0, vs[10], 12);
        Assert.Equal(-1.0, vs[11]);
        Assert.Equal(4000.0 / 1999.0, vs[14], 12);
        Assert.Equal(0.0, vs[15]);
        Assert.Equal(15.0 / 56.0, Ps2Fundo.ViewScreen(true)[0], 12); // 16/9 · 448/640 = 56/45
    }

    [Fact]
    public void FundoProjetarOAlvoCaiNoMeio()
    {
        Ps2FundoPonto p = Ps2Fundo.Projetar(Cam, Alvo, false, Alvo);
        Assert.Equal(320.0, p.Px, 9);
        Assert.Equal(224.0, p.Py, 9);
        Assert.Equal(5.0, p.W, 9);
        Assert.Equal((-(2001.0 / 1999.0) + 4000.0 / (1999.0 * 5.0) + 1) * DoisA30, p.Z, 3);
        Assert.Equal(3990.0 / 9995.0 * DoisA30, p.Z, 3);
    }

    [Fact]
    public void FundoProjetarPontosFeitosAMao()
    {
        // 1 m à direita a 5 m: x/w = (5/14) / 5 = 1/14 -> px = 320 + 2048/14
        Assert.Equal(320.0 + 2048.0 / 14.0, Ps2Fundo.Projetar(Cam, Alvo, false, new Vector3(1, 1.5f, 0)).Px, 6);
        // 1 m acima: y/w = (1/3) / 5 = 1/15 -> py = 224 - 2048/15
        Assert.Equal(224.0 - 2048.0 / 15.0, Ps2Fundo.Projetar(Cam, Alvo, false, new Vector3(0, 2.5f, 0)).Py, 5);
        // 16:9: x/w = (15/56) / 5 = 3/56
        Assert.Equal(320.0 + 2048.0 * 3.0 / 56.0, Ps2Fundo.Projetar(Cam, Alvo, true, new Vector3(1, 1.5f, 0)).Px, 6);
        // no plano perto (1 m) o Z é 2^31; no longe (2000 m), 0
        Assert.Equal(2.0 * DoisA30, Ps2Fundo.Projetar(Cam, Alvo, false, new Vector3(0, 1.5f, 4)).Z, 1);
        Assert.Equal(0.0, Ps2Fundo.Projetar(new Vector3(0, 0, 0), new Vector3(0, 0, -1), false, new Vector3(0, 0, -2000)).Z, 1);
    }

    [Fact]
    public void FundoProjetarCameraViradaEInclinada()
    {
        // a câmera em (5, 0, 0) olhando a origem (yaw 90°): olha para -X, a direita dela é -Z
        var c = new Vector3(5, 0, 0);
        Ps2FundoPonto p = Ps2Fundo.Projetar(c, Vector3.Zero, false, new Vector3(0, 0, -1));
        Assert.Equal(320.0 + 2048.0 / 14.0, p.Px, 5);
        Assert.Equal(224.0, p.Py, 5);
        Assert.Equal(5.0, p.W, 5);
        // a câmera em (0, 10, 10) olhando a origem (pitch -45°): a origem no meio, a √200 m
        Ps2FundoPonto q = Ps2Fundo.Projetar(new Vector3(0, 10, 10), Vector3.Zero, false, Vector3.Zero);
        Assert.Equal(320.0, q.Px, 4);
        Assert.Equal(224.0, q.Py, 4);
        Assert.Equal(Math.Sqrt(200.0), q.W, 4);
        // o ponto acima da origem, na vertical, sobe na tela
        Assert.True(Ps2Fundo.Projetar(new Vector3(0, 10, 10), Vector3.Zero, false, new Vector3(0, 1, 0)).Py < 224.0);
    }

    [Fact]
    public void FundoFovDoBlenderBateComODaEngine()
    {
        foreach (bool larga in new[] { false, true })
        {
            (int px, int py) = Ps2Fundo.PixelAspect(larga);
            double tanH = Ps2Fundo.TanMeioVertical * 640.0 * px / (448.0 * py);
            double engine = 320.0 / 2048.0 / Ps2Fundo.ViewScreen(larga)[0];
            Assert.Equal(engine, tanH, 9);
        }
        Assert.Equal(0.4375, 320.0 / 2048.0 / Ps2Fundo.ViewScreen(false)[0], 9);
        Assert.Equal(7.0 / 12.0, 320.0 / 2048.0 / Ps2Fundo.ViewScreen(true)[0], 9);
    }

    [Fact]
    public void FundoCameraDoBlenderNosEixosDele()
    {
        // sem giro: a direita (1, 0, 0), o cima (0, 0, 1) e o para trás (0, -1, 0) do Blender; a posição (0, -5, 1,5)
        double[][] m = Ps2Fundo.MatrizCameraBlender(Cam, Alvo);
        double[][] esperado = [[1, 0, 0, 0], [0, 0, -1, -5], [0, 1, 0, 1.5], [0, 0, 0, 1]];
        for (int i = 0; i < 4; i++)
            for (int j = 0; j < 4; j++)
                Assert.Equal(esperado[i][j], m[i][j], 6);
    }

    [Fact]
    public void FundoRasterizaUmQuadrado()
    {
        // o quadrado de 2 x 2 m em z = 0, de frente para a câmera: x de 173,71 a 466,29 (as colunas 174..466) e y de 87,47
        // a 360,53 (as linhas 88..360)
        var a = new Vector3(-1, 0.5f, 0);
        var b = new Vector3(1, 0.5f, 0);
        var c = new Vector3(1, 2.5f, 0);
        var d = new Vector3(-1, 2.5f, 0);
        uint[] z = Ps2Fundo.RasterizarZ([new Ps2FundoTriangulo(a, b, c), new Ps2FundoTriangulo(a, c, d)], Cam, Alvo, false);
        Assert.Equal(640 * 448, z.Length);
        Assert.Equal(293 * 273, z.Count(v => v != 0));
        for (int j = 0; j < 448; j++)
            for (int i = 0; i < 640; i++)
                Assert.Equal(i is >= 174 and <= 466 && j is >= 88 and <= 360, z[j * 640 + i] != 0);
        double esperado = ZA(5);
        Assert.InRange((double)z[224 * 640 + 320], esperado - 2, esperado + 1);
        // a ordem dos cantos não muda nada (sem descarte da face de trás)
        uint[] z2 = Ps2Fundo.RasterizarZ([new Ps2FundoTriangulo(a, c, b), new Ps2FundoTriangulo(a, d, c)], Cam, Alvo, false);
        Assert.Equal(z, z2);
    }

    [Fact]
    public void FundoOMaisPertoFicaEOChaoAtrasDaCameraERecortado()
    {
        // o chão (y = 0) de z = -30 a z = +10 passa atrás da câmera (z = 5): recortado no plano w = 1, não descartado
        var chao = new[]
        {
            new Ps2FundoTriangulo(new(-10, 0, -30), new(10, 0, -30), new(10, 0, 10)),
            new Ps2FundoTriangulo(new(-10, 0, -30), new(10, 0, 10), new(-10, 0, 10)),
        };
        uint[] z = Ps2Fundo.RasterizarZ(chao, Cam, Alvo, false);
        // a linha 447 no meio: y/w = -223/2048, y_vista = -1,5 -> a distância 1,5 / (223 · 3 / 2048)
        double dist = 1.5 / (223.0 * 3.0 / 2048.0);
        Assert.InRange((double)z[447 * 640 + 320], ZA(dist) * 0.9999, ZA(dist) * 1.0001);
        // o horizonte (a linha 224) e acima: céu
        Assert.Equal(0u, z[200 * 640 + 320]);
        // um quadrado a 3 m na frente do chão (de y = 1 a 1,4, as linhas 247 a 337): ganha onde cobre (o GEQUAL fica com o maior)
        var q = new[]
        {
            new Ps2FundoTriangulo(new(-0.2f, 1, 2), new(0.2f, 1, 2), new(0.2f, 1.4f, 2)),
            new Ps2FundoTriangulo(new(-0.2f, 1, 2), new(0.2f, 1.4f, 2), new(-0.2f, 1.4f, 2)),
        };
        uint[] z2 = Ps2Fundo.RasterizarZ([.. chao, .. q], Cam, Alvo, false);
        Ps2FundoPonto meio = Ps2Fundo.Projetar(Cam, Alvo, false, new Vector3(0, 1.2f, 2));
        Assert.InRange(meio.Py, 247, 337);
        Assert.True(z[(int)Math.Round(meio.Py) * 640 + 320] > 0); // ali, sem o quadrado, era o chão
        int k = (int)Math.Round(meio.Py) * 640 + (int)Math.Round(meio.Px);
        Assert.InRange((double)z2[k], ZA(3) - 2, ZA(3) + 1);
        Assert.True(z2[k] > z[k]);
    }

    [Fact]
    public void FundoZEmU16()
    {
        ushort[] u = Ps2Fundo.ZParaU16([0, 32767, 32768, 2147483648u, uint.MaxValue]);
        Assert.Equal(new ushort[] { 0, 0, 1, 65535, 65535 }, u);
    }

    [Fact]
    public void FundoFndIdaEVolta()
    {
        var rnd = new Random(17);
        var pal = new uint[256];
        for (int k = 0; k < 256; k++) pal[k] = (uint)(k | (255 - k) << 8 | (k * 7 & 255) << 16 | 0x80 << 24);
        var idx = new byte[640 * 448];
        rnd.NextBytes(idx);
        // o Z como o de uma sala: o céu em cima, o chão subindo para perto embaixo
        var z = new ushort[640 * 448];
        for (int j = 0; j < 448; j++)
            for (int i = 0; i < 640; i++)
                z[j * 640 + i] = j < 224 ? (ushort)0 : (ushort)(30000 + j * 50 + (i & 3));
        var f = new Ps2FundoArquivo(640, 448, new Vector3(1.5f, 2, -3), new Vector3(0, 1, 0.25f), true, pal, idx, z);
        byte[] b = Ps2Fundo.Bytes(f);
        Assert.Equal("FND1"u8.ToArray(), b[..4]);
        Assert.Equal(640, BitConverter.ToUInt16(b, 4));
        Assert.Equal(448, BitConverter.ToUInt16(b, 6));
        Assert.Equal(1u, BitConverter.ToUInt32(b, 32));
        Assert.All(b[40..64], x => Assert.Equal(0, x));
        Assert.Equal(pal[1], BitConverter.ToUInt32(b, 64 + 4));
        Assert.Equal(idx[0], b[1088]);
        Assert.Equal(1088 + 640 * 448 + (int)BitConverter.ToUInt32(b, 36), b.Length);
        Assert.True(BitConverter.ToUInt32(b, 36) < 640 * 448 * 2 / 4); // o Z comprime

        string dir = Directory.CreateTempSubdirectory("fundo_").FullName;
        try
        {
            string arq = Path.Combine(dir, "F01.FND");
            Ps2Fundo.Escrever(arq, f);
            Ps2FundoArquivo g = Ps2Fundo.Ler(arq);
            Assert.Equal(f.Largura, g.Largura);
            Assert.Equal(f.Altura, g.Altura);
            Assert.Equal(f.Pos, g.Pos);
            Assert.Equal(f.Alvo, g.Alvo);
            Assert.True(g.TelaLarga);
            Assert.Equal(pal, g.Paleta);
            Assert.Equal(idx, g.Indices);
            Assert.Equal(z, g.Z);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
        Assert.Throws<InvalidDataException>(() => Ps2Fundo.Ler(b[..^1]));
    }

    [Fact]
    public void FundoLz4IdaEVolta()
    {
        var rnd = new Random(5);
        var casos = new List<byte[]> { Array.Empty<byte>(), new byte[] { 7 }, new byte[13], new byte[100_000] };
        var aleatorio = new byte[50_000];
        rnd.NextBytes(aleatorio);
        casos.Add(aleatorio);
        var misto = new byte[640 * 448 * 2];
        for (int i = 0; i < misto.Length; i += 2)
        {
            int v = i < misto.Length / 3 ? 0 : 20000 + (i / 1280) * 3 + rnd.Next(2);
            misto[i] = (byte)v;
            misto[i + 1] = (byte)(v >> 8);
        }
        casos.Add(misto);
        foreach (byte[] c in casos)
        {
            byte[] lz = Ps2Lz4.Comprimir(c);
            Assert.Equal(c, Ps2Lz4.Descomprimir(lz, c.Length));
        }
    }
}
