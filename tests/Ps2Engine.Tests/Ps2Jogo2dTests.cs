using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Jogo2d;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A engine 2D do PS2 (item 51e, engines/ps2/modelo2d): o C do jogo de exemplo para o PS2 (atlas de 8 bits com a paleta
/// CSM1 do GS, os sons em APCM do audsrv), o projeto novo pelo modelo 2D (o "tipo": "2D") e as cópias do núcleo 2D
/// iguais à de engines/nucleo2d. O jogo rodando (os autotestes e o percurso do FPS) é provado no gate "ps2".
/// </summary>
public sealed class Ps2Jogo2dTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "jogo2d_ps2_" + Guid.NewGuid().ToString("N")[..8]);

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

    private static string Modelo2d() => Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo2d");

    private string Exemplo()
    {
        foreach (string f in Directory.GetFiles(Path.Combine(Modelo2d(), "assets"), "*", SearchOption.AllDirectories))
        {
            string d = Path.Combine(_dir, "assets", Path.GetRelativePath(Path.Combine(Modelo2d(), "assets"), f));
            Directory.CreateDirectory(Path.GetDirectoryName(d)!);
            File.Copy(f, d, true);
        }
        File.Copy(Path.Combine(Modelo2d(), Jogo2dInfo.Arquivo), Path.Combine(_dir, Jogo2dInfo.Arquivo));
        return _dir;
    }

    [Fact]
    public void OExemploViraOCDoPs2()
    {
        var problemas = new List<string>();
        Assert.True(Jogo2dGerador.Gerar(Exemplo(), Console2d.Ps2, problemas), string.Join("; ", problemas));
        string c = File.ReadAllText(Path.Combine(_dir, "src", Jogo2dGerador.ArquivoC));
        Assert.Contains("const N2Jogo g_Jogo2d = { \"QUATRO MUNDOS\", 4, s_fases, 8, s_sprites };", c);
        Assert.Contains("const int g_Atlas2dCount = 9;", c);
        // no PS2 todos os atlas vão em 8 bits (os lutadores de 256 também), com a paleta de 32 bits
        Assert.Contains("/* spr_lutador_azul: 256x256, 8 bits */", c);
        Assert.DoesNotContain(", 4 bits */", c);
        Assert.Contains("static const unsigned int s_a0_clut[256]", c);
        Assert.Contains("{ \"ataque\", 7, 3, 10, 0 }", c);
        // a navinha: os objetos em ordem de x (o núcleo faz aparecer quando a tela chega)
        Assert.DoesNotContain("g_Save2dCab", c); // o save do PS2 é o cartao.c, não o cabeçalho "SC" do PS1
    }

    [Fact]
    public void PaletaNaOrdemCsm1ESonsEmApcm()
    {
        var px = new RgbaColor[16 * 16];
        for (int i = 0; i < px.Length; i++) px[i] = new RgbaColor((byte)(i % 16 * 16), (byte)(i / 16 * 16), 7);
        px[0] = new RgbaColor(0, 0, 0, 0);
        Atlas2d a = Jogo2dGerador.Atlas(Console2d.Ps2, "t", 16, px, []);
        Assert.Equal(8, a.Bits);
        Assert.Equal(0u, a.Clut32![0]); // a cor 0: alfa 0 (o teste de alfa corta)
        int idx = a.Tex[5];
        uint cor = a.Clut32[Ps2Projeto.PosicaoClut(idx)];
        Assert.Equal((uint)(5 * 16), cor & 0xFF);
        Assert.Equal(0x80u, cor >> 24); // opaco na escala do GS
        Directory.CreateDirectory(_dir);
        (byte[] som, int taxa) = Jogo2dGerador.Som(_dir, Console2d.Ps2, 0, null);
        Assert.Equal("APCM"u8.ToArray(), som[..4]);
        Assert.Equal(22050, taxa);
        Assert.Equal(0, (som.Length - 16) % 16);
    }

    [Theory]
    [InlineData("nucleo2d.c")]
    [InlineData("nucleo2d_teste.c")]
    [InlineData("nucleo2d.h")]
    [InlineData("nucleo2d_console.h")]
    public void ONucleo2dDoPs2EIgualAoDeEnginesNucleo2d(string arquivo)
    {
        string a = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "nucleo2d", arquivo));
        string b = File.ReadAllText(Path.Combine(Modelo2d(), "src", arquivo));
        Assert.Equal(a, b);
    }

    [Fact]
    public void ProjetoNovoPeloModelo2d()
    {
        var f = new Ps2Ferramentas(Raiz.Repo());
        Directory.CreateDirectory(_dir);
        string p = Ps2Projeto.Criar(f, _dir, "MeuJogo2D", "modelo2d");
        Assert.Equal("2D", Ps2Projeto.Info(p)!.Tipo);
        Assert.Equal("modelo2d", Ps2Projeto.Info(p)!.Modelo);
        Assert.True(Jogo2dInfo.Eh2d(p));
        Assert.True(File.Exists(Path.Combine(p, "scripts", "jogo.lua")));
        Assert.Contains("PERCURSO", File.ReadAllText(Path.Combine(p, "scripts", "jogo.lua")));
        Assert.False(Directory.Exists(Path.Combine(p, "build")));
    }
}
