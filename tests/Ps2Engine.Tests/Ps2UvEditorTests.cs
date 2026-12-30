using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Studio;
using Ps1Engine.Studio.Views;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O editor de UV (item 3) e a pintura na malha (item 4) no PS2, das ferramentas estilo Blender: a prévia do objeto abre
/// o editor, a ilha gira e encaixa no texel, o Aplicar grava o modelo do objeto e o PS2 leva a UV nova (S,T) no build; uma
/// malha de outro tamanho não é gravada. A pintura pinta o texel debaixo do mouse e o Gravar muda só os pixels pintados
/// do PNG (os outros ficam com a cor de 32 bits de antes), guardando a textura de antes.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2UvEditorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2uved_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2UvEditorTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    /// <summary>Um projeto com a caixa em OBJ já aberta em UV (o 🎨 Abrir em UV e pintar).</summary>
    private string ProjetoComCaixa()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoUvEd");
        string d = Path.Combine(IaOrquestrador.PastaIa(p), "caixa");
        Directory.CreateDirectory(d);
        File.WriteAllText(Path.Combine(d, "malha.obj"),
            "v -0.5 0 -0.5 1 0 0\nv 0.5 0 -0.5 1 0 0\nv 0.5 0 0.5 1 0 0\nv -0.5 0 0.5 1 0 0\nv -0.5 1 -0.5 0 0 1\nv 0.5 1 -0.5 0 0 1\nv 0.5 1 0.5 0 0 1\nv -0.5 1 0.5 0 0 1\n" +
            "f 1 2 3\nf 1 3 4\nf 5 7 6\nf 5 8 7\nf 1 5 6\nf 1 6 2\nf 2 6 7\nf 2 7 3\nf 3 7 8\nf 3 8 4\nf 4 8 5\nf 4 5 1\n");
        using (var bmp = new SKBitmap(16, 16))
        {
            bmp.Erase(new SKColor(128, 128, 128));
            using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(d, "textura.png"), png.ToArray());
        }
        new IaObjeto { Pasta = "caixa", Nome = "caixa", Malha = "malha.obj", Textura = "textura.png", Faces = 12 }.Save(d);
        Ps2Modelagem.UvEPintar(p, "caixa", 0f, 64);
        return p;
    }

    [AvaloniaFact]
    public void APreviaAbreOEditorEOAplicarGravaAUvQueOPs2Leva()
    {
        string p = ProjetoComCaixa();
        string d = Path.Combine(IaOrquestrador.PastaIa(p), "caixa");
        var prev = new Ps2PreviaWindow(p, "caixa");
        prev.Show();
        Assert.Contains(prev.GetLogicalDescendants().OfType<Button>(), b => b.Name == "BtnEditarUvPs2");
        UvEditorWindow ed = prev.EditorUv()!;
        ed.Show();
        Assert.True(ed.Vista.EixosPs2);
        Assert.Equal(12, ed.Uv.Faces.Count);
        Assert.Equal(64, ed.Uv.TexWidth);

        // a ilha da face 0 gira 90° e encaixa no texel da textura de 64
        ed.Uv.SelectIsland(0);
        Assert.True(ed.Girar(90));
        ed.Encaixar();
        Assert.Equal(0, UvEditing.ForaDoTexel(ed.Malha, ed.Uv.Selected, 64, 64));
        Vector2 nova = UvEditing.Get(ed.Malha, new UvCorner(0, 0));

        Assert.True(ed.Aplicar());
        IaObjeto o = IaObjeto.Load(d);
        Assert.Equal(Ps2Importar.ArquivoModelo, o.Malha);
        SceneMesh gravada = SceneFile.Load(Path.Combine(d, Ps2Importar.ArquivoModelo))[0].Mesh;
        Assert.Equal(nova, UvEditing.Get(gravada, new UvCorner(0, 0)));
        // o PS2 leva a UV nova no S,T do 1º canto
        Ps2Projeto.Ps2Malha m = Ps2Projeto.MalhaDoObjeto(d, o, comTextura: true)!;
        Assert.Equal(nova, m.St![0]);
        // a prévia recarregou com a malha gravada
        Assert.Equal(nova, UvEditing.Get(prev.Previa!.Malha!, new UvCorner(0, 0)));
        ed.Close();
        prev.Close();
    }

    [Fact]
    public void UmaMalhaDeOutroTamanhoNaoEGravada()
    {
        string p = ProjetoComCaixa();
        string d = Path.Combine(IaOrquestrador.PastaIa(p), "caixa");
        SceneMesh antes = SceneFile.Load(Path.Combine(d, Ps2Importar.ArquivoModelo))[0].Mesh;
        SceneMesh menor = antes.Clone();
        menor.Triangles.RemoveAt(0);
        Assert.Throws<InvalidDataException>(() => Ps2Modelagem.GravarUv(p, "caixa", menor));
        // a de antes continua lá
        Assert.Equal(antes.Triangles.Count, SceneFile.Load(Path.Combine(d, Ps2Importar.ArquivoModelo))[0].Mesh.Triangles.Count);
    }

    [AvaloniaFact]
    public void APinturaNaMalhaGravaSoOsPixelsPintados()
    {
        string p = ProjetoComCaixa();
        string d = Path.Combine(IaOrquestrador.PastaIa(p), "caixa");
        var prev = new Ps2PreviaWindow(p, "caixa");
        prev.Show();
        Assert.Contains(prev.GetLogicalDescendants().OfType<Button>(), b => b.Name == "BtnPintarMalhaPs2");
        int[] antes = prev.Previa!.Textura!.Argb();
        int lado = prev.Previa.Textura.Lado;
        PinturaMalhaWindow pin = prev.Pintura()!;
        pin.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        pin.Vista.FrameAll();
        Assert.True(pin.Vista.EixosPs2);
        var meio = new Point(pin.Vista.Bounds.Width / 2, pin.Vista.Bounds.Height / 2);
        var (x, y) = pin.TexelNaTela(meio)!.Value;
        // uma cor da paleta bem diferente da de lá
        int cor = Enumerable.Range(1, pin.Arte.ColorCount - 1).OrderByDescending(i => Dist(TextureLibrary.Argb(pin.Arte.Palette[i]), antes[y * lado + x])).First();
        pin.Cor = cor;
        pin.Raio = 0;
        Point tela = pin.Vista.TranslatePoint(meio, pin)!.Value;
        pin.MouseDown(tela, MouseButton.Left);
        pin.MouseUp(tela, MouseButton.Left);
        Assert.Equal(cor, pin.Arte.Get(x, y));
        Assert.True(pin.Gravar());
        Assert.True(File.Exists(Path.Combine(d, Ps2Modelagem.TexturaAntesDaPintura)));
        using SKBitmap png = SKBitmap.Decode(File.ReadAllBytes(Path.Combine(d, IaObjeto.Load(d).Textura)));
        Assert.Equal((lado, lado), (png.Width, png.Height));
        int mudados = 0;
        for (int i = 0; i < lado * lado; i++)
        {
            SKColor c = png.GetPixel(i % lado, i / lado);
            int a = antes[i];
            if ((c.Red, c.Green, c.Blue) != ((byte)(a >> 16), (byte)(a >> 8), (byte)a)) mudados++;
        }
        Assert.Equal(1, mudados); // só o texel pintado; os outros com a cor de antes, sem a redução da paleta
        int pintado = TextureLibrary.Argb(pin.Arte.Palette[cor]);
        SKColor cp = png.GetPixel(x, y);
        Assert.Equal(((byte)(pintado >> 16), (byte)(pintado >> 8), (byte)pintado), (cp.Red, cp.Green, cp.Blue));
        pin.Close();
        prev.Close();
    }

    private static int Dist(int a, int b) =>
        Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255)) + Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) + Math.Abs((a & 255) - (b & 255));
}
