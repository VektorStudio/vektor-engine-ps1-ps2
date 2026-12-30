using System.Numerics;

namespace Ps1Engine.Core.Producao.Editor;

/// <summary>As famílias do esqueleto de edição (item 53a).</summary>
public enum FamiliaEdicao
{
    /// <summary>Gente e NPC: mandíbula, pescoço, ombros, braço, antebraço, pulso, mão, 5 dedos de 3 falanges, barriga, peito, coxa, joelho, canela, tornozelo, pé e dedos do pé.</summary>
    Humano,

    /// <summary>Bicho de 4 patas: a coluna em 4 partes, o pescoço, a cabeça, a mandíbula, as patas em 3 partes e o pé, a cauda em 4 partes.</summary>
    Quadrupede,

    /// <summary>O humano com asas, cauda e braços a mais, presos pelos encaixes das costas, da cintura e dos ombros.</summary>
    Monstro,

    /// <summary>Ave: o pescoço, a cabeça, o bico, as asas em 3 partes e a cauda em 2.</summary>
    Voador,

    /// <summary>Qualquer outro (a aranha): o esqueleto de edição é o do console, osso por osso.</summary>
    Generico,
}

/// <summary>
/// Um ponto do esqueleto de edição, preso a um osso do esqueleto do console (o do rig): a junta do osso mais
/// <paramref name="T"/> vezes o caminho até a ponta dele (0 = a junta, 1 = a ponta; negativo vai para trás da junta),
/// mais um desvio para a frente (+Z), para o lado de fora (o lado do osso) e para cima, em frações da altura do corpo.
/// </summary>
public readonly record struct Ancora(string Osso, float T, float Frente = 0, float Fora = 0, float Cima = 0);

/// <summary>Um osso do esqueleto de edição: o nome (com "E"/"D" no fim nos lados), o pai, o osso do console em que ele
/// mora (a <see cref="Base"/>: na redução, ele volta para ela) e o começo e o fim.</summary>
public sealed record OssoEdicaoDef(string Nome, string? Pai, string Base, Ancora Inicio, Ancora Fim);

/// <summary>Uma região de edição (o bíceps, o tríceps, a barriga, o nariz...): não é osso; é um volume preso a um osso
/// de edição, com o centro (a mesma <see cref="Ancora"/>, mas sobre o osso de edição) e o raio em frações da altura. No
/// rosto da gente (grupo "rosto"), o centro é medido na caixa da cabeça: <c>T</c> é a altura (0 = o queixo, 1 = o alto),
/// <c>Frente</c> vai de -1 (a nuca) a 1 (a frente do rosto), <c>Fora</c> de 0 (o meio) a 1 (o lado) e o raio é em
/// frações da altura da cabeça.</summary>
public sealed record RegiaoEdicaoDef(string Nome, string Osso, float T, float Frente, float Fora, float Cima, float Raio, string Grupo);

/// <summary>Um osso do esqueleto de edição já ajustado à malha (espaço do jogo de PS2, em metros).</summary>
public sealed record OssoEditado(string Nome, int Pai, string Base, Vector3 Inicio, Vector3 Fim);

/// <summary>Uma região de edição ajustada: o centro e o raio em metros.</summary>
public sealed record RegiaoEditada(string Nome, int Osso, Vector3 Centro, float Raio, string Grupo);

/// <summary>
/// O esqueleto de edição ajustado a um personagem: os ossos detalhados, os pesos de cada vértice nos ossos detalhados
/// (só no Studio), as regiões e o rig do console de onde ele saiu (<see cref="IaRigResultado"/>: os ossos que as
/// animações mexem).
/// </summary>
public sealed class EsqueletoEditado
{
    public required FamiliaEdicao Familia { get; init; }
    public required OssoEditado[] Ossos { get; init; }
    public required RegiaoEditada[] Regioes { get; init; }
    public required IaRigResultado Rig { get; init; }
    public required List<(int[] Ossos, float[] Pesos)> Pesos { get; init; }
    public required float Altura { get; init; }

    /// <summary>A caixa da cabeça (só na gente; null nos bichos).</summary>
    public EsqueletoEdicao.CaixaCabeca? Cabeca { get; init; }

    public int Osso(string nome) => Array.FindIndex(Ossos, o => o.Nome == nome);

    public int Regiao(string nome) => Array.FindIndex(Regioes, r => r.Nome == nome);

