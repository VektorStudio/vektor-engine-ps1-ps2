using System.Text.Json;
using Ps1Engine.Core.Filme3d;

namespace Ps1Engine.Core.Ps2.Captura;

/// <summary>
/// Mescla uma tomada de corpo (<c>.psmov3d</c> ou <c>.skel32</c>) com uma tomada de close <b>ADR Facial &amp; Voz</b>
/// (<c>.psmov3d</c> gravado a ~50 cm do rosto), substituindo as 52 feições, o olhar pela íris e o áudio WAV
/// pela captura de alta precisão — exatamente como estúdios AAA combinam mocap corporal e ADR/facial em close.
/// </summary>
public static class AdrMescla
{
    public static int Mesclar(string caminhoCorpo, string caminhoAdr, string caminhoSaida, float deslocamentoSeg = 0f)
    {
        Psmov3d corpo = Path.GetExtension(caminhoCorpo).Equals(".skel32", StringComparison.OrdinalIgnoreCase)
            ? Psmov3d.LerSkel32(caminhoCorpo)
            : Psmov3d.Ler(caminhoCorpo);
        Psmov3d adr = Psmov3d.Ler(caminhoAdr);

        var quadrosAdr = adr.Quadros.Where(q => q.Feicoes != null && q.Feicoes.Length > 0).ToList();
        if (quadrosAdr.Count == 0)
            throw new InvalidDataException("A tomada ADR não contém feições faciais.");

        var nomes = adr.Nomes.Count > 0 ? adr.Nomes : Filme3dAssar.Feicoes52;
        int nFeic = nomes.Count;
        var mesclados = new List<QuadroFilme3d>(corpo.Quadros.Count);

        foreach (QuadroFilme3d q in corpo.Quadros)
        {
            float tAlvo = q.T - deslocamentoSeg;
            var (feic, olhar) = Amostrar(quadrosAdr, tAlvo, nFeic);
            mesclados.Add(q with { Feicoes = feic, Olhar = olhar });
        }

        // Usa o áudio de close (ADR) se existir; senão preserva o áudio da tomada de corpo.
        byte[]? wav = null;
        int taxaAudio = corpo.TaxaAudio;
        Psmov3d fonteAudio = adr.AudioBytes > 0 ? adr : corpo;
        if (fonteAudio.AudioBytes > 0)
        {
            using var ms = new MemoryStream();
            fonteAudio.CopiarAudio(ms);
            wav = ms.ToArray();
            taxaAudio = fonteAudio.TaxaAudio;
        }

        string json = JsonSerializer.Serialize(new
        {
            nome = Path.GetFileNameWithoutExtension(caminhoSaida),
            origem = "mescla_adr_facial",
            corpo = Path.GetFileName(caminhoCorpo),
            adr = Path.GetFileName(caminhoAdr),
            deslocamento_s = deslocamentoSeg,
        });

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(caminhoSaida))!);
        Psmov3d.Gravar(caminhoSaida, taxaAudio, corpo.Fps > 0 ? corpo.Fps : 30, corpo.ModoCamera, nomes, json, mesclados, wav);
        return mesclados.Count;
    }

    private static (float[] Feicoes, float[] Olhar) Amostrar(List<QuadroFilme3d> adr, float t, int nFeic)
    {
        if (t <= adr[0].T) return (Copiar(adr[0].Feicoes!, nFeic), Copiar(adr[0].Olhar, 4));
        if (t >= adr[^1].T) return (Copiar(adr[^1].Feicoes!, nFeic), Copiar(adr[^1].Olhar, 4));

        int hi = 1;
        while (hi < adr.Count - 1 && adr[hi].T < t) hi++;
        QuadroFilme3d a = adr[hi - 1];
        QuadroFilme3d b = adr[hi];
        float span = b.T - a.T;
        float k = span > 1e-6f ? Math.Clamp((t - a.T) / span, 0f, 1f) : 0f;

        var f = new float[nFeic];
        for (int i = 0; i < nFeic; i++)
        {
            float va = i < a.Feicoes!.Length && float.IsFinite(a.Feicoes[i]) ? a.Feicoes[i] : 0f;
            float vb = i < b.Feicoes!.Length && float.IsFinite(b.Feicoes[i]) ? b.Feicoes[i] : 0f;
            f[i] = va + (vb - va) * k;
        }
        var o = new float[4];
        for (int i = 0; i < 4; i++)
        {
            float va = i < a.Olhar.Length && float.IsFinite(a.Olhar[i]) ? a.Olhar[i] : 0f;
            float vb = i < b.Olhar.Length && float.IsFinite(b.Olhar[i]) ? b.Olhar[i] : 0f;
            o[i] = va + (vb - va) * k;
        }
        return (f, o);
    }

    private static float[] Copiar(float[]? src, int n)
    {
        var r = new float[n];
        if (src == null) return r;
        int lim = Math.Min(src.Length, n);
        for (int i = 0; i < lim; i++) r[i] = float.IsFinite(src[i]) ? src[i] : 0f;
        return r;
    }
}
