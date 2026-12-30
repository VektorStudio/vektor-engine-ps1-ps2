using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Assets.Compilers;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio;

/// <summary>
/// MainWindow — Viewport 3D: cena editável (capítulo 2), importação de OBJ/glTF/GLB/FBX/PLY/TMD (capítulo 1),
/// lista de objetos, propriedades, menu de adicionar, arquivo de cena e compilação da cena para TMD.
/// </summary>
public partial class MainWindow
{
    private LoadedModel? _viewportModel;
    private SourceUpAxis _viewportUpAxis = SourceUpAxis.Auto;
    private readonly List<Guid> _lastImportIds = [];
    private readonly List<Guid> _outlinerIds = [];
    private bool _syncingOutliner;
    private string? _scenePath;

    /// <summary>Cena do viewport (a mesma que o <see cref="Viewport3DControl"/> desenha).</summary>
    internal SceneDocument Scene => Viewport3D?.Scene ?? new SceneDocument();

    /// <summary>Último arquivo importado (para testes e para as informações do painel).</summary>
    internal LoadedModel? ViewportModel => _viewportModel;

    private void InitViewport3D()
    {
        if (Viewport3D == null) return;
        Viewport3D.FilesDropped += files =>
        {
            var ok = files.Where(ModelLoader.IsSupported).ToList();
            if (ok.Count == 0) AppendLog("✖ Nenhum arquivo 3D suportado foi solto (use OBJ, glTF/GLB, FBX, PLY ou TMD).");
            foreach (string f in ok) LoadMeshIntoViewport(f);
        };
        Viewport3D.CameraChanged += UpdateViewportButtons;
        Viewport3D.StatusMessage += s => UpdateStatus(s);
        Viewport3D.AddMenuRequested += p => ShowAddMenu(Viewport3D, p);
        Viewport3D.RenameRequested += () => VpObjName?.Focus();
        Viewport3D.FocusModeRequested += () => ToggleViewportFocus();
        Viewport3D.Encaixou += TocarEncaixe;
        Viewport3D.Scene.Changed += OnViewportSceneChanged;
        InitQuatroVistas();
        InitTextureLibrary();
        RefreshBuildProfile();
        RefreshScreenMode();
        RefreshBiosCard();
        InitAnimation();
        InitInspector();
        UpdateViewportButtons();
        OnViewportSceneChanged();
    }

    // DSU8 parte a (16/11/2026): as abas moram dentro das 7 etapas (o MainTabControl tem as etapas; cada etapa, um
    // TabControl com as abas). Quem quer saber a aba aberta ou abrir uma aba usa estes dois, que veem através da etapa.

    /// <summary>A aba aberta agora: a sub-aba escolhida da etapa escolhida (ou a etapa, se ela não tiver sub-abas).</summary>
    internal TabItem? AbaAtual
    {
        get
        {
            if (MainTabControl?.SelectedItem is not TabItem etapa) return null;
            return etapa.Content is TabControl sub && sub.SelectedItem is TabItem aba ? aba : etapa;
        }
    }

    /// <summary>Abre uma aba onde ela estiver: escolhe a etapa e a sub-aba (o mesmo caminho da busca, Ctrl+K).</summary>
    internal static void AbrirAba(TabItem? aba)
    {
        if (aba != null) JanelaViva.IrPara(aba);
    }

    /// <summary>As abas de todas as etapas, na ordem da janela.</summary>
    internal IEnumerable<TabItem> TodasAsAbas()
    {
        if (MainTabControl == null) yield break;
        foreach (object? e in MainTabControl.Items)
        {
            if (e is TabItem etapa && etapa.Content is TabControl sub)
            {
                foreach (object? a in sub.Items)
                {
                    if (a is TabItem aba) yield return aba;
                }
            }
        }
    }

    /// <summary>Abre uma aba pelo começo do título, em qualquer etapa (antes era por número e abria a aba errada).</summary>
    internal void SelectMainTab(string headerStart)
    {
        AbrirAba(TodasAsAbas().FirstOrDefault(t => (t.Header?.ToString() ?? string.Empty).StartsWith(headerStart, StringComparison.Ordinal)));
    }

    internal bool IsViewportTabActive => AbaAtual is { } t && ReferenceEquals(t, ViewportTab);

    /// <summary>
    /// DSU8 parte c: os menus ▾ da barra da Cena (Adicionar, Cena, Exibir, Conferir a sala) fecham sozinhos quando um
    /// item é escolhido, como um menu.
    /// </summary>
    private void LigarMenusDaCena()
    {
        foreach (DropDownButton? botao in new[] { VpMenuAdicionar, VpMenuCena, VpMenuExibir, VpMenuTestar, BtnLaboratorios })
        {
            if (botao?.Flyout is not Flyout menu || menu.Content is not Control itens) continue;
            Flyout fechar = menu;
            itens.AddHandler(Button.ClickEvent, (_, _) => fechar.Hide());
        }
    }

    // ------------------------------------------------------------------ importar

    /// <summary>Importa o arquivo para a cena (cada malha do arquivo vira um objeto). Não grava nada no projeto.</summary>
    internal void LoadMeshIntoViewport(string path)
    {
        LoadedModel model;
        try
        {
            model = ModelLoader.Load(path, _viewportUpAxis);
        }
        catch (Exception ex) when (ex is IOException or FormatException or NotSupportedException or InvalidDataException
                                       or ArgumentException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            AppendLog($"✖ Não foi possível abrir '{Path.GetFileName(path)}': {ex.Message}");
            UpdateStatus("✖ Modelo 3D não aberto", "#F38BA8");
            return;
        }
        // F19 (10/11): a malha bruta (a da IA) limpa antes de entrar na cena: a solda de 0,5 mm, os triângulos sem área e as
        // faces para fora (MalhaLimpa); o que mudou vai para o registro
        foreach (string limpeza in MeshImporter.LimparModelo(model)) AppendLog("🧹 Malha limpa: " + limpeza);
        _viewportModel = model;
        _hasLoadedMesh = true;
        _loadedMeshPath = path;
        _loadedMeshName = Path.GetFileName(path);
        List<SceneObject> added = Scene.AddModel(model, $"Importar {_loadedMeshName}");
        ImportModelTextures(model, added);
        _lastImportIds.Clear();
        _lastImportIds.AddRange(added.Select(a => a.Id));
        ModelReport report = ModelReport.Analyze(model.Meshes);
        if (VpScaleBox != null) VpScaleBox.Text = report.FitsInt16 ? "1" : report.SuggestedScale.ToString("0.###", CultureInfo.InvariantCulture);
        UpdateViewportInfo(); // depois da escala sugerida (antes o painel mostrava o limite com a escala antiga)
        Viewport3D?.FrameAll();
        AbrirAba(ViewportTab);
        AppendLog(string.Create(CultureInfo.InvariantCulture,
            $"📥 Importado para a cena: {_loadedMeshName} ({model.Format}, {model.Meshes.Count} objeto(s), {report.Vertices} vértices, {report.Triangles} triângulos)."));
        foreach (string w in model.Warnings) AppendLog("⚠ " + w);
        foreach (string p in report.Problems) AppendLog("⚠ Limite do PS1: " + p);
        // limite da categoria (o modelo entra como objeto do cenário; um personagem é conferido pelo papel dele)
        string? heavy = null;
        foreach (SceneObject a in added)
        {
            string? w = Ps1Engine.Core.World.AssetCategories.ImportWarning(a.Name, Ps1Engine.Core.World.AssetCategories.Of(a), a.Mesh.Triangles.Count);
            if (w == null) continue;
            AppendLog("⚠ Peso por categoria: " + w);
            heavy ??= w;
        }
        if (heavy != null) UpdateStatus("⚠ Importado, mas pesado: " + heavy, "#F9E2AF");
        else UpdateStatus($"✔ Importado: {_loadedMeshName}");
        RefreshMeshPreviews();
    }

    /// <summary>
    /// As imagens de textura que vieram no modelo (glTF/OBJ) viram texturas do projeto e os objetos passam a usá-las
    /// (com a UV do arquivo). Parte da mesma importação (o desfazer tira tudo junto).
    /// </summary>
    internal int ImportModelTextures(LoadedModel model, List<SceneObject> added)
    {
        var byHash = new Dictionary<string, string>(StringComparer.Ordinal);
        int n = 0;
        for (int i = 0; i < Math.Min(model.Meshes.Count, added.Count); i++)
        {
            if (model.Meshes[i].SourceImage is not { } img) continue;
            string? name;
            try
            {
                name = Ps1Engine.Core.Textures.ModelTextureImport.Import(ProjectContext.ProjectDir, img, byHash);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                AppendLog($"✖ Textura '{img.Name}' do modelo não foi convertida: {ex.Message}");
                continue;
            }
            if (name == null)
            {
                AppendLog($"⚠ A imagem '{img.Name}' do modelo não abriu (use PNG ou JPG): o objeto fica com a cor.");
                continue;
            }
            added[i].Texture = new Ps1Engine.Core.Textures.ObjectTexture(name);
            n++;
        }
        if (n > 0)
        {
            InitTextureLibrary();
            AppendLog($"🧱 {byHash.Count} textura(s) do modelo convertidas para TIM (até {Ps1Engine.Core.Textures.ModelTextureImport.MaxSide}×{Ps1Engine.Core.Textures.ModelTextureImport.MaxSide}) e ligadas a {n} objeto(s), com a UV do arquivo.");
            Viewport3D?.InvalidateVisual();
        }
        return n;
    }