    /// <summary>Os ossos de edição de baixo de <paramref name="osso"/> (ele incluído).</summary>
    public HashSet<int> Descendentes(int osso)
    {
        var r = new HashSet<int> { osso };
        bool mudou = true;
        while (mudou)
        {
            mudou = false;
            for (int b = 0; b < Ossos.Length; b++)
                if (Ossos[b].Pai >= 0 && r.Contains(Ossos[b].Pai) && r.Add(b)) mudou = true;
        }
        return r;
    }

    /// <summary>
    /// O peso de cada vértice numa região: a soma dos pesos dele no osso da região e nos de baixo, vezes a queda suave
    /// pela distância ao centro (1 no centro, 0 no raio; a curva "smoothstep", para a borda não fazer degrau).
    /// </summary>
    public float[] PesoRegiao(int regiao, IReadOnlyList<Vector3> pos)
    {
        RegiaoEditada r = Regioes[regiao];
        HashSet<int> sub = Descendentes(r.Osso);
        var w = new float[pos.Count];
        for (int v = 0; v < pos.Count; v++)
        {
            float d = Vector3.Distance(pos[v], r.Centro) / r.Raio;
            if (d >= 1) continue;
            float s = 0;
            var (os, ps) = Pesos[v];
            for (int k = 0; k < os.Length; k++)
                if (sub.Contains(os[k])) s += ps[k];
            float x = 1 - d;
            w[v] = s * x * x * (3 - 2 * x);
        }
        return w;
    }

    /// <summary>
    /// Os ossos da "parte": o osso e os de baixo dele que moram no mesmo osso do console (a cabeça com a mandíbula; o
    /// antebraço com o pulso, a mão e os dedos; o peito com os ombros, mas sem o pescoço nem os braços).
    /// </summary>
    public HashSet<int> DescendentesMesmaBase(int osso)
    {
        var r = new HashSet<int> { osso };
        bool mudou = true;
        while (mudou)
        {
            mudou = false;
            for (int b = 0; b < Ossos.Length; b++)
                if (Ossos[b].Pai >= 0 && r.Contains(Ossos[b].Pai) && Ossos[b].Base == Ossos[osso].Base && r.Add(b)) mudou = true;
        }
        return r;
    }

    /// <summary>
    /// O peso de cada vértice numa parte (<see cref="DescendentesMesmaBase"/>; com <paramref name="inteira"/>, o osso e
    /// todos os de baixo dele: o braço com o antebraço e a mão).
    /// </summary>
    public float[] PesoParte(int osso, int nv, bool inteira = false)
    {
        HashSet<int> sub = inteira ? Descendentes(osso) : DescendentesMesmaBase(osso);
        var w = new float[nv];
        for (int v = 0; v < nv; v++)
        {
            var (os, ps) = Pesos[v];
            for (int k = 0; k < os.Length; k++)
                if (sub.Contains(os[k])) w[v] += ps[k];
        }
        return w;
    }
}

/// <summary>
/// O esqueleto padrão de EDIÇÃO (item 53a): detalhado, com nomes fixos em português, só para editar no Studio. Ele nasce
/// do rig do console (<see cref="IaRig"/>: os ossos que as animações mexem) e da malha: cada osso de edição mora num osso
/// do console (a <see cref="OssoEdicaoDef.Base"/>) e ocupa um trecho dele (o antebraço vira antebraço, pulso, mão e os
/// 5 dedos de 3 falanges). Os pesos de edição repartem o peso que o vértice tem no osso do console entre os ossos de
/// edição dele (pelo trecho mais perto), então a redução de volta (<see cref="ReducaoConsole"/>) devolve os pesos do
/// rig exatamente. O tríceps, o bíceps, a barriga e as partes do rosto são <see cref="RegiaoEdicaoDef">regiões</see>.
/// </summary>
public static class EsqueletoEdicao
{
    /// <summary>A família padrão do personagem pronto que serviu de esqueleto ao rig.</summary>
    public static FamiliaEdicao FamiliaDe(string preset) => preset switch
    {
        "Humano" or "Pessoa estranha" or "Soldado" => FamiliaEdicao.Humano,
        "Cão monstro" => FamiliaEdicao.Quadrupede,
        "Corvo" => FamiliaEdicao.Voador,
        _ => FamiliaEdicao.Generico,
    };

    /// <summary>O osso que continua a cadeia de cada osso do console (a ponta dele é a junta deste); os outros acham a ponta pela malha.</summary>
    private static readonly Dictionary<string, string> Cadeia = new(StringComparer.Ordinal)
    {
        ["Quadril"] = "Tronco", ["Tronco"] = "Cabeça", ["BraçoE"] = "AntebraçoE", ["BraçoD"] = "AntebraçoD",
        ["CoxaE"] = "CanelaE", ["CoxaD"] = "CanelaD", ["Corpo"] = "Cabeça",
        ["CoxaFE"] = "CanelaFE", ["CoxaFD"] = "CanelaFD", ["CoxaTE"] = "CanelaTE", ["CoxaTD"] = "CanelaTD",
        ["AsaE"] = "PontaAsaE", ["AsaD"] = "PontaAsaD",
    };

