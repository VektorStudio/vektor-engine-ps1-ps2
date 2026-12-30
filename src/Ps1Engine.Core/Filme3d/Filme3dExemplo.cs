using System.Globalization;
using System.Numerics;
using Ps1Engine.Core.Ps2.Captura;

namespace Ps1Engine.Core.Filme3d;

/// <summary>
/// Uma tomada sintética no formato do app (o <c>ps1cli filme3d exemplo</c> e os testes): uma pessoa de 1,70 m marchando
/// no lugar e acenando com a mão direita, falando em dois trechos (a boca e o som), piscando, com os dedos fechando e
/// abrindo, filmada por um celular com ARCore que dá a volta nela (de −20° a +20°, a 2,5 m, a 1,4 m do chão), a 30
/// quadros por segundo com o áudio a 48.000 Hz e a imagem girada 90° (o sensor deitado, como no Galaxy A52s).
/// <para>
/// Os pontos são gravados como o app grava (a origem no quadril, a imagem em pé, Y para cima, +Z saindo da tela) e a pose
/// do celular como o ARCore dá (a câmera física): Q_cam = R_em_pé · Rz(−rotação). Não é uma medida de ninguém: é o
/// movimento que os testes sabem conferir (o ator parado no mundo enquanto a câmera gira).
/// </para>
/// </summary>
public static class Filme3dExemplo
{
    public const int Taxa = 48000, Fps = 30, Rotacao = 90;
    public const float Altura = 1.70f, DistanciaCamera = 2.5f, AlturaCamera = 1.4f, AlturaQuadril = 0.9f;

    /// <summary>Os trechos com fala (s).</summary>
    public static readonly (double Ini, double Fim)[] Falas = [(0.5, 1.5), (2.5, 3.5)];

    /// <summary>A pose de repouso (metros, a origem no quadril, +X a esquerda da pessoa, Y para cima, olhando +Z).</summary>
    public static Vector3[] Repouso()
    {
        var p = new Vector3[32];
        p[0] = new(0, 0, 0);
        p[1] = new(0, 0.17f, 0);
        p[2] = new(0, 0.34f, 0);
        p[3] = new(0, 0.50f, 0);
        p[26] = new(0, 0.68f, 0);
        p[27] = new(0, 0.70f, 0.10f);
        for (int lado = 0; lado < 2; lado++)
        {
            float s = lado == 0 ? 1 : -1;
            int o = lado == 0 ? 0 : 7;
            p[4 + o] = new(0.09f * s, 0.50f, 0);
            p[5 + o] = new(0.18f * s, 0.50f, 0);
            p[6 + o] = new(0.20f * s, 0.22f, 0);
            p[7 + o] = new(0.21f * s, -0.03f, 0);
            p[8 + o] = new(0.215f * s, -0.08f, 0.01f);
            p[9 + o] = new(0.22f * s, -0.13f, 0.02f);
            p[10 + o] = new(0.20f * s, -0.07f, 0.05f);
            int h = lado == 0 ? 18 : 22;
            p[h] = new(0.09f * s, 0, 0);
            p[h + 1] = new(0.09f * s, -0.43f, 0.01f);
            p[h + 2] = new(0.09f * s, -0.83f, -0.02f);
            p[h + 3] = new(0.09f * s, -0.90f, 0.12f);
            p[lado == 0 ? 28 : 30] = new(0.03f * s, 0.73f, 0.08f);
            p[lado == 0 ? 29 : 31] = new(0.07f * s, 0.68f, 0);
        }
        return p;
    }

    /// <summary>A pose no tempo t (no espaço do ator, a origem no quadril).</summary>
    public static Vector3[] Pose(double t)
    {
        Vector3[] p = Repouso();
        // a marcha no lugar: um joelho sobe de cada vez (um ciclo a cada 1,2 s)
        double fase = Math.Sin(2 * Math.PI * t / 1.2);
        for (int lado = 0; lado < 2; lado++)
        {
            float sobe = (float)Math.Max(0, lado == 0 ? fase : -fase) * 0.12f;
            int h = lado == 0 ? 18 : 22;
            p[h + 1] += new Vector3(0, sobe, sobe * 0.8f);
            p[h + 2] += new Vector3(0, sobe, 0);
            p[h + 3] += new Vector3(0, sobe, 0);
        }
        // o aceno da mão direita: o braço sobe e o antebraço vai de um lado ao outro
        float a = (float)(0.6 * Math.Sin(2 * Math.PI * t / 0.8));
        p[13] = p[12] + new Vector3(-0.25f, 0.10f, 0.05f);
        Vector3 ante = new(-0.25f * MathF.Sin(a), 0.25f * MathF.Cos(a), 0.03f);
        p[14] = p[13] + ante;
        p[15] = p[14] + ante * 0.2f;
        p[16] = p[14] + ante * 0.4f;
        p[17] = p[14] + new Vector3(0.02f, 0.04f, 0.04f);
        return p;
    }

