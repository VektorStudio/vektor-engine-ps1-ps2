using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ps1Engine.Core.Fonts;
using Ps1Engine.Core.World;
using Ps1Engine.Core.Video;

namespace Ps1Engine.Studio;

/// <summary>
/// Aba Fontes e títulos (fonts.json): as fontes do jogo (as livres do pacote tools/fonts ou um TTF/OTF importado) com
/// tamanho, negrito, borda suave e contorno; os estilos (fonte, cor ou degradê, sombra, alinhamento, espaçamento,
/// escala e efeito no tempo); e onde cada estilo é usado (título, "aperte START", mensagens, dica, legendas, final,
/// abertura). A prévia desenha com a mesma conta do jogo (FontAtlas.Draw = font.c), nas mesmas posições das telas.
/// Cada mudança válida é gravada na hora; o build gera os atlas (assets/fonts) e o font_data.c.
/// </summary>
public partial class MainWindow
{
    private FontsFile _fonts = new();
    private string? _fontsProject;
    private ListBox? _fntList, _styList;
    private StackPanel? _fntForm, _styForm, _fntUses;
    private TextBlock? _fntInfo, _fntStatus;
    private Image? _fntPreview, _fntAtlasImg;
    private ComboBox? _fntScreen, _fntPack;
    private TextBox? _fntFree;
    private DispatcherTimer? _fntTimer;
    private int _fntT;
    private bool _fntSync;

    private static readonly (string Name, Action<TextStyleDef> Apply)[] StylePresets =
    [
        ("Terror: vermelho que treme", s => { s.Color = [255, 70, 50]; s.Gradient = true; s.Color2 = [90, 0, 0]; s.Shadow = true; s.ShadowColor = [0, 0, 0]; s.Effect = TextEffect.Tremer; s.Speed = 0; }),
        ("Retrô: branco com sombra", s => { s.Color = [255, 255, 255]; s.Gradient = false; s.Shadow = true; s.ShadowColor = [40, 40, 80]; s.Effect = TextEffect.Nenhum; }),
        ("Elegante: dourado que aparece", s => { s.Color = [255, 230, 150]; s.Gradient = true; s.Color2 = [170, 120, 40]; s.Shadow = true; s.ShadowColor = [30, 15, 0]; s.Effect = TextEffect.Aparecer; s.Speed = 1200; }),
        ("Neon: ciano em onda", s => { s.Color = [120, 255, 255]; s.Gradient = true; s.Color2 = [255, 80, 255]; s.Shadow = false; s.Effect = TextEffect.Onda; s.Speed = 0; }),
        ("Terminal: verde, uma letra por vez", s => { s.Color = [110, 255, 120]; s.Gradient = false; s.Shadow = false; s.Effect = TextEffect.MaquinaDeEscrever; s.Speed = 25; }),
        ("Alerta: amarelo piscando", s => { s.Color = [255, 220, 60]; s.Gradient = false; s.Shadow = true; s.ShadowColor = [60, 30, 0]; s.Effect = TextEffect.Piscar; s.Speed = 400; }),
        ("Gelo: azul que desliza", s => { s.Color = [230, 245, 255]; s.Gradient = true; s.Color2 = [80, 140, 255]; s.Shadow = true; s.ShadowColor = [0, 10, 40]; s.Effect = TextEffect.Deslizar; s.Speed = 500; }),
    ];

    private static readonly string[] Palette =
        ["#FFFFFF", "#C0C0C0", "#808080", "#000000", "#FF3B30", "#8B0000", "#FF9500", "#FFD60A", "#E6C878", "#34C759", "#6EFF78", "#00C7BE", "#78FFFF", "#0A84FF", "#5E5CE6", "#FF50FF"];

    internal FontsFile FontsData
    {
        get
        {
            string? dir = ProjectContext.ProjectDir;
            if (!SameDir(dir, _fontsProject))
            {
                _fontsProject = dir;
                try
                {
                    _fonts = dir != null ? FontsFile.Load(dir) : new FontsFile();
                }
                catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
                {
                    AppendLog($"✖ fonts.json ilegível: {ex.Message}");
                    _fonts = new FontsFile();
                }
            }
            return _fonts;
        }
    }

    internal ListBox? FontList => _fntList;
    internal ListBox? StyleList => _styList;
    internal StackPanel? FontForm => _fntForm;
    internal StackPanel? StyleForm => _styForm;
    internal StackPanel? FontUsesPanel => _fntUses;
    internal Image? FontPreviewImage => _fntPreview;

    private static SolidColorBrush Brush(string hex) => new(Color.Parse(hex));

