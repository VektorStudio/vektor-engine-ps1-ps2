using System;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// MainWindow — Modo Edição da malha (capítulo 4 do Viewport 3D): botões das operações, paleta de cor por face e a
/// conferência da malha para o PS1 (triângulos degenerados, vértices soltos, limites do TMD, orçamento da sala).
/// </summary>
public partial class MainWindow
{
    /// <summary>Paleta inicial (cores lisas por face, como os jogos de PS1 sem textura).</summary>
    private static readonly (string Name, byte R, byte G, byte B)[] MeshPalette =
    [
        ("Cinza", 180, 180, 180), ("Branco", 230, 230, 230), ("Preto", 30, 30, 30), ("Vermelho", 190, 40, 40),
        ("Laranja", 220, 120, 40), ("Amarelo", 220, 200, 60), ("Verde", 60, 150, 60), ("Musgo", 90, 110, 60),
        ("Azul", 50, 80, 180), ("Céu", 120, 170, 220), ("Madeira", 140, 80, 30), ("Pedra", 120, 115, 105),
    ];

    private bool _paletteBuilt;

    private void BuildMeshPalette()
    {
        if (_paletteBuilt || VpPalette == null) return;
        _paletteBuilt = true;
        foreach (var (name, r, g, b) in MeshPalette)
        {
            var swatch = new Button
            {
                Width = 26,
                Height = 22,
                Margin = new Thickness(0, 0, 3, 3),
                Background = new SolidColorBrush(Color.FromRgb(r, g, b)),
                BorderBrush = Tema.Pincel("#45475A"),
                BorderThickness = new Thickness(1),
                Tag = (r, g, b),
            };
            ToolTip.SetTip(swatch, $"{name} ({r} {g} {b}) — pinta as faces escolhidas");
            swatch.Click += (_, _) =>
            {
                if (VpPaintRgb != null) VpPaintRgb.Text = $"{r} {g} {b}";
                PaintSelectedFaces(r, g, b);
            };
            VpPalette.Children.Add(swatch);
        }
    }

    /// <summary>Pinta as faces escolhidas (cor por face). Devolve se pintou.</summary>
    internal bool PaintSelectedFaces(byte r, byte g, byte b) =>
        Viewport3D != null && Viewport3D.MeshCommand("Pintar faces", (m, s) => MeshOps.Paint(m, s, r, g, b),
            "Pintar: escolha faces (modo face, tecla 3) ou os 3 vértices de cada face.");

    private void OnMeshEditorUvClick(object? sender, RoutedEventArgs e) => AbrirEditorUv()?.Show(this);

    private void OnMeshPintarClick(object? sender, RoutedEventArgs e) => AbrirPintura()?.Show(this);

    private void OnMeshSuavizarClick(object? sender, RoutedEventArgs e) =>
        Viewport3D?.MeshCommand("Suavizar quinas", (m, s) => ModelagemOrganica.Suavizar(m, s), "Nada para suavizar.");

    private void OnMeshArredondarClick(object? sender, RoutedEventArgs e) =>
        Viewport3D?.MeshCommand("Subdividir orgânico", (m, s) => ModelagemOrganica.SubdividirSuave(m, s), "Subdividir orgânico: escolha faces ou deixe a malha aberta.");

    private void OnMeshEngrossarClick(object? sender, RoutedEventArgs e) =>
        Viewport3D?.MeshCommand("Engrossar (+3cm)", (m, s) => ModelagemOrganica.Inflar(m, s, 0.03f), "Nada para engrossar.");

    private void OnMeshAfinarClick(object? sender, RoutedEventArgs e) =>
        Viewport3D?.MeshCommand("Afinar (-3cm)", (m, s) => ModelagemOrganica.Inflar(m, s, -0.03f), "Nada para afinar.");

    private void OnMeshAbaularClick(object? sender, RoutedEventArgs e) =>
        Viewport3D?.MeshCommand("Abaular meio-termo", (m, s) => ModelagemOrganica.Abaular(m, s, 0.25f), "Nada para abaular.");

