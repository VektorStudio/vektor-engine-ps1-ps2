using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio;
using Xunit;
using Xunit.Abstractions;

namespace Ps1Engine.Tests;

/// <summary>
/// Conferência independente do desenho do Viewport (sala 1 com inimigos): em várias posições da câmera — de fora, de
/// dentro, colada nas paredes, com zoom muito perto e girando — o objeto que ficou em cada pixel tem de ser o mesmo
/// que um raio exato lançado da câmera por aquele pixel encontra primeiro. Pixels de borda (onde os vizinhos
/// discordam) ficam de fora. Pega "panos" pintados no lugar errado, buracos e ordem errada.
/// </summary>
[Collection("Studio")]
public sealed class ViewportRayCheckTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;
    private readonly ITestOutputHelper _out;

    public ViewportRayCheckTests(ITestOutputHelper output)
    {
        _out = output;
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

    private sealed record WorldTri(Vector3 A, Vector3 B, Vector3 C, int Id);

    /// <summary>Objeto atingido primeiro pelo raio (id = índice + 1; 0 = nada), só na frente do plano próximo.</summary>
    private static int Hit(List<WorldTri> tris, Vector3 o, Vector3 d, Vector3 fwd, float near, bool cullBack = false)
    {
        float best = float.MaxValue;
        int id = 0;
        float dirDepth = Vector3.Dot(d, fwd);
        foreach (WorldTri t in tris)
        {
            Vector3 e1 = t.B - t.A, e2 = t.C - t.A, p = Vector3.Cross(d, e2);
            if (cullBack && Vector3.Dot(Vector3.Cross(e1, e2), o - t.A) <= 0) continue; // de costas para o olho (NCLIP)
            float det = Vector3.Dot(e1, p);
            if (MathF.Abs(det) < 1e-12f) continue;
            float inv = 1 / det;
            Vector3 s = o - t.A;
            float u = Vector3.Dot(s, p) * inv;
            if (u < 0 || u > 1) continue;
            Vector3 q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(d, q) * inv;
            if (v < 0 || u + v > 1) continue;
            float dist = Vector3.Dot(e2, q) * inv;
            if (dist * dirDepth < near || dist >= best) continue;
            best = dist;
            id = t.Id;
        }
        return id;
    }

    private static float DistTo(WorldTri t, Vector3 o, Vector3 d)
    {
        Vector3 e1 = t.B - t.A, e2 = t.C - t.A, p = Vector3.Cross(d, e2);
        float inv = 1 / Vector3.Dot(e1, p);
        Vector3 q = Vector3.Cross(o - t.A, e1);
        return Vector3.Dot(e2, q) * inv;
    }

    [AvaloniaFact]
    public void EveryPixelShowsTheObjectARayHitsFirst()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        var combo = w.FindControl<ComboBox>("VpRoomCombo")!;
        var rooms = (combo.ItemsSource as IEnumerable<string>)!.ToList();
        combo.SelectedIndex = rooms.IndexOf("Sala 1: Hall Principal");
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        v.Ps1Preview = false;
        v.TrackRasterIds = true;

        var items = v.Items;
        var tris = new List<WorldTri>();
        for (int i = 0; i < items.Count; i++)
        {
            ViewportItem it = items[i];
            var pts = it.Mesh.Positions.Select(p => Vector3.Transform(p, it.World)).ToArray();
            foreach (MeshTriangle t in it.Mesh.Triangles) tris.Add(new WorldTri(pts[t.I0], pts[t.I1], pts[t.I2], i + 1));
        }

        // (alvo, distância, giro, inclinação): de fora, de dentro, colado na parede, zoom extremo
        var poses = new List<(Vector3, float, float, float)>
        {
            (new Vector3(0, -1, 6), 12f, 30f, 25f),
            (new Vector3(0, -1, 6), 3f, 200f, 10f),
            (new Vector3(3.8f, -1, 6), 0.3f, 90f, 5f),   // colado na parede direita, olhando para ela
            (new Vector3(-3.8f, -1, 6), 0.05f, 250f, 0f), // olho quase dentro da parede esquerda
            (new Vector3(0, -0.05f, 6), 0.2f, 0f, 60f),   // rente ao chão, olhando para baixo
            (new Vector3(0, -1, 12.8f), 0.1f, 180f, 15f), // parede do fundo, zoom extremo
        };
        for (int a = 0; a < 360; a += 60) poses.Add((new Vector3(1, -1.2f, 4), 0.6f, a, 8f)); // girando dentro da sala
        string Name(int id) => id == 0 ? "nada" : v.Scene.Find(items[id - 1].Id)?.Name ?? "?";
        int checkedPx = 0, bad = 0, ties = 0;
        var problems = new List<string>();
        foreach (var (target, dist, yaw, pitch) in poses)
        {
            v.Camera.Target = target;
            v.Camera.Distance = dist;
            v.Camera.Yaw = yaw;
            v.Camera.Pitch = pitch;
            v.InvalidateVisual();
            w.CaptureRenderedFrame();
            var (rw, rh, ids) = v.RasterIds;
            Assert.NotNull(ids);
            float vw = (float)v.Bounds.Width, vh = (float)v.Bounds.Height, s = rh / vh;
            var (fwd, _, _) = v.Camera.Basis();
            float near = v.Camera.NearPlane;
            int poseBad = 0;
            for (int py = 4; py < rh - 4; py += 9)
            {
                for (int px = 4; px < rw - 4; px += 9)
                {
                    int Ray(float dx, float dy)
                    {
                        var (o, d) = v.Camera.Ray((px + 0.5f + dx) / s, (py + 0.5f + dy) / s, vw, vh);
                        return Hit(tris, o, d, fwd, near);
                    }
                    int expect = Ray(0, 0);
                    // borda: os vizinhos discordam -> não conta
                    if (Ray(-1.5f, 0) != expect || Ray(1.5f, 0) != expect || Ray(0, -1.5f) != expect || Ray(0, 1.5f) != expect) continue;
                    checkedPx++;
                    int got = ids![py * rw + px];
                    if (got != expect && got != 0 && expect != 0)
                    {
                        // empate: duas superfícies na mesma distância (peças encostadas); qualquer uma está certa
                        var (o0, d0) = v.Camera.Ray((px + 0.5f) / s, (py + 0.5f) / s, vw, vh);
                        float dg = tris.Where(t => t.Id == got && Hit([t], o0, d0, fwd, near) != 0).Select(t => DistTo(t, o0, d0)).DefaultIfEmpty(float.NaN).Min();
                        float de = tris.Where(t => t.Id == expect && Hit([t], o0, d0, fwd, near) != 0).Select(t => DistTo(t, o0, d0)).DefaultIfEmpty(float.NaN).Min();
                        if (MathF.Abs(dg - de) <= 0.001f * de)
                        {
                            ties++;
                            continue;
                        }
                    }
                    if (got != expect)
                    {
                        bad++;
                        poseBad++;
                        if (problems.Count < 10)
                        {
                            var (o, d) = v.Camera.Ray((px + 0.5f) / s, (py + 0.5f) / s, vw, vh);
                            float DistOf(int id) => tris.Where(t => t.Id == id).Select(t => Hit([t], o, d, fwd, near) != 0 ? DistTo(t, o, d) : float.NaN).Where(x => !float.IsNaN(x)).DefaultIfEmpty(float.NaN).Min();
                            problems.Add($"pose alvo={target} dist={dist} giro={yaw}: pixel ({px},{py}) mostrou {got} ({Name(got)}, {DistOf(got):0.0000} m) e o raio acha {expect} ({Name(expect)}, {DistOf(expect):0.0000} m)");
                        }
                    }
                }
            }
            _out.WriteLine($"alvo={target} dist={dist} giro={yaw} inclinação={pitch}: errados={poseBad}");
        }
        _out.WriteLine($"pixels conferidos={checkedPx} errados={bad} empates={ties}");
        Assert.True(checkedPx > 20000, $"poucos pixels conferidos ({checkedPx})");
        Assert.True(bad == 0, string.Join("\n", problems));

        // Prévia PS1 pela câmera do jogo: ordem do pintor (o PS1 também erra a ordem em alguns pixels), mas as faces de
        // costas não podem aparecer. Antes da correção (costas decididas pela direção central da câmera), as faces de fora
        // das paredes apareciam em manchas por cima da face de dentro.
        Assert.True(w.ViewThroughGameCamera());
        v.Ps1Preview = true;
        v.InvalidateVisual();
        w.CaptureRenderedFrame();
        var (pw, ph, pids) = v.RasterIds;
        float ps = ph / (float)v.Bounds.Height;
        var (pf, _, _) = v.Camera.Basis();
        int pChecked = 0, pBad = 0;
        var pairs = new Dictionary<string, int>();
        for (int py = 2; py < ph - 2; py += 3)
        {
            for (int px = 2; px < pw - 2; px += 3)
            {
                int Ray(float dx, float dy)
                {
                    var (o, d) = v.Camera.Ray((px + 0.5f + dx) / ps, (py + 0.5f + dy) / ps, (float)v.Bounds.Width, (float)v.Bounds.Height);
                    return Hit(tris, o, d, pf, v.Camera.NearPlane, cullBack: true);
                }
                int expect = Ray(0, 0);
                if (Ray(-1.5f, 0) != expect || Ray(1.5f, 0) != expect || Ray(0, -1.5f) != expect || Ray(0, 1.5f) != expect) continue;
                pChecked++;
                int pgot = pids![py * pw + px];
                if (pgot != expect)
                {
                    pBad++;
                    string key = $"{Name(pgot)} no lugar de {Name(expect)}";
                    pairs[key] = pairs.GetValueOrDefault(key) + 1;
                }
            }
        }
        double share = pBad * 100.0 / Math.Max(1, pChecked);
        _out.WriteLine($"prévia PS1 pela câmera do jogo: conferidos={pChecked} diferentes={pBad} ({share:0.00}%)");
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "previa_raio.txt"), $"conferidos={pChecked} diferentes={pBad} ({share:0.00}%)\n" +
            string.Join("\n", pairs.OrderByDescending(kv => kv.Value).Take(8).Select(kv => $"{kv.Value}: {kv.Key}")));
        Assert.True(pChecked > 2000);
        Assert.True(share < 0.2, $"prévia PS1: {share:0.00}% dos pixels com o objeto errado"); // antes da correção: 37%
        w.Close();
    }
}
