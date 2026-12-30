using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio;

/// <summary>
/// Inspetor de Modelos (painel à esquerda do Viewport 3D): a cor do aramado, o lado único, o Final Render (a Prévia
/// PS1), os canais de material (Cor Base e os de PBR — Metalidade, Rugosidade, Especular F0 — que são só prévia do
/// Studio: o PS1 não tem PBR e a exportação nunca leva) e a geometria (Matcap, Wireframe, Normais de vértice).
/// Os controles deslizantes mudam o material de prévia dos objetos escolhidos (com desfazer).
/// </summary>
public partial class MainWindow
{
    private static readonly (string Name, uint Argb)[] InspectorWireColors =
    [
        ("Nenhuma (padrão)", 0),
        ("Preto", 0xFF000000),
        ("Cinza", 0xFF9399B2),
        ("Vermelho", 0xFFF38BA8),
        ("Azul", 0xFF89B4FA),
        ("Verde", 0xFFA6E3A1),
        ("Amarelo", 0xFFF9E2AF),
    ];

    private readonly List<(Button Button, Func<bool> IsOn)> _inspButtons = [];
    private readonly List<(Border Dot, uint Argb)> _inspDots = [];
    private StackPanel? _inspBody, _inspMatPanel;
    private Button? _inspHeader;
    private ToggleSwitch? _inspSingle;
    private Slider? _inspMetal, _inspRough, _inspF0;
    private TextBlock? _inspMatInfo;
    private bool _inspLoading;