    private static readonly string[] Dedos = ["Polegar", "Indicador", "Médio", "Anelar", "Mínimo"];

    /// <summary>Os ossos de edição de uma família (o lado direito é o espelho do esquerdo).</summary>
    public static List<OssoEdicaoDef> Definicoes(FamiliaEdicao f) => f switch
    {
        FamiliaEdicao.Humano => Humano(),
        FamiliaEdicao.Monstro => Monstro(),
        FamiliaEdicao.Quadrupede => Quadrupede(),
        FamiliaEdicao.Voador => Voador(),
        _ => [],
    };

    private static void Lados(List<OssoEdicaoDef> r, Func<string, List<OssoEdicaoDef>> um)
    {
        r.AddRange(um("E"));
        r.AddRange(um("D"));
    }

    private static List<OssoEdicaoDef> Humano()
    {
        var r = new List<OssoEdicaoDef>
        {
            new("Quadril", null, "Quadril", new("Quadril", 0), new("Quadril", 1)),
            new("Barriga", "Quadril", "Tronco", new("Tronco", 0), new("Tronco", 0.45f)),
            new("Peito", "Barriga", "Tronco", new("Tronco", 0.45f), new("Tronco", 1)),
            new("Pescoço", "Peito", "Cabeça", new("Cabeça", 0), new("Cabeça", 0.3f)),
            new("Cabeça", "Pescoço", "Cabeça", new("Cabeça", 0.3f), new("Cabeça", 1)),
            new("Mandíbula", "Cabeça", "Cabeça", new("Cabeça", 0.42f), new("Cabeça", 0.3f, Frente: 0.055f)),
        };
        Lados(r, l =>
        {
            var b = new List<OssoEdicaoDef>
            {
                new("Ombro" + l, "Peito", "Tronco", new("Tronco", 0.88f, Fora: 0.02f), new("Braço" + l, 0)),
                new("Braço" + l, "Ombro" + l, "Braço" + l, new("Braço" + l, 0), new("Braço" + l, 1)),
                new("Antebraço" + l, "Braço" + l, "Antebraço" + l, new("Antebraço" + l, 0), new("Antebraço" + l, 0.62f)),
                new("Pulso" + l, "Antebraço" + l, "Antebraço" + l, new("Antebraço" + l, 0.62f), new("Antebraço" + l, 0.7f)),
                new("Mão" + l, "Pulso" + l, "Antebraço" + l, new("Antebraço" + l, 0.7f), new("Antebraço" + l, 0.82f)),
            };
            // os dedos: o polegar sai do começo da mão, para a frente; os outros 4 lado a lado, da frente para trás
            float[] frente = [0.03f, 0.014f, 0.004f, -0.006f, -0.016f];
            for (int d = 0; d < 5; d++)
            {
                float t0 = d == 0 ? 0.72f : 0.82f, passo = d == 0 ? 0.06f : 0.06f;
                string pai = "Mão" + l;
                for (int k = 1; k <= 3; k++)
                {
                    string nome = $"{Dedos[d]}{k}{l}";
                    float a = t0 + (k - 1) * passo, z = t0 + k * passo;
                    float fa = frente[d] + (d == 0 ? (k - 1) * 0.008f : 0), fz = frente[d] + (d == 0 ? k * 0.008f : 0);
                    b.Add(new OssoEdicaoDef(nome, pai, "Antebraço" + l, new("Antebraço" + l, a, Frente: fa), new("Antebraço" + l, z, Frente: fz)));
                    pai = nome;
                }
            }
            b.AddRange(
            [
                new("Coxa" + l, "Quadril", "Coxa" + l, new("Coxa" + l, 0), new("Coxa" + l, 1)),
                new("Joelho" + l, "Coxa" + l, "Canela" + l, new("Canela" + l, 0), new("Canela" + l, 0.1f)),
                new("Canela" + l, "Joelho" + l, "Canela" + l, new("Canela" + l, 0.1f), new("Canela" + l, 0.85f)),
                new("Tornozelo" + l, "Canela" + l, "Canela" + l, new("Canela" + l, 0.85f), new("Canela" + l, 0.93f)),
                new("Pé" + l, "Tornozelo" + l, "Canela" + l, new("Canela" + l, 0.93f), new("Canela" + l, 1, Frente: 0.06f)),
                new("DedosPé" + l, "Pé" + l, "Canela" + l, new("Canela" + l, 1, Frente: 0.06f), new("Canela" + l, 1, Frente: 0.1f)),
            ]);
            return b;
        });
        return r;
    }

