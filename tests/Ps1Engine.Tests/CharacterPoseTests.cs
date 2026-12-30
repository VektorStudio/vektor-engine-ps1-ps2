using System.Numerics;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// As ferramentas de pose do Studio (item 5 das ferramentas estilo Blender): o IK de dois ossos (a ponta chega ao alvo,
/// os comprimentos não mudam, o ombro não sai do lugar, o cotovelo dobra do mesmo lado, longe demais estica na direção
/// do alvo), o colar espelhado (BraçoE ↔ BraçoD, rotação Y e Z com o sinal trocado) e os grupos achados pela hierarquia.
/// Contra o Soldado e o Humano prontos e contra a Claire do Hollow Creek (o arquivo de verdade do jogo).
/// </summary>
public class CharacterPoseTests
{
    private static (SceneDocument Doc, SceneObject Root) Doc(string preset)
    {
        var doc = new SceneDocument();
        List<SceneObject> objs = doc.AddGroup(CharacterPresets.Create(preset, Vector3.Zero), "t");
        return (doc, objs[0]);
    }

    private static (SceneDocument Doc, SceneObject Root) Claire()
    {
        string f = Path.Combine(Raiz(), "projects", "ValeDoEspinho", "characters", "jogador.ps1char.json");
        var doc = new SceneDocument();
        List<SceneObject> objs = doc.AddGroup(SceneFile.Load(f), "t");
        return (doc, objs.Single(o => o.Clips != null));
    }

    private static string Raiz()
    {
        string? d = AppContext.BaseDirectory;
        while (d != null && !File.Exists(Path.Combine(d, "CLAUDE.md"))) d = Path.GetDirectoryName(d);
        return d ?? throw new InvalidOperationException("raiz do repositório não achada");
    }

    [Theory]
    [InlineData("Soldado")]
    [InlineData("Humano")]
    public void GruposEAsQuatroCadeiasDoHumanoide(string preset)
    {
        var (doc, root) = Doc(preset);
        List<SceneObject> parts = CharacterRig.Parts(doc, root);
        List<IkChain> chains = [.. parts.Select(p => CharacterPose.ChainOf(doc, p)).OfType<IkChain>()];
        Assert.Equal(4, chains.Count);
        List<PartGroup> g = CharacterPose.Groups(doc, root);
        Assert.Equal(["Cabeça e tronco", "Braço esquerdo", "Braço direito", "Perna esquerda", "Perna direita"], g.Select(x => x.Name));
        Assert.Equal(parts.Count - 1, g.Sum(x => x.Parts.Count)); // cada peça em um grupo só (a raiz fica fora)
        // a esquerda do personagem é −X (ele olha para +Z)
        Matrix4x4.Invert(doc.WorldMatrix(root), out Matrix4x4 inv);
        Assert.All(g.Single(x => x.Name == "Braço esquerdo").Parts, p => Assert.True(Vector3.Transform(doc.WorldPosition(p), inv).X < 0, p.Name));
        Assert.All(g.Single(x => x.Name == "Perna direita").Parts, p => Assert.True(Vector3.Transform(doc.WorldPosition(p), inv).X > 0, p.Name));
    }

    [Fact]
    public void IkLevaAPontaAoAlvoSemMudarOsComprimentosNemOOmbro()
    {
        var (doc, root) = Claire();
        foreach (PartGroup g in CharacterPose.Groups(doc, root).Skip(1))
        {
            IkChain c = CharacterPose.ChainFor(doc, g.Parts[^1])!;
            Vector3 s0 = doc.WorldPosition(c.Upper);
            float a = Vector3.Distance(s0, doc.WorldPosition(c.Lower));
            float b = Vector3.Distance(doc.WorldPosition(c.Lower), CharacterPose.TipWorld(doc, c.Lower)!.Value);
            Vector3 alvo = CharacterPose.TipWorld(doc, c.Lower)!.Value + new Vector3(0.08f, -0.15f, 0.12f); // para cima e para a frente: o membro dobra
            float sobra = CharacterPose.SolveTwoBone(doc, c, alvo);
            Assert.True(sobra < 1e-3f, $"{g.Name}: a ponta ficou a {sobra} m do alvo");
            Assert.True(Vector3.Distance(s0, doc.WorldPosition(c.Upper)) < 1e-4f, $"{g.Name}: a junta de cima saiu do lugar");
            Assert.Equal(a, Vector3.Distance(doc.WorldPosition(c.Upper), doc.WorldPosition(c.Lower)), 3);
            Assert.Equal(b, Vector3.Distance(doc.WorldPosition(c.Lower), CharacterPose.TipWorld(doc, c.Lower)!.Value), 3);
        }
    }

