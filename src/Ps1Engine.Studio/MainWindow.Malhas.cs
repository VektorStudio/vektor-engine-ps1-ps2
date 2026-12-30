using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Physics;
using Ps1Engine.Core.MathFix;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.Assets.Save;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Director;

namespace Ps1Engine.Studio;

/// <summary>MainWindow — Malhas, VRAM, câmera e visualizadores (dividido do MainWindow.axaml.cs no DT-26).</summary>
public partial class MainWindow
{
    #region Pré-visualização real de malhas TMD (DT-09)

    /// <summary>Malha ativa (lida do arquivo real). Null = nenhuma malha carregada.</summary>
    private Ps1Engine.Core.Assets.Compilers.TmdMesh? _previewMesh;
    private const string PreviewTag = "mesh-preview";

    /// <summary>
    /// Desenha a malha num Canvas: rotação yaw/pitch, ocultação de faces traseiras, ordenação por profundidade
    /// (algoritmo do pintor) e sombreamento flat pela normal. Remove só os elementos marcados com PreviewTag.
    /// </summary>
    private static void DrawMeshOnCanvas(Canvas canvas, Ps1Engine.Core.Assets.Compilers.TmdMesh? mesh, double cx, double cy,
        double fitPx, double yawDeg, double pitchDeg, bool wireframe)
    {
        foreach (var old in canvas.Children.Where(c => (c as Control)?.Tag as string == PreviewTag).ToList())
        {
            canvas.Children.Remove(old);
        }
        if (mesh == null || mesh.Vertices.Count == 0 || mesh.Triangles.Count == 0)
        {
            var empty = new TextBlock { Text = "Nenhuma malha carregada", FontSize = 10, Foreground = Tema.Pincel(Tema.Texto3), Tag = PreviewTag };
            Canvas.SetLeft(empty, cx - 55);
            Canvas.SetTop(empty, cy - 7);
            canvas.Children.Add(empty);
            return;
        }
        double radius = 1;
        foreach (var v in mesh.Vertices)
        {
            radius = Math.Max(radius, Math.Sqrt((double)v.X * v.X + (double)v.Y * v.Y + (double)v.Z * v.Z));
        }
        double scale = fitPx / radius;
        double cyw = Math.Cos(yawDeg * Math.PI / 180), syw = Math.Sin(yawDeg * Math.PI / 180);
        double cp = Math.Cos(pitchDeg * Math.PI / 180), sp = Math.Sin(pitchDeg * Math.PI / 180);
        var pts = new (double X, double Y, double Z)[mesh.Vertices.Count];
        for (int i = 0; i < pts.Length; i++)
        {
            var (vx, vy, vz) = mesh.Vertices[i];
            double x1 = vx * cyw + vz * syw, z1 = -vx * syw + vz * cyw;
            double y2 = vy * cp - z1 * sp, z2 = vy * sp + z1 * cp;
            pts[i] = (cx + x1 * scale, cy + y2 * scale, z2); // Y do PS1 cresce para baixo, igual à tela
        }
        int limit = wireframe ? 4000 : 2000;
        var tris = mesh.Triangles.Take(limit)
            .Select(t => (t, depth: (pts[t.I0].Z + pts[t.I1].Z + pts[t.I2].Z) / 3))
            .OrderByDescending(x => x.depth);
        foreach (var (t, _) in tris)
        {
            var a = pts[t.I0];
            var b = pts[t.I1];
            var c = pts[t.I2];
            double cross = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            if (!wireframe && cross >= 0) continue; // face de costas
            var poly = new Avalonia.Controls.Shapes.Polygon
            {
                Points = new List<Point> { new(a.X, a.Y), new(b.X, b.Y), new(c.X, c.Y) },
                Tag = PreviewTag,
                Stroke = Tema.Pincel("#89B4FA"),
                StrokeThickness = wireframe ? 0.8 : 0.3,
            };
            if (!wireframe)
            {
                double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z, wx = c.X - a.X, wy = c.Y - a.Y, wz = c.Z - a.Z;
                double nx = uy * wz - uz * wy, ny = uz * wx - ux * wz, nz = ux * wy - uy * wx;
                double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                double light = len > 0 ? Math.Clamp(0.35 + 0.65 * Math.Abs(nz) / len, 0.2, 1.0) : 0.6;
                poly.Fill = new SolidColorBrush(Color.FromRgb((byte)(t.R * light), (byte)(t.G * light), (byte)(t.B * light)));
            }
            canvas.Children.Add(poly);
        }
    }

    #endregion

    #region Visualizador de VRAM real (DT-10)

    /// <summary>Calcula com o VramAllocator onde cada TIM do projeto cai na VRAM e desenha (escala 1:2).</summary>
    private void OnRefreshVramLayoutClick(object? sender, RoutedEventArgs e)
    {
        if (VramLayoutCanvas == null || VramLayoutReport == null) return;
        string texDir = Path.Combine(ProjectContext.ProjectDir, "assets", "textures");
        var tims = Directory.Exists(texDir)
            ? Directory.GetFiles(texDir, "*.tim").Concat(Directory.GetFiles(texDir, "*.TIM")).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(f => (Path.GetFileName(f), File.ReadAllBytes(f))).ToList()
            : [];
        var layout = Ps1Engine.Core.Assets.Textures.VramAllocator.Allocate(tims, [], GameFlow.ScreenWidth, GameFlow.ScreenHeight);
        var overlaps = Ps1Engine.Core.Assets.Textures.VramAllocator.FindOverlaps(layout);

        VramLayoutCanvas.Children.Clear();
        void Rect(Ps1Engine.Core.Assets.Textures.VramRect r, string fill, string label)
        {
            var box = new Border
            {
                Width = Math.Max(1, r.W / 2.0),
                Height = Math.Max(1, r.H / 2.0),
                Background = Tema.Pincel(fill),
                BorderBrush = Tema.Pincel("#11111B"),
                BorderThickness = new Thickness(0.5),
                Child = new TextBlock { Text = label, FontSize = 8, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis }
            };
            ToolTip.SetTip(box, $"{label}: x={r.X} y={r.Y} {r.W}x{r.H}");
            Canvas.SetLeft(box, r.X / 2.0);
            Canvas.SetTop(box, r.Y / 2.0);
            VramLayoutCanvas.Children.Add(box);
        }
        foreach (var fb in layout.Framebuffers) Rect(fb, "#45475A", "framebuffer");
        Rect(Ps1Engine.Core.Assets.Textures.VramLayout.DebugFontPage, "#B4632C", "fonte BIOS");
        foreach (var p in layout.Placements)
        {
            Rect(p.Image, overlaps.Any(o => o.Contains(p.Name, StringComparison.Ordinal)) ? "#D20F39" : "#1E66F5", p.Name);
            if (p.Clut is Ps1Engine.Core.Assets.Textures.VramRect c) Rect(c, "#40A02B", "");
        }

        var lines = layout.Placements.Select(p => $"{p.Name,-14} {p.Bpp,2} bpp  imagem ({p.Image.X},{p.Image.Y}) {p.Image.W}x{p.Image.H}" +
            (p.Clut is Ps1Engine.Core.Assets.Textures.VramRect c ? $"  CLUT ({c.X},{c.Y}) {c.W}x{c.H}" : "")).ToList();
        lines.AddRange(layout.Errors.Select(er => "✖ " + er));
        lines.AddRange(overlaps.Select(o => "✖ sobreposição: " + o));
        if (layout.Placements.Count == 0 && layout.Errors.Count == 0) lines.Add($"Nenhuma TIM em {texDir}.");
        if (overlaps.Count == 0 && layout.Errors.Count == 0 && layout.Placements.Count > 0) lines.Add($"✔ {layout.Placements.Count} textura(s) sem sobreposição (mesmo layout usado no CD pelo build).");
        VramLayoutReport.Text = string.Join(Environment.NewLine, lines);
    }

    #endregion


    #region Visualizador de Ativos Retro TMD/TOD/VAG (Capítulo 5)

    private void InitAssetViewerUi()
    {
        InitAssetProjectSelectors();
        UpdateTmdVisuals();
        UpdateTodVisuals();
        UpdateVagWaveformDisplay();
        RenderVagSpectrum();
    }

