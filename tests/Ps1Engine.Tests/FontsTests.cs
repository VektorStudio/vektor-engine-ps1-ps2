using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Fonts;
using Ps1Engine.Core.Video;
using SkiaSharp;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Fontes e estilos: atlas de 4 bits, TIM, acentos, medidas, prévia como o PS1, build e VRAM depois das texturas.</summary>
public class FontsTests
{
    private static string Bundled(string rel) => FontAtlas.ResolveSource(Path.GetTempPath(), "pacote:" + rel) ?? throw new FileNotFoundException(rel);

    [Fact]
    public void PackHasTheDownloadedFonts()
    {
        var list = FontAtlas.Bundled();
        Assert.Equal(15, list.Count);
        Assert.Contains(list, f => f.Source == "pacote:pressstart2p/PressStart2P-Regular.ttf");
        Assert.Contains(list, f => f.Source == "pacote:creepster/Creepster-Regular.ttf");
    }

    [Fact]
    public void AtlasHasAccentsFitsAPageAndMakesAValidTim()
    {
        FontAtlas a = FontAtlas.Build(Bundled("pressstart2p/PressStart2P-Regular.ttf"), new GameFontDef { Id = "PIXEL", Size = 8, Outline = 1 });
        Assert.InRange(a.Width, 4, 256);
        Assert.InRange(a.Height, 1, 256);
        Assert.Equal(0, a.Width % 4);
        foreach (char c in "AaçÇãõéÊ?") Assert.NotNull(a.Find(c));
        Assert.Equal(0, a.Clut[0]);                       // 0 = transparente
        Assert.All(a.Clut.Skip(1), c => Assert.True((c & 0x8000) != 0)); // o resto com STP
        Assert.Contains(a.Pixels, p => p == 1);           // contorno
        Assert.Contains(a.Pixels, p => p == 15);          // preenchimento
        byte[] tim = a.ToTim();
        Assert.Empty(AssetValidator.Validate("x.tim", tim));
        var geo = VramAllocator.ReadTimGeometry(tim);
        Assert.Equal((4, a.Width / 4, a.Height, 16, 1), geo);
        // medida: 1 letra a mais com espaçamento de 2 = 2 pixels a mais por letra
        var st = new TextStyleDef { Font = "PIXEL" };
        int w0 = a.LineWidth(FontAtlas.Codes("ABC"), st);
        st.LetterSpacing = 2;
        Assert.Equal(w0 + 6, a.LineWidth(FontAtlas.Codes("ABC"), st));
        st.Scale = 2;
        Assert.Equal((w0 + 6) * 2, a.LineWidth(FontAtlas.Codes("ABC"), st));
    }

    [Fact]
    public void PreviewDrawsColorGradientAndShadowLikeThePs1()
    {
        FontAtlas a = FontAtlas.Build(Bundled("silkscreen/Silkscreen-Regular.ttf"), new GameFontDef { Id = "S", Size = 16 });
        var st = new TextStyleDef { Font = "S", Color = [255, 0, 0], Align = TextAlign.Esquerda, Scale = 2 };
        var f = new RgbFrame(320, 240);
        a.Draw(f, "I", st, 10, 10);
        // o "I" pintado de vermelho: a textura (31) vezes a cor do vértice (128) = 31 → 255
        Assert.Contains(Enumerable.Range(0, 320 * 240), i => f.Pixels[i * 3] == 255 && f.Pixels[i * 3 + 1] == 0);
        // degradê: o topo da letra mais perto da cor 1, a base da cor 2
        var g = new TextStyleDef { Font = "S", Color = [255, 255, 255], Gradient = true, Color2 = [0, 0, 255], Align = TextAlign.Esquerda };
        var f2 = new RgbFrame(320, 240);
        a.Draw(f2, "I", g, 10, 10);
        var lit = Enumerable.Range(0, 320 * 240).Where(i => f2.Pixels[i * 3 + 2] > 0).ToList();
        int topY = lit.Min() / 320, botY = lit.Max() / 320;
        Assert.True(f2.Pixels[(topY * 320 + lit.First() % 320) * 3] > f2.Pixels[lit.Last() * 3], "o vermelho cai de cima para baixo");
        // alinhamento: no centro, a linha fica em volta do x
        var c = new TextStyleDef { Font = "S", Align = TextAlign.Centro };
        var f3 = new RgbFrame(320, 240);
        a.Draw(f3, "IIII", c, 160, 10);
        var xs = Enumerable.Range(0, 320 * 240).Where(i => f3.Pixels[i * 3] > 0).Select(i => i % 320).ToList();
        Assert.InRange((xs.Min() + xs.Max()) / 2, 156, 164);
    }