    private void InitFontsTab()
    {
        if (FontTabHost == null) return;
        _fntList = new ListBox { MinWidth = 250, MaxHeight = 200, FontSize = 12 };
        _fntList.SelectionChanged += (_, _) =>
        {
            if (!_fntSync) BuildFontForm();
        };
        _styList = new ListBox { MinWidth = 250, MaxHeight = 240, FontSize = 12 };
        _styList.SelectionChanged += (_, _) =>
        {
            if (_fntSync) return;
            BuildStyleForm();
            _fntT = 0;
            DrawFontPreview();
        };
        _fntPack = new ComboBox { MinWidth = 250, FontSize = 11 };
        _fntForm = new StackPanel { Spacing = 3, Width = 330 };
        _styForm = new StackPanel { Spacing = 3, Width = 360 };
        _fntUses = new StackPanel { Spacing = 2 };
        _fntInfo = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = Brush("#F9E2AF"), MaxWidth = 330 };
        _fntStatus = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxWidth = 640 };
        _fntAtlasImg = new Image { Width = 256, Height = 256, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
        RenderOptions.SetBitmapInterpolationMode(_fntAtlasImg, BitmapInterpolationMode.None);
        _fntPreview = new Image { Width = 640, Height = 480, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapInterpolationMode(_fntPreview, BitmapInterpolationMode.None);
        _fntScreen = new ComboBox { ItemsSource = TextScreens.Names, SelectedIndex = 0, MinWidth = 200, FontSize = 11 };
        _fntScreen.SelectionChanged += (_, _) =>
        {
            _fntT = 0;
            DrawFontPreview();
        };
        _fntFree = new TextBox { Text = "Ação! Você está pronto?", FontSize = 11, MinWidth = 260, AcceptsReturn = true };
        _fntFree.TextChanged += (_, _) => DrawFontPreview();

        // coluna 1: fontes
        var col1 = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 12, 0) };
        col1.Children.Add(new TextBlock { Text = "🔤 Fontes do jogo", FontWeight = FontWeight.Bold, Foreground = Brush("#89B4FA"), FontSize = 14 });
        col1.Children.Add(_fntList);
        col1.Children.Add(CutLabel("Fonte livre do pacote (licença OFL, pode ir no jogo):"));
        col1.Children.Add(_fntPack);
        var fb = new WrapPanel();
        fb.Children.Add(CutButton("➕ Acrescentar", "Acrescenta a fonte escolhida do pacote", () => AddPackFont(), "#89B4FA"));
        fb.Children.Add(CutButton("📂 Importar TTF/OTF...", "Copia o arquivo para a pasta fonts do projeto (veja se a licença deixa pôr no jogo)", () => _ = ImportFontAsync()));
        fb.Children.Add(CutButton("⧉ Duplicar", "Outra fonte igual (para outro tamanho, por exemplo)", () => DuplicateFont()));
        fb.Children.Add(CutButton("🗑 Apagar", "Tira a fonte (nenhum estilo pode estar usando)", () => DeleteFont()));
        col1.Children.Add(fb);
        col1.Children.Add(_fntForm);
        col1.Children.Add(_fntInfo);
        col1.Children.Add(new Border { BorderBrush = Brush("#313244"), BorderThickness = new Thickness(1), Width = 258, HorizontalAlignment = HorizontalAlignment.Left, Child = _fntAtlasImg });

        // coluna 2: estilos e usos
        var col2 = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 12, 0) };
        col2.Children.Add(new TextBlock { Text = "🎨 Estilos de texto", FontWeight = FontWeight.Bold, Foreground = Brush("#CBA6F7"), FontSize = 14 });
        col2.Children.Add(_styList);
        var sb = new WrapPanel();
        sb.Children.Add(CutButton("➕ Novo estilo", "Um estilo novo com a 1ª fonte", () => AddStyle(), "#CBA6F7"));
        sb.Children.Add(CutButton("⧉ Duplicar", "Outro estilo igual a este", () => DuplicateStyle()));
        sb.Children.Add(CutButton("🗑 Apagar", "Tira o estilo (os usos dele voltam para a fonte da BIOS)", () => DeleteStyle()));
        col2.Children.Add(sb);
        col2.Children.Add(_styForm);
        col2.Children.Add(new TextBlock { Text = "📍 Onde cada estilo aparece no jogo", FontWeight = FontWeight.Bold, Foreground = Brush("#A6E3A1"), FontSize = 13, Margin = new Thickness(0, 8, 0, 0) });
        col2.Children.Add(_fntUses);

        // coluna 3: prévia
        var col3 = new StackPanel { Spacing = 4 };
        col3.Children.Add(new TextBlock { Text = "📺 Prévia (como o PS1 desenha, 320x240 ampliado 2x)", FontWeight = FontWeight.Bold, Foreground = Brush("#F9E2AF"), FontSize = 14 });
        var pr = new WrapPanel();
        pr.Children.Add(CutLabel("Tela:"));
        pr.Children.Add(_fntScreen);
        pr.Children.Add(CutButton("⟲ Reiniciar efeito", "Volta o tempo do efeito para o começo", () => _fntT = 0));
        col3.Children.Add(pr);
        // os textos da tela escolhida, editados aqui mesmo (24/10): gravam no roteiro e a prévia muda na hora
        _fntTexts = new StackPanel { Spacing = 2, MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
        col3.Children.Add(_fntTexts);
        _fntScreen.SelectionChanged += (_, _) => FillScreenTexts();
        FillScreenTexts();
        col3.Children.Add(CutRow("Texto livre", _fntFree));
        col3.Children.Add(new Border { BorderBrush = Brush("#313244"), BorderThickness = new Thickness(1), Width = 642, HorizontalAlignment = HorizontalAlignment.Left, Child = _fntPreview });
        col3.Children.Add(_fntStatus);
        col3.Children.Add(new TextBlock
        {
            FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxWidth = 640, Foreground = Brush("#A6ADC8"),
            Text = "Como o PS1 desenha: cada fonte vira uma imagem de 16 cores (4 bits) na VRAM, depois das texturas: 0 = transparente, 1 = contorno, " +
                   "2 a 15 = do contorno ao branco. Cada letra é um polígono cuja cor dos cantos multiplica a imagem (é assim que a mesma fonte sai em " +
                   "qualquer cor e com degradê); a sombra é a mesma letra deslocada. Os efeitos são calculados a cada quadro pelo tempo. Usos sem estilo " +
                   "continuam na fonte da BIOS (8x8, sem acento): na prévia ela aparece em cinza, imitada (a forma das letras da BIOS é outra). " +
                   "Fontes do pacote: licença SIL Open Font License (podem ir dentro do jogo, sem vender a fonte sozinha).",
        });

        var root = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10) };
        root.Children.Add(col1);
        root.Children.Add(col2);
        root.Children.Add(col3);
        FontTabHost.Child = new ScrollViewer { Content = root, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };

        _fntTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _fntTimer.Tick += (_, _) =>
        {
            if (FontTab?.IsSelected != true) return;
            _fntT += 50;
            if (_fntT > 20000) _fntT = 0;
            DrawFontPreview();
        };
        _fntTimer.Start();
        RefreshFontsTab();
    }

    internal void RefreshFontsTab()
    {
        if (_fntList == null) return;
        FontsFile f = FontsData;
        _fntSync = true;
        try
        {
            int fs = _fntList.SelectedIndex, ss = _styList!.SelectedIndex;
            _fntList.ItemsSource = f.Fonts.Select(x => $"{x.Id}: {x.Name} ({x.Size} px)").ToList();
            _fntList.SelectedIndex = f.Fonts.Count == 0 ? -1 : Math.Clamp(fs < 0 ? 0 : fs, 0, f.Fonts.Count - 1);
            _styList.ItemsSource = f.Styles.Select(x => $"{x.Id}: {x.Name} [{x.Font}]").ToList();
            _styList.SelectedIndex = f.Styles.Count == 0 ? -1 : Math.Clamp(ss < 0 ? 0 : ss, 0, f.Styles.Count - 1);
            var pack = FontAtlas.Bundled(ProjectContext.ProjectDir);
            int ps = _fntPack!.SelectedIndex;
            _fntPack.ItemsSource = pack.Select(p => p.Name).ToList();
            _fntPack.SelectedIndex = pack.Count == 0 ? -1 : Math.Clamp(ps < 0 ? 0 : ps, 0, pack.Count - 1);
        }
        finally
        {
            _fntSync = false;
        }
        BuildFontForm();
        BuildStyleForm();
        BuildUsesPanel();
        DrawFontPreview();
    }

    private GameFontDef? SelectedFont => _fntList?.SelectedIndex is int i && i >= 0 && i < FontsData.Fonts.Count ? FontsData.Fonts[i] : null;
    private TextStyleDef? SelectedStyle => _styList?.SelectedIndex is int i && i >= 0 && i < FontsData.Styles.Count ? FontsData.Styles[i] : null;

    /// <summary>Muda o fonts.json: grava se ficou válido (senão mostra o que falta e espera a correção).</summary>
    internal bool ChangeFonts(Action<FontsFile> change, string what, bool rebuildForms = false)
    {
        if (ProjectContext.ProjectDir is not { } dir) return false;
        FontsFile next = FontsData.Clone();
        change(next);
        _fonts = next;
        _fontsProject = dir;
        List<string> p = next.Validate();
        bool ok = p.Count == 0;
        if (ok) next.Save(dir);
        if (_fntStatus != null)
        {
            _fntStatus.Text = ok ? $"✔ {what} (fonts.json gravado; o build gera as fontes do jogo)." : "⚠ Ainda não gravado: " + string.Join("; ", p) + ".";
            _fntStatus.Foreground = Brush(ok ? "#A6E3A1" : "#F9E2AF");
        }
        if (rebuildForms)
        {
            RefreshFontsTab();
        }
        else
        {
            RefreshFontListsText();
            UpdateFontInfo();
            DrawFontPreview();
        }
        return ok;
    }

    private void RefreshFontListsText()
    {
        if (_fntList == null || _styList == null) return;
        _fntSync = true;
        try
        {
            int fs = _fntList.SelectedIndex, ss = _styList.SelectedIndex;
            _fntList.ItemsSource = FontsData.Fonts.Select(x => $"{x.Id}: {x.Name} ({x.Size} px)").ToList();
            _fntList.SelectedIndex = fs;
            _styList.ItemsSource = FontsData.Styles.Select(x => $"{x.Id}: {x.Name} [{x.Font}]").ToList();
            _styList.SelectedIndex = ss;
        }
        finally
        {
            _fntSync = false;
        }
    }

    // ------------------------------------------------------------------ campos

    private static NumericUpDown Num(decimal value, decimal min, decimal max, Action<int> set)
    {
        var n = new NumericUpDown { Value = value, Minimum = min, Maximum = max, Increment = 1, FormatString = "0", FontSize = 11, MinWidth = 110 };
        int last = (int)value;
        n.ValueChanged += (_, e) =>
        {
            // só quando o número muda de verdade (o 1º desenho também avisa "mudou", com o mesmo valor)
            if (e.NewValue is not decimal d || (int)d == last) return;
            last = (int)d;
            set(last);
        };
        return n;
    }

    private static CheckBox Check(string text, bool value, Action<bool> set)
    {
        var c = new CheckBox { Content = text, IsChecked = value, FontSize = 11, Foreground = Brush("#CDD6F4") };
        c.IsCheckedChanged += (_, _) => set(c.IsChecked == true);
        return c;
    }

    private static string Hex(byte[] c) => c is { Length: 3 } ? $"#{c[0]:X2}{c[1]:X2}{c[2]:X2}" : "#FFFFFF";

    private static byte[]? ParseHex(string s)
    {
        s = s.Trim().TrimStart('#');
        if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v)) return null;
        return [(byte)(v >> 16), (byte)(v >> 8), (byte)v];
    }

    /// <summary>Cor: "#RRGGBB", o quadradinho com a cor e a paleta rápida.</summary>
    private static StackPanel ColorField(byte[] value, Action<byte[]> set)
    {
        var swatch = new Border { Width = 22, Height = 18, CornerRadius = new CornerRadius(3), BorderBrush = Brush("#6C7086"), BorderThickness = new Thickness(1), Background = Brush(Hex(value)) };
        var box = new TextBox { Text = Hex(value), FontSize = 11, Width = 80 };
        byte[] last = [.. value];
        box.TextChanged += (_, _) =>
        {
            // só quando a cor muda de verdade (o 1º desenho do campo também avisa "mudou", com a mesma cor)
            if (ParseHex(box.Text ?? string.Empty) is not { } c || c.AsSpan().SequenceEqual(last)) return;
            last = c;
            swatch.Background = Brush(Hex(c));
            set(c);
        };
        var pal = new WrapPanel { MaxWidth = 220, Margin = new Thickness(0, 2, 0, 0) };
        foreach (string h in Palette)
        {
            var b = new Button { Width = 12, Height = 12, Padding = new Thickness(0), Margin = new Thickness(0, 0, 1, 1), Background = Brush(h), CornerRadius = new CornerRadius(2) };
            ToolTip.SetTip(b, h);
            b.Click += (_, _) => box.Text = h;
            pal.Children.Add(b);
        }
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        line.Children.Add(swatch);
        line.Children.Add(box);
        var field = new StackPanel { Spacing = 0 };
        field.Children.Add(line);
        field.Children.Add(pal);
        return field;
    }

    private void BuildFontForm()
    {
        if (_fntForm == null) return;
        _fntForm.Children.Clear();
        GameFontDef? sel = SelectedFont;
        if (sel == null)
        {
            _fntForm.Children.Add(CutLabel("Nenhuma fonte. Escolha uma do pacote e clique em Acrescentar."));
            UpdateFontInfo();
            return;
        }
        int i = _fntList!.SelectedIndex;
        void Set(Action<GameFontDef> a, string what) => ChangeFonts(n => a(n.Fonts[i]), what);
        var id = new TextBox { Text = sel.Id, FontSize = 11 };
        id.TextChanged += (_, _) =>
        {
            string nid = (id.Text ?? string.Empty).Trim().ToUpperInvariant();
            string old = FontsData.Fonts[i].Id;
            if (nid == old) return;
            ChangeFonts(n =>
            {
                n.Fonts[i].Id = nid;
                foreach (TextStyleDef s in n.Styles.Where(s => s.Font == old)) s.Font = nid; // os estilos acompanham
            }, $"fonte {old} → {nid}");
        };
        _fntForm.Children.Add(CutRow("Nome curto (até 8)", id));
        var name = new TextBox { Text = sel.Name, FontSize = 11 };
        name.TextChanged += (_, _) => Set(f => f.Name = name.Text ?? string.Empty, "nome da fonte");
        _fntForm.Children.Add(CutRow("Nome", name));
        var pack = FontAtlas.Bundled(ProjectContext.ProjectDir);
        var src = new ComboBox { FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch };
        var items = pack.Select(p => p.Name).ToList();
        int si = pack.FindIndex(p => p.Source == sel.Source);
        if (si < 0)
        {
            items.Add("Arquivo: " + sel.Source);
            si = items.Count - 1;
        }
        src.ItemsSource = items;
        src.SelectedIndex = si;
        src.SelectionChanged += (_, _) =>
        {
            if (src.SelectedIndex >= 0 && src.SelectedIndex < pack.Count && pack[src.SelectedIndex].Source != FontsData.Fonts[i].Source)
                Set(f => f.Source = pack[src.SelectedIndex].Source, "arquivo da fonte");
        };
        _fntForm.Children.Add(CutRow("Arquivo", src));
        _fntForm.Children.Add(CutRow("Tamanho (px)", Num(sel.Size, 6, 40, v => Set(f => f.Size = v, "tamanho"))));
        var flags = new WrapPanel();
        flags.Children.Add(Check("Negrito", sel.Bold, v => Set(f => f.Bold = v, "negrito")));
        flags.Children.Add(Check("Borda suave", sel.Smooth, v => Set(f => f.Smooth = v, "borda suave")));
        ToolTip.SetTip(flags, "Borda suave: tons intermediários (letras grandes e arredondadas). Desligado: pixel puro (fontes de pixel).");
        _fntForm.Children.Add(CutRow("Traço", flags));
        _fntForm.Children.Add(CutRow("Contorno (px)", Num(sel.Outline, 0, 2, v => Set(f => f.Outline = v, "contorno"))));
        _fntForm.Children.Add(CutRow("Cor do contorno", ColorField(sel.OutlineColor, c => Set(f => f.OutlineColor = c, "cor do contorno"))));
        UpdateFontInfo();
    }

    private void UpdateFontInfo()
    {
        if (_fntInfo == null) return;
        GameFontDef? f = SelectedFont;
        string dir = ProjectContext.ProjectDir;
        FontAtlas? a = f == null ? null : TextScreens.Atlas(dir, f);
        int totalKb = 0;
        foreach (GameFontDef x in FontsData.Fonts)
        {
            if (TextScreens.Atlas(dir, x) is { } xa) totalKb += (xa.Width * xa.Height / 2 + 32 + 1023) / 1024;
        }
        if (f == null)
        {
            _fntInfo.Text = string.Empty;
            _fntAtlasImg!.Source = null;
            return;
        }
        if (a == null)
        {
            _fntInfo.Text = FontAtlas.ResolveSource(dir, f.Source) == null ? $"✖ O arquivo '{f.Source}' não existe." : "✖ Não coube em 256 x 256: diminua o tamanho ou o contorno.";
            _fntAtlasImg!.Source = null;
            return;
        }
        int missing = FontAtlas.Charset.Distinct().Count(c => a.Find(c) == null);
        string letters = missing > 0 ? $", {missing} sem desenho na fonte (saem como '?')" : ", todas com acento";
        _fntInfo.Text = string.Create(CultureInfo.InvariantCulture,
            $"Atlas {a.Width}x{a.Height} (16 cores) = {a.Width * a.Height / 2 / 1024.0:0.0} KB de VRAM, {a.Glyphs.Count} letras{letters}. Altura da linha {a.LineHeight} px. Todas as fontes: ~{totalKb} KB (texturas e fontes dividem ~700 KB da VRAM, x de 320 a 1023).");
        // a imagem da fonte: o índice pela paleta, em fundo escuro
        var img = new RgbFrame(a.Width, a.Height);
        img.Fill(0, 0, a.Width, a.Height, 40, 40, 60);
        for (int k = 0; k < a.Pixels.Length; k++)
        {
            byte idx = a.Pixels[k];
            if (idx == 0) continue;
            ushort c = a.Clut[idx];
            img.Pixels[k * 3] = (byte)((c & 31) * 255 / 31);
            img.Pixels[k * 3 + 1] = (byte)(((c >> 5) & 31) * 255 / 31);
            img.Pixels[k * 3 + 2] = (byte)(((c >> 10) & 31) * 255 / 31);
        }
        _fntAtlasImg!.Source = FrameBitmap(img);
    }

    private void BuildStyleForm()
    {
        if (_styForm == null) return;
        _styForm.Children.Clear();
        TextStyleDef? sel = SelectedStyle;
        if (sel == null)
        {
            _styForm.Children.Add(CutLabel("Nenhum estilo. Clique em Novo estilo."));
            return;
        }
        int i = _styList!.SelectedIndex;
        void Set(Action<TextStyleDef> a, string what) => ChangeFonts(n => a(n.Styles[i]), what);
        var id = new TextBox { Text = sel.Id, FontSize = 11 };
        id.TextChanged += (_, _) =>
        {
            string nid = (id.Text ?? string.Empty).Trim().ToUpperInvariant();
            string old = FontsData.Styles[i].Id;
            if (nid == old) return;
            ChangeFonts(n =>
            {
                n.Styles[i].Id = nid;
                foreach (TextUse u in n.Uses.Where(kv => kv.Value == old).Select(kv => kv.Key).ToList()) n.Uses[u] = nid; // os usos acompanham
            }, $"estilo {old} → {nid}");
            BuildUsesPanel();
        };
        _styForm.Children.Add(CutRow("Nome curto (até 12)", id));
        var name = new TextBox { Text = sel.Name, FontSize = 11 };
        name.TextChanged += (_, _) => Set(s => s.Name = name.Text ?? string.Empty, "nome do estilo");
        _styForm.Children.Add(CutRow("Nome", name));
        var fonts = new List<string> { "BIOS (8x8, sem acento e sem cor)" };
        fonts.AddRange(FontsData.Fonts.Select(f => f.Id));
        var font = new ComboBox { ItemsSource = fonts, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch, SelectedIndex = sel.Font == "BIOS" ? 0 : FontsData.Fonts.FindIndex(f => f.Id == sel.Font) + 1 };
        font.SelectionChanged += (_, _) =>
        {
            if (font.SelectedIndex < 0) return;
            string v = font.SelectedIndex == 0 ? "BIOS" : FontsData.Fonts[font.SelectedIndex - 1].Id;
            if (v != FontsData.Styles[i].Font) Set(s => s.Font = v, "fonte do estilo");
        };
        _styForm.Children.Add(CutRow("Fonte", font));
        var preset = new ComboBox { ItemsSource = StylePresets.Select(p => p.Name).ToList(), PlaceholderText = "(escolha para aplicar)", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch };
        preset.SelectionChanged += (_, _) =>
        {
            if (preset.SelectedIndex < 0) return;
            var (pname, apply) = StylePresets[preset.SelectedIndex];
            ChangeFonts(n => apply(n.Styles[i]), $"modelo '{pname}' aplicado", rebuildForms: true);
            _fntT = 0;
        };
        _styForm.Children.Add(CutRow("Modelo pronto", preset));
        _styForm.Children.Add(CutRow("Cor (em cima)", ColorField(sel.Color, c => Set(s => s.Color = c, "cor"))));
        _styForm.Children.Add(CutRow("Degradê", Check("Ligado: de cima para baixo", sel.Gradient, v => Set(s => s.Gradient = v, "degradê"))));
        _styForm.Children.Add(CutRow("Cor de baixo", ColorField(sel.Color2, c => Set(s => s.Color2 = c, "cor de baixo"))));
        _styForm.Children.Add(CutRow("Sombra", Check("Ligada (1 px para baixo e à direita, vezes a escala)", sel.Shadow, v => Set(s => s.Shadow = v, "sombra"))));
        _styForm.Children.Add(CutRow("Cor da sombra", ColorField(sel.ShadowColor, c => Set(s => s.ShadowColor = c, "cor da sombra"))));
        var align = new ComboBox { ItemsSource = new[] { "Esquerda", "Centro", "Direita" }, SelectedIndex = (int)sel.Align, FontSize = 11 };
        align.SelectionChanged += (_, _) =>
        {
            if (align.SelectedIndex >= 0) Set(s => s.Align = (TextAlign)align.SelectedIndex, "alinhamento");
        };
        _styForm.Children.Add(CutRow("Alinhamento", align));
        _styForm.Children.Add(CutRow("Entre letras (px)", Num(sel.LetterSpacing, -2, 8, v => Set(s => s.LetterSpacing = v, "espaço entre letras"))));
        _styForm.Children.Add(CutRow("Entre linhas (px)", Num(sel.LineSpacing, -4, 16, v => Set(s => s.LineSpacing = v, "espaço entre linhas"))));
        _styForm.Children.Add(CutRow("Escala (pixel grande)", Num(sel.Scale, 1, 4, v => Set(s => s.Scale = v, "escala"))));
        var fx = new ComboBox
        {
            ItemsSource = new[] { "Nenhum", "Aparecer (do escuro)", "Máquina de escrever", "Piscar", "Deslizar (sobe)", "Tremer", "Onda" },
            SelectedIndex = (int)sel.Effect, FontSize = 11,
        };
        fx.SelectionChanged += (_, _) =>
        {
            if (fx.SelectedIndex < 0) return;
            Set(s => s.Effect = (TextEffect)fx.SelectedIndex, "efeito");
            _fntT = 0;
        };
        _styForm.Children.Add(CutRow("Efeito", fx));
        var speed = Num(sel.Speed, 0, 10000, v => Set(s => s.Speed = v, "velocidade"));
        ToolTip.SetTip(speed, "Máquina de escrever: letras por segundo. Aparecer, piscar, deslizar: milissegundos. 0 = o padrão do jogo.");
        _styForm.Children.Add(CutRow("Velocidade (0 = padrão)", speed));
    }

    private void BuildUsesPanel()
    {
        if (_fntUses == null) return;
        _fntUses.Children.Clear();
        var options = new List<string> { "(fonte da BIOS, como antes)" };
        options.AddRange(FontsData.Styles.Select(s => s.Id));
        foreach (TextUse use in Enum.GetValues<TextUse>())
        {
            int sel = FontsData.Uses.TryGetValue(use, out string? id) ? FontsData.Styles.FindIndex(s => s.Id == id) + 1 : 0;
            var c = new ComboBox { ItemsSource = options, SelectedIndex = Math.Max(0, sel), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Stretch };
            TextUse u = use;
            c.SelectionChanged += (_, _) =>
            {
                if (_fntSync || c.SelectedIndex < 0) return;
                string? v = c.SelectedIndex == 0 ? null : FontsData.Styles[c.SelectedIndex - 1].Id;
                FontsData.Uses.TryGetValue(u, out string? cur);
                if (v == cur) return;
                ChangeFonts(n =>
                {
                    if (v == null) n.Uses.Remove(u);
                    else n.Uses[u] = v;
                }, $"{FontsFile.UseNames[(int)u]} = {v ?? "fonte da BIOS"}");
                if (_fntScreen != null) _fntScreen.SelectedIndex = ScreenOf(u);
            };
            _fntUses.Children.Add(CutRow(FontsFile.UseNames[(int)use], c));
        }
    }

    private static int ScreenOf(TextUse u) => u switch
    {
        TextUse.Titulo or TextUse.AperteStart or TextUse.Rodape => (int)TextScreen.Inicio,
        TextUse.Mensagem => (int)TextScreen.Mensagem,
        TextUse.Dica => (int)TextScreen.Dica,
        TextUse.Legenda => (int)TextScreen.Legenda,
        TextUse.Final => (int)TextScreen.Final,
        _ => (int)TextScreen.Abertura,
    };

    private void DrawFontPreview()
    {
        if (_fntPreview == null || _fntScreen == null) return;
        var screen = (TextScreen)Math.Max(0, _fntScreen.SelectedIndex);
        RgbFrame f = TextScreens.Render(ProjectContext.ProjectDir, screen, FontsData, GameFlow, _fntT, _fntFree?.Text ?? string.Empty, SelectedStyle?.Id);
        _fntPreview.Source = FrameBitmap(f);
    }

    // ------------------------------------------------------------------ botões

    private static string FreeId(IEnumerable<string> used, string wanted, int max)
    {
        var set = used.ToHashSet(StringComparer.Ordinal);
        string b = new string(wanted.ToUpperInvariant().Where(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_').ToArray());
        if (b.Length == 0) b = "FONTE";
        if (b.Length > max) b = b[..max];
        if (!set.Contains(b)) return b;
        for (int n = 2; ; n++)
        {
            string s = n.ToString(CultureInfo.InvariantCulture);
            string id = b[..Math.Min(b.Length, max - s.Length)] + s;
            if (!set.Contains(id)) return id;
        }
    }

    internal bool AddPackFont(int packIndex = -1)
    {
        var pack = FontAtlas.Bundled(ProjectContext.ProjectDir);
        int k = packIndex >= 0 ? packIndex : _fntPack?.SelectedIndex ?? -1;
        if (k < 0 || k >= pack.Count) return false;
        var (source, pname) = pack[k];
        bool pixel = source.Contains("pressstart", StringComparison.OrdinalIgnoreCase) || source.Contains("silkscreen", StringComparison.OrdinalIgnoreCase) ||
                     source.Contains("vt323", StringComparison.OrdinalIgnoreCase) || source.Contains("pixelify", StringComparison.OrdinalIgnoreCase) ||
                     source.Contains("jersey", StringComparison.OrdinalIgnoreCase);
        string id = FreeId(FontsData.Fonts.Select(f => f.Id), pname.Split(' ')[0], 8);
        bool ok = ChangeFonts(n => n.Fonts.Add(new GameFontDef { Id = id, Name = pname, Source = source, Size = pixel ? 8 : 16, Smooth = !pixel, Outline = 1 }),
            $"fonte {id} ({pname}) acrescentada", rebuildForms: true);
        if (_fntList != null) _fntList.SelectedIndex = FontsData.Fonts.Count - 1;
        return ok;
    }

    /// <summary>Copia um TTF/OTF para a pasta fonts do projeto e acrescenta a fonte.</summary>
    internal bool AddFontFile(string path)
    {
        if (ProjectContext.ProjectDir is not { } dir || !File.Exists(path)) return false;
        string folder = Path.Combine(dir, "fonts");
        Directory.CreateDirectory(folder);
        string target = Path.Combine(folder, Path.GetFileName(path));
        if (!string.Equals(Path.GetFullPath(target), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) File.Copy(path, target, overwrite: true);
        string id = FreeId(FontsData.Fonts.Select(f => f.Id), Path.GetFileNameWithoutExtension(path), 8);
        bool ok = ChangeFonts(n => n.Fonts.Add(new GameFontDef { Id = id, Name = Path.GetFileNameWithoutExtension(path), Source = "fonts/" + Path.GetFileName(path), Size = 16, Smooth = true, Outline = 1 }),
            $"'{Path.GetFileName(path)}' importada como {id}", rebuildForms: true);
        if (_fntList != null) _fntList.SelectedIndex = FontsData.Fonts.Count - 1;
        return ok;
    }

    private async Task ImportFontAsync()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Fonte para o jogo (TTF/OTF)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Fonte") { Patterns = ["*.ttf", "*.otf"] }],
        });
        string? src = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (src != null) AddFontFile(src);
    }

    internal bool DuplicateFont()
    {
        if (SelectedFont is not { } f) return false;
        GameFontDef copy = f.Clone();
        copy.Id = FreeId(FontsData.Fonts.Select(x => x.Id), f.Id, 8);
        copy.Name = f.Name + " (cópia)";
        bool ok = ChangeFonts(n => n.Fonts.Add(copy), $"fonte {copy.Id} (cópia de {f.Id})", rebuildForms: true);
        if (_fntList != null) _fntList.SelectedIndex = FontsData.Fonts.Count - 1;
        return ok;
    }

    internal bool DeleteFont()
    {
        if (SelectedFont is not { } f) return false;
        if (FontsData.Styles.FirstOrDefault(s => s.Font == f.Id) is { } user)
        {
            if (_fntStatus != null)
            {
                _fntStatus.Text = $"✖ O estilo '{user.Id}' usa a fonte {f.Id}; troque a fonte dele antes.";
                _fntStatus.Foreground = Brush("#F38BA8");
            }
            return false;
        }
        int i = _fntList!.SelectedIndex;
        return ChangeFonts(n => n.Fonts.RemoveAt(i), $"fonte {f.Id} tirada", rebuildForms: true);
    }

    internal bool AddStyle()
    {
        string font = FontsData.Fonts.Count > 0 ? FontsData.Fonts[0].Id : "BIOS";
        string id = FreeId(FontsData.Styles.Select(s => s.Id), "ESTILO", 12);
        bool ok = ChangeFonts(n => n.Styles.Add(new TextStyleDef { Id = id, Name = "Novo estilo", Font = font, Speed = 0 }), $"estilo {id} criado", rebuildForms: true);
        if (_styList != null) _styList.SelectedIndex = FontsData.Styles.Count - 1;
        return ok;
    }

    internal bool DuplicateStyle()
    {
        if (SelectedStyle is not { } s) return false;
        TextStyleDef copy = s.Clone();
        copy.Id = FreeId(FontsData.Styles.Select(x => x.Id), s.Id, 12);
        copy.Name = s.Name + " (cópia)";
        bool ok = ChangeFonts(n => n.Styles.Add(copy), $"estilo {copy.Id} (cópia de {s.Id})", rebuildForms: true);
        if (_styList != null) _styList.SelectedIndex = FontsData.Styles.Count - 1;
        return ok;
    }

    internal bool DeleteStyle()
    {
        if (SelectedStyle is not { } s) return false;
        int i = _styList!.SelectedIndex;
        return ChangeFonts(n =>
        {
            n.Styles.RemoveAt(i);
            foreach (TextUse u in n.Uses.Where(kv => kv.Value == s.Id).Select(kv => kv.Key).ToList()) n.Uses.Remove(u);
        }, $"estilo {s.Id} tirado (os usos dele voltaram para a fonte da BIOS)", rebuildForms: true);
    }
    private StackPanel? _fntTexts;

    /// <summary>
    /// Os textos da tela da prévia (24/10): a tela de início (o título, o "aperte START", o rodapé), a tela do final (as
    /// linhas) e a abertura do estúdio (o texto legal), do roteiro do jogo (game_flow.json, o mesmo do Game Director → 6.
    /// Roteiro). Enter ou sair do campo grava; as linhas separadas por "|". A mensagem, a dica e a legenda vêm das salas e
    /// das cenas.
    /// </summary>
    private void FillScreenTexts()
    {
        if (_fntTexts == null || _fntScreen == null) return;
        _fntTexts.Children.Clear();
        GameFlowDef f = GameFlow;
        void Field(string label, string value, Action<GameFlowDef, string> apply, string tip)
        {
            var box = new TextBox { Name = "FntTexto" + label.Replace(" ", string.Empty, StringComparison.Ordinal), Text = value, FontSize = 11, MinWidth = 420 };
            ToolTip.SetTip(box, tip);
            void Save()
            {
                string v = box.Text ?? string.Empty;
                GameFlowDef next = GameFlow.Clone();
                apply(next, v);
                if (SaveGameFlow(next, label.ToLowerInvariant() + ": " + v)) _fntT = 0;
            }
            box.LostFocus += (_, _) => Save();
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) Save();
            };
            _fntTexts.Children.Add(CutRow(label, box));
        }
        static List<string> Lines(string v) => [.. v.Split('|').Select(x => x.Trim()).Where(x => x.Length > 0)];
        switch (_fntScreen.SelectedIndex)
        {
            case 0:
                Field("Título", f.Title, (n, v) => n.Title = v, "O título do jogo na tela de início e no menu");
                Field("Texto que pisca", f.PressStart, (n, v) => n.PressStart = v, "O \"APERTE START\" da tela de início");
                Field("Rodapé", f.Footer, (n, v) => n.Footer = v, "O rodapé da tela de início");
                break;
            case 4:
                Field("Linhas do final", string.Join(" | ", f.EndingLines), (n, v) => n.EndingLines = Lines(v), "As linhas da tela do final, separadas por |");
                break;
            case 5:
                Field("Imagem da tela de título (.tim de 16 bits)", f.TitleImage, (n, v) => n.TitleImage = v.Trim(), "O fundo das telas de \"aperte Start\" e do menu, em assets/splash. Vazio, vale a imagem da abertura, se for do jogo.");
                Field("Texto legal", string.Join(" | ", f.SplashLines), (n, v) => n.SplashLines = Lines(v), "As linhas da abertura do estúdio, separadas por |");
                break;
            case 1:
            case 2:
            case 3:
                _fntTexts.Children.Add(CutLabel("Os textos desta tela vêm do jogo: a mensagem e a dica das interações das salas (🎮 Viewport, painel da sala) e a legenda das cenas (🎬 Cenas). Use o \"Texto livre\" para testar a fonte.", "#A6ADC8"));
                break;
        }
        if (_fntScreen.SelectedIndex is 0 or 4 or 5)
            _fntTexts.Children.Add(CutLabel("Grava no roteiro do jogo (o mesmo do 🎬 Game Director → 6. Roteiro); Enter ou sair do campo.", "#6C7086"));
    }
}
