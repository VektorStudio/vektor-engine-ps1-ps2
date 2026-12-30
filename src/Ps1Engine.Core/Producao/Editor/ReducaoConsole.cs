using System.Numerics;

namespace Ps1Engine.Core.Producao.Editor;

/// <summary>
/// A redução do esqueleto de edição para o console (item 53a): o detalhado fica no Studio; o que vai para o jogo respeita
/// os limites de cada engine.
/// <list type="bullet">
/// <item><b>PS2</b> (<see cref="ParaPs2"/>): até <see cref="MaxOssosPs2"/> ossos (a paleta da VU1) e
/// <see cref="MaxPesosPs2"/> pesos por vértice. Cada osso de edição que não fica volta para o osso que fica mais perto
/// dele (o próprio osso do console, ou o pai): os dedos viram a mão, as falanges somem, a coluna junta.</item>
/// <item><b>PS1</b> (<see cref="PecaPs1"/>): as peças rígidas; cada triângulo vai inteiro para a peça (o osso do
/// console) de maior peso dos 3 cantos.</item>
/// </list>
/// </summary>
public static class ReducaoConsole
{
    /// <summary>O máximo de ossos do personagem no PS2 que a VU1 desenha (o PERS_OSSOS_VU do personagem.h).</summary>
    public const int MaxOssosPs2 = 30;

    /// <summary>O máximo de ossos por vértice no PS2.</summary>
    public const int MaxPesosPs2 = 2;

    /// <summary>
    /// Os ossos de edição que ficam no PS2 no modo "completo" (além dos do console, que as animações mexem), pela ordem de
    /// importância, até somar <see cref="MaxOssosPs2"/>: o pescoço e a mandíbula (o olhar e a boca), as mãos e os pés (os
    /// encaixes), os ombros e o peito.
    /// </summary>
    public static IReadOnlyList<string> ExtrasPs2(FamiliaEdicao f) => f switch
    {
        FamiliaEdicao.Humano or FamiliaEdicao.Monstro => ["Mandíbula", "Pescoço", "MãoD", "MãoE", "PéE", "PéD", "OmbroE", "OmbroD", "Peito"],
        FamiliaEdicao.Quadrupede => ["Pescoço", "Coluna3", "Coluna2", "Cauda3"],
        FamiliaEdicao.Voador => ["Pescoço", "Bico", "Asa2E", "Asa2D"],
        _ => [],
    };

    /// <summary>
    /// O osso extra da boca (DT-180): a "Mandíbula" quando o esqueleto de edição tem e ela não é já um osso do console (o
    /// cão e a aranha prontos já têm). É o padrão do personagem humano por IA e do editor: o lip-sync (item 52b) gira esse
    /// osso na fala. Vazio = o personagem fica com os ossos do console.
    /// </summary>
    public static IReadOnlyList<string> ExtrasBoca(EsqueletoEditado e)
    {
        int m = e.Osso("Mandíbula");
        return m >= 0 && e.Ossos[m].Base != "Mandíbula" && !e.Rig.Ossos.Any(o => o.Nome == "Mandíbula") ? ["Mandíbula"] : [];
    }

    /// <summary>Para onde vai cada osso de edição quando só ficam <paramref name="ficam"/> (nomes do console ou de edição).</summary>
    public static string[] Mapa(EsqueletoEditado e, IReadOnlySet<string> ficam)
    {
        var m = new string[e.Ossos.Length];
        for (int i = 0; i < e.Ossos.Length; i++)
        {
            OssoEditado o = e.Ossos[i];
            if (ficam.Contains(o.Nome)) m[i] = o.Nome;
            else if (AnimacaoEdicao.Juntar(o.Nome, ficam) is { } junto) m[i] = junto; // os dedos juntos (DT-236)
            else if (o.Pai >= 0 && (e.Ossos[o.Pai].Base == o.Base || !ficam.Contains(o.Base))) m[i] = m[o.Pai];
            else m[i] = o.Base;
        }
        return m;
    }

    /// <summary>Os extras do PS2 com as mãos (DT-236): a mandíbula (se tem) e os 6 ossos dos dedos.</summary>
    public static IReadOnlyList<string> ExtrasComDedos(EsqueletoEditado e) => [.. ExtrasBoca(e), .. AnimacaoEdicao.DedosPs2(e)];

