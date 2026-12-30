using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Studio;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A aba 🧩 Nós da janela do PS1 (item 52c): pôr os nós, ligar arrastando com o mouse, gerar o eventos.ps1s e a IA de
/// um personagem (o compilador confere), o editor de texto da aba 📜 Scripts recarrega, e o aviso quando o texto foi
/// mudado à mão (só substitui com a caixa marcada).
/// </summary>
[Collection("Studio")]
public sealed class NosJanelaTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public NosJanelaTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        try
        {
            CliContractsTests.DeleteTempProject(_project);
        }
        catch (IOException)
        {
        }
    }

    private static void Rodar() => Avalonia.Threading.Dispatcher.UIThread.RunJobs();

    private static NosViewModel Escolher(NosViewModel vm, string tipo)
    {
        vm.TipoEscolhido = vm.Tipos.Single(t => t.Id == tipo);
        return vm;
    }

    [AvaloniaFact]
    public void AAbaNosGeraOsEventosEAIaComOMouseEOsBotoes()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Rodar();
        MainWindow.AbrirAba(w.FindControl<TabItem>("NosTab"));
        Rodar();
        NosPanel panel = w.GetLogicalDescendants().OfType<NosPanel>().Distinct().Single();
        Control Named(string n) => panel.GetLogicalDescendants().OfType<Control>().Distinct().Single(x => x.Name == n);
        var arquivos = (ComboBox)Named("NosArquivo");
        Assert.Contains("📜 Eventos do jogo (eventos.ps1s)", arquivos.ItemsSource!.Cast<string>());
        Assert.Contains("🧠 IA: Cão monstro", arquivos.ItemsSource!.Cast<string>());
        NosViewModel vm = w.NosVm!;
        Assert.Equal(AlvoGrafo.Ps1Eventos, vm.Alvo);

        // um evento e duas ações; a 1ª ação entra sozinha na saída "depois" do evento escolhido
        Escolher(vm, "quando_sinal").Adicionar();
        string ev = vm.SelecionadoId!;
        vm.Campos.Single(c => c.Chave == "n").Valor = "77";
        Escolher(vm, "ligar_flag").Adicionar();
        vm.Campos.Single(c => c.Chave == "flag").Valor = "27";
        vm.SelecionadoId = null;
        Escolher(vm, "som").Adicionar();
        string som = vm.SelecionadoId!;
        string flag = vm.Grafo.Ligacoes.Single(l => l.De == ev).Para;
        Rodar();
        Assert.Contains("quando sinal 77\n  ligar_flag 27\n", vm.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("som SINO", vm.Texto, StringComparison.Ordinal); // ainda solto

        // ligar com o mouse: da bolinha "depois" do ligar_flag até a caixa do som
        NosGrafoControl g = panel.Grafo;
        vm.Mover(som, vm.Grafo.No(flag)!.X + 260, vm.Grafo.No(flag)!.Y + 120);
        Rodar();
        Point de = g.TranslatePoint(g.PontoSaida(vm.Grafo.No(flag)!, GrafoScript.Seguinte), w)!.Value;
        Rect caixa = g.Caixa(vm.Grafo.No(som)!);
        Point para = g.TranslatePoint(caixa.Center, w)!.Value;
        w.MouseDown(de, MouseButton.Left);
        w.MouseMove(new Point((de.X + para.X) / 2, (de.Y + para.Y) / 2));
        w.MouseMove(para);
        w.MouseUp(para, MouseButton.Left);
        Rodar();
        Assert.Contains(vm.Grafo.Ligacoes, l => l.De == flag && l.Saida == GrafoScript.Seguinte && l.Para == som);
        Assert.Contains("  ligar_flag 27\n  som SINO\n", vm.Texto, StringComparison.Ordinal);

        // o botão grava o eventos.ps1s (compilado) e o grafo; a aba 📜 Scripts recarrega
        ((Button)Named("NosGerar")).Command!.Execute(null);
        Rodar();
        Assert.True(vm.Status.StartsWith('✔'), vm.Status);
        string texto = File.ReadAllText(Path.Combine(_project, ScriptCompiler.FileName));
        Assert.Contains("quando sinal 77\n  ligar_flag 27\n  som SINO\n", texto, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(_project, "eventos.nos.json")));
        Assert.Equal(texto, w.ScriptEditorText);
        Assert.Contains("g_ScriptHandlerCount = 1;", File.ReadAllText(Path.Combine(_project, "src", "scripts_data.c")), StringComparison.Ordinal);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "nos_aba_ps1.png"));

        // mudado à mão na aba 📜 Scripts: o editor avisa e só gera por cima com a caixa marcada
        Assert.True(w.SaveScripts(texto + "\nquando sinal 5\n  ligar_flag 3\n"));
        w.ListarNos();
        vm = w.NosVm!;
        Assert.Contains("mudado à mão", vm.Aviso, StringComparison.Ordinal);
        ((Button)Named("NosGerar")).Command!.Execute(null);
        Rodar();
        Assert.True(vm.Status.StartsWith('✖'), vm.Status);
        Assert.Contains("quando sinal 5", File.ReadAllText(Path.Combine(_project, ScriptCompiler.FileName)), StringComparison.Ordinal);
        ((CheckBox)Named("NosSobrescrever")).IsChecked = true;
        Rodar();
        ((Button)Named("NosGerar")).Command!.Execute(null);
        Rodar();
        Assert.True(vm.Status.StartsWith('✔'), vm.Status);
        Assert.DoesNotContain("quando sinal 5", File.ReadAllText(Path.Combine(_project, ScriptCompiler.FileName)), StringComparison.Ordinal);
        Assert.Equal("", vm.Aviso);

        // a IA do personagem: um estado que olha e ataca
        arquivos.SelectedItem = "🧠 IA: Cão monstro";
        Rodar();
        vm = w.NosVm!;
        Assert.Equal(AlvoGrafo.Ps1Ia, vm.Alvo);
        Escolher(vm, "estado").Adicionar();
        Escolher(vm, "olhar_para_jogador").Adicionar();
        Escolher(vm, "atacar").Adicionar();
        ((Button)Named("NosGerar")).Command!.Execute(null);
        Rodar();
        Assert.True(vm.Status.StartsWith('✔'), vm.Status);
        string ia = File.ReadAllText(AiCompiler.PathFor(_project, "Cão monstro"));
        Assert.Contains("personagem \"Cão monstro\"\n\nestado vigiar\n  olhar_para_jogador\n  atacar\n", ia, StringComparison.Ordinal);
        Assert.True(AiCompiler.Compile(ia).Ok);
        Assert.Contains("const uint32_t g_AiProgramCount = 1;", File.ReadAllText(Path.Combine(_project, "src", "ai_data.c")), StringComparison.Ordinal);
        w.Close();
    }

    [AvaloniaFact]
    public void OBotaoLerTrazOTextoMudadoAMaoParaOsNos()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Rodar();
        MainWindow.AbrirAba(w.FindControl<TabItem>("NosTab"));
        Rodar();
        NosPanel panel = w.GetLogicalDescendants().OfType<NosPanel>().Distinct().Single();
        Control Named(string n) => panel.GetLogicalDescendants().OfType<Control>().Distinct().Single(x => x.Name == n);
        string arquivo = Path.Combine(_project, ScriptCompiler.FileName);

        // um eventos.ps1s escrito à mão e nenhum grafo: o botão aparece e monta o grafo com o texto
        string aMao = "# os eventos, à mão\nquando inicio\n  ligar_flag 4   # começo\n  esperar  30\n\nquando sinal 5\n  se_flag 4\n    som SINO\n  fim\n";
        Assert.True(w.SaveScripts(aMao));
        w.ListarNos();
        Rodar();
        NosViewModel vm = w.NosVm!;
        Assert.True(vm.PodeLer);
        Assert.True(Named("NosLerTexto").IsVisible);
        ((Button)Named("NosLerTexto")).Command!.Execute(null);
        Rodar();
        Assert.True(vm.Status.StartsWith('✔'), vm.Status);
        Assert.False(vm.PodeLer);
        Assert.False(Named("NosLerTexto").IsVisible);
        Assert.Contains(vm.Grafo.Nos, n => n.Tipo == "quando_sinal" && n.Valores["n"] == "5");
        Assert.Contains(vm.Grafo.Nos, n => n.Tipo == "se_flag" && n.Valores["flag"] == "4");
        Assert.Contains(vm.Grafo.Nos, n => n.Tipo == CatalogoNos.IdLivre && n.Valores["texto"] == "  esperar  30");
        Assert.True(File.Exists(Path.Combine(_project, "eventos.nos.json")));
        Assert.Equal(aMao, File.ReadAllText(arquivo)); // ler não muda o texto

        // mudar à mão de novo: o aviso oferece o botão; ler e gerar (sem "substituir") guarda a linha nova
        Assert.True(w.SaveScripts(aMao + "  musica 3\n  # nota à mão\n"));
        w.ListarNos();
        Rodar();
        vm = w.NosVm!;
        Assert.Contains("📥", vm.Aviso, StringComparison.Ordinal);
        Assert.True(Named("NosLerTexto").IsVisible);
        ((Button)Named("NosLerTexto")).Command!.Execute(null);
        Rodar();
        Assert.True(vm.Status.StartsWith('✔'), vm.Status);
        Assert.Contains(vm.Grafo.Nos, n => n.Tipo == "musica" && n.Valores["faixa"] == "3");
        ((Button)Named("NosGerar")).Command!.Execute(null);
        Rodar();
        Assert.True(vm.Status.StartsWith('✔'), vm.Status);
        string texto = File.ReadAllText(arquivo);
        Assert.Contains("  esperar  30\n", texto, StringComparison.Ordinal);
        Assert.Contains("  musica 3\n  # nota à mão\n", texto, StringComparison.Ordinal);
        Assert.Contains("  ligar_flag 4   # começo\n", texto, StringComparison.Ordinal);
        Assert.Equal(ScriptCompiler.Compile(aMao + "  musica 3\n").Code, ScriptCompiler.Compile(texto).Code);
        w.Close();
    }
}