    [Fact]
    public void BuildWritesTimsCodeAndKeepsTexturesInPlace()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            // antes das fontes (o exemplo já tem fontes: tiradas aqui): onde as texturas ficam
            File.Delete(FontsFile.PathIn(proj));
            Directory.Delete(Path.Combine(proj, "assets", "fonts"), recursive: true);
            var before = AssetCdStager.Stage(proj);
            Assert.True(before.Success, string.Join("; ", before.Errors));
            var texBefore = before.Vram!.Placements.ToDictionary(p => p.Name, p => p.Image);
            new FontsFile
            {
                Fonts = [new GameFontDef { Id = "PIXEL", Source = "pacote:pressstart2p/PressStart2P-Regular.ttf", Size = 8, Outline = 1 },
                         new GameFontDef { Id = "TERROR", Source = "pacote:creepster/Creepster-Regular.ttf", Size = 24, Smooth = true }],
                Styles = [new TextStyleDef { Id = "MSG", Font = "PIXEL", Color = [240, 240, 200] },
                          new TextStyleDef { Id = "TITULO", Font = "TERROR", Gradient = true, Color = [255, 60, 60], Color2 = [80, 0, 0], Scale = 1, Effect = TextEffect.Aparecer }],
                Uses = new() { [TextUse.Mensagem] = "MSG", [TextUse.Titulo] = "TITULO" },
            }.Save(proj);
            FontBuildResult r = FontBuilder.Build(proj);
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            Assert.True(File.Exists(Path.Combine(proj, "assets", "fonts", "pixel.tim")));
            string c = File.ReadAllText(Path.Combine(proj, "src", "font_data.c"));
            Assert.Contains("const uint32_t g_FontCount = 2;", c, StringComparison.Ordinal);
            Assert.Contains("const int8_t g_TextUse[TEXT_USE_COUNT] = { 1, -1, -1, 0, -1, -1, -1, -1 };", c, StringComparison.Ordinal);
            Assert.Contains("const FontCheck g_FontCheck = { 0, \"A\\303\\247\\303\\243o\",", c, StringComparison.Ordinal); // "Ação" em UTF-8
            // depois das fontes: as texturas no mesmo lugar, as fontes em outro
            var after = AssetCdStager.Stage(proj);
            Assert.True(after.Success, string.Join("; ", after.Errors));
            foreach (var (name, rect) in texBefore) Assert.Equal(rect, after.Vram!.Placements.Single(p => p.Name == name).Image);
            Assert.Contains(after.Vram!.Placements, p => p.Name == "FONT_PIXEL.TIM");
            Assert.Empty(VramAllocator.FindOverlaps(after.Vram!));
            // estilo com fonte que não existe: recusado
            FontsFile bad = FontsFile.Load(proj);
            bad.Styles[0].Font = "NADA";
            bad.Save(proj);
            Assert.Contains(FontBuilder.Build(proj).Problems, p => p.Contains("NADA", StringComparison.Ordinal));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }

    [Fact]
    public void EffectsFollowTheGameRules()
    {
        FontAtlas a = FontAtlas.Build(Bundled("silkscreen/Silkscreen-Regular.ttf"), new GameFontDef { Id = "S", Size = 8 });
        int Lit(RgbFrame f) => Enumerable.Range(0, 320 * 240).Count(i => f.Pixels[i * 3] + f.Pixels[i * 3 + 1] + f.Pixels[i * 3 + 2] > 0);
        // máquina de escrever, 10 letras/s: em 250 ms, 2 letras
        var typing = new TextStyleDef { Font = "S", Effect = TextEffect.MaquinaDeEscrever, Speed = 10 };
        Assert.Equal(2, a.Draw(new RgbFrame(320, 240), "ABCDEF", typing, 160, 100, 250));
        Assert.Equal(6, a.Draw(new RgbFrame(320, 240), "ABCDEF", typing, 160, 100, null)); // sem tempo: o texto inteiro
        // piscar (500 ms): aceso de 0 a 499, apagado de 500 a 999
        var blink = new TextStyleDef { Font = "S", Effect = TextEffect.Piscar, Speed = 0 };
        Assert.Equal(3, a.Draw(new RgbFrame(320, 240), "ABC", blink, 160, 100, 100));
        Assert.Equal(0, a.Draw(new RgbFrame(320, 240), "ABC", blink, 160, 100, 600));
        // aparecer: no começo preto, no fim aceso
        var fade = new TextStyleDef { Font = "S", Effect = TextEffect.Aparecer, Speed = 1000 };
        var f0 = new RgbFrame(320, 240);
        a.Draw(f0, "ABC", fade, 160, 100, 0);
        var f1 = new RgbFrame(320, 240);
        a.Draw(f1, "ABC", fade, 160, 100, 1000);
        Assert.Equal(0, Lit(f0));
        Assert.True(Lit(f1) > 20);
        // deslizar: começa 24 px abaixo
        var slide = new TextStyleDef { Font = "S", Effect = TextEffect.Deslizar, Speed = 400 };
        var s0 = new RgbFrame(320, 240);
        a.Draw(s0, "I", slide, 160, 100, 0);
        var s1 = new RgbFrame(320, 240);
        a.Draw(s1, "I", slide, 160, 100, 400);
        int Top(RgbFrame f) => Enumerable.Range(0, 320 * 240).First(i => f.Pixels[i * 3] > 0) / 320;
        Assert.Equal(FontAtlas.SlidePx, Top(s0) - Top(s1));
    }

    [Fact]
    public void GameAsciiTableMatchesTheStudioBiosText()
    {
        // o Text_Ascii do font.c (fonte da BIOS) tira os acentos igual ao GameFlowDef.ForBiosFont do Studio
        string c = File.ReadAllText(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "engines", "ps1", "src", "font.c"));
        int at = c.IndexOf("s_fold[65] = \"", StringComparison.Ordinal);
        Assert.True(at > 0);
        string table = c.Substring(at + "s_fold[65] = \"".Length, 64);
        for (int k = 0; k < 64; k++)
        {
            string expected = Ps1Engine.Core.World.GameFlowDef.ForBiosFont(((char)(0xC0 + k)).ToString());
            Assert.True(expected == table[k].ToString(), $"U+{0xC0 + k:X4} '{(char)(0xC0 + k)}': jogo '{table[k]}', Studio '{expected}'");
        }
    }

    [Fact]
    public void ScreensPutEachUseWhereTheGameDraws()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            FontsFile file = FontsFile.Load(proj);
            var flow = new Ps1Engine.Core.World.GameFlowDef { Title = "CASA", PressStart = "APERTE START", Footer = "(C) 2026" };
            // título com estilo (vermelho do degradê) em volta da linha 8 da BIOS (y = 84)
            RgbFrame start = TextScreens.Render(proj, TextScreen.Inicio, file, flow, 2000);
            var red = Enumerable.Range(0, 320 * 240).Where(i => start.Pixels[i * 3] > 120 && start.Pixels[i * 3 + 1] < 80).Select(i => i / 320).ToList();
            Assert.NotEmpty(red);
            Assert.InRange((red.Min() + red.Max()) / 2, 74, 94);
            // sem estilos: tudo na fonte da BIOS (cinza), título na linha 8 (y 80..87)
            RgbFrame bios = TextScreens.Render(proj, TextScreen.Inicio, new FontsFile(), flow, 0);
            var gray = Enumerable.Range(0, 320 * 240).Where(i => bios.Pixels[i * 3] == 150 || bios.Pixels[i * 3] == 148).Select(i => i / 320).ToList();
            Assert.Contains(gray, y => y is >= 80 and < 88);
            // mensagem: a caixa escurece o fundo e o texto fica dentro dela
            RgbFrame msg = TextScreens.Render(proj, TextScreen.Mensagem, file, flow, 100000);
            Assert.Equal(10, msg.Pixels[(200 * 320 + 10) * 3]);   // 20 / 2
            Assert.Equal(20, msg.Pixels[(100 * 320 + 10) * 3]);   // fora da caixa
            var text = Enumerable.Range(0, 320 * 240).Where(i => msg.Pixels[i * 3] > 150).Select(i => i / 320).ToList();
            Assert.True(text.Min() >= 168 && text.Max() < 232, $"texto de {text.Min()} a {text.Max()}");
        }
        finally
        {
            CliContractsTests.DeleteTempProject(proj);
        }
    }

    [Fact]
    public void PreviewPhotoOfSomeFonts()
    {
        // foto para olhar: a mesma conta do PS1 (VP_SHOTS ou a pasta temporária)
        var f = new RgbFrame(320, 240);
        f.Fill(0, 0, 320, 240, 20, 24, 40);
        (string Src, int Size, bool Smooth, int Outline, TextStyleDef St, string Text)[] demo =
        [
            ("pressstart2p/PressStart2P-Regular.ttf", 8, false, 1, new TextStyleDef { Color = [255, 255, 255], Shadow = true }, "Aperte START - Ação!"),
            ("creepster/Creepster-Regular.ttf", 28, true, 1, new TextStyleDef { Gradient = true, Color = [255, 80, 60], Color2 = [90, 0, 0] }, "Casa Fechada"),
            ("cinzel/Cinzel[wght].ttf", 16, true, 0, new TextStyleDef { Color = [230, 200, 120] }, "Capítulo I"),
            ("vt323/VT323-Regular.ttf", 16, false, 0, new TextStyleDef { Color = [120, 255, 120] }, "> você ouviu um barulho..."),
            ("silkscreen/Silkscreen-Regular.ttf", 8, false, 0, new TextStyleDef { Color = [200, 200, 255], Scale = 2 }, "PIXEL x2"),
            ("courierprime/CourierPrime-Regular.ttf", 12, true, 0, new TextStyleDef { Color = [240, 240, 230] }, "Diário, 3 de março."),
        ];
        int y = 8;
        foreach (var (src, size, smooth, outline, st, text) in demo)
        {
            FontAtlas a = FontAtlas.Build(Bundled(src), new GameFontDef { Id = "X", Size = size, Smooth = smooth, Outline = outline });
            a.Draw(f, text, st, 160, y);
            y += (a.LineHeight + 6) * st.Scale;
        }
        string dir = Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath();
        using var bmp = new SKBitmap(320, 240);
        for (int i = 0; i < 320 * 240; i++) bmp.SetPixel(i % 320, i / 320, new SKColor(f.Pixels[i * 3], f.Pixels[i * 3 + 1], f.Pixels[i * 3 + 2]));
        using var big = bmp.Resize(new SKImageInfo(640, 480), SKFilterQuality.None);
        using var data = big.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(dir, "fontes_previa.png"), data.ToArray());
        Assert.True(y > 120);
    }
}