    /// <summary>Os 21 pontos de uma mão aberta pendurada (a origem no meio da mão), com os dedos fechados pela fração <paramref name="fecha"/>.</summary>
    public static Vector3[] Mao(float fecha, float lado)
    {
        var m = new Vector3[21];
        m[0] = new(0, 0.05f, 0);
        float[] xs = [0.035f, 0.02f, 0.005f, -0.01f, -0.025f];
        for (int d = 0; d < 5; d++)
        {
            Vector3 base0 = d == 0 ? new Vector3(0.025f * lado, 0.03f, 0.015f) : new Vector3(xs[d] * lado, 0.0f, 0);
            Vector3 dir = d == 0 ? Vector3.Normalize(new Vector3(0.5f * lado, -0.5f, 0.7f)) : -Vector3.UnitY;
            Vector3 cur = base0;
            m[Ps2PoseAoVivo.BaseDoDedo[d]] = cur;
            for (int k = 1; k <= 3; k++)
            {
                // cada falange dobra para a frente (+Z, a palma) pela fração do fechar
                float ang = fecha * 1.2f * k / 3f;
                Vector3 dk = Vector3.Normalize(dir * MathF.Cos(ang) + Vector3.UnitZ * MathF.Sin(ang));
                cur += dk * (d == 0 ? 0.03f : 0.025f);
                m[Ps2PoseAoVivo.BaseDoDedo[d] + k] = cur;
            }
        }
        return m;
    }

    /// <summary>Se há fala no tempo t.</summary>
    public static bool Fala(double t) => Falas.Any(f => t >= f.Ini && t < f.Fim);

