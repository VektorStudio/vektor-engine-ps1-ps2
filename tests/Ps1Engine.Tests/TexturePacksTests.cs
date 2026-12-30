using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Texturas padrão livres (CC0) em tools/texture_packs: os pacotes estão no repositório (TIM + pacote.json + licença),
/// seguem as regras de textura do PS1, vão para o projeto uma a uma (com rótulo) e o Studio aplica nos objetos.
/// </summary>
[Collection("Studio")]
public sealed class TexturePacksTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public TexturePacksTests()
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

    [Fact]
    public void PacksAreInTheRepoAndFollowTheRules()
    {
        string repo = WorldRoomsCodegenTests.RepoRoot();
        List<TexturePack> packs = TexturePacks.List(repo);
        Assert.Equal(["arbustos", "estradas", "padrao", "papel", "prototipo", "tiny1", "tiny2"], packs.Select(p => p.Id));
        // S4 (11/11/2026): os Tiny Texture Packs (CC0) da pasta <LOCAL_ASSETS_DIR>; os nomes dos dois não se repetem
        Assert.Equal(125, packs.Single(p => p.Id == "tiny1").Textures.Count);
        Assert.Equal(160, packs.Single(p => p.Id == "tiny2").Textures.Count);
        Assert.Empty(packs.SelectMany(p => p.Textures.Select(t => t.Name)).GroupBy(n => n).Where(g => g.Count() > 1));
        Assert.Equal(28, packs.Single(p => p.Id == "prototipo").Textures.Count);
        Assert.Equal(42, packs.Single(p => p.Id == "papel").Textures.Count);
        Assert.Equal(96, packs.Single(p => p.Id == "estradas").Textures.Count);
        Assert.Equal(5, packs.Single(p => p.Id == "arbustos").Textures.Count);
        foreach (TexturePack p in packs)
        {
            // CC0, menos as texturas padrão do Studio (pedido 2, item 9), feitas por código próprio do projeto
            if (p.Id == TexturasPadrao.Id) Assert.StartsWith("própria", p.License, StringComparison.Ordinal);
            else Assert.StartsWith("CC0", p.License, StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(TexturePacks.Root(repo), p.Id, "LICENCA.txt")), p.Id);
            Assert.Equal(p.Textures.Count, p.Textures.Select(t => t.Name).Distinct().Count());
            foreach (PackTexture t in p.Textures)
            {
                Assert.True(TextureLibrary.ValidName(t.Name), t.Name);
                var (w, h, bpp, argb) = TextureLibrary.Decode(File.ReadAllBytes(TexturePacks.TimPath(repo, p, t)));
                Assert.Equal((t.Width, t.Height, t.Bpp), (w, h, bpp));
                Assert.DoesNotContain(TextureRules.CheckTexture(w, h, bpp), r => r.Level != TextureRuleLevel.Ok);
                Assert.True(argb.Distinct().Count() <= (bpp == 4 ? 16 : 256));
            }
        }
        // os arbustos têm fundo transparente (a cor 0 do PS1)
        TexturePack bushes = packs.Single(p => p.Id == "arbustos");
        var (_, _, _, leaf) = TextureLibrary.Decode(File.ReadAllBytes(TexturePacks.TimPath(repo, bushes, bushes.Textures[0])));
        Assert.Contains(0, leaf);
        Assert.Contains("blue", packs.Single(p => p.Id == "prototipo").Textures.Select(t => t.Label));
    }

    [Fact]
    public void TgaReaderReadsUncompressedAndRle()
    {
        // 2×1, 32 bits, origem em cima: azul opaco e vermelho meio transparente
        byte[] raw = [0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 1, 0, 32, 0x28, 255, 0, 0, 255, 0, 0, 255, 100];
        using SkiaSharp.SKBitmap? a = TexturePacks.ReadTga(raw);
        Assert.NotNull(a);
        Assert.Equal(new SkiaSharp.SKColor(0, 0, 255, 255), a!.GetPixel(0, 0));
        Assert.Equal(new SkiaSharp.SKColor(255, 0, 0, 100), a.GetPixel(1, 0));
        // RLE: 3 pixels verdes repetidos (cabeçalho 0x82), 24 bits
        byte[] rle = [0, 0, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3, 0, 1, 0, 24, 0x20, 0x82, 0, 255, 0];
        using SkiaSharp.SKBitmap? b = TexturePacks.ReadTga(rle);
        Assert.All(Enumerable.Range(0, 3), x => Assert.Equal(new SkiaSharp.SKColor(0, 255, 0, 255), b!.GetPixel(x, 0)));
        Assert.Null(TexturePacks.ReadTga([1, 2, 3]));
    }

    [AvaloniaFact]
    public void StudioPutsAPackTextureOnTheSelectedObject()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        SceneObject box = v.Scene.Add(Primitives.Cube(1), "Caixa");
        v.Scene.SelectOnly(box.Id);
        string repo = WorldRoomsCodegenTests.RepoRoot();
        TexturePack proto = TexturePacks.List(repo).Single(p => p.Id == "prototipo");
        PackTexture blue = proto.Textures.Single(t => t.Label == "blue");
        Assert.Equal([blue.Name], w.AddPackTextures(repo, proto, [blue.Name], apply: true));
        Assert.Equal(blue.Name, v.Scene.Find(box.Id)!.Texture!.Name);
        Assert.Contains(w.TextureLibraryItems, t => t.Name == blue.Name && t.Width == 32);
        Assert.Equal("Protótipo: blue", TexturePacks.Labels(_project)[blue.Name]);
        Assert.Contains(w.FindControl<ComboBox>("VpTexCombo")!.ItemsSource!.Cast<string>(), s => s.StartsWith("Protótipo: blue", StringComparison.Ordinal));
        Assert.Empty(w.AddPackTextures(repo, proto, [blue.Name], apply: false)); // já estava: não copia de novo
        w.Close();
    }
}
