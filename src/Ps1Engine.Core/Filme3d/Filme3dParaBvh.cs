using System.Globalization;
using System.Numerics;
using System.Text;
using Ps1Engine.Core.Ps2.Captura;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.Filme3d;

/// <summary>
/// Converte tomadas gravadas pelo celular (<c>.psmov3d</c> do Filme 3D ou <c>.skel32</c> do Modelo 3D) em arquivo
/// <c>.bvh</c> padrão com hierarquia de 14 juntas compatível com <see cref="CapturaPs1"/> e ferramentas 3D externas.
/// </summary>
public static class Filme3dParaBvh
{
    private readonly record struct OssoBvh(string Nome, int Pai, int Ponto, int FilhoGuia, Vector3 OffsetPadrao);

    // Mapeamento dos indices de Esqueleto32 (0=PELVIS, 2=SPINE_CHEST, 3=NECK, 5..7=braco E, 12..14=braco D, 18..20=perna E, 22..24=perna D, 26=HEAD)
    private static readonly OssoBvh[] Hierarquia =
    [
        new("Hips",         -1, 0,  2,  Vector3.Zero),
        new("Spine",         0, 2,  3,  new(0, 0.25f, 0)),
        new("Neck",          1, 3, 26,  new(0, 0.20f, 0)),
        new("Head",          2, 26, -1, new(0, 0.16f, 0)),
        new("LeftArm",       1, 5,  6,  new(0.18f, 0.14f, 0)),
        new("LeftForeArm",   4, 6,  7,  new(0.26f, 0, 0)),
        new("LeftHand",      5, 7, -1,  new(0.24f, 0, 0)),
        new("RightArm",      1, 12, 13, new(-0.18f, 0.14f, 0)),
        new("RightForeArm",  7, 13, 14, new(-0.26f, 0, 0)),
        new("RightHand",     8, 14, -1, new(-0.24f, 0, 0)),
        new("LeftUpLeg",     0, 18, 19, new(0.10f, -0.05f, 0)),
        new("LeftLeg",      10, 19, 20, new(0, -0.40f, 0)),
        new("LeftFoot",     11, 20, -1, new(0, -0.38f, 0)),
        new("RightUpLeg",    0, 22, 23, new(-0.10f, -0.05f, 0)),
        new("RightLeg",     13, 23, 24, new(0, -0.40f, 0)),
        new("RightFoot",    14, 24, -1, new(0, -0.38f, 0)),
    ];

    /// <summary>Lê um arquivo <c>.psmov3d</c> ou <c>.skel32</c> e gera o conteúdo de um <c>.bvh</c> padrão.</summary>
    public static string ConverterArquivo(string psmov3dOuSkel32)
    {
        string ext = Path.GetExtension(psmov3dOuSkel32).ToLowerInvariant();
        Psmov3d t = ext == ".skel32" ? Psmov3d.LerSkel32(psmov3dOuSkel32) : Psmov3d.Ler(psmov3dOuSkel32);
        return ConverterTomada(t);
    }

