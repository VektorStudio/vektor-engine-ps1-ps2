using System.Numerics;
using System.Text.Json;
using Ps1Engine.Core.Filme3d;

namespace Ps1Engine.Core.Ps2.Captura;

/// <summary>Uma câmera individual pronta para fusão 3D multi-ângulo.</summary>
public sealed record AmostraCamera(string CameraId, Vector3[] Pontos, float[] Vis);

/// <summary>Resultado da fusão 3D de 1 ou mais celulares no mesmo instante.</summary>
public sealed record QuadroFundido(float T, Vector3[] Pontos, float[] Vis, int CamerasUsadas);

/// <summary>
/// Fusão 3D multi-câmera (2–4 celulares comuns na mesma rede Wi-Fi):
/// alinha o eixo horizontal (yaw em torno de Y) de cada câmera secundária usando o vetor dos ombros e quadris
/// em relação à câmera principal (<c>cam1</c>) e calcula a média ponderada por confiança (<c>vis²</c>) de cada junta,
/// eliminando oclusões e reduzindo ruído de profundidade sem exigir equipamentos OptiTrack/Vicon.
/// </summary>
public static class MultiCameraFusao
{
    public const float VisMinima = 0.25f;

    /// <summary>Calcula o ângulo yaw (radianos, em torno de Y) que gira <paramref name="alvo"/> para alinhar com <paramref name="referencia"/>.</summary>
    public static float AlinharYaw(Vector3[] referencia, float[] visRef, Vector3[] alvo, float[] visAlvo)
    {
        double somaSeno = 0, somaCos = 0;
        int pares = 0;

        void SomarPar(int e, int d)
        {
            if (e >= 32 || d >= 32) return;
            if (visRef[e] < VisMinima || visRef[d] < VisMinima || visAlvo[e] < VisMinima || visAlvo[d] < VisMinima) return;
            Vector2 vr = new(referencia[e].X - referencia[d].X, referencia[e].Z - referencia[d].Z);
            Vector2 va = new(alvo[e].X - alvo[d].X, alvo[e].Z - alvo[d].Z);
            if (vr.LengthSquared() < 1e-4f || va.LengthSquared() < 1e-4f) return;
            double angRef = Math.Atan2(vr.Y, vr.X);
            double angAlvo = Math.Atan2(va.Y, va.X);
            double diff = angRef - angAlvo;
            somaSeno += Math.Sin(diff);
            somaCos += Math.Cos(diff);
            pares++;
        }

        // Ombros (5 esquerdo, 12 direito) e quadris (18 esquerdo, 22 direito)
        SomarPar(5, 12);
        SomarPar(18, 22);
        return pares == 0 ? 0f : (float)Math.Atan2(somaSeno, somaCos);
    }

    /// <summary>Gira um vetor em torno do eixo vertical Y por <paramref name="yawRad"/> radianos.</summary>
    public static Vector3 GirarYaw(Vector3 v, float yawRad)
    {
        float c = MathF.Cos(yawRad);
        float s = MathF.Sin(yawRad);
        // Alinha atan2(z, x) de va para vr: x' = x*cos - z*sin, z' = x*sin + z*cos
        return new Vector3(v.X * c - v.Z * s, v.Y, v.X * s + v.Z * c);
    }

    /// <summary>Funde 1 ou mais esqueletos de 32 pontos ponderando pela visibilidade ao quadrado (<c>vis²</c>).</summary>
    public static QuadroFundido FundirQuadros(float t, IReadOnlyList<AmostraCamera> cameras)
    {
        if (cameras.Count == 0) throw new ArgumentException("Nenhuma câmera informada.", nameof(cameras));
        if (cameras.Count == 1)
            return new QuadroFundido(t, [.. cameras[0].Pontos], [.. cameras[0].Vis], 1);

        // Prefere "cam1" como referência global; caso ausente, usa a primeira câmera
        int idxRef = 0;
        for (int i = 0; i < cameras.Count; i++)
            if (string.Equals(cameras[i].CameraId, "cam1", StringComparison.OrdinalIgnoreCase)) { idxRef = i; break; }

        AmostraCamera refCam = cameras[idxRef];
        var yaws = new float[cameras.Count];
        for (int i = 0; i < cameras.Count; i++)
            yaws[i] = i == idxRef ? 0f : AlinharYaw(refCam.Pontos, refCam.Vis, cameras[i].Pontos, cameras[i].Vis);

        var pontos = new Vector3[32];
        var vis = new float[32];

        for (int j = 0; j < 32; j++)
        {
            Vector3 somaP = Vector3.Zero;
            float somaW = 0f;
            float maxVis = 0f;

            for (int c = 0; c < cameras.Count; c++)
            {
                float v = cameras[c].Vis[j];
                if (v < VisMinima) continue;
                Vector3 p = c == idxRef ? cameras[c].Pontos[j] : GirarYaw(cameras[c].Pontos[j], yaws[c]);
                float w = v * v;
                somaP += p * w;
                somaW += w;
                if (v > maxVis) maxVis = v;
            }

            if (somaW > 0f)
            {
                pontos[j] = somaP / somaW;
                vis[j] = maxVis;
            }
            else
            {
                pontos[j] = refCam.Pontos[j];
                vis[j] = refCam.Vis[j];
            }
        }

        return new QuadroFundido(t, pontos, vis, cameras.Count);
    }