    /// <summary>
    /// O rig do PS2 (o mesmo formato do <see cref="IaRig"/>, para o <see cref="IaGlb"/>) com os ossos do console mais os
    /// <paramref name="extras"/> (ossos de edição). Os extras seguem o pai, menos os que têm animação própria (DT-236,
    /// <see cref="AnimacaoEdicao"/>: os dedos com a pose da mão de cada clipe e os clipes "fechar_mao" e "apontar", o
    /// pescoço com metade do giro da cabeça, o ombro com parte do braço). Os pesos voltam dos de edição, ficam só os 2
    /// maiores e somam 1.
    /// </summary>
    public static IaRigResultado ParaPs2(EsqueletoEditado e, IEnumerable<string>? extras = null)
    {
        IaOsso[] c = e.Rig.Ossos;
        var nomes = new List<string>(c.Select(o => o.Nome));
        foreach (string x in extras ?? [])
            if (e.Osso(x) < 0 && !nomes.Contains(x)) throw new IaException($"O osso \"{x}\" não existe no esqueleto de edição ({e.Familia}).");
        // os extras na ordem do esqueleto de edição (os pais antes dos filhos)
        foreach (string x in (extras ?? []).Where(x => !nomes.Contains(x)).Distinct().OrderBy(e.Osso)) nomes.Add(x);
        if (nomes.Count > MaxOssosPs2) throw new IaException($"O personagem ficaria com {nomes.Count} ossos; o PS2 desenha até {MaxOssosPs2} pela VU1.");
        var ficam = new HashSet<string>(nomes, StringComparer.Ordinal);
        string[] mapa = Mapa(e, ficam);
        // os ossos extras: a ligação com a rotação do osso do console em que moram e a junta no começo deles
        var ossos = new List<IaOsso>(c);
        for (int i = c.Length; i < nomes.Count; i++)
        {
            int ed = e.Osso(nomes[i]);
            OssoEditado o = e.Ossos[ed];
            IaOsso bas = c[Array.FindIndex(c, x => x.Nome == o.Base)];
            string paiNome = o.Pai >= 0 ? mapa[o.Pai] : o.Base;
            int pai = nomes.IndexOf(paiNome);
            if (pai < 0 || pai >= i) pai = nomes.IndexOf(o.Base);
            Matrix4x4 liga = bas.Liga with { M41 = o.Inicio.X, M42 = o.Inicio.Y, M43 = o.Inicio.Z };
            Matrix4x4 rp = ossos[pai].Liga with { M41 = 0, M42 = 0, M43 = 0 };
            Vector3 local = Vector3.Transform(o.Inicio - ossos[pai].Liga.Translation, Matrix4x4.Transpose(rp));
            ossos.Add(new IaOsso(o.Nome, pai, liga, local));
        }
        IaOsso[] arr = [.. ossos];
        // os pesos
        var pesos = new List<(int[], float[])>(e.Pesos.Count);
        var acum = new Dictionary<int, float>();
        foreach (var (os, ps) in e.Pesos)
        {
            acum.Clear();
            for (int k = 0; k < os.Length; k++)
            {
                int b = nomes.IndexOf(mapa[os[k]]);
                acum[b] = acum.GetValueOrDefault(b) + ps[k];
            }
            var top = acum.OrderByDescending(kv => kv.Value).Take(MaxPesosPs2).ToList();
            float s1 = top[0].Value, s2 = top.Count > 1 ? top[1].Value : 0;
            if (top.Count < 2 || s2 < 0.02f * (s1 + s2)) pesos.Add(([top[0].Key], [1f]));
            else pesos.Add(([top[0].Key, top[1].Key], [s1 / (s1 + s2), s2 / (s1 + s2)]));
        }
        // as animações: os ossos do console como no rig; os extras parados na ligação em relação ao pai (seguem o pai)
        var clipes = new List<IaClipeRig>();
        var fixo = new Quaternion[arr.Length];
        for (int b = c.Length; b < arr.Length; b++) fixo[b] = IaRig.RotacaoLocalDeLiga(arr, b);
        foreach (IaClipeRig cl in e.Rig.Clipes)
        {
            var rot = new Quaternion[cl.Rot.Length][];
            for (int q = 0; q < rot.Length; q++)
            {
                rot[q] = new Quaternion[arr.Length];
                Array.Copy(cl.Rot[q], rot[q], c.Length);
                for (int b = c.Length; b < arr.Length; b++) rot[q][b] = fixo[b];
            }
            clipes.Add(new IaClipeRig(cl.Nome, cl.Laco, rot, cl.Raiz));
        }
        if (arr.Length > c.Length) clipes = AnimacaoEdicao.Animar(e, arr, c.Length, clipes);
        return new IaRigResultado(arr, pesos, clipes, e.Rig.Ajuste);
    }

    /// <summary>
    /// A peça rígida do PS1 de cada triângulo: o osso do console com a maior soma de pesos dos 3 cantos (os pesos
    /// voltam dos de edição para o console).
    /// </summary>
    public static int[] PecaPs1(EsqueletoEditado e, IReadOnlyList<(int A, int B, int C)> tris)
    {
        IaOsso[] c = e.Rig.Ossos;
        var ficam = new HashSet<string>(c.Select(o => o.Nome), StringComparer.Ordinal);
        string[] mapa = Mapa(e, ficam);
        int[] base_ = [.. mapa.Select(n => Array.FindIndex(c, o => o.Nome == n))];
        var r = new int[tris.Count];
        var soma = new float[c.Length];
        for (int t = 0; t < tris.Count; t++)
        {
            Array.Clear(soma);
            foreach (int v in new[] { tris[t].A, tris[t].B, tris[t].C })
            {
                var (os, ps) = e.Pesos[v];
                for (int k = 0; k < os.Length; k++) soma[base_[os[k]]] += ps[k];
            }
            int m = 0;
            for (int b = 1; b < c.Length; b++)
                if (soma[b] > soma[m]) m = b;
            r[t] = m;
        }
        return r;
    }

    /// <summary>
    /// Confere o rig do PS2: até <see cref="MaxOssosPs2"/> ossos, até 2 pesos por vértice somando 1, os pais antes dos
    /// filhos. Devolve a lista de problemas (vazia = cabe).
    /// </summary>
    public static List<string> ConferirPs2(IaRigResultado r)
    {
        var p = new List<string>();
        if (r.Ossos.Length > MaxOssosPs2) p.Add($"{r.Ossos.Length} ossos (o PS2 desenha até {MaxOssosPs2})");
        for (int b = 0; b < r.Ossos.Length; b++)
            if (r.Ossos[b].Pai >= b) p.Add($"o osso {r.Ossos[b].Nome} vem antes do pai");
        int ruins = r.Pesos.Count(w => w.Ossos.Length > MaxPesosPs2 || MathF.Abs(w.Pesos.Sum() - 1) > 1e-3f);
        if (ruins > 0) p.Add($"{ruins} vértices com mais de {MaxPesosPs2} ossos ou pesos que não somam 1");
        return p;
    }
}
