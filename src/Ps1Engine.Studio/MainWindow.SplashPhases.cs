using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio;

/// <summary>
/// Abertura em fases (Game Director → Introdução): a lista de fases do roteiro (game_flow.json → SplashPhases), cada
/// uma com cor de fundo, imagem (PNG/BMP/JPG convertida para TIM de 16 bits), som, faixa, tempos e curva. Genérica: a
/// arte e o som são do projeto. Cada mudança válida é gravada na hora.
/// </summary>
public partial class MainWindow
{
    private ListBox? _phList;
    private StackPanel? _phForm;
    private TextBlock? _phStatus;

    internal IReadOnlyList<SplashPhase> SplashPhaseItems => GameFlow.SplashPhases;

    /// <summary>Monta o editor de fases embaixo da abertura do estúdio.</summary>
    private void InitSplashPhasesEditor()
    {
        if (DirectorIntroExportFeedback?.Parent is not Panel host || _phList != null) return;
        var box = new StackPanel { Spacing = 6, Margin = new Thickness(0, 10, 0, 0) };
        box.Children.Add(new TextBlock { Text = "Abertura em fases (depois da do estúdio)", FontWeight = FontWeight.Bold, Foreground = Tema.Pincel("#89B4FA"), FontSize = 12 });
        box.Children.Add(new TextBlock
        {
            Text = "Cada fase: cor de fundo, imagem opcional, som ou faixa do CD, aparecer/ficar/sumir (quadros, 60/s) e a curva (suave começa e termina devagar). A arte e o som são do seu projeto.",
            TextWrapping = TextWrapping.Wrap, Foreground = Tema.Pincel("#A6ADC8"), FontSize = 11,
        });
        var row = new WrapPanel();
        Button Btn(string t, Action a)
        {
            var b = new Button { Content = t, FontSize = 11, Padding = new Thickness(8, 4), Margin = new Thickness(0, 0, 4, 4), Background = Tema.Pincel("#313244"), Foreground = Tema.Pincel("#CDD6F4") };
            b.Click += (_, _) => a();
            return b;
        }
        row.Children.Add(Btn("＋ Fase", AddSplashPhase));
        row.Children.Add(Btn("Apagar fase", () => RemoveSplashPhase(_phList?.SelectedIndex ?? -1)));
        row.Children.Add(Btn("▲", () => MoveSplashPhase(_phList?.SelectedIndex ?? -1, -1)));
        row.Children.Add(Btn("▼", () => MoveSplashPhase(_phList?.SelectedIndex ?? -1, +1)));
        box.Children.Add(row);
        _phList = new ListBox { Height = 110, FontSize = 11, Background = Tema.Pincel("#181825") };
        _phList.SelectionChanged += (_, _) => RefreshSplashPhaseForm();
        box.Children.Add(_phList);
        _phForm = new StackPanel { Spacing = 3 };
        box.Children.Add(_phForm);
        _phStatus = new TextBlock { FontSize = 11, Foreground = Tema.Pincel("#A6ADC8"), TextWrapping = TextWrapping.Wrap };
        box.Children.Add(_phStatus);
        host.Children.Add(box);
        RefreshSplashPhaseList();
    }

    private static string PhaseLabel(int i, SplashPhase p) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{i + 1}. fundo {p.Color[0]},{p.Color[1]},{p.Color[2]}{(p.Image.Length > 0 ? " + imagem" : "")}{(p.Sound.Length > 0 ? " + " + p.Sound : "")}{(p.Track > 0 ? $" + faixa {p.Track}" : "")} · {p.FadeIn}/{p.Hold}/{p.FadeOut} quadros · {(p.Curve == SplashCurve.Suave ? "suave" : "linear")}");

    private void RefreshSplashPhaseList(int select = -1)
    {
        if (_phList == null) return;
        int keep = select >= 0 ? select : _phList.SelectedIndex;
        _phList.ItemsSource = GameFlow.SplashPhases.Select((p, i) => PhaseLabel(i, p)).ToList();
        _phList.SelectedIndex = Math.Min(keep, GameFlow.SplashPhases.Count - 1);
        RefreshSplashPhaseForm();
    }

    /// <summary>Grava a lista nova de fases no roteiro (com a validação dele). Devolve false se recusou.</summary>
    internal bool SetSplashPhases(List<SplashPhase> phases, string what, int select = -1)
    {
        GameFlowDef next = GameFlow.Clone();
        next.SplashPhases = phases;
        if (!SaveGameFlow(next, what))
        {
            if (_phStatus != null) _phStatus.Text = "✖ " + string.Join("; ", next.Validate(WorldFromGraph()));
            return false;
        }
        if (_phStatus != null) _phStatus.Text = $"✔ {phases.Count} fase(s) no roteiro.";
        RefreshSplashPhaseList(select);
        return true;
    }

