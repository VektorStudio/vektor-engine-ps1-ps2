using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// DS10 (20/11/2026): o estado do projeto do PS2 (Core/Ps2/Ps2Prontidao), lido dos arquivos: a tabela PERCURSO da regra 5,
/// o jogo compilado, a ISO e o último relatório da versão de teste contra os 58 fps e os 20 ms; e o sinal ao lado de cada
/// etapa na janela, sem mudar o nome da aba.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2ProntidaoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Raiz.Repo(), "build", "ps2prontidao_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2ProntidaoTests() => Directory.CreateDirectory(_dir);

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

    private const string FpsBom = "RELAT:FPS sala posto (a cada 30 s, quadro 1800): 1800 quadros, media 59.8 fps, pior quadro 17.2 ms, 0 lentos (acima de 20 ms); heap 812 KB";
    private const string FpsRuim = "RELAT:FPS sala rua (trocou de sala, quadro 2400): 600 quadros, media 52.3 fps, pior quadro 31.0 ms, 12 lentos (acima de 20 ms); heap 830 KB";

    private static void Relatorio(string p, params string[] linhas)
    {
        string d = Path.Combine(p, "build", Ps2ConsoleAoVivo.PastaRelatorio);
        Directory.CreateDirectory(d);
        File.WriteAllLines(Path.Combine(d, "REGISTRO.TXT"), linhas);
    }

    [Fact]
    public void OProjetoNovoDizOQueFaltaEOPercursoDaRegra5()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "Pronto");
        string lua = Path.Combine(p, "scripts", "jogo.lua");
        Directory.CreateDirectory(Path.GetDirectoryName(lua)!);
        File.WriteAllText(lua, "function iniciar() end\n");
        Ps2EstadoProjeto e = Ps2Prontidao.Calcular(p);
        Assert.Equal(Ps2Prontidao.Abas.Count, e.Etapas.Count);
        Assert.Equal(Ps2Sinal.Falta, e.Etapas["AbaTestar"]);
        Assert.Contains(e.Pendencias, x => x.Aba == "AbaTestar" && x.Texto.Contains("compilado", StringComparison.Ordinal));
        Assert.Contains(e.Pendencias, x => x.Aba == "AbaLogica" && x.Texto.Contains("PERCURSO", StringComparison.Ordinal));
        Assert.Null(e.UltimoTeste);
        // com a tabela PERCURSO, a lógica deixa de faltar
        File.WriteAllText(lua, "PERCURSO = { {sala = \"inicio\", x = 0, z = 0} }\nfunction iniciar() end\n");
        Assert.DoesNotContain(Ps2Prontidao.Calcular(p).Pendencias, x => x.Aba == "AbaLogica");
        // os erros vêm antes das faltas na lista
        Assert.True(e.Pendencias.Select(x => (int)x.Sinal).SequenceEqual(e.Pendencias.Select(x => (int)x.Sinal).OrderByDescending(x => x)));
    }

    [Fact]
    public void OUltimoTesteComparaComOs58FpsEOs20Ms()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "Teste");
        Relatorio(p, FpsBom);
        Ps2UltimoTeste? bom = Ps2Prontidao.UltimoTeste(Path.Combine(p, "build"));
        Assert.NotNull(bom);
        Assert.True(bom!.DentroDaRegra);
        Assert.Equal(59.8, bom.PiorFps, 3);
        Assert.DoesNotContain(Ps2Prontidao.Calcular(p).Pendencias, x => x.Texto.Contains("regra 5", StringComparison.Ordinal) && x.Aba == "AbaTestar" && x.Sinal == Ps2Sinal.Erro);

        Relatorio(p, FpsBom, FpsRuim);
        Ps2UltimoTeste ruim = Ps2Prontidao.UltimoTeste(Path.Combine(p, "build"))!;
        Assert.False(ruim.DentroDaRegra);
        Assert.Equal("rua", ruim.SalaPiorFps);
        Assert.Equal(31.0, ruim.PiorQuadroMs, 3);
        Ps2EstadoProjeto e = Ps2Prontidao.Calcular(p);
        Assert.Equal(Ps2Sinal.Erro, e.Etapas["AbaTestar"]);
        Assert.Contains(e.Pendencias, x => x.Sinal == Ps2Sinal.Erro && x.Texto.Contains("52.3", StringComparison.Ordinal) || x.Texto.Contains("52,3", StringComparison.Ordinal));
    }

    [Fact]
    public void OIdDoDiscoForaDoFormatoEErro()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "Id");
        Ps2Iso.GravarId(p, "errado");
        Assert.Contains(Ps2Prontidao.Calcular(p).Pendencias, x => x.Aba == "AbaProjeto" && x.Sinal == Ps2Sinal.Erro);
        Ps2Iso.GravarId(p, "HABC_123.45");
        Assert.DoesNotContain(Ps2Prontidao.Calcular(p).Pendencias, x => x.Aba == "AbaProjeto");
    }

    [AvaloniaFact]
    public async Task AJanelaMostraOSinalNaEtapaSemMudarONomeEALista()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "Janela");
        Relatorio(p, FpsBom, FpsRuim);
        var w = new Ps2Window(p, _f) { Width = 1600, Height = 980 };
        w.Show();
        try
        {
            w.ConferirEstado(p);
            await w.EstadoConferido;
            var testar = w.FindControl<TabItem>("AbaTestar")!;
            Assert.Equal("▶ Testar e lançar", testar.Header);
            Assert.Equal("✕", testar.Tag);
            Assert.Contains("sinal-erro", testar.Classes);
            Assert.NotNull(w.EstadoPanel);
            Assert.Contains(w.EstadoPanel!.Linhas, x => x.Aba == "AbaTestar" && x.Sinal == Ps2Sinal.Erro);
            Assert.Contains("52", w.FindControl<TextBlock>("UltimoTesteText")!.Text, StringComparison.Ordinal);
            Assert.Equal("🧭 Estado do projeto", w.FindControl<TabItem>("AbaEstado")!.Header);
        }
        finally
        {
            w.Close();
        }
    }
}
