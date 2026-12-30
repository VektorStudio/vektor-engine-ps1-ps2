using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// HE2 do porte do HL2, etapa 1 (22/11): um material do mapa cortado em células vira muitos objetos com a mesma textura.
/// O "modelosMax" do projeto deixa passar dos 64 objetos; a textura igual conta uma vez na VRAM e sai uma vez no C
/// (os outros objetos apontam para as mesmas tabelas).
/// </summary>
public sealed class Hl2CelulasTests
{
    private const string Obj = "v 0 0 0 1 1 1\nv 1 0 0 1 1 1\nv 0 1 0 1 1 1\nvt 0 0\nvt 1 0\nvt 0 1\nf 1/1 2/2 3/3\n";

    /// <summary>Um projeto com n objetos de um triângulo; a textura de 16x16 de duas cores, igual em todos (ou não).</summary>
    private static string Projeto(int n, int modelosMax, bool texturasIguais)
    {
        string p = Directory.CreateTempSubdirectory("he2_").FullName;
        Ps2Projeto.Salvar(p, new Ps2ProjetoInfo { ModelosMax = modelosMax });
        for (int i = 0; i < n; i++)
        {
            string dir = Path.Combine(IaOrquestrador.PastaIa(p), $"chao_{i:D3}");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "malha.obj"), Obj);
            using (var bmp = new SKBitmap(16, 16))
            {
                for (int y = 0; y < 16; y++)
                    for (int x = 0; x < 16; x++)
                        bmp.SetPixel(x, y, (x + y) % 2 == 0 ? new SKColor(200, 40, 40) : new SKColor(texturasIguais ? (byte)40 : (byte)i, 40, 200));
                using var png = bmp.Encode(SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(Path.Combine(dir, "textura.png"), png.ToArray());
            }
            new IaObjeto { Nome = $"chao_{i:D3}", Pasta = $"chao_{i:D3}", Malha = "malha.obj", Textura = "textura.png", Eixo = IaOrquestrador.EixoYCima }.Save(dir);
        }
        return p;
    }

    [Fact]
    public void OModelosMaxDeixaPassarDos64ESemEleFicamOs64()
    {
        string p = Projeto(70, 0, texturasIguais: true);
        try
        {
            var problemas = new List<string>();
            Assert.Equal(Ps2Projeto.MaxModelos, Ps2Projeto.ColetarModelos(p, problemas).Count);
            Assert.Contains(problemas, s => s.Contains("modelosMax", StringComparison.Ordinal));
            Ps2Projeto.Salvar(p, new Ps2ProjetoInfo { ModelosMax = 128 });
            Assert.Equal(70, Ps2Projeto.ColetarModelos(p, []).Count);
            // fora da faixa: vale o padrão
            Ps2Projeto.Salvar(p, new Ps2ProjetoInfo { ModelosMax = 9999 });
            Assert.Equal(Ps2Projeto.MaxModelos, Ps2Projeto.MaxModelosDo(p));
        }
        finally
        {
            Directory.Delete(p, true);
        }
    }

    /// <summary>HE2 etapa 2: o modo sala do pacote só aceita as regiões dentro dos limites (a VRAM em páginas de 32 KB).</summary>
    [Fact]
    public void OModoSalaConfereAsRegioes()
    {
        Assert.Null(Ps2ProjetoInfo.ErroModoSala(0, 0));
        Assert.Null(Ps2ProjetoInfo.ErroModoSala(4096, 0));
        Assert.Null(Ps2ProjetoInfo.ErroModoSala(4096, 512));
        Assert.Contains("pacoteSalaKb", Ps2ProjetoInfo.ErroModoSala(100, 0));
        Assert.Contains("pacoteSalaKb", Ps2ProjetoInfo.ErroModoSala(0, 512)); // a VRAM sem a RAM da sala não liga nada
        Assert.Contains("vramSalaKb", Ps2ProjetoInfo.ErroModoSala(4096, 500));
        Assert.Contains("vramSalaKb", Ps2ProjetoInfo.ErroModoSala(4096, 4096));
        string p = Directory.CreateTempSubdirectory("he2s_").FullName;
        try
        {
            Ps2Projeto.Salvar(p, new Ps2ProjetoInfo { PacoteSalaKb = 4096, VramSalaKb = 512 });
            Ps2ProjetoInfo? i = Ps2Projeto.Info(p);
            Assert.Equal(4096, i?.PacoteSalaKb);
            Assert.Equal(512, i?.VramSalaKb);
        }
        finally
        {
            Directory.Delete(p, true);
        }
    }

    /// <summary>A segunda cópia do PCSX2 (22/11): a pasta de dados pela variável, só com um nome simples dentro de tools/ps2.</summary>
    [Fact]
    public void APastaDoPcsx2PelaVariavelSoAceitaNomeSimples()
    {
        Assert.Equal("pcsx2_dados", Ps2Pcsx2.NomePastaDados(null));
        Assert.Equal("pcsx2_dados", Ps2Pcsx2.NomePastaDados(""));
        Assert.Equal("pcsx2_dados_hl2", Ps2Pcsx2.NomePastaDados("pcsx2_dados_hl2"));
        Assert.Equal("pcsx2_dados", Ps2Pcsx2.NomePastaDados("..\\fora"));
        Assert.Equal("pcsx2_dados", Ps2Pcsx2.NomePastaDados("C:/x"));
        Assert.Equal("pcsx2_dados", Ps2Pcsx2.NomePastaDados(new string('a', 41)));
    }

    [Fact]
    public void ATexturaIgualSaiUmaVezNoC()
    {
        string p = Projeto(5, 0, texturasIguais: true);
        try
        {
            List<Ps2Projeto.Ps2ModeloColetado> c = Ps2Projeto.ColetarModelos(p, []);
            Assert.All(c, m => Assert.Same(c[0].Textura, m.Textura));
            Assert.Equal(5, Ps2Projeto.GerarModelos(p, []));
            string src = File.ReadAllText(Path.Combine(p, "src", "modelos_ia.c"));
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(src, @"static const unsigned char s_tex\d+\[\]"));
            Assert.Equal(5, System.Text.RegularExpressions.Regex.Matches(src, @"s_tex0, s_clut0").Count);
        }
        finally
        {
            Directory.Delete(p, true);
        }
    }

    [Fact]
    public void TexturasDiferentesSeguemUmaPorObjeto()
    {
        string p = Projeto(3, 0, texturasIguais: false);
        try
        {
            Assert.Equal(3, Ps2Projeto.GerarModelos(p, []));
            string src = File.ReadAllText(Path.Combine(p, "src", "modelos_ia.c"));
            Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(src, @"static const unsigned char s_tex\d+\[\]").Count);
        }
        finally
        {
            Directory.Delete(p, true);
        }
    }
}
