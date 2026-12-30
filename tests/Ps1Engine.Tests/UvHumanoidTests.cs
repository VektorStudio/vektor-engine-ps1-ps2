using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Assets.Model;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Humanoide de teste de UV: a textura xadrez numerada (256×256, 16 cores), a malha em pose T com ilhas de UV, a tabela
/// de coordenadas, as regras de textura, a UV própria gravada na cena, mantida na edição da malha, levada ao console
/// (TexturePlan, a conta da exportação) e mostrada no Studio.
/// </summary>
[Collection("Studio")]
public sealed class UvHumanoidTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public UvHumanoidTests()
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
    public void CheckerIsA4BitNumberedGrid()
    {
        var px = UvChecker.Generate();
        Assert.Equal(256 * 256, px.Length);
        Assert.True(px.Select(c => (c.R, c.G, c.B)).Distinct().Count() <= 16);
        Assert.Equal("A1", UvChecker.SectorAt(0, 0));
        Assert.Equal("H8", UvChecker.SectorAt(255, 255));
        Assert.Equal("C2", UvChecker.SectorAt(70, 40));
        Assert.Equal(0, UvChecker.IndexAt(32, 50));                  // borda do setor
        Assert.Equal(1, UvChecker.IndexAt(9, 6));                     // "A" de A1: linha de cima, texel do meio
        Assert.NotEqual(UvChecker.IndexAt(60, 56), UvChecker.IndexAt(92, 56)); // vizinhos com cor diferente

        string path = UvChecker.Ensure(_project);
        var (w, h, bpp, argb) = TextureLibrary.Decode(File.ReadAllBytes(path));
        Assert.Equal((256, 256, 4), (w, h, bpp));
        Assert.True(argb.Distinct().Count() <= 16);
        Assert.Equal(unchecked((int)0xFFFFFFFF), argb[6 * 256 + 9] | unchecked((int)0xFF070707)); // o branco do rótulo
        Assert.Equal(path, UvChecker.Ensure(_project));               // não regrava
    }

    [Fact]
    public void HumanoidHasIslandsInsideThePageAndFacesOutward()
    {
        SceneMesh m = UvHumanoid.Create();
        Assert.InRange(m.Triangles.Count, 400, 500);
        Assert.All(m.Triangles, t => Assert.NotNull(t.Uv));
        var bad = m.Triangles.Where(t => new[] { t.Uv!.Value.A, t.Uv.Value.B, t.Uv.Value.C }.Any(p => p.X < 0 || p.Y < 0 || p.X > 1 || p.Y > 1)).Select(t => t.Uv.ToString()).ToList();
        Assert.Empty(bad);
        Assert.Empty(TextureRules.CheckUv(m, 256, 256).Where(r => r.Level != TextureRuleLevel.Ok).Select(r => r.Message));

        // as faces da tabela não se sobrepõem e cabem na página
        var rects = UvHumanoid.Layout;
        Assert.Equal(16 * 6, rects.Count);
        for (int i = 0; i < rects.Count; i++)
        {
            UvFaceRect a = rects[i];
            Assert.True(a.X >= 0 && a.Y >= 0 && a.X + a.W <= 256 && a.Y + a.H <= 256, a.ToString());
            Assert.True(a.W >= 2 && a.H >= 2, a.ToString());
            for (int j = i + 1; j < rects.Count; j++)
            {
                UvFaceRect b = rects[j];
                bool overlap = a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;
                Assert.False(overlap, $"{a} x {b}");
            }
        }
        UvFaceRect head = rects.First(r => r.Part == "Cabeça" && r.Face == "frente");
        Assert.StartsWith("A1", head.Sectors, StringComparison.Ordinal);
        Assert.Equal((byte)head.X, head.Bytes.U0);
        Assert.Contains("| Cabeça | frente |", UvHumanoid.ToMarkdown(), StringComparison.Ordinal);
        // a tabela do docs/UV_E_TEXTURAS.md é a do código (UV_TABLE_OUT grava a tabela nova para colar no documento)
        if (Environment.GetEnvironmentVariable("UV_TABLE_OUT") is { Length: > 0 } outPath) File.WriteAllText(outPath, UvHumanoid.ToMarkdown());
        string doc = File.ReadAllText(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "docs", "UV_E_TEXTURAS.md")).Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Contains(UvHumanoid.ToMarkdown().Replace("\r\n", "\n", StringComparison.Ordinal), doc, StringComparison.Ordinal);

        // fechada e para fora: o volume pelo teorema da divergência (normal do PS1 = (b−a)×(c−a)) é positivo
        float vol = m.Triangles.Sum(t => Vector3.Dot(m.Positions[t.I0], Vector3.Cross(m.Positions[t.I1], m.Positions[t.I2]))) / 6f;
        Assert.InRange(vol, 0.04f, 0.12f);
        // em pé no chão (Y = 0), 1,8 m, braços abertos
        Assert.Equal(0f, m.Positions.Max(p => p.Y), 3);
        Assert.Equal(-1.8f, m.Positions.Min(p => p.Y), 1);
        Assert.InRange(m.Positions.Max(p => p.X), 0.8f, 0.9f);
    }

    [Fact]
    public void TextureRulesFollowThePs1()
    {
        Assert.Contains(TextureRules.CheckTexture(64, 64, 4), r => r.Level == TextureRuleLevel.Ok && r.Rule == "Formato");
        Assert.Contains(TextureRules.CheckTexture(64, 64, 16), r => r.Level == TextureRuleLevel.Erro);
        Assert.DoesNotContain(TextureRules.CheckTexture(320, 240, 16, screenImage: true), r => r.Level == TextureRuleLevel.Erro);
        Assert.Contains(TextureRules.CheckTexture(512, 256, 8), r => r.Level == TextureRuleLevel.Erro && r.Rule == "Tamanho");
        Assert.Contains(TextureRules.CheckTexture(256, 256, 4), r => r.Level == TextureRuleLevel.Aviso && r.Rule == "Tamanho");
        Assert.Contains(TextureRules.CheckTexture(96, 64, 4), r => r.Level == TextureRuleLevel.Aviso && r.Message.Contains("potência de 2", StringComparison.Ordinal));
        Assert.Contains(TextureRules.CheckTexture(64, 64, 4, sourceColors: 300), r => r.Rule == "Qualidade");
        Assert.Equal(64 * 64 / 2 + 32, TextureRules.VramBytes(64, 64, 4));

        SceneMesh m = Primitives.Cube(1);
        m.Triangles[0] = m.Triangles[0] with { Uv = new TriangleUv(new(0, 0), new(0.5f, 0), new(0.5f, 0.5f)) };
        m.Triangles[1] = m.Triangles[1] with { Uv = new TriangleUv(new(0.2f, 0.2f), new(1.2f, 0.2f), new(0.2f, 0.4f)) };
        List<TextureRuleResult> uv = TextureRules.CheckUv(m, 64, 64);
        Assert.Contains(uv, r => r.Level == TextureRuleLevel.Aviso && r.Message.Contains("borda", StringComparison.Ordinal));
        Assert.Contains(uv, r => r.Level == TextureRuleLevel.Erro && r.Message.Contains("fora da página", StringComparison.Ordinal));
        Assert.Contains(uv, r => r.Message.Contains("sem UV própria", StringComparison.Ordinal));
        Assert.Equal(255, TriangleUv.ToByte(1f, 256));
        Assert.Equal(63, TriangleUv.ToByte(0.999f, 64));
    }

    [Fact]
    public void UvSurvivesSaveEditsAndGoesToTheConsole()
    {
        var doc = new SceneDocument();
        SceneObject o = doc.Add(UvHumanoid.Create(), "Boneco");
        string path = Path.Combine(Path.GetTempPath(), $"uv_{Guid.NewGuid():N}.ps1scene.json");
        try
        {
            SceneFile.Save(doc, path);
            SceneMesh back = SceneFile.Load(path).Single().Mesh;
            Assert.Equal(o.Mesh.Triangles, back.Triangles);
        }
        finally
        {
            File.Delete(path);
        }

        // virar troca a UV junto; subdividir divide a UV pelo meio das arestas
        SceneMesh m = o.Mesh.Clone();
        var st = new MeshEditState { ObjectId = o.Id };
        st.SetMode(MeshSelectMode.Face, m);
        st.Faces.Add(0);
        TriangleUv uv0 = m.Triangles[0].Uv!.Value;
        MeshOps.Flip(m, st);
        Assert.Equal(new TriangleUv(uv0.A, uv0.C, uv0.B), m.Triangles[0].Uv);
        MeshOps.Flip(m, st);
        int before = m.Triangles.Count;
        MeshOps.Subdivide(m, st);
        Assert.True(m.Triangles.Count > before);
        Assert.All(m.Triangles, t => Assert.NotNull(t.Uv));
        // cada pedaço tem a UV que a posição dele tinha no triângulo original (interpolação linear)
        Vector3 pa = o.Mesh.Positions[o.Mesh.Triangles[0].I0], pb = o.Mesh.Positions[o.Mesh.Triangles[0].I1];
        int mid = m.Positions.FindIndex(p => Vector3.Distance(p, (pa + pb) * 0.5f) < 1e-6f);
        Assert.True(mid >= 0);
        MeshTriangle piece = m.Triangles.First(t => t.I0 == mid || t.I1 == mid || t.I2 == mid);
        Vector2 uvMid = piece.I0 == mid ? piece.Uv!.Value.A : piece.I1 == mid ? piece.Uv!.Value.B : piece.Uv!.Value.C;
        Assert.True(Vector2.Distance((uv0.A + uv0.B) * 0.5f, uvMid) < 1e-5f);

        // exportação: cada triângulo inteiro, com a UV no texel (o centro do texel X vira o byte X)
        var pieces = TexturePlan.MapMesh(o.Mesh, null, 1f, 256, 256);
        Assert.Equal(o.Mesh.Triangles.Count, pieces.Count);
        UvFaceRect head = UvHumanoid.Layout[0];
        Assert.Contains(pieces, p => MathF.Abs(p.Piece.Uv0.X - head.X) < 1e-3f && MathF.Abs(p.Piece.Uv0.Y - head.Y) < 1e-3f);
        Assert.All(pieces, p => Assert.InRange(p.Piece.Uv0.X, 0f, 255f));

        UvChecker.Ensure(_project);
        TexturePlan plan = TexturePlan.Build(_project);
        o.Mesh.Texture = new ObjectTexture(UvChecker.TextureName);
        var problems = new List<string>();
        MeshData data = plan.ToMeshData([o.Mesh], null, problems, new HashSet<string>());
        Assert.Empty(problems);
        Assert.Equal(o.Mesh.Triangles.Count, data.Triangles.Count);
        PlannedTexture tex = plan.Find(UvChecker.TextureName)!;
        Assert.Contains(data.FaceTextures, f => f is { } ft && ft.U0 == head.X + tex.UOffset && ft.V0 == head.Y + tex.VOffset);
    }

    /// <summary>
    /// Desenha um quadro e devolve o objeto de cada pixel. Na rodada inteira dos testes o quadro pedido às vezes não chegava
    /// ao viewport (os ids ficavam nulos, 08/11/2026): pede de novo, no máximo 3 vezes, e falha dizendo o tamanho e a
    /// visibilidade dele se nunca desenhar. O conteúdo (as cores) continua conferido por quem chama.
    /// </summary>
    private static int[] QuadroDesenhado(MainWindow w, Viewport3DControl v)
    {
        for (int k = 0; k < 3; k++)
        {
            v.InvalidateVisual();
            w.CaptureRenderedFrame();
            if (v.RasterIds.Ids is { } ids) return ids;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }
        Assert.Fail($"o viewport não desenhou em 3 quadros: Bounds {v.Bounds}, visível {v.IsEffectivelyVisible}, rastreando {v.TrackRasterIds}");
        return [];
    }

    [AvaloniaFact]
    public void StudioAddsTheHumanoidAndShowsFaceUv()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        SceneObject o = w.AddUvHumanoid()!;
        Assert.Contains(w.TextureLibraryItems, t => t.Name == UvChecker.TextureName && t.Width == 256 && t.Bpp == 4);
        Assert.Equal(UvChecker.TextureName, o.Texture!.Name);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(w.UvInfoText.Contains("faces com UV", StringComparison.Ordinal), w.UvInfoText);
        Assert.Contains("✔ UV", w.UvRulesText, StringComparison.Ordinal);

        // a textura aparece com as ilhas: muitas cores no boneco, na edição e na Prévia PS1
        v.TrackRasterIds = true;
        v.Scene.HideSelected(unselected: true);
        v.Scene.SelectOnly(null);
        v.SetView(ViewPreset.Front);
        v.FrameAll();
        foreach (bool ps1 in new[] { false, true })
        {
            v.Ps1Preview = ps1;
            int[] ids = QuadroDesenhado(w, v);
            int id = v.Items.ToList().FindIndex(i => i.Id == o.Id) + 1;
            var (rw, rh, _) = v.RasterIds;
            var colors = new HashSet<int>();
            for (int i = 0; i < rw * rh; i++) if (ids[i] == id) colors.Add(v.RasterPixels[i]);
            Assert.True(colors.Count > 8, $"Prévia PS1 {ps1}: {colors.Count} cores");
        }
        v.Ps1Preview = false;

        // escolher uma face no Modo Edição mostra as coordenadas e o setor
        v.Scene.SelectOnly(o.Id);
        Assert.True(v.Scene.EnterEditMode());
        v.Scene.Edit!.SetMode(MeshSelectMode.Face, o.Mesh);
        v.Scene.Edit.Faces.Add(0);
        w.RefreshUvPanel();
        Assert.StartsWith("Face 0:", w.UvInfoText, StringComparison.Ordinal);
        Assert.Contains(" A1", w.UvInfoText, StringComparison.Ordinal);
        int[] view = MainWindow.ComposeUvView(w.TextureLibraryItems.First(t => t.Name == UvChecker.TextureName), o.Mesh, v.Scene.Edit.Faces, 180);
        Assert.Contains(unchecked((int)0xFFF9E2AF), view);

        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        v.InvalidateVisual();
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "humanoide_uv.png"));
        w.Close();
    }
}
