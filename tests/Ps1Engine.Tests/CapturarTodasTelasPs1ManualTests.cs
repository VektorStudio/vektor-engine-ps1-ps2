using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Studio;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

[Collection("Studio")]
public sealed class CapturarTodasTelasPs1ManualTests
{
    private static void Pumps(int n = 6)
    {
        for (int i = 0; i < n; i++) Dispatcher.UIThread.RunJobs();
    }

    private sealed record RectMeta(string Texto, string Tipo, double X1, double Y1, double X2, double Y2);

    private static void Capturar(Window w, string pasta, string nome, List<RectMeta>? metasOut = null, double escala = 1.5)
    {
        Pumps(10);
        double bw = w.Bounds.Width > 0 ? w.Bounds.Width : w.Width;
        double bh = w.Bounds.Height > 0 ? w.Bounds.Height : w.Height;
        int pxW = Math.Max(1, (int)Math.Round(bw * escala));
        int pxH = Math.Max(1, (int)Math.Round(bh * escala));
        using var rtb = new Avalonia.Media.Imaging.RenderTargetBitmap(
            new PixelSize(pxW, pxH),
            new Vector(96.0 * escala, 96.0 * escala));
        rtb.Render(w);
        rtb.Save(Path.Combine(pasta, nome + ".png"));

        if (metasOut != null)
        {
            foreach (var v in w.GetVisualDescendants())
            {
                if (!v.IsEffectivelyVisible) continue;
                string? label = null;
                string tipo = "";
                if (v is Button b && b.Bounds.Width > 32 && b.Bounds.Height > 18 && b.Bounds.Width < bw * 0.45)
                {
                    label = b.Content?.ToString();
                    tipo = "button";
                }
                else if (v is TabItem ti && ti.Bounds.Width > 28 && ti.Bounds.Height > 16)
                {
                    label = ti.Header?.ToString();
                    tipo = "tab";
                }
                else if (v is CheckBox cb && cb.Bounds.Width > 28 && cb.Bounds.Height > 14)
                {
                    label = cb.Content?.ToString();
                    tipo = "checkbox";
                }
                if (string.IsNullOrWhiteSpace(label)) continue;
                label = label.Replace("\n", " ").Replace("\r", " ").Trim();
                if (label.Length == 0 || label.Length > 55) continue;
                // Avoid dumping Avalonia class names
                if (label.StartsWith("Avalonia.", StringComparison.Ordinal)) continue;

                var p1 = v.TranslatePoint(new Point(0, 0), w);
                if (p1 == null) continue;
                double x1 = p1.Value.X / bw;
                double y1 = p1.Value.Y / bh;
                double x2 = (p1.Value.X + v.Bounds.Width) / bw;
                double y2 = (p1.Value.Y + v.Bounds.Height) / bh;
                if (x1 < 0 || y1 < 0 || x2 > 1.02 || y2 > 1.02) continue;
                metasOut.Add(new RectMeta(label, tipo, Math.Round(x1, 4), Math.Round(y1, 4), Math.Round(x2, 4), Math.Round(y2, 4)));
            }
            File.WriteAllText(
                Path.Combine(pasta, nome + ".json"),
                JsonSerializer.Serialize(metasOut));
        }
    }

    private static TabItem? SelSub(TabItem? pai, string idOuTrecho)
    {
        if (pai == null) return null;
        TabControl? sub = pai.GetLogicalDescendants().OfType<TabControl>().FirstOrDefault();
        if (sub == null) return null;
        TabItem? alvo = sub.GetLogicalDescendants().OfType<TabItem>().FirstOrDefault(t =>
            string.Equals(t.Name, idOuTrecho, StringComparison.Ordinal) ||
            (t.Header?.ToString() ?? "").Contains(idOuTrecho, StringComparison.Ordinal));
        if (alvo != null)
        {
            sub.SelectedItem = alvo;
            Pumps(6);
        }
        return alvo;
    }

