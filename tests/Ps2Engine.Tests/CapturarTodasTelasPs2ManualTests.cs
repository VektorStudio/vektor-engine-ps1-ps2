using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Studio;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

[Collection("Ps2")]
public sealed class CapturarTodasTelasPs2ManualTests
{
    private static void Pumps(int n = 6)
    {
        for (int i = 0; i < n; i++) Dispatcher.UIThread.RunJobs();
    }

    private sealed record RectMeta(string Texto, string Tipo, double X1, double Y1, double X2, double Y2);

    private static void Capturar(Window w, string pasta, string nome, double escala = 1.5)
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

        var metas = new List<RectMeta>();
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
            if (label.Length == 0 || label.Length > 55 || label.StartsWith("Avalonia.", StringComparison.Ordinal)) continue;

            var p1 = v.TranslatePoint(new Point(0, 0), w);
            if (p1 == null) continue;
            double x1 = p1.Value.X / bw;
            double y1 = p1.Value.Y / bh;
            double x2 = (p1.Value.X + v.Bounds.Width) / bw;
            double y2 = (p1.Value.Y + v.Bounds.Height) / bh;
            if (x1 < 0 || y1 < 0 || x2 > 1.02 || y2 > 1.02) continue;
            metas.Add(new RectMeta(label, tipo, Math.Round(x1, 4), Math.Round(y1, 4), Math.Round(x2, 4), Math.Round(y2, 4)));
        }
        File.WriteAllText(
            Path.Combine(pasta, nome + ".json"),
            JsonSerializer.Serialize(metas));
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
    public void CapturarTodasTelasPs2()
    {
        if (Environment.GetEnvironmentVariable("VEKTOR_CAPTURAR_TUDO") != "1") return;

        string repo = WorkspaceLocator.FindRoot() ?? throw new InvalidOperationException("Repo root ausente.");
        string outDir = Path.Combine(repo, "scratch", "raw_shots_ps2");
        Directory.CreateDirectory(outDir);

        string demo = Path.Combine(repo, "projects_ps2", "OFarolDaIlhaCinza");
        string projeto = Directory.Exists(demo) ? demo : Path.Combine(repo, "VektorEngineLite", "PS2", "templates", "starter");
        var f = new Ps2Ferramentas(repo);
        bool prevLite = Program.ModoLite;

        try
        {
            Program.ModoLite = true;
            var w = new Ps2Window(projeto, f) { Width = 1280, Height = 820 };
            w.Show();
            Pumps(12);

            TabControl? abas = w.FindControl<TabControl>("Abas");
            if (abas != null)
            {
                // 1. PROJETO
                var p = w.FindControl<TabItem>("AbaProjeto");
                if (p != null)
                {
                    abas.SelectedItem = p;
                    SelSub(p, "AbaEstado"); Capturar(w, outDir, "ps2_01_proj_estado");
                    SelSub(p, "AbaConteudo"); Capturar(w, outDir, "ps2_02_proj_conteudo");
                    SelSub(p, "Tela e desenho"); Capturar(w, outDir, "ps2_03_proj_tela");
                    SelSub(p, "Jogador e comandos"); Capturar(w, outDir, "ps2_04_proj_jogador");
                    SelSub(p, "Disco, menu e texto"); Capturar(w, outDir, "ps2_05_proj_disco");
                    SelSub(p, "AbaBuildAvancado"); Capturar(w, outDir, "ps2_06_proj_build");
                    SelSub(p, "Ferramentas"); Capturar(w, outDir, "ps2_07_proj_ferramentas");
                }

                // 2. FONTES e CONTROLES
                var fo = w.FindControl<TabItem>("AbaFontes");
                if (fo != null) { abas.SelectedItem = fo; Capturar(w, outDir, "ps2_08_fontes"); }
                var ct = w.FindControl<TabItem>("AbaControles");
                if (ct != null) { abas.SelectedItem = ct; Capturar(w, outDir, "ps2_09_controles"); }

                // 3. MODELOS 3D
                var mo = w.FindControl<TabItem>("AbaModelos");
                if (mo != null)
                {
                    abas.SelectedItem = mo;
                    SelSub(mo, "AbaListaModelos"); Capturar(w, outDir, "ps2_10_mod_lista");
                    SelSub(mo, "AbaCriarOtimizar"); Capturar(w, outDir, "ps2_11_mod_otimizar");
                    SelSub(mo, "AbaCriarIa"); Capturar(w, outDir, "ps2_12_mod_ia");
                    SelSub(mo, "AbaSpritesQuadros"); Capturar(w, outDir, "ps2_13_mod_sprites");
                    SelSub(mo, "AbaAnimacao"); Capturar(w, outDir, "ps2_14_mod_animacao");
                }

                // 4. MUNDO
                var mu = w.FindControl<TabItem>("AbaMundo");
                if (mu != null)
                {
                    abas.SelectedItem = mu;
                    SelSub(mu, "AbaCena"); Capturar(w, outDir, "ps2_15_mun_cena");
                    SelSub(mu, "Terreno"); Capturar(w, outDir, "ps2_16_mun_terreno");
                    SelSub(mu, "Spawns"); Capturar(w, outDir, "ps2_17_mun_spawns");
                    SelSub(mu, "AbaGrafoSalas"); Capturar(w, outDir, "ps2_18_mun_grafo");
                    SelSub(mu, "AbaWorldBake"); Capturar(w, outDir, "ps2_19_mun_worldbake");
                    SelSub(mu, "Sprites no mundo"); Capturar(w, outDir, "ps2_20_mun_sprites");
                }

                // 5. DIRETOR
                var di = w.FindControl<TabItem>("AbaDiretor");
                if (di != null)
                {
                    abas.SelectedItem = di;
                    SelSub(di, "AbaCreditosMenu"); Capturar(w, outDir, "ps2_21_dir_creditos");
                    SelSub(di, "AbaAbertura"); Capturar(w, outDir, "ps2_22_dir_abertura");
                    SelSub(di, "Cinemáticas"); Capturar(w, outDir, "ps2_23_dir_cinematicas");
                    SelSub(di, "AbaFilme3d"); Capturar(w, outDir, "ps2_24_dir_filme3d");
                    SelSub(di, "AbaEditorVideo"); Capturar(w, outDir, "ps2_25_dir_editor_video");
                }

                // 6. SOM
                var so = w.FindControl<TabItem>("AbaSom");
                if (so != null)
                {
                    abas.SelectedItem = so;
                    SelSub(so, "Música"); Capturar(w, outDir, "ps2_26_som_musica");
                    SelSub(so, "AbaSons"); Capturar(w, outDir, "ps2_27_som_sons");
                    SelSub(so, "AbaCompositor"); Capturar(w, outDir, "ps2_28_som_compositor");
                    SelSub(so, "Efeitos e ambiente"); Capturar(w, outDir, "ps2_29_som_efeitos");
                }

                // 7. LOGICA (LUA)
                var lo = w.FindControl<TabItem>("AbaLogica");
                if (lo != null)
                {
                    abas.SelectedItem = lo;
                    SelSub(lo, "AbaCodigoC"); Capturar(w, outDir, "ps2_30_log_codigo_c");
                    SelSub(lo, "AbaScriptTexto"); Capturar(w, outDir, "ps2_31_log_lua");
                    SelSub(lo, "AbaScriptNos"); Capturar(w, outDir, "ps2_32_log_nos");
                    SelSub(lo, "AbaIdiomas"); Capturar(w, outDir, "ps2_33_log_idiomas");
                }

                // 8. TESTAR E LANCAR
                var ts = w.FindControl<TabItem>("AbaTestar");
                if (ts != null)
                {
                    abas.SelectedItem = ts;
                    SelSub(ts, "AbaJogarPs2"); Capturar(w, outDir, "ps2_34_tst_jogar");
                    SelSub(ts, "AbaJogarAqui"); Capturar(w, outDir, "ps2_35_tst_jogar_aqui");
                    SelSub(ts, "AbaHardware"); Pumps(8); Thread.Sleep(400); Capturar(w, outDir, "ps2_36_tst_hardware");
                    SelSub(ts, "AbaConsole"); Capturar(w, outDir, "ps2_37_tst_console");
                    SelSub(ts, "Disco, capa e saves"); Capturar(w, outDir, "ps2_38_tst_disco");
                    SelSub(ts, "AbaCartao"); Capturar(w, outDir, "ps2_39_tst_cartao");
                    SelSub(ts, "AbaVitrine"); Capturar(w, outDir, "ps2_40_tst_vitrine");
                    SelSub(ts, "AbaRede"); Capturar(w, outDir, "ps2_41_tst_rede");
                }
            }

            w.Close();
            Pumps(4);

            var lab = new Ps2LaboratorioWindow { Width = 1040, Height = 780 };
            lab.Show();
            Capturar(lab, outDir, "ps2_42_laboratorio");
            lab.Close();
            Pumps(4);
        }
        finally
        {
            Program.ModoLite = prevLite;
        }
    }

    [AvaloniaFact]
    public void CapturarExtrasPs2()
    {
        if (Environment.GetEnvironmentVariable("VEKTOR_CAPTURAR_EXTRAS") != "1") return;
        string repo = WorkspaceLocator.FindRoot() ?? throw new InvalidOperationException("Repo root ausente.");
        string outDir = Path.Combine(repo, "scratch", "raw_shots_ps2");
        Directory.CreateDirectory(outDir);
        string demo = Path.Combine(repo, "projects_ps2", "OFarolDaIlhaCinza");
        string projeto = Directory.Exists(demo) ? demo : Path.Combine(repo, "VektorEngineLite", "PS2", "templates", "starter");
        var f = new Ps2Ferramentas(repo);
        bool prevLite = Program.ModoLite;
        try
        {
            Program.ModoLite = true;
            var w = new Ps2Window(projeto, f) { Width = 1280, Height = 820 };
            w.Show(); Pumps(10);
            var abas = w.FindControl<TabControl>("Abas");
            if (abas != null)
            {
                var p = w.FindControl<TabItem>("AbaProjeto");
                if (p != null) { abas.SelectedItem = p; SelSub(p, "AbaCockpitPs2"); Capturar(w, outDir, "ps2_43_proj_cockpit"); }
                var mo = w.FindControl<TabItem>("AbaModelos");
                if (mo != null)
                {
                    abas.SelectedItem = mo;
                    SelSub(mo, "AbaEditorPersonagem"); Capturar(w, outDir, "ps2_44_mod_personagem");
                    SelSub(mo, "AbaCaptura"); Capturar(w, outDir, "ps2_45_mod_captura");
                }
                var lo = w.FindControl<TabItem>("AbaLogica");
                if (lo != null)
                {
                    abas.SelectedItem = lo;
                    SelSub(lo, "AbaIaGrafo"); Capturar(w, outDir, "ps2_46_log_ia_grafo");
                    SelSub(lo, "AbaSistemasUniversais"); Capturar(w, outDir, "ps2_47_log_universais");
                }
                var ts = w.FindControl<TabItem>("AbaTestar");
                if (ts != null) { abas.SelectedItem = ts; SelSub(ts, "AbaManuais"); Capturar(w, outDir, "ps2_48_tst_manuais"); }
            }
            w.Close(); Pumps(4);

            var diag = new LiteDiagnosticoWindow(true, Path.Combine(repo, "VektorEngineLite", "PS2"), repo) { Width = 1040, Height = 720 };
            diag.Show(); Capturar(diag, outDir, "ps2_49_diag_lite"); diag.Close(); Pumps(3);

            var ia = new IaModulosWindow { Width = 1060, Height = 800 };
            ia.Show(); Capturar(ia, outDir, "ps2_50_ia_modulos");
            if (ia.Content is ScrollViewer sv) { sv.ScrollToEnd(); Capturar(ia, outDir, "ps2_51_ia_hf"); }
            ia.Close(); Pumps(3);

            var ed2 = new Editor2dWindow(projeto, true, repo) { Width = 1180, Height = 760 };
            ed2.Show(); Capturar(ed2, outDir, "ps2_52_editor2d"); ed2.Close(); Pumps(3);
        }
        finally
        {
            Program.ModoLite = prevLite;
        }
    }

    [AvaloniaFact]
    public void CapturarModaisPs2()
    {
        if (Environment.GetEnvironmentVariable("VEKTOR_CAPTURAR_MODAIS") != "1") return;
        string repo = WorkspaceLocator.FindRoot() ?? throw new InvalidOperationException("Repo root ausente.");
        string outDir = Path.Combine(repo, "scratch", "raw_shots_ps2");
        Directory.CreateDirectory(outDir);
        string demo = Path.Combine(repo, "projects_ps2", "OFarolDaIlhaCinza");
        string projeto = Directory.Exists(demo) ? demo : Path.Combine(repo, "VektorEngineLite", "PS2", "templates", "starter");
        var f = new Ps2Ferramentas(repo);
        bool prevLite = Program.ModoLite;
        try
        {
            Program.ModoLite = true;

            // Tela inicial (InicioWindow)
            var ini = new InicioWindow { Width = 1040, Height = 720 };
            ini.Show(); Capturar(ini, outDir, "ps2_53_inicio"); ini.Close(); Pumps(3);

            // Sub-modos Fundo pre-renderizado e Sala RenderWare na aba Cena
            var w = new Ps2Window(projeto, f) { Width = 1280, Height = 820 };
            w.Show(); Pumps(10);
            var abas = w.FindControl<TabControl>("Abas");
            var mu = w.FindControl<TabItem>("AbaMundo");
            if (abas != null && mu != null)
            {
                abas.SelectedItem = mu;
                SelSub(mu, "AbaCena");
                var cenaPanel = w.FindControl<Ps2CenaPanel>("CenaPanel");
                if (cenaPanel != null)
                {
                    var innerTabs = cenaPanel.GetLogicalDescendants().OfType<TabControl>().FirstOrDefault();
                    if (innerTabs != null)
                    {
                        var tabFundo = cenaPanel.FindControl<TabItem>("AbaFundo");
                        if (tabFundo != null) { innerTabs.SelectedItem = tabFundo; Capturar(w, outDir, "ps2_54_cena_fundo"); }
                        var tabRw = cenaPanel.FindControl<TabItem>("AbaRwSala");
                        if (tabRw != null) { innerTabs.SelectedItem = tabRw; Capturar(w, outDir, "ps2_55_cena_renderware"); }
                    }
                }
            }
            w.Close(); Pumps(4);

            // Ps2PreviaWindow + modais 3D
            string pastaBarril = Path.Combine(projeto, "assets", "ia", "barril");
            if (Directory.Exists(pastaBarril))
            {
                var prev = new Ps2PreviaWindow(projeto, pastaBarril) { Width = 1040, Height = 720 };
                prev.Show(); Capturar(prev, outDir, "ps2_56_previa");
                var uv = prev.EditorUv();
                if (uv != null) { uv.Width = 1080; uv.Height = 720; uv.Show(); Capturar(uv, outDir, "ps2_57_uv_editor"); uv.Close(); Pumps(2); }
                var edM = prev.EditarMalha();
                if (edM != null) { edM.Width = 1080; edM.Height = 720; edM.Show(); Capturar(edM, outDir, "ps2_58_editar_malha"); edM.Close(); Pumps(2); }
                var pint = prev.Pintura();
                if (pint != null) { pint.Width = 1060; pint.Height = 720; pint.Show(); Capturar(pint, outDir, "ps2_59_pintura_malha"); pint.Close(); Pumps(2); }
                prev.Close(); Pumps(3);
            }

            var cube = Primitives.Cube(1.5f);
            var artePs2 = PixelArt.New(64, 64, true);
            var uvPs2 = new UvEditorWindow("barril (PS2)", cube, null, null, _ => null, true) { Width = 1080, Height = 720 };
            uvPs2.Show(); Capturar(uvPs2, outDir, "ps2_57_uv_editor"); uvPs2.Close(); Pumps(2);
            var pintPs2 = new PinturaMalhaWindow("barril (PS2)", cube, artePs2, _ => null, true) { Width = 1060, Height = 720 };
            pintPs2.Show(); Capturar(pintPs2, outDir, "ps2_59_pintura_malha"); pintPs2.Close(); Pumps(2);
            var matPs2 = Ps2MaterialWindow.Abrir(projeto, "barril", cube, () => { });
            if (matPs2 != null) { matPs2.Width = 880; matPs2.Height = 660; matPs2.Show(); Capturar(matPs2, outDir, "ps2_60_material_gs"); matPs2.Close(); Pumps(3); }
        }
        finally
        {
            Program.ModoLite = prevLite;
        }
    }
}
