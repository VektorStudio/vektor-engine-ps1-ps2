using System.Numerics;
using EngineTests.Comum;
using Ps1Engine.Core.Ps2;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// Item 8 do documento mestre (a decisão do usuário: só para objetos parados): os lotes da VU1 prontos no PACOTE.BIN para
/// os objetos com "lotePronto" no objeto.json. A tela com e sem eles é comparada no gate ps2 (LOTEPRONTO, na rodada do disco).
/// </summary>
public sealed class Ps2LotesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2lotes_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2LotesTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [Fact]
    public void ReadyBatchesHaveTheVifCodesAndTheVerticesAsTheEngineBuildsThem()
    {
        // 201 vértices sem textura: lotes de 108 (o VU1_LOTE_COR) e 93
        var pos = Enumerable.Range(0, 201).Select(i => new Vector3(i, -i, i * 0.5f)).ToList();
        var cor = Enumerable.Range(0, 201).Select(i => new Vector3(0.25f, 0.5f, 1.5f)).ToList();
        byte[] b = Ps2Projeto.LotesVu1(new Ps2Projeto.Ps2Malha(pos, cor, null), false);
        Assert.Equal("LOTE", System.Text.Encoding.ASCII.GetString(b, 0, 4));
        Assert.Equal((2, 2 * 109 + 2 * 94, 0), (BitConverter.ToInt32(b, 4), BitConverter.ToInt32(b, 8), BitConverter.ToInt32(b, 12)));
        Assert.Equal((108, 0, 218), (BitConverter.ToInt32(b, 16), BitConverter.ToInt32(b, 20), BitConverter.ToInt32(b, 24)));
        Assert.Equal((93, 218, 188), (BitConverter.ToInt32(b, 32), BitConverter.ToInt32(b, 36), BitConverter.ToInt32(b, 40)));
        int d = 48; // os dados: a região das posições do 1º lote
        Assert.Equal((0u, 0u, 0x01000101u, 0x6C000000u | (108u << 16) | 0x8000u | 8u),
            (BitConverter.ToUInt32(b, d), BitConverter.ToUInt32(b, d + 4), BitConverter.ToUInt32(b, d + 8), BitConverter.ToUInt32(b, d + 12)));
        Assert.Equal((5f, -5f, 2.5f, 1f), (BitConverter.ToSingle(b, d + 16 + 5 * 16), BitConverter.ToSingle(b, d + 16 + 5 * 16 + 4),
            BitConverter.ToSingle(b, d + 16 + 5 * 16 + 8), BitConverter.ToSingle(b, d + 16 + 5 * 16 + 12)));
        // a região das cores: o UNPACK em 8 + 108 e a cor inteira como o CoresInteiras da engine (x 128, truncado; 0x80)
        int c = d + 16 * 109;
        Assert.Equal(0x6C000000u | (108u << 16) | 0x8000u | (8u + 108u), BitConverter.ToUInt32(b, c + 12));
        Assert.Equal((32u, 64u, 192u, 0x80u), (BitConverter.ToUInt32(b, c + 16), BitConverter.ToUInt32(b, c + 20), BitConverter.ToUInt32(b, c + 24), BitConverter.ToUInt32(b, c + 28)));
        // o 2º lote: o UNPACK de 93 e o 1º vértice dele é o 108
        int l2 = d + 16 * 218;
        Assert.Equal(0x6C000000u | (93u << 16) | 0x8000u | 8u, BitConverter.ToUInt32(b, l2 + 12));
        Assert.Equal(108f, BitConverter.ToSingle(b, l2 + 16));
        Assert.Equal(48 + 16 * (218 + 188), b.Length);
    }

    /// <summary>
    /// O formato menor (HE2 etapa 2a): os códigos da VIF na ordem que a engine confere, a posição de volta pela conta da VU1
    /// (passo * (2^23 + n) + mínimo - passo * 2^23, em float) a até 2 passos da original, a cor em bytes e o tamanho.
    /// </summary>
    [Fact]
    public void TheSmallerBatchFormatDecodesBackToThePositions()
    {
        var rnd = new Random(7);
        var pos = Enumerable.Range(0, 150).Select(_ => new Vector3(rnd.NextSingle() * 40f - 20f, rnd.NextSingle() * 3f, 5f)).ToList();
        var cor = Enumerable.Range(0, 150).Select(i => new Vector3(0.25f, 0.5f, 1.5f)).ToList();
        var st = Enumerable.Range(0, 150).Select(i => new Vector2(i * 0.1f, -i * 0.2f)).ToList();
        var malha = new Ps2Projeto.Ps2Malha(pos, cor, st);
        byte[] b = Ps2Projeto.LotesVu1Compacto(malha, true)!;
        Assert.Equal("LOTC", System.Text.Encoding.ASCII.GetString(b, 0, 4));
        int n = BitConverter.ToInt32(b, 4), qw = BitConverter.ToInt32(b, 8);
        Assert.Equal((3, 2), (n, BitConverter.ToInt32(b, 12))); // 72 + 72 + 6 vértices; o prefixo do TEX0
        float[] passo = [BitConverter.ToSingle(b, 16), BitConverter.ToSingle(b, 20), BitConverter.ToSingle(b, 24)];
        float[] min = [BitConverter.ToSingle(b, 32), BitConverter.ToSingle(b, 36), BitConverter.ToSingle(b, 40)];
        Assert.Equal(1e-6f, passo[2]); // o eixo sem largura (z = 5): o passo pequeno, sem erro de 1 m na volta
        int dados = 48 + 16 * n, v0 = 0;
        for (int i = 0; i < n; i++)
        {
            int k = BitConverter.ToInt32(b, 48 + 16 * i), ini = BitConverter.ToInt32(b, 52 + 16 * i), q = BitConverter.ToInt32(b, 56 + 16 * i);
            Assert.Equal((10 + 3 * k + 1 + 2 * k + 3) / 4, q);
            int w = dados + 16 * ini;
            Assert.Equal(0x30000000u, BitConverter.ToUInt32(b, w));
            Assert.Equal(0x6D000000u | ((uint)k << 16) | 0xC000u | 10u, BitConverter.ToUInt32(b, w + 28));
            for (int v = 0; v < k; v++)
                for (int e = 0; e < 3; e++)
                {
                    float f = Ps2Projeto.BaseLoteCompacto + BitConverter.ToUInt16(b, w + 32 + 8 * v + 2 * e);
                    float dec = passo[e] * f + (min[e] - passo[e] * Ps2Projeto.BaseLoteCompacto);
                    float orig = e == 0 ? pos[v0 + v].X : (e == 1 ? pos[v0 + v].Y : pos[v0 + v].Z);
                    Assert.True(MathF.Abs(dec - orig) <= 2f * passo[e] + 1e-5f * (MathF.Abs(orig) + 1f), $"vértice {v0 + v}, eixo {e}: {dec} x {orig}");
                }
            int c = w + 32 + 8 * k;
            Assert.Equal((0x05000000u, 0x6E000000u | ((uint)k << 16) | 0xC000u | (10u + (uint)k)), (BitConverter.ToUInt32(b, c), BitConverter.ToUInt32(b, c + 4)));
            Assert.Equal(new byte[] { 32, 64, 192, 0x80 }, b.AsSpan(c + 8, 4).ToArray());
            int s = c + 8 + 4 * k;
            Assert.Equal(0x64000000u | ((uint)k << 16) | 0x8000u | (10u + 2u * (uint)k), BitConverter.ToUInt32(b, s));
            Assert.Equal(st[v0].Y, BitConverter.ToSingle(b, s + 8));
            v0 += k;
        }
        Assert.Equal(dados + 16 * qw, b.Length);
        // o de antes com 48 bytes por vértice (3 regiões de 16): o menor fica abaixo da metade
        Assert.True(b.Length * 2 < Ps2Projeto.LotesVu1(malha, true).Length);
        // a cor acima de 255 (2,0 x 128 = 256) não cabe no byte: fica o "LOTE"
        var forte = new Ps2Projeto.Ps2Malha(pos, cor.Select(_ => new Vector3(2f, 0f, 0f)).ToList(), st);
        Assert.Null(Ps2Projeto.LotesVu1Compacto(forte, true));
        Assert.Equal("LOTE", System.Text.Encoding.ASCII.GetString(Ps2Projeto.LotesDoPacote(forte, true), 0, 4));
    }

    [Fact]
    public void OnlyObjectsMarkedAsReadyGoWithBatchesInThePack()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoLotes");
        Ps2RecargaTests.Objeto(p, "a_parado", "Parado", SKColors.Red, SKColors.Blue, lotePronto: true);
        Ps2RecargaTests.Objeto(p, "b_comum", "Comum", SKColors.Yellow, SKColors.Green, mipmap: true);
        var problemas = new List<string>();
        Ps2Projeto.GerarPacote(p, problemas);
        Assert.Empty(problemas);
        byte[] d = File.ReadAllBytes(Path.Combine(p, "build", Ps2Projeto.ArquivoPacote));
        List<Ps2Projeto.Ps2ModeloColetado> modelos = Ps2Projeto.ColetarModelos(p, []);
        int n = BitConverter.ToInt32(d, 8);
        int vistos = 0;
        for (int k = 0; k < n; k++)
        {
            int e = 64 + 32 * k;
            if (BitConverter.ToInt32(d, e + 4) != 1) continue;
            int ini = BitConverter.ToInt32(d, e + 8), td = BitConverter.ToInt32(d, e + 12), tr = BitConverter.ToInt32(d, e + 16);
            byte[] m = BitConverter.ToInt32(d, e + 20) == 1 ? Ps2Lz4.Descomprimir(d.AsSpan(ini, td), tr) : d.AsSpan(ini, td).ToArray();
            Ps2Projeto.Ps2ModeloColetado c = modelos[BitConverter.ToInt32(d, e + 28)];
            int marcas = BitConverter.ToInt32(m, 44);
            Assert.Equal(c.LotePronto, (marcas & 2) != 0);
            // F24: a marca 4 (mipmap) só no que pediu, e com ela os índices vão em linhas (sem a marca 1)
            Assert.Equal(c.Mipmap, (marcas & 4) != 0);
            if (c.Mipmap) Assert.Equal(0, marcas & 1);
            // o bloco dos lotes logo depois da paleta (alinhado a 16), igual ao LotesVu1 da malha
            int verts = c.Malha.Pos.Count, st = (48 + verts * 24 + 15) & ~15, tex = (st + verts * 8 + 15) & ~15;
            int fim = (((tex + c.Textura!.Indices.Length + 15) & ~15) + 4 * c.Textura.Clut.Length + 15) & ~15;
            if (c.LotePronto) Assert.Equal(Ps2Projeto.LotesDoPacote(c.Malha, true), m.AsSpan(fim).ToArray());
            else Assert.Equal(fim, m.Length);
            vistos++;
        }
        Assert.Equal(2, vistos);
    }
}