    /// <summary>O humano com as peças de monstro presas pelos encaixes: asas nas costas, cauda na cintura e um braço a mais em cada ombro.</summary>
    private static List<OssoEdicaoDef> Monstro()
    {
        List<OssoEdicaoDef> r = Humano();
        Lados(r, l =>
        [
            new("AsaExtra1" + l, "Peito", "Tronco", new("Tronco", 0.75f, Frente: -0.08f, Fora: 0.04f), new("Tronco", 0.85f, Frente: -0.12f, Fora: 0.2f)),
            new("AsaExtra2" + l, "AsaExtra1" + l, "Tronco", new("Tronco", 0.85f, Frente: -0.12f, Fora: 0.2f), new("Tronco", 0.95f, Frente: -0.14f, Fora: 0.38f)),
            new("AsaExtra3" + l, "AsaExtra2" + l, "Tronco", new("Tronco", 0.95f, Frente: -0.14f, Fora: 0.38f), new("Tronco", 1.0f, Frente: -0.15f, Fora: 0.55f)),
            new("BraçoExtra" + l, "Peito", "Tronco", new("Tronco", 0.6f, Fora: 0.1f), new("Tronco", 0.4f, Frente: 0.05f, Fora: 0.25f)),
            new("AntebraçoExtra" + l, "BraçoExtra" + l, "Tronco", new("Tronco", 0.4f, Frente: 0.05f, Fora: 0.25f), new("Tronco", 0.2f, Frente: 0.15f, Fora: 0.3f)),
        ]);
        string pai = "Quadril";
        for (int k = 1; k <= 4; k++)
        {
            r.Add(new OssoEdicaoDef($"CaudaExtra{k}", pai, "Quadril", new("Quadril", 0.2f, Frente: -0.07f - (k - 1) * 0.12f, Cima: -(k - 1) * 0.04f),
                new("Quadril", 0.2f, Frente: -0.07f - k * 0.12f, Cima: -k * 0.04f)));
            pai = $"CaudaExtra{k}";
        }
        return r;
    }

    private static List<OssoEdicaoDef> Quadrupede()
    {
        var r = new List<OssoEdicaoDef>();
        // a coluna: de trás do corpo (T = -1, o espelho da cabeça) até a cabeça (T = 1)
        string pai = "";
        for (int k = 1; k <= 4; k++)
        {
            r.Add(new OssoEdicaoDef($"Coluna{k}", k == 1 ? null : pai, "Corpo", new("Corpo", -1 + (k - 1) * 0.5f), new("Corpo", -1 + k * 0.5f)));
            pai = $"Coluna{k}";
        }
        r.Add(new OssoEdicaoDef("Pescoço", "Coluna4", "Cabeça", new("Cabeça", 0), new("Cabeça", 0.3f)));
        r.Add(new OssoEdicaoDef("Cabeça", "Pescoço", "Cabeça", new("Cabeça", 0.3f), new("Cabeça", 1)));
        r.Add(new OssoEdicaoDef("Mandíbula", "Cabeça", "Mandíbula", new("Mandíbula", 0), new("Mandíbula", 1)));
        pai = "Coluna1";
        for (int k = 1; k <= 4; k++)
        {
            r.Add(new OssoEdicaoDef($"Cauda{k}", pai, "Cauda", new("Cauda", (k - 1) * 0.25f), new("Cauda", k * 0.25f)));
            pai = $"Cauda{k}";
        }
        foreach (string p in new[] { "F", "T" })
        {
            Lados(r, l =>
            [
                new("Coxa" + p + l, p == "F" ? "Coluna4" : "Coluna1", "Coxa" + p + l, new("Coxa" + p + l, 0), new("Coxa" + p + l, 1)),
                new("Canela" + p + l, "Coxa" + p + l, "Canela" + p + l, new("Canela" + p + l, 0), new("Canela" + p + l, 0.55f)),
                new("Meta" + p + l, "Canela" + p + l, "Canela" + p + l, new("Canela" + p + l, 0.55f), new("Canela" + p + l, 0.9f)),
                new("Pé" + p + l, "Meta" + p + l, "Canela" + p + l, new("Canela" + p + l, 0.9f), new("Canela" + p + l, 1, Frente: 0.04f)),
            ]);
        }
        return r;
    }