    [AvaloniaFact]
    public void CapturarTodasTelasPs1()
    {
        if (Environment.GetEnvironmentVariable("VEKTOR_CAPTURAR_TUDO") != "1") return;

        string repo = WorkspaceLocator.FindRoot() ?? throw new InvalidOperationException("Repo root ausente.");
        string outDir = Path.Combine(repo, "scratch", "raw_shots_ps1");
        Directory.CreateDirectory(outDir);

        string project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(project, "..", ".."));
        string oldCwd = Directory.GetCurrentDirectory();
        bool prevLite = Program.ModoLite;
        string? prevLiteEnv = Environment.GetEnvironmentVariable("PS1ENGINE_LITE");
        string? prevLiteHome = Environment.GetEnvironmentVariable("PS1ENGINE_LITE_HOME");

        void Shot(Window w, string name)
        {
            var metas = new List<RectMeta>();
            Capturar(w, outDir, name, metas, 1.5);
        }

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
            Pumps(12);

            TabControl? mainTabs = w.FindControl<TabControl>("MainTabControl");
            if (mainTabs != null)
            {
                // 1. ETAPA PROJETO
                var proj = w.FindControl<TabItem>("EtapaProjeto");
                if (proj != null)
                {
                    mainTabs.SelectedItem = proj;
                    SelSub(proj, "ConteudoTab"); Shot(w, "ps1_01_proj_conteudo");
                    SelSub(proj, "Arquivos"); Shot(w, "ps1_02_proj_arquivos");
                    SelSub(proj, "Configurações"); Shot(w, "ps1_03_proj_config");
                    SelSub(proj, "Regras do jogo"); Shot(w, "ps1_04_proj_regras");
                    SelSub(proj, "Aparência"); Shot(w, "ps1_05_proj_aparencia");
                    SelSub(proj, "Sobre e ajuda"); Shot(w, "ps1_06_proj_sobre");
                }

                // 2. ETAPA MODELOS
                var mod = w.FindControl<TabItem>("EtapaModelos");
                if (mod != null)
                {
                    mainTabs.SelectedItem = mod;
                    SelSub(mod, "IaTab"); Shot(w, "ps1_07_mod_ia");
                    SelSub(mod, "SpritesTab"); Shot(w, "ps1_08_mod_sprites");
                    SelSub(mod, "Pixel art"); Shot(w, "ps1_09_mod_pixelart");
                    SelSub(mod, "Ateliê"); Shot(w, "ps1_10_mod_atelie");
                }

                // 3. ETAPA MUNDO
                var mun = w.FindControl<TabItem>("EtapaMundo");
                if (mun != null)
                {
                    mainTabs.SelectedItem = mun;
                    SelSub(mun, "ViewportTab"); Shot(w, "ps1_11_mun_viewport");
                    SelSub(mun, "Grafo"); Shot(w, "ps1_12_mun_grafo");
                    SelSub(mun, "Filme3dTab"); Shot(w, "ps1_13_mun_filme3d");
                    SelSub(mun, "SalaAvancadaTab"); Shot(w, "ps1_14_mun_ceu_mar_luz");
                }

                // 4. ETAPA SOM
                var som = w.FindControl<TabItem>("EtapaSom");
                if (som != null)
                {
                    mainTabs.SelectedItem = som;
                    SelSub(som, "Sons"); Shot(w, "ps1_15_som_sons");
                    SelSub(som, "MusicTab"); Shot(w, "ps1_16_som_musicas");
                    SelSub(som, "CompositorTab"); Shot(w, "ps1_17_som_compositor");
                    SelSub(som, "Editor de som"); Shot(w, "ps1_18_som_editor");
                }

                // 5. ETAPA DIRETOR
                var dir = w.FindControl<TabItem>("EtapaDiretor");
                if (dir != null)
                {
                    mainTabs.SelectedItem = dir;
                    var gd = SelSub(dir, "TabGameDirector");
                    if (gd != null)
                    {
                        SelSub(gd, "DirectorAbaAbertura"); Shot(w, "ps1_19_dir_abertura");
                        SelSub(gd, "DirectorAbaMenu"); Shot(w, "ps1_20_dir_menu");
                        SelSub(gd, "DirectorAbaEstrutura"); Shot(w, "ps1_21_dir_estrutura");
                        SelSub(gd, "DirectorAbaCreditos"); Shot(w, "ps1_22_dir_creditos");
                        SelSub(gd, "DirectorAbaCartao"); Shot(w, "ps1_23_dir_cartao");
                        SelSub(gd, "DirectorAbaRoteiro"); Shot(w, "ps1_24_dir_roteiro");
                    }
                    SelSub(dir, "FontTab"); Shot(w, "ps1_25_dir_fontes");
                    SelSub(dir, "HudEditorTab"); Shot(w, "ps1_26_dir_hud");
                    SelSub(dir, "VideoTab"); Shot(w, "ps1_27_dir_fmv");
                    SelSub(dir, "EditorTab"); Shot(w, "ps1_28_dir_editor_video");
                    SelSub(dir, "Capa e manual"); Shot(w, "ps1_29_dir_capa");
                    SelSub(dir, "Saves do cartão"); Shot(w, "ps1_30_dir_saves");
                }

                // 6. ETAPA LOGICA
                var log = w.FindControl<TabItem>("EtapaLogica");
                if (log != null)
                {
                    mainTabs.SelectedItem = log;
                    SelSub(log, "ScriptsTab"); Shot(w, "ps1_31_log_scripts");
                    SelSub(log, "NosTab"); Shot(w, "ps1_32_log_nos");
                    SelSub(log, "DialogosTab"); Shot(w, "ps1_33_log_dialogos");
                    SelSub(log, "ArsenalRpgTab"); Shot(w, "ps1_34_log_arsenal");
                    SelSub(log, "AiTab"); Shot(w, "ps1_35_log_ia");
                    SelSub(log, "CtlTab"); Shot(w, "ps1_36_log_controles");
                    SelSub(log, "CodeTab"); Shot(w, "ps1_37_log_codigo_c");
                }

                // 7. ETAPA TESTAR E LANCAR
                var tst = w.FindControl<TabItem>("EtapaTestar");
                if (tst != null)
                {
                    mainTabs.SelectedItem = tst;
                    SelSub(tst, "PlayTab"); Shot(w, "ps1_38_tst_jogar");
                    SelSub(tst, "DepuradorTab"); Shot(w, "ps1_39_tst_depurador");
                    SelSub(tst, "Compilar"); Shot(w, "ps1_40_tst_compilar");
                    SelSub(tst, "RegistroTab"); Shot(w, "ps1_41_tst_registro");
                    SelSub(tst, "VramTab"); Shot(w, "ps1_42_tst_vram");
                    SelSub(tst, "VitrineTab"); Shot(w, "ps1_43_tst_vitrine");
                }
            }

