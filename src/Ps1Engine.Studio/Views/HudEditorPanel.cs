using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Hud;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// Editor visual de HUD e Minimapa ao vivo (escala 2x sobre tela 320x240 do PS1): estilo da barra de vida,
/// coordenadas do HUD, minimapa em tempo real e barra RPG opcional (<c>hud.json</c>).
/// </summary>
public sealed class HudEditorPanel : UserControl
{
    public HudFile Arquivo { get; private set; } = new();
    public Action<HudFile>? AoSalvar { get; set; }

    private readonly Canvas _preview = new() { Width = 640, Height = 480, Background = Tema.Pincel("#0F1320") };
    private readonly ComboBox _cbEstilo = new() { ItemsSource = Enum.GetValues<HudStyle>() };
    private readonly NumericUpDown _hpX = new() { Minimum = 0, Maximum = 300, Value = 20 };
    private readonly NumericUpDown _hpY = new() { Minimum = 0, Maximum = 220, Value = 198 };
    private readonly NumericUpDown _ammoX = new() { Minimum = 0, Maximum = 310, Value = 296 };
    private readonly NumericUpDown _ammoY = new() { Minimum = 0, Maximum = 220, Value = 10 };
    private readonly CheckBox _chkMinimap = new() { Content = "Ativar minimapa ao vivo no canto da tela", Foreground = Tema.Pincel("#CDD6F4") };
    private readonly NumericUpDown _mmX = new() { Minimum = 0, Maximum = 290, Value = 250 };
    private readonly NumericUpDown _mmY = new() { Minimum = 0, Maximum = 210, Value = 18 };
    private readonly NumericUpDown _mmSz = new() { Minimum = 24, Maximum = 96, Value = 52 };
    private readonly CheckBox _chkRpg = new() { Content = "Exibir barra RPG (Nível / MP / Ouro)", Foreground = Tema.Pincel("#CDD6F4") };
    private readonly TextBlock _status = new() { Foreground = Tema.Pincel("#A6E3A1"), FontSize = 11 };