/// <summary>Aba Fontes e títulos pela interface: acrescentar fonte do pacote, renomear (os estilos e usos acompanham), usos e a prévia.</summary>
[Collection("Studio")]
public sealed class FontsUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public FontsUiTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        Ps1Engine.Studio.ProjectContext.SetProject(_project);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        try
        {
            CliContractsTests.DeleteTempProject(_project);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    private static T Field<T>(Avalonia.Controls.Panel form, int index) where T : Avalonia.Controls.Control =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(form).OfType<T>().ElementAt(index);

    [AvaloniaFact]
    public void TabAddsRenamesMapsUsesAndPreviews()
    {
        var w = new Ps1Engine.Studio.MainWindow { Width = 1700, Height = 1000 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, w.FontsData.Fonts.Count);

        // fonte do pacote: Creepster
        int creep = FontAtlas.Bundled().FindIndex(f => f.Source.Contains("creepster", StringComparison.Ordinal));
        Assert.True(w.AddPackFont(creep));
        Assert.Equal(4, FontsFile.Load(_project).Fonts.Count);
        Assert.Equal("CREEPSTE", FontsFile.Load(_project).Fonts[3].Id);

        // renomear a fonte PIXEL (1ª): os estilos que usam vão junto
        w.FontList!.SelectedIndex = 0;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Field<Avalonia.Controls.TextBox>(w.FontForm!, 0).Text = "PIX";
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        FontsFile saved = FontsFile.Load(_project);
        Assert.Equal("PIX", saved.Fonts[0].Id);
        Assert.All(saved.Styles.Where(s => s.Id is "DICA" or "MENSAGEM" or "START"), s => Assert.Equal("PIX", s.Font));
        // tamanho
        Field<Avalonia.Controls.NumericUpDown>(w.FontForm!, 0).Value = 10;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(10, FontsFile.Load(_project).Fonts[0].Size);
        // a fonte usada por estilos não sai
        Assert.False(w.DeleteFont());

        // renomear o estilo DICA: o uso "Dica" vai junto
        w.StyleList!.SelectedIndex = 0;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Field<Avalonia.Controls.TextBox>(w.StyleForm!, 0).Text = "BOTAO";
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal("BOTAO", FontsFile.Load(_project).Uses[TextUse.Dica]);
        // nome inválido: não grava (o arquivo fica como estava)
        Field<Avalonia.Controls.TextBox>(w.StyleForm!, 0).Text = "A B";
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal("BOTAO", FontsFile.Load(_project).Styles[0].Id);
        Field<Avalonia.Controls.TextBox>(w.StyleForm!, 0).Text = "BOTAO";
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        // cor pelo campo "#RRGGBB"
        Field<Avalonia.Controls.TextBox>(w.StyleForm!, 2).Text = "#10FF20";
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal([16, 255, 32], FontsFile.Load(_project).Styles[0].Color);

        // usos: o título volta para a fonte da BIOS
        Field<Avalonia.Controls.ComboBox>(w.FontUsesPanel!, 0).SelectedIndex = 0;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.False(FontsFile.Load(_project).Uses.ContainsKey(TextUse.Titulo));
        // estilo novo e apagar: os usos dele saem
        Assert.True(w.AddStyle());
        int n = FontsFile.Load(_project).Styles.Count;
        Field<Avalonia.Controls.ComboBox>(w.FontUsesPanel!, 0).SelectedIndex = n;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs(); // o novo
        Assert.Equal(FontsFile.Load(_project).Styles[n - 1].Id, FontsFile.Load(_project).Uses[TextUse.Titulo]);
        w.StyleList!.SelectedIndex = n - 1;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(w.DeleteStyle());
        Assert.False(FontsFile.Load(_project).Uses.ContainsKey(TextUse.Titulo));

        // o build aceita o que a aba gravou
        Assert.True(FontBuilder.Build(_project).Ok);

        // foto da aba
        Ps1Engine.Studio.MainWindow.AbrirAba(w.FindControl<Avalonia.Controls.TabItem>("FontTab"));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.NotNull(w.FontPreviewImage!.Source);
        // os textos da tela de início na própria prévia (24/10): o título muda no roteiro do jogo
        var titulo = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<TextBox>().First(t => t.Name == "FntTextoTítulo");
        titulo.Text = "MINHA CASA";
        titulo.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter });
        Assert.Equal("MINHA CASA", Ps1Engine.Core.World.GameFlowDef.Load(_project).Title);
        Assert.Contains(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<TextBox>(), t => t.Name == "FntTextoRodapé");
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "fontes_aba.png"));
        w.Close();
    }
}