    private void InitAssetProjectSelectors()
    {
        try
        {
            var projects = Directory.Exists("projects")
                ? Directory.GetDirectories("projects").Select(Path.GetFileName).Where(p => !string.IsNullOrEmpty(p)).ToList()
                : new List<string?> { "MeuJogoPS1" };

            if (!projects.Contains("MeuJogoPS1")) projects.Insert(0, "MeuJogoPS1");

            if (TmdTargetProjectComboBox != null)
            {
                TmdTargetProjectComboBox.Items.Clear();
                foreach (var p in projects) TmdTargetProjectComboBox.Items.Add(p);
                TmdTargetProjectComboBox.SelectedIndex = 0;
            }

            if (TodTargetProjectComboBox != null)
            {
                TodTargetProjectComboBox.Items.Clear();
                foreach (var p in projects) TodTargetProjectComboBox.Items.Add(p);
                TodTargetProjectComboBox.SelectedIndex = 0;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppendLog($"⚠ Não foi possível listar a pasta projects/ ({ex.Message}).");
        }
    }

    private void UpdateAssetViewerTick()
    {
        if (_isTodPlaying)
        {
            _todFrame = (_todFrame + 1) % 61;
            if (TodFrameLabel != null) TodFrameLabel.Text = $"Quadro Atual: {_todFrame} / 60";
            if (TodTimelineSlider != null) TodTimelineSlider.Value = _todFrame;
            UpdateTodVisuals();
        }

        if (_isVagPlaying)
        {
            double speed = (_vagPitchQ12 / 4096.0);
            _vagTime += 0.18 * speed;
            _vagProgress += 0.02 * speed;
            if (_vagProgress >= 1.0)
            {
                _vagProgress = 0.0;
            }

            if (VagPlayheadLine != null) Canvas.SetLeft(VagPlayheadLine, 10.0 + _vagProgress * 340.0);

            // Modula o espectro da SPU em tempo real
            for (int i = 0; i < 16; i++)
            {
                double target = (Math.Sin(_vagTime * 2.5 + i * 0.8) * 0.5 + 0.5) * 55.0 * (_vagVolumeHw / 16383.0);
                _vagSpectrumBars[i] = (_vagSpectrumBars[i] * 0.7) + (target * 0.3);
            }
            RenderVagSpectrum();
            UpdateVagWaveformDisplay();

            if (VagWaveformStatusText != null)
            {
                VagWaveformStatusText.Text = $"SPU Voz 0 | ADPCM Bloco {(int)(_vagProgress * 128)}/128 | Pitch={_vagPitchQ12}";
            }
        }
    }

    private void UpdateTmdVisuals()
    {
        if (TmdPreviewCanvas == null) return;
        TmdPreviewCanvas.Children.Clear();

        double ox = _tmdPanOffset.X;
        double oy = _tmdPanOffset.Y;
        double cx = 130.0 + ox;
        double cy = 70.0 + oy;

        DrawMeshOnCanvas(TmdPreviewCanvas, _previewMesh, cx, cy, 52.0 * _tmdZoomScale, _tmdRotYaw, _tmdRotPitch, _isTmdWireframe);

        // Telemetria 3D no Preview
        var badgeMode = new TextBlock
        {
            Text = _previewMesh == null ? "Sem malha" : $"{(_isTmdWireframe ? "Wireframe" : "Flat")} | {_previewMesh.Triangles.Count} tri | {_previewMesh.Vertices.Count} vért",
            Foreground = Tema.Pincel("#89DCEB"),
            FontSize = 9
        };
        Canvas.SetLeft(badgeMode, 8);
        Canvas.SetTop(badgeMode, 6);
        TmdPreviewCanvas.Children.Add(badgeMode);

        var badgeInfo = new TextBlock
        {
            Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Yaw: {0:0}° | Pitch: {1:0}° | Zoom: {2:0}% | Offset: ({3:0}, {4:0})",
                _tmdRotYaw, _tmdRotPitch, _tmdZoomScale * 100.0, ox, oy),
            Foreground = Tema.Pincel("#BAC2DE"),
            FontSize = 9
        };
        Canvas.SetLeft(badgeInfo, 8);
        Canvas.SetTop(badgeInfo, 20);
        TmdPreviewCanvas.Children.Add(badgeInfo);
    }