    private void UnloadMeshFromViewport()
    {
        // usado quando o arquivo aberto é apagado pela árvore do projeto: tira da cena os objetos que vieram dele
        Scene.SelectOnly(null, notify: false);
        foreach (Guid id in _lastImportIds) if (Scene.Find(id) != null) Scene.ToggleSelect(id);
        if (Scene.Selected.Count > 0) Scene.DeleteSelected();
        _lastImportIds.Clear();
        _viewportModel = null;
        _hasLoadedMesh = false;
        _loadedMeshPath = string.Empty;
        _loadedMeshName = string.Empty;
        AppendLog("Viewport 3D: objetos do arquivo removidos da cena.");
        RefreshMeshPreviews();
    }

    // ------------------------------------------------------------------ painel: lista de objetos e propriedades

    private bool _viewportPanelsPending;

    /// <summary>
    /// A cena mudou. Durante um arraste (G/R/S, gizmo) a cena avisa a cada movimento do mouse: os painéis em volta
    /// (lista de objetos, propriedades, orçamento da sala...) são atualizados uma vez só, depois que o viewport desenha
    /// o quadro, para o arraste não travar. Fora do arraste, na hora.
    /// </summary>
    private void OnViewportSceneChanged()
    {
        _cenaMudou = true; // DSU2: o fechar pergunta só quando há mudança; gravar ou abrir a cena volta para false
        if (Viewport3D?.Session != null)
        {
            if (_viewportPanelsPending) return;
            _viewportPanelsPending = true;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                _viewportPanelsPending = false;
                RefreshViewportPanels();
            }, Avalonia.Threading.DispatcherPriority.Background);
            return;
        }
        RefreshViewportPanels();
    }

    private void RefreshViewportPanels()
    {
        RefreshOutliner();
        RefreshObjectProperties();
        RefreshInspectorMaterial();
        RefreshUvPanel();
        RefreshObjectKind();
        if (_showColliders) RefreshColliderOverlays(); // as caixas acompanham os objetos que se mexem
        if (_showNav) RefreshNavOverlays();
        RefreshTexturePanel();
        RefreshMeshPanel();
        RefreshTimeline();
        RefreshProfilePanel();
        UpdateViewportInfo();
        UpdateViewportButtons();
        if (_viewportRoomId != null) RefreshRoomBudget();
    }

    private static int Depth(SceneDocument s, SceneObject o)
    {
        int d = 0;
        var seen = new HashSet<Guid>();
        Guid? p = o.ParentId;
        while (p is { } id && seen.Add(id) && s.Find(id) is { } po)
        {
            d++;
            p = po.ParentId;
        }
        return d;
    }

    /// <summary>Ordem da lista: cada pai seguido dos filhos (como o Outliner do Blender).</summary>
    private static List<SceneObject> OutlinerOrder(SceneDocument s)
    {
        var result = new List<SceneObject>();
        void Visit(SceneObject o)
        {
            result.Add(o);
            foreach (SceneObject c in s.Objects.Where(c => c.ParentId == o.Id)) Visit(c);
        }
        foreach (SceneObject root in s.Objects.Where(o => o.ParentId is not { } p || s.Find(p) == null)) Visit(root);
        return result;
    }

    private bool _inOutlinerEvent;

    private void RefreshOutliner()
    {
        if (VpOutliner == null) return;
        if (_inOutlinerEvent)
        {
            // a lista não pode trocar os itens no meio do próprio evento de seleção: refaz logo depois
            Avalonia.Threading.Dispatcher.UIThread.Post(RefreshOutliner);
            return;
        }
        _syncingOutliner = true;
        try
        {
            SceneDocument s = Scene;
            var order = OutlinerOrder(s);
            _outlinerIds.Clear();
            _outlinerIds.AddRange(order.Select(o => o.Id));
            VpOutliner.ItemsSource = order.Select(o =>
                new string(' ', Depth(s, o) * 3) + (Depth(s, o) > 0 ? "└ " : "") + (o.Hidden ? "◌ " : "● ") + o.Name +
                (s.ActiveId == o.Id ? "  (ativo)" : string.Empty)).ToList();
            VpOutliner.SelectedItems?.Clear();
            for (int i = 0; i < order.Count; i++)
            {
                if (s.IsSelected(order[i].Id) && VpOutliner.ItemsSource is List<string> list) VpOutliner.SelectedItems?.Add(list[i]);
            }
        }
        finally
        {
            _syncingOutliner = false;
        }
    }

    private void OnOutlinerSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncingOutliner || VpOutliner == null) return;
        var picked = new List<Guid>();
        if (VpOutliner.ItemsSource is List<string> list && VpOutliner.SelectedItems != null)
        {
            foreach (object? item in VpOutliner.SelectedItems)
            {
                int i = list.IndexOf(item as string ?? string.Empty);
                if (i >= 0 && i < _outlinerIds.Count) picked.Add(_outlinerIds[i]);
            }
        }
        SceneDocument s = Scene;
        _inOutlinerEvent = true;
        try
        {
            ApplyOutlinerSelection(s, picked, e);
        }
        finally
        {
            _inOutlinerEvent = false;
        }
    }

    private void ApplyOutlinerSelection(SceneDocument s, List<Guid> picked, SelectionChangedEventArgs e)
    {
        Guid? clicked = e.AddedItems.Count > 0 && VpOutliner.ItemsSource is List<string> l2 && l2.IndexOf(e.AddedItems[0] as string ?? "") is var k && k >= 0
            ? _outlinerIds[k] : null;
        s.SelectOnly(null, notify: false);
        foreach (Guid g in picked) s.ToggleSelect(g);
        if (clicked is { } c && s.IsSelected(c)) s.ToggleSelect(c); // garante que o clicado é o ativo
        if (clicked is { } c2 && !s.IsSelected(c2)) s.ToggleSelect(c2);
        s.NotifyChanged();
    }

    private void RefreshObjectProperties()
    {
        SceneObject? a = Scene.Active;
        TextBox?[] boxes = [VpObjName, VpPosX, VpPosY, VpPosZ, VpRotX, VpRotY, VpRotZ, VpSclX, VpSclY, VpSclZ];
        foreach (TextBox? b in boxes)
        {
            if (b != null) b.IsEnabled = a != null;
        }
        // DSU5 D3: o painel mostra só o que vale para o que está escolhido (o personagem, a malha e a sala já faziam assim)
        if (VpSecaoJogo != null) VpSecaoJogo.IsVisible = a != null;
        RefreshCameraFixaPanel();
        RefreshTentaculoPanel();
        RefreshFisicaPanel();
        if (a == null)
        {
            foreach (TextBox? b in boxes)
            {
                if (b != null) b.Text = string.Empty;
            }
            if (VpObjParent != null) VpObjParent.Text = "Nenhum objeto ativo: clique num objeto.";
            RefreshRotateBox();
            return;
        }
        static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        if (VpObjName != null && !VpObjName.IsFocused) VpObjName.Text = a.Name;
        void Set(TextBox? b, float v)
        {
            if (b != null && !b.IsFocused) b.Text = F(v);
        }
        Set(VpPosX, a.Position.X);
        Set(VpPosY, a.Position.Y);
        Set(VpPosZ, a.Position.Z);
        Set(VpRotX, a.RotationDegrees.X);
        Set(VpRotY, a.RotationDegrees.Y);
        Set(VpRotZ, a.RotationDegrees.Z);
        RefreshRotateBox();
        Set(VpSclX, a.Scale.X);
        Set(VpSclY, a.Scale.Y);
        Set(VpSclZ, a.Scale.Z);
        if (VpObjParent != null)
        {
            string parent = a.ParentId is { } p && Scene.Find(p) is { } po ? po.Name : "nenhum";
            VpObjParent.Text = $"Pai: {parent} · {a.Mesh.Positions.Count} vértices · {a.Mesh.Triangles.Count} triângulos";
        }
    }

    private static bool TryF(TextBox? b, out float v)
    {
        v = 0;
        return b != null && float.TryParse((b.Text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
    }

    /// <summary>Aplica os valores digitados no painel ao objeto ativo (Enter ou sair do campo). Registra no histórico.</summary>
    internal void ApplyObjectProperties()
    {
        SceneObject? a = Scene.Active;
        if (a == null) return;
        if (!TryF(VpPosX, out float px) || !TryF(VpPosY, out float py) || !TryF(VpPosZ, out float pz) ||
            !TryF(VpRotX, out float rx) || !TryF(VpRotY, out float ry) || !TryF(VpRotZ, out float rz) ||
            !TryF(VpSclX, out float sx) || !TryF(VpSclY, out float sy) || !TryF(VpSclZ, out float sz))
        {
            UpdateStatus("✖ Valor inválido no painel de propriedades (use números, ex.: 1.5).", "#F38BA8");
            RefreshObjectProperties();
            return;
        }
        var pos = new Vector3(px, py, pz);
        var rot = new Vector3(rx, ry, rz);
        var scl = new Vector3(sx, sy, sz);
        string name = (VpObjName?.Text ?? a.Name).Trim();
        if (pos == a.Position && rot == a.RotationDegrees && scl == a.Scale && name == a.Name) return;
        Scene.Checkpoint("Editar propriedades");
        a.Position = pos;
        a.RotationDegrees = rot;
        a.Scale = scl;
        if (name.Length > 0 && name != a.Name) Scene.ApplyName(a, name); // peça de personagem: as trilhas acompanham
        Scene.NotifyChanged();
    }

    private void OnObjectPropertyKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplyObjectProperties();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            RefreshObjectProperties();
            Viewport3D?.Focus();
            e.Handled = true;
        }
    }

    private void OnObjectPropertyLostFocus(object? sender, RoutedEventArgs e) => ApplyObjectProperties();

    // ------------------------------------------------------------------ informações e limites do PS1

    private IEnumerable<SceneMesh> MeshesForExport() =>
        Scene.Selected.Count > 0 ? Scene.BakedMeshes(selectedOnly: true) : Scene.BakedMeshes();

    private void UpdateViewportInfo()
    {
        SceneDocument s = Scene;
        string what = s.Selected.Count > 0 ? $"{s.Selected.Count} selecionado(s)" : "cena inteira";
        if (ActiveMeshBadge != null) ActiveMeshBadge.Text = s.Objects.Count == 0 ? "Cena vazia" : $"Cena: {s.Objects.Count} objeto(s) · {what}";
        var meshes = MeshesForExport().ToList();
        if (VpModelInfo != null)
        {
            if (meshes.Count == 0)
            {
                VpModelInfo.Text = "Importe um arquivo (OBJ, glTF/GLB, FBX, PLY ou TMD), arraste para o viewport ou adicione uma forma (Shift+A).";
            }
            else
            {
                ModelReport r = ModelReport.Analyze(meshes);
                Vector3 sz = r.Size;
                string last = _viewportModel != null ? $"\nÚltimo arquivo: {_loadedMeshName} ({_viewportModel.Format})" : string.Empty;
                VpModelInfo.Text = FormattableString.Invariant(
                    $"Exportar ({what}): {r.Vertices} vértices · {r.Triangles} triângulos\nTamanho: {sz.X:0.##} × {sz.Y:0.##} × {sz.Z:0.##} m (L × A × P)") + last;
            }
        }
        if (VpPs1Report != null)
        {
            if (meshes.Count == 0)
            {
                VpPs1Report.Text = "—";
                VpPs1Report.Foreground = Tema.Pincel("#A6ADC8");
            }
            else
            {
                float scale = ParseViewportScale();
                ModelReport scaled = ModelReport.Analyze(meshes.Select(m => Scaled(m, scale)));
                bool ok = scaled.Problems.Count == 0;
                VpPs1Report.Text = ok
                    ? string.Create(CultureInfo.InvariantCulture, $"✔ Cabe no TMD com a escala {scale:0.###} (coordenadas até {scaled.MaxAbsMeters:0.##} m de ±32 m; 1 m = 1024).")
                    : "✖ " + string.Join("\n✖ ", scaled.Problems);
                VpPs1Report.Foreground = Tema.Pincel(ok ? "#A6E3A1" : "#F38BA8");
            }
        }
        UpdateViewportConsoles();
    }

    // AS2 (16/11/2026): os números da cena contra os limites de cada console (a conta no Core, NumerosDaCena)
    private void UpdateViewportConsoles()
    {
        if (VpConsoles == null) return;
        var objs = Scene.Objects.Where(o => o.Kind != ObjectKind.Camera && o.Mesh.Triangles.Count > 0).ToList();
        if (objs.Count == 0)
        {
            VpConsoles.Text = "—";
            VpConsoles.Foreground = Tema.Pincel("#A6ADC8");
            return;
        }
        var texturas = objs.Select(o => o.Texture?.Name).Where(n => n != null).Distinct()
                           .Select(n => _textureLibrary.FirstOrDefault(t => t.Name == n)).Where(t => t != null)
                           .Select(t => (t!.Width, t.Height, t.Bpp)).ToList();
        var malhas = objs.Select(o => (o.Mesh.Positions.Count, o.Mesh.Triangles.Count, o.Texture != null)).ToList();
        var n1 = Ps1Engine.Core.Producao.NumerosDaCena.Somar(malhas, texturas, false);
        var n2 = Ps1Engine.Core.Producao.NumerosDaCena.Somar(malhas, texturas, true);
        var regras = Ps1Engine.Core.Producao.NumerosDaCena.CompararPs1(n1, 30).Concat(Ps1Engine.Core.Producao.NumerosDaCena.CompararPs2(n2)).ToList();
        VpConsoles.Text = string.Create(CultureInfo.InvariantCulture,
            $"{n1.Objetos} objeto(s) · {n1.Vertices:N0} vértices · {n1.Triangulos:N0} triângulos · {n1.Texturas} textura(s)\n")
            + string.Join("\n", regras.Select(r => r.Texto));
        VpConsoles.Foreground = Tema.Pincel(regras.All(r => r.Ok) ? "#A6E3A1" : "#F9E2AF");
    }

    private static SceneMesh Scaled(SceneMesh m, float scale)
    {
        if (Math.Abs(scale - 1f) < 1e-6f) return m;
        SceneMesh c = m.Clone();
        for (int i = 0; i < c.Positions.Count; i++) c.Positions[i] *= scale;
        return c;
    }

    private float ParseViewportScale()
    {
        string text = (VpScaleBox?.Text ?? "1").Trim().Replace(',', '.');
        return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float s) && s > 0 ? s : 1f;
    }

    // ------------------------------------------------------------------ barra de ferramentas

    private static readonly IBrush MarkOnBack = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#89B4FA"));
    private static readonly IBrush MarkOffBack = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#313244"));
    private static readonly IBrush MarkOnFore = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#11111B"));
    private static readonly IBrush MarkOffFore = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse("#CDD6F4"));

    private void UpdateViewportButtons()
    {
        if (Viewport3D == null) return;
        // chamado a cada movimento da câmera: só troca a cor do botão que mudou de estado (trocar sempre redesenhava a barra)
        static void Mark(Button? b, bool on)
        {
            if (b == null || (b.Tag is bool was && was == on)) return;
            b.Tag = on;
            b.Background = on ? MarkOnBack : MarkOffBack;
            b.Foreground = on ? MarkOnFore : MarkOffFore;
        }
        Mark(BtnVpSolid, Viewport3D.Shading == ViewportShading.Solid);
        Mark(BtnVpWire, Viewport3D.Shading == ViewportShading.Wireframe);
        Mark(BtnVpSolidWire, Viewport3D.Shading == ViewportShading.SolidWire);
        Mark(BtnVpPs1, Viewport3D.Ps1Preview);
        Mark(BtnVpCrt, Viewport3D.FiltroCrt);
        Mark(BtnVpPintarVertice, Viewport3D.PinturaVerticeAtiva);
        Mark(BtnVpPintarModo, !Viewport3D.PincelVerticeAo);
        Mark(BtnVpOrtho, Viewport3D.Camera.Orthographic);
        Mark(BtnVpToolSelect, Viewport3D.Tool == ViewportTool.Select);
        Mark(BtnVpToolMove, Viewport3D.Tool == ViewportTool.Move);
        Mark(BtnVpToolRotate, Viewport3D.Tool == ViewportTool.Rotate);
        Mark(BtnVpToolScale, Viewport3D.Tool == ViewportTool.Scale);
        Mark(BtnVpEditMode, Viewport3D.Scene.Edit != null);
        Mark(BtnVpSelVert, Viewport3D.Scene.Edit is { Mode: MeshSelectMode.Vertex });
        Mark(BtnVpSelFace, Viewport3D.Scene.Edit is { Mode: MeshSelectMode.Face });
        Mark(BtnVpSelEdge, Viewport3D.Scene.Edit is { Mode: MeshSelectMode.Edge });
        if (BtnVpSelEdge != null) BtnVpSelEdge.IsEnabled = Viewport3D.Scene.Edit != null;
        if (BtnVpSelVert != null) BtnVpSelVert.IsEnabled = Viewport3D.Scene.Edit != null;
        if (BtnVpSelFace != null) BtnVpSelFace.IsEnabled = Viewport3D.Scene.Edit != null;
        if (BtnVpUndo != null) BtnVpUndo.IsEnabled = Viewport3D.Scene.CanUndo;
        if (BtnVpRedo != null) BtnVpRedo.IsEnabled = Viewport3D.Scene.CanRedo;
        Mark(BtnVpQuatro, QuatroVistasLigada);
        Mark(BtnVpFoco, _viewportFocusMode);
        Mark(BtnVpAtivos, VpAssetDrawer?.IsVisible == true);
        Mark(BtnVpRaioXPreRender, Viewport3D.ModoRaioXPreRender);
        Mark(BtnVpOverlayLabels, Viewport3D.ShowOverlayLabels);
        UpdateInspector();
    }

    private bool _viewportFocusMode;

    /// <summary>Alterna o Modo Foco (Ctrl+Espaço): recolhe inspetor, painel lateral e linha do tempo para dar tela cheia ao 3D.</summary>
    internal bool ToggleViewportFocus()
    {
        _viewportFocusMode = !_viewportFocusMode;
        if (VpInspector != null) VpInspector.IsVisible = !_viewportFocusMode;
        if (VpRightPanel != null) VpRightPanel.IsVisible = !_viewportFocusMode;
        if (VpMainGrid != null && VpMainGrid.ColumnDefinitions.Count >= 2)
            VpMainGrid.ColumnDefinitions[1].Width = _viewportFocusMode ? new GridLength(0) : new GridLength(300);
        if (_viewportFocusMode && VpTimelineSecaoAbre != null) VpTimelineSecaoAbre.IsChecked = false;
        UpdateViewportButtons();
        UpdateStatus(_viewportFocusMode ? "⛶ Modo Foco ligado (Ctrl+Espaço ou clique de novo para voltar os painéis)." : "Modo Foco desligado.");
        return _viewportFocusMode;
    }

    private void OnToggleViewportFocusClick(object? sender, RoutedEventArgs e) => ToggleViewportFocus();

    private void OnToggleOverlayLabelsClick(object? sender, RoutedEventArgs e)
    {
        if (Viewport3D == null) return;
        Viewport3D.ShowOverlayLabels = !Viewport3D.ShowOverlayLabels;
        Viewport3D.InvalidateVisual();
        UpdateViewportButtons();
        UpdateStatus(Viewport3D.ShowOverlayLabels ? "🏷 Rótulos de overlay visíveis." : "🏷 Rótulos de overlay ocultos (as caixas tracejadas continuam visíveis).");
    }

    private void SetViewportShading(ViewportShading s)
    {
        if (Viewport3D == null) return;
        Viewport3D.Shading = s;
        Viewport3D.InvalidateVisual();
        UpdateViewportButtons();
    }

    private void SetViewportTool(ViewportTool t)
    {
        if (Viewport3D == null) return;
        Viewport3D.Tool = t;
        Viewport3D.InvalidateVisual();
        UpdateViewportButtons();
        Viewport3D.Focus();
    }

    private void OnViewportSolidClick(object? sender, RoutedEventArgs e) => SetViewportShading(ViewportShading.Solid);

    private void OnViewportWireClick(object? sender, RoutedEventArgs e) => SetViewportShading(ViewportShading.Wireframe);

    private void OnViewportSolidWireClick(object? sender, RoutedEventArgs e) => SetViewportShading(ViewportShading.SolidWire);

    private void OnViewportToolSelectClick(object? sender, RoutedEventArgs e) => SetViewportTool(ViewportTool.Select);

    private void OnViewportToolMoveClick(object? sender, RoutedEventArgs e) => SetViewportTool(ViewportTool.Move);

    private void OnViewportToolRotateClick(object? sender, RoutedEventArgs e) => SetViewportTool(ViewportTool.Rotate);

    private void OnViewportToolScaleClick(object? sender, RoutedEventArgs e) => SetViewportTool(ViewportTool.Scale);

    private void OnViewportPs1PreviewClick(object? sender, RoutedEventArgs e)
    {
        if (Viewport3D == null) return;
        Viewport3D.Ps1Preview = !Viewport3D.Ps1Preview;
        Viewport3D.InvalidateVisual();
        UpdateViewportButtons();
    }

    private void OnViewportCrtClick(object? sender, RoutedEventArgs e)
    {
        if (Viewport3D == null) return;
        Viewport3D.FiltroCrt = !Viewport3D.FiltroCrt;
        Viewport3D.InvalidateVisual();
        UpdateViewportButtons();
        UpdateStatus(Viewport3D.FiltroCrt ? "📺 Filtro CRT ligado (scanlines + sangria composta)." : "Filtro CRT desligado.");
    }

    /// <summary>
    /// A5: a luz assada da sala aberta na Prévia PS1 (a mesma conta do build, em segundo plano). Clique de novo: desliga.
    /// Os números (os de rooms.json "luzAssada", ou os padrões) e a luz da sala (rooms.json) são os do jogo.
    /// </summary>
    private async void OnViewportLuzAssadaClick(object? sender, RoutedEventArgs e)
    {
        if (Viewport3D == null) return;
        if (Viewport3D.LuzAssada != null)
        {
            Viewport3D.LuzAssada = null;
            Viewport3D.InvalidateVisual();
            UpdateStatus("Luz assada da prévia desligada: a luz da sala de sempre.");
            return;
        }
        string proj = ProjectContext.ProjectDir;
        var luz = Viewport3D.RoomLight;
        Ps1Engine.Core.Luz.LuzAssadaParametros par = Ps1Engine.Core.Luz.LuzAssadaParametros.Padrao;
        try
        {
            string mundo = Path.Combine(proj, Ps1Engine.Core.World.WorldFile.FileName);
            if (File.Exists(mundo) && Ps1Engine.Core.World.WorldFile.Load(mundo).LuzAssada.Parametros() is { } p && p.Validar().Count == 0) par = p;
        }
        catch (IOException)
        {
            // sem rooms.json legível: os números padrão
        }
        catch (InvalidDataException)
        {
            // o mesmo caso acima
        }
        catch (System.Text.Json.JsonException)
        {
            // o mesmo caso acima
        }
        var cenario = Scene.BakedMeshes(kind: ObjectKind.Scenery).ToList();
        var biblioteca = Ps1Engine.Core.Textures.TextureLibrary.Scan(proj).ToDictionary(t => t.Name, StringComparer.Ordinal);
        UpdateStatus($"Calculando a luz assada da sala ({cenario.Sum(m => m.Triangles.Count)} triângulos)...");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Ps1Engine.Core.Luz.LuzAssadaPrevia previa = await Task.Run(() => new Ps1Engine.Core.Luz.LuzAssadaPrevia(cenario,
            t => biblioteca.TryGetValue(t.Name, out var e) ? Ps1Engine.Core.Textures.TexturePlan.MeanColor(t.Variante == 0 ? e.Argb : Ps1Engine.Core.Textures.TexturePlan.ArgbDaLinha(e.Path, t.Variante)) : null,
            luz, par));
        Viewport3D.LuzAssada = previa;
        Viewport3D.Ps1Preview = true;
        Viewport3D.InvalidateVisual();
        UpdateViewportButtons();
        UpdateStatus(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"Luz assada na Prévia PS1: {previa.Cantos} cantos em {sw.Elapsed.TotalSeconds:0.0} s; luz média {previa.Resultado.Media:0.00}, máxima {previa.Resultado.Maximo:0.00}. Clique de novo para desligar."));
    }

    private void OnViewportFrontClick(object? sender, RoutedEventArgs e) => Viewport3D?.SetView(ViewPreset.Front);

    private void OnViewportRightClick(object? sender, RoutedEventArgs e) => Viewport3D?.SetView(ViewPreset.Right);

    private void OnViewportTopClick(object? sender, RoutedEventArgs e) => Viewport3D?.SetView(ViewPreset.Top);

    private void OnViewportOrthoClick(object? sender, RoutedEventArgs e) => Viewport3D?.ToggleOrthographic();

    private void OnViewportFrameClick(object? sender, RoutedEventArgs e) => Viewport3D?.FrameAll();

    internal void ViewportSceneUndo() => UpdateStatus(Scene.Undo() is { } u ? $"Desfeito: {u}" : "Nada para desfazer na cena.");

    internal void ViewportSceneRedo() => UpdateStatus(Scene.Redo() is { } r ? $"Refeito: {r}" : "Nada para refazer na cena.");

    private void OnViewportUndoSceneClick(object? sender, RoutedEventArgs e) => ViewportSceneUndo();

    private void OnViewportRedoSceneClick(object? sender, RoutedEventArgs e) => ViewportSceneRedo();

    private void OnViewportDuplicateClick(object? sender, RoutedEventArgs e)
    {
        int n = Scene.DuplicateSelected().Count;
        UpdateStatus(n > 0 ? $"{n} objeto(s) duplicado(s) (use G para mover)." : "Nada selecionado para duplicar.");
    }

    private void OnViewportDeleteClick(object? sender, RoutedEventArgs e)
    {
        int n = Scene.DeleteSelected();
        UpdateStatus(n > 0 ? $"{n} objeto(s) apagado(s)." : "Nada selecionado para apagar.");
    }

    /// <summary>Menu "Adicionar" (Shift+A no Blender): primitivas de baixa contagem de polígonos.</summary>
    private void ShowAddMenu(Control anchor, Point? at = null)
    {
        var menu = new ContextMenu();
        foreach (string name in Primitives.Names)
        {
            var item = new MenuItem { Header = name };
            item.Click += (_, _) => AddPrimitive(name);
            menu.Items.Add(item);
        }
        // objetos prontos de cenário, por grupo (leves, sem textura: a textura entra pelo painel)
        var props = new MenuItem { Header = "🏠 Objetos prontos" };
        foreach (var group in Props.All.GroupBy(p => p.Group))
        {
            var g = new MenuItem { Header = group.Key };
            foreach (var (name, _, size) in group)
            {
                var item = new MenuItem { Header = $"{name} ({size})" };
                item.Click += (_, _) => AddProp(name);
                g.Items.Add(item);
            }
            props.Items.Add(g);
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(props);
        var organicos = new MenuItem { Header = "🧬 Blocos orgânicos (humano / monstro / animal)" };
        foreach (string nome in BlocosOrganicos.Nomes)
        {
            var item = new MenuItem { Header = nome };
            item.Click += (_, _) => AddOrganicBlock(nome);
            organicos.Items.Add(item);
        }
        organicos.Items.Add(new Separator());
        var bh = new MenuItem { Header = "🧍 Base Humana Orgânica (16 peças articuladas)" };
        bh.Click += (_, _) => AddOrganicBase(criatura: false);
        organicos.Items.Add(bh);
        var bc = new MenuItem { Header = "🐾 Base Monstro / Animal Orgânico (13 peças)" };
        bc.Click += (_, _) => AddOrganicBase(criatura: true);
        organicos.Items.Add(bc);
        menu.Items.Add(organicos);
        var folhagem = new MenuItem { Header = "🌿 Folhagem..." };
        folhagem.Click += (_, _) => AbrirFolhagem().Show(this);
        menu.Items.Add(folhagem);
        menu.Items.Add(new Separator());
        AddCharacterMenuItems(menu);
        menu.Items.Add(new Separator());
        var walkMenu = new MenuItem { Header = "🗺 Walkmesh / Pré-render" };
        void AddW(string rotulo, string nomeObj, Ps1Engine.Core.World.CollisionMode modo, ObjectKind kind = ObjectKind.Scenery)
        {
            var mi = new MenuItem { Header = rotulo };
            mi.Click += (_, _) => AddWalkmeshBlock(nomeObj, modo, kind);
            walkMenu.Items.Add(mi);
        }
        AddW("🟩 Piso invisível (walkmesh)", "PisoInvisivel", Ps1Engine.Core.World.CollisionMode.SoChao);
        AddW("🟪 Escada / Rampa invisível", "EscadaRampaInvisivel", Ps1Engine.Core.World.CollisionMode.EscadaRampaInvisivel);
        AddW("🟧 Impedimento / Barreira invisível", "ImpedimentoInvisivel", Ps1Engine.Core.World.CollisionMode.ImpedimentoInvisivel);
        AddW("🟥 Zona de queda / Abismo", "ZonaQueda", Ps1Engine.Core.World.CollisionMode.ZonaQueda);
        AddW("🟢 Oclusor 3D Pré-Render (esconder atrás)", "OclusorPreRender", Ps1Engine.Core.World.CollisionMode.OclusorPreRender);
        walkMenu.Items.Add(new Separator());
        var tentMenu = new MenuItem { Header = "🐙 Tentáculo / Cadeia Procedural (Morpha)" };
        void AddT(string rotulo, Func<TentaculoConfig> fab)
        {
            var mi = new MenuItem { Header = rotulo };
            mi.Click += (_, _) => AddTentaculo(fab());
            tentMenu.Items.Add(mi);
        }
        AddT("💧 Tentáculo de Água (Morpha)", TentaculoConfig.PresetAguaMorpha);
        AddT("🐙 Tentáculo de Monstro", TentaculoConfig.PresetMonstroTentaculo);
        AddT("🐍 Cobra / Cauda", TentaculoConfig.PresetCobraCauda);
        AddT("🌿 Cipó / Raiz", TentaculoConfig.PresetCipoPlanta);
        AddT("⛓ Corrente / Chicote", TentaculoConfig.PresetChicoteCorrente);
        walkMenu.Items.Add(tentMenu);
        var physMenu = new MenuItem { Header = "⚙️ Física Interativa (Caixa / Plataforma / Escada / Água)" };
        void AddF(string rotulo, Func<FisicaObjetoConfig> fab)
        {
            var mi = new MenuItem { Header = rotulo };
            mi.Click += (_, _) => AddFisicaObjeto(fab());
            physMenu.Items.Add(mi);
        }
        AddF("📦 Caixa Empurrável (com placa)", FisicaObjetoConfig.PresetCaixa);
        AddF("🛗 Plataforma Móvel / Elevador", FisicaObjetoConfig.PresetPlataforma);
        AddF("🪜 Escada Vertical (climb)", FisicaObjetoConfig.PresetEscada);
        AddF("🌊 Volume de Água (nado / O2)", FisicaObjetoConfig.PresetAgua);
        walkMenu.Items.Add(physMenu);
        walkMenu.Items.Add(new Separator());
        AddW("🗿 Objeto 3D sólido sobre fundo", "Objeto3DFundo", Ps1Engine.Core.World.CollisionMode.Solido, ObjectKind.Entity);
        var cam = new MenuItem { Header = "🎥 Câmera do jogo (no ponto de vista atual)" };
        cam.Click += (_, _) => AddGameCameraFromView();
        walkMenu.Items.Add(cam);
        var link = new MenuItem { Header = "🔗 Nova passagem (Estrada / Caminho → nova sala)" };
        link.Click += (_, _) => ConnectRoomFromViewport(null, Ps1Engine.Core.World.WorldPortalDef.TransitionPassagem, bidirectional: true);
        walkMenu.Items.Add(link);
        menu.Items.Add(walkMenu);
        menu.Open(anchor);
    }

    internal SceneObject AddWalkmeshBlock(string name, Ps1Engine.Core.World.CollisionMode collision, ObjectKind kind = ObjectKind.Scenery)
    {
        Vector3 at = Viewport3D?.Camera.Target ?? Vector3.Zero;
        at.Y = collision == Ps1Engine.Core.World.CollisionMode.ZonaQueda ? 0f : at.Y;
        SceneMesh mesh = collision switch
        {
            Ps1Engine.Core.World.CollisionMode.SoChao => Primitives.Plane(3f),
            Ps1Engine.Core.World.CollisionMode.EscadaRampaInvisivel => Props.Create("Rampa"),
            _ => Primitives.Cube(1f),
        };
        SceneObject o = Scene.Add(mesh, name, at, kind);
        if (collision == Ps1Engine.Core.World.CollisionMode.ZonaQueda)
            o.Scale = new Vector3(2.5f, 0.2f, 2.5f);
        else if (collision == Ps1Engine.Core.World.CollisionMode.ImpedimentoInvisivel)
            o.Scale = new Vector3(0.3f, 2.0f, 3.0f);
        else if (collision == Ps1Engine.Core.World.CollisionMode.OclusorPreRender)
            o.Scale = new Vector3(1.2f, 2.0f, 1.2f);
        o.Collision = collision;
        Scene.NotifyChanged();
        UpdateStatus($"Adicionado bloco '{name}' ({collision}): invisível no TMD se walkmesh; use G/S/R para ajustar.");
        Viewport3D?.Focus();
        return o;
    }

    /// <summary>Adiciona uma primitiva no alvo da câmera (como o cursor 3D do Blender no centro da vista).</summary>
    internal SceneObject AddPrimitive(string name)
    {
        Vector3 at = Viewport3D?.Camera.Target ?? Vector3.Zero;
        SceneObject o = Scene.Add(Primitives.Create(name), name, at, name == "Câmera" ? ObjectKind.Camera : ObjectKind.Scenery);
        UpdateStatus($"Adicionado: {o.Name} ({o.Mesh.Triangles.Count} triângulos)");
        Viewport3D?.Focus();
        return o;
    }

    /// <summary>Adiciona um bloco orgânico (cápsula, torso, cabeça, membro afunilado, mão/pata, cauda...) no alvo da câmera.</summary>
    internal SceneObject AddOrganicBlock(string name)
    {
        Vector3 at = Viewport3D?.Camera.Target ?? Vector3.Zero;
        SceneObject o = Scene.Add(BlocosOrganicos.Criar(name), name, at, ObjectKind.Scenery);
        UpdateStatus($"Adicionado bloco orgânico: {o.Name} ({o.Mesh.Triangles.Count} triângulos).");
        Viewport3D?.Focus();
        return o;
    }

    /// <summary>Adiciona uma base articulada orgânica (Humana ou Criatura) já pronta para modelar, puxar e animar.</summary>
    internal SceneObject AddOrganicBase(bool criatura)
    {
        InitAnimation();
        Vector3 at = Viewport3D?.Camera.Target ?? Vector3.Zero;
        at.Y = 0;
        List<SceneObject> objs = criatura ? BlocosOrganicos.BaseCriaturaOrganica(at) : BlocosOrganicos.BaseHumanaOrganica(at);
        Scene.AddGroup(objs, criatura ? "Adicionar Criatura Orgânica" : "Adicionar Humano Orgânico");
        _animClipIndex = 0;
        _animFrame = 0;
        int tris = objs.Sum(o => o.Mesh.Triangles.Count);
        UpdateStatus($"🧬 '{objs[0].Name}' adicionado ({objs.Count} peças orgânicas, {tris} triângulos). Tab edita qualquer peça; E/O/Alt+S esculpe.");
        RefreshTimeline();
        return objs[0];
    }

    /// <summary>Adiciona um objeto pronto no chão (Y = 0), embaixo do alvo da câmera, como cenário.</summary>
    internal SceneObject AddProp(string name)
    {
        Vector3 at = Viewport3D?.Camera.Target ?? Vector3.Zero;
        SceneObject o = Scene.Add(Props.Create(name), name, new Vector3(at.X, 0, at.Z), ObjectKind.Scenery);
        if (Props.IsFloor(name)) o.Collision = Ps1Engine.Core.World.CollisionMode.Piso; // degraus, rampa, plataforma, laje: sobe em cima
        Scene.SelectOnly(o.Id);
        UpdateStatus($"Adicionado: {o.Name} ({o.Mesh.Triangles.Count} triângulos). Para pôr textura, use o painel Textura.");
        Viewport3D?.Focus();
        return o;
    }

    private void OnViewportAddClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control c) ShowAddMenu(c);
    }

    private async void OnViewportOpenClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var top = TopLevel.GetTopLevel(this);
            if (top == null) return;
            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Importar modelo 3D para a cena",
                AllowMultiple = true,
                FileTypeFilter =
                [
                    new FilePickerFileType("Modelos 3D (OBJ, glTF, GLB, FBX, PLY, TMD)") { Patterns = ModelLoader.FilePatterns },
                    new FilePickerFileType("Todos os arquivos") { Patterns = AllFilesPatterns },
                ],
            });
            foreach (var f in files)
            {
                if (f.TryGetLocalPath() is { } path) LoadMeshIntoViewport(path);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            AppendLog($"✖ Falha ao abrir o seletor de arquivos: {ex.Message}");
        }
    }

    private void OnViewportUpAxisChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (VpUpAxisCombo == null) return;
        _viewportUpAxis = VpUpAxisCombo.SelectedIndex switch { 1 => SourceUpAxis.Y, 2 => SourceUpAxis.Z, _ => SourceUpAxis.Auto };
        // relê o último arquivo importado com o eixo novo, no lugar dos objetos que vieram dele
        if (_lastImportIds.Count > 0 && File.Exists(_loadedMeshPath) && !_loadedMeshPath.EndsWith(".tmd", StringComparison.OrdinalIgnoreCase)
            && _lastImportIds.All(id => Scene.Find(id) != null))
        {
            Scene.SelectOnly(null, notify: false);
            foreach (Guid id in _lastImportIds) Scene.ToggleSelect(id);
            Scene.DeleteSelected();
            LoadMeshIntoViewport(_loadedMeshPath);
        }
    }

    private void OnViewportScaleChanged(object? sender, TextChangedEventArgs e)
    {
        UpdateViewportInfo();
        RefreshMeshPreviews();
    }

    private void OnViewportSuggestedScaleClick(object? sender, RoutedEventArgs e)
    {
        var meshes = MeshesForExport().ToList();
        if (meshes.Count == 0 || VpScaleBox == null) return;
        VpScaleBox.Text = ModelReport.Analyze(meshes).SuggestedScale.ToString("0.###", CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------ arquivo de cena

    private static string ScenesDir => Path.Combine(ProjectContext.ProjectDir, "scenes");

    private void OnViewportNewSceneClick(object? sender, RoutedEventArgs e)
    {
        if (_viewportRoomId != null)
        {
            // dentro de uma sala, "Nova cena" esvazia a sala (dá para desfazer com Ctrl+Z)
            Scene.SelectOnly(null, notify: false);
            foreach (SceneObject o in Scene.Objects.ToList()) Scene.ToggleSelect(o.Id);
            Scene.DeleteSelected();
            AppendLog($"Viewport 3D: sala {_viewportRoomId} esvaziada (Ctrl+Z desfaz).");
            return;
        }
        Scene.ReplaceAll([]);
        _scenePath = null;
        _lastImportIds.Clear();
        _viewportModel = null;
        AppendLog("Viewport 3D: nova cena vazia.");
    }

    /// <summary>Grava a cena em &lt;projeto&gt;/scenes/&lt;nome&gt;.ps1scene.json (o nome vem do primeiro objeto, se for a primeira vez).</summary>
    internal string? SaveViewportScene(string? path = null)
    {
        try
        {
            path ??= _scenePath ?? Path.Combine(ScenesDir, AssetCdStager.ToIsoBase(Scene.Objects.Count > 0 ? Scene.Objects[0].Name : "cena").ToLowerInvariant() + SceneFile.Extension);
            SceneFile.Save(Scene, path);
            _scenePath = path;
            _cenaMudou = false;
            AppendLog($"💾 Cena gravada: {path} ({Scene.Objects.Count} objeto(s)).");
            UpdateStatus($"✔ Cena gravada: {Path.GetFileName(path)}");
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppendLog($"✖ Falha ao gravar a cena: {ex.Message}");
            return null;
        }
    }

    internal bool OpenViewportScene(string path)
    {
        try
        {
            Scene.ReplaceAll(SceneFile.Load(path));
            _scenePath = path;
            _cenaMudou = false;
            _lastImportIds.Clear();
            Viewport3D?.FrameAll();
            AppendLog($"📂 Cena aberta: {path} ({Scene.Objects.Count} objeto(s)).");
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            AppendLog($"✖ Não foi possível abrir a cena '{Path.GetFileName(path)}': {ex.Message}");
            return false;
        }
    }

    private void OnViewportSaveSceneClick(object? sender, RoutedEventArgs e) => SaveViewportScene();

    /// <summary>30/10: guarda a seleção como o prefab com o nome do objeto ativo (prefabs/ do projeto).</summary>
    internal string? SaveSelectionAsPrefab()
    {
        var sel = Scene.SelectedObjects.ToList();
        if (sel.Count == 0)
        {
            UpdateStatus("Escolha os objetos do prefab antes.");
            return null;
        }
        string nome = Prefabs.NomeDe((Scene.Active ?? sel[0]).Name);
        if (Prefabs.Save(ProjectContext.ProjectDir, nome, sel) is { } erro)
        {
            UpdateStatus("Prefab: " + erro);
            return null;
        }
        UpdateStatus($"Prefab \"{nome}\" gravado em prefabs/ ({sel.Count} objeto(s)).");
        return nome;
    }

    /// <summary>30/10: põe uma cópia do prefab no ponto para onde a câmera olha.</summary>
    internal int InsertPrefab(string nome)
    {
        List<SceneObject> objs = Prefabs.Instantiate(ProjectContext.ProjectDir, nome, Viewport3D.Camera.Target);
        Scene.AddGroup(objs, "Inserir prefab");
        UpdateStatus($"Prefab \"{nome}\" posto ({objs.Count} objeto(s); use G para mover).");
        return objs.Count;
    }

    /// <summary>
    /// 30/10: põe um modelo da biblioteca da engine (<see cref="BibliotecaModelos"/>) no ponto para onde a câmera olha. O
    /// pacote sem licença comercial conferida é recusado (o jogo pode ser vendido); o crédito vai para o projeto.
    /// </summary>
    internal int InsertBibliotecaModelo(string prefab)
    {
        string? raiz = BibliotecaModelos.Raiz(ProjectContext.ProjectDir);
        ModeloBiblioteca? m = raiz == null ? null : BibliotecaModelos.Listar(raiz)
            .FirstOrDefault(x => string.Equals(Path.GetFullPath(x.Arquivo), Path.GetFullPath(prefab), StringComparison.OrdinalIgnoreCase));
        if (m == null)
        {
            UpdateStatus("Biblioteca: o arquivo não é um modelo de biblioteca/pacotes.");
            return 0;
        }
        if (BibliotecaModelos.ConferirUso(ProjectContext.ProjectDir, m, false) is { } erro)
        {
            UpdateStatus("Biblioteca: " + erro, "#F9E2AF");
            return 0;
        }
        List<SceneObject> objs = BibliotecaModelos.Por(ProjectContext.ProjectDir, m, Viewport3D.Camera.Target);
        Scene.AddGroup(objs, "Inserir da biblioteca");
        InitTextureLibrary();
        UpdateStatus($"Biblioteca: {m.Id} posto ({m.Triangulos} triângulos; use G para mover).");
        return objs.Count;
    }

    private async void OnViewportBibliotecaClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var top = TopLevel.GetTopLevel(this);
            if (top == null) return;
            string? raiz = BibliotecaModelos.Raiz(ProjectContext.ProjectDir);
            if (raiz == null)
            {
                UpdateStatus("Biblioteca: biblioteca/pacotes não existe (ps1cli biblioteca importar ...).");
                return;
            }
            var start = await top.StorageProvider.TryGetFolderFromPathAsync(raiz);
            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Modelo da biblioteca",
                AllowMultiple = false,
                SuggestedStartLocation = start,
                FileTypeFilter = [new FilePickerFileType("Modelo da biblioteca (*.prefab.json)") { Patterns = ["*" + Prefabs.Extension] }]
            });
            if (files.Count > 0 && files[0].TryGetLocalPath() is { } p) InsertBibliotecaModelo(p);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or InvalidDataException
                                       or System.Text.Json.JsonException)
        {
            UpdateStatus("Biblioteca: " + ex.Message);
        }
    }

    private void OnViewportSavePrefabClick(object? sender, RoutedEventArgs e) => SaveSelectionAsPrefab();

    private void OnPropagatePrefabClick(object? sender, RoutedEventArgs e) => PropagateActivePrefab();

    /// <summary>Salva o objeto/grupo selecionado no prefab vinculado (ou pelo nome) e propaga para todas as cenas em scenes/.</summary>
    internal (int Cenas, int Objetos) PropagateActivePrefab()
    {
        var sel = Scene.SelectedObjects.ToList();
        SceneObject? anchor = Scene.Active ?? sel.FirstOrDefault();
        if (anchor == null)
        {
            UpdateStatus("Escolha o objeto/prefab antes de propagar.");
            return (0, 0);
        }
        string nome = !string.IsNullOrWhiteSpace(anchor.PrefabSource) ? anchor.PrefabSource : Prefabs.NomeDe(anchor.Name);
        if (Prefabs.Save(ProjectContext.ProjectDir, nome, sel) is { } erro)
        {
            UpdateStatus("Prefab: " + erro, "#F38BA8");
            return (0, 0);
        }
        foreach (SceneObject o in sel) o.PrefabSource ??= nome;
        AutoSaveRoomScene();
        var res = Prefabs.PropagarParaProjeto(ProjectContext.ProjectDir, nome);
        if (_scenePath != null && File.Exists(_scenePath))
        {
            Scene.ReplaceAll(SceneFile.Load(_scenePath));
            _cenaMudou = false;
        }
        AppendLog($"🔄 Prefab \"{nome}\" propagado: {res.ObjetosAtualizados} instância(s) em {res.CenasAtualizadas} cena(s).");
        UpdateStatus($"🔄 Prefab \"{nome}\" propagado em {res.CenasAtualizadas} cena(s) ({res.ObjetosAtualizados} instância(s)).");
        return res;
    }

    private string _assetDrawerCategory = "organicos";

    private void OnToggleAssetDrawerClick(object? sender, RoutedEventArgs e)
    {
        if (VpAssetDrawer == null) return;
        VpAssetDrawer.IsVisible = !VpAssetDrawer.IsVisible;
        if (VpAssetDrawer.IsVisible) RefreshAssetDrawer();
        UpdateViewportButtons();
    }

    private void OnAssetDrawerOrganicsClick(object? sender, RoutedEventArgs e) { _assetDrawerCategory = "organicos"; RefreshAssetDrawer(); }
    private void OnAssetDrawerPrefabsClick(object? sender, RoutedEventArgs e) { _assetDrawerCategory = "prefabs"; RefreshAssetDrawer(); }
    private void OnAssetDrawerTexturesClick(object? sender, RoutedEventArgs e) { _assetDrawerCategory = "texturas"; RefreshAssetDrawer(); }
    private void OnAssetDrawerPreRenderClick(object? sender, RoutedEventArgs e) { _assetDrawerCategory = "prerender"; RefreshAssetDrawer(); }

    private void OnTogglePreRenderXrayClick(object? sender, RoutedEventArgs e)
    {
        if (Viewport3D == null) return;
        Viewport3D.CameraBackdropPreviewLookup ??= CarregarFundoParaPrevia;
        Viewport3D.ModoRaioXPreRender = !Viewport3D.ModoRaioXPreRender;
        Viewport3D.InvalidateVisual();
        UpdateViewportButtons();
        UpdateStatus(Viewport3D.ModoRaioXPreRender
            ? "🗺 Raio-X Pré-Render ligado: pirâmides/planos 320×240 das câmeras + walkmesh colorido (verde = piso, rosa = escada/rampa, laranja = barreira, vermelho = queda)."
            : "Raio-X Pré-Render desligado.");
    }

    /// <summary>Popula os cartões clicáveis da gaveta visual de ativos conforme a categoria escolhida.</summary>
    internal void RefreshAssetDrawer()
    {
        if (VpAssetDrawerItems == null) return;
        if (BtnDrawerOrganics != null) { BtnDrawerOrganics.Background = _assetDrawerCategory == "organicos" ? MarkOnBack : MarkOffBack; BtnDrawerOrganics.Foreground = _assetDrawerCategory == "organicos" ? MarkOnFore : MarkOffFore; }
        if (BtnDrawerPrefabs != null) { BtnDrawerPrefabs.Background = _assetDrawerCategory == "prefabs" ? MarkOnBack : MarkOffBack; BtnDrawerPrefabs.Foreground = _assetDrawerCategory == "prefabs" ? MarkOnFore : MarkOffFore; }
        if (BtnDrawerTextures != null) { BtnDrawerTextures.Background = _assetDrawerCategory == "texturas" ? MarkOnBack : MarkOffBack; BtnDrawerTextures.Foreground = _assetDrawerCategory == "texturas" ? MarkOnFore : MarkOffFore; }
        if (BtnDrawerPreRender != null) { BtnDrawerPreRender.Background = _assetDrawerCategory == "prerender" ? MarkOnBack : MarkOffBack; BtnDrawerPreRender.Foreground = _assetDrawerCategory == "prerender" ? MarkOnFore : MarkOffFore; }

        VpAssetDrawerItems.Children.Clear();
        Button Card(string titulo, string tip, Action click)
        {
            var b = new Button
            {
                Content = titulo,
                Background = MarkOffBack,
                Foreground = MarkOffFore,
                FontSize = 11,
                Padding = new Avalonia.Thickness(10, 6),
                CornerRadius = new Avalonia.CornerRadius(5),
            };
            ToolTip.SetTip(b, tip);
            b.Click += (_, _) => click();
            return b;
        }

        if (_assetDrawerCategory == "organicos")
        {
            foreach (string nome in BlocosOrganicos.Nomes)
            {
                string n = nome;
                VpAssetDrawerItems.Children.Add(Card("🧬 " + n, $"Adiciona o bloco orgânico '{n}' no alvo da câmera", () => AddOrganicBlock(n)));
            }
            VpAssetDrawerItems.Children.Add(Card("🧍 Humano orgânico", "Adiciona base articulada humana (16 peças orgânicas)", () => AddOrganicBase(criatura: false)));
            VpAssetDrawerItems.Children.Add(Card("🐾 Criatura orgânica", "Adiciona base articulada quadrúpede (13 peças orgânicas)", () => AddOrganicBase(criatura: true)));
        }
        else if (_assetDrawerCategory == "prefabs")
        {
            var list = Prefabs.List(ProjectContext.ProjectDir);
            if (list.Count == 0)
            {
                VpAssetDrawerItems.Children.Add(new TextBlock { Text = "Nenhum prefab salvo em prefabs/ ainda.", Foreground = MarkOffFore, FontSize = 11, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
            }
            else
            {
                foreach (string nome in list)
                {
                    string n = nome;
                    VpAssetDrawerItems.Children.Add(Card("📦 " + n, $"Insere instância vinculada do prefab '{n}'", () => InsertPrefab(n)));
                }
            }
        }
        else if (_assetDrawerCategory == "prerender")
        {
            VpAssetDrawerItems.Children.Add(Card("🎥 Câmera fixa", "Adiciona câmera fixa na posição atual da vista", () => AddGameCameraFromView()));
            VpAssetDrawerItems.Children.Add(Card("🟩 Piso invisível", "Chão walkmesh invisível sobre fundo 2D", () => AddWalkmeshBlock("PisoInvisivel", Ps1Engine.Core.World.CollisionMode.SoChao)));
            VpAssetDrawerItems.Children.Add(Card("🟪 Escada / Rampa", "Rampa/escada invisível alinhada ao fundo 2D", () => AddWalkmeshBlock("EscadaRampaInvisivel", Ps1Engine.Core.World.CollisionMode.EscadaRampaInvisivel)));
            VpAssetDrawerItems.Children.Add(Card("🟧 Impedimento", "Barreira/muro invisível sem gerar TMD", () => AddWalkmeshBlock("ImpedimentoInvisivel", Ps1Engine.Core.World.CollisionMode.ImpedimentoInvisivel)));
            VpAssetDrawerItems.Children.Add(Card("🟥 Zona de queda", "Abismo/buraco invisível", () => AddWalkmeshBlock("ZonaQueda", Ps1Engine.Core.World.CollisionMode.ZonaQueda)));
            VpAssetDrawerItems.Children.Add(Card("🗿 Objeto 3D sólido", "Prop 3D visível sobre o fundo pré-renderizado", () => AddWalkmeshBlock("Objeto3DFundo", Ps1Engine.Core.World.CollisionMode.Solido, ObjectKind.Entity)));
        }
        else
        {
            var texs = Ps1Engine.Core.Textures.TextureLibrary.Scan(ProjectContext.ProjectDir);
            if (texs.Count == 0)
            {
                VpAssetDrawerItems.Children.Add(new TextBlock { Text = "Nenhuma textura TIM em assets/textures/ ainda.", Foreground = MarkOffFore, FontSize = 11, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
            }
            else
            {
                foreach (var tex in texs)
                {
                    string name = tex.Name;
                    VpAssetDrawerItems.Children.Add(Card("🎨 " + name, $"Aplica a textura '{name}' na seleção atual", () => ApplyTexture(name)));
                }
            }
        }
    }

    private void OnPlayFromHereClick(object? sender, RoutedEventArgs e)
    {
        Vector3 t = Viewport3D?.Camera.Target ?? Vector3.Zero;
        uint roomId = _viewportRoomId ?? (_roomNodes.Count > 0 ? _roomNodes[0].Id : 0u);
        float[] pos = [Math.Clamp(t.X, -30f, 30f), 0f, Math.Clamp(t.Z, -30f, 30f)];
        _ = RunBuildAndRunAsync((roomId, pos));
    }

    private void OnViewportJoinClick(object? sender, RoutedEventArgs e) =>
        UpdateStatus(Scene.JoinSelected() is { } j ? $"✔ Objetos unidos em '{j.Name}'." : "Unir: selecione 2 ou mais objetos (e um ativo que não seja câmera/personagem).",
            Scene.Active == null ? null : "#A6E3A1");

    private void OnOriginCenterClick(object? sender, RoutedEventArgs e) => SetSelectedOrigin(SceneDocument.OriginMode.Center);
    private void OnOriginBottomClick(object? sender, RoutedEventArgs e) => SetSelectedOrigin(SceneDocument.OriginMode.Bottom);
    private void OnOriginTargetClick(object? sender, RoutedEventArgs e) => SetSelectedOrigin(SceneDocument.OriginMode.Point, Viewport3D?.Camera.Target);

    internal int SetSelectedOrigin(SceneDocument.OriginMode mode, Vector3? point = null)
    {
        int n = Scene.SetOriginSelected(mode, point);
        UpdateStatus(n > 0 ? $"⌖ Origem ajustada em {n} objeto(s)." : "Nada alterado: selecione um objeto com malha primeiro.");
        return n;
    }

    private async void OnViewportInsertPrefabClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var top = TopLevel.GetTopLevel(this);
            if (top == null) return;
            string dir = Path.Combine(ProjectContext.ProjectDir, Prefabs.Folder);
            Directory.CreateDirectory(dir);
            var start = await top.StorageProvider.TryGetFolderFromPathAsync(dir);
            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Inserir prefab",
                AllowMultiple = false,
                SuggestedStartLocation = start,
                FileTypeFilter = [new FilePickerFileType("Prefab da Vektor Engine (*.prefab.json)") { Patterns = ["*" + Prefabs.Extension] }]
            });
            if (files.Count > 0 && files[0].TryGetLocalPath() is { } p && Path.GetFileName(p) is { } f && f.EndsWith(Prefabs.Extension, StringComparison.Ordinal))
            {
                InsertPrefab(f[..^Prefabs.Extension.Length]);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or InvalidDataException)
        {
            UpdateStatus("Prefab: " + ex.Message);
        }
    }

    private async void OnViewportOpenSceneClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var top = TopLevel.GetTopLevel(this);
            if (top == null) return;
            Directory.CreateDirectory(ScenesDir);
            var start = await top.StorageProvider.TryGetFolderFromPathAsync(ScenesDir);
            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Abrir cena do Viewport",
                AllowMultiple = false,
                SuggestedStartLocation = start,
                FileTypeFilter = [new FilePickerFileType("Cena da Vektor Engine (*.ps1scene.json)") { Patterns = ["*.ps1scene.json"] }],
            });
            if (files.Count > 0 && files[0].TryGetLocalPath() is { } p)
            {
                // abrir outro arquivo sai da sala (a cena dela é gravada antes)
                SwitchViewportRoom(null);
                OpenViewportScene(p);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            AppendLog($"✖ Falha ao abrir o seletor de cenas: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ prévia do Ateliê e compilação para TMD

    /// <summary>Recalcula a prévia TMD do Ateliê a partir do que seria exportado (com a escala escolhida).</summary>
    private void RefreshMeshPreviews()
    {
        _previewMesh = null;
        var meshes = MeshesForExport().ToList();
        if (meshes.Count > 0)
        {
            try
            {
                _previewMesh = TmdMesh.Parse(MeshImporter.FromScene(meshes, "previa", 1024, ParseViewportScale()));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException)
            {
                _previewMesh = null; // fora dos limites do TMD: o painel de limites explica
            }
        }
        UpdateTmdVisuals();
    }

    /// <summary>
    /// Compila para TMD os objetos selecionados (ou a cena inteira, sem seleção), com as transformações aplicadas,
    /// a escala do painel e a cor de cada face; grava em assets/models/ com o nome do objeto ativo.
    /// </summary>
    private void ImportActiveMeshIntoProject(string projectDir)
    {
        var meshes = MeshesForExport().ToList();
        if (meshes.Count == 0)
        {
            AppendLog("✖ Cena vazia: importe um arquivo ou adicione uma forma antes de compilar.");
            UpdateStatus("✖ Nada para compilar");
            return;
        }
        string name = Scene.Active?.Name ?? (string.IsNullOrEmpty(_loadedMeshName) ? "cena" : Path.GetFileNameWithoutExtension(_loadedMeshName));
        try
        {
            var (path, info) = MeshImporter.WriteSceneToProject(meshes, name, projectDir, 1024, ParseViewportScale());
            RebuildProjectAssets();
            InitProjectTree();
            AppendLog($"✔ TMD gravado: {path} ({info.Vertices} vértices, {info.Normals} normais, {info.Primitives} primitivas).");
            UpdateStatus($"✔ TMD gerado: {Path.GetFileName(path)}");
        }
        catch (Exception ex) when (ex is IOException or FormatException or NotSupportedException or InvalidDataException or ArgumentException)
        {
            AppendLog($"✖ Falha ao gerar TMD: {ex.Message}");
            UpdateStatus("✖ Falha ao gerar TMD");
        }
    }

    private void OnCompileActiveModelToTmdClick(object? sender, RoutedEventArgs e) => ImportActiveMeshIntoProject(ProjectContext.ProjectDir);
    private readonly Infra.ReprodutorAudio _encaixeAudio = new();
    private byte[]? _encaixeWav;

    /// <summary>O som curto do encaixe no viewport (item 44b): o bipe do sintetizador, baixinho, sem mudar a barra de status.</summary>
    private void TocarEncaixe()
    {
        try
        {
            if (_encaixeWav == null)
            {
                short[] pcm = Ps1Engine.Core.Audio.SoundSynth.Generate("blip");
                for (int i = 0; i < pcm.Length; i++) pcm[i] = (short)(pcm[i] / 3);
                _encaixeWav = MakeWav(pcm, Ps1Engine.Core.Audio.SoundSynth.Rate);
            }
            if (!_encaixeAudio.Tocar(_encaixeWav, out string? erroAudio))
                AppendLog($"✖ O som do encaixe não tocou: {erroAudio}");
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or TimeoutException)
        {
            AppendLog($"✖ O som do encaixe não tocou: {ex.Message}");
        }
    }
}
