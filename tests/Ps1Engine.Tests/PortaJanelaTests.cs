using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A porta que recorta a parede no viewport do PS1 (item 52c, 2.4), pela janela: soltar a "Porta" na "Parede fundo" da
/// sala 1 do exemplo recorta a malha, faz do portal 1 → 2 o portal do vão, a colisão e a grade de navegação abrem a
/// passagem, e o Ctrl+Z volta a malha e o portal (e o refazer refaz).
/// </summary>
[Collection("Studio")]
public sealed class PortaJanelaTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public PortaJanelaTests()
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
        }
    }

    [AvaloniaFact]
    public void SoltarAPortaNaParedeRecortaAbreAPassagemEODesfazerVoltaTudo()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.SwitchViewportRoom(1);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        SceneObject parede = w.Scene.Objects.Single(o => o.Name == "Parede fundo");
        int trisAntes = parede.Mesh.Triangles.Count;
        RoomGraphConnection portal = w.WorldPortals.Single(c => c.FromRoomId == 1 && c.ToRoomId == 2);
        float[] areaAntes = [.. portal.TriggerMin, .. portal.TriggerMax];
        // sem a área do portal, a parede fundo segura quem vem do hall (z = 12) para o fundo (z = 14)
        static bool Passa(IReadOnlyList<ColliderBox> cx)
        {
            (float x, float z) = (0.5f, 12f);
            for (int i = 0; i < 80; i++) (x, z) = RoomCollision.Resolve(cx, x, z + 0.04f, RoomCollision.PlayerRadius);
            return z > 13.5f;
        }
        List<ColliderBox> SoGeometria() => RoomCollision.AllColliders(w.Scene.Objects, w.Scene.WorldMatrix, [], _ => 0);
        Assert.False(Passa(SoGeometria()));

        // a porta posta na frente da parede e solta (G + Enter: o mesmo caminho do arrastar)
        v.Camera.Target = new Vector3(0.5f, 0, 12.9f);
        SceneObject porta = w.AddProp("Porta");
        porta.Position = new Vector3(0.5f, 0, 12.95f);
        Assert.True(v.BeginTransform(TransformMode.Move, new Avalonia.Point(400, 300)));
        v.ConfirmTransform();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        parede = w.Scene.Objects.Single(o => o.Name == "Parede fundo");
        Assert.NotEqual(trisAntes, parede.Mesh.Triangles.Count);
        Assert.Equal((0, 0), MeshOps.Check(parede.Mesh));
        Assert.Equal(CollisionMode.Atravessavel, w.Scene.Find(porta.Id)!.Collision);
        // o portal 1 → 2 é o vão: de x 0 a 1, do alto da porta ao chão, de lado a lado da parede
        Assert.Equal(new[] { 0f, -2.1f, 12.6f, 1f, 0f, 13.4f }, portal.TriggerMin.Concat(portal.TriggerMax).Select(f => MathF.Round(f, 2)).ToArray());
        Assert.Single(w.WorldPortals, c => c.FromRoomId == 1 && c.ToRoomId == 2);
        // a colisão (só a geometria e a do jogo, com a área do portal) e a grade deixam passar pelo vão
        Assert.True(Passa(SoGeometria()));
        Assert.True(Passa(w.CurrentColliders()));
        w.SetShowNav(true);
        NavLevels g = w.LastNavGrid!;
        Assert.NotNull(g);
        // o rooms.json gravado tem o portal novo
        WorldFile salvo = WorldFile.Load(WorldFile.PathIn(_project));
        Assert.Equal(1f, salvo.Portals.Single(p => p.From == 1 && p.To == 2).TriggerMax[0], 3);

        // Ctrl+Z: a parede inteira de novo e o portal como era
        w.ViewportSceneUndo();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(trisAntes, w.Scene.Objects.Single(o => o.Name == "Parede fundo").Mesh.Triangles.Count);
        Assert.Equal(areaAntes, portal.TriggerMin.Concat(portal.TriggerMax).ToArray());
        Assert.False(Passa(SoGeometria()));
        // refazer: o corte e o portal voltam
        w.Scene.Redo();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(1f, portal.TriggerMax[0], 3);
        Assert.True(Passa(SoGeometria()));
        w.Close();
    }
}
