using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Sprites;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O verificador de regras (<see cref="RegrasClassicas"/>): as fórmulas contra a tabela publicada do desafio, a imagem
/// pré-pixelada e o que vai para a certificação do build. O lado do PS2 fica em tests/Ps2Engine.Tests.
/// </summary>
public sealed class RegrasClassicasTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "regras_" + Guid.NewGuid().ToString("N"));

    public RegrasClassicasTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária: o antivírus pode estar lendo um arquivo
        }
    }

    /// <summary>As 8 linhas da tabela "Examples" da especificação, uma fonte independente das fórmulas.</summary>
    [Theory]
    [InlineData(640, 480, 12800, 38400, 256, 256, 1200)]
    [InlineData(256, 192, 2048, 6144, 256, 64, 192)]
    [InlineData(320, 200, 2666, 8000, 256, 128, 250)]
    [InlineData(320, 240, 3200, 9600, 256, 128, 300)]
    [InlineData(512, 384, 8192, 24576, 256, 128, 768)]
    [InlineData(480, 360, 7200, 21600, 256, 128, 675)]
    [InlineData(640, 360, 9600, 28800, 256, 256, 900)]
    [InlineData(640, 400, 10666, 32000, 256, 256, 1000)]
    public void AsFormulasBatemComATabelaDoDesafio(int w, int h, int prim, int vert, int tex, int spr, int sprites)
    {
        LimitesClassicos l = LimitesClassicos.De(w, h);
        Assert.Equal((prim, vert, tex, spr, sprites), (l.Primitivas, l.Vertices, l.TexturaLado, l.SpriteLado, l.Sprites));
        Assert.True(l.TelaCabe);
    }

    [Fact]
    public void ATelaAcimaDe640Por480NaoCabe()
    {
        Assert.False(LimitesClassicos.De(800, 600).TelaCabe);
        Assert.True(LimitesClassicos.De(640, 480).TelaCabe);
    }

    private static int[] Ruido(int w, int h, int semente = 3)
    {
        var r = new Random(semente);
        var px = new int[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = unchecked((int)0xFF000000) | r.Next(0x1000000);
        return px;
    }

    private static int[] Ampliar(int[] px, int w, int h, int gx, int gy)
    {
        var o = new int[w * gx * h * gy];
        for (int y = 0; y < h * gy; y++)
            for (int x = 0; x < w * gx; x++) o[y * w * gx + x] = px[y / gy * w + x / gx];
        return o;
    }

    [Theory]
    [InlineData(2, 2)]
    [InlineData(4, 4)]
    [InlineData(8, 8)]
    [InlineData(3, 2)]
    [InlineData(1, 4)]
    public void AchaOFatorDaAmpliacao(int gx, int gy)
    {
        int[] grande = Ampliar(Ruido(16, 16), 16, 16, gx, gy);
        Assert.Equal((gx, gy), RegrasClassicas.FatorDePrePixel(16 * gx, 16 * gy, grande));
    }

    [Fact]
    public void AImagemNormalNaoEPrePixelada()
    {
        Assert.Equal((1, 1), RegrasClassicas.FatorDePrePixel(64, 64, Ruido(64, 64)));
        // um pixel diferente numa imagem ampliada já desfaz a ampliação naquele eixo
        int[] g = Ampliar(Ruido(16, 16), 16, 16, 4, 4);
        g[1 * 64 + 1] ^= 0xFF;
        Assert.Equal((1, 1), RegrasClassicas.FatorDePrePixel(64, 64, g));
    }

    [Fact]
    public void DuasFaixasELisoNaoProvamNada()
    {
        var liso = new int[64 * 64];
        Array.Fill(liso, unchecked((int)0xFF102030));
        Assert.Equal((1, 1), RegrasClassicas.FatorDePrePixel(64, 64, liso));
        var faixas = new int[64 * 64];
        for (int i = 0; i < faixas.Length; i++) faixas[i] = i % 64 < 32 ? unchecked((int)0xFF000000) : unchecked((int)0xFFFFFFFF);
        Assert.Equal((1, 1), RegrasClassicas.FatorDePrePixel(64, 64, faixas));
    }

    [Fact]
    public void ACorEscondidaNoTransparenteNaoConta()
    {
        int[] g = Ampliar(Ruido(16, 16), 16, 16, 2, 2);
        var r = new Random(9);
        // um bloco transparente em que cada pixel esconde uma cor diferente (é o que um editor deixa)
        for (int y = 0; y < 2; y++)
            for (int x = 0; x < 2; x++) g[y * 32 + x] = r.Next(0x1000000);
        for (int y = 2; y < 4; y++)
            for (int x = 0; x < 2; x++) g[y * 32 + x] = r.Next(0x1000000);
        Assert.Equal((2, 2), RegrasClassicas.FatorDePrePixel(32, 32, g));
    }

    [Fact]
    public void ToleranciaAceitaORuidoSoQuandoPedida()
    {
        int[] g = Ampliar(Ruido(16, 16), 16, 16, 4, 4);
        g[5] += 1; // um canal mudou 1: o ruído de um PNG reprocessado
        Assert.Equal((1, 1), RegrasClassicas.FatorDePrePixel(64, 64, g));
        Assert.Equal((4, 4), RegrasClassicas.FatorDePrePixel(64, 64, g, RegrasClassicas.ToleranciaPng));
    }

    private static ImagemRgba Imagem(int w, int h, Func<int, int, RgbaColor> cor)
    {
        var px = new RgbaColor[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) px[y * w + x] = cor(x, y);
        return new ImagemRgba(w, h, px);
    }

    private static RgbaColor Cor(int x, int y) => new((byte)(x * 37 + y * 11), (byte)(x * 5 + y * 91), (byte)(x * 71 ^ y * 23), 255);

    [Fact]
    public void ReduzirDesfazAAmpliacaoSemPerda()
    {
        ImagemRgba p = Imagem(8, 4, Cor), g = Imagem(32, 8, (x, y) => Cor(x / 4, y / 2));
        ImagemRgba r = RegrasClassicas.Reduzir(g, 4, 2);
        Assert.Equal(p.Valores(), r.Valores());
        Assert.Throws<ArgumentException>(() => RegrasClassicas.Reduzir(g, 3, 2));
    }

    private void Sprite(string nome, ImagemRgba im) => im.GravarPng(Path.Combine(_dir, "assets", "sprites", nome, "quadro_0.png"));

    private void Declarar(string json) => File.WriteAllText(Path.Combine(_dir, RegrasDeclaradas.Arquivo), json);

    [Fact]
    public void ProjetoLimpoNaoAcusaNada()
    {
        Sprite("a", Imagem(16, 16, Cor));
        RelatorioRegras r = RegrasClassicas.Verificar(_dir);
        Assert.Equal("PS1", r.Console);
        Assert.Equal(1, r.Imagens);
        Assert.Empty(r.Achados);
    }

    [Fact]
    public void AcusaOPrePixeladoEABordaSuave()
    {
        Sprite("grande", Imagem(32, 32, (x, y) => Cor(x / 4, y / 4)));
        Sprite("suave", Imagem(16, 16, (x, y) => new RgbaColor(9, 9, 9, (byte)(x < 8 ? 255 : 128))));
        RelatorioRegras r = RegrasClassicas.Verificar(_dir);
        AchadoRegra pre = Assert.Single(r.Achados, a => a.Regra == RegrasClassicas.RegraPrePixelada);
        Assert.Contains("grande", pre.Alvo, StringComparison.Ordinal);
        Assert.Contains("8×8", pre.Atual, StringComparison.Ordinal);
        AchadoRegra tr = Assert.Single(r.Achados, a => a.Regra == RegrasClassicas.RegraTranslucida);
        Assert.Equal(NivelRegra.Aviso, tr.Nivel);
        Assert.Equal(0, r.Erros);
    }

    [Fact]
    public void OTetoSoViraErroQuandoOJogoDeclara()
    {
        Sprite("enorme", Imagem(200, 16, Cor)); // o teto do sprite em 320×240 é 128
        AchadoRegra info = Assert.Single(RegrasClassicas.Verificar(_dir).Achados, a => a.Regra == "Sprite");
        Assert.Equal(NivelRegra.Info, info.Nivel);

        Declarar("""{ "TetoClassico": true }""");
        Assert.Equal(NivelRegra.Erro, Assert.Single(RegrasClassicas.Verificar(_dir).Achados, a => a.Regra == "Sprite").Nivel);
    }

    [Fact]
    public void AsRegrasDeclaradasValem()
    {
        Sprite("a", Imagem(32, 32, Cor));
        Sprite("b", Imagem(8, 8, (x, y) => new RgbaColor(1, 2, 3, 200)));
        Declarar("""{ "SpriteLado": 16, "CoresImagem": 4, "SemTranslucidez": true, "PacoteBytes": 10 }""");
        Directory.CreateDirectory(Path.Combine(_dir, "output"));
        File.WriteAllBytes(Path.Combine(_dir, "output", "game.bin"), new byte[11]);
        RelatorioRegras r = RegrasClassicas.Verificar(_dir);
        Assert.True(r.Declarou);
        foreach (string regra in (string[])["Sprite", "Cores", RegrasClassicas.RegraTranslucida, "Pacote"])
            Assert.Equal(NivelRegra.Erro, r.Achados.First(a => a.Regra == regra).Nivel);
    }

    [Theory]
    [InlineData("{ quebrado")]
    [InlineData("""{ "CampoQueNaoExiste": 1 }""")]
    public void ArquivoDeRegrasErradoEErroENaoSilencio(string json)
    {
        Declarar(json);
        Assert.Equal(NivelRegra.Erro, Assert.Single(RegrasClassicas.Verificar(_dir).Achados, a => a.Alvo == RegrasDeclaradas.Arquivo).Nivel);
    }

    [Fact]
    public void ACertificacaoLevaOsAchadosPeloPerfil()
    {
        Sprite("grande", Imagem(32, 32, (x, y) => Cor(x / 4, y / 4)));
        Sprite("a", Imagem(32, 32, Cor));
        Declarar("""{ "SpriteLado": 16 }""");
        CertificationReport dev = Ps1Certification.Audit(_dir, BuildProfile.Desenvolvimento);
        Assert.False(dev.BuildFailed);
        Assert.Contains(dev.Entries, e => e.Type == "Regra: " + RegrasClassicas.RegraPrePixelada && e.Severity == AuditSeverity.Aviso && !e.Exceeded);

        CertificationReport dist = Ps1Certification.Audit(_dir, BuildProfile.Distribuicao);
        Assert.True(dist.BuildFailed);
        Assert.Contains(dist.Entries, e => e.Type == "Regra: Sprite" && e.Severity == AuditSeverity.BuildFalhou);
        // o pré-pixelado é aviso em qualquer perfil: não reprova um disco
        Assert.Contains(dist.Entries, e => e.Type == "Regra: " + RegrasClassicas.RegraPrePixelada && e.Severity == AuditSeverity.Aviso);
    }
}
