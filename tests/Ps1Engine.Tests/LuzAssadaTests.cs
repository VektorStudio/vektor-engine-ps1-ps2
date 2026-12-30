using System.Numerics;
using Ps1Engine.Core.Luz;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

// A1 (26/10): a luz assada (sombra, rebatimento, luz ligável, o bloco do TMD)
public class LuzAssadaTests
{
    private static readonly LuzAssadaParametros Rapido = new(Raios: 64, Rebatimentos: 2);

    // um quadrado no plano (dois triângulos), com a normal e a cor dadas; Y para baixo (o chão aponta para -Y)
    private static IEnumerable<LuzAssada.Face> Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Vector3 cor)
    {
        yield return new LuzAssada.Face(a, b, c, n, cor);
        yield return new LuzAssada.Face(a, c, d, n, cor);
    }

    private static List<LuzAssada.Face> Chao(float meio, Vector3 cor, int div = 4)
    {
        var r = new List<LuzAssada.Face>();
        float passo = 2 * meio / div;
        for (int i = 0; i < div; i++)
            for (int j = 0; j < div; j++)
            {
                float x0 = -meio + i * passo, z0 = -meio + j * passo;
                r.AddRange(Quad(new(x0, 0, z0), new(x0 + passo, 0, z0), new(x0 + passo, 0, z0 + passo), new(x0, 0, z0 + passo), -Vector3.UnitY, cor));
            }
        return r;
    }

    private static Vector3 LuzNoCanto(List<LuzAssada.Face> faces, LuzAssada.Resultado r, Vector3 p)
    {
        for (int t = 0; t < faces.Count; t++)
        {
            Vector3[] vs = [faces[t].A, faces[t].B, faces[t].C];
            for (int j = 0; j < 3; j++)
                if (Vector3.Distance(vs[j], p) < 1e-4f) return r.Cantos[t * 3 + j];
        }
        throw new InvalidOperationException($"sem canto em {p}");
    }

    private static WorldLightDef SoLampada(bool ligavel = false) => new()
    {
        Ambient = [0, 0, 0], Color = [0, 0, 0],
        Points = [new PointLightDef { Position = [0, -2, 0], Radius = 6, Color = [100, 100, 100], Ligavel = ligavel }]
    };

    [Fact]
    public void ALampadaFazSombraAtrasDoObstaculo()
    {
        var faces = Chao(2, new Vector3(0.5f));
        // uma tábua a 1 m do chão, acima do canto (+1, +1): tapa a lâmpada (em 0, -2, 0) para esse canto
        faces.AddRange(Quad(new(0.3f, -1, 0.3f), new(0.9f, -1, 0.3f), new(0.9f, -1, 0.9f), new(0.3f, -1, 0.9f), Vector3.UnitY, new Vector3(0.5f)));
        var r = LuzAssada.Assar(faces, SoLampada(), [true], Rapido with { Rebatimentos = 0 });
        Vector3 sombra = LuzNoCanto(faces, r, new(1, 0, 1)), luz = LuzNoCanto(faces, r, new(-1, 0, -1));
        Assert.True(sombra.X < 0.01f, $"o canto atrás da tábua recebeu {sombra.X:0.000}");
        Assert.True(luz.X > 0.3f, $"o canto livre recebeu só {luz.X:0.000}");
    }

    [Fact]
    public void ALuzLigavelFicaForaDaLuzAssada()
    {
        var faces = Chao(2, new Vector3(0.5f));
        var r = LuzAssada.Assar(faces, SoLampada(ligavel: true), [false], Rapido);
        Assert.All(r.Cantos, c => Assert.Equal(Vector3.Zero, c));
    }

    [Fact]
    public void AParedeVermelhaTingeOChaoPeloRebatimento()
    {
        // o chão branco e uma parede vermelha em x = 2, virada para o chão; o sol de cima, sem sombra
        var faces = Chao(2, Vector3.One);
        faces.AddRange(Quad(new(2, 0, -2), new(2, -3, -2), new(2, -3, 2), new(2, 0, 2), -Vector3.UnitX, new Vector3(1, 0, 0)));
        var luz = new WorldLightDef { Ambient = [0, 0, 0], Color = [100, 100, 100], Direction = [-0.5f, -1, 0] };
        var sem = LuzAssada.Assar(faces, luz, [], Rapido with { Rebatimentos = 0 });
        var com = LuzAssada.Assar(faces, luz, [], Rapido);
        Vector3 perto0 = LuzNoCanto(faces, sem, new(1, 0, 0)), perto = LuzNoCanto(faces, com, new(1, 0, 0));
        Assert.True(MathF.Abs(perto0.X - perto0.Y) < 1e-4f, "sem rebatimento o chão fica cinza");
        Assert.True(perto.X - perto.Y > 0.02f, $"com rebatimento o chão perto da parede fica avermelhado ({perto})");
        Assert.True(perto.X > perto0.X, "o rebatimento soma luz");
    }

    [Fact]
    public void ACaixaFechadaNaoGanhaLuzDoNada()
    {
        // uma caixa de 2 m fechada, cor 0,8, só o ambiente: com rebatimento a luz cresce, mas fica finita (cor < 1)
        var faces = new List<LuzAssada.Face>();
        Vector3 c = new(0.8f);
        Vector3 a = new(-1, -1, -1), b = new(1, 1, 1);
        faces.AddRange(Quad(new(a.X, b.Y, a.Z), new(b.X, b.Y, a.Z), new(b.X, b.Y, b.Z), new(a.X, b.Y, b.Z), -Vector3.UnitY, c)); // chão
        faces.AddRange(Quad(new(a.X, a.Y, a.Z), new(a.X, a.Y, b.Z), new(b.X, a.Y, b.Z), new(b.X, a.Y, a.Z), Vector3.UnitY, c));  // teto
        faces.AddRange(Quad(new(a.X, a.Y, a.Z), new(a.X, b.Y, a.Z), new(a.X, b.Y, b.Z), new(a.X, a.Y, b.Z), Vector3.UnitX, c));  // paredes
        faces.AddRange(Quad(new(b.X, a.Y, a.Z), new(b.X, a.Y, b.Z), new(b.X, b.Y, b.Z), new(b.X, b.Y, a.Z), -Vector3.UnitX, c));
        faces.AddRange(Quad(new(a.X, a.Y, a.Z), new(b.X, a.Y, a.Z), new(b.X, b.Y, a.Z), new(a.X, b.Y, a.Z), Vector3.UnitZ, c));
        faces.AddRange(Quad(new(a.X, a.Y, b.Z), new(a.X, b.Y, b.Z), new(b.X, b.Y, b.Z), new(b.X, a.Y, b.Z), -Vector3.UnitZ, c));
        var luz = new WorldLightDef { Ambient = [50, 50, 50], Color = [0, 0, 0] };
        var r = LuzAssada.Assar(faces, luz, [], Rapido with { Rebatimentos = 4, ForcaOclusao = 0f });
        // sem a sombra de contato: 0,5 · (1 + 0,8 + 0,8² + 0,8³ + 0,8⁴) ≈ 1,68; o limite (infinitas passadas) é 0,5 / 0,2 = 2,5
        Assert.All(r.Cantos, x => Assert.InRange(x.X, 0.3f, 2.5f));
        Assert.True(r.Media > 0.5f, $"o rebatimento não somou ({r.Media:0.00})");
    }

    // A3: o chão de 2 triângulos grandes com a sombra da tábua: a subdivisão corta perto da sombra, a área fica igual,
    // o teto de triângulos é respeitado e a luz assada passa a ter cantos no escuro (antes a sombra não aparecia)
    [Fact]
    public void ASubdivisaoCortaOndeASombraPassa()
    {
        var md = new Ps1Engine.Core.Assets.Model.MeshData();
        md.Positions.AddRange([new(-2, 0, -2), new(2, 0, -2), new(2, 0, 2), new(-2, 0, 2)]);
        md.Triangles.Add(new(0, 1, 2, 0, -Vector3.UnitY));
        md.Triangles.Add(new(0, 2, 3, 0, -Vector3.UnitY));
        md.FaceColors.AddRange([Vector4.One, Vector4.One]);
        md.FaceTextures.AddRange([null, null]);
        md.FaceBlend.AddRange([0, 0]);
        var tabua = Quad(new(0.3f, -1, 0.3f), new(0.9f, -1, 0.3f), new(0.9f, -1, 0.9f), new(0.3f, -1, 0.9f), Vector3.UnitY, new Vector3(0.5f)).ToList();
        var chaoFaces = new List<LuzAssada.Face>
        {
            new(new(-2, 0, -2), new(2, 0, -2), new(2, 0, 2), -Vector3.UnitY, new Vector3(0.5f)),
            new(new(-2, 0, -2), new(2, 0, 2), new(-2, 0, 2), -Vector3.UnitY, new Vector3(0.5f)),
        };
        var or = new LuzAssada.Oraculo([.. chaoFaces, .. tabua], SoLampada(), [true], Rapido);
        int orcamento = 40;
        var r = LuzAssada.Subdividir(md, or.Direta, 0.06f, 0.25f, 3, ref orcamento);
        Assert.True(r.Triangles.Count > 2, "não cortou nada");
        Assert.True(r.Triangles.Count <= 2 + 40 + 4, $"passou do teto: {r.Triangles.Count}");
        float area = 0;
        foreach (var f in r.Triangles) area += Vector3.Cross(r.Positions[f.I1] - r.Positions[f.I0], r.Positions[f.I2] - r.Positions[f.I0]).Length() / 2;
        Assert.InRange(area, 16f - 1e-3f, 16f + 1e-3f);
        // a sombra aparece: algum canto do chão subdividido fica bem mais escuro que o canto aberto mais perto da lâmpada
        var faces = new List<LuzAssada.Face>(tabua);
        foreach (var f in r.Triangles) faces.Add(new(r.Positions[f.I0], r.Positions[f.I1], r.Positions[f.I2], -Vector3.UnitY, new Vector3(0.5f)));
        var luz = LuzAssada.Assar(faces, SoLampada(), [true], Rapido with { Rebatimentos = 0 });
        float min = float.MaxValue, max = 0;
        for (int i = tabua.Count * 3; i < luz.Cantos.Length; i++)
        {
            min = MathF.Min(min, luz.Cantos[i].X);
            max = MathF.Max(max, luz.Cantos[i].X);
        }
        Assert.True(max - min > 0.3f, $"a sombra não apareceu nos cantos: {min:0.00} a {max:0.00}");
    }

    // A4: a sonda no meio de uma sala fechada recebe o ambiente (não fica preta) e o rebatimento; perto da parede
    // vermelha, fica avermelhada; o sol que o teto tapa não chega (as paredes divididas em 0,5 m, como no jogo)
    private static IEnumerable<LuzAssada.Face> Grade(Vector3 o, Vector3 eu, Vector3 ev, Vector3 n, Vector3 cor, int div = 8)
    {
        for (int i = 0; i < div; i++)
            for (int j = 0; j < div; j++)
            {
                Vector3 p = o + eu * (i / (float)div) + ev * (j / (float)div), du = eu / div, dv = ev / div;
                foreach (var f in Quad(p, p + du, p + du + dv, p + dv, n, cor)) yield return f;
            }
    }

    [Fact]
    public void ASondaPegaOAmbienteORebatimentoEACorDaParede()
    {
        var faces = new List<LuzAssada.Face>();
        Vector3 c = new(0.8f), vermelho = new(0.9f, 0.1f, 0.1f);
        faces.AddRange(Grade(new(-2, 0, -2), new(4, 0, 0), new(0, 0, 4), -Vector3.UnitY, c));   // chão (y = 0)
        faces.AddRange(Grade(new(-2, -2, -2), new(4, 0, 0), new(0, 0, 4), Vector3.UnitY, c));   // teto (y = -2)
        faces.AddRange(Grade(new(-2, -2, -2), new(0, 2, 0), new(0, 0, 4), Vector3.UnitX, vermelho)); // a parede vermelha (x = -2)
        faces.AddRange(Grade(new(2, -2, -2), new(0, 2, 0), new(0, 0, 4), -Vector3.UnitX, c));
        faces.AddRange(Grade(new(-2, -2, -2), new(4, 0, 0), new(0, 2, 0), Vector3.UnitZ, c));
        faces.AddRange(Grade(new(-2, -2, 2), new(4, 0, 0), new(0, 2, 0), -Vector3.UnitZ, c));
        var luz = new WorldLightDef { Ambient = [30, 30, 30], Color = [80, 80, 80], Direction = [0, -1, 0] };
        var assada = LuzAssada.Assar(faces, luz, [], Rapido);
        var s = LuzAssada.Sondas(faces, assada, luz, [], Rapido, [new Vector3(0, -1, 0), new Vector3(-1.6f, -1, 0)]);
        Assert.True(s[0].Luz.X > 0.3f, $"a sonda do meio ficou escura: {s[0].Luz}");
        Assert.Equal(0f, s[0].Sol); // o teto tapa o sol
        Assert.True(s[1].Luz.X - s[1].Luz.Y > s[0].Luz.X - s[0].Luz.Y + 0.02f, $"perto da parede vermelha {s[1].Luz}, no meio {s[0].Luz}");
        var g = LuzAssada.Grade.Sobre(-2, -2, 2, 2);
        Assert.Equal((4, 4, 1f, -1.7f), (g.Nx, g.Nz, g.Passo, g.X0)); // 30 cm para dentro das paredes
        Assert.Equal(8, LuzAssada.SondasBytes(s).Length);
    }

    // A5: a prévia do Studio guarda a luz de cada canto da cena (sem os decalques) e pinta como o console
    [Fact]
    public void APreviaDoStudioDaALuzDeCadaCanto()
    {
        var chao = new Ps1Engine.Core.Scene.SceneMesh { Name = "chao" };
        chao.Positions.AddRange([new(-2, 0, -2), new(2, 0, -2), new(2, 0, 2), new(-2, 0, 2)]);
        chao.Triangles.Add(new Ps1Engine.Core.Scene.MeshTriangle(0, 2, 1, 200, 200, 200));
        chao.Triangles.Add(new Ps1Engine.Core.Scene.MeshTriangle(0, 3, 2, 200, 200, 200));
        var placa = new Ps1Engine.Core.Scene.SceneMesh { Name = "mancha", Decalque = 2 };
        placa.Positions.AddRange([new(0, -0.01f, 0), new(1, -0.01f, 0), new(1, -0.01f, 1)]);
        placa.Triangles.Add(new Ps1Engine.Core.Scene.MeshTriangle(0, 1, 2, 255, 255, 255));
        var p = new LuzAssadaPrevia([chao, placa], _ => null, new WorldLightDef { Ambient = [100, 100, 100], Color = [0, 0, 0] }, Rapido);
        Assert.Equal(4, p.Cantos); // só o chão (o decalque não entra)
        Vector3 n = Vector3.Normalize(Vector3.Cross(chao.Positions[2] - chao.Positions[0], chao.Positions[1] - chao.Positions[0]));
        Assert.NotNull(p.Luz(new(-2, 0, -2), n));
        Assert.Null(p.Luz(new(9, 9, 9), n));
        Assert.Equal(((byte)200, (byte)200, (byte)200), LuzAssadaPrevia.Pintar(200, 200, 200, Vector3.One));
        Assert.Equal(((byte)100, (byte)255, (byte)255), LuzAssadaPrevia.Pintar(200, 200, 200, new Vector3(0.5f, 2f, 3f)));
    }

    [Fact]
    public void ODecalqueEAVarianteTemDesfazer()
    {
        var doc = new Ps1Engine.Core.Scene.SceneDocument();
        var m = new Ps1Engine.Core.Scene.SceneMesh { Name = "x" };
        m.Positions.AddRange([Vector3.Zero, Vector3.UnitX, Vector3.UnitY]);
        m.Triangles.Add(new Ps1Engine.Core.Scene.MeshTriangle(0, 1, 2, 1, 1, 1));
        var o = doc.Add(m, "x");
        o.Texture = new Ps1Engine.Core.Textures.ObjectTexture("pare");
        Assert.True(doc.SetDecalque([o.Id], 2));
        Assert.True(doc.SetVariante([o.Id], 3));
        Assert.Equal((2, 3), ((int)o.Decalque, o.Texture!.Variante));
        doc.Undo();
        doc.Undo();
        Assert.Equal((0, 0), ((int)doc.Find(o.Id)!.Decalque, doc.Find(o.Id)!.Texture!.Variante));
    }

    [Fact]
    public void OBlocoTemAMarcaEUmBytePorCanal()
    {
        var faces = Chao(1, new Vector3(0.5f), div: 1);
        var r = LuzAssada.Assar(faces, new WorldLightDef { Ambient = [100, 100, 100], Color = [0, 0, 0] }, [], Rapido with { Rebatimentos = 0 });
        byte[] b = LuzAssada.Bloco(r, 0, faces.Count);
        Assert.Equal(LuzAssada.Magica, BitConverter.ToUInt32(b, 0));
        Assert.Equal((uint)faces.Count, BitConverter.ToUInt32(b, 4));
        Assert.Equal(0, b.Length % 4);
        Assert.Equal(128, b[8]); // ambiente 100% num chão aberto = a textura como ela é
        Assert.Equal(faces.Count, LuzAssada.Lisos(b)); // a luz igual nos cantos: o console desenha liso (mais barato)
        Assert.Equal(255, LuzAssada.Byte(3f));
    }
}