    public HudEditorPanel()
    {
        var salvar = new Button
        {
            Content = "💾 Salvar hud.json + Gerar src/hud_data.c",
            Background = Tema.Pincel("#A6E3A1"),
            Foreground = Tema.Pincel("#11111B"),
            FontWeight = FontWeight.Bold,
            Padding = new Thickness(12, 5),
        };
        salvar.Click += (_, _) => AoSalvar?.Invoke(LerDaTela());

        foreach (var ctrl in new Control[] { _cbEstilo, _hpX, _hpY, _ammoX, _ammoY, _chkMinimap, _mmX, _mmY, _mmSz, _chkRpg })
        {
            if (ctrl is NumericUpDown nud) nud.ValueChanged += (_, _) => Redesenhar();
            else if (ctrl is CheckBox chk) chk.IsCheckedChanged += (_, _) => Redesenhar();
            else if (ctrl is ComboBox cb) cb.SelectionChanged += (_, _) => Redesenhar();
        }

        var esq = new StackPanel
        {
            Width = 330,
            Spacing = 7,
            Children =
            {
                Lbl("Estilo da barra de vida:"), _cbEstilo,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Lbl("Vida X:"), _hpX, Lbl("Y:"), _hpY } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Lbl("Munição X:"), _ammoX, Lbl("Y:"), _ammoY } },
                _chkMinimap,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { Lbl("Mapa X:"), _mmX, Lbl("Y:"), _mmY, Lbl("Tam:"), _mmSz } },
                _chkRpg,
                salvar,
                _status,
            },
        };

        var root = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 14,
            Margin = new Thickness(10),
            Children =
            {
                new Border { Background = Tema.Pincel("#181825"), BorderBrush = Tema.Pincel("#313244"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10), Child = esq },
                new Border { BorderBrush = Tema.Pincel("#89B4FA"), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(4), Child = _preview },
            },
        };
        Content = root;
        Carregar(new HudFile());
    }

    public void Carregar(HudFile f)
    {
        Arquivo = f ?? new HudFile();
        _cbEstilo.SelectedItem = Arquivo.Style;
        _hpX.Value = Arquivo.HpX; _hpY.Value = Arquivo.HpY;
        _ammoX.Value = Arquivo.AmmoX; _ammoY.Value = Arquivo.AmmoY;
        _chkMinimap.IsChecked = Arquivo.MinimapEnabled;
        _mmX.Value = Arquivo.MinimapX; _mmY.Value = Arquivo.MinimapY; _mmSz.Value = Arquivo.MinimapSize;
        _chkRpg.IsChecked = Arquivo.ShowRpgBar;
        Redesenhar();
    }

    public void MostrarStatus(string txt) => _status.Text = txt;

    private HudFile LerDaTela()
    {
        Arquivo.Style = _cbEstilo.SelectedItem is HudStyle s ? s : HudStyle.Ecg;
        Arquivo.HpX = (int)(_hpX.Value ?? 20); Arquivo.HpY = (int)(_hpY.Value ?? 198);
        Arquivo.AmmoX = (int)(_ammoX.Value ?? 296); Arquivo.AmmoY = (int)(_ammoY.Value ?? 10);
        Arquivo.MinimapEnabled = _chkMinimap.IsChecked == true;
        Arquivo.MinimapX = (int)(_mmX.Value ?? 250); Arquivo.MinimapY = (int)(_mmY.Value ?? 18); Arquivo.MinimapSize = (int)(_mmSz.Value ?? 52);
        Arquivo.ShowRpgBar = _chkRpg.IsChecked == true;
        return Arquivo;
    }

    private void Redesenhar()
    {
        HudFile f = LerDaTela();
        _preview.Children.Clear();
        const int S = 2;
        var titulo = new TextBlock { Text = "Prévia PS1 (320×240 em escala 2×)", Foreground = Tema.Pincel("#585B70"), FontSize = 11 };
        Canvas.SetLeft(titulo, 8); Canvas.SetTop(titulo, 224 * S);
        _preview.Children.Add(titulo);

        var hpBox = Bloco(72 * S, 24 * S, "#1E2A38", "#A6E3A1", $"VIDA ({f.Style})");
        Canvas.SetLeft(hpBox, f.HpX * S); Canvas.SetTop(hpBox, f.HpY * S);
        _preview.Children.Add(hpBox);

        var ammoBox = Bloco(64 * S, 16 * S, "#1E1E2E", "#F9E2AF", "BALAS 12");
        Canvas.SetLeft(ammoBox, Math.Max(0, (f.AmmoX - 64) * S)); Canvas.SetTop(ammoBox, f.AmmoY * S);
        _preview.Children.Add(ammoBox);

        if (f.MinimapEnabled)
        {
            var mm = Bloco(f.MinimapSize * S, f.MinimapSize * S, "#0E121E", "#89B4FA", "MINIMAPA");
            Canvas.SetLeft(mm, f.MinimapX * S); Canvas.SetTop(mm, f.MinimapY * S);
            _preview.Children.Add(mm);
        }
        if (f.ShowRpgBar)
        {
            var rpg = Bloco(120 * S, 14 * S, "#1E1E2E", "#F5C2E7", "NV2  MP 24/24  120G");
            Canvas.SetLeft(rpg, 18 * S); Canvas.SetTop(rpg, 12 * S);
            _preview.Children.Add(rpg);
        }
    }

    private static Border Bloco(double w, double h, string bg, string bd, string txt) => new()
    {
        Width = w, Height = h, Background = Tema.Pincel(bg), BorderBrush = Tema.Pincel(bd), BorderThickness = new Thickness(1),
        Child = new TextBlock { Text = txt, Foreground = Tema.Pincel(bd), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
    };

    private static TextBlock Lbl(string t) => new() { Text = t, Foreground = Tema.Pincel("#A6ADC8"), FontSize = 11 };
}
