using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Ps1Engine.Core.Build;
using Ps1Engine.Studio;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

[Collection("Studio")]
public sealed class CapturarManuaisPs1Tests
{
    private static void Pumps(int n = 4)
    {
        for (int i = 0; i < n; i++) Dispatcher.UIThread.RunJobs();
    }

    private static void SalvarCaptura(Window w, string pasta, string nome, double escala = 2.0)
    {
        Pumps(8);
        double bw = w.Bounds.Width > 0 ? w.Bounds.Width : w.Width;
        double bh = w.Bounds.Height > 0 ? w.Bounds.Height : w.Height;
        int pxW = Math.Max(1, (int)Math.Round(bw * escala));
        int pxH = Math.Max(1, (int)Math.Round(bh * escala));
        using var rtb = new Avalonia.Media.Imaging.RenderTargetBitmap(
            new Avalonia.PixelSize(pxW, pxH),
            new Avalonia.Vector(96.0 * escala, 96.0 * escala));
        rtb.Render(w);
        rtb.Save(Path.Combine(pasta, nome));
    }

    private static void SelecionarSubTab(TabItem pai, string nomeOuTrecho)
    {
        TabControl? sub = pai.GetLogicalDescendants().OfType<TabControl>().FirstOrDefault();
        if (sub == null) return;
        TabItem? alvo = sub.GetLogicalDescendants().OfType<TabItem>().FirstOrDefault(t =>
            string.Equals(t.Name, nomeOuTrecho, StringComparison.Ordinal) ||
            (t.Header?.ToString() ?? "").Contains(nomeOuTrecho, StringComparison.Ordinal));
        if (alvo != null) sub.SelectedItem = alvo;
    }

    [AvaloniaFact]
    public void CapturarTelasPs1EModulosIa()
    {
        if (Environment.GetEnvironmentVariable("VEKTOR_CAPTURAR_MANUAIS") != "1") return;

        string repo = WorkspaceLocator.FindRoot() ?? throw new InvalidOperationException("Repo root ausente.");
        string imgDir = Path.Combine(repo, "docs", "manuais", "imagens");
        Directory.CreateDirectory(imgDir);

        string project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(project, "..", ".."));
        string oldCwd = Directory.GetCurrentDirectory();
        bool prevLite = Program.ModoLite;
        string? prevLiteEnv = Environment.GetEnvironmentVariable("PS1ENGINE_LITE");
        string? prevLiteHome = Environment.GetEnvironmentVariable("PS1ENGINE_LITE_HOME");

        try
        {
            Directory.SetCurrentDirectory(root);
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE", "1");
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE_HOME", Path.Combine(repo, "VektorEngineLite", "PS1"));
            Program.ModoLite = true;
            File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + project + "\n[ProducaoIa]\nia_perfil_hardware = auto\n");
            ProjectContext.SetProject(project);

            var w = new MainWindow { Width = 1280, Height = 800 };
            w.Show();
            Pumps(10);

            TabControl? mainTabs = w.FindControl<TabControl>("MainTabControl");
            if (mainTabs != null)
            {
                TabItem? proj = w.FindControl<TabItem>("EtapaProjeto");
                if (proj != null)
                {
                    mainTabs.SelectedItem = proj;
                    SelecionarSubTab(proj, "Arquivos");
                    SalvarCaptura(w, imgDir, "ps1_projeto_arquivos.png");
                }

                TabItem? modelos = w.FindControl<TabItem>("EtapaModelos");
                if (modelos != null)
                {
                    mainTabs.SelectedItem = modelos;
                    SelecionarSubTab(modelos, "EditorPersonagemTab");
                    SalvarCaptura(w, imgDir, "ps1_modelos_personagem.png");

                    SelecionarSubTab(modelos, "IaTab");
                    SalvarCaptura(w, imgDir, "ps1_modelos_ia.png");

                    SelecionarSubTab(modelos, "Ateliê");
                    SalvarCaptura(w, imgDir, "ps1_modelos_atelie.png");
                }

                TabItem? mundo = w.FindControl<TabItem>("EtapaMundo");
                if (mundo != null)
                {
                    mainTabs.SelectedItem = mundo;
                    SelecionarSubTab(mundo, "ViewportTab");
                    SalvarCaptura(w, imgDir, "ps1_viewport_principal.png");

                    SelecionarSubTab(mundo, "Grafo");
                    SalvarCaptura(w, imgDir, "ps1_mundo_grafo.png");
                }

                TabItem? som = w.FindControl<TabItem>("EtapaSom");
                if (som != null)
                {
                    mainTabs.SelectedItem = som;
                    SelecionarSubTab(som, "CompositorTab");
                    SalvarCaptura(w, imgDir, "ps1_som_compositor.png");
                }

                TabItem? diretor = w.FindControl<TabItem>("EtapaDiretor");
                if (diretor != null)
                {
                    mainTabs.SelectedItem = diretor;
                    SelecionarSubTab(diretor, "TabGameDirector");
                    TabItem? gd = w.FindControl<TabItem>("TabGameDirector");
                    if (gd != null) SelecionarSubTab(gd, "DirectorAbaMenu");
                    SalvarCaptura(w, imgDir, "ps1_diretor_menu.png");
                }

                TabItem? logica = w.FindControl<TabItem>("EtapaLogica");
                if (logica != null)
                {
                    mainTabs.SelectedItem = logica;
                    SelecionarSubTab(logica, "NosTab");
                    SalvarCaptura(w, imgDir, "ps1_logica_nos.png");
                }

                TabItem? testar = w.FindControl<TabItem>("EtapaTestar");
                if (testar != null)
                {
                    mainTabs.SelectedItem = testar;
                    SelecionarSubTab(testar, "PlayTab");
                    SalvarCaptura(w, imgDir, "ps1_jogar_build.png");

                    SelecionarSubTab(testar, "Compilar");
                    SalvarCaptura(w, imgDir, "ps1_testar_disco.png");

                    SelecionarSubTab(testar, "VramTab");
                    SalvarCaptura(w, imgDir, "ps1_mapa_vram.png");
                }
            }

