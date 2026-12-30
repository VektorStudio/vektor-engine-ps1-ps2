using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>Modos da animação procedural + pose alvo estilo Morpha (Ocarina of Time).</summary>
public enum TentaculoModo
{
    BalancoProcedural = 0,
    BoteAlvo = 1,
    EnrolarCurl = 2,
    ErguerEBalancar = 3,
    ChicoteArremesso = 4,
}

/// <summary>Parâmetros editáveis de um tentáculo / apêndice procedural para monstros, cobras, plantas e cipós.</summary>
public sealed class TentaculoConfig
{
    public string PresetNome { get; set; } = "Água (Morpha)";
    public TentaculoModo Modo { get; set; } = TentaculoModo.EnrolarCurl;
    public int Segmentos { get; set; } = 16;
    public int Lados { get; set; } = 6;
    public float Comprimento { get; set; } = 4.2f;
    public float RaioBase { get; set; } = 0.28f;
    public float RaioPonta { get; set; } = 0.06f;
    public float Amplitude { get; set; } = 0.55f;
    public float Frequencia { get; set; } = 1.8f;
    public float VoltasCurl { get; set; } = 1.65f;
    public float RaioCurl { get; set; } = 0.48f;
    public float InicioCurlFrac { get; set; } = 0.56f;
    public float BlendPose { get; set; } = 0.85f;
    public float[] AlvoRelativo { get; set; } = [2.2f, -1.5f, 0.7f];
    public byte[] CorBase { get; set; } = [70, 155, 255];
    public byte[] CorPonta { get; set; } = [190, 235, 255];
    public bool Semitransparente { get; set; } = true;

    public TentaculoConfig Clone() => new()
    {
        PresetNome = PresetNome,
        Modo = Modo,
        Segmentos = Segmentos,
        Lados = Lados,
        Comprimento = Comprimento,
        RaioBase = RaioBase,
        RaioPonta = RaioPonta,
        Amplitude = Amplitude,
        Frequencia = Frequencia,
        VoltasCurl = VoltasCurl,
        RaioCurl = RaioCurl,
        InicioCurlFrac = InicioCurlFrac,
        BlendPose = BlendPose,
        AlvoRelativo = [.. AlvoRelativo],
        CorBase = [.. CorBase],
        CorPonta = [.. CorPonta],
        Semitransparente = Semitransparente,
    };

    public static TentaculoConfig PresetAguaMorpha() => new()
    {
        PresetNome = "Água (Morpha)",
        Modo = TentaculoModo.EnrolarCurl,
        Segmentos = 16,
        Lados = 6,
        Comprimento = 4.2f,
        RaioBase = 0.28f,
        RaioPonta = 0.07f,
        Amplitude = 0.55f,
        Frequencia = 1.8f,
        VoltasCurl = 1.65f,
        RaioCurl = 0.48f,
        InicioCurlFrac = 0.56f,
        BlendPose = 0.88f,
        AlvoRelativo = [2.2f, -1.5f, 0.7f],
        CorBase = [56, 148, 255],
        CorPonta = [188, 238, 255],
        Semitransparente = true,
    };

    public static TentaculoConfig PresetMonstroTentaculo() => new()
    {
        PresetNome = "Tentáculo de Monstro",
        Modo = TentaculoModo.BalancoProcedural,
        Segmentos = 14,
        Lados = 6,
        Comprimento = 3.6f,
        RaioBase = 0.30f,
        RaioPonta = 0.06f,
        Amplitude = 0.72f,
        Frequencia = 2.1f,
        VoltasCurl = 1.25f,
        RaioCurl = 0.40f,
        InicioCurlFrac = 0.62f,
        BlendPose = 0.45f,
        AlvoRelativo = [1.8f, -1.2f, 0.4f],
        CorBase = [148, 72, 168],
        CorPonta = [235, 130, 170],
        Semitransparente = false,
    };

    public static TentaculoConfig PresetCobraCauda() => new()
    {
        PresetNome = "Cobra / Cauda",
        Modo = TentaculoModo.BalancoProcedural,
        Segmentos = 12,
        Lados = 6,
        Comprimento = 3.2f,
        RaioBase = 0.22f,
        RaioPonta = 0.04f,
        Amplitude = 0.65f,
        Frequencia = 2.4f,
        VoltasCurl = 1.5f,
        RaioCurl = 0.35f,
        InicioCurlFrac = 0.65f,
        BlendPose = 0.25f,
        AlvoRelativo = [1.5f, -0.4f, 1.4f],
        CorBase = [64, 154, 72],
        CorPonta = [212, 224, 96],
        Semitransparente = false,
    };

