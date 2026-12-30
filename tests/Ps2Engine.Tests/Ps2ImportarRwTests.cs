using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O item 37.5 do pacote ps2e: "Importar personagem RenderWare" (a tela e o <c>ps1cli ps2 importar-rw</c>). O .dff com skin
/// e os .anm dele (os gravados pelo librw, de tests/Ps2Engine.Tests/dados/rw_ps2) entram como o jogador ou como um ator; o
/// .dff sem skin continua sendo um objeto parado.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2ImportarRwTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2rw_" + Guid.NewGuid().ToString("N")[..8]);
    private static string Dados => Path.Combine(Raiz.Repo(), "tests", "Ps2Engine.Tests", "dados", "rw_ps2");

    public Ps2ImportarRwTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    /// <summary>O personagem de fora: o .dff, os 3 .anm e um arquivo que não é dele (não vai junto).</summary>
    private string Fora()
    {
        string fora = Path.Combine(_dir, "fora");
        Directory.CreateDirectory(fora);
        File.Copy(Path.Combine(Dados, "personagem.dff"), Path.Combine(fora, "heroi.dff"));
        foreach (string a in new[] { "andar", "parado", "pular" }) File.Copy(Path.Combine(Dados, a + ".anm"), Path.Combine(fora, a + ".anm"));
        File.WriteAllText(Path.Combine(fora, "leiame.txt"), "não é do personagem");
        return Path.Combine(fora, "heroi.dff");
    }

    [Fact]
    public void SkinnedDffBecomesThePlayerWithItsClips()
    {
        string projeto = Ps2Projeto.Criar(new Ps2Ferramentas(Raiz.Repo()), _dir, "JogoRw");
        string dff = Fora();
        Assert.True(Ps2Importar.TemEsqueleto(dff));
        Assert.Contains(".dff", Ps2Importar.ExtensoesAnimadas);
        // um jogador .glb de antes sai (o .glb ganharia do .dff na pasta)
        string pasta = Path.Combine(projeto, Ps2Personagem.PastaPersonagem);
        Directory.CreateDirectory(pasta);
        File.WriteAllBytes(Path.Combine(pasta, "personagem.glb"), [1, 2, 3]);

        string dest = Ps2Importar.Jogador(projeto, dff);
        Assert.Equal(Path.Combine(pasta, "heroi.dff"), dest);
        Assert.False(File.Exists(Path.Combine(pasta, "personagem.glb")));
        Assert.False(File.Exists(Path.Combine(pasta, "leiame.txt")));
        Assert.Equal(dest, Ps2Personagem.Fonte(projeto));
        var problemas = new List<string>();
        Ps2PersonagemDados? d = Ps2Personagem.Ler(dest, problemas);
        Assert.True(d != null, string.Join("; ", problemas));
        Assert.Equal(["andar", "parado", "pular"], d!.Clipes.Select(c => c.Nome));
    }

    [Fact]
    public void SkinnedDffBecomesAnActorThatTheBuildGenerates()
    {
        string projeto = Ps2Projeto.Criar(new Ps2Ferramentas(Raiz.Repo()), _dir, "JogoRwAtor");
        string dff = Fora();
        Assert.Equal("guarda", Ps2Importar.Ator(projeto, dff, "guarda"));
        AtorDef a = Assert.Single(Ps2Atores.Ler(projeto), x => x.Nome == "guarda");
        Assert.Equal("assets/atores/guarda/heroi.dff", a.Fonte);
        foreach (string f in new[] { "heroi.dff", "andar.anm", "parado.anm", "pular.anm" })
            Assert.True(File.Exists(Path.Combine(projeto, "assets", "atores", "guarda", f)), f);
        Assert.Throws<IOException>(() => Ps2Importar.Ator(projeto, dff, "guarda")); // nunca sobrescreve
        // o build gera as tabelas do ator a partir do .dff (os clipes dele: o "andar" serve de correr)
        var problemas = new List<string>();
        Assert.True(Ps2Atores.Gerar(projeto, problemas) >= 1, string.Join("; ", problemas));
        string c = File.ReadAllText(Path.Combine(projeto, "src", "atores_ia.c"));
        Assert.Contains("{ \"guarda\", &g_Ator", c, StringComparison.Ordinal);
        Assert.DoesNotContain(problemas, p => p.Contains("guarda", StringComparison.Ordinal));
    }

    [Fact]
    public void DffWithoutSkinStaysAnObjectAndIsRefusedAsPlayer()
    {
        string projeto = Ps2Projeto.Criar(new Ps2Ferramentas(Raiz.Repo()), _dir, "JogoRwParado");
        string parede = Path.Combine(_dir, "parede.dff");
        File.WriteAllBytes(parede, RwDffTests.DffDeTeste());
        Assert.False(Ps2Importar.TemEsqueleto(parede));
        var e = Assert.Throws<InvalidDataException>(() => Ps2Importar.Jogador(projeto, parede));
        Assert.Contains("não serve de jogador", e.Message, StringComparison.Ordinal);
        Assert.Null(Ps2Personagem.Fonte(projeto) is { } f && f.EndsWith(".dff", StringComparison.Ordinal) ? f : null);
    }

    [Fact]
    public void BigUvLosesTheCommonIntegerPart()
    {
        var t = new Ps1Engine.Core.Scene.TriangleUv(new(7.25f, -3.5f), new(8.75f, -2.5f), new(7.5f, -3.0f));
        var e = Ps2Importar.Enrolar(t);
        Assert.Equal(new System.Numerics.Vector2(0.25f, 0.5f), e.A);
        Assert.Equal(new System.Numerics.Vector2(1.75f, 1.5f), e.B);
        Assert.Equal(new System.Numerics.Vector2(0.5f, 1.0f), e.C);
        var pequena = new Ps1Engine.Core.Scene.TriangleUv(new(0.1f, 0.2f), new(0.9f, 0.3f), new(0.5f, 0.8f));
        Assert.Equal(pequena, Ps2Importar.Enrolar(pequena));
    }

    [Fact]
    public void CompressedAnmType2DecodesKeyframesCorrectly()
    {
        // Monta bloco 0x1B com keyframes comprimidos (type_id = 2, 24 bytes/kf + 24 bytes footer offset/scale)
        var bytes = new List<byte>();
        void W32(uint v) { bytes.Add((byte)v); bytes.Add((byte)(v >> 8)); bytes.Add((byte)(v >> 16)); bytes.Add((byte)(v >> 24)); }
        void W16(ushort v) { bytes.Add((byte)v); bytes.Add((byte)(v >> 8)); }
        void WF(float f) => bytes.AddRange(BitConverter.GetBytes(f));
        W32(0x1B);
        W32(20 + 2 * 24 + 24);
        W32(0x1803FFFF);
        W32(0x100); W32(2); W32(2); W32(0); WF(1.0f);
        // KF 0 (24 bytes: float time, 4x u16 q, 3x u16 pos, u16 pad, i32 prevFrame)
        WF(0.0f); W16(0); W16(0); W16(0); W16(0x7800); W16(0); W16(0); W16(0); W16(0); W32(0);
        // KF 1 (rotaciona em X e desloca) -> prev = 0
        WF(1.0f); W16(0x7000); W16(0); W16(0); W16(0x7000); W16(0x7800); W16(0); W16(0); W16(0); W32(0);
        // Footer offset + scale
        WF(1.0f); WF(2.0f); WF(3.0f);
        WF(2.0f); WF(1.0f); WF(1.0f);

        RwClipe cl = Ps2Personagem.LerAnm([.. bytes], 1);
        Assert.Equal(1.0f, cl.Duracao, 3);
        Assert.Single(cl.Chaves);
        Assert.Equal(2, cl.Chaves[0].Count);
        Assert.Equal(1.0f, cl.Chaves[0][0].Posicao.X, 3);
        Assert.Equal(3.0f, cl.Chaves[0][1].Posicao.X, 3);
    }
}