            // Abre Configurações (modal) via OnPreferencesClick / botão de menu
            MenuItem? prefMenu = w.GetLogicalDescendants().OfType<MenuItem>()
                .FirstOrDefault(m => (m.Header?.ToString() ?? "").Contains("Configurações", StringComparison.Ordinal));
            prefMenu?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Pumps(6);

            Grid? overlay = w.FindControl<Grid>("SettingsModalOverlay");
            if (overlay != null)
            {
                overlay.IsVisible = true;
                TabControl? modalTabs = overlay.GetLogicalDescendants().OfType<TabControl>().FirstOrDefault();
                if (modalTabs != null)
                {
                    void IrParaAbaModal(string headerPart)
                    {
                        TabItem? tab = modalTabs.GetLogicalDescendants().OfType<TabItem>()
                            .FirstOrDefault(t => (t.Header?.ToString() ?? "").Contains(headerPart, StringComparison.Ordinal));
                        if (tab != null) modalTabs.SelectedItem = tab;
                    }

                    IrParaAbaModal("IAs");
                    SalvarCaptura(w, imgDir, "ps1_config_ias_hardware.png");

                    IrParaAbaModal("Atualizar");
                    Button? btnPreview = w.FindControl<Button>("BtnEnginePreview");
                    btnPreview?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    SalvarCaptura(w, imgDir, "ps1_config_atualizar_engine.png");
                }
                overlay.IsVisible = false;
            }

            // Captura Modal "Sobre a Engine -> Capacidades, Limitações e Hardware PS1"
            Grid? aboutOverlay = w.FindControl<Grid>("AboutEngineModalOverlay");
            if (aboutOverlay != null)
            {
                aboutOverlay.IsVisible = true;
                TabControl? aboutTabs = aboutOverlay.GetLogicalDescendants().OfType<TabControl>().FirstOrDefault();
                void IrParaAbaSobre(string headerPart)
                {
                    TabItem? tab = aboutTabs?.GetLogicalDescendants().OfType<TabItem>()
                        .FirstOrDefault(t => (t.Header?.ToString() ?? "").Contains(headerPart, StringComparison.Ordinal));
                    if (aboutTabs != null && tab != null) aboutTabs.SelectedItem = tab;
                }

                IrParaAbaSobre("Capacidades");
                SalvarCaptura(w, imgDir, "ps1_sobre_capacidades.png");

                IrParaAbaSobre("Limitações");
                SalvarCaptura(w, imgDir, "ps1_sobre_limitacoes.png");

                IrParaAbaSobre("Hardware PS1");
                SalvarCaptura(w, imgDir, "ps1_config_hardware_ps1.png");
                aboutOverlay.IsVisible = false;
            }
            w.Close();
            Pumps(4);

            // Captura Laboratório do Silício PS1 (F7-F10)
            var labWin = new LaboratorioWindow { Width = 1040, Height = 820 };
            labWin.Show();
            SalvarCaptura(labWin, imgDir, "ps1_laboratorio_f7.png");
            labWin.Close();
            Pumps(4);

            // Captura janela de Módulos de IA (topo e Seção 5 Custom HF)
            var iaWin = new IaModulosWindow { Width = 1040, Height = 820 };
            iaWin.Show();
            SalvarCaptura(iaWin, imgDir, "ia_modulos_gerenciador.png");

            if (iaWin.Content is ScrollViewer sv)
            {
                sv.ScrollToEnd();
                SalvarCaptura(iaWin, imgDir, "ia_modulos_custom_hf.png");
            }
            iaWin.Close();
            Pumps(4);
        }
        finally
        {
            Program.ModoLite = prevLite;
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE", prevLiteEnv);
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE_HOME", prevLiteHome);
            Directory.SetCurrentDirectory(oldCwd);
            try { CliContractsTests.DeleteTempProject(project); } catch (IOException) { }
        }
    }
}
