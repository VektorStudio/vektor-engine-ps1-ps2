using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// DSU7 no PS2 (17/11/2026): o orçamento do hardware do PS2 nos gráficos do PS1, na aba ▶ Jogar. Cada gráfico é a pior
/// sala do jogo contra o limite da engine (o mesmo <see cref="Ps2Orcamento.Sala"/> da aba 🏠 Cena), com o estado em
/// palavras; sem sala, diz que não tem medida.
/// </summary>
public sealed class Ps2OrcamentoGraficosTests
{
    [AvaloniaFact]
    public void CadaGraficoEAPiorSalaContraOLimiteDaEngine()
    {
        var p = new Ps2OrcamentoPanel(() => "");
        var w = new Window { Content = p, Width = 1600, Height = 400 };
        w.Show();
        Dispatcher.UIThread.RunJobs();

        // duas salas: a pior de vértices é a "Grande", a pior de lâmpadas é a "Clara"
        LinhaOrcamento L(string item, int usado, int limite, string un) => new(item, usado, limite, un, usado > limite, "");
        var pior = new Dictionary<string, (LinhaOrcamento, string)>(StringComparer.Ordinal)
        {
            ["vértices dos objetos"] = (L("vértices dos objetos", Ps2Projeto.MaxVertsModelos + 10, Ps2Projeto.MaxVertsModelos, "vértices"), "Grande"),
            ["lâmpadas"] = (L("lâmpadas", 2, Ps2LuzAssada.Max, "lâmpadas"), "Clara"),
        };
        p.Mostrar(pior);
        GraficoOrcamento vert = p.Grafico("vértices dos objetos");
        Assert.Equal(EstadoOrcamento.Passou, vert.Estado);
        Assert.Equal(Ps2Projeto.MaxVertsModelos, vert.Limite);
        Assert.Equal("Grande", vert.Origem);
        Assert.Equal(EstadoOrcamento.Dentro, p.Grafico("lâmpadas").Estado);
        Assert.Equal(EstadoOrcamento.SemDados, p.Grafico("portas").Estado); // sem medida: o cartão some, nada vazio na tela
        Assert.False(p.Grafico("portas").IsEffectivelyVisible);
        Assert.True(vert.IsEffectivelyVisible);
        Assert.Equal(8, p.GetLogicalDescendants().OfType<GraficoOrcamento>().Count());
        if (Environment.GetEnvironmentVariable("TEMAS_SAIDA") is { } saida)
        {
            // a foto com os números de verdade do Ponto Morto
            Directory.CreateDirectory(saida);
            p.Mostrar(Ps2OrcamentoPanel.PiorDoJogo(Path.Combine(Raiz.Repo(), "projects_ps2", "PontoMorto")));
            Dispatcher.UIThread.RunJobs();
            Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)?.Save(Path.Combine(saida, "ps2_orcamento_pontomorto.png"));
            p.Mostrar(pior);
            Dispatcher.UIThread.RunJobs();
            Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)?.Save(Path.Combine(saida, "ps2_orcamento_salas.png"));
        }
        w.Close();
    }

    [Fact]
    public void APiorSalaSaiDoProjetoDeVerdade()
    {
        string raiz = Raiz.Repo();
        // o Ponto Morto monta as salas no código (sem o cena.json): só as texturas e a VRAM, do jogo inteiro
        var ponto = Ps2OrcamentoPanel.PiorDoJogo(Path.Combine(raiz, "projects_ps2", "PontoMorto"));
        Assert.Equal(["VRAM das texturas (o jogo inteiro)", "sobra da VRAM"], ponto.Keys.Order(StringComparer.Ordinal));
        Assert.All(ponto.Values, v => Assert.Equal("jogo inteiro", v.Item2));
    }
}
