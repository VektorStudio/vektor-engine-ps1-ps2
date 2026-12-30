using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Ps1Engine.Core.Common;
using Ps1Engine.Studio.Temas;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Os temas visuais do Studio: as cores trocam de verdade e o texto continua legível em todos.</summary>
[Collection("Studio")]
public sealed class TemasTests
{
    [Fact]
    public void TodoTemaTemTextoLegivelSobreOsFundos()
    {
        var ruins = new List<string>();
        void Par(TemaVisual t, string a, string b, double minimo)
        {
            double c = Tema.Contraste(Tema.Mapear(a, t), Tema.Mapear(b, t));
            if (c < minimo) ruins.Add($"{t.Id}: {a} sobre {b} = {c:F2} (mínimo {minimo})");
        }
        foreach (TemaVisual t in Tema.Todos)
        {
            foreach (string fundo in new[] { Tema.Fundo0, Tema.Fundo1, Tema.Fundo2 })
            {
                Par(t, Tema.Texto, fundo, 7);
                Par(t, Tema.Texto3, fundo, 4.5);
                foreach (string acento in new[] { Tema.Azul, Tema.Verde, Tema.Vermelho, Tema.Amarelo, Tema.Laranja, Tema.Roxo })
                    Par(t, acento, fundo, 3);
            }
            Par(t, Tema.Texto, Tema.Sup0, 4.5);
            // botão colorido com letra da cor do fundo: o par tem de ser legível em todo tema
            foreach (string acento in new[] { Tema.Azul, Tema.Verde, Tema.Amarelo, Tema.Laranja, Tema.Roxo, Tema.Ceu, Tema.Rosa })
                Par(t, Tema.Fundo0, acento, 3);
        }
        Assert.True(ruins.Count == 0, string.Join("\n", ruins));
    }

    [Fact]
    public void OClassicoNaoMudaNenhumaCor()
    {
        foreach (string hex in new[] { Tema.Azul, "#1E3A5F", "#123456" })
            Assert.Equal(Color.Parse(hex), Tema.Mapear(hex, Tema.Todos[0]));
    }

    [AvaloniaFact]
    public void TrocarOTemaMudaOPincelJaEmUsoEVolta()
    {
        try
        {
            var p = (ISolidColorBrush)Tema.Pincel(Tema.Fundo2);
            Assert.Equal(Color.Parse(Tema.Fundo2), p.Color);
            Tema.Aplicar("branco");
            Assert.Equal(Colors.White, p.Color);
            Assert.Equal(Avalonia.Styling.ThemeVariant.Light, Avalonia.Application.Current!.RequestedThemeVariant);
            Assert.Same(p, Tema.Pincel(Tema.Fundo2));
        }
        finally
        {
            Tema.Aplicar("classico");
        }
        Assert.Equal(Avalonia.Styling.ThemeVariant.Dark, Avalonia.Application.Current!.RequestedThemeVariant);
    }

    [AvaloniaFact]
    public void TemaQueNaoExisteVoltaParaOPadrao()
    {
        Tema.Aplicar("nao_existe");
        Assert.Equal("classico", Tema.Atual.Id);
    }

    [AvaloniaFact]
    public void AJanelaDeAparenciaAplicaEGravaAEscolha()
    {
        string dir = Directory.CreateTempSubdirectory("tema").FullName;
        string antes = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(dir);
        try
        {
            var w = new AparenciaWindow();
            w.Show();
            Dispatcher.UIThread.RunJobs();
            Button cartao = w.GetLogicalDescendants().OfType<Button>().First(b => b.Name == "Tema_neon");
            cartao.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("neon", Tema.Atual.Id);
            Assert.Equal("neon", EngineConfig.Load().TemaVisual);
            w.Close();
        }
        finally
        {
            Tema.Aplicar("classico");
            Directory.SetCurrentDirectory(antes);
        }
    }

    [AvaloniaFact]
    public void ABuscaAchaAbaFechadaEAbreOCaminhoAteEla()
    {
        var interna = new TabItem { Header = "🎵 Música", Content = new Button { Content = "Compor com a IA" } };
        var sub = new TabControl();
        sub.Items.Add(interna);
        var fechada = new TabItem { Header = "🔊 Som", Content = sub };
        var abas = new TabControl();
        abas.Items.Add(new TabItem { Header = "⚙ Projeto", Content = new TextBlock() });
        abas.Items.Add(fechada);
        var w = new Window { Content = abas };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var achados = JanelaViva.Filtrar(JanelaViva.Indexar(w), "musica");
        Assert.Contains(achados, i => ReferenceEquals(i.Alvo, interna));
        Assert.Contains(JanelaViva.Filtrar(JanelaViva.Indexar(w), "compor ia"), i => i.Caminho.Contains("Som"));
        JanelaViva.IrPara(interna);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(fechada, abas.SelectedItem);
        w.Close();
    }

