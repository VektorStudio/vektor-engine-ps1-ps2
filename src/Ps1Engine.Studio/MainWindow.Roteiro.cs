using System.Globalization;
using System.Numerics;
using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// Game Director, submódulo 6: Roteiro do jogo (<c>game_flow.json</c>). Tela de início (título, "aperte START",
/// rodapé), a sala e a área do final, as linhas da tela do final e quanto tempo ela fica; a prévia mostra como a fonte
/// da BIOS escreve (36 colunas, sem acento). A área do final também se marca pelo Viewport (objeto ativo) e aparece lá
/// como uma caixa. O build gera o C (GameFlowCodegen) junto com as salas.
/// </summary>
public partial class MainWindow
{
    private GameFlowDef _flow = new();
    private string? _flowProject;

    /// <summary>O roteiro do projeto aberto (lido uma vez por projeto).</summary>
    internal GameFlowDef GameFlow
    {
        get
        {
            string? dir = ProjectContext.ProjectDir;
            if (dir != _flowProject)
            {
                _flowProject = dir;
                try
                {
                    _flow = dir != null ? GameFlowDef.Load(dir) : new GameFlowDef();
                }
                catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
                {
                    AppendLog($"✖ game_flow.json ilegível: {ex.Message} (usando o roteiro padrão).");
                    _flow = new GameFlowDef();
                }
            }
            return _flow;
        }
    }

    private bool SaveGameFlow(GameFlowDef next, string label)
    {
        List<string> problems = next.Validate(WorldFromGraph());
        if (problems.Count > 0)
        {
            UpdateStatus("✖ " + string.Join("; ", problems) + ".", "#F38BA8"); // os campos ficam como a pessoa digitou, para corrigir
            return false;
        }
        if (ProjectContext.ProjectDir is not { } dir) return false;
        next.Save(dir);
        _flow = next;
        _flowProject = dir;
        RefreshFlowPanel();
        RefreshRoomPanel();
        UpdateStatus($"✔ Roteiro do jogo: {label} (game_flow.json; o build gera o C).");
        return true;
    }


    internal void RefreshFlowPanel()
    {
        RefreshFlashPanel();
        GameFlowDef f = GameFlow;
        if (FlowTitleBox == null) return;
        FlowTitleBox.Text = f.Title;
        if (FlowPressStartBox != null) FlowPressStartBox.Text = f.PressStart;
        if (FlowFooterBox != null) FlowFooterBox.Text = f.Footer;
        if (FlowVersionBox != null) FlowVersionBox.Text = f.Version;
        if (FlowLoadingTextBox != null) FlowLoadingTextBox.Text = f.LoadingText;
        if (FlowLoadingFramesBox != null) FlowLoadingFramesBox.Text = f.LoadingMinFrames.ToString(CultureInfo.InvariantCulture);
        if (FlowEndingRoomCombo != null)
        {
            var names = new List<string> { "(sem final)" };
            names.AddRange(_roomNodes.Select(n => $"Sala {n.Id}: {n.Name}"));
            FlowEndingRoomCombo.ItemsSource = names;
            int idx = _roomNodes.FindIndex(n => n.Id == f.EndingRoom);
            FlowEndingRoomCombo.SelectedIndex = idx >= 0 ? idx + 1 : 0;
        }
        if (FlowEndingMinBox != null) FlowEndingMinBox.Text = V3(f.EndingMin);
        if (FlowEndingMaxBox != null) FlowEndingMaxBox.Text = V3(f.EndingMax);
        if (FlowEndingLinesBox != null) FlowEndingLinesBox.Text = string.Join('\n', f.EndingLines);
        if (FlowEndingSecondsBox != null) FlowEndingSecondsBox.Text = f.EndingSeconds.ToString(CultureInfo.InvariantCulture);
        if (FlowStartBox != null) FlowStartBox.Text = V3(f.StartPosition);
        if (FlowPreviewText != null) FlowPreviewText.Text = Preview(f);
    }