    private void OnMeshAfunilarClick(object? sender, RoutedEventArgs e) =>
        Viewport3D?.MeshCommand("Afunilar ponta", (m, s) => ModelagemOrganica.Abaular(m, s, 0f, -0.35f), "Nada para afunilar.");

    private void OnMeshProporcionalClick(object? sender, RoutedEventArgs e)
    {
        if (Viewport3D == null) return;
        Viewport3D.EdicaoProporcional = !Viewport3D.EdicaoProporcional;
        UpdateStatus(Viewport3D.EdicaoProporcional
            ? $"🎯 Edição proporcional ligada (raio {Viewport3D.RaioProporcional:0.00} m; use a roda durante G/R/S)."
            : "Edição proporcional desligada.");
        Viewport3D.InvalidateVisual();
    }

    private void OnToggleVertexPaintClick(object? sender, RoutedEventArgs e)
    {
        if (Viewport3D == null) return;
        Viewport3D.PinturaVerticeAtiva = !Viewport3D.PinturaVerticeAtiva;
        if (Viewport3D.PinturaVerticeAtiva && !Viewport3D.PincelVerticeAo) SincronizarCorPincelVertice();
        UpdateViewportButtons();
        UpdateStatus(Viewport3D.PinturaVerticeAtiva
            ? (Viewport3D.PincelVerticeAo ? "🎨 Pincel AO ligado: clique e arraste sobre a malha para sombrear dobras/cantos." : "🎨 Pincel Gouraud ligado: clique e arraste para pintar a cor RGB nos vértices.")
            : "Pincel de pintura por vértice desligado.");
        Viewport3D.InvalidateVisual();
    }

    private void OnToggleVertexPaintModeClick(object? sender, RoutedEventArgs e)
    {
        if (Viewport3D == null) return;
        Viewport3D.PincelVerticeAo = !Viewport3D.PincelVerticeAo;
        if (!Viewport3D.PincelVerticeAo) SincronizarCorPincelVertice();
        UpdateViewportButtons();
        UpdateStatus(Viewport3D.PincelVerticeAo ? "Modo do pincel: sombreado AO (escurece dobras)." : "Modo do pincel: cor RGB livre nos vértices.");
        Viewport3D.InvalidateVisual();
    }

    private void SincronizarCorPincelVertice()
    {
        if (Viewport3D == null) return;
        string[] parts = (VpPaintRgb?.Text ?? string.Empty).Split([' ', ';', ',', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 3 && parts.All(p => byte.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)))
        {
            byte[] c = [.. parts.Select(p => byte.Parse(p, CultureInfo.InvariantCulture))];
            Viewport3D.CorPincelVertice = new CorCanto(c[0], c[1], c[2]);
        }
    }

    private void OnPaintFacesClick(object? sender, RoutedEventArgs e)
    {
        string[] parts = (VpPaintRgb?.Text ?? string.Empty).Split([' ', ';', ',', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3 || !parts.All(p => byte.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)))
        {
            UpdateStatus("✖ Cor: três números de 0 a 255 (vermelho verde azul), ex.: 140 80 30.", "#F38BA8");
            return;
        }
        byte[] c = [.. parts.Select(p => byte.Parse(p, CultureInfo.InvariantCulture))];
        PaintSelectedFaces(c[0], c[1], c[2]);
    }

