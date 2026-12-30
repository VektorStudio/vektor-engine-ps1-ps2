using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Ps1Engine.Studio;
using Ps1Engine.Studio.Temas;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// DSU2 (16/11/2026, docs/ANALISE_UX_STUDIO.md): o trabalho protegido na janela do PS1. Apagar um arquivo ou uma pasta do
/// painel Arquivos e apagar uma sala do grafo perguntam antes (e o arquivo vai para a Lixeira); fechar só pergunta
/// quando há o que gravar; o Ctrl+S grava tudo.
/// </summary>
[Collection("Studio")]
public sealed class StudioProtegeTrabalhoTests
{
    private static (MainWindow w, string projeto, string antes) Abrir()
    {
        string projeto = CliContractsTests.CopyGameProjectToTemp();
        string raiz = Path.GetFullPath(Path.Combine(projeto, "..", ".."));
        string antes = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(raiz);
        File.WriteAllText(Path.Combine(raiz, "config.ini"), "[Project]\nlast_project_path = " + projeto + "\n");
        ProjectContext.SetProject(projeto);
        var w = new MainWindow { Width = 1340, Height = 820 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return (w, projeto, antes);
    }

    private static void Limpar(string projeto, string antes)
    {
        Confirmacao.Perguntar = PerguntaPadrao;
        Lixeira.Mandar = LixeiraPadrao;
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

    private static readonly Func<Avalonia.Controls.Window?, string, string, string, Task<bool>> PerguntaPadrao = Confirmacao.Perguntar;
    private static readonly Func<string, string?> LixeiraPadrao = Lixeira.Mandar;

    [AvaloniaFact]
    public async Task ApagarArquivoPerguntaEMandaParaALixeira()
    {
        var (w, projeto, antes) = Abrir();
        try
        {
            string arq = Path.Combine(projeto, "apagar_teste.txt");
            File.WriteAllText(arq, "x");
            var item = new ProjectTreeItem { Name = "apagar_teste.txt", FullPath = arq };
            var perguntas = new List<string>();
            var mandados = new List<string>();
            Lixeira.Mandar = p =>
            {
                mandados.Add(p);
                File.Delete(p); // a Lixeira de verdade não entra no teste
                return null;
            };

            Confirmacao.Perguntar = (_, titulo, _, _) =>
            {
                perguntas.Add(titulo);
                return Task.FromResult(false);
            };
            Assert.False(await w.ApagarDoProjetoAsync(item));
            Assert.True(File.Exists(arq));
            Assert.Empty(mandados);

            Confirmacao.Perguntar = (_, titulo, _, _) =>
            {
                perguntas.Add(titulo);
                return Task.FromResult(true);
            };
            Assert.True(await w.ApagarDoProjetoAsync(item));
            Assert.Equal([arq], mandados);
            Assert.Equal(["Apagar o arquivo?", "Apagar o arquivo?"], perguntas);
            w.Close();
        }
        finally
        {
            Limpar(projeto, antes);
        }
    }

    [AvaloniaFact]
    public async Task ApagarSalaPerguntaAntes()
    {
        var (w, projeto, antes) = Abrir();
        try
        {
            int salas = w.WorldRooms.Count;
            Assert.True(salas > 0);
            Confirmacao.Perguntar = (_, _, _, _) => Task.FromResult(false);
            Assert.False(await w.ApagarSalaEscolhidaAsync());
            Assert.Equal(salas, w.WorldRooms.Count);

            Confirmacao.Perguntar = (_, _, _, _) => Task.FromResult(true);
            Assert.True(await w.ApagarSalaEscolhidaAsync());
            Assert.Equal(salas - 1, w.WorldRooms.Count);
            w.Close();
        }
        finally
        {
            Limpar(projeto, antes);
        }
    }

    [AvaloniaFact]
    public void FecharSoPerguntaQuandoHaMudanca()
    {
        var (w, projeto, antes) = Abrir();
        try
        {
            // a janela recém-aberta não tem nada para gravar: fecha sem perguntar (antes perguntava sempre)
            Assert.True(!w.HasPendingModifications(), "pendente ao abrir: " + string.Join(", ", w.Pendencias()));
            bool fechou = false;
            w.Closed += (_, _) => fechou = true;

            // mexer na cena marca a mudança, e o fechar pergunta (a janela fica aberta)
            w.Scene.NotifyChanged();
            Assert.True(w.HasPendingModifications());
            w.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.False(fechou);

            // o Ctrl+S grava tudo (a cena avulsa sem objetos não tem o que gravar, mas a mudança some)
            w.RaiseEvent(new KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Key.S, KeyModifiers = KeyModifiers.Control });
            Dispatcher.UIThread.RunJobs();
            w.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.True(fechou, "sem mudança, a janela tinha de fechar sem perguntar");
        }
        finally
        {
            Limpar(projeto, antes);
        }
    }
}
