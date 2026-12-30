using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Texturas pela interface: escolher/trocar/tirar (com desfazer), repetição, importar imagem e o desenho no viewport.</summary>
[Collection("Studio")]
public sealed class TexturesUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public TexturesUiTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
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

    /// <summary>Cores diferentes nos pixels do objeto (pelo número dele no desenho).</summary>
    private static int ColorsOf(MainWindow w, Viewport3DControl v, string name)
    {
        v.InvalidateVisual();
        w.CaptureRenderedFrame();
        int id = v.Items.ToList().FindIndex(i => v.Scene.Find(i.Id)?.Name == name) + 1;
        var (rw, rh, ids) = v.RasterIds;
        int[] px = v.RasterPixels;
        var colors = new HashSet<int>();
        for (int i = 0; i < rw * rh; i++) if (ids![i] == id) colors.Add(px[i]);
        return colors.Count;
    }

    [AvaloniaFact]
    public void ChooseSwapRemoveImportAndDrawTextures()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        var rooms = (combo.ItemsSource as IEnumerable<string>)!.ToList();
        combo.SelectedIndex = rooms.IndexOf("Sala 1: Hall Principal");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        // a biblioteca do projeto: as padrão e o que a pessoa importou (o exemplo pode ter texturas a mais)
        Assert.Equal(TextureLibrary.Scan(_project).Count, w.TextureLibraryItems.Count);
        Assert.True(w.TextureLibraryItems.Count >= TextureLibrary.Defaults.Length);

        // a parede do fundo vem com tijolo; o painel mostra
        SceneObject wall = v.Scene.Objects.Single(o => o.Name == "Parede fundo");
        v.Scene.SelectOnly(wall.Id);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.StartsWith("Tijolo (tijo)", w.FindControl<ComboBox>("VpTexCombo")!.SelectedItem as string, StringComparison.Ordinal);
        Assert.Equal("2", w.FindControl<TextBox>("VpTexTile")!.Text);

        // trocar para pedra (pelo combo) e desfazer
        var texCombo = w.FindControl<ComboBox>("VpTexCombo")!;
        texCombo.SelectedIndex = w.TextureLibraryItems.ToList().FindIndex(t => t.Name == "pedr") + 1;
        Assert.Equal(new ObjectTexture("pedr", 2f), v.Scene.Find(wall.Id)!.Texture);
        v.Scene.Undo();
        Assert.Equal("tijo", v.Scene.Find(wall.Id)!.Texture!.Name);

        // repetição: inválida recusada, válida aplicada
        v.Scene.SelectOnly(wall.Id);
        w.FindControl<TextBox>("VpTexTile")!.Text = "0,05";
        Assert.False(w.ApplyTextureTile());
        w.FindControl<TextBox>("VpTexTile")!.Text = "1,5";
        Assert.True(w.ApplyTextureTile());
        Assert.Equal(1.5f, v.Scene.Find(wall.Id)!.Texture!.TileMeters);

        // o piso com textura tem várias cores no desenho; sem textura, a cor lisa
        v.Ps1Preview = false;
        v.TrackRasterIds = true;
        Assert.True(ColorsOf(w, v, "Piso") > 4);
        SceneObject floor = v.Scene.Objects.Single(o => o.Name == "Piso");
        v.Scene.SelectOnly(floor.Id);
        Assert.Equal(1, w.ApplyTexture(null));
        Assert.Null(v.Scene.Find(floor.Id)!.Texture);
        Assert.InRange(ColorsOf(w, v, "Piso"), 1, 3);

        // importar uma imagem (100×50): vira textura da biblioteca e vai para o selecionado
        string png = Path.Combine(Path.GetTempPath(), "Grade Teste.png");
        using (var bmp = new SkiaSharp.SKBitmap(100, 50))
        {
            for (int y = 0; y < 50; y++) for (int x = 0; x < 100; x++) bmp.SetPixel(x, y, ((x / 10) + (y / 10)) % 2 == 0 ? SkiaSharp.SKColors.Yellow : SkiaSharp.SKColors.Navy);
            using var data = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(png, data.ToArray());
        }
        try
        {
            Assert.Equal("grad", w.ImportTexture(png, eightBit: false));
            TextureEntry imported = w.TextureLibraryItems.Single(t => t.Name == "grad");
            Assert.Equal((100, 50, 4), (imported.Width, imported.Height, imported.Bpp));
            Assert.Equal("grad", v.Scene.Find(floor.Id)!.Texture!.Name);
            Assert.True(File.Exists(TextureLibrary.PathFor(_project, "grad")));
            Assert.True(ColorsOf(w, v, "Piso") >= 2);
        }
        finally
        {
            File.Delete(png);
        }

        // foto: a prévia PS1 com as texturas e o painel
        v.Ps1Preview = true;
        v.Scene.SelectOnly(wall.Id);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "texturas_painel.png"));
        w.Close();
    }
}
