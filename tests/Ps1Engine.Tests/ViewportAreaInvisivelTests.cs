using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O viewport do PS1 mostra o mapa (09/11/2026, o usuário viu a sala do Hollow Creek escura e "com modelos vazios"): o
/// que o jogo não desenha (a área do som dos passos, o chão andável invisível) não vira plano cinza sólido por cima do chão,
/// e a neblina da Prévia PS1 conta a partir do alvo da vista, não da câmera do editor (de longe ela apagava a sala inteira).
/// </summary>
public sealed class ViewportAreaInvisivelTests
{
    private static (Window W, Viewport3DControl V) Janela()
    {
        var v = new Viewport3DControl { TrackRasterIds = true };
        var w = new Window { Content = v, Width = 640, Height = 480 };
        w.Show();
        return (w, v);
    }

    private static HashSet<int> IdsNaTela(Window w, Viewport3DControl v)
    {
        v.InvalidateVisual();
        w.CaptureRenderedFrame();
        return [.. v.RasterIds.Ids ?? []];
    }

    [AvaloniaFact]
    public void TheInvisibleAreaIsOnlyAnOutlineAndTheFloorUnderItShows()
    {
        var (w, v) = Janela();
        SceneObject chao = v.Scene.Add(Primitives.Plane(4f), "chao");
        SceneObject area = v.Scene.Add(Primitives.Plane(4f), "area do terreno", new Vector3(0, -0.01f, 0));
        area.Collision = CollisionMode.SoArea;
        v.Camera.Target = Vector3.Zero;
        v.Camera.Distance = 6f;
        v.Camera.Pitch = 60f;
        HashSet<int> ids = IdsNaTela(w, v);
        int idChao = v.Items.ToList().FindIndex(i => i.Id == chao.Id) + 1, idArea = v.Items.ToList().FindIndex(i => i.Id == area.Id) + 1;
        Assert.Contains(idChao, ids);
        Assert.DoesNotContain(idArea, ids);
        // como sólido de novo (o objeto deixou de ser só área), ele volta a cobrir o chão
        area.Collision = CollisionMode.Solido;
        Assert.Contains(idArea, IdsNaTela(w, v));
        w.Close();
    }

    [AvaloniaFact]
    public void FromFarAwayThePreviewFogStillShowsWhatIsNearTheTarget()
    {
        var (w, v) = Janela();
        SceneObject cubo = v.Scene.Add(Primitives.Cube(1f), "cubo");
        v.Ps1Preview = true;
        v.Atmosphere = Ps1AtmospherePresets.All[2]; // Resident Evil: a neblina de 2 a 18 m, preta
        v.Camera.Target = Vector3.Zero;
        v.Camera.Pitch = 20f;
        // o brilho médio (R + G + B) dos pixels do cubo
        double Brilho(float distancia)
        {
            v.Camera.Distance = distancia;
            v.InvalidateVisual();
            w.CaptureRenderedFrame();
            var (rw, rh, ids) = v.RasterIds;
            int id = v.Items.ToList().FindIndex(i => i.Id == cubo.Id) + 1, n = 0;
            long soma = 0;
            for (int i = 0; i < rw * rh; i++)
            {
                if (ids![i] != id) continue;
                int c = v.RasterPixels[i];
                soma += (c & 0xFF) + ((c >> 8) & 0xFF) + ((c >> 16) & 0xFF);
                n++;
            }
            Assert.True(n > 0, $"o cubo não foi desenhado a {distancia} m");
            return (double)soma / n;
        }
        // na distância da câmera do jogo o cubo aparece; a 10 m (o editor recuado) ele não pode escurecer: o brilho medido em
        // 09/11 com a neblina contada da câmera do editor caía de 174 para 115; contada do alvo da vista, fica em 194
        double perto = Brilho(Viewport3DControl.DistanciaCameraJogo), recuado = Brilho(10f);
        Assert.True(perto > 150, $"o cubo está escuro na distância da câmera do jogo: {perto:0}");
        Assert.True(recuado >= perto * 0.9, $"recuando a vista, a neblina escureceu o cubo que está no alvo dela: {recuado:0} contra {perto:0}");
        w.Close();
    }
}
