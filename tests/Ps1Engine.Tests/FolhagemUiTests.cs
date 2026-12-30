using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Sprites;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using SkiaSharp;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A folhagem pela interface do PS1 (item 8 das ferramentas estilo Blender): a janela mostra a conta dos triângulos, o
/// Pôr na cena põe a malha como cenário atravessável com a textura e os sprites virados na sala aberta (gravados no
/// rooms.json), o desfazer tira a malha, e o limite de 32 sprites por sala é respeitado. Imagem em VP_SHOTS.
/// </summary>
[Collection("Studio")]
public sealed class FolhagemUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public FolhagemUiTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
        // um atlas de sprite (uma folha verde de 16×16) para os sprites virados
        string atlas = Path.Combine(_project, "assets", "sprites", "mato");
        Directory.CreateDirectory(atlas);
        using var bmp = new SKBitmap(16, 16);
        bmp.Erase(new SKColor(40, 120, 30));
        using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(atlas, "q0.png"), png.ToArray());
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
            // o log do Studio pode ainda estar aberto; a pasta é temporária
        }
    }

    [AvaloniaFact]
    public void AFolhagemVaiParaOCenarioEOsViradosParaASala()
    {
        var w = new MainWindow { Width = 1400, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.SwitchViewportRoom(1);
        RoomGraphNode sala = w.WorldRooms.Single(n => n.Id == 1);
        int spritesAntes = sala.Sprites.Count;
        int objetosAntes = w.Scene.Objects.Count;

        FolhagemWindow f = w.AbrirFolhagem();
        f.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var o = new FolhagemOpcoes(Largura: 3, Profundidade: 2, Tufos: 25, Altura: 0.7f, LarguraCartao: 0.5f, Planos: 2, DoisLados: true, Semente: 9);
        f.Opcoes = o;
        Assert.Equal(o, f.Opcoes);
        Assert.Contains($"{Folhagem.Triangulos(o)} triângulos", f.InfoText);
        Assert.Equal(Folhagem.Triangulos(o), f.Malha.Triangles.Count);
        Assert.NotNull(f.Textura); // a primeira textura da biblioteca
        f.Atlas = "mato";
        f.Virados = 3;
        f.Vista.FrameAll();
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        f.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "folhagem_ps1.png"));

        StudioHeadlessTests.Click(f.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "BtnFolhagemAplicar"));
        Assert.Equal(1, f.Aplicados);
        Assert.Equal(objetosAntes + 1, w.Scene.Objects.Count);
        SceneObject folha = w.Scene.Objects[^1];
        Assert.Equal(ObjectKind.Scenery, folha.Kind);
        Assert.Equal(CollisionMode.Atravessavel, folha.Collision);
        Assert.Equal(f.Textura!.Name, folha.Texture!.Name);
        Assert.Equal(Folhagem.Triangulos(o), folha.Mesh.Triangles.Count);
        Assert.Equal(0f, folha.Position.Y);

        // os 3 sprites virados na sala, no pé dos tufos escolhidos, e gravados no rooms.json
        Assert.Equal(spritesAntes + 3, sala.Sprites.Count);
        List<TufoFolhagem> v = Folhagem.Virados(o, 3);
        for (int i = 0; i < 3; i++)
        {
            WorldSpriteDef s = sala.Sprites[spritesAntes + i];
            Assert.Equal("mato", s.Atlas);
            Assert.Equal(folha.Position.X + v[i].Pe.X, s.Pos[0], 4);
            Assert.Equal(folha.Position.Z + v[i].Pe.Z, s.Pos[2], 4);
            Assert.Equal(v[i].Altura, s.Altura, 4);
        }
        WorldRoomDef gravada = WorldFile.Load(WorldFile.PathIn(_project)).Rooms.Single(r => r.Id == 1);
        Assert.Equal(3, gravada.Sprites.Count(s => s.Atlas == "mato"));

        // o limite de 32 sprites por sala (40 tufos, 32 virados: só cabem 32 menos os que a sala já tem)
        f.Opcoes = o with { Tufos = 40 };
        f.Virados = Ps1Sprites.MaxPorSala;
        Assert.False(f.Aplicar());
        Assert.Contains("cabem só mais", f.InfoText);
        Assert.Equal(objetosAntes + 1, w.Scene.Objects.Count);

        // sem sprites e sem textura vai (um passo de desfazer só); o desfazer tira a malha
        f.Virados = 0;
        f.Textura = null;
        Assert.True(f.Aplicar());
        Assert.Equal(objetosAntes + 2, w.Scene.Objects.Count);
        w.Scene.Undo();
        Assert.Equal(objetosAntes + 1, w.Scene.Objects.Count);
        f.Close();
        w.Close();
    }
}