    private void OnTmdCanvasPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (TmdPreviewCanvas == null) return;
        var props = e.GetCurrentPoint(TmdPreviewCanvas).Properties;
        if (props.IsMiddleButtonPressed)
        {
            _isOrbitingTmd = true;
            _tmdOrbitStartPos = e.GetPosition(TmdPreviewCanvas);
            e.Pointer.Capture(TmdPreviewCanvas);
            e.Handled = true;
        }
        else if (props.IsLeftButtonPressed)
        {
            _isDraggingTmd = true;
            _tmdDragStart = e.GetPosition(TmdPreviewCanvas);
            _tmdDragStartOffset = _tmdPanOffset;
            e.Pointer.Capture(TmdPreviewCanvas);
            e.Handled = true;
        }
    }

    private void OnTmdCanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_isOrbitingTmd && TmdPreviewCanvas != null)
        {
            var curPos = e.GetPosition(TmdPreviewCanvas);
            _tmdRotYaw = (_tmdRotYaw + (curPos.X - _tmdOrbitStartPos.X) * 1.5) % 360.0;
            if (_tmdRotYaw < 0) _tmdRotYaw += 360.0;
            _tmdRotPitch = Math.Clamp(_tmdRotPitch - (curPos.Y - _tmdOrbitStartPos.Y) * 1.5, -85.0, 85.0);
            _tmdOrbitStartPos = curPos;
            UpdateTmdVisuals();
            e.Handled = true;
            return;
        }

        if (_isDraggingTmd && TmdPreviewCanvas != null)
        {
            var curPos = e.GetPosition(TmdPreviewCanvas);
            _tmdPanOffset = new Point(
                _tmdDragStartOffset.X + (curPos.X - _tmdDragStart.X),
                _tmdDragStartOffset.Y + (curPos.Y - _tmdDragStart.Y));
            UpdateTmdVisuals();
            e.Handled = true;
        }
    }

    private void OnTmdCanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_isOrbitingTmd)
        {
            _isOrbitingTmd = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
        if (_isDraggingTmd)
        {
            _isDraggingTmd = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    private void OnTmdCanvasPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        _tmdZoomScale = Math.Clamp(_tmdZoomScale + (e.Delta.Y > 0 ? 0.15 : -0.15), 0.3, 3.5);
        UpdateTmdVisuals();
        e.Handled = true;
    }

    private void OnTmdMoveLeftClick(object? sender, RoutedEventArgs e)
    {
        _tmdPanOffset = new Point(_tmdPanOffset.X - 10, _tmdPanOffset.Y);
        UpdateTmdVisuals();
    }

    private void OnTmdMoveRightClick(object? sender, RoutedEventArgs e)
    {
        _tmdPanOffset = new Point(_tmdPanOffset.X + 10, _tmdPanOffset.Y);
        UpdateTmdVisuals();
    }

    private void OnTmdMoveUpClick(object? sender, RoutedEventArgs e)
    {
        _tmdPanOffset = new Point(_tmdPanOffset.X, _tmdPanOffset.Y - 10);
        UpdateTmdVisuals();
    }

    private void OnTmdMoveDownClick(object? sender, RoutedEventArgs e)
    {
        _tmdPanOffset = new Point(_tmdPanOffset.X, _tmdPanOffset.Y + 10);
        UpdateTmdVisuals();
    }

    private void OnTmdMoveResetClick(object? sender, RoutedEventArgs e)
    {
        _tmdPanOffset = new Point(0, 0);
        _tmdRotYaw = 45.0;
        _tmdRotPitch = 25.0;
        _tmdZoomScale = 1.0;
        UpdateTmdVisuals();
    }

    private void OnSaveTmdToProjectClick(object? sender, RoutedEventArgs e)
    {
        string proj = TmdTargetProjectComboBox?.SelectedItem?.ToString() ?? Path.GetFileName(ProjectContext.ProjectDir);
        ImportActiveMeshIntoProject(Path.Combine(ProjectContext.WorkspaceRoot ?? Directory.GetCurrentDirectory(), "projects", proj));
    }

    private static readonly string[] TodFilePatterns = ["*.tod", "*.bvh", "*.anim", "*.json"];
    private static readonly string[] AudioFilePatterns = ["*.wav", "*.vag", "*.mp3", "*.ogg"];

    private async void OnImportTmdMeshClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null) return;

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Importar Malha 3D para o Projeto PS1",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("Modelos 3D (OBJ, glTF, GLB, FBX, PLY, TMD)")
                    {
                        Patterns = Ps1Engine.Core.Scene.ModelLoader.FilePatterns
                    },
                    new FilePickerFileType("Todos os Ficheiros (*.*)") { Patterns = AllFilesPatterns }
                }
            });

            if (files.Count == 0) return;

            string srcPath = files[0].Path.LocalPath;
            string fileName = Path.GetFileName(srcPath);
            string ext = Path.GetExtension(srcPath).ToLowerInvariant();
            string proj = TmdTargetProjectComboBox?.SelectedItem?.ToString() ?? Path.GetFileName(ProjectContext.ProjectDir);

            var (dstTmdFile, info) = Ps1Engine.Core.Assets.Compilers.MeshImporter.ImportIntoProject(
                srcPath, Path.Combine(ProjectContext.WorkspaceRoot ?? Directory.GetCurrentDirectory(), "projects", proj), 1024, 1f, _viewportUpAxis);
            LoadMeshIntoViewport(srcPath);
            AppendLog($"✔ Malha '{fileName}' convertida para '{dstTmdFile}' ({info.Vertices} vértices, {info.Primitives} primitivas).");
            InitProjectTree();
            UpdateStatus($"✔ Malha 3D '{Path.GetFileName(dstTmdFile)}' salva no projeto '{proj}'.");
            if (TmdStatsText != null)
            {
                TmdStatsText.Text = $"Modelo: {Path.GetFileName(dstTmdFile)}\nVértices: {info.Vertices} | Normais: {info.Normals}\nPrimitivas: {info.Primitives}\nObjetos: {info.Objects}\nStatus: Importado e validado";
            }
            UpdateTmdVisuals();
        }
        catch (Exception ex)
        {
            AppendLog($"✖ Erro ao importar malha 3D: {ex.Message}");
        }
    }

    private void UpdateTodVisuals()
    {
        if (TodPreviewCanvas == null) return;
        TodPreviewCanvas.Children.Clear();

        double ox = _todPanOffset.X;
        double oy = _todPanOffset.Y;
        double cx = 130.0 + ox;
        double cy = 75.0 + oy;

        double animPhase = (_todFrame / 60.0) * Math.PI * 2.0;
        double swingLeg = Math.Sin(animPhase) * 25.0;
        double swingArm = -Math.Sin(animPhase) * 22.0;

        double radYaw = _todRotYaw * Math.PI / 180.0;
        double radPitch = _todRotPitch * Math.PI / 180.0;
        double cosY = Math.Cos(radYaw), sinY = Math.Sin(radYaw);
        double cosP = Math.Cos(radPitch), sinP = Math.Sin(radPitch);
        double scale = 1.0 * _todZoomScale;

        // Juntas 3D locais animadas
        var joints3D = new Dictionary<string, (double x, double y, double z)>
        {
            ["Root"] = (0.0, 10.0, 0.0),
            ["Spine"] = (0.0, -18.0, 0.0),
            ["Neck"] = (0.0, -38.0, 0.0),
            ["Head"] = (0.0, -52.0, 0.0),
            ["ShoulderL"] = (-16.0, -36.0, 0.0),
            ["ElbowL"] = (-22.0, -18.0, swingArm * 0.7),
            ["HandL"] = (-26.0, 0.0, swingArm * 1.3),
            ["ShoulderR"] = (16.0, -36.0, 0.0),
            ["ElbowR"] = (22.0, -18.0, -swingArm * 0.7),
            ["HandR"] = (26.0, 0.0, -swingArm * 1.3),
            ["HipL"] = (-10.0, 12.0, 0.0),
            ["KneeL"] = (-12.0, 32.0, swingLeg * 0.8),
            ["FootL"] = (-14.0, 52.0, swingLeg * 1.4),
            ["HipR"] = (10.0, 12.0, 0.0),
            ["KneeR"] = (12.0, 32.0, -swingLeg * 0.8),
            ["FootR"] = (14.0, 52.0, -swingLeg * 1.4),
        };

        var projJoints = new Dictionary<string, (Point pt, double z)>();
        foreach (var kvp in joints3D)
        {
            var (vx, vy, vz) = kvp.Value;
            double x1 = vx * cosY + vz * sinY;
            double z1 = -vx * sinY + vz * cosY;
            double y2 = vy * cosP - z1 * sinP;
            double z2 = vy * sinP + z1 * cosP;
            projJoints[kvp.Key] = (new Point(cx + x1 * scale, cy + y2 * scale), z2);
        }

        var bones = new (string from, string to, string color, double thickness)[]
        {
            ("Root", "Spine", "#CBA6F7", 3.0),
            ("Spine", "Neck", "#CBA6F7", 2.5),
            ("Neck", "ShoulderL", "#89B4FA", 2.0),
            ("ShoulderL", "ElbowL", "#89B4FA", 2.0),
            ("ElbowL", "HandL", "#89B4FA", 1.8),
            ("Neck", "ShoulderR", "#89B4FA", 2.0),
            ("ShoulderR", "ElbowR", "#89B4FA", 2.0),
            ("ElbowR", "HandR", "#89B4FA", 1.8),
            ("Root", "HipL", "#A6E3A1", 2.2),
            ("HipL", "KneeL", "#A6E3A1", 2.0),
            ("KneeL", "FootL", "#A6E3A1", 1.8),
            ("Root", "HipR", "#A6E3A1", 2.2),
            ("HipR", "KneeR", "#A6E3A1", 2.0),
            ("KneeR", "FootR", "#A6E3A1", 1.8),
        };

        var sortedBones = bones.Select(b =>
        {
            double avgZ = (projJoints[b.from].z + projJoints[b.to].z) * 0.5;
            return (bone: b, z: avgZ);
        }).OrderBy(x => x.z).ToList();

        foreach (var item in sortedBones)
        {
            var b = item.bone;
            var line = new Avalonia.Controls.Shapes.Line
            {
                StartPoint = projJoints[b.from].pt,
                EndPoint = projJoints[b.to].pt,
                Stroke = Tema.Pincel(b.color),
                StrokeThickness = Math.Max(1.0, b.thickness * _todZoomScale)
            };
            TodPreviewCanvas.Children.Add(line);
        }

        var headProj = projJoints["Head"];
        double headSize = Math.Max(8.0, 14.0 * _todZoomScale);
        var headCircle = new Avalonia.Controls.Shapes.Ellipse
        {
            Width = headSize,
            Height = headSize,
            Fill = Tema.Pincel("#F9E2AF"),
            Stroke = Tema.Pincel("#CBA6F7"),
            StrokeThickness = 1.0
        };
        Canvas.SetLeft(headCircle, headProj.pt.X - headSize * 0.5);
        Canvas.SetTop(headCircle, headProj.pt.Y - headSize * 0.5);
        TodPreviewCanvas.Children.Add(headCircle);

        var badgeInfo = new TextBlock
        {
            Text = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "3D TOD: Yaw {0:0}°, Pitch {1:0}° | Zoom {2:0}% | Offset: ({3:0}, {4:0})",
                _todRotYaw, _todRotPitch, _todZoomScale * 100.0, ox, oy),
            Foreground = Tema.Pincel("#CBA6F7"),
            FontSize = 9
        };
        Canvas.SetLeft(badgeInfo, 8);
        Canvas.SetTop(badgeInfo, 6);
        TodPreviewCanvas.Children.Add(badgeInfo);
    }

    private void OnTodCanvasPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (TodPreviewCanvas == null) return;
        var props = e.GetCurrentPoint(TodPreviewCanvas).Properties;
        if (props.IsMiddleButtonPressed)
        {
            _isOrbitingTod = true;
            _todOrbitStartPos = e.GetPosition(TodPreviewCanvas);
            e.Pointer.Capture(TodPreviewCanvas);
            e.Handled = true;
        }
        else if (props.IsLeftButtonPressed)
        {
            _isDraggingTod = true;
            _todDragStart = e.GetPosition(TodPreviewCanvas);
            _todDragStartOffset = _todPanOffset;
            e.Pointer.Capture(TodPreviewCanvas);
            e.Handled = true;
        }
    }

    private void OnTodCanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_isOrbitingTod && TodPreviewCanvas != null)
        {
            var curPos = e.GetPosition(TodPreviewCanvas);
            _todRotYaw = (_todRotYaw + (curPos.X - _todOrbitStartPos.X) * 1.5) % 360.0;
            if (_todRotYaw < 0) _todRotYaw += 360.0;
            _todRotPitch = Math.Clamp(_todRotPitch - (curPos.Y - _todOrbitStartPos.Y) * 1.5, -85.0, 85.0);
            _todOrbitStartPos = curPos;
            UpdateTodVisuals();
            e.Handled = true;
            return;
        }

        if (_isDraggingTod && TodPreviewCanvas != null)
        {
            var curPos = e.GetPosition(TodPreviewCanvas);
            _todPanOffset = new Point(
                _todDragStartOffset.X + (curPos.X - _todDragStart.X),
                _todDragStartOffset.Y + (curPos.Y - _todDragStart.Y));
            UpdateTodVisuals();
            e.Handled = true;
        }
    }

    private void OnTodCanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_isOrbitingTod)
        {
            _isOrbitingTod = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
        if (_isDraggingTod)
        {
            _isDraggingTod = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    private void OnTodCanvasPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        _todZoomScale = Math.Clamp(_todZoomScale + (e.Delta.Y > 0 ? 0.15 : -0.15), 0.3, 3.5);
        UpdateTodVisuals();
        e.Handled = true;
    }

    private void OnTodMoveLeftClick(object? sender, RoutedEventArgs e)
    {
        _todPanOffset = new Point(_todPanOffset.X - 10, _todPanOffset.Y);
        UpdateTodVisuals();
    }

    private void OnTodMoveRightClick(object? sender, RoutedEventArgs e)
    {
        _todPanOffset = new Point(_todPanOffset.X + 10, _todPanOffset.Y);
        UpdateTodVisuals();
    }

    private void OnTodMoveUpClick(object? sender, RoutedEventArgs e)
    {
        _todPanOffset = new Point(_todPanOffset.X, _todPanOffset.Y - 10);
        UpdateTodVisuals();
    }

    private void OnTodMoveDownClick(object? sender, RoutedEventArgs e)
    {
        _todPanOffset = new Point(_todPanOffset.X, _todPanOffset.Y + 10);
        UpdateTodVisuals();
    }

    private void OnTodMoveResetClick(object? sender, RoutedEventArgs e)
    {
        _todPanOffset = new Point(0, 0);
        _todRotYaw = 30.0;
        _todRotPitch = 15.0;
        _todZoomScale = 1.0;
        UpdateTodVisuals();
    }

    private void OnSaveTodToProjectClick(object? sender, RoutedEventArgs e)
    {
        // Antes gravava WALK_CYCLE.TOD com 64 bytes (só cabeçalho). Não existe gravador de TOD no Core (DT-03).
        AppendLog("✖ Salvar animação TOD não está implementado (não há gravador de TOD na engine). Nenhum arquivo foi gravado.");
        UpdateStatus("Salvar TOD: não implementado");
    }

    private async void OnImportTodAnimationClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null) return;

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Importar Animação para o Projeto PS1",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("Animações (*.tod, *.bvh, *.anim, *.json)")
                    {
                        Patterns = TodFilePatterns
                    },
                    new FilePickerFileType("Todos os Ficheiros (*.*)") { Patterns = AllFilesPatterns }
                }
            });

            if (files.Count == 0) return;

            string srcPath = files[0].Path.LocalPath;
            string fileName = Path.GetFileName(srcPath);
            string ext = Path.GetExtension(srcPath).ToLowerInvariant();
            string proj = TodTargetProjectComboBox?.SelectedItem?.ToString() ?? Path.GetFileName(ProjectContext.ProjectDir);
            string targetFolder = Path.Combine(ProjectContext.WorkspaceRoot ?? Directory.GetCurrentDirectory(), "projects", proj, "assets", "animations");
            Directory.CreateDirectory(targetFolder);

            string baseName = Path.GetFileNameWithoutExtension(srcPath).ToUpperInvariant();
            string dstTodFile = Path.Combine(targetFolder, $"{baseName}.TOD");

            // Só .TOD real (primeiro byte 0x50). Não há conversor de outros formatos: antes um "conversor"
            // fabricava um TOD de cabeçalho a partir de qualquer arquivo (DT-03).
            byte[] todBytes = File.ReadAllBytes(srcPath);
            if (ext != ".tod" || todBytes.Length < 8 || todBytes[0] != 0x50)
            {
                AppendLog($"✖ '{fileName}' não é um TOD válido. A engine não converte {ext} para TOD; nada foi importado.");
                UpdateStatus("✖ Animação não importada");
                return;
            }
            File.Copy(srcPath, dstTodFile, true);
            AppendLog($"📥 Animação TOD '{fileName}' copiada para '{dstTodFile}' ({todBytes.Length} B; conteúdo não validado além do cabeçalho).");

            InitProjectTree();
            UpdateStatus($"✔ Animação '{baseName}.TOD' salva no projeto '{proj}'.");
            UpdateTodVisuals();
        }
        catch (Exception ex)
        {
            AppendLog($"✖ Erro ao importar animação: {ex.Message}");
        }
    }

    private async void OnImportAudioFileClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null) return;

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Importar Áudio / Música / Single para o Projeto PS1",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("Áudios Suportados (*.wav, *.vag, *.mp3, *.ogg)")
                    {
                        Patterns = AudioFilePatterns
                    },
                    new FilePickerFileType("Todos os Ficheiros (*.*)") { Patterns = AllFilesPatterns }
                }
            });

            if (files.Count == 0) return;

            string srcPath = files[0].Path.LocalPath;
            string fileName = Path.GetFileName(srcPath);
            string ext = Path.GetExtension(srcPath).ToLowerInvariant();
            string proj = TmdTargetProjectComboBox?.SelectedItem?.ToString() ?? Path.GetFileName(ProjectContext.ProjectDir);

            int catIdx = VagAudioCategoryComboBox?.SelectedIndex ?? 0;
            string catName = catIdx switch
            {
                0 => "Música (BGM)",
                1 => "Efeito Sonoro (SFX)",
                2 => "Single / Faixa CD",
                3 => "Instrumental",
                4 => "Unidade de Áudio",
                _ => "Áudio"
            };

            // Só dados reais: WAV PCM 16 bits (WavReader) ou VAG válido (VagDecoder). Nada é sintetizado (DT-05).
            short[] pcm;
            int sampleRate;
            byte[] vagBytes;
            string projectDir = Path.Combine(ProjectContext.WorkspaceRoot ?? Directory.GetCurrentDirectory(), "projects", proj);
            string baseName = Ps1Engine.Core.Assets.AssetCdStager.ToIsoBase(Path.GetFileNameWithoutExtension(srcPath)).ToLowerInvariant();
            try
            {
                if (ext == ".wav")
                {
                    var (wavPcm, wavRate) = Ps1Engine.Core.Assets.Audio.WavReader.Read(srcPath);
                    pcm = wavPcm;
                    sampleRate = (int)wavRate;
                    vagBytes = VagAdpcmEncoder.Encode(pcm, wavRate, baseName.ToUpperInvariant());
                    string srcDir = Path.Combine(projectDir, "assets", "source");
                    Directory.CreateDirectory(srcDir);
                    File.Copy(srcPath, Path.Combine(srcDir, baseName + ".wav"), true);
                }
                else if (ext == ".vag")
                {
                    vagBytes = File.ReadAllBytes(srcPath);
                    var (vagPcm, vagRate) = Ps1Engine.Core.Assets.Audio.VagDecoder.Decode(vagBytes);
                    pcm = vagPcm;
                    sampleRate = (int)vagRate;
                }
                else
                {
                    AppendLog($"✖ Formato '{ext}' não suportado. Converta para WAV PCM 16 bits (ex.: no Audacity) e importe de novo.");
                    UpdateStatus($"✖ Formato '{ext}' não suportado");
                    return;
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException)
            {
                AppendLog($"✖ Áudio '{fileName}' não pôde ser lido: {ex.Message}. Nada foi importado.");
                UpdateStatus("✖ Áudio inválido");
                return;
            }

            string vagDir = Path.Combine(projectDir, "assets", "audio");
            Directory.CreateDirectory(vagDir);
            string dstVag = Path.Combine(vagDir, baseName + ".vag");
            File.WriteAllBytes(dstVag, vagBytes);
            string dstFile = dstVag;
            AppendLog($"🎵 '{fileName}' → '{dstVag}' ({pcm.Length} amostras, {sampleRate} Hz, {vagBytes.Length} B).");

            // Atualiza o seletor de amostras do estúdio para permitir audição imediata com os ajustes
            int newSampleIdx = VagSampleSelector?.Items.Count ?? 4;
            _customPcmBuffers[newSampleIdx] = pcm;
            _customSampleRates[newSampleIdx] = sampleRate;

            string sampleItemName = $"📁 {baseName} ({catName})";
            if (VagSampleSelector != null)
            {
                VagSampleSelector.Items.Add(new ComboBoxItem { Content = sampleItemName });
                VagSampleSelector.SelectedIndex = newSampleIdx;
            }

            InitProjectTree();
            AppendLog($"💾 Áudio SPU: Ativo '{fileName}' [{catName}] salvo diretamente no projeto '{proj}' em '{dstFile}'.");
            UpdateStatus($"✔ Áudio '{fileName}' [{catName}] salvo em {dstFile}");
        }
        catch (Exception ex)
        {
            AppendLog($"✖ Erro ao importar áudio para o projeto: {ex.Message}");
        }
    }

    private void OnPlayTodClick(object? sender, RoutedEventArgs e)
    {
        _isTodPlaying = true;
        AppendLog("Animação TOD: Reprodução contínua iniciada (60 FPS interligado ao timer da engine).");
    }

    private void OnPauseTodClick(object? sender, RoutedEventArgs e)
    {
        _isTodPlaying = false;
        AppendLog(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Animação TOD: Reprodução pausada no quadro {_todFrame}."));
    }

    private void OnStepTodClick(object? sender, RoutedEventArgs e)
    {
        _isTodPlaying = false;
        _todFrame = (_todFrame + 1) % 61;
        if (TodFrameLabel != null) TodFrameLabel.Text = $"Quadro Atual: {_todFrame} / 60";
        if (TodTimelineSlider != null) TodTimelineSlider.Value = _todFrame;
        UpdateTodVisuals();
        AppendLog(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Animação TOD: Avançado 1 quadro (Quadro {_todFrame} / 60)."));
    }

    private void OnTodSliderChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (!_isTodPlaying)
        {
            _todFrame = (int)e.NewValue;
            if (TodFrameLabel != null) TodFrameLabel.Text = $"Quadro Atual: {_todFrame} / 60";
            UpdateTodVisuals();
        }
    }

    private void OnVagSampleChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (VagSampleSelector == null) return;
        _vagSampleIndex = VagSampleSelector.SelectedIndex;

        // os 4 primeiros são exemplos sintetizados no Studio (revisão de 17/11: antes mostravam endereços de SPU RAM
        // inventados); os importados mostram a taxa de verdade
        string info = _vagSampleIndex < 4
            ? "Exemplo sintetizado no Studio (não ocupa a SPU RAM do jogo)"
            : _customSampleRates.TryGetValue(_vagSampleIndex, out int taxa) ? $"Importado: {taxa} Hz, mono, salvo em assets/audio/" : "Importado";

        if (VagSampleInfoText != null) VagSampleInfoText.Text = info;
        UpdateVagWaveformDisplay();
        AppendLog($"Áudio VAG: Amostra {_vagSampleIndex} selecionada. Metadados e SPU RAM atualizados.");

        if (_isVagPlaying)
        {
            PlayDynamicVagSound();
        }
    }

    private void OnVagPitchChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        _vagPitchQ12 = (int)e.NewValue;
        double factor = _vagPitchQ12 / 4096.0;
        if (VagPitchLabel != null) VagPitchLabel.Text = $"Pitch Q12: {_vagPitchQ12} ({factor:0.00}x)";
        UpdateVagWaveformDisplay();

        if (_isVagPlaying)
        {
            PlayDynamicVagSound();
        }
    }

    private void OnVagVolumeChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        _vagVolumeHw = (int)e.NewValue;
        double pct = (_vagVolumeHw / 16383.0) * 100.0;
        if (VagVolumeLabel != null) VagVolumeLabel.Text = $"Volume: 0x{_vagVolumeHw:X4} ({pct:0}%)";
        UpdateVagWaveformDisplay();

        if (_isVagPlaying)
        {
            PlayDynamicVagSound();
        }
    }

    private void UpdateVagWaveformDisplay()
    {
        if (VagWaveformLine == null) return;
        double volScale = (_vagVolumeHw / 16383.0) * 45.0;
        double pitchFreq = (_vagPitchQ12 / 4096.0);
        var points = new List<Point>(64);

        if (_customPcmBuffers.TryGetValue(_vagSampleIndex, out var pcm) && pcm.Length > 0)
        {
            int step = Math.Max(1, pcm.Length / 64);
            for (int i = 0; i < 64; i++)
            {
                int sIdx = Math.Min(i * step, pcm.Length - 1);
                double normVal = (pcm[sIdx] / 32768.0) * Math.Sin((i * 0.2 * pitchFreq) + _vagTime);
                points.Add(new Point(10.0 + (i / 63.0) * 340.0, 65.0 - (normVal * volScale)));
            }
        }
        else
        {
            for (int i = 0; i < 64; i++)
            {
                double t = i / 63.0;
                double freqMod = _vagSampleIndex switch
                {
                    0 => Math.Sin((t * 22.0 * pitchFreq) + _vagTime) * Math.Exp(-t * 2.2),
                    1 => Math.Sin((t * 14.0 * pitchFreq) + _vagTime) * Math.Exp(-t * 4.0),
                    2 => (Math.Sin((t * 18.0 * pitchFreq) + _vagTime) * 0.7 + Math.Sin((t * 36.0 * pitchFreq) + _vagTime * 1.5) * 0.3) * (1.0 - t * 0.5),
                    3 => Math.Sin((t * 30.0 * pitchFreq) + _vagTime) * 0.6 + Math.Cos((t * 12.0 * pitchFreq) + _vagTime * 0.8) * 0.4,
                    _ => Math.Sin((t * 20.0 * pitchFreq) + _vagTime) * Math.Exp(-t * 2.0)
                };
                points.Add(new Point(10.0 + t * 340.0, 65.0 - (freqMod * volScale)));
            }
        }
        VagWaveformLine.Points = points;
    }

    private void RenderVagSpectrum()
    {
        if (VagSpectrumCanvas == null) return;
        VagSpectrumCanvas.Children.Clear();

        double barWidth = 16.0;
        double spacing = 5.0;
        double startX = 14.0;

        for (int i = 0; i < 16; i++)
        {
            double h = _isVagPlaying ? _vagSpectrumBars[i] : 2.0;
            var bar = new Avalonia.Controls.Shapes.Rectangle
            {
                Width = barWidth,
                Height = Math.Max(2.0, h),
                Fill = new SolidColorBrush(Color.FromArgb(140, 250, 179, 135)),
                RadiusX = 2,
                RadiusY = 2
            };
            Canvas.SetLeft(bar, startX + i * (barWidth + spacing));
            Canvas.SetTop(bar, 125.0 - Math.Max(2.0, h));
            VagSpectrumCanvas.Children.Add(bar);
        }
    }

    private static readonly byte[] WavRiffTag = [(byte)'R', (byte)'I', (byte)'F', (byte)'F'];
    private static readonly byte[] WavWaveTag = [(byte)'W', (byte)'A', (byte)'V', (byte)'E'];
    private static readonly byte[] WavFmtTag = [(byte)'f', (byte)'m', (byte)'t', (byte)' '];
    private static readonly byte[] WavDataTag = [(byte)'d', (byte)'a', (byte)'t', (byte)'a'];

    private void PlayDynamicVagSound()
    {
        try
        {
            _vagAudio.Parar();
            _vagSoundStream?.Dispose();

            double pitchMultiplier = Math.Clamp(_vagPitchQ12 / 4096.0, 0.25, 4.0);
            double volumeNorm = Math.Clamp(_vagVolumeHw / 16383.0, 0.0, 1.0);

            if (_customPcmBuffers.TryGetValue(_vagSampleIndex, out var customPcm) && customPcm.Length > 0)
            {
                int origRate = _customSampleRates.TryGetValue(_vagSampleIndex, out int r) ? r : 22050;
                int customRate = Math.Clamp((int)(origRate * pitchMultiplier), 4000, 96000);
                int customSamples = customPcm.Length;

                _vagSoundStream = new MemoryStream();
                using (var customWriter = new BinaryWriter(_vagSoundStream, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    int subChunk2 = customSamples * 2;
                    int chunk = 36 + subChunk2;

                    customWriter.Write(WavRiffTag);
                    customWriter.Write(chunk);
                    customWriter.Write(WavWaveTag);

                    customWriter.Write(WavFmtTag);
                    customWriter.Write(16);
                    customWriter.Write((short)1);
                    customWriter.Write((short)1);
                    customWriter.Write(customRate);
                    customWriter.Write(customRate * 2);
                    customWriter.Write((short)2);
                    customWriter.Write((short)16);

                    customWriter.Write(WavDataTag);
                    customWriter.Write(subChunk2);

                    for (int s = 0; s < customSamples; s++)
                    {
                        short pcmVal = (short)Math.Clamp((int)(customPcm[s] * volumeNorm), -32768, 32767);
                        customWriter.Write(pcmVal);
                    }
                }

                if (!_vagAudio.Tocar(_vagSoundStream.ToArray(), out string? erroVagCustom))
                    AppendLog($"[SPU AUDIO]: {erroVagCustom}");
                return;
            }

            int sampleRate = _vagSampleIndex switch
            {
                1 => 11025,
                3 => 44100,
                _ => 22050
            };

            double duration = _vagSampleIndex switch
            {
                0 => 0.6,
                1 => 0.4,
                2 => 1.2,
                3 => 1.8,
                _ => 0.8
            };

            int totalSamples = (int)(sampleRate * duration);
            pitchMultiplier = Math.Clamp(_vagPitchQ12 / 4096.0, 0.25, 4.0);
            double baseFreq = _vagSampleIndex switch
            {
                0 => 440.0 * pitchMultiplier,
                1 => 160.0 * pitchMultiplier,
                2 => 220.0 * pitchMultiplier,
                3 => 110.0 * pitchMultiplier,
                _ => 330.0 * pitchMultiplier
            };

            volumeNorm = Math.Clamp(_vagVolumeHw / 16383.0, 0.0, 1.0);
            short maxAmp = (short)(32767 * volumeNorm);

            _vagSoundStream = new MemoryStream();
            using (var writer = new BinaryWriter(_vagSoundStream, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                int subChunk2Size = totalSamples * 2;
                int chunkSize = 36 + subChunk2Size;

                writer.Write(WavRiffTag);
                writer.Write(chunkSize);
                writer.Write(WavWaveTag);

                writer.Write(WavFmtTag);
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(sampleRate);
                writer.Write(sampleRate * 2);
                writer.Write((short)2);
                writer.Write((short)16);

                writer.Write(WavDataTag);
                writer.Write(subChunk2Size);

                for (int i = 0; i < totalSamples; i++)
                {
                    double t = (double)i / sampleRate;
                    double progress = (double)i / totalSamples;
                    double sampleVal = 0.0;

                    switch (_vagSampleIndex)
                    {
                        case 0:
                            {
                                double env = Math.Exp(-progress * 5.0);
                                double sweepFreq = baseFreq * (1.0 + 2.0 * Math.Exp(-progress * 8.0));
                                double sine = Math.Sin(2.0 * Math.PI * sweepFreq * t);
                                double noise = ((i % 17) / 8.5) - 1.0;
                                sampleVal = (sine * 0.7 + noise * 0.3) * env;
                                break;
                            }
                        case 1:
                            {
                                double env = Math.Exp(-progress * 14.0);
                                double pulse = Math.Sin(2.0 * Math.PI * baseFreq * t);
                                double noise = ((i % 23) / 11.5) - 1.0;
                                sampleVal = (pulse * 0.6 + noise * 0.4) * env;
                                break;
                            }
                        case 2:
                            {
                                double env = Math.Sin(Math.PI * progress);
                                double creakMod = 1.0 + 0.3 * Math.Sin(2.0 * Math.PI * 18.0 * t);
                                double s1 = Math.Sin(2.0 * Math.PI * baseFreq * creakMod * t);
                                double s2 = Math.Sin(2.0 * Math.PI * (baseFreq * 2.3) * t);
                                sampleVal = (s1 * 0.6 + s2 * 0.4) * env;
                                break;
                            }
                        case 3:
                            {
                                double env = Math.Sin(Math.PI * Math.Pow(progress, 0.7));
                                double lfo = Math.Sin(2.0 * Math.PI * 1.5 * t);
                                double s1 = Math.Sin(2.0 * Math.PI * (baseFreq + lfo * 8.0) * t);
                                double s2 = Math.Cos(2.0 * Math.PI * (baseFreq * 1.5) * t);
                                sampleVal = (s1 * 0.7 + s2 * 0.3) * env;
                                break;
                            }
                        default:
                            {
                                double env = Math.Exp(-progress * 3.0);
                                sampleVal = Math.Sin(2.0 * Math.PI * baseFreq * t) * env;
                                break;
                            }
                    }

                    short pcm = (short)Math.Clamp((int)(sampleVal * maxAmp), -32768, 32767);
                    writer.Write(pcm);
                }
            }

            if (!_vagAudio.Tocar(_vagSoundStream.ToArray(), out string? erroVag))
                AppendLog($"[SPU AUDIO]: {erroVag}");
        }
        catch (Exception ex)
        {
            AppendLog($"[SPU AUDIO]: Falha na síntese: {ex.Message}");
        }
    }

    private void OnPlayVagClick(object? sender, RoutedEventArgs e)
    {
        _isVagPlaying = true;
        _vagProgress = 0.0;
        if (BtnPlayVag != null) BtnPlayVag.Content = "⏸ Tocando...";
        if (VagVoiceStatusBadge != null)
        {
            VagVoiceStatusBadge.Text = "Voz 0: KEY ON (SPU DMA4)";
            VagVoiceStatusBadge.Foreground = Tema.Pincel("#A6E3A1");
        }
        AppendLog($"Áudio VAG: Disparo KEY ON na Voz 0 SPU | Amostra {_vagSampleIndex} | Pitch={_vagPitchQ12} | Vol=0x{_vagVolumeHw:X4}.");
        PlayDynamicVagSound();
    }

    private void OnStopVagClick(object? sender, RoutedEventArgs e)
    {
        _isVagPlaying = false;
        _vagProgress = 0.0;
        _vagTime = 0.0;
        _vagAudio.Parar();
        if (VagPlayheadLine != null) Canvas.SetLeft(VagPlayheadLine, 10.0);
        if (BtnPlayVag != null) BtnPlayVag.Content = "▶ Tocar Amostra";
        if (VagVoiceStatusBadge != null)
        {
            VagVoiceStatusBadge.Text = "Voz 0: KEY OFF (Repouso)";
            VagVoiceStatusBadge.Foreground = Tema.Pincel("#BAC2DE");
        }
        if (VagWaveformStatusText != null)
        {
            VagWaveformStatusText.Text = "ADPCM Real-Time Waveform (SPU Ch 0)";
        }
        for (int i = 0; i < 16; i++) _vagSpectrumBars[i] = 2.0;
        RenderVagSpectrum();
        UpdateVagWaveformDisplay();
        AppendLog("Áudio VAG: Disparo KEY OFF na Voz 0 SPU (Hardware mudo).");
    }

    /// <summary>Grava o modo de reverb da SPU na sala selecionada do grafo (vai para world_rooms_data.c no próximo build).</summary>
    private void SetSelectedRoomReverb(byte mode, string label)
    {
        if (_selectedRoomNode == null)
        {
            AppendLog("Selecione uma sala no Grafo de Salas para definir o reverb.");
            return;
        }
        _selectedRoomNode.ReverbMode = mode;
        _selectedRoomNode.ReverbManual = true; // à mão: o build não troca pelo tamanho (item 52b)
        AppendLog($"Reverb da sala '{_selectedRoomNode.Name}' = {label} (modo {mode}); será gravado em world_rooms_data.c no próximo build do grafo.");
    }

    /// <summary>Grava o preset de atmosfera (neblina da GTE, cor de fundo e FOV) na sala selecionada do grafo.</summary>
    private void SetSelectedRoomAtmosphere(byte id)
    {
        if (_selectedRoomNode == null)
        {
            AppendLog("Selecione uma sala no Grafo de Salas para definir a atmosfera.");
            return;
        }
        var p = Ps1Engine.Core.Silicon.Ps1AtmospherePresets.All[id];
        _selectedRoomNode.Atmosphere = id;
        string detail = p.HasFog
            ? $"neblina de {p.NearZ / Ps1Engine.Core.Silicon.Ps1AtmospherePresets.UnitsPerMeter} m a {p.FarZ / Ps1Engine.Core.Silicon.Ps1AtmospherePresets.UnitsPerMeter} m, "
              + $"cor ({p.R}, {p.G}, {p.B}), H = {Ps1Engine.Core.Silicon.Ps1AtmospherePresets.EffectiveH(p)}"
            : "sem neblina";
        AppendLog($"Atmosfera da sala '{_selectedRoomNode.Name}' = {p.Name} ({detail}); será gravada em world_rooms_data.c no próximo build do grafo.");
    }

    private void OnAtmosphereClearClick(object? sender, RoutedEventArgs e) => SetSelectedRoomAtmosphere(0);

    private void OnAtmosphereSilentHillClick(object? sender, RoutedEventArgs e) => SetSelectedRoomAtmosphere(1);

    private void OnAtmosphereResidentEvilClick(object? sender, RoutedEventArgs e) => SetSelectedRoomAtmosphere(2);

    private void OnAtmosphereMgsClick(object? sender, RoutedEventArgs e) => SetSelectedRoomAtmosphere(3);

    private void OnReverbOffClick(object? sender, RoutedEventArgs e) => SetSelectedRoomReverb(0, "Off");

    /// <summary>O reverb automático (item 52b): o build escolhe pelo volume da sala (SpuReverbPresets.ModoPeloVolume).</summary>
    private void OnReverbAutoClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedRoomNode == null)
        {
            AppendLog("Selecione uma sala no Grafo de Salas para definir o reverb.");
            return;
        }
        _selectedRoomNode.ReverbManual = false;
        AppendLog($"Reverb da sala '{_selectedRoomNode.Name}' = automático: o build escolhe pelo volume da sala (do Studio Small na sala pequena ao Space Echo na enorme).");
    }

    private void OnReverbRoomClick(object? sender, RoutedEventArgs e) => SetSelectedRoomReverb(1, "Room");

    private void OnReverbStudioSmallClick(object? sender, RoutedEventArgs e) => SetSelectedRoomReverb(2, "Studio Small");

    private void OnReverbStudioMedClick(object? sender, RoutedEventArgs e) => SetSelectedRoomReverb(3, "Studio Medium");

    private void OnReverbHallClick(object? sender, RoutedEventArgs e) => SetSelectedRoomReverb(5, "Hall");

    private void OnReverbSpaceClick(object? sender, RoutedEventArgs e) => SetSelectedRoomReverb(6, "Space");

    private void OnTmdWireframeClick(object? sender, RoutedEventArgs e)
    {
        _isTmdWireframe = !_isTmdWireframe;
        if (TmdWireframeBadge != null)
        {
            TmdWireframeBadge.Text = _isTmdWireframe ? "Modo: Wireframe GTE" : "Modo: Sombreado Flat (FT3)";
            TmdWireframeBadge.Foreground = new SolidColorBrush(_isTmdWireframe ? Color.Parse("#F9E2AF") : Color.Parse("#6C7086"));
        }
        AppendLog(_isTmdWireframe
            ? "Visualizador TMD: Modo de renderização alternado para Wireframe (Linhas GTE)."
            : "Visualizador TMD: Modo de renderização alternado para Sombreado Flat (Polígonos FT3).");
    }

    #endregion

    #region Integração dos Capítulos 1, 2 e 3: Árvore de Assets, Importação 3D e Compilação TMD

    private static int GetCanonicalPriority(string name, bool isDir)
    {
        if (isDir)
        {
            return name.ToLowerInvariant() switch
            {
                "src" => 10,
                "include" => 20,
                "assets" => 30,
                "textures" => 31,
                "models" => 32,
                "audio" => 33,
                "cd_audio" => 34,
                "animations" => 35,
                "cd" => 40,
                "bios" => 50,
                "build" => 60,
                "output" => 70,
                _ => 80
            };
        }
        else
        {
            if (name.Equals("Makefile", StringComparison.OrdinalIgnoreCase)) return 90;
            if (name.Equals("SYSTEM.CNF", StringComparison.OrdinalIgnoreCase)) return 91;
            string ext = Path.GetExtension(name).ToLowerInvariant();
            return ext switch
            {
                ".exe" => 95,
                ".c" or ".h" or ".s" => 100,
                ".tim" or ".png" => 110,
                ".tmd" or ".obj" => 120,
                ".vag" or ".wav" => 130,
                ".tod" => 140,
                ".map" => 145,
                ".bin" or ".cue" => 150,
                _ => 160
            };
        }
    }

    private static string GetFileGlyph(string name, bool isDir)
    {
        if (isDir) return "📁";
        string ext = Path.GetExtension(name).ToLowerInvariant();
        if (name.Equals("Makefile", StringComparison.OrdinalIgnoreCase)) return "⚙";
        return ext switch
        {
            ".c" or ".h" or ".s" => "📄",
            ".tim" or ".png" => "🎨",
            ".tmd" or ".obj" => "📐",
            ".vag" or ".wav" => "🎵",
            ".tod" => "🎬",
            ".exe" => "🎮",
            ".map" => "🗺",
            ".bin" or ".cue" or ".iso" => "💿",
            ".cnf" => "⚙",
            _ => "📄"
        };
    }

    private void InitProjectTree()
    {
        try
        {
            string targetDir = !string.IsNullOrEmpty(_currentProjectPath) && Directory.Exists(_currentProjectPath)
                ? _currentProjectPath
                : ProjectContext.ProjectDir;

            if (!Directory.Exists(targetDir))
            {
                ScaffoldProjectStructure("MeuJogoPS1");
            }

            LoadProjectTreeFromPath(targetDir);
        }
        catch (Exception ex)
        {
            AppendLog($"✖ Falha ao inicializar árvore: {ex.Message}");
        }
    }

    private static ProjectTreeItem BuildTreeItemFromDirectory(string dirPath, List<string>? errors = null)
    {
        var dirInfo = new DirectoryInfo(dirPath);
        var dirNode = new ProjectTreeItem
        {
            Name = dirInfo.Name,
            FullPath = dirInfo.FullName,
            IsDirectory = true,
            Glyph = "📁",
            Priority = GetCanonicalPriority(dirInfo.Name, true)
        };

        var subItems = new List<ProjectTreeItem>();
        try
        {
            foreach (var dir in dirInfo.GetDirectories())
            {
                if (dir.Name.StartsWith('.') || dir.Name.Equals("bin", StringComparison.OrdinalIgnoreCase) || dir.Name.Equals("obj", StringComparison.OrdinalIgnoreCase))
                    continue;
                subItems.Add(BuildTreeItemFromDirectory(dir.FullName, errors));
            }
            foreach (var file in dirInfo.GetFiles())
            {
                if (file.Name.StartsWith('.')) continue;
                subItems.Add(new ProjectTreeItem
                {
                    Name = file.Name,
                    FullPath = file.FullName,
                    IsDirectory = false,
                    Glyph = GetFileGlyph(file.Name, false),
                    Priority = GetCanonicalPriority(file.Name, false)
                });
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // árvore incompleta: avisa em vez de esconder (DT-29)
            errors?.Add($"{dirInfo.FullName}: {ex.Message}");
        }

        foreach (var item in subItems.OrderBy(i => i.Priority).ThenBy(i => i.Name, StringComparer.Ordinal))
        {
            dirNode.Children.Add(item);
        }

        return dirNode;
    }

    private void OnExpandAllTreeClick(object? sender, RoutedEventArgs e)
    {
        if (ProjectFolderTreeView == null) return;
        foreach (TreeViewItem item in ProjectFolderTreeView.GetRealizedContainers().OfType<TreeViewItem>().ToList())
        {
            ProjectFolderTreeView.ExpandSubTree(item);
        }
        UpdateStatus("● Árvore expandida.");
    }

    private void OnCollapseAllTreeClick(object? sender, RoutedEventArgs e)
    {
        if (ProjectFolderTreeView == null) return;
        foreach (TreeViewItem item in ProjectFolderTreeView.GetRealizedContainers().OfType<TreeViewItem>().ToList())
        {
            ProjectFolderTreeView.CollapseSubTree(item);
        }
        UpdateStatus("● Árvore recolhida.");
    }

    private void OnRefreshTreeClick(object? sender, RoutedEventArgs e)
    {
        InitProjectTree();
        AppendLog("Árvore de Projeto: Recarregada a partir do disco.");
        UpdateStatus("● Árvore de arquivos atualizada.");
    }

    private async void OnContextAddAssetClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel != null)
            {
                var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Adicionar Ativo ao Projeto PS1",
                    AllowMultiple = false
                });

                if (files.Count > 0)
                {
                    string srcPath = files[0].Path.LocalPath;
                    string fileName = Path.GetFileName(srcPath);
                    string targetFolder = Path.Combine(ProjectContext.ProjectDir, "assets");
                    if (fileName.EndsWith(".tmd", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".obj", StringComparison.OrdinalIgnoreCase))
                        targetFolder = Path.Combine(targetFolder, "models");
                    else if (fileName.EndsWith(".tim", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                        targetFolder = Path.Combine(targetFolder, "textures");
                    else if (fileName.EndsWith(".vag", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                        targetFolder = Path.Combine(targetFolder, "audio");

                    Directory.CreateDirectory(targetFolder);
                    string dstPath = Path.Combine(targetFolder, fileName);
                    File.Copy(srcPath, dstPath, true);

                    RebuildProjectAssets();
                    InitProjectTree();
                    AppendLog($"📥 Ativo adicionado: {fileName} -> {targetFolder}");
                    UpdateStatus($"✔ Ativo importado: {fileName}");
                }
            }
        }
        catch (Exception ex)
        {
            AppendLog($"✖ Erro ao adicionar ativo: {ex.Message}");
        }
    }

    private void OnContextNewFolderClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            string baseFolder = Path.Combine(ProjectContext.ProjectDir, "assets");
            string newFolder = Path.Combine(baseFolder, "nova_pasta");
            int counter = 1;
            while (Directory.Exists(newFolder))
            {
                newFolder = Path.Combine(baseFolder, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"nova_pasta_{counter++}"));
            }
            Directory.CreateDirectory(newFolder);
            InitProjectTree();
            AppendLog($"📁 Nova subpasta criada: {Path.GetFileName(newFolder)}");
            UpdateStatus("✔ Nova subpasta criada.");
        }
        catch (Exception ex)
        {
            AppendLog($"✖ Erro ao criar subpasta: {ex.Message}");
        }
    }

    private void OnContextOpenAssetClick(object? sender, RoutedEventArgs e)
    {
        if (ProjectFolderTreeView?.SelectedItem is ProjectTreeItem item)
        {
            if (item.Name.EndsWith(".c", StringComparison.OrdinalIgnoreCase) || item.Name.EndsWith(".h", StringComparison.OrdinalIgnoreCase))
            {
                if (File.Exists(item.FullPath))
                {
                    string code = File.ReadAllText(item.FullPath);
                    if (CodeEditor != null) CodeEditor.Text = code;
                    SelectMainTab("📝");
                    AppendLog($"🔍 Aberto no Editor C: {item.Name}");
                }
            }
            else if (Ps1Engine.Core.Scene.ModelLoader.IsSupported(item.FullPath))
            {
                LoadMeshIntoViewport(item.FullPath);
            }
        }
    }

    // DSU2 (16/11/2026): antes apagava a pasta inteira na hora, sem perguntar e sem volta (Directory.Delete recursivo).
    // Agora pergunta, diz o que vai sumir e manda para a Lixeira do Windows, de onde dá para recuperar.
    private async void OnContextDeleteAssetClick(object? sender, RoutedEventArgs e)
    {
        if (ProjectFolderTreeView?.SelectedItem is not ProjectTreeItem item) return;
        await ApagarDoProjetoAsync(item);
    }

    internal async Task<bool> ApagarDoProjetoAsync(ProjectTreeItem item)
    {
        bool pasta = item.IsDirectory && Directory.Exists(item.FullPath);
        if (!pasta && !File.Exists(item.FullPath)) return false;
        string texto = pasta
            ? $"A pasta \"{item.Name}\" e tudo o que está dentro dela ({ContarArquivos(item.FullPath)} arquivo(s)) vão para a Lixeira do Windows. Dá para recuperar de lá."
            : $"O arquivo \"{item.Name}\" vai para a Lixeira do Windows. Dá para recuperar de lá. Se uma sala usa este arquivo, ela fica sem ele.";
        if (!await Confirmacao.Perguntar(this, pasta ? "Apagar a pasta?" : "Apagar o arquivo?", texto, "Mandar para a Lixeira")) return false;
        if (!pasta && _hasLoadedMesh && _loadedMeshPath.Equals(item.FullPath, StringComparison.OrdinalIgnoreCase))
        {
            UnloadMeshFromViewport();
        }
        string? falha = Lixeira.Mandar(item.FullPath);
        if (falha != null)
        {
            AppendLog($"✖ Não apagado ({item.Name}): {falha}");
            UpdateStatus($"✖ {item.Name} não foi apagado: {falha}");
            return false;
        }
        AppendLog($"🗑 {(pasta ? "Pasta" : "Arquivo")} mandado para a Lixeira: {item.FullPath}");
        RebuildProjectAssets();
        InitProjectTree();
        UpdateStatus($"✔ {item.Name} foi para a Lixeira.");
        return true;
    }

    private static int ContarArquivos(string pasta)
    {
        try
        {
            return Directory.GetFiles(pasta, "*", SearchOption.AllDirectories).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private async void OnImportModel3DClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel != null)
            {
                var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Importar Modelo 3D (.OBJ / .TMD)",
                    AllowMultiple = false,
                    FileTypeFilter = new List<FilePickerFileType>
                    {
                        new("Modelos 3D PS1 (*.obj, *.tmd)")
                        {
                            Patterns = Ps1Engine.Core.Scene.ModelLoader.FilePatterns
                        },
                        new("Todos os Arquivos")
                        {
                            Patterns = AllFilesPatterns
                        }
                    }
                });

                if (files.Count > 0)
                {
                    string path = files[0].Path.LocalPath;
                    LoadMeshIntoViewport(path);

                    if (_hasLoadedMesh)
                    {
                        ImportActiveMeshIntoProject(ProjectContext.ProjectDir);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            AppendLog($"✖ Falha ao importar modelo 3D: {ex.Message}");
        }
    }


    /// <summary>Valida os assets e os copia para cd/ASSETS (AssetCdStager). Não toca em src/ (bug R-32).</summary>
    private void RebuildProjectAssets()
    {
        var staged = Ps1Engine.Core.Assets.AssetCdStager.Stage(ProjectContext.ProjectDir);
        foreach (string err in staged.Errors)
        {
            AppendLog($"✖ Asset inválido: {err}");
        }
        if (staged.Success)
        {
            AppendLog($"✔ {staged.Staged.Count} asset(s) validados e copiados para cd/ASSETS (include/assets_cd_paths.h).");
        }
    }

    #endregion
}