    [Fact]
    public void IkDobraDoMesmoLadoEEsticaQuandoOAlvoEstaLonge()
    {
        var (doc, root) = Doc("Humano");
        PartGroup perna = CharacterPose.Groups(doc, root).Single(x => x.Name == "Perna direita");
        IkChain c = CharacterPose.ChainFor(doc, perna.Parts[1])!;
        // dobra o joelho para a frente (a canela vai para trás): o alvo sobe 15 cm
        Vector3 pe = CharacterPose.TipWorld(doc, c.Lower)!.Value;
        Assert.True(CharacterPose.SolveTwoBone(doc, c, pe + new Vector3(0, -0.15f, 0.02f)) < 1e-3f);
        Vector3 s = doc.WorldPosition(c.Upper), k = doc.WorldPosition(c.Lower), e = CharacterPose.TipWorld(doc, c.Lower)!.Value;
        Vector3 dir = Vector3.Normalize(e - s);
        float lado = Vector3.Dot(k - s - dir * Vector3.Dot(k - s, dir), Vector3.UnitZ);
        Assert.True(lado > 0.01f, $"o joelho devia ir para a frente (+Z), foi {lado}");
        // sobe mais 10 cm: o joelho continua para a frente (não vira ao contrário)
        Assert.True(CharacterPose.SolveTwoBone(doc, c, e + new Vector3(0, -0.10f, 0)) < 1e-3f);
        s = doc.WorldPosition(c.Upper);
        k = doc.WorldPosition(c.Lower);
        e = CharacterPose.TipWorld(doc, c.Lower)!.Value;
        dir = Vector3.Normalize(e - s);
        Assert.True(Vector3.Dot(k - s - dir * Vector3.Dot(k - s, dir), Vector3.UnitZ) > lado, "o joelho virou de lado");
        // longe demais: estica na direção do alvo
        float a = Vector3.Distance(s, k), b = Vector3.Distance(k, e);
        Vector3 longe = s + Vector3.Normalize(new Vector3(0.3f, 1, 0.4f)) * 5;
        float sobra = CharacterPose.SolveTwoBone(doc, c, longe);
        Assert.Equal(5 - (a + b), sobra, 2);
        e = CharacterPose.TipWorld(doc, c.Lower)!.Value;
        Assert.True(Vector3.Dot(Vector3.Normalize(e - s), Vector3.Normalize(longe - s)) > 0.9999f);
    }

    [Theory]
    [InlineData("BraçoE", "BraçoD")]
    [InlineData("CanelaD", "CanelaE")]
    [InlineData("Coxa.L", "Coxa.R")]
    [InlineData("mao_r", "mao_l")]
    [InlineData("OmbroEsquerdo", "OmbroDireito")]
    [InlineData("hand_Left", "hand_Right")]
    public void NomeDoOutroLado(string a, string b)
    {
        Assert.Equal(b, CharacterPose.MirrorName(a));
        Assert.Equal(a, CharacterPose.MirrorName(b));
    }

    [Theory]
    [InlineData("Tronco")]
    [InlineData("Cabeça")]
    [InlineData("Quadril")]
    public void PecaDoMeioNaoTemLado(string a) => Assert.Null(CharacterPose.MirrorName(a));

    [Fact]
    public void ColarEspelhadoLevaOBracoEsquerdoParaODireito()
    {
        var (doc, root) = Claire();
        var parts = CharacterRig.Parts(doc, root).ToDictionary(p => p.Name);
        parts["BraçoE"].RotationDegrees = new Vector3(10, 20, 30);
        parts["AntebraçoE"].RotationDegrees = new Vector3(-40, 5, 0);
        parts["Tronco"].RotationDegrees = new Vector3(0, 15, 5);
        var pose = CharacterPose.CopyPose([parts["BraçoE"], parts["AntebraçoE"], parts["Tronco"]]);
        Assert.Equal(3, CharacterPose.PastePose(doc, root, pose, mirrored: true));
        Assert.Equal(new Vector3(10, SceneDocument.WrapDegrees(-20), SceneDocument.WrapDegrees(-30)), parts["BraçoD"].RotationDegrees); // o ângulo fica de 0 a 360
        Assert.Equal(new Vector3(-40, SceneDocument.WrapDegrees(-5), 0), parts["AntebraçoD"].RotationDegrees);
        Assert.Equal(new Vector3(0, SceneDocument.WrapDegrees(-15), SceneDocument.WrapDegrees(-5)), parts["Tronco"].RotationDegrees); // a do meio espelha nela mesma
        Assert.Equal(-pose["BraçoE"].Position.X, parts["BraçoD"].Position.X, 5);
        // espelhar duas vezes volta ao começo; o braço esquerdo não mudou
        Assert.Equal(new Vector3(10, 20, 30), parts["BraçoE"].RotationDegrees);
        // com o tronco reto, a pose espelhada gira em espelho: um ponto do antebraço esquerdo e o mesmo ponto espelhado no
        // direito apontam em espelho no mundo. Não se compara a posição das mãos: a malha da Claire (TRELLIS.2, 07/11) não é
        // simétrica (o cotovelo esquerdo a 7 cm do ombro, o direito a 8,9 cm), e o teste é da conta do espelho, não do modelo.
        parts["Tronco"].RotationDegrees = Vector3.Zero;
        var v = new Vector3(0.03f, -0.25f, 0.04f);
        Vector3 de = Vector3.TransformNormal(v, doc.WorldMatrix(parts["AntebraçoE"]));
        Vector3 dd = Vector3.TransformNormal(new Vector3(-v.X, v.Y, v.Z), doc.WorldMatrix(parts["AntebraçoD"]));
        Assert.True(Vector3.Distance(de, new Vector3(-dd.X, dd.Y, dd.Z)) < 1e-3f, $"os antebraços não giraram em espelho: {de} e {dd}");
    }
}
