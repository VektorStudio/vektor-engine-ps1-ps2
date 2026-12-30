using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

[Collection("Ps2")]
public sealed class CapturarManuaisPs2Tests
{
    private static void Pumps(int n = 6)
    {
        for (int i = 0; i < n; i++) Dispatcher.UIThread.RunJobs();
    }

    private static void Salvar(Window w, string pasta, string nome, double escala = 2.0)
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

    private static void SelecionarSubPorHeaderOuNome(TabItem pai, string nomeOuTrecho)
    {
        TabControl? sub = pai.GetLogicalDescendants().OfType<TabControl>().FirstOrDefault();
        if (sub == null) return;
        TabItem? alvo = sub.GetLogicalDescendants().OfType<TabItem>().FirstOrDefault(t =>
            string.Equals(t.Name, nomeOuTrecho, StringComparison.Ordinal) ||
            (t.Header?.ToString() ?? "").Contains(nomeOuTrecho, StringComparison.Ordinal));
        if (alvo != null) sub.SelectedItem = alvo;
    }

    [AvaloniaFact]
    public void CapturarTelasPs2ParaManuais()
    {
        if (Environment.GetEnvironmentVariable("VEKTOR_CAPTURAR_MANUAIS") != "1") return;

        string repo = WorkspaceLocator.FindRoot() ?? throw new InvalidOperationException("Repo root ausente.");
        string imgDir = Path.Combine(repo, "docs", "manuais", "imagens");
        Directory.CreateDirectory(imgDir);

        string demo = Path.Combine(repo, "projects_ps2", "OFarolDaIlhaCinza");
        string projeto = Directory.Exists(demo) ? demo : Path.Combine(repo, "VektorEngineLite", "PS2", "templates", "starter");
        var f = new Ps2Ferramentas(repo);
        bool prevLite = Program.ModoLite;

        try
        {
            Program.ModoLite = true;
            var w = new Ps2Window(projeto, f) { Width = 1280, Height = 820 };
            w.Show();
            Pumps(10);

            TabControl? abas = w.FindControl<TabControl>("Abas");
            if (abas != null)
            {
                TabItem? abaProj = w.FindControl<TabItem>("AbaProjeto");
                if (abaProj != null)
                {
                    abas.SelectedItem = abaProj;
                    SelecionarSubPorHeaderOuNome(abaProj, "AbaEstado");
                    Salvar(w, imgDir, "ps2_projeto_estado.png");

                    SelecionarSubPorHeaderOuNome(abaProj, "Tela e desenho");
                    Salvar(w, imgDir, "ps2_projeto_tela.png");

                    SelecionarSubPorHeaderOuNome(abaProj, "Ferramentas");
                    w.FindControl<Button>("EngineVerBotao")?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    Salvar(w, imgDir, "ps2_projeto_ferramentas.png");
                }

                TabItem? abaMod = w.FindControl<TabItem>("AbaModelos");
                if (abaMod != null)
                {
                    abas.SelectedItem = abaMod;
                    SelecionarSubPorHeaderOuNome(abaMod, "AbaListaModelos");
                    Salvar(w, imgDir, "ps2_modelos_lista.png");

                    SelecionarSubPorHeaderOuNome(abaMod, "AbaCriarIa");
                    Salvar(w, imgDir, "ps2_modelos_ia.png");

                    SelecionarSubPorHeaderOuNome(abaMod, "AbaCaptura");
                    Salvar(w, imgDir, "ps2_modelos_captura.png");
                }

                TabItem? abaMundo = w.FindControl<TabItem>("AbaMundo");
                if (abaMundo != null)
                {
                    abas.SelectedItem = abaMundo;
                    SelecionarSubPorHeaderOuNome(abaMundo, "AbaCena");
                    Salvar(w, imgDir, "ps2_mundo_cena.png");

                    SelecionarSubPorHeaderOuNome(abaMundo, "Terreno");
                    Salvar(w, imgDir, "ps2_mundo_terreno.png");
                }

                TabItem? abaDir = w.FindControl<TabItem>("AbaDiretor");
                if (abaDir != null)
                {
                    abas.SelectedItem = abaDir;
                    SelecionarSubPorHeaderOuNome(abaDir, "AbaCreditosMenu");
                    Salvar(w, imgDir, "ps2_diretor_menu.png");
                }

                TabItem? abaSom = w.FindControl<TabItem>("AbaSom");
                if (abaSom != null)
                {
                    abas.SelectedItem = abaSom;
                    SelecionarSubPorHeaderOuNome(abaSom, "Música");
                    Salvar(w, imgDir, "ps2_som_ia.png");

                    SelecionarSubPorHeaderOuNome(abaSom, "Efeitos e ambiente");
                    Salvar(w, imgDir, "ps2_som_efeitos.png");
                }

                TabItem? abaLogica = w.FindControl<TabItem>("AbaLogica");
                if (abaLogica != null)
                {
                    abas.SelectedItem = abaLogica;
                    SelecionarSubPorHeaderOuNome(abaLogica, "AbaScriptTexto");
                    Salvar(w, imgDir, "ps2_logica_lua.png");
                }

                TabItem? abaTestar = w.FindControl<TabItem>("AbaTestar");
                if (abaTestar != null)
                {
                    abas.SelectedItem = abaTestar;
                    SelecionarSubPorHeaderOuNome(abaTestar, "AbaJogarPs2");
                    Salvar(w, imgDir, "ps2_testar_jogar.png");

                    SelecionarSubPorHeaderOuNome(abaTestar, "AbaHardware");
                    Pumps(10);
                    Thread.Sleep(700);
                    Salvar(w, imgDir, "ps2_hardware_vram.png");

                    SelecionarSubPorHeaderOuNome(abaTestar, "AbaConsole");
                    Salvar(w, imgDir, "ps2_testar_console.png");
                }
            }

            w.Close();
            Pumps(4);

            var labPs2 = new Ps2LaboratorioWindow { Width = 960, Height = 760 };
            labPs2.Show();
            Salvar(labPs2, imgDir, "ps2_laboratorio.png");
            labPs2.Close();
            Pumps(4);
        }
        finally
        {
            Program.ModoLite = prevLite;
        }
    }
}