    private static List<OssoEdicaoDef> Voador()
    {
        var r = new List<OssoEdicaoDef>
        {
            new("Corpo", null, "Corpo", new("Corpo", -1), new("Corpo", 1)),
            new("Pescoço", "Corpo", "Cabeça", new("Cabeça", 0), new("Cabeça", 0.3f)),
            new("Cabeça", "Pescoço", "Cabeça", new("Cabeça", 0.3f), new("Cabeça", 0.7f)),
            new("Bico", "Cabeça", "Cabeça", new("Cabeça", 0.7f), new("Cabeça", 1)),
            new("Cauda1", "Corpo", "Cauda", new("Cauda", 0), new("Cauda", 0.5f)),
            new("Cauda2", "Cauda1", "Cauda", new("Cauda", 0.5f), new("Cauda", 1)),
        };
        Lados(r, l =>
        [
            new("Asa1" + l, "Corpo", "Asa" + l, new("Asa" + l, 0), new("Asa" + l, 0.5f)),
            new("Asa2" + l, "Asa1" + l, "Asa" + l, new("Asa" + l, 0.5f), new("Asa" + l, 1)),
            new("Asa3" + l, "Asa2" + l, "PontaAsa" + l, new("PontaAsa" + l, 0), new("PontaAsa" + l, 1)),
        ]);
        return r;
    }

    /// <summary>As regiões de edição de cada família (presas aos ossos de edição).</summary>
    public static List<RegiaoEdicaoDef> RegioesDe(FamiliaEdicao f)
    {
        var r = new List<RegiaoEdicaoDef>();
        if (f is FamiliaEdicao.Humano or FamiliaEdicao.Monstro)
        {
            r.AddRange(
            [
                new("Rosto", "Cabeça", 0.4f, 1f, 0, 0, 0.45f, "rosto"),
                new("Testa", "Cabeça", 0.8f, 1f, 0, 0, 0.2f, "rosto"),
                new("Nariz", "Cabeça", 0.42f, 1f, 0, 0, 0.12f, "rosto"),
                new("Boca", "Cabeça", 0.22f, 1f, 0, 0, 0.14f, "rosto"),
                new("Queixo", "Mandíbula", 0.06f, 1f, 0, 0, 0.16f, "rosto"),
                new("Maxilar", "Mandíbula", 0.12f, 0.6f, 0, 0, 0.4f, "rosto"),
                new("Barriga", "Barriga", 0.55f, 0.07f, 0, 0, 0.1f, "corpo"),
                new("Peitoral", "Peito", 0.55f, 0.07f, 0, 0, 0.09f, "corpo"),
                new("Costas", "Peito", 0.5f, -0.07f, 0, 0, 0.12f, "corpo"),
                new("Glúteo", "Quadril", 0.2f, -0.07f, 0, 0, 0.07f, "corpo"),
            ]);
            foreach (string l in new[] { "E", "D" })
            {
                r.AddRange(
                [
                    new("Maçã" + l, "Cabeça", 0.42f, 1f, 0.55f, 0, 0.14f, "rosto"),
                    new("Olho" + l, "Cabeça", 0.55f, 1f, 0.4f, 0, 0.1f, "rosto"),
                    new("Sobrancelha" + l, "Cabeça", 0.65f, 1f, 0.4f, 0, 0.09f, "rosto"),
                    new("Orelha" + l, "Cabeça", 0.5f, 0, 1f, 0, 0.15f, "rosto"),
                    new("Ombro" + l, "Ombro" + l, 1, 0, 0, 0.01f, 0.06f, "corpo"),
                    new("Bíceps" + l, "Braço" + l, 0.5f, 0.025f, 0, 0, 0.055f, "corpo"),
                    new("Tríceps" + l, "Braço" + l, 0.5f, -0.025f, 0, 0, 0.055f, "corpo"),
                    new("Antebraço" + l, "Antebraço" + l, 0.5f, 0, 0, 0, 0.06f, "corpo"),
                    new("Mão" + l, "Mão" + l, 0.5f, 0, 0, 0, 0.06f, "corpo"),
                    new("Coxa" + l, "Coxa" + l, 0.45f, 0, 0, 0, 0.09f, "corpo"),
                    new("Panturrilha" + l, "Canela" + l, 0.35f, -0.03f, 0, 0, 0.06f, "corpo"),
                    new("Pé" + l, "Pé" + l, 0.5f, 0, 0, 0, 0.07f, "corpo"),
                ]);
            }
        }
        else if (f == FamiliaEdicao.Quadrupede)
        {
            r.AddRange(
            [
                new("Focinho", "Cabeça", 0.85f, 0, 0, 0, 0.06f, "rosto"),
                new("Barriga", "Coluna2", 1, 0, 0, -0.08f, 0.15f, "corpo"),
                new("Lombo", "Coluna3", 0.5f, 0, 0, 0.06f, 0.15f, "corpo"),
            ]);
            foreach (string l in new[] { "E", "D" }) r.Add(new("Orelha" + l, "Cabeça", 0.2f, 0, 0.06f, 0.06f, 0.05f, "rosto"));
        }
        else if (f == FamiliaEdicao.Voador)
        {
            r.Add(new("Peito", "Corpo", 0.5f, 0, 0, -0.03f, 0.08f, "corpo"));
            r.Add(new("Bico", "Bico", 0.5f, 0, 0, 0, 0.04f, "rosto"));
        }
        return r;
    }