    public static string ConverterTomada(Psmov3d tomada)
    {
        ArgumentNullException.ThrowIfNull(tomada);
        Filme3dDef cfg = new() { Nome = "clip", Audio = false, Rosto = false, Maos = false, Camera = CameraFilme.Jogo, Foley = false };
        Filme3dAssado assado = Filme3dAssar.Assar(tomada, cfg, ModoVideo.Ntsc);
        var quadrosValidos = assado.Quadros.Where(q => q.Corpo != null && q.Corpo.Length >= 27).ToList();
        if (quadrosValidos.Count == 0) throw new InvalidDataException("a tomada não tem nenhum quadro com corpo detectado");

        Vector3[] refPts = quadrosValidos[0].Corpo!;
        Vector3[] offsets = new Vector3[Hierarquia.Length];
        for (int i = 0; i < Hierarquia.Length; i++)
        {
            OssoBvh o = Hierarquia[i];
            if (o.Pai < 0)
            {
                offsets[i] = Vector3.Zero;
                continue;
            }
            Vector3 d = refPts[o.Ponto] - refPts[Hierarquia[o.Pai].Ponto];
            offsets[i] = d.LengthSquared() > 1e-6f ? d : o.OffsetPadrao;
        }

        // Em BVH com canais Xrotation Yrotation Zrotation, Retarget.LerBvh acumula q = qX * qY * qZ.
        // Aqui usamos direcao de repouso (offset do filho ou eixo padrao) -> direcao no quadro atual em espaço global.
        var dirRep = new Vector3[Hierarquia.Length];
        for (int i = 0; i < Hierarquia.Length; i++)
        {
            int filho = Array.FindIndex(Hierarquia, x => x.Pai == i);
            Vector3 d = filho >= 0 ? offsets[filho] : Vector3.UnitY;
            dirRep[i] = d.LengthSquared() > 1e-6f ? Vector3.Normalize(d) : Vector3.UnitY;
        }

        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("HIERARCHY");
        EscreverNo(sb, ci, 0, offsets, 0);
        sb.AppendLine("MOTION");
        sb.AppendLine(ci, $"Frames: {quadrosValidos.Count}");
        double frameTime = quadrosValidos.Count > 1 && quadrosValidos[^1].T > quadrosValidos[0].T
            ? (quadrosValidos[^1].T - quadrosValidos[0].T) / (quadrosValidos.Count - 1)
            : 1.0 / 30.0;
        sb.AppendLine(ci, $"Frame Time: {frameTime:F6}");

        Vector3 quadril0 = refPts[0] + quadrosValidos[0].Desloca;
        foreach (QuadroAssado q in quadrosValidos)
        {
            Vector3[] pts = q.Corpo!;
            Vector3 qPos = (pts[0] + q.Desloca) - quadril0;
            sb.Append(ci, $"{qPos.X:F4} {qPos.Y:F4} {qPos.Z:F4}");

            var qGlobal = new Quaternion[Hierarquia.Length];
            for (int i = 0; i < Hierarquia.Length; i++)
            {
                OssoBvh o = Hierarquia[i];
                Quaternion paiG = o.Pai >= 0 ? qGlobal[o.Pai] : Quaternion.Identity;
                Quaternion g = paiG;
                if (o.FilhoGuia >= 0)
                {
                    Vector3 cur = pts[o.FilhoGuia] - pts[o.Ponto];
                    if (cur.LengthSquared() > 1e-6f)
                    {
                        Vector3 repAtual = Vector3.Transform(dirRep[i], paiG);
                        g = Quaternion.Normalize(Quaternion.Concatenate(paiG, DeA(repAtual, cur)));
                    }
                }
                qGlobal[i] = g;
                Quaternion local = o.Pai >= 0 ? Quaternion.Normalize(Quaternion.Concatenate(g, Quaternion.Inverse(paiG))) : g;
                Vector3 deg = QuatParaZyxGraus(local); // canais: Zrotation Yrotation Xrotation -> qZ * qY * qX
                sb.Append(ci, $" {deg.Z:F3} {deg.Y:F3} {deg.X:F3}");
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private static void EscreverNo(StringBuilder sb, CultureInfo ci, int idx, Vector3[] offsets, int nivel)
    {
        string ind = new(' ', nivel * 2);
        OssoBvh o = Hierarquia[idx];
        Vector3 off = offsets[idx];
        sb.AppendLine(ci, $"{ind}{(idx == 0 ? "ROOT" : "JOINT")} {o.Nome}");
        sb.AppendLine(ci, $"{ind}{{");
        sb.AppendLine(ci, $"{ind}  OFFSET {off.X:F4} {off.Y:F4} {off.Z:F4}");
        sb.AppendLine(idx == 0
            ? string.Create(ci, $"{ind}  CHANNELS 6 Xposition Yposition Zposition Zrotation Yrotation Xrotation")
            : string.Create(ci, $"{ind}  CHANNELS 3 Zrotation Yrotation Xrotation"));
        bool temFilho = false;
        for (int c = 0; c < Hierarquia.Length; c++)
        {
            if (Hierarquia[c].Pai != idx) continue;
            temFilho = true;
            EscreverNo(sb, ci, c, offsets, nivel + 1);
        }
        if (!temFilho)
        {
            Vector3 tip = Vector3.Normalize(off.LengthSquared() > 1e-6f ? off : Vector3.UnitY) * 0.12f;
            sb.AppendLine(ci, $"{ind}  End Site");
            sb.AppendLine(ci, $"{ind}  {{");
            sb.AppendLine(ci, $"{ind}    OFFSET {tip.X:F4} {tip.Y:F4} {tip.Z:F4}");
            sb.AppendLine(ci, $"{ind}  }}");
        }
        sb.AppendLine(ci, $"{ind}}}");
    }

    private static Quaternion DeA(Vector3 a, Vector3 b)
    {
        a = Vector3.Normalize(a);
        b = Vector3.Normalize(b);
        float d = Vector3.Dot(a, b);
        if (d > 0.99999f) return Quaternion.Identity;
        if (d < -0.99999f)
        {
            Vector3 eixo = Vector3.Cross(a, Vector3.UnitX);
            if (eixo.LengthSquared() < 1e-6f) eixo = Vector3.Cross(a, Vector3.UnitY);
            return Quaternion.CreateFromAxisAngle(Vector3.Normalize(eixo), MathF.PI);
        }
        Vector3 c = Vector3.Cross(a, b);
        return Quaternion.Normalize(new Quaternion(c, 1f + d));
    }

    // Decompoe q de forma que qZ * qY * qX == q (compativel com o loop q *= axisRot do Retarget.LerBvh)
    private static Vector3 QuatParaZyxGraus(Quaternion q)
    {
        // Como System.Numerics aplica q2 depois q1 em q1 * q2, qZ * qY * qX corresponde a matriz Rx * Ry * Rz.
        Matrix4x4 m = Matrix4x4.CreateFromQuaternion(q);
        float sy = Math.Clamp(-m.M13, -1f, 1f);
        float y = MathF.Asin(sy);
        float x, z;
        if (MathF.Abs(sy) < 0.9999f)
        {
            x = MathF.Atan2(m.M23, m.M33);
            z = MathF.Atan2(m.M12, m.M11);
        }
        else
        {
            x = MathF.Atan2(-m.M32, m.M22);
            z = 0f;
        }
        const float R2D = 180f / MathF.PI;
        return new Vector3(x * R2D, y * R2D, z * R2D);
    }
}