    public static TentaculoConfig PresetCipoPlanta() => new()
    {
        PresetNome = "Cipó / Raiz",
        Modo = TentaculoModo.BoteAlvo,
        Segmentos = 14,
        Lados = 5,
        Comprimento = 3.8f,
        RaioBase = 0.18f,
        RaioPonta = 0.05f,
        Amplitude = 0.45f,
        Frequencia = 1.5f,
        VoltasCurl = 1.3f,
        RaioCurl = 0.42f,
        InicioCurlFrac = 0.6f,
        BlendPose = 0.78f,
        AlvoRelativo = [2.1f, -1.3f, 0.6f],
        CorBase = [58, 122, 48],
        CorPonta = [144, 210, 84],
        Semitransparente = false,
    };

    public static TentaculoConfig PresetChicoteCorrente() => new()
    {
        PresetNome = "Corrente / Chicote",
        Modo = TentaculoModo.ChicoteArremesso,
        Segmentos = 16,
        Lados = 5,
        Comprimento = 4.4f,
        RaioBase = 0.14f,
        RaioPonta = 0.09f,
        Amplitude = 0.85f,
        Frequencia = 2.8f,
        VoltasCurl = 1.1f,
        RaioCurl = 0.38f,
        InicioCurlFrac = 0.7f,
        BlendPose = 0.90f,
        AlvoRelativo = [2.6f, -1.8f, 0.2f],
        CorBase = [96, 108, 132],
        CorPonta = [210, 222, 240],
        Semitransparente = false,
    };
}

/// <summary>Cadeia avaliada no instante t, separando nós procedurais (azul) de nós em pose/curl (amarelo).</summary>
public sealed record TentaculoCadeia(Vector3[] Pontos, bool[] EhPosePreset, Vector3[] GuiaAlvo);

/// <summary>
/// Motor híbrido de tentáculos estilo Morpha (Ocarina of Time):
/// - Base flexível movida por ondas senoidais procedurais (Procedural sway · nós azuis);
/// - Lunge em direção a uma curva de bote pré-configurada (Preset pose / Target · nós amarelos);
/// - Enrolamento helicoidal na ponta (Curl) mantendo o formato da espiral enquanto a base sustenta e ergue o alvo!
/// </summary>
public static class TentaculoProcedural
{
    public static TentaculoCadeia AvaliarCadeia(TentaculoConfig cfg, float tempoSeg, Vector3? alvoLocal = null)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        int segs = Math.Clamp(cfg.Segmentos, 4, 24);
        float len = Math.Clamp(cfg.Comprimento, 0.5f, 16f);
        float amp = Math.Clamp(cfg.Amplitude, 0f, 3f);
        float freq = Math.Clamp(cfg.Frequencia, 0.1f, 12f);
        float blend = Math.Clamp(cfg.BlendPose, 0f, 1f);
        float inicioCurl = Math.Clamp(cfg.InicioCurlFrac, 0.25f, 0.9f);
        Vector3 alvo = alvoLocal ?? (cfg.AlvoRelativo is { Length: >= 3 } ar
            ? new Vector3(ar[0], ar[1], ar[2])
            : new Vector3(2.2f, -1.5f, 0.7f));

        var pontos = new Vector3[segs + 1];
        var ehPreset = new bool[segs + 1];
        var guia = new Vector3[segs + 1];

        Vector3 flatTarget = new(alvo.X, 0f, alvo.Z);
        Vector3 fwdHoriz = flatTarget.LengthSquared() > 1e-5f ? Vector3.Normalize(flatTarget) : Vector3.UnitX;
        Vector3 sideHoriz = Vector3.Normalize(new Vector3(-fwdHoriz.Z, 0f, fwdHoriz.X));
        float w = tempoSeg * freq * 2f * MathF.PI;