    [AvaloniaFact]
    public void TodoTemaDesenhaAJanelaDoPs1()
    {
        string projeto = CliContractsTests.CopyGameProjectToTemp();
        string raiz = Path.GetFullPath(Path.Combine(projeto, "..", ".."));
        string antes = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(raiz);
        File.WriteAllText(Path.Combine(raiz, "config.ini"), "[Project]\nlast_project_path = " + projeto + "\n");
        Ps1Engine.Studio.ProjectContext.SetProject(projeto);
        string? saida = Environment.GetEnvironmentVariable("TEMAS_SAIDA");
        try
        {
            var w = new Ps1Engine.Studio.MainWindow { Width = 1340, Height = 820 };
            w.Show();
            Dispatcher.UIThread.RunJobs();
            foreach (TemaVisual t in Tema.Todos)
            {
                Tema.Aplicar(t.Id);
                Dispatcher.UIThread.RunJobs();
                Avalonia.Media.Imaging.Bitmap? quadro = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w);
                Assert.NotNull(quadro);
                if (saida != null)
                {
                    Directory.CreateDirectory(saida);
                    quadro!.Save(Path.Combine(saida, $"ps1_{t.Id}.png"));
                }
            }
            w.Close();
        }
        finally
        {
            Tema.Aplicar("classico");
            Directory.SetCurrentDirectory(antes);
            try
            {
                CliContractsTests.DeleteTempProject(projeto);
            }
            catch (IOException)
            {
                // o log do Studio pode ainda estar aberto; a pasta é temporária
            }
        }
    }

    [AvaloniaFact]
    public void AsJanelasDePixelArtECapaSeguemOTema()
    {
        // DS3 (16/11/2026): a moldura destas duas janelas tinha a cor escrita direto e ficava escura nos temas claros
        string? saida = Environment.GetEnvironmentVariable("TEMAS_SAIDA");
        var ruins = new List<string>();
        try
        {
            foreach (string id in new[] { "classico", "branco" })
            {
                Tema.Aplicar(id);
                foreach (Window w in new Window[] { new Ps1Engine.Studio.Views.PixelArtWindow(), new Ps1Engine.Studio.Views.CapaWindow() })
                {
                    w.Width = 1180;
                    w.Height = 760;
                    w.Show();
                    Dispatcher.UIThread.RunJobs();
                    Avalonia.Media.Imaging.Bitmap? quadro = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w);
                    if (saida != null && quadro != null)
                    {
                        Directory.CreateDirectory(saida);
                        quadro.Save(Path.Combine(saida, $"{w.GetType().Name}_{id}.png"));
                    }
                    Color fundo = ((ISolidColorBrush)w.Background!).Color;
                    if (fundo != Tema.Cor(Tema.Fundo2)) ruins.Add($"{w.GetType().Name} em {id}: fundo {fundo}, o tema pede {Tema.Cor(Tema.Fundo2)}");
                    w.Close();
                }
            }
        }
        finally
        {
            Tema.Aplicar("classico");
        }
        Assert.True(ruins.Count == 0, string.Join("\n", ruins));
    }

    [Theory]
    [InlineData("✖ falhou", Tema.Vermelho)]
    [InlineData("⚠ cuidado", Tema.Amarelo)]
    [InlineData("✔ pronto", Tema.Verde)]
    [InlineData("Gravado", Tema.Azul)]
    public void OAvisoTemACorDaMensagem(string m, string cor) => Assert.Equal(cor, JanelaViva.CorDoAviso(m));

    [Fact]
    public void NenhumaTelaComCorFixa()
    {
        // quem escreve uma cor fixa no XAML escapa do tema: use {tm:C 313244}. Também nos estilos (<Setter Value="#...">).
        // A exceção (DS3, 16/11/2026): o fundo onde a arte aparece (a tela da Pixel Art, a prévia da Capa), com o
        // comentário "cor fixa de propósito" na linha de cima
        string raiz = Path.GetDirectoryName(typeof(TemasTests).Assembly.Location)!;
        while (!File.Exists(Path.Combine(raiz, "Ps1EngineStudio.sln"))) raiz = Path.GetDirectoryName(raiz)!;
        var fora = new List<string>();
        string sep = Path.DirectorySeparatorChar.ToString();
        var corFixa = new Regex("((Foreground|Background|BorderBrush|Stroke|Fill)=\"#[0-9A-Fa-f]{6})|(Property=\"(Foreground|Background|BorderBrush)\" Value=\"#)");
        foreach (string f in Directory.GetFiles(Path.Combine(raiz, "src", "Ps1Engine.Studio"), "*.axaml", SearchOption.AllDirectories))
        {
            if (f.Contains(sep + "bin" + sep) || f.Contains(sep + "bin2" + sep) || f.Contains(sep + "obj" + sep)) continue;
            string[] linhas = File.ReadAllLines(f);
            for (int i = 0; i < linhas.Length; i++)
            {
                if (!corFixa.IsMatch(linhas[i])) continue;
                if (i > 0 && linhas[i - 1].Contains("cor fixa de propósito", StringComparison.Ordinal)) continue;
                fora.Add($"{Path.GetFileName(f)}:{i + 1}");
            }
        }
        Assert.Empty(fora);
    }
}