    internal void AddSplashPhase()
    {
        var list = GameFlow.SplashPhases.ToList();
        if (list.Count >= SplashPhase.MaxPhases) return;
        list.Add(new SplashPhase());
        SetSplashPhases(list, "fase da abertura", list.Count - 1);
    }

    internal void RemoveSplashPhase(int i)
    {
        var list = GameFlow.SplashPhases.ToList();
        if (i < 0 || i >= list.Count) return;
        list.RemoveAt(i);
        SetSplashPhases(list, "fase da abertura", Math.Min(i, list.Count - 1));
    }

    internal void MoveSplashPhase(int i, int delta)
    {
        var list = GameFlow.SplashPhases.ToList();
        int j = i + delta;
        if (i < 0 || j < 0 || i >= list.Count || j >= list.Count) return;
        (list[i], list[j]) = (list[j], list[i]);
        SetSplashPhases(list, "ordem das fases", j);
    }

    private void UpdateSplashPhase(int i, Func<SplashPhase, SplashPhase> change)
    {
        var list = GameFlow.SplashPhases.ToList();
        if (i < 0 || i >= list.Count) return;
        list[i] = change(list[i]);
        SetSplashPhases(list, "fase da abertura", i);
    }

    private void RefreshSplashPhaseForm()
    {
        if (_phForm == null || _phList == null) return;
        _phForm.Children.Clear();
        int i = _phList.SelectedIndex;
        if (i < 0 || i >= GameFlow.SplashPhases.Count) return;
        SplashPhase p = GameFlow.SplashPhases[i];
        TextBox Field(string label, string value, string tip, Action<string> apply)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("150, *") };
            g.Children.Add(new TextBlock { Text = label, Foreground = Tema.Pincel("#BAC2DE"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
            var t = new TextBox { Text = value, FontSize = 11 };
            ToolTip.SetTip(t, tip);
            void Commit()
            {
                if (t.Text != value) apply(t.Text ?? string.Empty);
            }
            t.LostFocus += (_, _) => Commit();
            t.KeyDown += (_, e) =>
            {
                if (e.Key == Avalonia.Input.Key.Enter) Commit();
            };
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            _phForm.Children.Add(g);
            return t;
        }
        static int[]? Ints(string s, int n) =>
            s.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : int.MinValue).ToArray() is { } a && a.Length == n && a.All(v => v != int.MinValue) ? a : null;
        Field("cor de fundo (R G B)", $"{p.Color[0]} {p.Color[1]} {p.Color[2]}", "0 a 255 cada", s =>
        {
            if (Ints(s, 3) is { } c) UpdateSplashPhase(i, x => x with { Color = c });
        });
        Field("imagem (PNG/BMP/JPG)", p.Image, "Opcional: vira uma TIM de 16 bits em assets/splash (até 320x240), no meio da tela", s =>
        {
            string img = s.Trim();
            if (img.Length > 0 && ProjectContext.ProjectDir is { } dir)
            {
                try
                {
                    img = ImportSplashImage(dir, img);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException)
                {
                    if (_phStatus != null) _phStatus.Text = "✖ " + ex.Message;
                    return;
                }
            }
            UpdateSplashPhase(i, x => x with { Image = img });
        });
        Field("som (aba Sons)", p.Sound, "Espaço de som que toca quando a fase começa (ex.: MENUOK), ou vazio", s => UpdateSplashPhase(i, x => x with { Sound = s.Trim().ToUpperInvariant() }));
        Field("faixa de música (CD)", p.Track.ToString(CultureInfo.InvariantCulture), "2 em diante, ou 0", s =>
        {
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int t)) UpdateSplashPhase(i, x => x with { Track = t });
        });
        Field("aparecer / ficar / sumir", $"{p.FadeIn} {p.Hold} {p.FadeOut}", "quadros (60 = 1 s)", s =>
        {
            if (Ints(s, 3) is { } q) UpdateSplashPhase(i, x => x with { FadeIn = q[0], Hold = q[1], FadeOut = q[2] });
        });
        var curve = new ComboBox { ItemsSource = new[] { "Linear", "Suave" }, SelectedIndex = (int)p.Curve, FontSize = 11 };
        curve.SelectionChanged += (_, _) =>
        {
            if (curve.SelectedIndex >= 0 && curve.SelectedIndex != (int)p.Curve) UpdateSplashPhase(i, x => x with { Curve = (SplashCurve)curve.SelectedIndex });
        };
        _phForm.Children.Add(curve);
    }
}