    /// <summary>Como a fonte da BIOS escreve as telas do roteiro (36 colunas, sem acento).</summary>
    internal static string Preview(GameFlowDef f)
    {
        static string Center(string s)
        {
            string t = GameFlowDef.ForBiosFont(s);
            return new string(' ', Math.Max(0, (36 - t.Length) / 2)) + t;
        }
        var sb = new StringBuilder();
        sb.AppendLine("── tela de início ──────────────────");
        sb.AppendLine().AppendLine(Center(f.Title)).AppendLine().AppendLine().AppendLine(Center(f.PressStart)).AppendLine().AppendLine(Center(f.Footer));
        sb.AppendLine().AppendLine(Center(GameFlowCodegen.VersionText(ProjectContext.ProjectDir ?? ".", f)));
        sb.AppendLine().AppendLine("── tela do final ───────────────────");
        if (f.EndingRoom == 0) sb.AppendLine("(sem final: o jogo não termina)");
        else
        {
            foreach (string l in f.EndingLines) sb.AppendLine(Center(l)).AppendLine();
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"({f.EndingSeconds} s, depois os créditos e a tela de início)"));
        }
        return sb.ToString();
    }

    /// <summary>Aplica os campos do submódulo 6 (inválido: recusa e mostra o motivo).</summary>
    internal bool ApplyFlowFields()
    {
        GameFlowDef next = GameFlow.Clone();
        next.Title = FlowTitleBox?.Text ?? next.Title;
        next.PressStart = FlowPressStartBox?.Text ?? next.PressStart;
        next.Footer = FlowFooterBox?.Text ?? next.Footer;
        next.Version = FlowVersionBox?.Text?.Trim() ?? next.Version;
        next.LoadingText = FlowLoadingTextBox?.Text ?? next.LoadingText;
        if (FlowLoadingFramesBox != null)
        {
            if (!int.TryParse(FlowLoadingFramesBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int lf))
            {
                UpdateStatus("✖ Roteiro: o mínimo da tela de carregamento é um número inteiro de quadros.", "#F38BA8");
                return false;
            }
            next.LoadingMinFrames = lf;
        }
        int ri = FlowEndingRoomCombo?.SelectedIndex ?? 0;
        next.EndingRoom = ri >= 1 && ri <= _roomNodes.Count ? _roomNodes[ri - 1].Id : 0;
        static float[]? Nums(TextBox? b)
        {
            string[] parts = (b?.Text ?? string.Empty).Replace(',', '.').Split([' ', ';'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 3) return null;
            var v = new float[3];
            for (int i = 0; i < 3; i++) if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return null;
            return v;
        }
        float[]? mn = Nums(FlowEndingMinBox), mx = Nums(FlowEndingMaxBox), start = Nums(FlowStartBox);
        if (start == null)
        {
            UpdateStatus("✖ Roteiro: a posição inicial é 'x y z' em metros.", "#F38BA8");
            return false;
        }
        next.StartPosition = start;
        if (mn == null || mx == null)
        {
            UpdateStatus("✖ Roteiro: a área do final é 'x y z' em metros no mínimo e no máximo.", "#F38BA8");
            return false;
        }
        next.EndingMin = mn;
        next.EndingMax = mx;
        next.EndingLines = (FlowEndingLinesBox?.Text ?? string.Empty).Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n').ToList();
        while (next.EndingLines.Count > 0 && next.EndingLines[^1].Length == 0) next.EndingLines.RemoveAt(next.EndingLines.Count - 1);
        if (!int.TryParse(FlowEndingSecondsBox?.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int secs))
        {
            UpdateStatus("✖ Roteiro: segundos do final é um número inteiro.", "#F38BA8");
            return false;
        }
        next.EndingSeconds = secs;
        return SaveGameFlow(next, "salvo");
    }

    private void OnFlowSaveClick(object? sender, RoutedEventArgs e) => ApplyFlowFields();

    /// <summary>Viewport: a área do final passa a ser a caixa do objeto ativo, nesta sala.</summary>
    internal bool SetEndingFromActiveObject()
    {
        if (ViewportRoom is not { } room || Scene.Active is not { } a || BoundsOf([a]) is not { } b)
        {
            UpdateStatus("Abra uma sala e clique num objeto (ex.: um cubo na porta de saída) para marcar o final do jogo.");
            return false;
        }
        GameFlowDef next = GameFlow.Clone();
        next.EndingRoom = room.Id;
        next.EndingMin = [MathF.Round(b.Min.X, 2), MathF.Round(b.Min.Y, 2), MathF.Round(b.Min.Z, 2)];
        next.EndingMax = [MathF.Round(b.Max.X, 2), MathF.Round(b.Max.Y, 2), MathF.Round(b.Max.Z, 2)];
        if (next.EndingMax[1] < 0) next.EndingMax[1] = 0; // os pés do jogador ficam no chão (Y = 0)
        if (next.EndingMin[1] > -0.5f) next.EndingMin[1] = -2; // e a área sobe do chão
        return SaveGameFlow(next, $"final na sala {room.Id} = caixa de '{a.Name}'");
    }

    private void OnEndingFromObjectClick(object? sender, RoutedEventArgs e) => SetEndingFromActiveObject();

    /// <summary>A caixa do final no Viewport, se o final é nesta sala.</summary>
    private void AddEndingOverlay(RoomGraphNode room)
    {
        GameFlowDef f = GameFlow;
        if (Viewport3D == null || f.EndingRoom != room.Id || f.EndingMin is not { Length: 3 } || f.EndingMax is not { Length: 3 }) return;
        Viewport3D.Overlays.Add(new ViewportOverlay(new Vector3(f.EndingMin[0], f.EndingMin[1], f.EndingMin[2]),
            new Vector3(f.EndingMax[0], f.EndingMax[1], f.EndingMax[2]), Color.Parse("#A6E3A1"), "Final do jogo"));
    }
}
