using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>CT2 (28/11/2026): a caixa de entrada num projeto de PS2, um arquivo de cada tipo, com os limites do PS2.</summary>
[Collection("Ps2")]
public sealed class Ps2CaixaDeEntradaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Raiz.Repo(), "build", "ps2entrada_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly string _p;

    public Ps2CaixaDeEntradaTests()
    {
        Directory.CreateDirectory(_dir);
        _p = Ps2Projeto.Criar(new Ps2Ferramentas(Raiz.Repo()), _dir, "Entrada");
        Directory.CreateDirectory(CaixaDeEntrada.Pasta(_p));
    }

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

    private string NaCaixa(string nome) => Path.Combine(CaixaDeEntrada.Pasta(_p), nome);

    private ResultadoEntrada Importar(string nome) =>
        CaixaDeEntrada.Importar(_p, NaCaixa(nome), new PedidoEntrada { Autor = "Fulano", Licenca = "CC-BY 4.0" });

    [Fact]
    public void UmArquivoDeCadaTipoNoPs2()
    {
        File.WriteAllText(NaCaixa("caixa.obj"), "v 0 0 0\nv 1 0 0\nv 0 1 0\nv 0 0 1\nf 1 2 3\nf 1 3 4\nf 1 4 2\n");
        using (var bmp = new SKBitmap(64, 64))
        {
            bmp.Erase(new SKColor(200, 40, 40));
            using var s = File.Create(NaCaixa("titulo.png"));
            bmp.Encode(s, SKEncodedImageFormat.Png, 100);
        }
        // um WAV de 1 s a 44100 Hz: o PS2 leva a 22050 Hz
        using (var w = new BinaryWriter(File.Create(NaCaixa("tiro.wav"))))
        {
            const int n = 44100;
            w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVE"u8);
            w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(44100); w.Write(88200); w.Write((short)2); w.Write((short)16);
            w.Write("data"u8); w.Write(n * 2);
            for (int i = 0; i < n; i++) w.Write((short)(i % 200 * 100));
        }
        File.WriteAllBytes(NaCaixa("tema.mid"), [0x4D, 0x54, 0x68, 0x64]);
        File.WriteAllBytes(NaCaixa("intro.mp4"), [0, 0, 0, 0]);

        ResultadoEntrada m = Importar("caixa.obj");
        Assert.True(m.Ok, m.Erro);
        Assert.StartsWith("assets/ia/caixa/", m.Chave, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(_p, m.Chave)));

        ResultadoEntrada t = Importar("titulo.png");
        Assert.True(t.Ok, t.Erro);
        Assert.Equal("assets/telas/titulo.png", t.Chave);

        ResultadoEntrada s1 = Importar("tiro.wav");
        Assert.True(s1.Ok, s1.Erro);
        Assert.Equal("assets/sons/tiro.vag", s1.Chave);
        Assert.Contains("tiro", Ps2Projeto.ListarSons(_p));
        Assert.Contains(s1.Avisos, a => a.Contains("22050 Hz, 1.0 s", StringComparison.Ordinal) || a.Contains("22050 Hz, 1,0 s", StringComparison.Ordinal));

        Assert.Equal("assets/musica/tema.mid", Importar("tema.mid").Chave);
        Assert.Equal("assets/videos/intro.mp4", Importar("intro.mp4").Chave);

        // a textura sozinha não entra no PS2 (vai com o modelo)
        File.WriteAllBytes(NaCaixa("pedra.png"), File.ReadAllBytes(Path.Combine(_p, "assets", "telas", "titulo.png")));
        ResultadoEntrada tx = CaixaDeEntrada.Importar(_p, NaCaixa("pedra.png"), new PedidoEntrada { Autor = "A", Licenca = "CC0", Tipo = TipoEntrada.Textura });
        Assert.False(tx.Ok);

        List<ItemConteudo> lista = ConteudoDoJogo.Listar(_p);
        foreach (string chave in new[] { m.Chave, "assets/telas/titulo.png", "assets/sons/tiro.vag", "assets/musica/tema.mid", "assets/videos/intro.mp4" })
            Assert.Equal(EstadoConteudo.TrazidoDeFora, lista.Single(i => i.Chave == chave).Estado);
        Assert.Contains("(modelo)", File.ReadAllText(Path.Combine(_p, "MAPA_DO_JOGO.md")), StringComparison.Ordinal);
    }
}