            // Modais de configuracoes
            Grid? overlay = w.FindControl<Grid>("SettingsModalOverlay");
            if (overlay != null)
            {
                overlay.IsVisible = true;
                TabControl? mt = overlay.GetLogicalDescendants().OfType<TabControl>().FirstOrDefault();
                if (mt != null)
                {
                    void Aba(string h, string fn)
                    {
                        var t = mt.GetLogicalDescendants().OfType<TabItem>().FirstOrDefault(x => (x.Header?.ToString() ?? "").Contains(h, StringComparison.Ordinal));
                        if (t != null) { mt.SelectedItem = t; Shot(w, fn); }
                    }
                    Aba("Idioma", "ps1_44_cfg_idioma");
                    Aba("Atualizar", "ps1_45_cfg_atualizar");
                    Aba("IAs", "ps1_46_cfg_ias");
                    Aba("Emulador", "ps1_47_cfg_emulador");
                }
                overlay.IsVisible = false;
            }

            w.Close();
            Pumps(4);

            // Laboratorio F7-F10
            var lab = new LaboratorioWindow { Width = 1120, Height = 780 };
            lab.Show();
            Pumps(8);
            var lt = lab.GetLogicalDescendants().OfType<TabControl>().FirstOrDefault();
            if (lt != null)
            {
                void LabAba(string h, string fn)
                {
                    var t = lt.GetLogicalDescendants().OfType<TabItem>().FirstOrDefault(x => (x.Header?.ToString() ?? "").Contains(h, StringComparison.Ordinal));
                    if (t != null) { lt.SelectedItem = t; Shot(lab, fn); }
                }
                LabAba("F7", "ps1_48_lab_f7");
                LabAba("F8", "ps1_49_lab_f8");
                LabAba("F9", "ps1_50_lab_f9");
                LabAba("F10", "ps1_51_lab_f10");
            }
            lab.Close();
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