    // ------------------------------------------------------------------ o ajuste

    /// <summary>
    /// Ajusta o esqueleto de edição ao rig e à malha (o espaço do jogo de PS2: Y para cima, a frente em +Z, a esquerda em
    /// +X). <paramref name="familia"/> null = a da família do personagem pronto do rig (<paramref name="preset"/>).
    /// </summary>
    public static EsqueletoEditado Ajustar(IaRigResultado rig, IReadOnlyList<Vector3> pos, IReadOnlyList<(int A, int B, int C)> tris,
        string preset, FamiliaEdicao? familia = null)
    {
        FamiliaEdicao f = familia ?? FamiliaDe(preset);
        IaOsso[] c = rig.Ossos;
        int nc = c.Length, nv = pos.Count;
        if (rig.Pesos.Count != nv) throw new IaException($"O rig tem {rig.Pesos.Count} pesos e a malha {nv} vértices.");
        float minY = float.MaxValue, maxY = float.MinValue;
        foreach (Vector3 p in pos)
        {
            minY = MathF.Min(minY, p.Y);
            maxY = MathF.Max(maxY, p.Y);
        }
        float h = MathF.Max(1e-3f, maxY - minY);
        var junta = c.Select(o => o.Liga.Translation).ToArray();
        // os vértices de cada osso do console (o de maior peso)
        var dono = new int[nv];
        for (int v = 0; v < nv; v++)
        {
            var (os, ps) = rig.Pesos[v];
            int m = 0;
            for (int k = 1; k < os.Length; k++)
                if (ps[k] > ps[m]) m = k;
            dono[v] = os[m];
        }
        // a ponta de cada osso: a junta do osso que continua a cadeia, ou o vértice mais longe dele na direção do osso
        var ponta = new Vector3[nc];
        for (int b = 0; b < nc; b++)
        {
            int filho = Cadeia.TryGetValue(c[b].Nome, out string? fn) ? Array.FindIndex(c, o => o.Nome == fn && o.Pai == b) : -1;
            if (filho >= 0)
            {
                ponta[b] = junta[filho];
                continue;
            }
            Vector3 dir = c[b].Pai >= 0 && Vector3.Distance(junta[b], junta[c[b].Pai]) > 1e-4f ? Vector3.Normalize(junta[b] - junta[c[b].Pai]) : Vector3.UnitY;
            float longe = 0;
            for (int v = 0; v < nv; v++)
                if (dono[v] == b) longe = MathF.Max(longe, Vector3.Dot(pos[v] - junta[b], dir));
            ponta[b] = junta[b] + dir * MathF.Max(longe, 0.02f * h);
        }

        List<OssoEdicaoDef> defs = Definicoes(f);
        // nas famílias que não casam com o rig (ou na genérica), o esqueleto de edição é o do console, osso por osso
        if (defs.Count == 0 || defs.Any(d => Array.FindIndex(c, o => o.Nome == d.Base) < 0 || Array.FindIndex(c, o => o.Nome == d.Inicio.Osso) < 0 || Array.FindIndex(c, o => o.Nome == d.Fim.Osso) < 0))
        {
            f = FamiliaEdicao.Generico;
            defs = [.. c.Select(o => new OssoEdicaoDef(o.Nome, o.Pai >= 0 ? c[o.Pai].Nome : null, o.Nome, new Ancora(o.Nome, 0), new Ancora(o.Nome, 1)))];
        }
        Vector3 Ponto(Ancora a)
        {
            int b = Array.FindIndex(c, o => o.Nome == a.Osso);
            Vector3 p = junta[b] + (ponta[b] - junta[b]) * a.T;
            // o lado de fora: +X no lado esquerdo (E), -X no direito (D); no meio, nenhum
            float lado = a.Osso.EndsWith('E') ? 1 : a.Osso.EndsWith('D') ? -1 : 0;
            if (lado == 0 && a.Fora != 0) lado = 1;
            return p + new Vector3(a.Fora * lado * h, a.Cima * h, a.Frente * h);
        }
        var ossos = new OssoEditado[defs.Count];
        for (int i = 0; i < defs.Count; i++)
        {
            OssoEdicaoDef d = defs[i];
            int pai = d.Pai == null ? -1 : defs.FindIndex(x => x.Nome == d.Pai);
            if (d.Pai != null && (pai < 0 || pai >= i)) throw new IaException($"O osso de edição {d.Nome} tem o pai {d.Pai} fora de ordem.");
            // a "Fora" do lado direito é espelhada pelo nome do osso de edição (os dedos e as asas extras moram no tronco)
            Ancora ai = d.Inicio, af = d.Fim;
            if (d.Nome.EndsWith('D') && !ai.Osso.EndsWith('D')) ai = ai with { Fora = -ai.Fora };
            if (d.Nome.EndsWith('D') && !af.Osso.EndsWith('D')) af = af with { Fora = -af.Fora };
            ossos[i] = new OssoEditado(d.Nome, pai, d.Base, Ponto(ai), Ponto(af));
        }

        // a cabeça da gente: a mandíbula e o rosto pela caixa da cabeça (a malha da IA não tem o queixo num lugar fixo do osso)
        CaixaCabeca? cabeca = null;
        if (f is FamiliaEdicao.Humano or FamiliaEdicao.Monstro && Array.FindIndex(c, o => o.Nome == "Cabeça") is int ic and >= 0)
        {
            cabeca = MedirCaixaCabeca(pos, dono, ic);
            int im = Array.FindIndex(ossos, o => o.Nome == "Mandíbula");
            if (cabeca is { } k && im >= 0)
                ossos[im] = ossos[im] with { Inicio = k.Ponto(0.42f, 0, 0), Fim = k.Ponto(0.04f, 0.8f, 0) };
        }
        // os pesos de edição: o peso do vértice em cada osso do console repartido entre os ossos de edição dele pelo trecho mais perto
        var porBase = new List<int>[nc];
        for (int b = 0; b < nc; b++) porBase[b] = [];
        for (int i = 0; i < ossos.Length; i++) porBase[Array.FindIndex(c, o => o.Nome == ossos[i].Base)].Add(i);
        float sigma = 0.012f * h;
        var pesos = new List<(int[], float[])>(nv);
        var acum = new Dictionary<int, float>();
        for (int v = 0; v < nv; v++)
        {
            acum.Clear();
            var (os, ps) = rig.Pesos[v];
            for (int k = 0; k < os.Length; k++)
            {
                List<int> subs = porBase[os[k]];
                if (subs.Count == 0) throw new IaException($"O osso {c[os[k]].Nome} do console não tem osso de edição.");
                if (subs.Count == 1)
                {
                    acum[subs[0]] = acum.GetValueOrDefault(subs[0]) + ps[k];
                    continue;
                }
                float dmin = float.MaxValue;
                var dist = new float[subs.Count];
                for (int s = 0; s < subs.Count; s++)
                {
                    dist[s] = DistSegmento(pos[v], ossos[subs[s]].Inicio, ossos[subs[s]].Fim);
                    // a mandíbula da gente só pega a frente de baixo do rosto (abaixo do nariz)
                    if (cabeca is { } kc && ossos[subs[s]].Nome == "Mandíbula" && (pos[v].Z < kc.Z || pos[v].Y > kc.Ponto(0.34f, 0, 0).Y)) dist[s] = float.MaxValue / 4;
                    dmin = MathF.Min(dmin, dist[s]);
                }
                float soma = 0;
                for (int s = 0; s < subs.Count; s++)
                {
                    dist[s] = dist[s] >= float.MaxValue / 8 ? 0 : MathF.Exp(-(dist[s] - dmin) / sigma);
                    soma += dist[s];
                }
                // os quase zero saem e o resto soma de novo o peso do osso do console
                float fica = 0;
                for (int s = 0; s < subs.Count; s++)
                    if (dist[s] / soma > 1e-3f) fica += dist[s];
                for (int s = 0; s < subs.Count; s++)
                    if (dist[s] / soma > 1e-3f) acum[subs[s]] = acum.GetValueOrDefault(subs[s]) + ps[k] * dist[s] / fica;
            }
            // todos os ossos de edição do vértice (só no Studio; os dedos dividem a mão em vários), somando o mesmo que no rig
            var top = acum.OrderByDescending(kv => kv.Value).ToList();
            pesos.Add(([.. top.Select(kv => kv.Key)], [.. top.Select(kv => kv.Value)]));
        }
        var regioes = new List<RegiaoEditada>();
        foreach (RegiaoEdicaoDef r in RegioesDe(f))
        {
            int b = Array.FindIndex(ossos, o => o.Nome == r.Osso);
            if (b < 0) continue;
            OssoEditado o = ossos[b];
            float lado = r.Nome.EndsWith('D') ? -1 : 1;
            if (r.Grupo == "rosto" && cabeca is { } k)
            {
                regioes.Add(new RegiaoEditada(r.Nome, b, k.Ponto(r.T, r.Frente, r.Fora * lado), r.Raio * k.Altura, r.Grupo));
                continue;
            }
            Vector3 centro = o.Inicio + (o.Fim - o.Inicio) * r.T + new Vector3(r.Fora * lado * h, r.Cima * h, r.Frente * h);
            regioes.Add(new RegiaoEditada(r.Nome, b, centro, r.Raio * h, r.Grupo));
        }
        return new EsqueletoEditado { Familia = f, Ossos = ossos, Regioes = [.. regioes], Rig = rig, Pesos = pesos, Altura = h, Cabeca = cabeca };
    }