    /// <summary>Painel "Editar malha": aparece no Modo Edição, com os números da malha e a conferência para o PS1.</summary>
    private void RefreshMeshPanel()
    {
        BuildMeshPalette();
        SceneDocument s = Scene;
        bool editing = s.Edit != null && s.EditObject != null;
        if (VpEditToolbar != null) VpEditToolbar.IsVisible = editing;
        if (VpMeshPanel != null) VpMeshPanel.IsVisible = editing;
        if (!editing || VpMeshInfo == null) return;
        SceneObject o = s.EditObject!;
        MeshEditState e = s.Edit!;
        var (degenerate, loose) = MeshOps.Check(o.Mesh);
        string text = string.Create(CultureInfo.InvariantCulture,
            $"'{o.Name}': {o.Mesh.Positions.Count} vértices · {o.Mesh.Triangles.Count} triângulos · escolhidos: {e.Count} {(e.PorVertices ? "vértice(s)" : "face(s)")}{(e.Ocultas.Count > 0 ? $" · {e.Ocultas.Count} face(s) escondida(s) (Alt+H mostra)" : "")}");
        bool bad = false;
        if (degenerate > 0)
        {
            text += $"\n✖ {degenerate} triângulo(s) degenerado(s) (área zero): o PS1 não sabe de que lado ficam. Apague ou mescle.";
            bad = true;
        }
        if (loose > 0) text += $"\n⚠ {loose} vértice(s) sem face (não vão para o jogo).";
        ModelReport r = ModelReport.Analyze([BakedOf(o)]);
        foreach (string p in r.Problems)
        {
            text += "\n✖ " + p;
            bad = true;
        }
        if (!bad && loose == 0) text += "\n✔ Malha pronta para o PS1 (sem triângulos degenerados, dentro dos limites do TMD).";
        if (_viewportRoomId != null)
        {
            int roomTris = s.BakedMeshes(kind: ObjectKind.Scenery).Sum(m => m.Triangles.Count) +
                           s.Objects.Where(x => x.Kind == ObjectKind.Entity && !x.Hidden).Sum(x => x.Mesh.Triangles.Count);
            text += string.Create(CultureInfo.InvariantCulture,
                $"\nSala: {roomTris} de {WorldBuilder.MaxTrianglesPerFrame} triângulos por quadro (antes da divisão dos polígonos grandes).");
        }
        VpMeshInfo.Text = text;
        VpMeshInfo.Foreground = Tema.Pincel(bad ? "#F38BA8" : "#A6E3A1");
    }

    /// <summary>Malha do objeto com as transformações aplicadas (como sai para o TMD).</summary>
    private SceneMesh BakedOf(SceneObject o)
    {
        SceneMesh m = o.Mesh.Clone();
        var world = Scene.WorldMatrix(o);
        for (int i = 0; i < m.Positions.Count; i++) m.Positions[i] = System.Numerics.Vector3.Transform(m.Positions[i], world);
        return m;
    }

    private void OnToggleEditModeClick(object? sender, RoutedEventArgs e)
    {
        Viewport3D?.ToggleEditMode();
        Viewport3D?.Focus();
    }

    private void OnSelectVertexModeClick(object? sender, RoutedEventArgs e)
    {
        Viewport3D?.SetSelectMode(MeshSelectMode.Vertex);
        Viewport3D?.Focus();
    }

    private void OnSelectEdgeModeClick(object? sender, RoutedEventArgs e)
    {
        Viewport3D?.SetSelectMode(MeshSelectMode.Edge);
        Viewport3D?.Focus();
    }

    // ---- item 2 das ferramentas estilo Blender (04/11/2026): inset, chanfro, corte em laço, separar, ocultar
    private void OnMeshInsetClick(object? sender, RoutedEventArgs e) => Viewport3D?.Inset();

    private void OnMeshChanfroClick(object? sender, RoutedEventArgs e)
    {
        if (Viewport3D == null) return;
        if (VpChanfroLargura?.Value is { } v) Viewport3D.LarguraChanfro = (float)v;
        Viewport3D.Chanfrar();
    }

    private void OnMeshLacoClick(object? sender, RoutedEventArgs e) => Viewport3D?.CorteEmLaco();

    private void OnMeshCortarClick(object? sender, RoutedEventArgs e) => Viewport3D?.CortarAresta();

    private void OnMeshPonteClick(object? sender, RoutedEventArgs e) => Viewport3D?.Ponte();

    private void OnMeshSepararClick(object? sender, RoutedEventArgs e) => Viewport3D?.Separar();

