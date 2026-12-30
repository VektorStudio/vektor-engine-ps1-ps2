using System.Diagnostics;
using System.Numerics;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Sprites;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// HE17 (22/11/2026): a tela do fundo pré-renderizado (<see cref="Ps2FundoCena"/>): o clique na tela vira o ponto do chão
/// (ida e volta com o Projetar), os volumes das formas no Z, a máscara com o Z constante, a IA calibrada pelo chão, a prévia
/// que esconde o boneco atrás da caixa, o json, o Lua gerado (rodado no Lua do PC), o salvar inteiro e o ps1cli --de.
/// </summary>
[Collection("Ps2")]
public sealed class FundoCenaTests : IDisposable
{
    private const double DoisA30 = 1073741824.0;
    private readonly string _dir;
    private readonly Xunit.Abstractions.ITestOutputHelper _saida;

    public FundoCenaTests(Xunit.Abstractions.ITestOutputHelper saida)
    {
        _saida = saida;
        string raiz = Path.GetTempPath();
        _dir = Path.Combine(raiz, "testes_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // o Z do GS a d metros, escrito à mão como no FundoTests
    private static double ZA(double d) => (-(2001.0 / 1999.0) + 4000.0 / (1999.0 * d) + 1) * DoisA30;

    private static readonly (Vector3 Pos, Vector3 Alvo, bool Larga)[] Cameras =
    [
        (new(0, 1.5f, 5), new(0, 1.5f, 0), false),
        (new(3, 2.5f, 4.5f), new(0, 1, 0), false),
        (new(-4, 6, -3), new(1, 0, 2), true),
        (new(5, 1.2f, 0), new(0, 0.3f, 0.5f), true),
    ];

    [Fact]
    public void FundoCenaInversaDaMatriz()
    {
        foreach (var (pos, alvo, larga) in Cameras)
        {
            double[] m = Ps2Fundo.MundoTela(pos, alvo, larga);
            double[] p = Ps2Fundo.Multiplicar(m, Ps2FundoCena.Inverter(m));
            for (int i = 0; i < 16; i++) Assert.Equal(i % 5 == 0 ? 1.0 : 0.0, p[i], 9);
        }
    }

    [Fact]
    public void FundoCenaCliqueVaiParaOChaoEVolta()
    {
        foreach (var (pos, alvo, larga) in Cameras)
        {
            var cam = new Ps2FundoCamera(pos, alvo, larga);
            int acertos = 0;
            // do chão para a tela e de volta
            for (int x = -6; x <= 6; x += 2)
                for (int z = -6; z <= 6; z += 2)
                {
                    var p = new Vector3(x, 0, z);
                    Ps2FundoPonto t = cam.Projetar(p);
                    if (t.W < 1.5 || t.Px is < 0 or > 640 || t.Py is < 0 or > 448) continue;
                    Vector3? volta = cam.NoChao(t.Px, t.Py);
                    Assert.NotNull(volta);
                    Assert.True(Vector3.Distance(p, volta!.Value) < 2e-3f, $"{p} voltou {volta} (câmera {pos})");
                    acertos++;
                }
            Assert.True(acertos >= 4, $"câmera {pos}: só {acertos} pontos na tela");
            // da tela para o chão e de volta para o mesmo pixel, com o w do raio igual ao do Projetar
            for (int j = 240; j < 448; j += 37)
                for (int i = 5; i < 640; i += 61)
                {
                    if (cam.NoPlano(i, j, 0, out double w) is not { } c) continue;
                    Ps2FundoPonto t = cam.Projetar(c);
                    Assert.Equal(i, t.Px, 2);
                    Assert.Equal(j, t.Py, 2);
                    Assert.Equal(w, t.W, 3);
                }
        }
        // o céu (acima do horizonte de uma câmera reta) não corta o chão
        Assert.Null(new Ps2FundoCamera(new(0, 1.5f, 5), new(0, 1.5f, 0), false).NoChao(320, 100));
        // a outra altura: o pixel no plano y = 1
        var c1 = new Ps2FundoCamera(new(0, 3, 6), new(0, 0, 0), false);
        Vector3 q = c1.NoPlano(300, 260, 1, out _)!.Value;
        Assert.Equal(1f, q.Y, 5);
        Assert.Equal(300, c1.Projetar(q).Px, 2);
    }

    [Fact]
    public void FundoCenaGiroEInclinacaoIdaEVolta()
    {
        var pos = new Vector3(2, 3, 4);
        foreach (var (g, i) in new[] { (0.0, 0.0), (35.0, -20.0), (-120.0, 10.0), (179.0, -60.0) })
        {
            Vector3 alvo = Ps2FundoCena.AlvoDeGiro(pos, g, i, 7);
            Assert.Equal(7f, Vector3.Distance(pos, alvo), 4);
            (double g2, double i2) = Ps2FundoCena.Giro(pos, alvo);
            Assert.Equal(g, g2, 3);
            Assert.Equal(i, i2, 3);
        }
    }

    [Fact]
    public void FundoCenaCaixaRasterizada()
    {
        // a caixa de 2 m vista de frente a 5 m da face: a silhueta é a da face da frente (o mesmo quadrado do FundoTests)
        var cam = new Ps2FundoCamera(new(0, 1, 6), new(0, 1, 0), false);
        uint[] z = Ps2Fundo.RasterizarZ(Ps2FundoCena.Caixa(new(-1, 0, -1), new(1, 2, 1)), cam.Pos, cam.Alvo, false);
        Assert.Equal(293 * 273, z.Count(v => v != 0));
        for (int j = 0; j < 448; j += 7)
            for (int i = 0; i < 640; i += 7)
                Assert.Equal(i is >= 174 and <= 466 && j is >= 88 and <= 360, z[j * 640 + i] != 0);
        Assert.InRange((double)z[224 * 640 + 320], ZA(5) - 2, ZA(5) + 1);
        // o retângulo da forma é a mesma caixa
        var f = new Ps2FundoForma { Tipo = Ps2FundoForma.Retangulo, Pontos = [[1, 1], [-1, -1]], Altura = 2 };
        Assert.Equal(z, Ps2Fundo.RasterizarZ(Ps2FundoCena.Volume(f), cam.Pos, cam.Alvo, false));
    }

    [Fact]
    public void FundoCenaCilindroRasterizado()
    {
        // o cilindro de raio 1 (64 lados) no eixo, a câmera a 6 m: a metade da largura na tela é 2048 · (5/14) · tan(asin(1/6))
        var cam = new Ps2FundoCamera(new(0, 1, 6), new(0, 1, 0), false);
        uint[] z = Ps2Fundo.RasterizarZ(Ps2FundoCena.Cilindro(0, 0, 1, 2, 64), cam.Pos, cam.Alvo, false);
        int esq = Enumerable.Range(0, 640).First(i => z[224 * 640 + i] != 0), dir = Enumerable.Range(0, 640).Last(i => z[224 * 640 + i] != 0);
        double meia = 2048.0 * 5.0 / 14.0 / Math.Sqrt(35.0);
        Assert.InRange(esq, 320 - meia - 1.5, 320 - meia + 1.5);
        Assert.InRange(dir, 320 + meia - 1.5, 320 + meia + 1.5);
        // o canto do polígono em (0, 1, 1) está a 5 m: o Z do meio
        Assert.InRange((double)z[224 * 640 + 320], ZA(5) - 2, ZA(5) + 1);
        // o círculo da forma é o mesmo cilindro
        var f = new Ps2FundoForma { Tipo = Ps2FundoForma.Circulo, Pontos = [[0, 0]], Raio = 1, Altura = 2 };
        Assert.Equal(z, Ps2Fundo.RasterizarZ(Ps2FundoCena.Volume(f, 64), cam.Pos, cam.Alvo, false));
    }

    [Fact]
    public void FundoCenaMascaraComOZConstante()
    {
        var cam = new Ps2FundoCamera(new(1, 2, 3), new(0, 0.5f, -2), false);
        // o Z a 4 m é o de um ponto a 4 m no eixo da vista, e o da conta feita à mão
        // (o ponto vai em float: 1e-7 do Z)
        Assert.InRange(Ps2FundoCena.ZDaDistancia(4), cam.Projetar(cam.Pos + cam.Frente * 4).Z - 60, cam.Projetar(cam.Pos + cam.Frente * 4).Z + 60);
        Assert.Equal(ZA(4), Ps2FundoCena.ZDaDistancia(4), 3);
        Assert.Equal(4.0, Ps2FundoCena.DistanciaDoZ(ZA(4)), 9);
        var m = new Ps2FundoMascara { Pontos = [[100, 100], [200, 100], [200, 200], [100, 200]], Distancia = 4 };
        uint[] z = Ps2FundoCena.ZMascaras([m]);
        Assert.Equal(100 * 100, z.Count(v => v != 0));
        uint esperado = (uint)ZA(4);
        Assert.All(z.Where(v => v != 0), v => Assert.InRange(v, esperado - 1, esperado + 1));
        Assert.NotEqual(0u, z[100 * 640 + 100]);
        Assert.Equal(0u, z[200 * 640 + 150]);
        Assert.Equal(0u, z[150 * 640 + 200]);
        // a máscara mais perto ganha onde as duas se cruzam (o maior Z)
        var perto = new Ps2FundoMascara { Pontos = [[150, 150], [250, 150], [250, 250]], Distancia = 2 };
        uint[] z2 = Ps2FundoCena.ZMascaras([m, perto]);
        Assert.InRange((double)z2[160 * 640 + 199], ZA(2) - 2, ZA(2) + 2);
    }

    /// <summary>A IA de mentira: 1/w do chão com escala e deslocamento conhecidos; fora do chão, lixo.</summary>
    private static float[] IaSintetica(Ps2FundoCamera cam, double s, double t)
    {
        var ia = new float[640 * 448];
        for (int j = 0; j < 448; j++)
            for (int i = 0; i < 640; i++)
                ia[j * 640 + i] = cam.NoPlano(i, j, 0, out double w) != null ? (float)(s / w + t) : (float)(t * 0.3);
        return ia;
    }

    [Fact]
    public void FundoCenaCalibracaoRecuperaAEscala()
    {
        var cam = new Ps2FundoCamera(new(0, 1.6f, 6), new(0, 0.6f, 0), false);
        const double s = 3.7, t = 0.42;
        float[] ia = IaSintetica(cam, s, t);
        Ps2FundoCalibracao c = Ps2FundoCena.Calibrar(ia, cam, null);
        Assert.True(c.Ok, c.Motivo);
        Assert.Equal(1 / s, c.A, 4);
        Assert.Equal(-t / s, c.B, 4);
        Assert.True(c.ErroMedioM < 0.02, $"erro {c.ErroMedioM} m");
        // um móvel no chão da imagem (sem forma): a IA diz "perto" ali; a segunda passada descarta, ou a forma tira
        var fora = new bool[ia.Length];
        for (int j = 300; j < 380; j++)
            for (int i = 250; i < 390; i++)
            {
                ia[j * 640 + i] = (float)(s / 2.0 + t);
                fora[j * 640 + i] = true;
            }
        Ps2FundoCalibracao robusta = Ps2FundoCena.Calibrar(ia, cam, null);
        Assert.True(robusta.Ok && robusta.Descartadas > 0, robusta.Motivo);
        Assert.Equal(1 / s, robusta.A, 3);
        Ps2FundoCalibracao comForma = Ps2FundoCena.Calibrar(ia, cam, fora);
        Assert.Equal(1 / s, comForma.A, 4);
        Assert.Equal(-t / s, comForma.B, 4);
        // o Z da IA no chão: o do chão, um pouco mais longe (a margem)
        uint[] z = Ps2FundoCena.ZDaIa(ia, comForma);
        Assert.NotNull(cam.NoPlano(320, 420, 0, out double wChao));
        Assert.InRange((double)z[420 * 640 + 320], Ps2FundoCena.ZDaDistancia(wChao * (1 + Ps2FundoCena.MargemIa)) - 2e4, Ps2FundoCena.ZDaDistancia(wChao * (1 + Ps2FundoCena.MargemIa)) + 2e4);
        Assert.True(z[420 * 640 + 320] < Ps2FundoCena.ZDaDistancia(wChao));
        // a IA ao contrário (o longe maior) não calibra
        Assert.False(Ps2FundoCena.Calibrar(IaSintetica(cam, -s, 5), cam, null).Ok);
    }

    [Fact]
    public void FundoCenaZFinalEOMaiorDasFontesLigadas()
    {
        var d = new Ps2FundoCenaDoc { Camera = [0, 1, 6], Alvo = [0, 1, 0] };
        d.Formas.Add(new Ps2FundoForma { Tipo = Ps2FundoForma.Retangulo, Pontos = [[-1, -1], [1, 1]], Altura = 2 });
        d.Mascaras.Add(new Ps2FundoMascara { Pontos = [[300, 200], [340, 200], [340, 240], [300, 240]], Distancia = 2 });
        var cam = Ps2FundoCamera.De(d);
        uint[] z = Ps2FundoCena.ZFinal(d, cam, null, null, out _);
        Assert.InRange((double)z[220 * 640 + 320], ZA(2) - 2, ZA(2) + 2); // a máscara a 2 m na frente da caixa (5 m)
        Assert.InRange((double)z[300 * 640 + 320], ZA(5) - 2, ZA(5) + 1);
        d.Fontes.Mascaras = false;
        Assert.InRange((double)Ps2FundoCena.ZFinal(d, cam, null, null, out _)[220 * 640 + 320], ZA(5) - 2, ZA(5) + 1);
        d.Fontes.Formas = false;
        Assert.All(Ps2FundoCena.ZFinal(d, cam, null, null, out _), v => Assert.Equal(0u, v));
    }

    [Fact]
    public void FundoCenaParedesCobremAsFormas()
    {
        var ret = new Ps2FundoForma { Tipo = Ps2FundoForma.Retangulo, Pontos = [[2, 3], [-1, 1]], Altura = 1.2 };
        var (mn, mx) = Assert.Single(Ps2FundoCena.Paredes(ret));
        Assert.Equal((new Vector3(-1, 0, 1), new Vector3(2, 1.2f, 3)), (mn, mx));
        var circ = new Ps2FundoForma { Tipo = Ps2FundoForma.Circulo, Pontos = [[1, 2]], Raio = 0.5, Altura = 1 };
        Assert.Equal((new Vector3(0.5f, 0, 1.5f), new Vector3(1.5f, 1, 2.5f)), Assert.Single(Ps2FundoCena.Paredes(circ)));
        // a faixa no eixo: uma caixa por trecho
        var reta = new Ps2FundoForma { Tipo = Ps2FundoForma.Faixa, Pontos = [[0, 0], [4, 0], [4, 3]], Largura = 1, Altura = 2 };
        List<(Vector3 Min, Vector3 Max)> p = Ps2FundoCena.Paredes(reta);
        Assert.Equal(2, p.Count);
        Assert.Equal((new Vector3(0, 0, -0.5f), new Vector3(4, 2, 0.5f)), p[0]);
        // a faixa na diagonal: em pedaços da largura, e os cantos do retângulo da faixa ficam dentro de alguma caixa
        var diag = new Ps2FundoForma { Tipo = Ps2FundoForma.Faixa, Pontos = [[0, 0], [5, 5]], Largura = 0.8, Altura = 1 };
        p = Ps2FundoCena.Paredes(diag);
        Assert.Equal((int)Math.Ceiling(Math.Sqrt(50) / 0.8), p.Count);
        var u = Vector2.Normalize(new Vector2(1, 1));
        var n = new Vector2(-u.Y, u.X) * 0.4f;
        for (double k = 0; k <= 1.0001; k += 0.05)
            foreach (Vector2 c in new[] { new Vector2(5, 5) * (float)k + n, new Vector2(5, 5) * (float)k - n })
                Assert.Contains(p, b => c.X >= b.Min.X - 1e-4 && c.X <= b.Max.X + 1e-4 && c.Y >= b.Min.Z - 1e-4 && c.Y <= b.Max.Z + 1e-4);
        // a área das caixas fica bem menor que a de uma caixa só em volta da faixa (5 x 5 = 25 m²)
        Assert.True(p.Sum(b => (b.Max.X - b.Min.X) * (b.Max.Z - b.Min.Z)) < 12);
        // a caixa fina demais ganha 2 cm (a engine recusa caixa sem volume)
        var fina = new Ps2FundoForma { Tipo = Ps2FundoForma.Retangulo, Pontos = [[0, 0], [3, 0]], Altura = 1 };
        var (fmn, fmx) = Assert.Single(Ps2FundoCena.Paredes(fina));
        Assert.True(fmx.Z - fmn.Z >= 0.0199f);
    }

    /// <summary>Uma sala de mentira pintada pela conta da engine: o chão em xadrez de 1 m, a parede do fundo e o caixote.</summary>
    private static ImagemRgba SalaPintada(Ps2FundoCenaDoc d)
    {
        var cam = Ps2FundoCamera.De(d);
        uint[] caixote = Ps2FundoCena.ZFormas(d, cam);
        var px = new RgbaColor[640 * 448];
        for (int j = 0; j < 448; j++)
            for (int i = 0; i < 640; i++)
            {
                int k = j * 640 + i;
                RgbaColor c;
                if (caixote[k] != 0)
                {
                    double w = Ps2FundoCena.DistanciaDoZ(caixote[k]);
                    double l = Math.Clamp(1.25 - w / 12, 0.4, 1);
                    bool tabua = ((int)(j / 9.0) & 1) == 0;
                    c = new RgbaColor((byte)((tabua ? 150 : 130) * l), (byte)((tabua ? 98 : 84) * l), (byte)(52 * l), 255);
                }
                else if (cam.NoChao(i, j) is { } p && p.Z > -4)
                {
                    double w = Vector3.Distance(p, cam.Pos);
                    double l = Math.Clamp(1.2 - w / 14, 0.25, 1);
                    bool claro = ((int)Math.Floor(p.X) + (int)Math.Floor(p.Z) & 1) == 0;
                    c = new RgbaColor((byte)((claro ? 120 : 70) * l), (byte)((claro ? 110 : 64) * l), (byte)((claro ? 96 : 58) * l), 255);
                }
                else if (cam.NoPlano(i, j, 3, out _) is { } teto && teto.Z > -4)
                    c = new RgbaColor(40, 40, 46, 255);
                else
                {
                    // a parede do fundo (z = -4): reboco com uma faixa escura embaixo
                    Vector3 a = cam.Desprojetar(i, j, 1), b = cam.Desprojetar(i, j, 2);
                    double tz = (-4 - a.Z) / (b.Z - a.Z);
                    double y = a.Y + (b.Y - a.Y) * tz;
                    c = y < 0.9 ? new RgbaColor(70, 82, 78, 255) : new RgbaColor(150, 150, 140, 255);
                }
                px[k] = c;
            }
        return new ImagemRgba(640, 448, px);
    }

    private static Ps2FundoCenaDoc DocDoExemplo() => new()
    {
        Nome = "SALA1",
        Sala = "deposito",
        Camera = [0, 1.6, 6],
        Alvo = [0, 0.8, 0],
        Formas = [new Ps2FundoForma { Tipo = Ps2FundoForma.Retangulo, Pontos = [[-0.8, 1.0], [0.8, 1.6]], Altura = 1.0 }],
    };

    private static bool EhBoneco(RgbaColor c) => c.R == Ps2FundoCena.CorBoneco.R && c.G == Ps2FundoCena.CorBoneco.G && c.B == Ps2FundoCena.CorBoneco.B;

    [Fact]
    public void FundoCenaPreviaEscondeOBonecoAtrasDaCaixa()
    {
        Ps2FundoCenaDoc d = DocDoExemplo();
        var cam = Ps2FundoCamera.De(d);
        var cinza = new RgbaColor[640 * 448];
        for (int k = 0; k < cinza.Length; k++) cinza[k] = new RgbaColor(90, 90, 90, 255);
        var fundo = new ImagemRgba(640, 448, cinza);
        var pes = new Vector3(0, 0, -1.5f);
        ushort[] z16 = Ps2Fundo.ZParaU16(Ps2FundoCena.ZFormas(d, cam));
        var nada = new Ps2FundoCamadas(false, false, false, false, false);
        ImagemRgba com = Ps2FundoCena.Compor(fundo, z16, d, pes, nada);
        ImagemRgba sem = Ps2FundoCena.Compor(fundo, new ushort[z16.Length], d, pes, nada);
        Ps2FundoPonto barriga = cam.Projetar(new Vector3(0, 0.5f, -1.25f)), cabeca = cam.Projetar(new Vector3(0, 1.55f, -1.3f));
        int kb = (int)Math.Round(barriga.Py) * 640 + (int)Math.Round(barriga.Px), kc = (int)Math.Round(cabeca.Py) * 640 + (int)Math.Round(cabeca.Px);
        Assert.True(EhBoneco(sem.Px[kb]) && EhBoneco(sem.Px[kc]), "sem a caixa o boneco aparece inteiro");
        Assert.False(EhBoneco(com.Px[kb]), "a barriga some atrás da caixa");
        Assert.True(EhBoneco(com.Px[kc]), "a cabeça passa por cima da caixa");
        int nSem = sem.Px.Count(EhBoneco), nCom = com.Px.Count(EhBoneco);
        Assert.True(nCom > 0 && nCom < nSem * 0.7, $"com a caixa {nCom} pixels, sem {nSem}");
        // na frente da caixa, o boneco aparece inteiro de novo
        ImagemRgba frente = Ps2FundoCena.Compor(fundo, z16, d, new Vector3(0, 0, 2.6f), nada);
        ImagemRgba frenteSem = Ps2FundoCena.Compor(fundo, new ushort[z16.Length], d, new Vector3(0, 0, 2.6f), nada);
        Assert.Equal(frenteSem.Px.Count(EhBoneco), frente.Px.Count(EhBoneco));
        // o Z em cinza: o céu preto, o perto mais claro que o longe
        ImagemRgba zc = Ps2FundoCena.ZEmCinza(z16);
        Assert.Equal(0, zc.Px[0].R);
        Assert.True(zc.Px[kb].R > 60);
        // as camadas desenham por cima (a grade muda pixels)
        ImagemRgba grade = Ps2FundoCena.Compor(fundo, z16, d, null, new Ps2FundoCamadas());
        Assert.True(grade.Px.Count(c => c.R != 90 || c.G != 90 || c.B != 90) > 2000);
    }

    [Fact]
    public void FundoCenaPreviaDeExemplo()
    {
        // a prévia para mostrar ao usuário: a sala pintada, a grade, a caixa de colisão e o boneco meio escondido atrás dela
        Ps2FundoCenaDoc d = DocDoExemplo();
        var cam = Ps2FundoCamera.De(d);
        ImagemRgba pintada = SalaPintada(d);
        ImagemRgba reduzida = Ps2Fundo.Reduzir256(pintada).Previa;
        ushort[] z16 = Ps2Fundo.ZParaU16(Ps2FundoCena.ZFinal(d, cam, null, null, out _));
        ImagemRgba prev = Ps2FundoCena.Compor(reduzida, z16, d, new Vector3(0.15f, 0, -1.4f), new Ps2FundoCamadas());
        Assert.Contains(prev.Px, EhBoneco);
        string saida = Environment.GetEnvironmentVariable("HE17_EXEMPLO") is { Length: > 0 } e ? e : _dir;
        prev.GravarPng(Path.Combine(saida, "previa_exemplo.png"));
        Ps2FundoCena.Compor(reduzida, z16, d, new Vector3(0.15f, 0, -1.4f), new Ps2FundoCamadas(MostrarZ: true)).GravarPng(Path.Combine(saida, "previa_exemplo_z.png"));
        pintada.GravarPng(Path.Combine(saida, "sala_pintada.png"));
        Assert.True(File.Exists(Path.Combine(saida, "previa_exemplo.png")));
    }

    [Fact]
    public async Task FundoCenaIaDeVerdadeNaSalaPintada()
    {
        // a IA de verdade (o Depth-Anything V2 Small do tools/ia) na sala pintada: a calibração pelo chão e o erro médio
        var ia = new Ps2FundoIa(Raiz.Repo(), new Ps1Engine.Core.Producao.IaExecutorProcesso());
        List<string> falta = ia.Falta();
        if (falta.Count > 0)
        {
            _saida.WriteLine("IA AUSENTE (o teste não prova a IA nesta máquina): " + string.Join("; ", falta));
            return;
        }
        Ps2FundoCenaDoc d = DocDoExemplo();
        var cam = Ps2FundoCamera.De(d);
        float[] prof = await ia.ProfundidadeAsync(SalaPintada(d), Path.Combine(_dir, "ia"));
        Assert.Equal(640 * 448, prof.Length);
        d.Fontes.Ia = true;
        // sem zona escrita: a automática (o chão visto a até 12 m, que passa um pouco da parede pintada em z = -4)
        Ps2FundoCena.ZFinal(d, cam, null, prof, out Ps2FundoCalibracao? auto);
        // a zona do chão de verdade da sala pintada (a parede do fundo em z = -4)
        d.Zona = [-6, 0, -4, 6, 3, 6];
        uint[] z = Ps2FundoCena.ZFinal(d, cam, null, prof, out Ps2FundoCalibracao? c);
        Assert.NotNull(c);
        string linha = "zona automática: " + Ps2FundoCena.Relatorio(auto!) + "\nzona do chão da sala: " + Ps2FundoCena.Relatorio(c!);
        _saida.WriteLine(linha);
        string saida = Environment.GetEnvironmentVariable("HE17_EXEMPLO") is { Length: > 0 } e ? e : _dir;
        File.WriteAllText(Path.Combine(saida, "ia_calibracao.txt"), linha + "\n");
        Ps2FundoCena.ZEmCinza(Ps2Fundo.ZParaU16(z)).GravarPng(Path.Combine(saida, "ia_z.png"));
        Assert.True(c!.Ok, c.Motivo);
    }

    [Fact]
    public void FundoCenaJsonIdaEVolta()
    {
        Ps2FundoCenaDoc d = DocDoExemplo();
        d.Imagem = "fundos/sala.png";
        d.TelaLarga = true;
        d.Formas.Add(new Ps2FundoForma { Tipo = Ps2FundoForma.Faixa, Pontos = [[0, 0], [2, 1.5], [3, 3]], Largura = 0.75, Altura = 0.9 });
        d.Mascaras.Add(new Ps2FundoMascara { Pontos = [[10.5, 20], [100, 20], [60, 90.25]], Distancia = 3.5 });
        d.Fontes = new Ps2FundoFontesZ { Formas = true, Mascaras = false, Ia = true, Render = false };
        d.Zona = [-3, 0, -2.5, 3, 3, 4];
        string a = Ps2FundoCena.Serializar(d);
        Ps2FundoCenaDoc e = Ps2FundoCena.Desserializar(a);
        Assert.Equal(a, Ps2FundoCena.Serializar(e));
        Assert.Contains("\"telaLarga\": true", a, StringComparison.Ordinal);
        Assert.Equal(("SALA1", "deposito", "fundos/sala.png", true), (e.Nome, e.Sala, e.Imagem, e.TelaLarga));
        Assert.Equal(new[] { 0, 1.6, 6 }, e.Camera);
        Assert.Equal(2, e.Formas.Count);
        Assert.Equal(new[] { 2, 1.5 }, e.Formas[1].Pontos[1]);
        Assert.Equal(0.75, e.Formas[1].Largura);
        Assert.Equal(3.5, Assert.Single(e.Mascaras).Distancia);
        Assert.Equal((true, false, true, false), (e.Fontes.Formas, e.Fontes.Mascaras, e.Fontes.Ia, e.Fontes.Render));
        Assert.Equal(new double[] { -3, 0, -2.5, 3, 3, 4 }, e.Zona);
        // sem zona, o json não grava o campo e a zona é a automática (o chão visto e a caixa)
        d.Zona = null;
        Assert.DoesNotContain("\"zona\"", Ps2FundoCena.Serializar(d), StringComparison.Ordinal);
        double[] z = Ps2FundoCena.Zona(d);
        Assert.True(z[0] <= -0.8 && z[3] >= 0.8 && z[2] <= 1.0 && z[5] >= 1.6 && z[1] == 0 && z[4] >= 3, string.Join(", ", z));
    }

    [Fact]
    public void FundoCenaLuaGeradoRodaNoLuaDoPc()
    {
        Ps2FundoCenaDoc a = DocDoExemplo();
        a.Formas.Add(new Ps2FundoForma { Tipo = Ps2FundoForma.Circulo, Pontos = [[2, -1]], Raio = 0.5, Altura = 1.5 });
        a.Zona = [-3, 0, -2.5, 3, 3, 4];
        var b = new Ps2FundoCenaDoc { Nome = "SALA2", Sala = "deposito", Camera = [3, 2, 0], Alvo = [0, 1, 0] };
        var c = new Ps2FundoCenaDoc { Nome = "COZ1", Sala = "cozinha \"nova\"", Camera = [0, 2, 4], Alvo = [0, 1, 0] };
        string lua = Ps2FundoCena.GerarLua([a, b, c]);
        Assert.Contains("ps2.fundo(\"FUNDOS/SALA1.FND\", -3, 0, -2.5, 3, 3, 4)", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.parede(-0.8, 0, 1, 0.8, 1, 1.6)", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.parede(1.5, 0, -1.5, 2.5, 1.5, -0.5)", lua, StringComparison.Ordinal);
        Assert.Contains("M.salas[\"cozinha \\\"nova\\\"\"] = function()", lua, StringComparison.Ordinal);
        Assert.EndsWith("return M\n", lua, StringComparison.Ordinal);
        string? exe = Ps2Oclusao.LuaPc(Raiz.Repo());
        Assert.True(exe != null, "o Lua do PC (tools/ps2/lua_pc) não está no repositório");
        // o módulo como o Studio junta (uma função que o require chama) e um ps2 de mentira que anota as chamadas
        string teste = "local chamadas = {}\nps2 = { fundo = function(...) chamadas[#chamadas + 1] = 'fundo ' .. table.concat({...}, ' ') end,\n"
            + "  parede = function(...) chamadas[#chamadas + 1] = 'parede ' .. table.concat({...}, ' ') end }\n"
            + "local fundos = (function(...)\n" + lua + "end)()\n"
            + "print(fundos.montar('deposito'), fundos.montar('porao'), fundos.montar('cozinha \"nova\"'))\n"
            + "for _, c in ipairs(chamadas) do print(c) end\n";
        string arq = Path.Combine(_dir, "teste_fundos.lua");
        File.WriteAllText(arq, teste, new UTF8Encoding(false));
        var psi = new ProcessStartInfo(exe!) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        psi.ArgumentList.Add(arq);
        using Process p = Process.Start(psi)!;
        string saida = p.StandardOutput.ReadToEnd().Replace("\r", "", StringComparison.Ordinal), erro = p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.True(p.ExitCode == 0, erro);
        string[] l = saida.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("true\tfalse\ttrue", l[0]);
        Assert.Equal(2 + 1, l.Count(x => x.StartsWith("fundo ", StringComparison.Ordinal)));
        Assert.Equal(2, l.Count(x => x.StartsWith("parede ", StringComparison.Ordinal)));
        Assert.Equal("fundo FUNDOS/SALA1.FND -3 0 -2.5 3 3 4", l[1]);
    }

    private string ProjetoComImagem(out Ps2FundoCenaDoc d)
    {
        string proj = Path.Combine(_dir, "Jogo");
        Directory.CreateDirectory(Path.Combine(proj, "fundos"));
        d = DocDoExemplo();
        SalaPintada(d).GravarPng(Path.Combine(proj, "fundos", "sala.png"));
        d.Imagem = "fundos/sala.png";
        d.Mascaras.Add(new Ps2FundoMascara { Pontos = [[20, 20], [60, 20], [60, 60]], Distancia = 9 });
        return proj;
    }

    [Fact]
    public async Task FundoCenaSalvarGravaOFndOJsonEOLua()
    {
        string proj = ProjetoComImagem(out Ps2FundoCenaDoc d);
        Ps2FundoCenaResultado r = await Ps2FundoCena.GerarAsync(proj, d, null, null);
        Assert.Equal(Path.Combine(proj, "disco", "FUNDOS", "SALA1.FND"), r.Fnd);
        Ps2FundoArquivo f = Ps2Fundo.Ler(r.Fnd);
        Assert.Equal((new Vector3(0, 1.6f, 6), new Vector3(0, 0.8f, 0), false), (f.Pos, f.Alvo, f.TelaLarga));
        ushort[] esperado = Ps2Fundo.ZParaU16(Ps2FundoCena.ZFinal(d, Ps2FundoCamera.De(d), null, null, out _));
        Assert.Equal(esperado, f.Z);
        Assert.True(File.Exists(r.Previa) && File.Exists(Path.Combine(proj, "fundos", "SALA1_256.png")));
        // nada além do .FND vai para o disco/ (ele vai inteiro para a ISO)
        Assert.Equal("SALA1.FND", Path.GetFileName(Assert.Single(Directory.GetFiles(Path.Combine(proj, "disco", "FUNDOS")))));
        Ps2FundoCenaDoc lido = Ps2FundoCena.Ler(r.Json);
        Assert.Equal(Ps2FundoCena.Serializar(d), Ps2FundoCena.Serializar(lido));
        string lua = File.ReadAllText(Path.Combine(proj, "scripts", "fundos_gerado.lua"));
        Assert.Contains("ps2.fundo(\"FUNDOS/SALA1.FND\"", lua, StringComparison.Ordinal);
        Assert.Equal(1, r.Paredes);
        // a IA ligada sem o repositório: o salvar recusa com a mensagem (não grava nada pela metade)
        d.Fontes.Ia = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => Ps2FundoCena.GerarAsync(proj, d, null, null));
    }

    [Fact]
    public void FundoCenaPs1cliRefazDoJson()
    {
        string proj = ProjetoComImagem(out Ps2FundoCenaDoc d);
        Ps2FundoCena.Gravar(Ps2FundoCena.CaminhoJson(proj, d.Nome), d);
        int saida = Ps1Engine.Cli.Program.Main(["ps2", "fundo", proj, "--de", "fundos/SALA1.fundo.json"]);
        Assert.Equal(0, saida);
        Assert.True(File.Exists(Path.Combine(proj, "disco", "FUNDOS", "SALA1.FND")));
        Assert.Contains("SALA1", File.ReadAllText(Path.Combine(proj, "scripts", "fundos_gerado.lua")), StringComparison.Ordinal);
        Assert.Equal(1, Ps1Engine.Cli.Program.Main(["ps2", "fundo", proj, "--de", "fundos/NAOEXISTE.fundo.json"]));
    }

    [AvaloniaFact]
    public void FundoCenaTelaDoStudioDesenhaEFotografa()
    {
        var f = new Ps2Ferramentas(Raiz.Repo());
        string p = Ps2Projeto.Criar(f, _dir, "JogoFundo");
        Ps2FundoCenaDoc d = DocDoExemplo();
        string png = Path.Combine(p, "fundos", "sala.png");
        SalaPintada(d).GravarPng(png);
        var w = new Ps2Window(p, f) { Width = 1400, Height = 860 };
        w.Show();
        var painel = w.GetLogicalDescendants().OfType<Ps2CenaPanel>().First();
        var vm = Assert.IsType<Ps2FundoViewModel>(painel.FindControl<Ps2FundoPanel>("FundoPanel")!.DataContext);
        w.FindControl<TabItem>("AbaMundo")!.IsSelected = true;
        w.GetLogicalDescendants().OfType<TabItem>().First(t => Equals(t.Header, "🏠 Cena")).IsSelected = true;
        painel.FindControl<TabItem>("AbaFundo")!.IsSelected = true;
        vm.Sala = "deposito";
        vm.Nome = "SALA1";
        (vm.CamX, vm.CamY, vm.CamZ, vm.AlvoX, vm.AlvoY, vm.AlvoZ) = (0, 1.6, 6, 0, 0.8, 0);
        vm.AbrirImagem(png, esperar: true);
        // o retângulo arrastado na tela (os cantos pela conta da engine) vira a caixa no chão
        var cam = Ps2FundoCamera.De(vm.Doc);
        Ps2FundoPonto a = cam.Projetar(new Vector3(-0.8f, 0, 1.0f)), b = cam.Projetar(new Vector3(0.8f, 0, 1.6f));
        vm.Ferramenta = Ps2FundoViewModel.FerrRetangulo;
        vm.AlturaForma = 1.0;
        vm.Apertar(a.Px, a.Py, false, false);
        vm.Mover(b.Px, b.Py, false);
        vm.Soltar(b.Px, b.Py);
        Ps2FundoForma forma = Assert.Single(vm.Doc.Formas);
        Assert.Equal(-0.8, forma.Pontos.Min(q => q[0]), 2);
        Assert.Equal(1.6, forma.Pontos.Max(q => q[1]), 2);
        // o boneco atrás da caixa
        vm.Ferramenta = Ps2FundoViewModel.FerrBoneco;
        Ps2FundoPonto pe = cam.Projetar(new Vector3(0.15f, 0, -1.4f));
        vm.Apertar(pe.Px, pe.Py, false, false);
        vm.Soltar(pe.Px, pe.Py);
        Assert.NotNull(vm.Boneco);
        Assert.Contains(vm.Previa!.Px, EhBoneco);
        Assert.Single(vm.Formas);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        string fotos = Environment.GetEnvironmentVariable("HE17_EXEMPLO") is { Length: > 0 } e ? e : Environment.GetEnvironmentVariable("VP_SHOTS") ?? _dir;
        w.CaptureRenderedFrame()?.Save(Path.Combine(fotos, "studio_fundo_pre_renderizado.png"));
        vm.GravarPrevia(Path.Combine(fotos, "studio_fundo_previa.png"));
        w.Close();
    }
}
