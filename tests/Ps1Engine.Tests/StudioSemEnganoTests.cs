using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// DSU1 (16/11/2026, docs/ANALISE_UX_STUDIO.md): a janela do PS1 sem os controles que enganavam. Saíram o painel
/// Propriedades (sliders de uma entidade que não existia no jogo, com a pilha "Último Snapshot"), o painel "Código C"
/// (um texto fixo), o "Renomear" que não renomeava, os botões que tentavam criar o "MeuJogoPS1" de novo e os itens do
/// menu que pareciam clicáveis; o campo de pasta do Novo projeto, que ninguém lia, virou o texto do destino de verdade.
/// </summary>
[Collection("Studio")]
public sealed class StudioSemEnganoTests
{
    [AvaloniaFact]
    public void AJanelaDoPs1NaoTemControleQueEngana()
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

            // a foto da aba Pipeline (antes e depois)
            TabItem pipeline = w.TodasAsAbas().First(t => (t.Header?.ToString() ?? "").Contains("Compilar e gravar", StringComparison.Ordinal));
            Ps1Engine.Studio.MainWindow.AbrirAba(pipeline); // dentro da etapa Testar e lançar (DSU8)
            Dispatcher.UIThread.RunJobs();
            if (saida != null)
            {
                Directory.CreateDirectory(saida);
                Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)?.Save(Path.Combine(saida, "ps1_pipeline.png"));
            }

            var ruins = new List<string>();
            var todos = w.GetLogicalDescendants().ToList();
            foreach (TabItem t in todos.OfType<TabItem>())
            {
                string h = t.Header?.ToString() ?? "";
                if (h.Contains("Propriedades", StringComparison.Ordinal) || h.Contains("Código C", StringComparison.Ordinal)) ruins.Add("aba " + h);
            }
            foreach (TextBlock tb in todos.OfType<TextBlock>())
            {
                string s = tb.Text ?? "";
                if (s.Contains("8 Passos", StringComparison.Ordinal) || s.Contains("Último Snapshot", StringComparison.Ordinal)) ruins.Add("texto " + s);
            }
            foreach (MenuItem m in todos.OfType<MenuItem>())
            {
                string h = m.Header?.ToString() ?? "";
                if (h.StartsWith("Alvo:", StringComparison.Ordinal) || h.StartsWith("Emulador Padrão:", StringComparison.Ordinal)
                    || h.StartsWith("Toolchain:", StringComparison.Ordinal) || h.Contains("Renomear", StringComparison.Ordinal)) ruins.Add("menu " + h);
            }
            foreach (Button b in todos.OfType<Button>())
            {
                string c = b.Content?.ToString() ?? "";
                if (c.Contains("Gerar Pastas", StringComparison.Ordinal) || c.Contains("Hierarquia 11 Pastas", StringComparison.Ordinal)
                    || c.Contains("Baixar", StringComparison.Ordinal)) ruins.Add("botão " + c);
            }
            if (w.FindControl<TextBox>("ModalNewProjectPathBox") != null) ruins.Add("o campo de pasta que ninguém lia");
            Assert.True(ruins.Count == 0, string.Join("\n", ruins));

            // o destino do Novo projeto acompanha o nome
            TextBox nome = w.FindControl<TextBox>("ModalNewProjectNameBox")!;
            TextBlock destino = w.FindControl<TextBlock>("ModalNewProjectDestText")!;
            nome.Text = "OutroJogo";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("projects/OutroJogo", destino.Text);
            w.Close();
        }
        finally
        {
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
}
