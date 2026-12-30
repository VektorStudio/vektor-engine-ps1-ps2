using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Inspetor de Modelos: o material de prévia (PBR só do Studio: salvo na cena, com desfazer, nunca no C do jogo), os
/// canais do Viewport (Cor Base, Metalidade, Rugosidade, Especular F0, Matcap, Normais), o Final Render (= Prévia PS1),
/// a cor do aramado e o lado único.
/// </summary>
[Collection("Studio")]
public sealed class InspectorTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public InspectorTests()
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
    public void PreviewMaterialSavesUndoesAndClamps()
    {
        var doc = new SceneDocument();
        SceneObject o = doc.Add(Primitives.Cube(1), "Caixa");
        Assert.Null(o.Material);
        Assert.True(doc.SetMaterial([o.Id], new PreviewMaterial(1f, 0.2f, 0.9f)));
        Assert.False(doc.SetMaterial([o.Id], new PreviewMaterial(1f, 0.2f, 0.9f))); // nada mudou
        Assert.Equal(new PreviewMaterial(1f, 0.2f, 0.9f), o.Material);
        Assert.True(doc.SetMaterial([o.Id], new PreviewMaterial(3f, -1f, 0.5f)));
        Assert.Equal(new PreviewMaterial(1f, 0f, 0.5f), o.Material);             // preso em 0..1

        string path = Path.Combine(Path.GetTempPath(), $"insp_{Guid.NewGuid():N}.ps1scene.json");
        try
        {
            SceneFile.Save(doc, path);
            Assert.Equal(new PreviewMaterial(1f, 0f, 0.5f), SceneFile.Load(path).Single().Material);
        }
        finally
        {
            File.Delete(path);
        }

        doc.Undo();
        o = doc.Find(o.Id)!;                                                     // o desfazer troca pelos clones
        Assert.Equal(new PreviewMaterial(1f, 0.2f, 0.9f), o.Material);
        Assert.True(doc.SetMaterial([o.Id], PreviewMaterial.Default));
        Assert.Null(doc.Find(o.Id)!.Material);                                                 // o padrão não é gravado
    }

    [Fact]
    public void DitheringFollowsThePs1Table()
    {
        // um quadrado de 8x8 de cor 130 (0x82): sem pontilhado, 128 em todo lugar; com, a tabela do PS1 (−4..+3) leva
        // cada pixel a 126..133 antes de cortar para 5 bits: 120 onde a tabela é negativa, 128 onde é ≥ −2
        static int[] Draw(bool gouraud, bool dither)
        {
            var r = new SoftRaster();
            r.Resize(8, 8);
            r.Clear();
            int col = unchecked((int)0xFF828282);
            RasterTri Tri(float x0, float y0, float x1, float y1, float x2, float y2) => new()
            {
                X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Color = col, Gouraud = gouraud,
                GX = 0, GY = 0, R0 = 130, G0 = 130, B0 = 130,
            };
            r.Fill([Tri(0, 0, 8, 0, 8, 8), Tri(0, 0, 8, 8, 0, 8)], depthTest: false);
            r.QuantizeTo15Bit(dither);
            return r.Pixels;
        }
        Assert.All(Draw(gouraud: true, dither: false), c => Assert.Equal(128, c & 255));
        Assert.All(Draw(gouraud: false, dither: true), c => Assert.Equal(128, c & 255)); // liso: o PS1 não pontilha
        int[] d = Draw(gouraud: true, dither: true);
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                int want = (130 + SoftRaster.DitherTable[y & 3, x & 3]) & 0xF8;
                Assert.Equal(want, d[y * 8 + x] & 255);
            }
        }
        Assert.Equal(-4, SoftRaster.DitherTable[0, 0]);
        Assert.Equal(-2, SoftRaster.DitherTable[3, 3]);
    }

    /// <summary>As cores dos pixels de um objeto (pelo número dele no desenho).</summary>
    private static List<int> PixelsOf(MainWindow w, Viewport3DControl v, Guid id)
    {
        v.InvalidateVisual();
        w.CaptureRenderedFrame();
        int n = v.Items.ToList().FindIndex(i => i.Id == id) + 1;
        var (rw, rh, ids) = v.RasterIds;
        int[] px = v.RasterPixels;
        var list = new List<int>();
        for (int i = 0; i < rw * rh; i++) if (ids![i] == n) list.Add(px[i]);
        return list;
    }

    private static int Gray(int c) => (c >> 16) & 255;

    [AvaloniaFact]
    public void ChannelsWireColorAndSingleSided()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        v.TrackRasterIds = true;
        Assert.NotNull(w.FindControl<Border>("VpInspector")!.Child);

        // uma esfera sozinha na vista
        SceneObject ball = v.Scene.Add(Primitives.Sphere(1, 16, 12), "Bola", Vector3.Zero);
        v.Scene.SelectOnly(ball.Id);
        v.Scene.HideSelected(unselected: true);
        v.Scene.SelectOnly(null);                                                // sem o contorno de escolhido
        v.SetView(ViewPreset.Front);
        v.FrameAll();
        Assert.NotEmpty(PixelsOf(w, v, ball.Id));

        // Padrão (luz de edição) tem vários tons; Cor Base é a cor pura, sem luz
        Assert.True(PixelsOf(w, v, ball.Id).Distinct().Count() > 5);
        w.SetInspectorChannel(ViewportChannel.CorBase);
        Assert.Equal(ViewportChannel.CorBase, v.Channel);
        Assert.All(PixelsOf(w, v, ball.Id), c => Assert.Equal(200, Gray(c)));

        // canais PBR: o valor do material em cinza
        v.Scene.SetMaterial([ball.Id], new PreviewMaterial(0.5f, 0.2f, 0.04f));
        w.SetInspectorChannel(ViewportChannel.Metalidade);
        Assert.All(PixelsOf(w, v, ball.Id), c => Assert.InRange(Gray(c), 126, 130));
        w.SetInspectorChannel(ViewportChannel.Rugosidade);
        Assert.All(PixelsOf(w, v, ball.Id), c => Assert.InRange(Gray(c), 49, 53));
        w.SetInspectorChannel(ViewportChannel.EspecularF0);
        Assert.All(PixelsOf(w, v, ball.Id), c => Assert.InRange(Gray(c), 8, 12));

        // Normais: na vista de frente, o meio da bola olha para −Z (para a câmera) e o alto para cima (verde forte)
        w.SetInspectorChannel(ViewportChannel.Normais);
        List<int> normals = PixelsOf(w, v, ball.Id);
        Assert.True(normals.Distinct().Count() > 50, $"{normals.Distinct().Count()} cores");
        Assert.Contains(normals, c => ((c >> 8) & 255) > 230);
        Assert.Equal(new Avalonia.Media.Color(255, 128, 255, 128), Viewport3DControl.NormalColor(new Vector3(0, -1, 0)));

        // Matcap: degradê suave e mais claro em cima à esquerda que embaixo à direita
        w.SetInspectorChannel(ViewportChannel.Matcap);
        Assert.True(PixelsOf(w, v, ball.Id).Distinct().Count() > 50);
        Avalonia.Media.Color lit = Viewport3DControl.MatcapColor(Vector3.Normalize(new Vector3(-0.4f, 0.6f, 0.7f)), 200, 200, 200);
        Avalonia.Media.Color dark = Viewport3DControl.MatcapColor(Vector3.Normalize(new Vector3(0.4f, -0.6f, 0.7f)), 200, 200, 200);
        Assert.True(lit.R > dark.R + 60, $"{lit.R} x {dark.R}");
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "inspetor_matcap.png"));

        // clicar de novo no canal volta ao padrão; Final Render liga e desliga a Prévia PS1
        w.SetInspectorChannel(ViewportChannel.Matcap);
        Assert.Equal(ViewportChannel.Padrao, v.Channel);
        w.SetInspectorChannel(ViewportChannel.FinalRender);
        Assert.True(v.Ps1Preview);
        w.SetInspectorChannel(ViewportChannel.CorBase);                         // um canal sai da Prévia PS1
        Assert.False(v.Ps1Preview);
        w.SetInspectorChannel(ViewportChannel.CorBase);

        // cor do aramado (objeto não escolhido, só arame)
        v.Scene.SelectOnly(null);
        v.Shading = ViewportShading.Wireframe;
        v.WireColor = 0xFFF38BA8;
        v.InvalidateVisual();
        w.CaptureRenderedFrame();
        Assert.Contains(unchecked((int)0xFFF38BA8), v.RasterPixels);
        v.WireColor = 0;
        v.Shading = ViewportShading.Solid;

        // lado único: um plano virado para cima e um virado para baixo, vistos de cima
        var down = new SceneMesh { Name = "Avesso" };
        down.Positions.AddRange([new(-1, 0, -1), new(1, 0, -1), new(1, 0, 1), new(-1, 0, 1)]);
        down.Triangles.Add(new MeshTriangle(0, 2, 1, 200, 200, 200));
        down.Triangles.Add(new MeshTriangle(0, 3, 2, 200, 200, 200));
        ball.Hidden = true;
        SceneObject up = v.Scene.Add(Primitives.Plane(2), "Cima", new Vector3(-1.5f, 0, 0));
        SceneObject back = v.Scene.Add(down, "Baixo", new Vector3(1.5f, 0, 0));
        v.Scene.SelectOnly(null);
        v.SetView(ViewPreset.Top);
        v.FrameAll();
        Assert.NotEmpty(PixelsOf(w, v, up.Id));
        Assert.NotEmpty(PixelsOf(w, v, back.Id));                               // na edição, os dois lados aparecem
        v.SingleSided = true;
        Assert.NotEmpty(PixelsOf(w, v, up.Id));
        Assert.Empty(PixelsOf(w, v, back.Id));                                  // lado único: o avesso some
        v.SingleSided = false;
        v.InvalidateVisual();
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "inspetor_modelos.png"));
        w.Close();
    }
}
