using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// DSU8 parte c (16/11/2026, docs/ANALISE_UX_STUDIO.md, achado D1): a barra da Cena tinha 40 botões iguais em duas linhas.
/// Agora fica em grupos com nome (Sala, Ferramenta, Malha, Ver, Câmera do jogo, A sala no jogo), e o que se usa menos
/// mora nos menus ▾ (Adicionar, Cena, Exibir, Conferir a sala). O painel do objeto virou seções que abrem e fecham, e a
/// linha do tempo do personagem recolhe. Nenhum botão sumiu: cada um continua na janela, com o mesmo clique.
/// </summary>
[Collection("Studio")]
public sealed class CenaEmGruposTests
{
    private static readonly (string Menu, string[] Itens)[] Menus =
    [
        ("VpMenuAdicionar", ["➕ Adicionar (Shift+A)", "📂 Importar modelo...", "📦 Inserir prefab...", "📚 Biblioteca..."]),
        ("VpMenuCena", ["🗋 Nova cena", "📂 Abrir cena...", "💾 Salvar cena", "📦 Salvar prefab"]),
        ("VpMenuExibir", ["Sólido", "Arame", "Sólido + arame", "Frente (1)", "Direita (3)", "Topo (7)", "Ortográfica (5)", "▦ 4 vistas", "Enquadrar (Home)"]),
        ("VpMenuTestar", ["🧱 Colisão", "🧭 Navegação", "🤖 Robô"]),
    ];

    private static readonly string[] Grupos = ["Sala", "Ferramenta", "Malha", "Ver", "Câmera do jogo", "A sala no jogo"];

    [AvaloniaFact]
    public void ABarraDaCenaFicaEmGruposEOPainelEmSecoes()
    {
        string projeto = CliContractsTests.CopyGameProjectToTemp();
        string raiz = Path.GetFullPath(Path.Combine(projeto, "..", ".."));
        string antes = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(raiz);
        File.WriteAllText(Path.Combine(raiz, "config.ini"), "[Project]\nlast_project_path = " + projeto + "\n");
        ProjectContext.SetProject(projeto);
        try
        {
            var w = new MainWindow { Width = 1340, Height = 820 };
            w.Show();
            Dispatcher.UIThread.RunJobs();

            // os 4 menus, com os itens na ordem, e o item do menu fecha o menu
            foreach ((string nome, string[] itens) in Menus)
            {
                DropDownButton botao = w.FindControl<DropDownButton>(nome)!;
                Flyout menu = (Flyout)botao.Flyout!;
                var achados = ((Control)menu.Content!).GetLogicalDescendants().OfType<Button>().Select(b => b.Content?.ToString() ?? "").ToArray();
                Assert.Equal(itens, achados);
            }
            DropDownButton adicionar = w.FindControl<DropDownButton>("VpMenuAdicionar")!;
            Flyout menuAdicionar = (Flyout)adicionar.Flyout!;
            menuAdicionar.ShowAt(adicionar);
            Dispatcher.UIThread.RunJobs();
            Assert.True(menuAdicionar.IsOpen);
            string? saida = Environment.GetEnvironmentVariable("TEMAS_SAIDA");
            if (saida != null)
            {
                Directory.CreateDirectory(saida);
                Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)?.Save(Path.Combine(saida, "cena_menu_adicionar.png"));
            }
            // o botão "Salvar cena" fica no outro menu; aqui um item que não abre janela: Biblioteca abre diálogo, então
            // o teste usa um clique que só fecha (o evento sobe do item até o painel do menu)
            Button primeiro = ((Control)menuAdicionar.Content!).GetLogicalDescendants().OfType<Button>().First();
            ((Control)menuAdicionar.Content!).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent, primeiro));
            Dispatcher.UIThread.RunJobs();
            Assert.False(menuAdicionar.IsOpen);

            // os botões que ficaram à vista, com o nome de cada grupo
            foreach (string b in new[] { "BtnVpUndo", "BtnVpRedo", "BtnVpToolSelect", "BtnVpToolMove", "BtnVpToolRotate", "BtnVpToolScale",
                         "BtnVpEditMode", "BtnVpSelVert", "BtnVpSelEdge", "BtnVpSelFace", "BtnVpPs1", "BtnVpLuzAssada", "BtnVpGameCamera",
                         "BtnVpCameraTrigger", "BtnVpCameraTriggerSize", "BtnVpAcaoObjeto", "BtnVpAmbientacao", "BtnVpCutscenes" })
            {
                Assert.NotNull(w.FindControl<Button>(b));
            }
            TabItem cena = w.FindControl<TabItem>("ViewportTab")!;
            var grupos = cena.GetLogicalDescendants().OfType<Border>().Where(b => b.Classes.Contains("grupo"))
                .Select(b => b.GetLogicalDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Classes.Contains("rotulo"))?.Text)
                .OfType<string>().ToArray();
            Assert.Equal(Grupos, grupos);

            // o painel do objeto em seções; Exportar e Atalhos começam fechadas
            string[] secoes = ["VpSecaoCena", "VpSecaoObjeto", "VpSecaoJogo", "VpSecaoNumeros", "VpSecaoExportar", "VpSecaoAtalhos"];
            foreach (string s in secoes) Assert.NotNull(w.FindControl<ToggleButton>(s + "Abre"));
            bool Aberta(string s) => w.FindControl<ToggleButton>(s + "Abre")!.IsChecked == true;
            Assert.True(Aberta("VpSecaoObjeto"));
            Assert.False(Aberta("VpSecaoExportar"));
            Assert.False(Aberta("VpSecaoAtalhos"));
            Assert.True(Aberta("VpTimelineSecao"));
            // fechada, a seção esconde o conteúdo; o botão de dentro continua na janela, com o mesmo clique
            Button compilar = w.FindControl<Button>("BtnCompileToTmd")!;
            Assert.False(compilar.IsEffectivelyVisible);
            w.FindControl<ToggleButton>("VpSecaoExportarAbre")!.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(compilar.IsEffectivelyVisible);
            w.FindControl<ToggleButton>("VpSecaoObjetoAbre")!.IsChecked = false;
            Dispatcher.UIThread.RunJobs();
            Assert.False(w.FindControl<TextBox>("VpPosX")!.IsEffectivelyVisible);
            w.FindControl<ToggleButton>("VpSecaoObjetoAbre")!.IsChecked = true;
            w.FindControl<ToggleButton>("VpSecaoExportarAbre")!.IsChecked = false;
            // DSU5 D3 (28/11): a seção "No jogo" (o papel, a colisão, a mistura) só aparece com um objeto escolhido
            StackPanel jogo = w.FindControl<StackPanel>("VpSecaoJogo")!;
            w.Scene.SelectOnly(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(jogo.IsVisible);
            Ps1Engine.Core.Scene.SceneObject obj = w.Scene.Objects.Count > 0 ? w.Scene.Objects[0] : w.Scene.Add(new Ps1Engine.Core.Scene.SceneMesh(), "teste");
            w.Scene.SelectOnly(obj.Id);
            Dispatcher.UIThread.RunJobs();
            Assert.True(jogo.IsVisible);

            if (saida != null)
            {
                Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(w)?.Save(Path.Combine(saida, "cena_grupos.png"));
            }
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
