using System.Numerics;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Textures;
using Xunit;

namespace Ps1Engine.Tests;

// B4 (26/10): as faixas de acabamento
public class FaixasDeAcabamentoTests
{
    [Fact]
    public void OrodapeRepeteNoComprimentoEEsticaNaAltura()
    {
        // um rodapé de 4 m x 15 cm (a parede ao longo de X), a faixa das linhas 16..32, repetindo a cada 1 m
        Vector3[] face = [new(0, 0, 0), new(0, -0.15f, 0), new(4, -0.15f, 0), new(4, 0, 0)];
        var p = TextureMapping.MapPolygon(face, 1f, 128, 64, (16, 32));
        Assert.Equal(8, p.Count); // 4 repetições x 2 triângulos (sem corte na altura)
        foreach (var t in p)
            foreach (Vector2 uv in (Vector2[])[t.Uv0, t.Uv1, t.Uv2])
            {
                Assert.InRange(uv.Y, 16f, 31f);
                Assert.InRange(uv.X, 0f, 127f);
            }
        // a altura inteira: o topo e a base da faixa aparecem
        var vs = p.SelectMany(t => new[] { t.Uv0.Y, t.Uv1.Y, t.Uv2.Y }).ToList();
        Assert.Equal(16f, vs.Min(), 0.01f);
        Assert.Equal(31f, vs.Max(), 0.05f);
    }

    [Fact]
    public void OMontanteDoBatenteCorreNaVertical()
    {
        // o montante em pé: 10 cm de largura x 2,2 m de altura; a faixa corre na altura (repete a cada 1 m) e estica
        // na largura: 3 repetições, e cada uma usa o comprimento inteiro da textura
        Vector3[] face = [new(0, 0, 0), new(0, -2.2f, 0), new(0.1f, -2.2f, 0), new(0.1f, 0, 0)];
        var p = TextureMapping.MapPolygon(face, 1f, 128, 64, (32, 48));
        Assert.Equal(6, p.Count);
        var us = p.SelectMany(t => new[] { t.Uv0.X, t.Uv1.X, t.Uv2.X }).ToList();
        var vs = p.SelectMany(t => new[] { t.Uv0.Y, t.Uv1.Y, t.Uv2.Y }).ToList();
        Assert.Equal(127f, us.Max(), 0.05f);
        Assert.Equal(32f, vs.Min(), 0.01f);
        Assert.Equal(47f, vs.Max(), 0.05f);
    }

    // B6: o relevo pintado não muda o plano liso e, num bloco claro, clareia a borda de cima à esquerda (de frente
    // para a luz) e escurece a de baixo à direita
    [Fact]
    public void ORelevoPintadoClareiaOLadoDaLuzEEscureceOOutro()
    {
        const int n = 32;
        var liso = Enumerable.Range(0, n * n).Select(_ => new RgbaColor(120, 120, 120)).ToArray();
        Assert.Equal(liso.Select(c => c.R), RelevoPintado.Aplicar(liso, n, n, 0.5f).Select(c => c.R));
        var bloco = Enumerable.Range(0, n * n).Select(i => i % n is >= 8 and < 24 && i / n is >= 8 and < 24
            ? new RgbaColor(180, 180, 180) : new RgbaColor(60, 60, 60)).ToArray();
        var r = RelevoPintado.Aplicar(bloco, n, n, 0.5f);
        int cima = r[8 * n + 16].R, baixo = r[23 * n + 16].R; // a borda de cima e a de baixo do bloco
        Assert.True(cima > 180 && baixo < 180, $"cima {cima}, baixo {baixo}");
        Assert.Equal(bloco[16 * n + 16].R, r[16 * n + 16].R); // o meio (plano) fica
    }

    [Fact]
    public void AFolhaEMontadaDasImagensComAsFaixasNoJson()
    {
        string proj = Path.Combine(Path.GetTempPath(), "faixas_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(proj);
        try
        {
            static RgbaColor[] Cor(int w, int h, byte r) => Enumerable.Range(0, w * h).Select(_ => new RgbaColor(r, 40, 40)).ToArray();
            var f = FaixasDeAcabamento.Montar(proj, "acab", 64, [("rodape", Cor(40, 10, 200), 40, 10, 16), ("batente", Cor(30, 30, 90), 30, 30, 32)]);
            Assert.Equal([new Faixa("rodape", 0, 16), new Faixa("batente", 16, 48)], f);
            Assert.Equal(f, FaixasDeAcabamento.Ler(proj)["acab"]);
            var (w, h, _, argb) = TextureLibrary.Decode(File.ReadAllBytes(TextureLibrary.PathFor(proj, "acab")));
            Assert.Equal((64, 48), (w, h));
            Assert.True(((argb[5 * 64 + 5] >> 16) & 255) > 180);  // a tira de cima: vermelha
            Assert.True(((argb[30 * 64 + 5] >> 16) & 255) < 110); // a de baixo: escura
            Assert.Equal([(0, 16), (16, 48)], FaixasDeAcabamento.DaTextura(proj, "acab"));
        }
        finally
        {
            Directory.Delete(proj, true);
        }
    }
}
