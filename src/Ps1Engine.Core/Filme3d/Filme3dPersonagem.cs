using System.Numerics;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Captura;

namespace Ps1Engine.Core.Filme3d;

/// <summary>
/// O filme no personagem (item 54c): para cada quadro, as matrizes de todos os ossos (espaço de ligação → jogo, como os
/// clipes do PS2 e o <c>pose_ao_vivo.bin</c>), com o corpo, os dedos e a mandíbula; e o peso de cada alvo de morph do
/// rosto (0 a 255).
/// </summary>
public sealed record Filme3dNoPersonagem(List<Matrix4x4[]> Matrizes, IReadOnlyList<string> Morphs, List<byte[]> Pesos, int Dedos, int Mandibula, List<string> Avisos);

/// <summary>
/// Põe o filme assado no personagem: o corpo pelo mesmo caminho da pose ao vivo (<see cref="Ps2PoseAoVivo"/>, os ossos
/// achados pelo nome), os dedos pelo Hand Landmarker (só se o personagem tem os ossos dos dedos), a mandíbula pela feição
/// <c>jawOpen</c> (o mesmo giro do lip-sync, <see cref="LipSync.MandibulaGraus"/> na abertura toda, em volta do X na
/// junta, como o <c>Boca_Girar</c> do jogo) e as 52 feições nos alvos de morph pelo nome (<see cref="PesoDoMorph"/>).
/// </summary>
public static class Filme3dPersonagem
{
    /// <summary>
    /// As expressões do editor de personagem (item 53e, <c>Expressoes.Prontas</c>) e os nomes curtos do lip-sync, pelas
    /// feições do padrão do ARKit que o Face Landmarker dá. A conta é a média dos dois lados (a expressão do editor é
    /// simétrica); "surpresa" é o maior entre a sobrancelha de dentro e os olhos arregalados. Um alvo com o nome de uma
    /// feição (ex.: "jawOpen", como os personagens feitos para o ARKit) recebe a feição direto.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> Expressoes = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["bocaaberta"] = ["jawOpen"],
        ["bocaa"] = ["jawOpen"],
        ["sorriso"] = ["mouthSmileLeft", "mouthSmileRight"],
        ["bravo"] = ["browDownLeft", "browDownRight"],
        ["olhosfechados"] = ["eyeBlinkLeft", "eyeBlinkRight"],
        ["piscar"] = ["eyeBlinkLeft", "eyeBlinkRight"],
    };

    private static string Chave(string s) => new([.. Ps2Personagem.NomeSimples(s).Where(char.IsLetterOrDigit)]);

    /// <summary>O peso (0 a 1) do alvo de morph <paramref name="morph"/> pelas feições (o valor de cada uma pelo nome, NaN = sem medida); NaN se nenhuma feição serve.</summary>
    public static float PesoDoMorph(string morph, Func<string, float> feicao)
    {
        string k = Chave(morph);
        foreach (string n in Filme3dAssar.Feicoes52)
            if (Chave(n) == k) return Limpo(feicao(n));
        if (k == "surpresa")
        {
            float a = Limpo(feicao("browInnerUp")), b = Media(feicao, ["eyeWideLeft", "eyeWideRight"]);
            return float.IsNaN(a) ? b : float.IsNaN(b) ? a : MathF.Max(a, b);
        }
        return Expressoes.TryGetValue(k, out string[]? fs) ? Media(feicao, fs) : float.NaN;
    }

    private static float Limpo(float v) => float.IsNaN(v) ? float.NaN : Math.Clamp(v, 0f, 1f);

    private static float Media(Func<string, float> feicao, string[] nomes)
    {
        float s = 0;
        int n = 0;
        foreach (string x in nomes)
        {
            float v = feicao(x);
            if (float.IsNaN(v)) continue;
            s += Math.Clamp(v, 0f, 1f);
            n++;
        }
        return n == 0 ? float.NaN : s / n;
    }

    /// <summary>O osso da mandíbula pelo nome (o mesmo que o jogo procura: "mandib", "queixo" ou "jaw"); -1 = não tem.</summary>
    public static int OssoDaMandibula(IReadOnlyList<string> nomes)
    {
        for (int b = 0; b < nomes.Count; b++)
        {
            string s = Ps2Personagem.NomeSimples(nomes[b]);
            if (s.Contains("mandib", StringComparison.Ordinal) || s.Contains("queixo", StringComparison.Ordinal) || s.Contains("jaw", StringComparison.Ordinal)) return b;
        }
        return -1;
    }

    /// <summary>
    /// Gira o osso <paramref name="osso"/> e os que descendem dele em volta do X, na junta (no espaço de ligação): a mesma
    /// conta do <c>Boca_Girar</c> do jogo (M = M · T(j) Rx(rad) T(−j), na forma de colunas).
    /// </summary>
    public static void GirarOsso(Matrix4x4[] m, int[] pais, Vector3 juntaLigacao, int osso, float rad)
    {
        if (osso < 0 || osso >= m.Length || rad == 0) return;
        Matrix4x4 g = Matrix4x4.CreateTranslation(-juntaLigacao) * Matrix4x4.CreateRotationX(rad) * Matrix4x4.CreateTranslation(juntaLigacao);
        for (int b = 0; b < m.Length; b++)
        {
            int x = b;
            for (int guarda = 0; x >= 0 && guarda < 256 && x != osso; guarda++) x = pais[x];
            if (x == osso) m[b] = g * m[b];
        }
    }

    /// <summary>O filme no personagem do PS2 (a pose pelo esqueleto dele e os nomes dos alvos de morph dele).</summary>
    public static Filme3dNoPersonagem Aplicar(Filme3dAssado a, Filme3dDef f, Ps2PoseAoVivo pose, IReadOnlyList<string> morphs)
    {
        var avisos = new List<string>();
        Ps2PersRepouso r = pose.Esqueleto;
        int jaw = OssoDaMandibula(r.Nomes);
        Vector3 jawLigacao = Vector3.Zero;
        if (jaw >= 0 && Matrix4x4.Invert(r.Matrizes[jaw], out Matrix4x4 inv)) jawLigacao = Vector3.Transform(r.Juntas[jaw], inv);
        int iJaw = a.Nomes.ToList().IndexOf("jawOpen");
        if (f.Rosto && jaw < 0 && morphs.Count == 0) avisos.Add("o personagem não tem a mandíbula nem alvos de morph: o rosto não aparece no jogo.");
        if (f.Maos && pose.Dedos == 0) avisos.Add("o personagem não tem os ossos dos dedos (LeftHandIndex1, Indicador1E...): os dedos não aparecem no jogo.");
        var mats = new List<Matrix4x4[]>(a.Quadros.Count);
        var pesos = new List<byte[]>(a.Quadros.Count);
        var nomes = a.Nomes;
        int semCorpo = 0;
        foreach (QuadroAssado q in a.Quadros)
        {
            Matrix4x4[] m;
            if (f.Corpo && q.Corpo != null) m = pose.Pose(q.Corpo, q.Vis, f.Maos ? q.MaoE : null, f.Maos ? q.MaoD : null);
            else
            {
                m = pose.Repouso();
                if (f.Corpo) semCorpo++;
            }
            float Fe(string nome)
            {
                if (q.Feicoes == null) return float.NaN;
                for (int i = 0; i < nomes.Count; i++)
                    if (nomes[i] == nome) return i < q.Feicoes.Length ? q.Feicoes[i] : float.NaN;
                return float.NaN;
            }
            if (f.Rosto && jaw >= 0 && iJaw >= 0 && q.Feicoes != null && !float.IsNaN(q.Feicoes[iJaw]))
            {
                // a abertura em 0..63 (o passo do lip-sync) e o giro dela, como o Boca_GiroRad do jogo
                int ab = (int)MathF.Round(Math.Clamp(q.Feicoes[iJaw], 0f, 1f) * LipSync.AberturaMax);
                GirarOsso(m, r.Pais, jawLigacao, jaw, ab * (LipSync.MandibulaGraus * MathF.PI / 180f) / LipSync.AberturaMax);
            }
            var p = new byte[morphs.Count];
            if (f.Rosto)
                for (int k = 0; k < morphs.Count; k++)
                {
                    float w = PesoDoMorph(morphs[k], Fe);
                    p[k] = float.IsNaN(w) ? (byte)0 : (byte)MathF.Round(w * 255f);
                }
            mats.Add(m);
            pesos.Add(p);
        }
        if (semCorpo > 0) avisos.Add($"{semCorpo} quadro(s) sem o corpo: o personagem fica na pose de repouso neles.");
        if (f.Rosto && morphs.Count > 0 && morphs.All(x => float.IsNaN(PesoDoMorph(x, _ => 0f))))
            avisos.Add($"nenhum alvo de morph do personagem ({string.Join(", ", morphs)}) tem o nome de uma feição ou de uma expressão do editor: só a mandíbula mexe.");
        return new Filme3dNoPersonagem(mats, morphs, pesos, pose.Dedos, jaw, avisos);
    }
}
