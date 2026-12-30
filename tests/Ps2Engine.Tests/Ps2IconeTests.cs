using System.Numerics;
using System.Text;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Producao.Editor;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O ícone 3D do save no navegador da BIOS (Ps2Icone): o JOGO.ICN no layout do exportador de ícones da Sony (cabeçalho,
/// vértices em ponto fixo, animação de 1 forma, textura de 128x128 em 16 bits) e o título em Shift-JIS de largura cheia.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2IconeTests
{
    [Fact]
    public void IcnHasTheSonyLayoutWithTheModelStandingInIconSpace()
    {
        Ps2Icone.Modelo cubo = Ps2Icone.Cubo();
        byte[] icn = Ps2Icone.Icn(cubo);
        int nv = cubo.Pos.Count;
        Assert.Equal(36, nv);
        // o tamanho: cabeçalho 20 + vértices (8 + 8 + 4 + 4) + animação 20 + 1 forma (8 + 8) + textura 128x128x2
        Assert.Equal(20 + nv * 24 + 20 + 16 + 128 * 128 * 2, icn.Length);
        Assert.Equal(0x00010000, BitConverter.ToInt32(icn, 0));
        Assert.Equal((1, Ps2Icone.Atributos, 1.0f, nv), (BitConverter.ToInt32(icn, 4), BitConverter.ToInt32(icn, 8), BitConverter.ToSingle(icn, 12), BitConverter.ToInt32(icn, 16)));
        // o espaço do ícone: Y para baixo, os pés em 0 e 16 unidades de altura (6:10: x 1024), o w do vértice = 0 (como o ícone da Sony)
        short minY = short.MaxValue, maxY = short.MinValue;
        for (int v = 0; v < nv; v++)
        {
            short y = BitConverter.ToInt16(icn, 20 + v * 24 + 2);
            minY = Math.Min(minY, y);
            maxY = Math.Max(maxY, y);
            Assert.Equal(0, BitConverter.ToInt16(icn, 20 + v * 24 + 6));
            Assert.Equal(0, BitConverter.ToInt16(icn, 20 + v * 24 + 14));
            // a normal tem módulo 1 (4:12)
            var n = new Vector3(BitConverter.ToInt16(icn, 20 + v * 24 + 8), BitConverter.ToInt16(icn, 20 + v * 24 + 10), BitConverter.ToInt16(icn, 20 + v * 24 + 12)) / 4096f;
            Assert.InRange(n.Length(), 0.99f, 1.01f);
        }
        Assert.Equal((-16 * 1024, 0), ((int)minY, (int)maxY));
        // a cor do 1º vértice: o vermelho do cubo (0,9 x 128) e o alfa 128
        Assert.Equal(115u, BitConverter.ToUInt32(icn, 20 + 20) & 0xFF);
        Assert.Equal(128u, BitConverter.ToUInt32(icn, 20 + 20) >> 24);
        // a animação: 1 sequência de 99 quadros, 1 forma (a 0) com 1 chave (quadro 0, peso 1), como o ícone da Sony
        int a = 20 + nv * 24;
        Assert.Equal((1, 99, 1.0f, 0, 1), (BitConverter.ToInt32(icn, a), BitConverter.ToInt32(icn, a + 4), BitConverter.ToSingle(icn, a + 8), BitConverter.ToInt32(icn, a + 12), BitConverter.ToInt32(icn, a + 16)));
        Assert.Equal((0, 1, 0.0f, 1.0f), (BitConverter.ToInt32(icn, a + 20), BitConverter.ToInt32(icn, a + 24), BitConverter.ToSingle(icn, a + 28), BitConverter.ToSingle(icn, a + 32)));
        // a textura branca em ABGR1555 com o bit 15 ligado
        Assert.Equal(0xFFFF, BitConverter.ToUInt16(icn, a + 36));
    }

    [Fact]
    public void TitleIsFullWidthShiftJisWithTheLineBreak()
    {
        var (t, quebra) = Ps2Icone.Titulo("Ação 2");
        Assert.Equal(68, t.Length);
        Assert.Equal(12, quebra); // "ACAO 2" = 6 letras de 2 bytes
        // "A" = 0x8260, "C" = 0x8262 (sem a cedilha), espaço = 0x8140, "2" = 0x8251
        Assert.Equal(new byte[] { 0x82, 0x60, 0x82, 0x62, 0x82, 0x60, 0x82, 0x6E, 0x81, 0x40, 0x82, 0x51 }, t[..12]);
        // a 2ª linha e o fim em 0
        Assert.Equal(0x82, t[12]);
        Assert.Equal(0x63, t[13]); // "D"
        Assert.Equal(0, t[12 + 12 * 2]);
        string sjis = Encoding.Latin1.GetString(t);
        Assert.DoesNotContain("Ç", sjis, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCharacterOfTheProjectBecomesTheIconAndTooBigFallsBackToTheCube()
    {
        string raiz = Raiz.Repo();
        string glb = Path.Combine(raiz, "engines", "ps2", "modelo3d", "teste", "personagem_teste.glb");
        var problemas = new List<string>();
        Ps2PersonagemDados d = Ps2Personagem.Ler(glb, problemas)!;
        Ps2Icone.Modelo m = Ps2Icone.DoPersonagem(d, problemas)!;
        Assert.Equal(d.Pos.Count, m.Pos.Count);
        Assert.Equal(Ps2Icone.Textura * Ps2Icone.Textura, m.Rgb.Length);
        byte[] icn = Ps2Icone.Icn(m);
        Assert.Equal(20 + d.Pos.Count * 24 + 36 + 128 * 128 * 2, icn.Length);
        // grande demais: o aviso e o cubo
        var grande = d with { Pos = Enumerable.Repeat(Vector3.Zero, Ps2Icone.MaxVerts + 3).ToList() };
        Assert.Null(Ps2Icone.DoPersonagem(grande, problemas));
        Assert.Contains(problemas, p => p.Contains("ícone do cartão", StringComparison.Ordinal));
    }

    private static readonly float[] ChavesForma0 = [0f, 1f, 60f, 0f, 120f, 1f], ChavesForma1 = [0f, 0f, 60f, 1f, 120f, 0f];

    [Fact]
    public void AnimatedIcnHasEveryShapePerVertexAndTheKeysOfEachShape()
    {
        // DT-108: 2 formas (o cubo e uma placa), 120 quadros, as chaves de cada forma (o arranjo do ícone da Sony e das
        // fontes abertas: o número da forma, o número de chaves e as chaves, 8 + 8 por chave)
        Ps2Icone.Modelo cubo = Ps2Icone.Cubo();
        var placa = cubo.Pos.Select(p => new Vector3(p.X, p.Y * 0.25f, p.Z)).ToList();
        var m = cubo with { Formas = [cubo.Pos, placa], Quadros = 120, Chaves = Ps2Icone.ChavesEmLaco(2, 120) };
        byte[] icn = Ps2Icone.Icn(m);
        int nv = cubo.Pos.Count;
        Assert.Equal(2, BitConverter.ToInt32(icn, 4));
        // por vértice: 2 posições (8 + 8), a normal (8), o S,T (4) e a cor (4)
        int a = 20 + nv * 32;
        Assert.Equal((1, 120, 1.0f, 0, 2), (BitConverter.ToInt32(icn, a), BitConverter.ToInt32(icn, a + 4), BitConverter.ToSingle(icn, a + 8), BitConverter.ToInt32(icn, a + 12), BitConverter.ToInt32(icn, a + 16)));
        // a forma 0: 3 chaves (0, 1), (60, 0), (120, 1); a forma 1: (0, 0), (60, 1), (120, 0)
        Assert.Equal((0, 3), (BitConverter.ToInt32(icn, a + 20), BitConverter.ToInt32(icn, a + 24)));
        Assert.Equal(ChavesForma0, Enumerable.Range(0, 6).Select(k => BitConverter.ToSingle(icn, a + 28 + 4 * k)));
        int f1 = a + 28 + 24;
        Assert.Equal((1, 3), (BitConverter.ToInt32(icn, f1), BitConverter.ToInt32(icn, f1 + 4)));
        Assert.Equal(ChavesForma1, Enumerable.Range(0, 6).Select(k => BitConverter.ToSingle(icn, f1 + 8 + 4 * k)));
        Assert.Equal(f1 + 8 + 24 + 128 * 128 * 2, icn.Length);
        // a mesma medida nas 2 formas: o pé do cubo e o da placa no mesmo lugar (y = 0); o topo da placa a 1/4 do cubo
        short Y(int v, int forma) => BitConverter.ToInt16(icn, 20 + v * 32 + forma * 8 + 2);
        Assert.Equal(-16 * 1024, Enumerable.Range(0, nv).Min(v => Y(v, 0)));
        Assert.Equal(-4 * 1024, Enumerable.Range(0, nv).Min(v => Y(v, 1)));
        Assert.Equal(0, Enumerable.Range(0, nv).Max(v => Y(v, 1)));
        // sem formas, o mesmo arquivo de antes (1 forma, a chave da Sony)
        Assert.Equal(Ps2Icone.Icn(cubo), Ps2Icone.Icn(cubo with { Formas = [cubo.Pos], Chaves = [[(0f, 1f)]] }));
        Assert.Throws<ArgumentException>(() => Ps2Icone.Icn(cubo with { Formas = [cubo.Pos, placa], Chaves = [[(0f, 1f)]] }));
    }

    [Fact]
    public void TheCharacterIconIsAnimatedWithTwoPosesOfTheIdleClip()
    {
        string glb = Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "teste", "personagem_teste.glb");
        var problemas = new List<string>();
        Ps2PersonagemDados d = Ps2Personagem.Ler(glb, problemas)!;
        Ps2Icone.Modelo m = Ps2Icone.DoPersonagemAnimado(d, problemas)!;
        Assert.NotNull(m.Formas);
        Assert.Equal(2, m.Formas!.Count);
        Assert.Equal(m.Pos, m.Formas[0]);
        // o parado do personagem de teste tem 31 quadros a 30 por segundo: 62 quadros do ícone (60 por segundo)
        Assert.Equal(62, m.Quadros);
        Assert.True(m.Formas[0].Zip(m.Formas[1]).Max(x => Vector3.Distance(x.First, x.Second)) > 0.01f);
        byte[] icn = Ps2Icone.Icn(m);
        Assert.Equal(2, BitConverter.ToInt32(icn, 4));
        // o de apagar também anima (as mesmas formas, em cinza)
        Assert.Equal(icn.Length, Ps2Icone.Icn(Ps2Icone.Triste(m)).Length);
        // grande demais para animar (o arquivo passaria do maior ícone de 1 forma): a cópia do ícone é reduzida (DT-128;
        // aqui os triângulos repetidos saem) e continua animando
        int vezes = Ps2Icone.MaxVertsAnimado / d.Pos.Count + 1;
        List<T> Rep<T>(List<T> l) => [.. Enumerable.Repeat(l, vezes).SelectMany(x => x)];
        var grande = d with { Pos = Rep(d.Pos), Cor = Rep(d.Cor), St = d.St == null ? null : Rep(d.St), Ossos = Rep(d.Ossos), Pesos = Rep(d.Pesos) };
        Ps2Icone.Modelo reduzido = Ps2Icone.DoPersonagemAnimado(grande, problemas)!;
        Assert.True(reduzido.Pos.Count <= Ps2Icone.MaxVertsAnimado);
        Assert.Equal(2, reduzido.Formas!.Count);
    }

    [Fact]
    public void TheAiPlayerOf4500TrianglesGetsAReducedCopyOnlyForTheIcon()
    {
        // DT-128: o jogador grande (milhares de triângulos) virava o cubo no ícone do cartão. 27/11: o humano do editor
        // (3.456 triângulos, 11 ossos), não o de um projeto: o Farol fora dos testes
        var (cons, _) = ConstrucaoConsole.Ps2(Ps2EditorPersonagemTests.Editavel(), IaHumano.MaxTriangulos, []);
        string glb = Path.Combine(Path.GetTempPath(), "dt128_" + Guid.NewGuid().ToString("N") + ".glb");
        File.WriteAllBytes(glb, cons.Glb);
        var problemas = new List<string>();
        Ps2PersonagemDados d = Ps2Personagem.Ler(glb, problemas)!;
        File.Delete(glb);
        Assert.True(d.Pos.Count > Ps2Icone.MaxVerts);
        // a cópia de 600 triângulos: todo vértice é um vértice do personagem (com os ossos e os pesos dele)
        Ps2PersonagemDados r = Ps2IconeReducao.Reduzir(d, Ps2Icone.MaxVerts / 3)!;
        Assert.InRange(r.Pos.Count / 3, 300, Ps2Icone.MaxVerts / 3);
        var originais = new HashSet<(Vector3, string, string)>();
        for (int v = 0; v < d.Pos.Count; v++) originais.Add((d.Pos[v], Convert.ToHexString(d.Ossos[v]), Convert.ToHexString(d.Pesos[v])));
        for (int v = 0; v < r.Pos.Count; v++) Assert.Contains((r.Pos[v], Convert.ToHexString(r.Ossos[v]), Convert.ToHexString(r.Pesos[v])), originais);
        // o tamanho do personagem fica (a caixa em volta, dentro de 3% da altura)
        static (Vector3 Min, Vector3 Max) Caixa(List<Vector3> l) => (l.Aggregate(Vector3.Min), l.Aggregate(Vector3.Max));
        var (a0, a1) = Caixa(d.Pos);
        var (b0, b1) = Caixa(r.Pos);
        float h = a1.Y - a0.Y;
        Assert.True(Vector3.Distance(a0, b0) < 0.03f * h && Vector3.Distance(a1, b1) < 0.03f * h, $"caixa {a0}-{a1} virou {b0}-{b1}");
        // o ícone: a cópia reduzida e animada (não o cubo), dentro do tamanho do maior ícone
        Ps2Icone.Modelo m = Ps2Icone.DoPersonagemAnimado(d, problemas)!;
        Assert.NotEqual(Ps2Icone.Cubo().Pos.Count, m.Pos.Count);
        Assert.True(m.Pos.Count <= Ps2Icone.MaxVertsAnimado);
        Assert.Equal(2, m.Formas!.Count);
        Assert.Contains(problemas, p => p.Contains("cópia reduzida", StringComparison.Ordinal));
        // (2 formas: 32 bytes por vértice; a animação com 3 chaves por forma)
        Assert.True(Ps2Icone.Icn(m).Length <= 20 + Ps2Icone.MaxVertsAnimado * 32 + 20 + 2 * (8 + 3 * 8) + 128 * 128 * 2);
        // o parado também cabe (600 triângulos no máximo)
        Assert.True(Ps2Icone.DoPersonagem(d, problemas)!.Pos.Count <= Ps2Icone.MaxVerts);
    }

    [Fact]
    public void IconSysHasTheLibmcLayout()
    {
        var (t, quebra) = Ps2Icone.Titulo("Teste");
        byte[] s = Ps2Icone.IconSys(t, quebra, "JOGO.ICN", "JOGO.ICN", "APAGAR.ICN");
        Assert.Equal(964, s.Length);
        Assert.Equal("PS2D"u8.ToArray(), s[..4]);
        Assert.Equal((0, quebra, 0x60), (BitConverter.ToUInt16(s, 4), (int)BitConverter.ToUInt16(s, 6), BitConverter.ToInt32(s, 12)));
        Assert.Equal(t, s[192..260]);
        Assert.Equal("JOGO.ICN", Encoding.ASCII.GetString(s, 260, 8));
        Assert.Equal("APAGAR.ICN", Encoding.ASCII.GetString(s, 388, 10));
        Assert.Equal(0.24f, BitConverter.ToSingle(s, 176));
        // os mesmos valores do cartao.c da engine (o fundo e a 1ª luz)
        string c = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "cartao.c"));
        Assert.Contains("{ 40, 40, 90, 0 }", c, StringComparison.Ordinal);
        Assert.Equal((40, 40, 90), (BitConverter.ToInt32(s, 16), BitConverter.ToInt32(s, 20), BitConverter.ToInt32(s, 24)));
        Assert.Contains("{ 0.48f, 0.48f, 0.43f, 0 }", c, StringComparison.Ordinal);
        Assert.Equal(0.48f, BitConverter.ToSingle(s, 128));
    }

    [Fact]
    public void DeleteIconIsTheSameModelInDarkGray()
    {
        Ps2Icone.Modelo cubo = Ps2Icone.Cubo();
        Ps2Icone.Modelo triste = Ps2Icone.Triste(cubo);
        Assert.Equal(cubo.Pos, triste.Pos);
        Assert.All(triste.Cor, c => Assert.True(c.X == c.Y && c.Y == c.Z && c.X <= 0.6f));
        Assert.All(triste.Rgb, k => Assert.Equal((k & 0xFF) * 0x010101u, k));
        byte[] a = Ps2Icone.Icn(triste), b = Ps2Icone.Icn(cubo);
        Assert.Equal(b.Length, a.Length); // o mesmo formato e tamanho do JOGO.ICN
        Assert.NotEqual(b, a);
        string c = Ps2Icone.Codigo(b, new byte[68], 16, a);
        Assert.Contains($"const int g_IconeApagarTam = {a.Length};", c, StringComparison.Ordinal);
        Assert.Contains("const int g_IconeApagarTam = 0;", Ps2Icone.Codigo(b, new byte[68], 16), StringComparison.Ordinal);
    }
}
