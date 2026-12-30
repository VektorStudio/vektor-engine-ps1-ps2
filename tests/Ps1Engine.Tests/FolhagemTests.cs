using System.Numerics;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O gerador de folhagem (item 8 das ferramentas estilo Blender): o volume cheio de tufos de cartões cruzados, a mesma
/// semente dando a mesma folhagem, a esfera dentro do círculo, as contas de triângulos, a UV inteira em pé, o tufo do
/// PS2 e os tufos que viram sprites no PS1.
/// </summary>
public sealed class FolhagemTests
{
    [Fact]
    public void ACaixaEnchoOVolumeComOsTriangulosDaConta()
    {
        var o = new FolhagemOpcoes(Largura: 4, Profundidade: 2, Tufos: 30, Altura: 0.8f, LarguraCartao: 0.5f, Planos: 2, DoisLados: true, Variacao: 0.3f, Semente: 7);
        SceneMesh m = Folhagem.Gerar(o);
        Assert.Equal(30 * 2 * 2 * 2, m.Triangles.Count);
        Assert.Equal(Folhagem.Triangulos(o), m.Triangles.Count);
        Assert.Equal(30 * 2 * 4, m.Positions.Count);
        // os pés dentro da caixa, as folhas do chão (0) para cima (−Y), até 30% acima da altura
        foreach (TufoFolhagem t in Folhagem.Pontos(o))
        {
            Assert.InRange(t.Pe.X, -2f, 2f);
            Assert.InRange(t.Pe.Z, -1f, 1f);
            Assert.Equal(0f, t.Pe.Y);
            Assert.InRange(t.Altura, 0.8f * 0.7f - 1e-4f, 0.8f * 1.3f + 1e-4f);
        }
        Assert.All(m.Positions, p => Assert.InRange(p.Y, -0.8f * 1.3f - 1e-4f, 0f));
        // a UV inteira e em pé: o canto de baixo em V = 1, o de cima em V = 0
        Assert.All(m.Triangles, t => Assert.NotNull(t.Uv));
        TriangleUv uv = m.Triangles[0].Uv!.Value;
        Assert.Equal(new Vector2(0, 1), uv.A);
        Assert.Equal(new Vector2(1, 0), uv.C);
        Assert.Equal(0f, m.Positions[m.Triangles[0].I0].Y);
        Assert.True(m.Positions[m.Triangles[0].I2].Y < 0);
        // um lado só: a metade dos triângulos; 3 planos: estrela
        Assert.Equal(30 * 2 * 2, Folhagem.Gerar(o with { DoisLados = false }).Triangles.Count);
        Assert.Equal(30 * 3 * 2 * 2, Folhagem.Gerar(o with { Planos = 3 }).Triangles.Count);
        // o limite
        Assert.Equal(Folhagem.MaxTufos, Folhagem.Pontos(o with { Tufos = 5000 }).Count);
    }

    [Fact]
    public void AMesmaSementeDaAMesmaFolhagemEAEsferaFicaNoCirculo()
    {
        var o = new FolhagemOpcoes(Tufos: 40, Semente: 3);
        Assert.Equal(Folhagem.Pontos(o), Folhagem.Pontos(o));
        Assert.NotEqual(Folhagem.Pontos(o), Folhagem.Pontos(o with { Semente = 4 }));

        var e = new FolhagemOpcoes(Volume: VolumeFolhagem.Esfera, Largura: 3, Profundidade: 3, Tufos: 60, Altura: 1, Variacao: 0, Semente: 5);
        List<TufoFolhagem> ts = Folhagem.Pontos(e);
        Assert.All(ts, t => Assert.True(t.Pe.X * t.Pe.X + t.Pe.Z * t.Pe.Z <= 1.5f * 1.5f + 1e-4f));
        // sem variação, a altura só cai com a distância do meio (de 1 no meio a 0,5 na borda)
        foreach (TufoFolhagem t in ts)
        {
            float d = MathF.Sqrt(t.Pe.X * t.Pe.X + t.Pe.Z * t.Pe.Z) / 1.5f;
            Assert.Equal(0.5f + 0.5f * (1 - d), t.Altura, 4);
        }
        // espalhados: o gerador tenta 12 vezes manter metade do cartão. Ao acaso, dos 1.770 pares uns 49 ficariam a menos
        // de 0,25 m (1.770 × π·0,25² / π·1,5²); com o espaçamento ficam poucos (7 nesta semente)
        int perto = 0;
        for (int i = 0; i < ts.Count; i++)
            for (int j = i + 1; j < ts.Count; j++)
                if (Vector2.Distance(new(ts[i].Pe.X, ts[i].Pe.Z), new(ts[j].Pe.X, ts[j].Pe.Z)) < e.LarguraCartao * 0.5f) perto++;
        Assert.True(perto <= 12, $"{perto} pares perto demais");
    }

    [Fact]
    public void OTufoDoPs2EOsViradosDoPs1()
    {
        var o = new FolhagemOpcoes(Tufos: 20, Altura: 0.6f, LarguraCartao: 0.4f, Planos: 2, DoisLados: true, Semente: 2);
        SceneMesh t = Folhagem.Tufo(o);
        Assert.Equal(Folhagem.TriangulosPorTufo(o), t.Triangles.Count);
        var (min, max) = t.Bounds();
        Assert.Equal(-0.6f, min.Y, 4);
        Assert.Equal(0f, max.Y, 4);
        Assert.Equal(0.4f, max.X - min.X, 3); // o primeiro cartão em X, sem giro
        // a escala de cada tufo é a altura dele sobre a do tufo
        TufoFolhagem p = Folhagem.Pontos(o)[0];
        Assert.Equal(p.Altura / 0.6f, Folhagem.Escala(p, o), 5);

        List<TufoFolhagem> v = Folhagem.Virados(o, 4);
        Assert.Equal(4, v.Count);
        Assert.Equal(4, v.Distinct().Count());
        Assert.All(v, x => Assert.Contains(x, Folhagem.Pontos(o)));
        Assert.Empty(Folhagem.Virados(o, 0));
        Assert.Equal(20, Folhagem.Virados(o, 99).Count);
    }
}