        for (int i = 0; i <= segs; i++)
        {
            float s = i / (float)segs;

            // 1) Balanço procedural (Y negativo = para cima no sistema do PS1)
            float swayX = MathF.Sin(w - s * 3.8f) * amp * MathF.Pow(s, 1.15f);
            float swayZ = MathF.Cos(w * 0.82f - s * 3.1f) * amp * 0.72f * MathF.Pow(s, 1.15f);
            float archY = -MathF.Sin(s * MathF.PI * 0.88f) * len * 0.44f - s * (len * 0.22f);
            Vector3 pSway = sideHoriz * swayX + fwdHoriz * (s * len * 0.48f + swayZ * 0.45f) + new Vector3(0f, archY, 0f);

            // 2) Curva de bote pré-configurada (arco parabólico da base até o alvo)
            float liftPeak = MathF.Sin(s * MathF.PI) * Math.Clamp(len * 0.36f, 0.4f, 1.9f);
            Vector3 pLunge = alvo * s + new Vector3(0f, -liftPeak, 0f);
            guia[i] = pLunge;

            switch (cfg.Modo)
            {
                case TentaculoModo.BalancoProcedural:
                {
                    Vector3 mix = Vector3.Lerp(pSway, pLunge, blend * 0.28f);
                    pontos[i] = mix;
                    ehPreset[i] = false;
                    break;
                }
                case TentaculoModo.BoteAlvo:
                {
                    float u = Math.Clamp((s - 0.08f) / (0.75f - 0.08f), 0f, 1f);
                    float smooth = u * u * (3f - 2f * u);
                    float b = Math.Clamp(blend * smooth, 0f, 1f);
                    pontos[i] = Vector3.Lerp(pSway, pLunge, b);
                    ehPreset[i] = b >= 0.45f;
                    break;
                }
                case TentaculoModo.EnrolarCurl:
                {
                    if (s <= inicioCurl)
                    {
                        float kBase = s / inicioCurl;
                        Vector3 baseOsc = sideHoriz * (MathF.Sin(w - kBase * 2.1f) * amp * 0.28f * kBase);
                        pontos[i] = Vector3.Lerp(pSway, pLunge, blend) + baseOsc * (1f - 0.55f * blend);
                        ehPreset[i] = blend > 0.75f && kBase > 0.7f;
                    }
                    else
                    {
                        float u = (s - inicioCurl) / MathF.Max(0.05f, 1f - inicioCurl);
                        float ang = u * cfg.VoltasCurl * 2f * MathF.PI + w * 0.25f;
                        float rc = Math.Clamp(cfg.RaioCurl, 0.1f, 2.0f) * (1f - 0.28f * u);
                        Vector3 spiral = sideHoriz * (MathF.Cos(ang) * rc)
                                       + fwdHoriz * (MathF.Sin(ang) * rc)
                                       + new Vector3(0f, -u * 0.35f + MathF.Sin(w * 0.6f) * 0.08f, 0f);
                        Vector3 cCenter = Vector3.Lerp(pSway, alvo, blend);
                        pontos[i] = cCenter + spiral;
                        ehPreset[i] = true; // ponta enrolada mantém formato da pose de curl (amarelo)
                    }
                    break;
                }
                case TentaculoModo.ErguerEBalancar:
                {
                    // Base ergue verticalmente enquanto o laço superior mantém o formato e balança
                    float alturaBase = len * 0.72f + MathF.Sin(w * 0.7f) * amp * 0.35f;
                    float swingX = MathF.Sin(w * 1.15f) * amp * 0.9f * MathF.Pow(s, 1.3f);
                    if (s <= inicioCurl)
                    {
                        float k = s / inicioCurl;
                        pontos[i] = new Vector3(swingX * 0.5f, -k * alturaBase, MathF.Cos(w) * amp * 0.3f * k);
                        ehPreset[i] = false;
                    }
                    else
                    {
                        float u = (s - inicioCurl) / MathF.Max(0.05f, 1f - inicioCurl);
                        float ang = u * cfg.VoltasCurl * 2f * MathF.PI;
                        float rc = Math.Clamp(cfg.RaioCurl, 0.12f, 2f);
                        Vector3 topoBase = new(swingX * 0.85f, -alturaBase, MathF.Cos(w) * amp * 0.4f);
                        pontos[i] = topoBase + sideHoriz * (MathF.Cos(ang) * rc) + new Vector3(0f, MathF.Sin(ang) * rc * 0.45f, 0f);
                        ehPreset[i] = true;
                    }
                    break;
                }
                default: // ChicoteArremesso
                {
                    float phaseThrow = (w * 0.45f) % (2f * MathF.PI);
                    float snap = MathF.Sin(phaseThrow);
                    Vector3 arremesso = alvo * (1.25f * s) + sideHoriz * (snap * amp * 1.4f * s)
                                      + new Vector3(0f, -len * 0.52f * MathF.Sin(s * MathF.PI) + snap * 0.45f * s, 0f);
                    pontos[i] = Vector3.Lerp(pSway, arremesso, MathF.Max(0.45f, blend));
                    ehPreset[i] = s > 0.35f;
                    break;
                }
            }
        }

