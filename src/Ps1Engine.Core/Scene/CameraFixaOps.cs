using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// Recorte de primeiro plano para cenários pré-renderizados no PS1 (estilo Resident Evil): retângulo ou polígono
/// recortado (transparência por cor-chave RGB 0,0,0 + STP opcional) da imagem 320×240 desenhado na frente de objetos
/// mais distantes que <see cref="ProfundidadeMetros"/>.
/// </summary>
public sealed record FundoMascaraDef(
    int X,
    int Y,
    int W,
    int H,
    float ProfundidadeMetros,
    string? Nome = null,
    bool SemiTransparente = false,
    List<float[]>? Poligono = null);

/// <summary>
/// Cálculos de câmera fixa nos eixos do PS1 (+Y para baixo, -Y para cima, metros; ordem X→Y→Z de <see cref="SceneObject.LocalMatrix"/>).
/// </summary>
public static class CameraFixaOps
{
    public const float MinFovGraus = 20f;
    public const float MaxFovGraus = 110f;

    /// <summary>
    /// Devolve os graus de rotação (X, Y, Z) que fazem o eixo +Z da câmera apontar de <paramref name="posCamera"/> para <paramref name="alvo"/>.
    /// </summary>
    public static Vector3 RotacaoParaOlhar(Vector3 posCamera, Vector3 alvo)
    {
        Vector3 d = alvo - posCamera;
        if (d.LengthSquared() < 1e-10f) return Vector3.Zero;
        Vector3 f = Vector3.Normalize(d);
        float yaw = MathF.Atan2(f.X, f.Z) * 180f / MathF.PI;
        float pitch = MathF.Asin(Math.Clamp(f.Y, -1f, 1f)) * 180f / MathF.PI;
        return new Vector3(-pitch, yaw, 0f);
    }

    /// <summary>Calcula o ponto de alvo a <paramref name="distancia"/> metros na frente da câmera.</summary>
    public static Vector3 AlvoDaCamera(SceneObject cam, float distancia = 4f)
    {
        Matrix4x4 m = cam.LocalMatrix;
        Vector3 f = Vector3.TransformNormal(Vector3.UnitZ, m);
        float len = f.Length();
        f = len > 1e-6f ? f / len : Vector3.UnitZ;
        return cam.Position + f * MathF.Max(0.25f, distancia);
    }

    /// <summary>
    /// Devolve os 4 cantos (sup-esq, sup-dir, inf-dir, inf-esq) do plano de projeção a <paramref name="dist"/> metros
    /// da câmera, usados tanto na visão Raio-X quanto nos testes de alinhamento 320×240.
    /// </summary>
    public static Vector3[] CantosFrustum(Vector3 pos, Vector3 forward, Vector3 worldUp, float fovYDeg, float aspect, float dist)
    {
        Vector3 f = forward.LengthSquared() > 1e-8f ? Vector3.Normalize(forward) : Vector3.UnitZ;
        Vector3 r = Vector3.Cross(f, worldUp);
        if (r.LengthSquared() < 1e-6f) r = Vector3.Cross(f, Vector3.UnitX);
        r = Vector3.Normalize(r);
        Vector3 u = Vector3.Normalize(Vector3.Cross(r, f));

        float halfH = MathF.Tan(Math.Clamp(fovYDeg, MinFovGraus, MaxFovGraus) * 0.5f * MathF.PI / 180f) * dist;
        float halfW = halfH * aspect;
        Vector3 center = pos + f * dist;
        return
        [
            center - r * halfW - u * halfH,
            center + r * halfW - u * halfH,
            center + r * halfW + u * halfH,
            center - r * halfW + u * halfH,
        ];
    }
}