    private void OnMeshOcultarClick(object? sender, RoutedEventArgs e)
    {
        if (Scene.Edit is not { } st || Scene.EditObject is not { } o) return;
        st.Ocultar(o.Mesh, outras: false);
        Scene.NotifyChanged();
    }

    private void OnMeshMostrarClick(object? sender, RoutedEventArgs e)
    {
        if (Scene.Edit is not { } st) return;
        st.Ocultas.Clear();
        Scene.NotifyChanged();
    }

    private void OnSelectFaceModeClick(object? sender, RoutedEventArgs e)
    {
        Viewport3D?.SetSelectMode(MeshSelectMode.Face);
        Viewport3D?.Focus();
    }

    private Point ViewportCenter => Viewport3D == null ? default : new Point(Viewport3D.Bounds.Width / 2, Viewport3D.Bounds.Height / 2);

    private void OnMeshExtrudeClick(object? sender, RoutedEventArgs e)
    {
        Viewport3D?.ExtrudeAndMove(ViewportCenter);
        Viewport3D?.Focus();
    }

    private void OnMeshFillClick(object? sender, RoutedEventArgs e) => Viewport3D?.FillSelection();

    private void OnMeshMergeClick(object? sender, RoutedEventArgs e) =>
        Viewport3D?.MeshCommand("Mesclar no centro", MeshOps.MergeAtCenter, "Mesclar: escolha 2 ou mais vértices.");

    private void OnMeshSubdivideClick(object? sender, RoutedEventArgs e) =>
        Viewport3D?.MeshCommand("Subdividir", MeshOps.Subdivide, "Subdividir: escolha faces.");

    // a simetria muda os números dos vértices: a seleção recomeça vazia
    private void OnMeshSymXClick(object? sender, RoutedEventArgs e) =>
        Viewport3D?.MeshCommand("Simetrizar X", (m, s) => { s.Vertices.Clear(); s.Faces.Clear(); return MeshOps.Symmetrize(m, 0); }, "Simetrizar: não há faces do lado +X.");

    private void OnMeshSymZClick(object? sender, RoutedEventArgs e) =>
        Viewport3D?.MeshCommand("Simetrizar Z", (m, s) => { s.Vertices.Clear(); s.Faces.Clear(); return MeshOps.Symmetrize(m, 2); }, "Simetrizar: não há faces do lado +Z.");

    private void OnMeshAutoUvClick(object? sender, RoutedEventArgs e) =>
        Viewport3D?.MeshCommand("UV automática", (m, s) => MeshOps.AutoUv(m, s), "UV automática: a malha não tem faces.");

    private void OnMeshFlipClick(object? sender, RoutedEventArgs e) =>
        Viewport3D?.MeshCommand("Virar normais", MeshOps.Flip, "Virar: escolha faces.");

    private void OnMeshDeleteClick(object? sender, RoutedEventArgs e) =>
        Viewport3D?.MeshCommand("Apagar", MeshOps.Delete, "Nada escolhido para apagar.");

    private void OnMeshDuplicateClick(object? sender, RoutedEventArgs e)
    {
        if (Viewport3D?.MeshCommand("Duplicar", MeshOps.Duplicate, "Duplicar: escolha faces.") == true)
        {
            Viewport3D.BeginTransform(TransformMode.Move, ViewportCenter);
            Viewport3D.Focus();
        }
    }

    private void OnMeshSelectLinkedClick(object? sender, RoutedEventArgs e)
    {
        if (Scene.Edit is not { } st || Scene.EditObject is not { } o) return;
        MeshOps.SelectLinked(o.Mesh, st);
        Scene.NotifyChanged();
    }

    private void OnMeshSelectAllClick(object? sender, RoutedEventArgs e)
    {
        if (Scene.Edit is not { } st || Scene.EditObject is not { } o) return;
        if (st.Count > 0) st.Clear();
        else st.SelectAll(o.Mesh);
        Scene.NotifyChanged();
    }
}
