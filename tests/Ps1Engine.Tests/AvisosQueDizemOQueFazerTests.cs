using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Ps1Engine.Studio;
using Ps1Engine.Studio.Temas;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// DSU3 (17/11/2026, docs/ANALISE_UX_STUDIO.md, R7 e R8): o erro do ▶ Jogar diz o que deu errado e o que fazer, em vez de
/// "falhou no passo 4"; o aviso de erro fica até ser fechado no ✕ (antes sumia em 7 s) e leva ao registro inteiro; o
/// aviso comum some sozinho; o balão fica abaixo da barra de cima, sem cobrir o ▶ Jogar.
/// </summary>
[Collection("Studio")]
public sealed class AvisosQueDizemOQueFazerTests
{
    [Fact]
    public void AFalhaDizOPassoAPrimeiraLinhaEOQueFazer()
    {
        string t = MainWindow.TextoDaFalha(4, "src/main.c:12: erro: 'x' não declarado\nmake: *** [all] Erro 1");
        Assert.StartsWith("✖ O ▶ Jogar parou ao compilar o jogo: src/main.c:12: erro: 'x' não declarado.", t, StringComparison.Ordinal);
        Assert.Contains("Editor C/C++", t, StringComparison.Ordinal);
        Assert.DoesNotContain("make: ***", t, StringComparison.Ordinal);
        Assert.Contains("montar o mundo", MainWindow.TextoDaFalha(2, "sala 3 sem chão; porta 2 sem destino"), StringComparison.Ordinal);
        Assert.DoesNotContain("porta 2", MainWindow.TextoDaFalha(2, "sala 3 sem chão; porta 2 sem destino"), StringComparison.Ordinal);
        Assert.True(MainWindow.TextoDaFalha(4, new string('a', 400)).Length < 300);
    }

    [AvaloniaFact]
    public void OErroFicaAteSerFechadoELevaAoRegistro()
    {
        var w = new Window { Width = 900, Height = 600 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        bool abriu = false;
        JanelaViva.Avisar(w, "✖ O ▶ Jogar parou ao compilar o jogo: erro.", () => abriu = true);
        Dispatcher.UIThread.RunJobs();
        Border balao = Balao(w)!;
        Assert.True(balao.IsHitTestVisible);
        Assert.Equal(96, Canvas.GetTop(balao)); // abaixo da barra de cima
        // o erro não tem relógio para sumir (antes sumia em 7 s): continua lá até o ✕
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(balao.GetLogicalDescendants().OfType<Button>(), b => b.Name == "AvisoFechar");
        Assert.NotNull(Balao(w));
        Button ver = balao.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "AvisoVerRegistro");
        ver.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.True(abriu);

        // o aviso comum não tem ✕ nem botão e não segura o clique
        JanelaViva.Avisar(w, "✔ Salvo.", () => abriu = false);
        Dispatcher.UIThread.RunJobs();
        Border comum = Balao(w)!;
        Assert.False(comum.IsHitTestVisible);
        Assert.Empty(comum.GetLogicalDescendants().OfType<Button>());
        w.Close();
    }

    private static Border? Balao(Window w) =>
        OverlayLayer.GetOverlayLayer(w)?.Children.OfType<Border>().LastOrDefault(b => b.Name == "AvisoFlutuante");
}
