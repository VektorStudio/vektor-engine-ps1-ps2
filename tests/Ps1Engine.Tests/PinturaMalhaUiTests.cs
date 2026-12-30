using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A pintura na malha pela interface do PS1 (item 4 das ferramentas estilo Blender): o humanoide de teste abre com a TIM
/// de teste, o clique no modelo pinta o texel debaixo do mouse, o arraste faz o traço, o conta-gotas pega a cor, o balde
/// enche a área, Ctrl+Z desfaz, e o Gravar troca a TIM da biblioteca. Imagem em VP_SHOTS.
/// </summary>
[Collection("Studio")]
public sealed class PinturaMalhaUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public PinturaMalhaUiTests()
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
            // o log do Studio pode ainda estar aberto; a pasta é temporária
        }
    }

    [AvaloniaFact]
    public void PintarNoModeloPeloInspetor()
    {
        var w = new MainWindow { Width = 1400, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Null(w.AbrirPintura()); // sem objeto
        SceneObject o = w.AddUvHumanoid()!;
        PinturaMalhaWindow p = w.AbrirPintura()!;
        p.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        p.Vista.FrameAll();
        Assert.Equal(16, p.Arte.ColorCount); // a textura de teste é de 4 bits
        Assert.Equal(PinturaMalhaWindow.Ferramenta.Pincel, p.Atual);

        // o meio da vista cai no peito do boneco
        var meio = new Point(p.Vista.Bounds.Width / 2, p.Vista.Bounds.Height / 2);
        Point Tela(Point v) => p.Vista.TranslatePoint(v, p)!.Value;
        var (x, y) = p.TexelNaTela(meio)!.Value;
        int corDe = p.Arte.Get(x, y);
        int cor = corDe == 5 ? 6 : 5;
        p.Cor = cor;
        p.Raio = 0;
        p.MouseDown(Tela(meio), MouseButton.Left);
        p.MouseUp(Tela(meio), MouseButton.Left);
        Assert.Equal(cor, p.Arte.Get(x, y));
        Assert.Contains("🖌", p.InfoText);

        // o arraste faz o traço: mais texels da cor
        int Conta() => p.Arte.Pixels.Count(px => px == cor);
        int antes = Conta();
        var de = new Point(meio.X - 6, meio.Y + 4);
        p.MouseDown(Tela(de), MouseButton.Left);
        p.MouseMove(Tela(new Point(de.X + 4, de.Y)));
        p.MouseMove(Tela(new Point(de.X + 12, de.Y)));
        p.MouseUp(Tela(new Point(de.X + 12, de.Y)), MouseButton.Left);
        Assert.True(Conta() > antes + 1, $"o traço pintou {Conta() - antes} texels");
        // Ctrl+Z desfaz o traço inteiro (um passo)
        p.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, null);
        Assert.Equal(antes, Conta());

        // o conta-gotas pega a cor do ponto
        p.Escolher(PinturaMalhaWindow.Ferramenta.ContaGotas);
        p.Cor = 1;
        p.MouseDown(Tela(meio), MouseButton.Left);
        p.MouseUp(Tela(meio), MouseButton.Left);
        Assert.Equal(cor, p.Cor);

        // o balde enche a área da mesma cor (o texel pintado sozinho: 1 texel; ao lado, a área da cor de lá)
        p.Escolher(PinturaMalhaWindow.Ferramenta.Balde);
        p.Cor = cor == 5 ? 7 : 8;
        p.MouseDown(Tela(meio), MouseButton.Left);
        p.MouseUp(Tela(meio), MouseButton.Left);
        Assert.Equal(p.Cor, p.Arte.Get(x, y));
        Assert.Contains("🪣", p.InfoText);
        p.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, null);
        Assert.Equal(cor, p.Arte.Get(x, y));

        // fora do modelo o clique não pinta (gira a vista)
        int[] copia = [.. p.Arte.Pixels];
        p.Escolher(PinturaMalhaWindow.Ferramenta.Pincel);
        p.MouseDown(Tela(new Point(4, 4)), MouseButton.Left);
        p.MouseUp(Tela(new Point(4, 4)), MouseButton.Left);
        Assert.Equal(copia, p.Arte.Pixels.Select(b => (int)b));

        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        p.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "pintura_na_malha.png"));

        // gravar: a TIM da biblioteca fica com o texel pintado
        StudioHeadlessTests.Click(p.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "BtnPinturaGravar"));
        Assert.True(p.Gravado);
        string tim = TextureLibrary.PathFor(_project, o.Texture!.Name);
        PixelArt lida = PixelArt.FromTim(File.ReadAllBytes(tim));
        Assert.Equal(cor, lida.Get(x, y));
        p.Close();
        w.Close();
    }
}
