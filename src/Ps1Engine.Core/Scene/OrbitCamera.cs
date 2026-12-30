using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>Vistas prontas, como as do teclado numérico do Blender (1 frente, 3 direita, 7 topo; Ctrl = oposta).</summary>
public enum ViewPreset
{
    Front,
    Back,
    Right,
    Left,
    Top,
    Bottom,
}

/// <summary>Ponto projetado na tela: posição em pixels, profundidade (distância ao longo da visão) e se é visível.</summary>
public readonly record struct ScreenPoint(float X, float Y, float Depth, bool Visible);

/// <summary>
/// Câmera orbital do viewport (estilo "turntable" do Blender) nos eixos do PS1: gira em volta de <see cref="Target"/>
/// pelo ângulo horizontal <see cref="Yaw"/> e vertical <see cref="Pitch"/> (positivo = olhando de cima), na
/// distância <see cref="Distance"/>. "Para cima" na tela é -Y (o Y do PS1 cresce para baixo).
/// Sensibilidade de órbita e passo de zoom iguais aos padrões do Blender (0,4°/pixel e 1,2 por clique da roda).
/// </summary>
public sealed class OrbitCamera
{
    public const float RotateDegreesPerPixel = 0.4f;
    public const float ZoomStep = 1.2f;
    private static readonly Vector3 WorldUp = new(0, -1, 0);

    public Vector3 Target { get; set; } = Vector3.Zero;
    public float Yaw { get; set; } = 30f;
    public float Pitch { get; set; } = 25f;
    public float Distance { get; set; } = 6f;
    public bool Orthographic { get; set; }
    public float FovYDegrees { get; set; } = 50f;
    public string ViewName { get; private set; } = "Livre";

    public Vector3 Eye
    {
        get
        {
            float y = Yaw * MathF.PI / 180f, p = Pitch * MathF.PI / 180f;
            var dir = new Vector3(-MathF.Sin(y) * MathF.Cos(p), -MathF.Sin(p), -MathF.Cos(y) * MathF.Cos(p));
            return Target + dir * Distance;
        }
    }

    /// <summary>Base da câmera: frente (para onde olha), direita e cima da tela, em coordenadas do mundo.</summary>
    public (Vector3 Forward, Vector3 Right, Vector3 Up) Basis()
    {
        Vector3 f = Vector3.Normalize(Target - Eye);
        Vector3 r = Vector3.Cross(f, WorldUp);
        r = r.LengthSquared() < 1e-10f ? Vector3.UnitX : Vector3.Normalize(r);
        Vector3 u = Vector3.Cross(r, f);
        return (f, r, u);
    }

    public float NearPlane => Math.Max(0.001f, Distance * 0.001f);

    private float FocalPixels(float height) => height / 2f / MathF.Tan(FovYDegrees * MathF.PI / 360f);

    /// <summary>Metros por pixel na profundidade do alvo (usado no arrasto e no tamanho da grade).</summary>
    public float WorldPerPixel(float height) => Distance / FocalPixels(height);

    public ScreenPoint Project(Vector3 p, float width, float height)
    {
        var (f, r, u) = Basis();
        Vector3 d = p - Eye;
        float x = Vector3.Dot(d, r), y = Vector3.Dot(d, u), z = Vector3.Dot(d, f);
        if (Orthographic)
        {
            float s = 1f / WorldPerPixel(height);
            return new ScreenPoint(width / 2 + x * s, height / 2 - y * s, z, true);
        }
        if (z < NearPlane) return new ScreenPoint(0, 0, z, false);
        float k = FocalPixels(height) / z;
        return new ScreenPoint(width / 2 + x * k, height / 2 - y * k, z, true);
    }

    /// <summary>Raio que sai do pixel (origem e direção normalizada), para escolher objetos com o mouse.</summary>
    public (Vector3 Origin, Vector3 Direction) Ray(float sx, float sy, float width, float height)
    {
        var (f, r, u) = Basis();
        float x = (sx - width / 2) * WorldPerPixel(height), y = (height / 2 - sy) * WorldPerPixel(height);
        if (Orthographic) return (Eye + r * x + u * y, f);
        return (Eye, Vector3.Normalize(f * Distance + r * x + u * y));
    }

    public void Orbit(float dxPixels, float dyPixels)
    {
        Yaw = (Yaw + dxPixels * RotateDegreesPerPixel) % 360f;
        Pitch = Math.Clamp(Pitch + dyPixels * RotateDegreesPerPixel, -89.9f, 89.9f);
        ViewName = "Livre";
    }

    /// <summary>Arrasta a vista: o conteúdo acompanha o mouse.</summary>
    public void Pan(float dxPixels, float dyPixels, float height)
    {
        var (_, r, u) = Basis();
        float wpp = WorldPerPixel(height);
        Target += -r * dxPixels * wpp + u * dyPixels * wpp;
    }

    /// <summary>Zoom: clicks positivos aproximam (passo de 1,2 por clique, como no Blender).</summary>
    public void Zoom(float clicks) => Distance = Math.Clamp(Distance / MathF.Pow(ZoomStep, clicks), 0.01f, 100000f);

    public void SetView(ViewPreset v)
    {
        (Yaw, Pitch, ViewName) = v switch
        {
            ViewPreset.Front => (0f, 0f, "Frente"),
            ViewPreset.Back => (180f, 0f, "Trás"),
            ViewPreset.Right => (-90f, 0f, "Direita"),
            ViewPreset.Left => (90f, 0f, "Esquerda"),
            ViewPreset.Top => (0f, 89.9f, "Topo"),
            _ => (0f, -89.9f, "Baixo"),
        };
    }

    /// <summary>Enquadra a caixa (min, max) inteira na tela de proporção <paramref name="aspect"/> (largura/altura).</summary>
    public void Frame(Vector3 min, Vector3 max, float aspect = 1.5f)
    {
        Target = (min + max) / 2;
        float radius = Math.Max(0.05f, (max - min).Length() / 2);
        float halfV = FovYDegrees * MathF.PI / 360f;
        float halfH = MathF.Atan(MathF.Tan(halfV) * Math.Max(aspect, 0.1f));
        Distance = radius / MathF.Sin(Math.Min(halfV, halfH)) * 1.1f;
    }
}