        // Comprimento total suave em todos os modos sem colapsar
        _ = EstabilizarComprimentos(pontos, len / segs);
        return new TentaculoCadeia(pontos, ehPreset, guia);
    }

    private static float EstabilizarComprimentos(Vector3[] pontos, float passoIdeal)
    {
        float total = 0f;
        for (int i = 1; i < pontos.Length; i++)
        {
            Vector3 d = pontos[i] - pontos[i - 1];
            float dist = d.Length();
            if (dist < 1e-4f)
            {
                pontos[i] = pontos[i - 1] + new Vector3(0f, -passoIdeal, 0f);
                total += passoIdeal;
            }
            else
            {
                total += dist;
            }
        }
        return total;
    }

    public static SceneMesh ConstruirMalha(TentaculoConfig cfg, float tempoSeg, string nome = "Tentaculo", Vector3? alvoLocal = null)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        int segs = Math.Clamp(cfg.Segmentos, 4, 24);
        int lados = Math.Clamp(cfg.Lados, 4, 12);
        float rb = Math.Clamp(cfg.RaioBase, 0.02f, 1.5f);
        float rp = Math.Clamp(cfg.RaioPonta, 0.01f, 1.0f);
        byte[] cb = cfg.CorBase is { Length: >= 3 } c0 ? c0 : [70, 155, 255];
        byte[] cp = cfg.CorPonta is { Length: >= 3 } c1 ? c1 : [190, 235, 255];

        TentaculoCadeia chain = AvaliarCadeia(cfg, tempoSeg, alvoLocal);
        Vector3[] pts = chain.Pontos;

        var m = new SceneMesh { Name = nome };
        Vector3 prevNormal = Vector3.UnitZ;

        // Gera anéis ao longo dos nós
        for (int i = 0; i <= segs; i++)
        {
            float s = i / (float)segs;
            float rad = rb + (rp - rb) * s;

            Vector3 tang = i == 0 ? pts[1] - pts[0]
                         : i == segs ? pts[segs] - pts[segs - 1]
                         : pts[i + 1] - pts[i - 1];
            if (tang.LengthSquared() < 1e-8f) tang = -Vector3.UnitY;
            tang = Vector3.Normalize(tang);

            Vector3 side = Vector3.Cross(tang, prevNormal);
            if (side.LengthSquared() < 1e-6f)
            {
                Vector3 upHint = MathF.Abs(tang.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
                side = Vector3.Cross(tang, upHint);
            }
            side = Vector3.Normalize(side);
            Vector3 binorm = Vector3.Normalize(Vector3.Cross(side, tang));
            prevNormal = binorm;

            for (int k = 0; k < lados; k++)
            {
                float a = k * 2f * MathF.PI / lados;
                Vector3 v = pts[i] + side * (MathF.Cos(a) * rad) + binorm * (MathF.Sin(a) * rad);
                m.Positions.Add(v);
            }
        }

        int tipCenterIdx = m.Positions.Count;
        m.Positions.Add(pts[^1]);
        int baseCenterIdx = m.Positions.Count;
        m.Positions.Add(pts[0]);

        static CorCanto MixRgb(byte[] a, byte[] b, float t) => new(
            (byte)Math.Clamp((int)MathF.Round(a[0] + (b[0] - a[0]) * t), 0, 255),
            (byte)Math.Clamp((int)MathF.Round(a[1] + (b[1] - a[1]) * t), 0, 255),
            (byte)Math.Clamp((int)MathF.Round(a[2] + (b[2] - a[2]) * t), 0, 255));

        void AddOutwardTri(int ia, int ib, int ic, Vector3 refCenter, CorCanto ca, CorCanto cb2, CorCanto cc)
        {
            Vector3 pa = m.Positions[ia], pb = m.Positions[ib], pc = m.Positions[ic];
            Vector3 n = Vector3.Cross(pb - pa, pc - pa);
            if (n.LengthSquared() < 1e-12f) return;
            Vector3 mid = (pa + pb + pc) / 3f;
            if (Vector3.Dot(n, mid - refCenter) < 0)
            {
                (ib, ic) = (ic, ib);
                (cb2, cc) = (cc, cb2);
            }
            m.Triangles.Add(new MeshTriangle(ia, ib, ic, ca.R, ca.G, ca.B)
            {
                Cores = new TriangleCores(ca, cb2, cc),
            });
        }

        for (int i = 0; i < segs; i++)
        {
            float s0 = i / (float)segs;
            float s1 = (i + 1) / (float)segs;
            CorCanto col0 = MixRgb(cb, cp, s0);
            CorCanto col1 = MixRgb(cb, cp, s1);
            Vector3 refC = (pts[i] + pts[i + 1]) * 0.5f;
            int r0 = i * lados;
            int r1 = (i + 1) * lados;
            for (int k = 0; k < lados; k++)
            {
                int kn = (k + 1) % lados;
                AddOutwardTri(r0 + k, r1 + k, r1 + kn, refC, col0, col1, col1);
                AddOutwardTri(r0 + k, r1 + kn, r0 + kn, refC, col0, col1, col0);
            }
        }

        // Tampas da base e ponta
        CorCanto cBase = MixRgb(cb, cp, 0f);
        CorCanto cTip = MixRgb(cb, cp, 1f);
        int topRing = segs * lados;
        for (int k = 0; k < lados; k++)
        {
            int kn = (k + 1) % lados;
            AddOutwardTri(baseCenterIdx, kn, k, pts[1], cBase, cBase, cBase);
            AddOutwardTri(tipCenterIdx, topRing + k, topRing + kn, pts[segs - 1], cTip, cTip, cTip);
        }

        return m;
    }
}