    [AvaloniaFact]
    public void CapturarExtrasPs1()
    {
        if (Environment.GetEnvironmentVariable("VEKTOR_CAPTURAR_EXTRAS") != "1") return;
        string repo = WorkspaceLocator.FindRoot() ?? throw new InvalidOperationException("Repo root ausente.");
        string outDir = Path.Combine(repo, "scratch", "raw_shots_ps1");
        Directory.CreateDirectory(outDir);
        string project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(project, "..", ".."));
        string oldCwd = Directory.GetCurrentDirectory();
        bool prevLite = Program.ModoLite;
        void Shot(Window w, string name) => Capturar(w, outDir, name, new List<RectMeta>(), 1.5);
        try
        {
            Directory.SetCurrentDirectory(root);
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE", "1");
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE_HOME", Path.Combine(repo, "VektorEngineLite", "PS1"));
            Program.ModoLite = true;
            ProjectContext.SetProject(project);

            var w = new MainWindow { Width = 1280, Height = 800 };
            w.Show(); Pumps(10);
            var mainTabs = w.FindControl<TabControl>("MainTabControl");
            if (mainTabs != null)
            {
                var proj = w.FindControl<TabItem>("EtapaProjeto");
                if (proj != null) { mainTabs.SelectedItem = proj; SelSub(proj, "CockpitPs1Tab"); Shot(w, "ps1_52_proj_cockpit"); }
                var mod = w.FindControl<TabItem>("EtapaModelos");
                if (mod != null) { mainTabs.SelectedItem = mod; SelSub(mod, "EditorPersonagemTab"); Shot(w, "ps1_53_mod_personagem"); }
                var log = w.FindControl<TabItem>("EtapaLogica");
                if (log != null) { mainTabs.SelectedItem = log; SelSub(log, "IaGrafoPs1Tab"); Shot(w, "ps1_54_log_grafo_ia"); }
                var tst = w.FindControl<TabItem>("EtapaTestar");
                if (tst != null) { mainTabs.SelectedItem = tst; SelSub(tst, "FerramentasTab"); Shot(w, "ps1_55_tst_ferramentas"); }
            }
            w.Close(); Pumps(4);

            var diag = new LiteDiagnosticoWindow(false, Path.Combine(repo, "VektorEngineLite", "PS1"), repo) { Width = 1040, Height = 720 };
            diag.Show(); Shot(diag, "ps1_56_diag_lite"); diag.Close(); Pumps(3);

            var man = new Ps1ManuaisWindow(repo) { Width = 1040, Height = 720 };
            man.Show(); Shot(man, "ps1_57_manuais"); man.Close(); Pumps(3);

            var ia = new IaModulosWindow { Width = 1060, Height = 800 };
            ia.Show(); Shot(ia, "ps1_58_ia_modulos");
            if (ia.Content is ScrollViewer sv) { sv.ScrollToEnd(); Shot(ia, "ps1_59_ia_hf"); }
            ia.Close(); Pumps(3);

            var ed2 = new Editor2dWindow(project, false, repo) { Width = 1180, Height = 760 };
            ed2.Show(); Shot(ed2, "ps1_60_editor2d"); ed2.Close(); Pumps(3);

            var pub = new PublicadorFinalWindow(project) { Width = 1060, Height = 740 };
            pub.Show(); Shot(pub, "ps1_61_publicador"); pub.Close(); Pumps(3);

            var par = new ParametrosWindow(project, false) { Width = 980, Height = 720 };
            par.Show(); Shot(par, "ps1_62_parametros"); par.Close(); Pumps(3);

            var reg = new RegrasDoJogoWindow(project) { Width = 980, Height = 700 };
            reg.Show(); Shot(reg, "ps1_63_regras_modal"); reg.Close(); Pumps(3);
        }
        finally
        {
            Program.ModoLite = prevLite;
            Directory.SetCurrentDirectory(oldCwd);
            try { CliContractsTests.DeleteTempProject(project); } catch (IOException) { }
        }
    }

    [AvaloniaFact]
    public void CapturarModaisPs1()
    {
        if (Environment.GetEnvironmentVariable("VEKTOR_CAPTURAR_MODAIS") != "1") return;
        string repo = WorkspaceLocator.FindRoot() ?? throw new InvalidOperationException("Repo root ausente.");
        string outDir = Path.Combine(repo, "scratch", "raw_shots_ps1");
        Directory.CreateDirectory(outDir);
        string project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(project, "..", ".."));
        string oldCwd = Directory.GetCurrentDirectory();
        bool prevLite = Program.ModoLite;
        void Shot(Window w, string name) => Capturar(w, outDir, name, new List<RectMeta>(), 1.5);
        try
        {
            Directory.SetCurrentDirectory(root);
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE", "1");
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE_HOME", Path.Combine(repo, "VektorEngineLite", "PS1"));
            Program.ModoLite = true;
            ProjectContext.SetProject(project);

            // Tela inicial (InicioWindow)
            var ini = new InicioWindow { Width = 1040, Height = 720 };
            ini.Show(); Shot(ini, "ps1_64_inicio"); ini.Close(); Pumps(3);

            // 4 vistas + Acao do objeto no Viewport
            var w = new MainWindow { Width = 1280, Height = 800 };
            w.Show(); Pumps(10);
            var mainTabs = w.FindControl<TabControl>("MainTabControl");
            var mun = w.FindControl<TabItem>("EtapaMundo");
            if (mainTabs != null && mun != null)
            {
                mainTabs.SelectedItem = mun;
                SelSub(mun, "ViewportTab");
                var btn4 = w.FindControl<Button>("BtnVpQuatro");
                btn4?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Pumps(8);
                Shot(w, "ps1_65_4vistas");
                btn4?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Pumps(6);
            }
            var acao = new AcaoObjetoPanel(w);
            var acaoWin = new Window { Title = "Ação do objeto", Content = acao, Width = 620, Height = 560, Background = Avalonia.Media.Brush.Parse("#1E1E2E") };
            acaoWin.Show(); Shot(acaoWin, "ps1_66_acao_objeto"); acaoWin.Close(); Pumps(3);
            w.Close(); Pumps(4);

            // Modais de edicao 3D (UV, Pintura, Folhagem, Material, Perfil)
            var texs = TextureLibrary.Scan(project);
            var sampleTex = texs.FirstOrDefault();
            var cube = Primitives.Cube(1.5f);
            var cena = new SceneDocument();
            cena.AddGroup([new SceneObject { Name = "CaixaExemplo", Mesh = cube }], "Adicionar");

            var uvWin = new UvEditorWindow("CaixaExemplo", cube, sampleTex, null, _ => null, false) { Width = 1100, Height = 740 };
            uvWin.Show(); Shot(uvWin, "ps1_67_uv_editor"); uvWin.Close(); Pumps(3);

            var arte = sampleTex != null && File.Exists(sampleTex.Path) ? PixelArt.FromTim(File.ReadAllBytes(sampleTex.Path)) : PixelArt.New(64, 64, false);
            var pintWin = new PinturaMalhaWindow("CaixaExemplo", cube, arte, _ => null, false) { Width = 1060, Height = 720 };
            pintWin.Show(); Shot(pintWin, "ps1_68_pintura_malha"); pintWin.Close(); Pumps(3);

            var folWin = new FolhagemWindow(false, texs, [], (_, _, _, _) => null) { Width = 980, Height = 700 };
            folWin.Show(); Shot(folWin, "ps1_69_folhagem"); folWin.Close(); Pumps(3);

            var matWin = new MaterialWindow(cena, () => texs, () => { }) { Width = 860, Height = 640 };
            matWin.Show(); Shot(matWin, "ps1_70_material"); matWin.Close(); Pumps(3);

            var perfWin = new PerfilModeloWindow("PS1", "CaixaExemplo", () => cube, () => sampleTex, _ => null) { Width = 880, Height = 660 };
            perfWin.Show(); Shot(perfWin, "ps1_71_perfil_modelo"); perfWin.Close(); Pumps(3);
        }
        finally
        {
            Program.ModoLite = prevLite;
            Directory.SetCurrentDirectory(oldCwd);
            try { CliContractsTests.DeleteTempProject(project); } catch (IOException) { }
        }
    }
}
