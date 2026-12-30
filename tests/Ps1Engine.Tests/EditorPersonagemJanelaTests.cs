using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A aba 🧍 Editor de personagem na janela do PS1 (item 53): o destino é só o PS1 (as peças rígidas), a demonstração abre
/// no Viewport, a aparência e a cor por faixa entram no histórico (com desfazer) e o "Gravar" põe o personagem em
/// characters/ do projeto, que o CharacterBuilder lê e assa.
/// </summary>
[Collection("Studio")]
public sealed class EditorPersonagemJanelaTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public EditorPersonagemJanelaTests()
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
            // pasta temporária
        }
    }

    [AvaloniaFact]
    public void ThePs1TabEditsTheDemoAndSavesRigidPieces()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var tab = w.FindControl<TabItem>("EditorPersonagemTab");
        Assert.NotNull(tab);
        Assert.Equal("🧍 Editor de personagem", tab!.Header);
        MainWindow.AbrirAba(tab);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        EditorPersonagemPanel painel = w.FindControl<EditorPersonagemPanel>("EditorPersonagemView")!;
        EditorPersonagemViewModel vm = w.EditorVm!;
        Assert.Same(vm, painel.DataContext);
        // no PS1 só o destino do PS1 (nada do PS2 nesta janela)
        Assert.Equal(["Personagem do PS1 (peças rígidas)"], vm.Destinos);
        foreach (string nome in new[] { "EditorViewport", "EditorPedidoBox", "EditorMalhaButton", "EditorTexturaButton", "EditorAplicarButton", "EditorPrenderButton", "EditorGravarButton" })
            Assert.Contains(painel.GetLogicalDescendants().OfType<Control>(), c => c.Name == nome);
        Assert.Contains(vm.Personagens, p => p == "pronto: Humano");

        vm.DemoCommand.Execute(null);
        Assert.NotNull(vm.Atual);
        Assert.Equal(1 + vm.Atual!.Pecas.Count, painel.Viewport!.Scene.Objects.Count); // o corpo e as peças
        Assert.Contains("Cabe: ", vm.Orcamento, StringComparison.Ordinal);
        // a barba e a cor da roupa: dois passos no histórico, o desfazer volta um
        vm.BarbaIndex = Array.IndexOf(Ps1Engine.Core.Producao.Editor.Aparencia.EstilosBarba, "bigode");
        vm.PorBarbaCommand.Execute(null);
        vm.FaixaIndex = vm.Faixas.ToList().IndexOf("Roupa1");
        vm.CorFaixa = "AA2020";
        vm.TrocarCorFaixaCommand.Execute(null);
        Assert.Equal(["abrir", "barba bigode", "a cor da faixa Roupa1"], vm.Passos);
        Assert.True(vm.PodeDesfazer);
        vm.DesfazerCommand.Execute(null);
        Assert.Equal(["abrir", "barba bigode"], vm.Passos);
        vm.RefazerCommand.Execute(null);

        vm.CoresN = 2;
        vm.GravarCommand.Execute(null);
        Assert.StartsWith("No PS1:", vm.Status, StringComparison.Ordinal);
        string arq = CharacterBuilder.FileFor(_project, "heroi_editado");
        Assert.True(File.Exists(arq), vm.Status);
        var (raiz, objs) = CharacterBuilder.Load(arq);
        Assert.Equal(2, raiz.Profile!.Paletas!.Count);
        var probs = new List<string>();
        BakedCharacter b = CharacterBuilder.Bake(objs, raiz, probs);
        Assert.Empty(probs);
        Assert.Contains(b.Parts, p => p.Name == "Mandíbula");
        Assert.NotNull(CharacterBuilder.Tintas(b));
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "editor_personagem_ps1.png"));
        w.Close();
    }
}