    /// <summary>A caixa da cabeça: o meio (X, Z), o queixo e o alto (Y), a meia largura e a meia profundidade.</summary>
    public readonly record struct CaixaCabeca(float X, float Z, float Queixo, float Alto, float MeiaLargura, float MeiaFundura)
    {
        public float Altura => Alto - Queixo;

        /// <summary>O ponto na altura <paramref name="v"/> (0 = queixo, 1 = alto), na profundidade <paramref name="frente"/>
        /// (-1 = nuca, 1 = a frente) e para o lado <paramref name="lado"/> (+1 = o lado esquerdo, +X).</summary>
        public Vector3 Ponto(float v, float frente, float lado) => new(X + lado * MeiaLargura, Queixo + v * Altura, Z + frente * MeiaFundura);
    }

    /// <summary>
    /// A caixa da cabeça pelos vértices do osso da cabeça: o queixo é a fatia mais baixa com pelo menos 75% da maior
    /// profundidade (o pescoço é mais fino que a cabeça e fica de fora).
    /// </summary>
    public static CaixaCabeca? MedirCaixaCabeca(IReadOnlyList<Vector3> pos, int[] dono, int cabeca)
    {
        var vs = Enumerable.Range(0, pos.Count).Where(v => dono[v] == cabeca).Select(v => pos[v]).ToList();
        if (vs.Count < 8) return null;
        float y0 = vs.Min(v => v.Y), y1 = vs.Max(v => v.Y);
        const int fatias = 20;
        var zmin = Enumerable.Repeat(float.MaxValue, fatias).ToArray();
        var zmax = Enumerable.Repeat(float.MinValue, fatias).ToArray();
        foreach (Vector3 v in vs)
        {
            int i = Math.Clamp((int)((v.Y - y0) / MathF.Max(1e-5f, y1 - y0) * fatias), 0, fatias - 1);
            zmin[i] = MathF.Min(zmin[i], v.Z);
            zmax[i] = MathF.Max(zmax[i], v.Z);
        }
        float maior = Enumerable.Range(0, fatias).Max(i => zmax[i] - zmin[i]);
        int q = Enumerable.Range(0, fatias).First(i => zmax[i] - zmin[i] >= 0.75f * maior);
        float queixo = y0 + (y1 - y0) * q / fatias;
        var cab = vs.Where(v => v.Y >= queixo).ToList();
        Vector3 mn = cab.Aggregate(Vector3.Min), mx = cab.Aggregate(Vector3.Max);
        return new CaixaCabeca((mn.X + mx.X) / 2, (mn.Z + mx.Z) / 2, queixo, mx.Y, MathF.Max(1e-3f, (mx.X - mn.X) / 2), MathF.Max(1e-3f, (mx.Z - mn.Z) / 2));
    }

    /// <summary>A distância do ponto ao segmento de <paramref name="a"/> a <paramref name="b"/>.</summary>
    public static float DistSegmento(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float l2 = ab.LengthSquared();
        float t = l2 < 1e-10f ? 0 : Math.Clamp(Vector3.Dot(p - a, ab) / l2, 0, 1);
        return Vector3.Distance(p, a + ab * t);
    }
}