    private void InitInspector()
    {
        if (VpInspector == null || Viewport3D == null) return;
        _inspButtons.Clear();
        _inspDots.Clear();
        var root = new StackPanel { Spacing = 6, Width = 190 };
        _inspHeader = new Button
        {
            Content = "▼ Inspetor de Modelos", Background = Brushes.Transparent, Foreground = Tema.Pincel("#CDD6F4"),
            FontWeight = FontWeight.Bold, FontSize = 12, Padding = new Thickness(0, 2), HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        ToolTip.SetTip(_inspHeader, "Mostra ou esconde o inspetor");
        _inspHeader.Click += (_, _) =>
        {
            if (_inspBody == null) return;
            _inspBody.IsVisible = !_inspBody.IsVisible;
            _inspHeader.Content = _inspBody.IsVisible ? "▼ Inspetor de Modelos" : "▶";
            root.Width = _inspBody.IsVisible ? 190 : double.NaN;
        };
        root.Children.Add(_inspHeader);
        _inspBody = new StackPanel { Spacing = 6 };
        root.Children.Add(_inspBody);

        // aramado: cor e lado único
        _inspBody.Children.Add(Section("WIREFRAME"));
        var dots = new WrapPanel();
        foreach ((string name, uint argb) in InspectorWireColors)
        {
            var dot = new Border
            {
                Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 0, 5, 0), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
                Background = argb == 0 ? Tema.Pincel("#313244") : new SolidColorBrush(Color.FromUInt32(argb)), BorderThickness = new Thickness(2),
            };
            if (argb == 0) dot.Child = new TextBlock { Text = "⊘", FontSize = 11, Foreground = Tema.Pincel("#A6ADC8"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(dot, $"Cor do aramado: {name}");
            uint c = argb;
            dot.PointerPressed += (_, _) =>
            {
                Viewport3D.WireColor = c;
                Viewport3D.InvalidateVisual();
                UpdateInspector();
            };
            _inspDots.Add((dot, argb));
            dots.Children.Add(dot);
        }
        _inspBody.Children.Add(dots);
        _inspSingle = new ToggleSwitch { FontSize = 11, OnContent = "Lado único", OffContent = "Lado único", Foreground = Tema.Pincel("#CDD6F4") };
        ToolTip.SetTip(_inspSingle, "Esconde as faces de costas também na edição, como o console faz (o PS1 descarta a face que não olha para a câmera)");
        _inspSingle.IsCheckedChanged += (_, _) =>
        {
            Viewport3D.SingleSided = _inspSingle.IsChecked == true;
            Viewport3D.InvalidateVisual();
        };
        _inspBody.Children.Add(_inspSingle);

        _inspBody.Children.Add(Section("RENDERIZAÇÃO"));
        _inspBody.Children.Add(ChannelButton("Final Render", ViewportChannel.FinalRender,
            "O que o console mostra: a Prévia PS1 (vértices na grade 320x240, cores de 15 bits, textura sem correção de perspectiva, luz e névoa da sala)"));

        var dither = new ToggleSwitch { FontSize = 11, OnContent = "Dithering (PS1)", OffContent = "Dithering (PS1)", IsChecked = Viewport3D.Dithering, Foreground = Tema.Pincel("#CDD6F4") };
        ToolTip.SetTip(dither, "Na Prévia PS1, pontilha os degradês e as texturas antes de cortar para 15 bits, como o GPU do console (o jogo usa dithering ligado)");
        dither.IsCheckedChanged += (_, _) =>
        {
            Viewport3D.Dithering = dither.IsChecked == true;
            Viewport3D.InvalidateVisual();
        };
        _inspBody.Children.Add(dither);

        _inspBody.Children.Add(Section("CANAIS DE MATERIAL"));
        _inspBody.Children.Add(ChannelButton("Cor Base", ViewportChannel.CorBase, "A cor ou a textura do objeto, sem luz nenhuma"));
        _inspBody.Children.Add(ChannelButton("Metalidade", ViewportChannel.Metalidade, "Só prévia (o PS1 não tem PBR): quanto o material é metal, em cinza (preto = 0, branco = 1)"));
        _inspBody.Children.Add(ChannelButton("Rugosidade", ViewportChannel.Rugosidade, "Só prévia (o PS1 não tem PBR): quão áspero é o material, em cinza (preto = liso, branco = áspero)"));
        _inspBody.Children.Add(ChannelButton("Especular F0", ViewportChannel.EspecularF0, "Só prévia (o PS1 não tem PBR): o reflexo olhando de frente, em cinza (0,04 = plástico; metais perto de 1)"));

        // controles do material de prévia dos objetos escolhidos
        _inspMatPanel = new StackPanel { Spacing = 2 };
        _inspMatInfo = new TextBlock { FontSize = 10, Foreground = Tema.Pincel("#A6ADC8"), TextWrapping = TextWrapping.Wrap };
        _inspMatPanel.Children.Add(_inspMatInfo);
        _inspMetal = MatSlider("Metalidade");
        _inspRough = MatSlider("Rugosidade");
        _inspF0 = MatSlider("Especular F0");
        _inspMatPanel.Children.Add(new TextBlock
        {
            Text = "Só prévia no Studio: o PS1 não tem PBR e a exportação não leva estes valores.",
            FontSize = 9, Foreground = Tema.Pincel("#F9E2AF"), TextWrapping = TextWrapping.Wrap,
        });
        _inspBody.Children.Add(_inspMatPanel);

        _inspBody.Children.Add(Section("GEOMETRIA"));
        _inspBody.Children.Add(ChannelButton("Matcap", ViewportChannel.Matcap, "Esfera de material de argila pela normal na vista: mostra a forma do modelo sem depender da luz da cena"));
        var wireBtn = InspButton("Wireframe", () => Viewport3D.Shading != ViewportShading.Solid,
            "Liga ou desliga o aramado por cima das faces (mesmo que o botão Sólido + arame)");
        wireBtn.Click += (_, _) => SetViewportShading(Viewport3D.Shading == ViewportShading.Solid ? ViewportShading.SolidWire : ViewportShading.Solid);
        _inspBody.Children.Add(wireBtn);
        _inspBody.Children.Add(ChannelButton("Normais de vértice", ViewportChannel.Normais,
            "A direção de cada vértice como cor (X vermelho, para cima verde, Z azul): mostra faces viradas e quinas duras"));
        _inspBody.Children.Add(ChannelButton("Overdraw (GPU)", ViewportChannel.Overdraw,
            "Quantas vezes a GPU do PS1 pinta cada pixel (ela não tem z-buffer: tudo o que está de frente é pintado, mesmo atrás de uma parede): azul 1, verde 2, amarelo 3, laranja 4, vermelho 5 ou mais. Muito vermelho = taxa de preenchimento gasta à toa"));

        AddUvSection(_inspBody);

        VpInspector.Child = new ScrollViewer { Content = root, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        UpdateInspector();
        RefreshInspectorMaterial();

        static TextBlock Section(string t) => new() { Text = t, FontSize = 10, FontWeight = FontWeight.Bold, Foreground = Tema.Pincel(Tema.Texto3), Margin = new Thickness(0, 6, 0, 0) };
    }

    private Button InspButton(string text, Func<bool> isOn, string tip)
    {
        var b = new Button
        {
            Content = text, FontSize = 11, Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Stretch, Background = MarkOffBack, Foreground = MarkOffFore,
        };
        ToolTip.SetTip(b, tip);
        _inspButtons.Add((b, isOn));
        return b;
    }

    /// <summary>Botão de canal: liga o canal; clicar de novo volta ao padrão. Final Render = a Prévia PS1.</summary>
    private Button ChannelButton(string text, ViewportChannel ch, string tip)
    {
        Button b = InspButton(text, () => ch == ViewportChannel.FinalRender ? Viewport3D!.Ps1Preview : !Viewport3D!.Ps1Preview && Viewport3D.Channel == ch, tip);
        b.Click += (_, _) => SetInspectorChannel(ch);
        return b;
    }

    internal void SetInspectorChannel(ViewportChannel ch)
    {
        if (Viewport3D == null) return;
        if (ch == ViewportChannel.FinalRender)
        {
            Viewport3D.Ps1Preview = !Viewport3D.Ps1Preview;
            Viewport3D.Channel = ViewportChannel.Padrao;
        }
        else
        {
            bool off = !Viewport3D.Ps1Preview && Viewport3D.Channel == ch;
            Viewport3D.Ps1Preview = false;
            Viewport3D.Channel = off ? ViewportChannel.Padrao : ch;
        }
        Viewport3D.InvalidateVisual();
        UpdateViewportButtons();
    }

    private Slider MatSlider(string label)
    {
        var value = new TextBlock { FontSize = 10, Foreground = Tema.Pincel("#CDD6F4"), HorizontalAlignment = HorizontalAlignment.Right };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*, Auto") };
        row.Children.Add(new TextBlock { Text = label, FontSize = 10, Foreground = Tema.Pincel("#BAC2DE") });
        Grid.SetColumn(value, 1);
        row.Children.Add(value);
        var s = new Slider { Minimum = 0, Maximum = 1, SmallChange = 0.01, LargeChange = 0.1, Margin = new Thickness(0, -6, 0, -4) };
        s.ValueChanged += (_, e) =>
        {
            value.Text = e.NewValue.ToString("0.00", CultureInfo.InvariantCulture);
            if (_inspLoading || Viewport3D == null) return;
            ApplyInspectorMaterial();
        };
        value.Text = "0.00";
        _inspMatPanel!.Children.Add(row);
        _inspMatPanel.Children.Add(s);
        return s;
    }

    private void ApplyInspectorMaterial()
    {
        if (Viewport3D == null || _inspMetal == null || _inspRough == null || _inspF0 == null) return;
        var m = new PreviewMaterial((float)Math.Round(_inspMetal.Value, 2), (float)Math.Round(_inspRough.Value, 2), (float)Math.Round(_inspF0.Value, 2));
        Viewport3D.Scene.SetMaterial(Viewport3D.Scene.Selected.ToList(), m);
    }

    /// <summary>Os controles deslizantes mostram o material do objeto ativo (ou do primeiro escolhido).</summary>
    private void RefreshInspectorMaterial()
    {
        if (Viewport3D == null || _inspMatPanel == null || _inspMetal == null || _inspRough == null || _inspF0 == null || _inspMatInfo == null) return;
        SceneDocument sc = Viewport3D.Scene;
        SceneObject? o = sc.Active is { } a && sc.IsSelected(a.Id) ? a : sc.SelectedObjects.FirstOrDefault();
        bool any = o != null;
        _inspMetal.IsEnabled = _inspRough.IsEnabled = _inspF0.IsEnabled = any;
        int n = sc.Selected.Count;
        _inspMatInfo.Text = !any ? "Escolha um objeto para mudar o material de prévia." : n == 1 ? $"Material de prévia: {o!.Name}" : $"Material de prévia: {n} objetos";
        PreviewMaterial m = o?.Material ?? PreviewMaterial.Default;
        _inspLoading = true;
        try
        {
            _inspMetal.Value = m.Metalness;
            _inspRough.Value = m.Roughness;
            _inspF0.Value = m.SpecularF0;
        }
        finally
        {
            _inspLoading = false;
        }
    }

    /// <summary>Marca os botões e a bolinha de cor que estão ligados.</summary>
    private void UpdateInspector()
    {
        if (Viewport3D == null) return;
        foreach ((Button b, Func<bool> isOn) in _inspButtons)
        {
            bool on = isOn();
            if (b.Tag is bool was && was == on) continue;
            b.Tag = on;
            b.Background = on ? MarkOnBack : MarkOffBack;
            b.Foreground = on ? MarkOnFore : MarkOffFore;
        }
        foreach ((Border dot, uint argb) in _inspDots)
        {
            dot.BorderBrush = Viewport3D.WireColor == argb ? MarkOnBack : Brushes.Transparent;
        }
    }
}
