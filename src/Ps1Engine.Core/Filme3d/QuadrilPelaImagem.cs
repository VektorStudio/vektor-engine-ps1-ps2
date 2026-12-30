using System.Numerics;
using System.Text.Json;
using Ps1Engine.Core.Ps2.Captura;

namespace Ps1Engine.Core.Filme3d;

/// <summary>A lente da imagem em pé (a que o MediaPipe viu): as distâncias focais e o centro em pixels, e o tamanho.</summary>
public readonly record struct LenteEmPe(double Fx, double Fy, double Cx, double Cy, double Largura, double Altura);

/// <summary>
/// 31/10 (DT-334): onde o quadril do ator estava em relação à câmera, quadro a quadro, pelos 32 pontos da tomada. O app
/// grava os pontos duas vezes: em metros com a origem no quadril (o "mundo" do MediaPipe, que já tem a escala de uma
/// pessoa) e na imagem em pé (x, y de 0 a 1). Com a lente do ARCore, cada ponto dá duas equações lineares na posição
/// T do quadril no espaço da câmera (x para a direita, y para baixo, z para a frente): x·(W_z + T_z) = W_x + T_x e
/// y·(W_z + T_z) = W_y + T_y, com (x, y) o ponto normalizado pela lente e W o ponto em metros. São 64 equações e 3
/// incógnitas: os mínimos quadrados pesados pela visibilidade (a conta usual da translação da raiz na captura com uma
/// câmera só). Sem a lente (a tomada sem ARCore) não há conta: o ator fica no lugar.
/// <para>
/// O limite: a escala vem do esqueleto do MediaPipe (o tamanho de uma pessoa média); um ator bem mais alto ou mais baixo
/// sai um pouco mais perto ou mais longe, mas o andar (a diferença entre os quadros) fica na proporção certa.
/// </para>
/// </summary>
public static class QuadrilPelaImagem
{
    /// <summary>A visibilidade mínima de um ponto para entrar na conta.</summary>
    public const float VisMinima = 0.5f;

    /// <summary>Os pontos mínimos com visibilidade para a conta valer (o tronco e as pernas, ao menos).</summary>
    public const int PontosMinimos = 8;

    /// <summary>
    /// A lente da imagem em pé pela lente do sensor (o "lente" da tomada) e o giro dela (<c>rotacao_graus</c>). O app gira
    /// a imagem do sensor com o <c>Matrix.postRotate</c> do Android (no sentido do relógio, com o y para baixo): a 90°, o
    /// pixel (u, v) do sensor vai para (A − v, u) em pé, com A a altura do sensor.
    /// </summary>
    public static LenteEmPe? Lente(Psmov3d t)
    {
        try
        {
            using JsonDocument d = JsonDocument.Parse(t.TomadaJson.Length > 0 ? t.TomadaJson : "{}");
            if (!d.RootElement.TryGetProperty("lente", out JsonElement l)) return null;
            double fx = l.GetProperty("fx").GetDouble(), fy = l.GetProperty("fy").GetDouble(), cx = l.GetProperty("cx").GetDouble(), cy = l.GetProperty("cy").GetDouble();
            double w = l.GetProperty("largura").GetDouble(), h = l.GetProperty("altura").GetDouble();
            if (!(fx > 0 && fy > 0 && w > 0 && h > 0)) return null;
            int rot = ((Filme3dAssar.InfoDaTomada(t).RotacaoGraus % 360) + 360) % 360;
            return rot switch
            {
                90 => new LenteEmPe(fy, fx, h - cy, cx, h, w),
                180 => new LenteEmPe(fx, fy, w - cx, h - cy, w, h),
                270 => new LenteEmPe(fy, fx, cy, w - cx, h, w),
                _ => new LenteEmPe(fx, fy, cx, cy, w, h),
            };
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// O quadril no espaço da câmera do app (o do corpo: x para a direita, y para cima, +z saindo da tela, em metros) pelo
    /// corpo em metros e os pontos na imagem; nulo se os pontos visíveis não bastam ou a conta não fecha.
    /// </summary>
    public static Vector3? Medir((Vector3 P, float Vis)[] corpo, (float X, float Y, float Vis)[] imagem, LenteEmPe lente)
    {
        // as normais 3x3 de (A^T W A) T = A^T W b, nos eixos da visão (y para baixo, z para a frente)
        double a00 = 0, a02 = 0, a11 = 0, a12 = 0, a22 = 0, b0 = 0, b1 = 0, b2 = 0;
        int n = 0;
        for (int i = 0; i < corpo.Length && i < imagem.Length; i++)
        {
            float vis = MathF.Min(corpo[i].Vis, imagem[i].Vis);
            if (vis < VisMinima) continue;
            Vector3 p = corpo[i].P;
            double wx = p.X, wy = -p.Y, wz = -p.Z;
            double x = (imagem[i].X * lente.Largura - lente.Cx) / lente.Fx, y = (imagem[i].Y * lente.Altura - lente.Cy) / lente.Fy;
            // linha 1: T_x − x·T_z = x·W_z − W_x; linha 2: T_y − y·T_z = y·W_z − W_y
            double r1 = x * wz - wx, r2 = y * wz - wy;
            a00 += vis;
            a02 += -x * vis;
            a22 += (x * x + y * y) * vis;
            a11 += vis;
            a12 += -y * vis;
            b0 += r1 * vis;
            b1 += r2 * vis;
            b2 += (-x * r1 - y * r2) * vis;
            n++;
        }
        if (n < PontosMinimos) return null;
        // a matriz [[a00, 0, a02], [0, a11, a12], [a02, a12, a22]]: elimina T_x e T_y e resolve T_z
        double den = a22 - a02 * a02 / a00 - a12 * a12 / a11;
        if (Math.Abs(den) < 1e-12) return null;
        double tz = (b2 - a02 * b0 / a00 - a12 * b1 / a11) / den;
        double tx = (b0 - a02 * tz) / a00, ty = (b1 - a12 * tz) / a11;
        if (!(tz > 0.1) || !double.IsFinite(tx) || !double.IsFinite(ty)) return null; // atrás da câmera ou colado nela: a conta não vale
        return new Vector3((float)tx, (float)-ty, (float)-tz);
    }
}
