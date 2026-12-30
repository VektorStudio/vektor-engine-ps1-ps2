using System.Numerics;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Câmera do viewport nos eixos do PS1 (X direita, Y para baixo, Z afastando da câmera na vista de frente).</summary>
public class OrbitCameraTests
{
    private const float W = 800, H = 600;

    [Fact]
    public void FrontViewShowsXRightAndUpAsNegativeY()
    {
        var cam = new OrbitCamera { Distance = 10 };
        cam.SetView(ViewPreset.Front);
        ScreenPoint center = cam.Project(Vector3.Zero, W, H);
        ScreenPoint right = cam.Project(new Vector3(1, 0, 0), W, H);
        ScreenPoint up = cam.Project(new Vector3(0, -1, 0), W, H);
        Assert.Equal(W / 2, center.X, 2);
        Assert.Equal(H / 2, center.Y, 2);
        Assert.True(right.X > center.X, "+X tem que ir para a direita");
        Assert.True(up.Y < center.Y, "-Y (cima no PS1) tem que subir na tela");
        // o que está mais perto da câmera de frente é o lado -Z
        Assert.True(cam.Project(new Vector3(0, 0, -1), W, H).Depth < cam.Project(new Vector3(0, 0, 1), W, H).Depth);
    }

    [Fact]
    public void RightAndTopViewsLookAlongTheRightAxes()
    {
        var cam = new OrbitCamera { Distance = 10 };
        cam.SetView(ViewPreset.Right);
        // olhando do lado +X (vista "Direita" do Blender): +X fica mais perto e a frente do objeto (-Z) fica à esquerda
        Assert.True(cam.Project(new Vector3(1, 0, 0), W, H).Depth < cam.Project(new Vector3(-1, 0, 0), W, H).Depth);
        Assert.True(cam.Project(new Vector3(0, 0, -1), W, H).X < W / 2, "na vista da direita a frente (-Z) fica à esquerda");
        cam.SetView(ViewPreset.Top);
        Assert.True(cam.Project(new Vector3(0, -1, 0), W, H).Depth < cam.Project(new Vector3(0, 1, 0), W, H).Depth);
        Assert.True(cam.Project(new Vector3(0, 0, 1), W, H).Y < H / 2, "no topo, o fundo da cena (+Z) fica para cima");
    }

    [Fact]
    public void OrbitUsesBlenderSensitivityAndClampsPitch()
    {
        var cam = new OrbitCamera { Yaw = 0, Pitch = 0 };
        cam.Orbit(100, 0);
        Assert.Equal(40f, cam.Yaw, 3);
        cam.Orbit(0, 1000);
        Assert.Equal(89.9f, cam.Pitch, 3);
    }

    [Fact]
    public void PanMovesTheContentWithTheMouse()
    {
        var cam = new OrbitCamera { Distance = 10 };
        cam.SetView(ViewPreset.Front);
        float before = cam.Project(Vector3.Zero, W, H).X;
        cam.Pan(50, 0, H);
        Assert.Equal(before + 50, cam.Project(Vector3.Zero, W, H).X, 1);
    }

    [Fact]
    public void ZoomStepIsBlenders()
    {
        var cam = new OrbitCamera { Distance = 12 };
        cam.Zoom(1);
        Assert.Equal(10f, cam.Distance, 3);
        cam.Zoom(-1);
        Assert.Equal(12f, cam.Distance, 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FrameKeepsTheWholeBoxOnScreen(bool ortho)
    {
        var cam = new OrbitCamera { Orthographic = ortho, Yaw = 37, Pitch = 21 };
        Vector3 min = new(-3, -1, -2), max = new(5, 2, 4);
        cam.Frame(min, max, W / H);
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) != 0 ? max.X : min.X, (i & 2) != 0 ? max.Y : min.Y, (i & 4) != 0 ? max.Z : min.Z);
            ScreenPoint p = cam.Project(corner, W, H);
            Assert.True(p.Visible);
            Assert.InRange(p.X, 0, W);
            Assert.InRange(p.Y, 0, H);
        }
    }

    [Fact]
    public void RayFromAPixelHitsWhatIsDrawnThere()
    {
        var cam = new OrbitCamera { Yaw = 20, Pitch = 30, Distance = 8 };
        var target = new Vector3(0.7f, -0.4f, 0.2f);
        ScreenPoint p = cam.Project(target, W, H);
        var (o, d) = cam.Ray(p.X, p.Y, W, H);
        // distância do ponto à reta do raio ~ 0
        Vector3 v = target - o;
        float dist = (v - d * Vector3.Dot(v, d)).Length();
        Assert.True(dist < 1e-3f, $"raio passa a {dist} m do ponto");
    }

    [Fact]
    public void PointsBehindTheCameraAreNotVisible()
    {
        var cam = new OrbitCamera { Distance = 5 };
        cam.SetView(ViewPreset.Front);
        Assert.False(cam.Project(new Vector3(0, 0, -6), W, H).Visible);
    }
}