    /// <summary>A câmera do celular no tempo t: a posição no mundo do ARCore e o giro da imagem em pé (o ator no quadril em (0, 0,9, 0)).</summary>
    public static (Vector3 Pos, Quaternion EmPe) Camera(double t, double segundos)
    {
        float ang = (float)((-20 + 40 * t / Math.Max(segundos, 1e-6)) * Math.PI / 180);
        Vector3 pos = new(DistanciaCamera * MathF.Sin(ang), AlturaCamera, DistanciaCamera * MathF.Cos(ang));
        Vector3 quadril = new(0, AlturaQuadril, 0);
        Vector3 z = Vector3.Normalize(pos - quadril); // a câmera olha para −Z
        Vector3 x = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, z));
        Vector3 y = Vector3.Cross(z, x);
        var m = new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1);
        return (pos, Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(m)));
    }

    /// <summary>
    /// 31/10 (DT-334): a lente do sensor da tomada que anda (o "lente" do JSON, como o ARCore dá: a imagem deitada de
    /// 1920x1080, o centro fora do meio de propósito) e a mesma lente na imagem em pé (girada 90° no sentido do relógio).
    /// </summary>
    public const double LenteFx = 1450, LenteFy = 1450, LenteCx = 955, LenteCy = 545, SensorLargura = 1920, SensorAltura = 1080;

    /// <summary>Onde o quadril do ator está no mundo no tempo t, andando <paramref name="andaM"/> metros em +X no corte inteiro.</summary>
    public static Vector3 QuadrilNoMundo(double t, double segundos, float andaM) =>
        new((float)(andaM * Math.Clamp(t / Math.Max(segundos, 1e-6), 0, 1)), AlturaQuadril, 0);

    /// <summary>
    /// Grava a tomada sintética de <paramref name="segundos"/> segundos. Com <paramref name="andaM"/> &gt; 0 (DT-334), o
    /// ator anda essa distância de lado (em +X do mundo) enquanto a câmera gira em volta do ponto de partida, e a tomada
    /// leva a lente e os 32 pontos na imagem em pé (a projeção exata pela lente), como o app novo grava.
    /// </summary>
    public static void Gravar(string arquivo, double segundos = 4.0, float andaM = 0)
    {
        int n = (int)Math.Floor(segundos * Fps) + 1;
        string[] nomes = Filme3dAssar.Feicoes52;
        var quadros = new List<QuadroFilme3d>(n);
        Quaternion rzMenos = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -Rotacao * MathF.PI / 180f);
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Fps;
            long amostra = (long)Math.Round(t * Taxa);
            var (cpos, emPe) = Camera(t, segundos);
            Quaternion inv = Quaternion.Inverse(emPe);
            Vector3[] p = Pose(t);
            var corpo = p.Select(x => (Vector3.Transform(x, inv), 1f)).ToArray();
            var fe = new float[nomes.Length];
            for (int k = 0; k < fe.Length; k++) fe[k] = 0.02f;
            float boca = Fala(t) ? (float)(0.5 + 0.5 * Math.Sin(2 * Math.PI * 4 * t)) : 0f;
            fe[Array.IndexOf(nomes, "jawOpen")] = boca;
            float piscar = t % 2.0 is var r && r > 1.9 ? 1f : 0f;
            fe[Array.IndexOf(nomes, "eyeBlinkLeft")] = piscar;
            fe[Array.IndexOf(nomes, "eyeBlinkRight")] = piscar;
            float sorriso = (float)Math.Clamp(t / segundos, 0, 1);
            fe[Array.IndexOf(nomes, "mouthSmileLeft")] = sorriso;
            fe[Array.IndexOf(nomes, "mouthSmileRight")] = sorriso;
            float fecha = (float)(0.5 + 0.5 * Math.Sin(2 * Math.PI * t / 2));
            Vector3[] me = [.. Mao(fecha, 1).Select(x => Vector3.Transform(x, inv))];
            Vector3[] md = [.. Mao(1 - fecha, -1).Select(x => Vector3.Transform(x, inv))];
            Quaternion qcam = Quaternion.Normalize(emPe * rzMenos);
            (float, float, float)[]? img = null;
            if (andaM > 0)
            {
                // a projeção pela lente em pé: o ponto no espaço da câmera (x à direita, y para baixo, z para a frente)
                Vector3 quadril = QuadrilNoMundo(t, segundos, andaM);
                img = new (float, float, float)[32];
                for (int k = 0; k < 32; k++)
                {
                    Vector3 v = Vector3.Transform(quadril + p[k] - cpos, inv);
                    double x = v.X / -v.Z, y = -v.Y / -v.Z;
                    img[k] = ((float)((LenteFy * x + (SensorAltura - LenteCy)) / SensorAltura), (float)((LenteFx * y + LenteCx) / SensorLargura), 1f);
                }
            }
            quadros.Add(new QuadroFilme3d(amostra, (float)t, corpo, fe, [0.5f, 0.5f, 0.5f, 0.5f], me, md, (cpos, qcam), img));
        }
        string lente = andaM > 0
            ? string.Create(CultureInfo.InvariantCulture, $",\"lente\":{{\"fx\":{LenteFx},\"fy\":{LenteFy},\"cx\":{LenteCx},\"cy\":{LenteCy},\"largura\":{SensorLargura},\"altura\":{SensorAltura}}}")
            : "";
        string toma = string.Create(CultureInfo.InvariantCulture,
            $"{{\"nome\":\"exemplo\",\"aparelho\":\"sintetico\",\"altura_ator_m\":{Altura},\"rotacao_graus\":{Rotacao},\"relogio\":\"monotonico\",\"camera\":\"arcore\"{lente}}}");
        // o som: as falas com a voz de 140 Hz e os harmônicos (o envelope da boca), silêncio fora delas
        int am = (int)Math.Round(segundos * Taxa) + 1;
        var pcm = new short[am];
        for (int i = 0; i < am; i++)
        {
            double t = (double)i / Taxa;
            if (!Fala(t)) continue;
            double env = 0.5 + 0.5 * Math.Sin(2 * Math.PI * 4 * t);
            double v = 0;
            for (int h = 1; h <= 6; h++) v += Math.Sin(2 * Math.PI * 140 * h * t) / h;
            pcm[i] = (short)Math.Clamp(v * env * 6000, short.MinValue, short.MaxValue);
        }
        Psmov3d.Gravar(arquivo, Taxa, Fps, Psmov3d.CameraArCore, nomes, toma, quadros, Filme3dExportar.Wav(pcm, Taxa));
    }

    /// <summary>
    /// 31/10 (item B da captura): os 32 pontos de um andar no lugar no tempo t, como o .SKEL32 do app (a ordem do
    /// <c>Esqueleto32.deMediaPipe</c>, metros, a origem no quadril, o Y para cima, a esquerda do ator em +X, olhando +Z):
    /// 1 passada por segundo, as pernas em contrafase com o joelho dobrando na volta e os braços ao contrário das pernas.
    /// Não é uma medida de ninguém: é o movimento que os testes e o gate sabem conferir (o laço e os passos).
    /// </summary>
    public static Vector3[] AndarSkel32(double t)
    {
        var p = new Vector3[32];
        float fase = (float)(2 * Math.PI * t);
        p[0] = Vector3.Zero;
        p[1] = new(0, 0.17f, 0);
        p[2] = new(0, 0.33f, 0);
        p[3] = new(0, 0.5f, 0);
        foreach (int lado in (int[])[0, 1])
        {
            float s = lado == 0 ? 1 : -1; // a esquerda em +X
            int b = lado == 0 ? 4 : 11, l = lado == 0 ? 18 : 22;
            float braco = -0.3f * MathF.Sin(fase + (lado == 0 ? 0 : MathF.PI)); // o braço vai ao contrário da perna
            p[b] = new(0.1f * s, 0.5f, 0);
            p[b + 1] = new(0.2f * s, 0.48f, 0);
            p[b + 2] = p[b + 1] + 0.28f * new Vector3(0, -MathF.Cos(braco), MathF.Sin(braco));
            p[b + 3] = p[b + 2] + 0.25f * new Vector3(0, -MathF.Cos(braco), MathF.Sin(braco));
            p[b + 4] = p[b + 3] + new Vector3(0, -0.05f, 0);
            p[b + 5] = p[b + 3] + new Vector3(0, -0.1f, 0.02f);
            p[b + 6] = p[b + 3] + new Vector3(0, -0.05f, 0.04f);
            float a = 0.4f * MathF.Sin(fase + (lado == 0 ? 0 : MathF.PI));
            float dobra = 0.5f * MathF.Max(0, MathF.Cos(fase + (lado == 0 ? 0 : MathF.PI))); // o joelho dobra na volta da perna
            p[l] = new(0.1f * s, 0, 0);
            p[l + 1] = p[l] + 0.45f * new Vector3(0, -MathF.Cos(a), MathF.Sin(a));
            p[l + 2] = p[l + 1] + 0.43f * new Vector3(0, -MathF.Cos(a - dobra), MathF.Sin(a - dobra));
            p[l + 3] = p[l + 2] + new Vector3(0, -0.04f, 0.15f);
        }
        p[26] = new(0, 0.65f, 0);
        p[27] = new(0, 0.65f, 0.1f);
        p[28] = new(0.03f, 0.68f, 0.08f);
        p[29] = new(0.07f, 0.65f, 0);
        p[30] = new(-0.03f, 0.68f, 0.08f);
        p[31] = new(-0.07f, 0.65f, 0);
        return p;
    }

    /// <summary>Grava o andar sintético num .SKEL32 como o app (o <c>Skel32.gravar</c> do <c>Esqueleto32.kt</c>).</summary>
    public static void GravarSkel32(string arquivo, double segundos, int fps = 30)
    {
        int n = (int)Math.Round(segundos * fps) + 1;
        using var w = new BinaryWriter(File.Create(arquivo));
        w.Write("SK32"u8);
        w.Write(1);
        w.Write(n);
        w.Write(32);
        w.Write(fps);
        w.Write(new byte[12]);
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / fps;
            w.Write((float)t);
            foreach (Vector3 v in AndarSkel32(t))
            {
                w.Write(v.X);
                w.Write(v.Y);
                w.Write(v.Z);
                w.Write(1f);
            }
        }
    }
}
