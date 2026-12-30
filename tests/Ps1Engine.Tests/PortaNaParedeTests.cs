using System.Numerics;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A porta que recorta a parede (item 52c, 2.4), a conta comum do Studio: a malha da parede sem o vão (sem buraco fora
/// dele, sem triângulo degenerado, a área certa, a UV interpolada), os lados do vão fechados, a colisão e a grade de
/// navegação com a passagem aberta (fechadas antes do corte), o portal do vão no rooms.json e o desfazer.
/// </summary>
public sealed class PortaNaParedeTests
{
    /// <summary>Uma parede de 4 × 3 × 0,2 m (a do Studio) na origem, fina no Z; ou girada 90 graus (fina no X).</summary>
    private static (SceneDocument Doc, SceneObject Parede) Sala(bool girada = false, Vector3? em = null)
    {
        var doc = new SceneDocument();
        SceneObject p = doc.Add(Props.Create("Parede"), "Parede", em ?? Vector3.Zero);
        if (girada) p.RotationDegrees = new Vector3(0, 90, 0);
        return (doc, p);
    }

    private static bool Acerta(SceneDocument doc, SceneObject o, Vector3 origem, Vector3 dir)
    {
        Matrix4x4 w = doc.WorldMatrix(o);
        return o.Mesh.Triangles.Any(t => MeshPick.RayTriangle(origem, dir, Vector3.Transform(o.Mesh.Positions[t.I0], w),
            Vector3.Transform(o.Mesh.Positions[t.I1], w), Vector3.Transform(o.Mesh.Positions[t.I2], w)) != null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OCorteTiraSoOVaoESemTrianguloDegenerado(bool girada)
    {
        (SceneDocument doc, SceneObject parede) = Sala(girada);
        float antes = PortaNaParede.Area(parede.Mesh, doc.WorldMatrix(parede));
        Assert.Equal(26.8f, antes, 3);
        var r = PortaRecortada.NaCena(doc, parede, 0.3f, 1f, 2.1f, out string erro);
        Assert.True(r != null, erro);
        VaoDaPorta vao = r!.Value.Corte.Vao;
        Assert.Equal(girada ? 0 : 2, vao.EixoEspessura);
        Assert.Equal((1f, 2.1f), (vao.Largura, vao.Altura));
        Assert.False(vao.Janela);
        (int deg, int soltos) = MeshOps.Check(parede.Mesh);
        Assert.Equal((0, 0), (deg, soltos));
        // a área: as duas faces perdem o vão, a face de baixo perde a faixa do vão, os batentes e a verga entram
        float depois = PortaNaParede.Area(parede.Mesh, doc.WorldMatrix(parede));
        Assert.Equal(26.8f - 2 * 2.1f - 0.2f + 2 * 2.1f * 0.2f + 1 * 0.2f, depois, 3);
        // sem buraco: o raio que atravessa a parede acerta em todo lugar fora do vão e passa livre dentro dele
        Vector3 dir = girada ? Vector3.UnitX : Vector3.UnitZ;
        for (float u = -1.95f; u <= 1.95f; u += 0.1f)
        {
            for (float y = -2.95f; y <= -0.05f; y += 0.1f)
            {
                Vector3 o = girada ? new Vector3(-1, y, u) : new Vector3(u, y, -1);
                bool noVao = u > -0.2f + 0.01f && u < 0.8f - 0.01f && y > -2.1f + 0.01f;
                bool naBorda = MathF.Abs(u + 0.2f) < 0.02f || MathF.Abs(u - 0.8f) < 0.02f || MathF.Abs(y + 2.1f) < 0.02f;
                if (naBorda) continue;
                Assert.True(noVao != Acerta(doc, parede, o, dir), $"u={u:0.00} y={y:0.00}: {(noVao ? "o vão está tampado" : "buraco na parede")}");
            }
        }
        // os batentes: um raio ao longo do comprimento, dentro da espessura, bate no batente
        Vector3 meio = vao.Centro with { Y = -1 };
        Vector3 lado = girada ? Vector3.UnitZ : Vector3.UnitX;
        Assert.True(Acerta(doc, parede, meio, lado));
        Assert.True(Acerta(doc, parede, meio, -lado));
        Assert.True(Acerta(doc, parede, meio, -Vector3.UnitY)); // a verga, em cima
        // a porta ficou no vão, no meio da espessura, atravessável
        SceneObject porta = r.Value.Porta;
        Assert.Equal(CollisionMode.Atravessavel, porta.Collision);
        Caixa cp = Encaixe.CaixaDoMundo(doc, porta);
        Assert.InRange(PortaNaParede.EhPorta(porta) ? (girada ? cp.Centro.X : cp.Centro.Z) : 99, -0.01f, 0.01f);
    }

    [Fact]
    public void AUvDosPedacosEInterpoladaNoPlanoDaFace()
    {
        (SceneDocument doc, SceneObject parede) = Sala();
        // a UV da face da frente (z = −0,1) = posição: u = (x + 2) / 4, v = (y + 3) / 3
        static Vector2 Uv(Vector3 p) => new((p.X + 2) / 4, (p.Y + 3) / 3);
        SceneMesh m = parede.Mesh;
        for (int i = 0; i < m.Triangles.Count; i++)
        {
            MeshTriangle t = m.Triangles[i];
            if (MathF.Abs(m.Positions[t.I0].Z + 0.1f) < 1e-4f && MathF.Abs(m.Positions[t.I1].Z + 0.1f) < 1e-4f && MathF.Abs(m.Positions[t.I2].Z + 0.1f) < 1e-4f)
                m.Triangles[i] = t with { Uv = new TriangleUv(Uv(m.Positions[t.I0]), Uv(m.Positions[t.I1]), Uv(m.Positions[t.I2])) };
        }
        Assert.NotNull(PortaRecortada.NaCena(doc, parede, 0, 1, 2.1f, out _));
        int comUv = 0;
        foreach (MeshTriangle t in parede.Mesh.Triangles.Where(t => t.Uv != null))
        {
            comUv++;
            Assert.Equal(Uv(parede.Mesh.Positions[t.I0]), t.Uv!.Value.A);
            Assert.True(Vector2.Distance(Uv(parede.Mesh.Positions[t.I1]), t.Uv!.Value.B) < 1e-4f);
            Assert.True(Vector2.Distance(Uv(parede.Mesh.Positions[t.I2]), t.Uv!.Value.C) < 1e-4f);
        }
        Assert.True(comUv > 2);
    }

    [Fact]
    public void AColisaoEAGradeDeNavegacaoAbremAPassagem()
    {
        (SceneDocument doc, SceneObject parede) = Sala();
        List<ColliderBox> Caixas() => RoomCollision.AllColliders(doc.Objects, doc.WorldMatrix, [], _ => 0);
        (float X, float Z) Andar(List<ColliderBox> cx)
        {
            (float x, float z) = (0f, -1.2f);
            for (int i = 0; i < 60; i++) (x, z) = RoomCollision.Resolve(cx, x, z + 0.04f, RoomCollision.PlayerRadius);
            return (x, z);
        }
        NavLevels Grade(List<ColliderBox> cx) => NavLevels.Build(-2048, -3072, 2048, 3072, [.. cx.Select(b => new RoomColliderExport(WorldBuilder.ToUnits(b.Min.X),
            WorldBuilder.ToUnits(b.Min.Z), WorldBuilder.ToUnits(b.Max.X), WorldBuilder.ToUnits(b.Max.Z), WorldBuilder.ToUnits(b.Min.Y),
            WorldBuilder.ToUnits(b.Max.Y), b.ItemId, b.Walk ? RoomCollision.ColliderFloor : (byte)0))]);

        // antes: a parede (de ponta a ponta da sala) segura o jogador e separa a grade em duas
        List<ColliderBox> fechada = Caixas();
        Assert.True(Andar(fechada).Z < -0.1f);
        NavLevels g0 = Grade(fechada);
        g0.SetGoal(0, 0, -2048);
        Assert.Equal(NavLevels.Far, g0.DistanceAt(0, 0, 2048));

        Assert.NotNull(PortaRecortada.NaCena(doc, parede, 0, 1, 2.1f, out _));
        // depois (só a geometria, sem a área do portal): o jogador atravessa pelo vão e a grade liga os dois lados
        List<ColliderBox> aberta = Caixas();
        Assert.True(Andar(aberta).Z > 1, $"parou em z={Andar(aberta).Z}");
        Assert.DoesNotContain(aberta, b => b.Min.X < 0.2f && b.Max.X > -0.2f && b.Min.Z < 0 && b.Max.Z > 0);
        NavLevels g1 = Grade(aberta);
        g1.SetGoal(0, 0, -2048);
        Assert.True(g1.DistanceAt(0, 0, 2048) < NavLevels.Far);
        // ao lado do vão a parede continua
        Assert.Contains(aberta, b => b.Min.X < 1.5f && b.Max.X > 1.5f && b.Min.Z < 0 && b.Max.Z > 0);
    }

    [Fact]
    public void OPortalDoVaoLigaAsDuasSalasEODesfazerVoltaTudo()
    {
        (SceneDocument doc, SceneObject parede) = Sala(em: new Vector3(0, 0, 13));
        var w = new WorldFile { Rooms = [new WorldRoomDef { Id = 1 }, new WorldRoomDef { Id = 2 }] };
        w.Portals.Add(new WorldPortalDef { From = 1, To = 2, Spawn = [0, 0, -3], RequiresItem = 4 });
        SceneMesh original = parede.Mesh;
        SceneObject porta = doc.Add(Props.Create("Porta"), "Porta", new Vector3(0.5f, 0, 13.02f));
        Assert.Same(parede, PortaNaParede.ParedeSob(doc, porta));
        CorteDaParede c = PortaNaParede.Cortar(doc, parede, porta, out string erro) ?? throw new InvalidOperationException(erro);
        float[]? antesMin = null;
        doc.Checkpoint("Porta na parede", new PassoExtra(() => antesMin = [.. w.Portals[0].TriggerMin], () => antesMin = null));
        parede.Mesh = c.Malha;
        WorldPortalDef p = PortaRecortada.Portal(w, 1, 2, c.Vao);
        Assert.Single(w.Portals); // o portal 1 → 2 que já existia passa a ser o do vão
        Assert.Same(w.Portals[0], p);
        Assert.Equal(new[] { 0f, 0f, -3f }, p.Spawn); // a chegada e a tranca continuam
        Assert.Equal(4, p.RequiresItem);
        Assert.Equal(new[] { 0f, -2.1f, MathF.Round(12.9f - PortaRecortada.AlemDaParede, 3) }, p.TriggerMin.Select(v => MathF.Round(v, 3)).ToArray());
        Assert.Equal(new[] { 1f, 0f, MathF.Round(13.1f + PortaRecortada.AlemDaParede, 3) }, p.TriggerMax.Select(v => MathF.Round(v, 3)).ToArray());
        // o jogador que passa pelo vão entra na área do portal
        Vector3 meio = c.Vao.Centro with { Y = -1 };
        Assert.True(meio.X > p.TriggerMin[0] && meio.X < p.TriggerMax[0] && meio.Z > p.TriggerMin[2] && meio.Z < p.TriggerMax[2]);
        // sem o portal para a sala 3, um novo
        WorldPortalDef novo = PortaRecortada.Portal(w, 1, 3, c.Vao);
        Assert.Equal(2, w.Portals.Count);
        Assert.Equal((1u, 3u, 1u), (novo.From, novo.To, novo.Transition));
        // desfazer: a malha original volta e o que estava fora da cena também (o passo extra)
        Assert.Equal("Porta na parede", doc.Undo());
        Assert.Equal(original.Triangles.Count, doc.Find(parede.Id)!.Mesh.Triangles.Count);
        Assert.NotNull(antesMin);
        Assert.Equal("Porta na parede", doc.Redo());
        Assert.Null(antesMin);
    }

    [Fact]
    public void OQueNaoDaParaCortarDizOMotivo()
    {
        (SceneDocument doc, SceneObject parede) = Sala();
        Assert.Null(PortaRecortada.NaCena(doc, parede, 1.8f, 1, 2.1f, out string e1));
        Assert.Contains("ponta da parede", e1, StringComparison.Ordinal);
        Assert.Single(doc.Objects); // a porta posta para o teste saiu
        Assert.Null(PortaRecortada.NaCena(doc, parede, 0, 1, 2.98f, out string e2));
        Assert.Contains("mais alta que a parede", e2, StringComparison.Ordinal);
        parede.RotationDegrees = new Vector3(0, 45, 0);
        Assert.Null(PortaNaParede.Vao(doc, parede, doc.Add(Props.Create("Porta"), "Porta"), out string e3));
        Assert.Contains("não está alinhada", e3, StringComparison.Ordinal);
        // a janela (longe do chão) tem peitoril
        (SceneDocument d2, SceneObject p2) = Sala();
        SceneObject jan = d2.Add(Props.Create("Porta"), "Porta janela", new Vector3(0, -0.9f, 0));
        jan.Scale = new Vector3(1, 1 / 2.1f, 1);
        VaoDaPorta v = PortaNaParede.Vao(d2, p2, jan, out _)!;
        Assert.True(v.Janela);
        Assert.Equal(-0.9f, v.Max.Y, 3);
    }
}
