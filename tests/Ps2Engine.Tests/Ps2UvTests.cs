using System.Numerics;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>O UV e a textura pintada dos modelos da IA (item 49g): as ilhas sem sobrepor, as cores do modelo na textura, o PS2 pelo UV e o voltar.</summary>
[Collection("Ps2")]
public sealed class Ps2UvTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2uv_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2UvTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static readonly (byte R, byte G, byte B)[] Cores = [(220, 30, 30), (30, 220, 30), (30, 30, 220), (220, 220, 30), (220, 30, 220), (30, 220, 220)];

    /// <summary>O cubo pronto com uma cor por face (as 6 direções).</summary>
    private static SceneMesh CuboColorido()
    {
        SceneMesh c = Primitives.Cube(2f);
        var r = new SceneMesh { Name = "cubo" };
        r.Positions.AddRange(c.Positions);
        foreach (MeshTriangle t in c.Triangles)
        {
            Vector3 n = Vector3.Cross(c.Positions[t.I1] - c.Positions[t.I0], c.Positions[t.I2] - c.Positions[t.I0]);
            Vector3 a = Vector3.Abs(n);
            int d = a.X >= a.Y && a.X >= a.Z ? (n.X >= 0 ? 0 : 1) : a.Y >= a.Z ? (n.Y >= 0 ? 2 : 3) : (n.Z >= 0 ? 4 : 5);
            r.Triangles.Add(new MeshTriangle(t.I0, t.I1, t.I2, Cores[d].R, Cores[d].G, Cores[d].B));
        }
        return r;
    }

    [Fact]
    public void CubeOpensIntoSixIslandsWithoutOverlapAndKeepsEachFaceColor()
    {
        AtlasResultado r = AtlasUv.Fazer(CuboColorido(), null, null, 64, 0f);
        Assert.Equal(6, r.Ilhas);
        Assert.Equal(12, r.Malha.Triangles.Count);
        Assert.All(r.Malha.Triangles, t =>
        {
            Assert.NotNull(t.Uv);
            Assert.Equal((255, 255, 255), (t.R, t.G, t.B)); // a cor vem da textura
            foreach (Vector2 u in new[] { t.Uv!.Value.A, t.Uv.Value.B, t.Uv.Value.C }) Assert.True(u.X is >= 0 and <= 1 && u.Y is >= 0 and <= 1, $"UV {u}");
        });
        // as ilhas (as caixas do UV de cada face) não se cobrem
        var caixas = r.Malha.Triangles.Select((t, i) => (i / 2, t.Uv!.Value)).GroupBy(x => x.Item1)
            .Select(g => (Min: g.Select(x => Vector2.Min(x.Value.A, Vector2.Min(x.Value.B, x.Value.C))).Aggregate(Vector2.Min),
                          Max: g.Select(x => Vector2.Max(x.Value.A, Vector2.Max(x.Value.B, x.Value.C))).Aggregate(Vector2.Max))).ToList();
        for (int a = 0; a < caixas.Count; a++)
            for (int b = a + 1; b < caixas.Count; b++)
                Assert.False(caixas[a].Min.X < caixas[b].Max.X - 1e-4f && caixas[b].Min.X < caixas[a].Max.X - 1e-4f &&
                             caixas[a].Min.Y < caixas[b].Max.Y - 1e-4f && caixas[b].Min.Y < caixas[a].Max.Y - 1e-4f, $"as ilhas {a} e {b} se cobrem");
        // a cor no meio de cada triângulo, lida da textura, é a da face dele
        using SKBitmap tex = SKBitmap.Decode(r.Png);
        SceneMesh origem = CuboColorido();
        for (int i = 0; i < 12; i++)
        {
            TriangleUv u = r.Malha.Triangles[i].Uv!.Value;
            Vector2 c = (u.A + u.B + u.C) / 3 * 64;
            SKColor px = tex.GetPixel((int)c.X, (int)c.Y);
            MeshTriangle o = origem.Triangles[i];
            Assert.Equal((o.R, o.G, o.B), (px.Red, px.Green, px.Blue));
        }
        Assert.True(r.Aproveitamento > 0.2f);
    }

    [Fact]
    public void PaintedObjectGoesToThePs2WithItsUvAndCanGoBack()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoUv");
        string d = Path.Combine(IaOrquestrador.PastaIa(p), "caixa");
        Directory.CreateDirectory(d);
        // um cubo em OBJ com as cores por vértice (o de cima vermelho, o de baixo azul) e uma textura de material cinza
        File.WriteAllText(Path.Combine(d, "malha.obj"),
            "v -0.5 0 -0.5 1 0 0\nv 0.5 0 -0.5 1 0 0\nv 0.5 0 0.5 1 0 0\nv -0.5 0 0.5 1 0 0\nv -0.5 1 -0.5 0 0 1\nv 0.5 1 -0.5 0 0 1\nv 0.5 1 0.5 0 0 1\nv -0.5 1 0.5 0 0 1\n" +
            "f 1 2 3\nf 1 3 4\nf 5 7 6\nf 5 8 7\nf 1 5 6\nf 1 6 2\nf 2 6 7\nf 2 7 3\nf 3 7 8\nf 3 8 4\nf 4 8 5\nf 4 5 1\n");
        using (var bmp = new SKBitmap(16, 16))
        {
            bmp.Erase(new SKColor(128, 128, 128));
            using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(d, "textura.png"), png.ToArray());
        }
        new IaObjeto { Pasta = "caixa", Nome = "caixa", Malha = "malha.obj", Textura = "textura.png", Faces = 12 }.Save(d);
        AtlasResultado r = Ps2Modelagem.UvEPintar(p, "caixa", 0f, 64);
        Assert.Equal(6, r.Ilhas);
        Assert.True(File.Exists(Path.Combine(d, Ps2Modelagem.TexturaAntes)));
        IaObjeto o = IaObjeto.Load(d);
        Assert.Equal((Ps2Importar.ArquivoModelo, "malha.obj"), (o.Malha, o.MalhaOriginal));
        // o PS2 leva o UV de cada triângulo (não a projeção em caixa) com a cor branca (a textura manda)
        Ps2Projeto.Ps2Malha m = Ps2Projeto.MalhaDoObjeto(d, o, comTextura: true)!;
        Assert.NotNull(m.St);
        Assert.All(m.Cor, c => Assert.Equal(Vector3.One, c));
        TriangleUv u0 = r.Malha.Triangles[0].Uv!.Value;
        Assert.Equal(u0.A, m.St![0]);
        // a textura tem o vermelho e o azul das cores por vértice (sem o material: detalhe 0)
        using SKBitmap tex = SKBitmap.Decode(File.ReadAllBytes(Path.Combine(d, "textura.png")));
        var px = Enumerable.Range(0, 64 * 64).Select(i => tex.GetPixel(i % 64, i / 64)).ToList();
        Assert.Contains(px, c => c.Red > 200 && c.Blue < 40);
        Assert.Contains(px, c => c.Blue > 200 && c.Red < 40);
        // voltar: a textura e a malha de antes
        Assert.True(Ps2Modelagem.VoltarDoUv(p, "caixa"));
        o = IaObjeto.Load(d);
        Assert.Equal(("malha.obj", ""), (o.Malha, o.MalhaOriginal));
        Assert.False(File.Exists(Path.Combine(d, Ps2Modelagem.TexturaAntes)));
        Assert.False(Ps2Modelagem.VoltarDoUv(p, "caixa"));
    }
}
