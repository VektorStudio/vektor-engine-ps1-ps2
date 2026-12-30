using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O terreno do PS2 por regra (GP1, 16/11/2026; <see cref="Ps2TerrenoGerador"/>): a mesma receita dá a mesma imagem e
/// outra semente muda; a inclinação pedida vale na grade que o jogo lê (o <see cref="Ps2Terreno.Ler"/>, com o 8 bits da
/// imagem); o barranco sobe nas bordas e o vale afunda o meio; a estrada é abaulada no meio, tem as valetas dos lados e
/// sobe e desce devagar; o lugar plano fica na altura pedida; a imagem anterior é guardada e a receita vai e volta.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2TerrenoGeradorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2tgen_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2TerrenoGeradorTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); }
        catch (IOException) { /* pasta temporária */ }
    }

    // o projeto sem ps2projeto.json: o terreno padrão (64 m, 8 m de altura, grade de 65)
    private const float Tam = 64f, Alto = 8f;

    private static float A(float[] h, float x, float z)
    {
        int n = (int)Math.Round(Math.Sqrt(h.Length));
        int i = (int)Math.Round((x / Tam + 0.5f) * (n - 1)), j = (int)Math.Round((z / Tam + 0.5f) * (n - 1));
        return h[j * n + i];
    }

    /// <summary>AQ6: a praia no lado x+ com a água a 2 m: em terra (x = -20) o chão de sempre, na rampa a areia descendo
    /// até a água, na linha (x = 10) a altura da água, depois o fundo descendo até 1,5 m abaixo; o texto da praia.</summary>
    [Fact]
    public void APraiaDesceAteAAguaEOFundoContinua()
    {
        var pr = Ps2TerrenoTexto.Praia("x+,2,10,8,1.5");
        Assert.Equal(new Ps2TerrenoPraia("x+", 2f, 10f, 8f, 1.5f), pr);
        Assert.Throws<FormatException>(() => Ps2TerrenoTexto.Praia("y+,2,10,8,1.5"));
        var r = new Ps2TerrenoReceita { Semente = 3, Morros = 0.3f, Base = 0.5f, Praia = pr };
        float[] h = Ps2TerrenoGerador.Alturas(r, Tam, Alto);
        float terra = A(h, -20f, 0f), meioRampa = A(h, 6f, 0f), linha = A(h, 10f, 0f), fundo = A(h, 24f, 0f);
        Assert.True(terra > 2.5f, $"a terra longe da praia fica acima da água ({terra:0.00} m)");
        Assert.InRange(linha, 1.7f, 2.2f);                 // a areia encosta na água
        Assert.True(meioRampa > linha && meioRampa < terra + 0.01f, $"a rampa desce ({terra:0.00} > {meioRampa:0.00} > {linha:0.00})");
        Assert.InRange(fundo, 0.3f, 0.8f);                 // 1,5 m abaixo da água, depois da rampa do fundo
    }

    [Fact]
    public void AMesmaReceitaDaOMesmoTerrenoEOutraSementeMuda()
    {
        var r = new Ps2TerrenoReceita { Semente = 7, Morros = 0.4f };
        float[] a = Ps2TerrenoGerador.Alturas(r, Tam, Alto), b = Ps2TerrenoGerador.Alturas(r, Tam, Alto);
        Assert.Equal(a, b);
        float[] c = Ps2TerrenoGerador.Alturas(r with { Semente = 8 }, Tam, Alto);
        Assert.True(a.Zip(c).Max(p => Math.Abs(p.First - p.Second)) > 0.3f, "outra semente tem de mudar os morros");
        // o ruído fica na faixa esperada
        for (int k = 0; k < 2000; k++)
        {
            float v = Ps2TerrenoGerador.Ruido(k * 0.37f, k * 0.11f, 3);
            Assert.InRange(v, -1.05f, 1.05f);
        }
    }

    [Fact]
    public void AInclinacaoPedidaValeNaGradeDoJogo()
    {
        foreach (float graus in new[] { 15f, 24f, 35f })
        {
            string proj = Path.Combine(_dir, "incl" + (int)graus);
            var r = new Ps2TerrenoReceita { Semente = 11, Morros = 0.9f, EscalaMorros = 8, Barranco = 0.9f, LarguraBarranco = 4, InclinacaoMax = graus };
            Ps2TerrenoGerado g = Ps2TerrenoGerador.Gerar(proj, r);
            Assert.True(g.InclinacaoMaxMedida <= graus + 1.0f, $"pedido {graus}°, medido {g.InclinacaoMaxMedida:0.0}°");
            Assert.DoesNotContain(g.Avisos, a => a.Contains("passou da pedida"));
            Assert.True(g.Desnivel >= 1.5f, $"o terreno tem de ter relevo de verdade (desnível {g.Desnivel:0.00} m)");
        }
    }

    [Fact]
    public void OBarrancoSobeNasBordasEOValeAfundaOMeio()
    {
        var plano = new Ps2TerrenoReceita { Morros = 0, Barranco = 0, Vale = 0 };
        float[] h0 = Ps2TerrenoGerador.Alturas(plano, Tam, Alto);
        Assert.InRange(h0.Max() - h0.Min(), 0, 0.001f);
        float[] hb = Ps2TerrenoGerador.Alturas(plano with { Barranco = 0.5f, LarguraBarranco = 10 }, Tam, Alto);
        Assert.True(A(hb, 31.5f, 0) > A(hb, 0, 0) + 1.5f, "a borda tem de ficar mais alta que o meio");
        Assert.Equal(A(h0, 0, 0), A(hb, 0, 0), 3); // o meio não muda
        float[] hv = Ps2TerrenoGerador.Alturas(plano with { Base = 0.5f, Vale = 0.3f }, Tam, Alto);
        Assert.True(A(hv, 0, 0) < A(hv, 25, 0) - 1f, "o meio tem de afundar");
    }

    [Fact]
    public void AEstradaEAbauladaTemValetasESegueDevagar()
    {
        var r = new Ps2TerrenoReceita
        {
            Semente = 3, Morros = 0.35f, Barranco = 0, InclinacaoMax = 30,
            Estrada = [[-30f, 0f], [30f, 0f]], LarguraEstrada = 4, Abaulado = 0.1f, Valeta = 0.3f, LarguraValeta = 1f,
        };
        float[] h = Ps2TerrenoGerador.Alturas(r, Tam, Alto);
        foreach (float x in new[] { -20f, 0f, 20f })
        {
            float meio = A(h, x, 0), beira = A(h, x, 1.75f), valeta = A(h, x, 2.5f);
            Assert.True(meio > beira, $"x={x}: o meio da pista ({meio:0.000}) tem de ficar acima da beirada ({beira:0.000})");
            Assert.True(valeta < beira - 0.15f, $"x={x}: a valeta ({valeta:0.000}) tem de ficar abaixo da beirada ({beira:0.000})");
        }
        // sobe e desce devagar: a inclinação ao longo do meio da pista fica bem abaixo da do terreno em volta
        float maxPista = 0;
        for (float x = -28; x < 28; x += 1) maxPista = Math.Max(maxPista, Math.Abs(A(h, x + 1, 0) - A(h, x, 0)));
        Assert.True(maxPista < 0.12f, $"a pista sobe {maxPista:0.000} m por metro no pior lugar");
    }

    [Fact]
    public void OLugarPlanoFicaNaAlturaPedida()
    {
        string proj = Path.Combine(_dir, "porta");
        var r = new Ps2TerrenoReceita { Semente = 5, Morros = 0.6f, Planos = [new Ps2TerrenoPlano(10, -8, 2.5f, 2.0f)] };
        Ps2TerrenoGerado g = Ps2TerrenoGerador.Gerar(proj, r);
        Assert.Empty(g.Avisos);
        var d = Ps2Terreno.Ler(proj, [])!;
        // o chão do jogo (a mesma conta dos pés) dentro do raio, com a folga de um nível da imagem de 8 bits
        foreach ((float x, float z) in new[] { (10f, -8f), (11.5f, -8f), (10f, -6.5f), (8.5f, -9f) })
            Assert.InRange(Ps2Terreno.Altura(d, x, z), 2.0f - 0.08f, 2.0f + 0.08f);
        // fora do mapa de altura pedida: o aviso
        Ps2TerrenoGerado g2 = Ps2TerrenoGerador.Gerar(proj, r with { Planos = [new Ps2TerrenoPlano(0, 0, 2, 20)] });
        Assert.Contains(g2.Avisos, a => a.Contains("vai em 8"));
    }

    [Fact]
    public void GuardaAImagemAnteriorEAReceitaVaiEVolta()
    {
        string proj = Path.Combine(_dir, "receita");
        var r = new Ps2TerrenoReceita
        {
            Semente = 42, Vale = 0.1f, Estrada = [[0f, -20f], [5f, 0f], [0f, 20f]],
            Planos = [new Ps2TerrenoPlano(-5, 5, 2, 1.5f)],
        };
        Ps2TerrenoGerado g1 = Ps2TerrenoGerador.Gerar(proj, r);
        Assert.Null(g1.Anterior);
        Ps2TerrenoGerado g2 = Ps2TerrenoGerador.Gerar(proj, r with { Semente = 43 });
        Assert.NotNull(g2.Anterior);
        Assert.True(File.Exists(g2.Anterior));
        Ps2TerrenoReceita lida = Ps2TerrenoGerador.LerReceita(proj)!;
        Assert.Equal(43, lida.Semente);
        Assert.Equal(3, lida.Estrada.Count);
        Assert.Equal(5f, lida.Estrada[1][0]);
        Assert.Equal(new Ps2TerrenoPlano(-5, 5, 2, 1.5f), Assert.Single(lida.Planos));
        // a receita lida gera o mesmo terreno
        Assert.Equal(Ps2TerrenoGerador.Alturas(r with { Semente = 43 }, Tam, Alto), Ps2TerrenoGerador.Alturas(lida, Tam, Alto));
        // e o jogo lê a imagem: o terreno_ia.c sai com a grade inteira
        Assert.Equal(64 * 64 * 2, Ps2Terreno.Gerar(Directory.CreateDirectory(Path.Combine(proj, "src")).Parent!.FullName, []));
    }

    /// <summary>GP6 (20/11/2026): com as cores na receita, a cor.png sai junto: a pista com a cor da estrada, a areia da
    /// praia, o fundo debaixo d'água, a grama no plano; o jogo lê a cor (o Ps2Terreno.Ler usa a imagem, não a altura); a
    /// anterior fica guardada; sem as cores, a cor.png não é tocada.</summary>
    [Fact]
    public void ACorDoChaoSaiJuntoComORelevo()
    {
        string proj = Path.Combine(_dir, "cor");
        string pasta = Path.Combine(proj, "assets", Ps2Terreno.Pasta);
        var cores = new Ps2TerrenoCores { Grama = "#00FF00", Estrada = "#FF0000", Areia = "#FFFF00", Fundo = "#0000FF", Variacao = 0f };
        var r = new Ps2TerrenoReceita
        {
            Semente = 5, Morros = 0f, Barranco = 0f, Base = 0.5f,
            Estrada = [[-20f, -10f], [10f, -10f]], LarguraEstrada = 4f,
            Praia = new Ps2TerrenoPraia("x+", 4f, 20f, 6f, 2f),
            Cores = cores,
        };
        Ps2TerrenoGerado g = Ps2TerrenoGerador.Gerar(proj, r);
        Assert.NotNull(g.Cor);
        Assert.Null(g.CorAnterior);
        using (var bmp = SkiaSharp.SKBitmap.Decode(g.Cor))
        {
            int n = bmp.Width;
            SkiaSharp.SKColor P(float x, float z) => bmp.GetPixel((int)Math.Round((x / Tam + 0.5f) * (n - 1)), (int)Math.Round((z / Tam + 0.5f) * (n - 1)));
            Assert.Equal(new SkiaSharp.SKColor(255, 0, 0), P(-5f, -10f));   // o meio da pista
            Assert.Equal(new SkiaSharp.SKColor(0, 255, 0), P(-15f, 10f));   // o plano longe de tudo
            Assert.Equal(new SkiaSharp.SKColor(255, 255, 0), P(19f, 10f));  // a areia junto da linha da água
            Assert.Equal(new SkiaSharp.SKColor(0, 0, 255), P(28f, 10f));   // o fundo, depois da linha
        }
        // o jogo pinta pela cor.png: o verde do plano chega na grade (com a luz por cima, o verde manda)
        Ps2TerrenoDados d = Ps2Terreno.Ler(proj, [])!;
        System.Numerics.Vector3 c = d.Cor[(d.Lado / 2 + d.Lado / 6) * d.Lado + d.Lado / 4];
        Assert.True(c.Y > c.X * 3 && c.Y > c.Z * 3, $"o plano tem de sair verde no jogo ({c})");
        // de novo: a anterior fica guardada; sem as cores, a cor.png não muda
        Ps2TerrenoGerado g2 = Ps2TerrenoGerador.Gerar(proj, r);
        Assert.NotNull(g2.CorAnterior);
        Assert.True(File.Exists(g2.CorAnterior));
        byte[] antes = File.ReadAllBytes(Path.Combine(pasta, Ps2Terreno.ArquivoCor));
        Ps2TerrenoGerado g3 = Ps2TerrenoGerador.Gerar(proj, r with { Cores = null, Semente = 6 });
        Assert.Null(g3.Cor);
        Assert.Equal(antes, File.ReadAllBytes(Path.Combine(pasta, Ps2Terreno.ArquivoCor)));
        // a receita guarda as cores
        Assert.Equal("#FF0000", Ps2TerrenoGerador.ReceitaDeJson(Ps2TerrenoGerador.ReceitaJson(r)).Cores!.Estrada);
    }
}
