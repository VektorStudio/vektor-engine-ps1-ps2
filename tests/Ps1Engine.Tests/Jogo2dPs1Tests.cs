using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Jogo2d;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A engine 2D do PS1 (item 51d): o gerador do C (o jogo de exemplo inteiro), os atlas no formato da GPU (4 e 8 bits, a
/// cor 0 transparente e o preto opaco), o save, a conferência dos mapas e as cópias do núcleo 2D iguais à de
/// engines/nucleo2d. O jogo rodando é provado no gate "emulator" (os PS1ENGINE:2D...).
/// </summary>
public sealed class Jogo2dPs1Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "jogo2d_ps1_" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    private static string Raiz() => WorldRoomsCodegenTests.RepoRoot();

    private static void Copiar(string de, string para)
    {
        foreach (string f in Directory.GetFiles(de, "*", SearchOption.AllDirectories))
        {
            string d = Path.Combine(para, Path.GetRelativePath(de, f));
            Directory.CreateDirectory(Path.GetDirectoryName(d)!);
            File.Copy(f, d, true);
        }
    }

    private string Exemplo()
    {
        string src = Path.Combine(Raiz(), "projects", "MeuJogoPS1_2D");
        Copiar(Path.Combine(src, "assets"), Path.Combine(_dir, "assets"));
        File.Copy(Path.Combine(src, Jogo2dInfo.Arquivo), Path.Combine(_dir, Jogo2dInfo.Arquivo));
        return _dir;
    }

    [Fact]
    public void OExemploViraOCDoPs1()
    {
        var problemas = new List<string>();
        Assert.True(Ps1Jogo2d.Preparar(Exemplo(), problemas), string.Join("; ", problemas));
        string c = File.ReadAllText(Path.Combine(_dir, "src", Jogo2dGerador.ArquivoC));
        Assert.Contains("const N2Jogo g_Jogo2d = { \"QUATRO MUNDOS\", 4, s_fases, 8, s_sprites };", c);
        // as animações com o nome que o núcleo procura (em minúsculas: "ATAQUE" não achava nada)
        Assert.Contains("{ \"ataque\", 7, 3, 10, 0 }", c);
        Assert.DoesNotContain("\"ATAQUE\"", c);
        // a caixa de golpe do soco do lutador no quadro 8
        Assert.Contains("{ N2C_GOLPE, 8, -46, 18, 8 }", c);
        // 1 tileset + 8 sprites; os de 256 (os lutadores) em 4 bits, os outros em 8
        Assert.Contains("const int g_Atlas2dCount = 9;", c);
        Assert.Contains("/* spr_lutador_azul: 256x256, 4 bits */", c);
        Assert.Contains("/* blocos_mundos: 128x128, 8 bits */", c);
        Assert.Contains("const T2Som g_Sons2d[N2S_N] = {", c);
        Assert.Contains("const char g_Save2dNome[] = \"BASLUS-00000JOGO2D\";", c);
        Assert.Contains("const unsigned char g_Save2dCab[512] = {\n    83,67,", c); // "SC"
    }

    [Fact]
    public void AtlasDoPs1NoFormatoDaGpu()
    {
        // 8 bits: a cor 0 é 0x0000 (o transparente da GPU); o preto opaco vira 0x8000 (senão sumiria)
        var px = new RgbaColor[16 * 16];
        for (int i = 0; i < px.Length; i++) px[i] = i < 8 ? new RgbaColor(0, 0, 0, 0) : i < 100 ? new RgbaColor(0, 0, 0) : new RgbaColor(248, 0, 0);
        var p = new List<string>();
        Atlas2d a = Jogo2dGerador.Atlas(Console2d.Ps1, "t", 16, px, p);
        Assert.Equal(8, a.Bits);
        Assert.Equal(0, a.Tex[0]);
        Assert.Equal(0x0000, a.Clut16![0]);
        Assert.Equal(0x8000, a.Clut16[a.Tex[8]]);
        Assert.Equal(0x001F, a.Clut16[a.Tex[200]]);
        // 4 bits no de 256: 2 texels por byte, o da esquerda nos 4 bits de baixo
        var g = new RgbaColor[256 * 256];
        for (int i = 0; i < g.Length; i++) g[i] = (i % 256) % 2 == 0 ? new RgbaColor(0, 0, 0, 0) : new RgbaColor(0, 248, 0);
        Atlas2d b = Jogo2dGerador.Atlas(Console2d.Ps1, "g", 256, g, p);
        Assert.Equal(4, b.Bits);
        Assert.Equal(256 * 256 / 2, b.Tex.Length);
        Assert.Equal(0, b.Tex[0] & 15);
        Assert.NotEqual(0, b.Tex[0] >> 4);
        Assert.Equal(16, b.Clut16!.Length);
    }

    [Fact]
    public void MapaConfereOQueOJogoPrecisa()
    {
        var m = new Mapa2d { Largura = 4, Altura = 2, Genero = "luta" };
        m.NovaCamada("chao", 100, true);
        m.Camadas[0].Dados.RemoveAt(0);
        List<string> p = m.Conferir("f");
        Assert.Contains(p, x => x.Contains("precisa de um jogador"));
        Assert.Contains(p, x => x.Contains("a luta precisa de um rival"));
        Assert.Contains(p, x => x.Contains("tem 7 blocos"));
        m.Camadas[0].Dados.Add(0);
        m.Objetos.Add(new Objeto2d { Tipo = "jogador", Sprite = "a" });
        m.Objetos.Add(new Objeto2d { Tipo = "rival", Sprite = "a" });
        Assert.Empty(m.Conferir("f"));
        m.MudarTamanho(6, 3);
        Assert.Equal(18, m.Camadas[0].Dados.Count);
    }

    [Theory]
    [InlineData("nucleo2d.c", "src")]
    [InlineData("nucleo2d_teste.c", "src")]
    [InlineData("nucleo2d.h", "include")]
    [InlineData("nucleo2d_console.h", "include")]
    public void ONucleo2dDoPs1EIgualAoDeEnginesNucleo2d(string arquivo, string pasta)
    {
        string a = File.ReadAllText(Path.Combine(Raiz(), "engines", "nucleo2d", arquivo));
        string b = File.ReadAllText(Path.Combine(Raiz(), "projects", "MeuJogoPS1_2D", pasta, arquivo));
        Assert.Equal(a, b);
    }

    [Fact]
    public void FaltaOJogo2dJsonReprova()
    {
        Directory.CreateDirectory(_dir);
        var p = new List<string>();
        Assert.False(Jogo2dGerador.Gerar(_dir, Console2d.Ps1, p));
        Assert.Contains(p, x => x.Contains("jogo2d.json"));
    }
}