    /// <summary>
    /// Funde offline 2 ou mais arquivos <c>.psmov3d</c> gravados de ângulos diferentes sobre a linha do tempo
    /// do primeiro arquivo, preservando o áudio WAV e a pose ARCore do primeiro celular e escolhendo
    /// mãos/rosto com dados presentes em cada quadro.
    /// </summary>
    public static int FundirArquivosPsmov3d(IReadOnlyList<string> caminhos, string saida)
    {
        if (caminhos.Count < 2) throw new ArgumentException("Informe pelo menos 2 tomadas .psmov3d para fusão.", nameof(caminhos));
        var tomadas = caminhos.Select(Psmov3d.Ler).ToList();
        Psmov3d prim = tomadas[0];
        var quadrosFundidos = new List<QuadroFilme3d>(prim.Quadros.Count);

        for (int i = 0; i < prim.Quadros.Count; i++)
        {
            QuadroFilme3d qp = prim.Quadros[i];
            var amostras = new List<AmostraCamera>(tomadas.Count);
            if (qp.Corpo != null)
                amostras.Add(new AmostraCamera("cam1", [.. qp.Corpo.Select(x => x.P)], [.. qp.Corpo.Select(x => x.Vis)]));

            float[]? feic = qp.Feicoes;
            float[] olhar = qp.Olhar;
            Vector3[]? me = qp.MaoEsquerda;
            Vector3[]? md = qp.MaoDireita;

            for (int c = 1; c < tomadas.Count; c++)
            {
                QuadroFilme3d? qc = MaisProximo(tomadas[c].Quadros, qp.T);
                if (qc == null) continue;
                if (qc.Corpo != null)
                    amostras.Add(new AmostraCamera($"cam{c + 1}", [.. qc.Corpo.Select(x => x.P)], [.. qc.Corpo.Select(x => x.Vis)]));
                feic ??= qc.Feicoes;
                if (olhar.Length == 0 && qc.Olhar.Length > 0) olhar = qc.Olhar;
                me ??= qc.MaoEsquerda;
                md ??= qc.MaoDireita;
            }

            (Vector3 P, float Vis)[]? corpoFinal = qp.Corpo;
            if (amostras.Count > 0)
            {
                QuadroFundido f = FundirQuadros(qp.T, amostras);
                corpoFinal = [.. Enumerable.Range(0, 32).Select(j => (f.Pontos[j], f.Vis[j]))];
            }

            quadrosFundidos.Add(qp with { Corpo = corpoFinal, Feicoes = feic, Olhar = olhar, MaoEsquerda = me, MaoDireita = md });
        }

        byte[]? wav = null;
        if (prim.AudioBytes > 0)
        {
            using var ms = new MemoryStream();
            prim.CopiarAudio(ms);
            wav = ms.ToArray();
        }

        string json = JsonSerializer.Serialize(new
        {
            nome = Path.GetFileNameWithoutExtension(saida),
            origem = "fusao_multicamera",
            cameras = tomadas.Count,
            fontes = caminhos.Select(Path.GetFileName).ToArray(),
        });
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(saida))!);
        Psmov3d.Gravar(saida, prim.TaxaAudio, prim.Fps > 0 ? prim.Fps : 30, prim.ModoCamera,
            prim.Nomes.Count > 0 ? prim.Nomes : Filme3dAssar.Feicoes52, json, quadrosFundidos, wav);
        return quadrosFundidos.Count;
    }

    private static QuadroFilme3d? MaisProximo(IReadOnlyList<QuadroFilme3d> lista, float t)
    {
        if (lista.Count == 0) return null;
        QuadroFilme3d melhor = lista[0];
        float dist = Math.Abs(melhor.T - t);
        for (int i = 1; i < lista.Count; i++)
        {
            float d = Math.Abs(lista[i].T - t);
            if (d < dist) { dist = d; melhor = lista[i]; }
            else if (lista[i].T > t) break;
        }
        return melhor;
    }
}

/// <summary>
/// Receptor ao vivo multi-câmera: recebe pacotes UDP de vários celulares (<c>cam1</c>, <c>cam2</c>, <c>cam3</c>…),
/// descarta câmeras inativas (&gt; 1,5 s) e emite o esqueleto 3D fundido em tempo real.
/// </summary>
public sealed class ReceptorMultiCamera
{
    private readonly Dictionary<string, (QuadroPrevia Q, long RecebidoMs)> _ultimos = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _trava = new();
    private readonly TimeSpan _timeout;

    public event Action<QuadroFundido>? QuadroFundido;

    public int CamerasAtivas
    {
        get
        {
            lock (_trava) return _ultimos.Count;
        }
    }

    public ReceptorMultiCamera(TimeSpan? timeout = null) => _timeout = timeout ?? TimeSpan.FromMilliseconds(1500);

    public QuadroFundido Processar(QuadroPrevia q)
    {
        long agora = Environment.TickCount64;
        string id = string.IsNullOrWhiteSpace(q.CameraId) ? "cam1" : q.CameraId;
        List<AmostraCamera> ativas;
        lock (_trava)
        {
            _ultimos[id] = (q, agora);
            long limite = agora - (long)_timeout.TotalMilliseconds;
            foreach (string velho in _ultimos.Where(kv => kv.Value.RecebidoMs < limite).Select(kv => kv.Key).ToList())
                _ultimos.Remove(velho);
            ativas = [.. _ultimos.Select(kv => new AmostraCamera(kv.Key, kv.Value.Q.Pontos, kv.Value.Q.Vis))];
        }
        QuadroFundido fundido = MultiCameraFusao.FundirQuadros(q.T, ativas);
        QuadroFundido?.Invoke(fundido);
        return fundido;
    }
}
