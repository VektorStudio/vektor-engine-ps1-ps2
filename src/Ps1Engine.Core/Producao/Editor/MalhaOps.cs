using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace Ps1Engine.Core.Producao.Editor;

/// <summary>
/// Uma operação conferida na malha de uma parte (item 53d). <see cref="Alvo"/> é uma região de edição ("BícepsE", "Nariz")
/// ou um osso de edição ("BraçoE": o osso e os de baixo dele). <see cref="Valor"/> depende da operação (o fator, os graus,
/// as passadas). <see cref="Eixo"/> só no "inclinar" ("frente", "lado" ou "giro"). <see cref="Peca"/> e
/// <see cref="Encaixe"/> só no "por_peca" e no "tirar_peca".
/// </summary>
public sealed record OperacaoMalha(string Op, string Alvo = "", float Valor = 1, string Eixo = "", string Peca = "", string Encaixe = "");

/// <summary>
/// As operações de malha que o editor conhece (item 53d). A IA de texto não mexe na malha: ela só escreve uma lista
/// destas operações, que o Studio confere (<see cref="Conferir"/>), mostra em português (<see cref="Descrever"/>) e só
/// então aplica (<see cref="Aplicar"/>), nos vértices da região pelos pesos do esqueleto de edição, com a borda
/// suavizada. As juntas do esqueleto dentro da parte acompanham a malha (alongar o braço leva o cotovelo).
/// </summary>
public static class MalhaOps
{
    /// <summary>As operações e a faixa de valor aceita de cada uma.</summary>
    public static readonly IReadOnlyDictionary<string, (float Min, float Max, string Texto)> Conhecidas = new Dictionary<string, (float, float, string)>(StringComparer.Ordinal)
    {
        ["escalar"] = (0.5f, 2f, "escalar (fator: 1 = igual)"),
        ["alongar"] = (0.5f, 2f, "alongar ao longo do osso (fator)"),
        ["engrossar"] = (1f, 2f, "engrossar em volta do osso (fator)"),
        ["afinar"] = (0.5f, 1f, "afinar em volta do osso (fator)"),
        ["inclinar"] = (-45f, 45f, "inclinar (graus; eixo frente, lado ou giro)"),
        ["suavizar"] = (1f, 5f, "suavizar (passadas)"),
        ["subdividir"] = (1f, 1f, "subdividir (mais triângulos)"),
        ["reduzir"] = (0.3f, 0.95f, "reduzir os triângulos (fração que fica)"),
        ["espelhar"] = (1f, 1f, "repetir tudo no outro lado"),
        ["por_peca"] = (1f, 1f, "pôr uma peça da biblioteca num encaixe"),
        ["tirar_peca"] = (1f, 1f, "tirar uma peça presa"),
    };

    /// <summary>O formato que a IA de texto tem de seguir (o llama.cpp força a resposta a caber nele).</summary>
    public static string Esquema() =>
        "{\"type\":\"object\",\"properties\":{\"operacoes\":{\"type\":\"array\",\"minItems\":1,\"maxItems\":6,\"items\":{\"type\":\"object\",\"properties\":{" +
        "\"op\":{\"type\":\"string\",\"enum\":[" + string.Join(",", Conhecidas.Keys.Select(k => "\"" + k + "\"")) + "]}," +
        "\"alvo\":{\"type\":\"string\"},\"valor\":{\"type\":\"number\"},\"eixo\":{\"type\":\"string\",\"enum\":[\"\",\"frente\",\"lado\",\"giro\"]}," +
        "\"peca\":{\"type\":\"string\"},\"encaixe\":{\"type\":\"string\"}},\"required\":[\"op\",\"alvo\",\"valor\"]}}},\"required\":[\"operacoes\"]}";

    /// <summary>Lê a lista que a IA de texto devolveu (o texto pode ter "[end of text]" depois).</summary>
    public static List<OperacaoMalha> Ler(string saida)
    {
        int a = saida.IndexOf('{'), b = saida.LastIndexOf('}');
        if (a < 0 || b <= a) throw new IaException("A IA de texto não devolveu a lista de operações.");
        try
        {
            using JsonDocument doc = JsonDocument.Parse(saida[a..(b + 1)]);
            if (!doc.RootElement.TryGetProperty("operacoes", out JsonElement ops) || ops.ValueKind != JsonValueKind.Array)
                throw new IaException("A resposta não tem a lista \"operacoes\".");
            var r = new List<OperacaoMalha>();
            foreach (JsonElement o in ops.EnumerateArray())
            {
                string S(string k) => o.TryGetProperty(k, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";
                float valor = o.TryGetProperty("valor", out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : 1;
                r.Add(new OperacaoMalha(S("op"), S("alvo"), valor, S("eixo"), S("peca"), S("encaixe")));
            }
            return r;
        }
        catch (JsonException ex)
        {
            throw new IaException("A IA de texto devolveu um JSON quebrado: " + ex.Message);
        }
    }

    /// <summary>
    /// Confere a lista: a operação existe, o alvo é uma região ou um osso de edição do personagem, o valor está na faixa,
    /// o eixo vale, a peça existe (na biblioteca para pôr; presa para tirar) e o encaixe existe. Devolve os problemas
    /// (vazio = pode aplicar).
    /// </summary>
    public static List<string> Conferir(PersonagemEditavel p, IReadOnlyList<OperacaoMalha> ops, BibliotecaPartes? biblioteca = null)
    {
        var r = new List<string>();
        if (ops.Count == 0) r.Add("a lista de operações está vazia");
        EsqueletoEditado e = p.Edicao;
        var encaixes = Encaixes.Ajustar(e).Select(x => x.Nome).ToHashSet();
        foreach (OperacaoMalha o in ops)
        {
            if (!Conhecidas.TryGetValue(o.Op, out var faixa))
            {
                r.Add($"\"{o.Op}\" não é uma operação que o editor conhece");
                continue;
            }
            if (o.Op is "por_peca")
            {
                if (biblioteca == null || !biblioteca.Existe(o.Peca)) r.Add($"a peça \"{o.Peca}\" não está na biblioteca");
                if (!encaixes.Contains(o.Encaixe)) r.Add($"o encaixe \"{o.Encaixe}\" não existe ({string.Join(", ", encaixes)})");
                continue;
            }
            if (o.Op is "tirar_peca")
            {
                if (!p.Pecas.Any(x => x.Nome == o.Peca)) r.Add($"a peça \"{o.Peca}\" não está presa no personagem");
                continue;
            }
            if (o.Op is "espelhar") continue;
            if (e.Regiao(o.Alvo) < 0 && e.Osso(o.Alvo) < 0) r.Add($"\"{o.Alvo}\" não é uma parte nem uma região deste personagem");
            if (o.Valor < faixa.Min - 1e-4f || o.Valor > faixa.Max + 1e-4f)
                r.Add(string.Create(CultureInfo.InvariantCulture, $"{o.Op} {o.Alvo}: o valor {o.Valor:0.##} fica fora de {faixa.Min:0.##} a {faixa.Max:0.##}"));
            if (o.Op == "inclinar" && o.Eixo is not ("frente" or "lado" or "giro")) r.Add($"inclinar {o.Alvo}: o eixo tem de ser frente, lado ou giro");
        }
        return r;
    }

    /// <summary>O texto sem acento e em minúsculas (para achar as palavras do pedido).</summary>
    public static string SemAcento(string s)
    {
        string d = s.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        return new string([.. d.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)]);
    }

    /// <summary>
    /// O intérprete próprio dos pedidos comuns em português (antes da IA de texto, que erra os simples): as palavras de cada
    /// operação, a intensidade ("um pouco", "muito") e os dois lados. Null = o pedido não tem nenhuma palavra conhecida
    /// (aí vai para a IA). O valor de cada intensidade fica dentro da faixa da operação.
    /// </summary>
    public static List<OperacaoMalha>? Interpretar(string pedido, string alvo)
    {
        string t = " " + SemAcento(pedido) + " ";
        bool Tem(params string[] ps) => ps.Any(x => t.Contains(x, StringComparison.Ordinal));
        int forca = Tem("um pouco", "pouquinho", "levemente", "ligeiramente", "de leve") ? 0 : Tem("muito", "bem ", "bastante", "enorme", "demais", "exagerad") ? 2 : 1;
        float F(float a, float b, float c) => forca == 0 ? a : forca == 2 ? c : b;
        var r = new List<OperacaoMalha>();
        if (Tem("engross", "mais gross", "muscul", "forte", "inchad", "bombad", "volumos")) r.Add(new("engrossar", alvo, F(1.12f, 1.25f, 1.45f)));
        else if (Tem("afin", "mais fin", "magr", "emagrec", "esguio")) r.Add(new("afinar", alvo, F(0.92f, 0.85f, 0.72f)));
        if (Tem("encurt", "mais curt")) r.Add(new("alongar", alvo, F(0.93f, 0.86f, 0.72f)));
        else if (Tem("along", "mais comprid", "mais long", "estic", "comprido", "longo")) r.Add(new("alongar", alvo, F(1.1f, 1.2f, 1.4f)));
        if (Tem("diminu", "menor", "pequen", "encolh")) r.Add(new("escalar", alvo, F(0.94f, 0.88f, 0.72f)));
        else if (Tem("aument", "maior", "grande", "cresc")) r.Add(new("escalar", alvo, F(1.08f, 1.15f, 1.35f)));
        if (Tem("inclin", "torto", "torta", "pend", "tombad", "gir", "torc"))
        {
            string eixo = Tem("gir", "torc") ? "giro" : Tem("frente", "tras", "baixo", "cima") ? "frente" : "lado";
            float s = Tem("tras", "esquerd", "cima") ? -1 : 1;
            r.Add(new("inclinar", alvo, s * F(8, 15, 30), eixo));
        }
        if (Tem("suaviz", "alis", " liso", " lisa", "sem quina")) r.Add(new("suavizar", alvo, F(1, 2, 4)));
        if (Tem("subdivid", "mais detalh", "mais triang", "arredond")) r.Add(new("subdividir", alvo));
        else if (Tem("reduz", "simplific", "menos triang", "menos detalh", "mais leve")) r.Add(new("reduzir", alvo, F(0.8f, 0.6f, 0.4f)));
        if (r.Count == 0) return null;
        if (Tem(" dois ", " duas ", "ambos", "ambas", "espelh", "outro lado", " os 2 ", " as 2 ", "dos dois", "das duas")) r.Add(new("espelhar"));
        return r;
    }

    /// <summary>A lista em português, uma linha por operação (o que aparece antes de aplicar).</summary>
    public static List<string> Descrever(IReadOnlyList<OperacaoMalha> ops) => [.. ops.Select(o => o.Op switch
    {
        "escalar" => string.Create(CultureInfo.InvariantCulture, $"Escalar {o.Alvo} para {o.Valor * 100:0}%"),
        "alongar" => string.Create(CultureInfo.InvariantCulture, $"Alongar {o.Alvo} para {o.Valor * 100:0}% do comprimento"),
        "engrossar" => string.Create(CultureInfo.InvariantCulture, $"Engrossar {o.Alvo} em {(o.Valor - 1) * 100:0}%"),
        "afinar" => string.Create(CultureInfo.InvariantCulture, $"Afinar {o.Alvo} em {(1 - o.Valor) * 100:0}%"),
        "inclinar" => string.Create(CultureInfo.InvariantCulture, $"Inclinar {o.Alvo} {o.Valor:0}° ({o.Eixo})"),
        "suavizar" => string.Create(CultureInfo.InvariantCulture, $"Suavizar {o.Alvo} ({o.Valor:0} passadas)"),
        "subdividir" => $"Subdividir {o.Alvo} (mais triângulos)",
        "reduzir" => string.Create(CultureInfo.InvariantCulture, $"Reduzir os triângulos de {o.Alvo} para {o.Valor * 100:0}%"),
        "espelhar" => "Repetir tudo no outro lado",
        "por_peca" => $"Pôr a peça {o.Peca} no encaixe {o.Encaixe}",
        "tirar_peca" => $"Tirar a peça {o.Peca}",
        _ => o.Op,
    })];

    /// <summary>O nome do outro lado (E ↔ D no fim do nome; "Polegar1E" ↔ "Polegar1D").</summary>
    public static string Espelho(string nome) => nome.EndsWith('E') ? nome[..^1] + "D" : nome.EndsWith('D') ? nome[..^1] + "E" : nome;

    /// <summary>
    /// Aplica a lista (já conferida) no personagem. "espelhar" repete as outras operações no lado oposto. Lança
    /// <see cref="IaException"/> se a lista tiver problemas.
    /// </summary>
    public static void Aplicar(PersonagemEditavel p, IReadOnlyList<OperacaoMalha> ops, BibliotecaPartes? biblioteca = null)
    {
        List<string> probs = Conferir(p, ops, biblioteca);
        if (probs.Count > 0) throw new IaException("A lista de operações tem problemas: " + string.Join("; ", probs));
        var todas = new List<OperacaoMalha>(ops.Where(o => o.Op != "espelhar"));
        if (ops.Any(o => o.Op == "espelhar"))
            todas.AddRange(ops.Where(o => o.Op is not ("espelhar" or "por_peca" or "tirar_peca") && Espelho(o.Alvo) != o.Alvo)
                .Select(o => o with { Alvo = Espelho(o.Alvo), Valor = o.Op == "inclinar" && o.Eixo is "lado" or "giro" ? -o.Valor : o.Valor }));
        foreach (OperacaoMalha o in todas) Uma(p, o, biblioteca);
    }

    /// <summary>O que a operação mexe: o peso de cada vértice, o ponto fixo, o eixo do osso e o comprimento dele.</summary>
    private sealed record Alcance(float[] W, Vector3 Centro, Vector3 Eixo, float Comprimento, Vector3 Inicio, HashSet<int>? OssosDentro);

    /// <summary>O que a operação pega de um osso: só ele, a parte (os de baixo no mesmo osso do console) ou tudo de baixo.</summary>
    private enum Pega
    {
        SoOOsso,
        Parte,
        TudoDeBaixo,
    }

    private static Alcance Alvo(PersonagemEditavel p, string alvo, Pega pega)
    {
        EsqueletoEditado e = p.Edicao;
        int r = e.Regiao(alvo);
        if (r >= 0)
        {
            RegiaoEditada rg = e.Regioes[r];
            OssoEditado o = e.Ossos[rg.Osso];
            Vector3 eixo = Vector3.Normalize(o.Fim - o.Inicio + new Vector3(0, 1e-6f, 0));
            return new Alcance(e.PesoRegiao(r, p.Pos), rg.Centro, eixo, (o.Fim - o.Inicio).Length(), o.Inicio, null);
        }
        int b = e.Osso(alvo);
        OssoEditado ob = e.Ossos[b];
        HashSet<int> dentro = pega switch { Pega.TudoDeBaixo => e.Descendentes(b), Pega.Parte => e.DescendentesMesmaBase(b), _ => [b] };
        var w = new float[p.Pos.Count];
        for (int v = 0; v < w.Length; v++)
        {
            var (os, ps) = e.Pesos[v];
            for (int k = 0; k < os.Length; k++)
                if (dentro.Contains(os[k])) w[v] += ps[k];
            w[v] = MathF.Min(1, w[v]);
        }
        Vector3 ex = ob.Fim - ob.Inicio;
        float l = ex.Length();
        return new Alcance(w, ob.Inicio, l > 1e-6f ? ex / l : Vector3.UnitY, l, ob.Inicio, dentro);
    }

    private static Vector3 MaisPertoNoSegmento(Vector3 q, Vector3 a, Vector3 eixo, float l) => a + eixo * Math.Clamp(Vector3.Dot(q - a, eixo), 0, l);

    private static void Uma(PersonagemEditavel p, OperacaoMalha o, BibliotecaPartes? biblioteca)
    {
        switch (o.Op)
        {
            case "por_peca":
                PecaPresa nova = biblioteca!.Carregar(o.Peca);
                nova.Encaixe = o.Encaixe;
                p.Pecas.RemoveAll(x => x.Nome == nova.Nome);
                p.Pecas.Add(nova);
                return;
            case "tirar_peca":
                p.Pecas.RemoveAll(x => x.Nome == o.Peca);
                return;
            case "subdividir":
                Subdividir(p, Alvo(p, o.Alvo, Pega.Parte).W);
                p.Mudou();
                return;
            case "reduzir":
                ReduzirRegiao(p, Alvo(p, o.Alvo, Pega.Parte).W, o.Valor);
                p.Mudou();
                return;
            case "suavizar":
                {
                    float[] w = Alvo(p, o.Alvo, Pega.Parte).W;
                    for (int k = 0; k < (int)MathF.Round(o.Valor); k++) Suavizar(p, w, 0.5f);
                    p.Mudou();
                    return;
                }
        }
        // as deformações: o campo leva cada ponto (com o peso dele na parte) para o lugar novo
        // escalar, alongar e inclinar levam o que está pendurado (a mão vai junto quando o braço alonga); engrossar e
        // afinar mexem só em volta do osso
        Alcance a = Alvo(p, o.Alvo, o.Op is "escalar" or "alongar" or "inclinar" ? Pega.TudoDeBaixo : Pega.SoOOsso);
        Func<Vector3, float, Vector3> campo = o.Op switch
        {
            "escalar" => (q, w) => q + (a.Centro + (q - a.Centro) * o.Valor - q) * w,
            "alongar" => (q, w) =>
            {
                float t = Vector3.Dot(q - a.Inicio, a.Eixo);
                // numa parte, o que passa do fim do osso só anda (a mão vai junto quando o antebraço alonga)
                float tc = a.OssosDentro != null ? Math.Clamp(t, 0, a.Comprimento) : Vector3.Dot(q - a.Centro, a.Eixo);
                return q + a.Eixo * (tc * (o.Valor - 1) * w);
            },
            "engrossar" or "afinar" => (q, w) =>
            {
                Vector3 c = MaisPertoNoSegmento(q, a.Inicio, a.Eixo, a.Comprimento);
                return c + (q - c) * (1 + (o.Valor - 1) * w);
            },
            "inclinar" => (q, w) =>
            {
                Vector3 eixoGiro = o.Eixo switch
                {
                    "frente" => Vector3.Normalize(Vector3.Cross(a.Eixo, Vector3.UnitZ) + new Vector3(1e-6f, 0, 0)),
                    "lado" => Vector3.UnitZ,
                    _ => a.Eixo,
                };
                var giro = Matrix4x4.CreateFromAxisAngle(eixoGiro, o.Valor * w * MathF.PI / 180);
                return a.Centro + Vector3.Transform(q - a.Centro, giro);
            },
            _ => throw new IaException($"Operação desconhecida: {o.Op}"),
        };
        for (int v = 0; v < p.Pos.Count; v++)
            if (a.W[v] > 0) p.Pos[v] = campo(p.Pos[v], a.W[v]);
        // a borda: uma passada de suavização só na faixa entre dentro e fora (sem degrau)
        var borda = new float[a.W.Length];
        for (int v = 0; v < borda.Length; v++) borda[v] = 4 * a.W[v] * (1 - a.W[v]);
        Suavizar(p, borda, 0.5f);
        // as juntas dos ossos do console que ficam dentro da parte acompanham (não a do próprio osso: ela é o pivô)
        if (a.OssosDentro != null)
        {
            EsqueletoEditado e = p.Edicao;
            int alvoOsso = e.Osso(o.Alvo);
            var dentroNomes = a.OssosDentro.Where(b => b != alvoOsso).Select(b => e.Ossos[b].Nome).ToHashSet(StringComparer.Ordinal);
            p.MoverJuntas((b, j) => dentroNomes.Contains(p.Rig.Ossos[b].Nome) ? campo(j, 1) : j);
        }
        // as expressões seguem a malha nas escalas (o deslocamento cresce junto)
        if (o.Op == "escalar")
            foreach (IaGlbMorph m in p.Expressoes)
                for (int v = 0; v < m.Delta.Length; v++) m.Delta[v] *= 1 + (o.Valor - 1) * a.W[v];
        p.Mudou();
    }

    // ------------------------------------------------------------------ suavizar, subdividir e reduzir

    private static List<int>[] Vizinhos(PersonagemEditavel p)
    {
        var viz = Enumerable.Range(0, p.Pos.Count).Select(_ => new List<int>()).ToArray();
        foreach (var (a, b, c) in p.Tris)
        {
            viz[a].Add(b); viz[a].Add(c);
            viz[b].Add(a); viz[b].Add(c);
            viz[c].Add(a); viz[c].Add(b);
        }
        return viz;
    }

    /// <summary>Uma passada de suavização (cada vértice anda para a média dos vizinhos), na força <paramref name="forca"/> vezes o peso.</summary>
    public static void Suavizar(PersonagemEditavel p, float[] w, float forca)
    {
        List<int>[] viz = Vizinhos(p);
        var novo = p.Pos.ToArray();
        for (int v = 0; v < novo.Length; v++)
        {
            if (w[v] <= 0 || viz[v].Count == 0) continue;
            Vector3 m = Vector3.Zero;
            foreach (int u in viz[v]) m += p.Pos[u];
            m /= viz[v].Count;
            novo[v] = Vector3.Lerp(p.Pos[v], m, forca * MathF.Min(1, w[v]));
        }
        p.Pos = [.. novo];
    }

    /// <summary>
    /// Subdivide a região: cada aresta com os dois vértices dentro (peso acima de 0,5) ganha um vértice no meio, e cada
    /// triângulo vira 2, 3 ou 4 pelos meios dele (sem rachar a malha). O vértice novo leva a média da cor, dos pesos e
    /// das expressões; o S,T de cada canto é o meio do S,T.
    /// </summary>
    public static void Subdividir(PersonagemEditavel p, float[] w)
    {
        var meio = new Dictionary<(int, int), int>();
        static (int, int) K(int a, int b) => a < b ? (a, b) : (b, a);
        int Meio(int a, int b)
        {
            if (meio.TryGetValue(K(a, b), out int m)) return m;
            p.Pos.Add((p.Pos[a] + p.Pos[b]) / 2);
            p.Cor.Add((p.Cor[a] + p.Cor[b]) / 2);
            p.Rig.Pesos.Add(MediaPesos(p.Rig.Pesos[a], p.Rig.Pesos[b]));
            for (int i = 0; i < p.Expressoes.Count; i++)
                p.Expressoes[i] = p.Expressoes[i] with { Delta = [.. p.Expressoes[i].Delta, (p.Expressoes[i].Delta[a] + p.Expressoes[i].Delta[b]) / 2] };
            return meio[K(a, b)] = p.Pos.Count - 1;
        }
        bool Corta(int a, int b) => w[a] > 0.5f && w[b] > 0.5f;
        var tris = new List<(int, int, int)>();
        var st = new List<Vector2[]?>();
        var faixa = new List<FaixaCor>();
        for (int t = 0; t < p.Tris.Count; t++)
        {
            var (a, b, c) = p.Tris[t];
            Vector2[]? s = p.St[t];
            bool ab = Corta(a, b), bc = Corta(b, c), ca = Corta(c, a);
            void Add(int x, int y, int z, Vector2? sx, Vector2? sy, Vector2? sz)
            {
                tris.Add((x, y, z));
                st.Add(s == null ? null : [sx!.Value, sy!.Value, sz!.Value]);
                faixa.Add(p.FaixaTri[t]);
            }
            Vector2? sa = s?[0], sb = s?[1], sc = s?[2];
            Vector2? M(Vector2? x, Vector2? y) => x == null ? null : (x.Value + y!.Value) / 2;
            int n = (ab ? 1 : 0) + (bc ? 1 : 0) + (ca ? 1 : 0);
            if (n == 0)
            {
                Add(a, b, c, sa, sb, sc);
            }
            else if (n == 3)
            {
                int mab = Meio(a, b), mbc = Meio(b, c), mca = Meio(c, a);
                Vector2? tab = M(sa, sb), tbc = M(sb, sc), tca = M(sc, sa);
                Add(a, mab, mca, sa, tab, tca);
                Add(mab, b, mbc, tab, sb, tbc);
                Add(mca, mbc, c, tca, tbc, sc);
                Add(mab, mbc, mca, tab, tbc, tca);
            }
            else if (n == 1)
            {
                // gira os cantos para a aresta cortada ser a (x, y)
                var (x, y, z, sx, sy, sz) = ab ? (a, b, c, sa, sb, sc) : bc ? (b, c, a, sb, sc, sa) : (c, a, b, sc, sa, sb);
                int m = Meio(x, y);
                Vector2? tm = M(sx, sy);
                Add(x, m, z, sx, tm, sz);
                Add(m, y, z, tm, sy, sz);
            }
            else
            {
                // duas cortadas: gira para a que fica inteira ser a (z, x)
                var (x, y, z, sx, sy, sz) = !ca ? (a, b, c, sa, sb, sc) : !ab ? (b, c, a, sb, sc, sa) : (c, a, b, sc, sa, sb);
                int mxy = Meio(x, y), myz = Meio(y, z);
                Vector2? txy = M(sx, sy), tyz = M(sy, sz);
                Add(mxy, y, myz, txy, sy, tyz);
                Add(x, mxy, myz, sx, txy, tyz);
                Add(x, myz, z, sx, tyz, sz);
            }
        }
        p.Tris = tris;
        p.St = st;
        p.FaixaTri = faixa;
    }

    private static (int[], float[]) MediaPesos((int[] Ossos, float[] Pesos) a, (int[] Ossos, float[] Pesos) b)
    {
        var d = new Dictionary<int, float>();
        for (int k = 0; k < a.Ossos.Length; k++) d[a.Ossos[k]] = d.GetValueOrDefault(a.Ossos[k]) + a.Pesos[k] / 2;
        for (int k = 0; k < b.Ossos.Length; k++) d[b.Ossos[k]] = d.GetValueOrDefault(b.Ossos[k]) + b.Pesos[k] / 2;
        var top = d.OrderByDescending(x => x.Value).Take(2).ToList();
        float s = top.Sum(x => x.Value);
        return ([.. top.Select(x => x.Key)], [.. top.Select(x => x.Value / s)]);
    }

    /// <summary>
    /// Reduz os triângulos da região para a fração <paramref name="fica"/>: junta as arestas mais curtas de dentro (os dois
    /// vértices com peso acima de 0,5 e fora da borda da região), uma de cada vez, no meio delas. A borda não muda, então
    /// a região continua colada no resto.
    /// </summary>
    public static void ReduzirRegiao(PersonagemEditavel p, float[] w, float fica)
    {
        int naRegiao = p.Tris.Count(t => w[t.A] > 0.5f && w[t.B] > 0.5f && w[t.C] > 0.5f);
        int alvo = (int)(naRegiao * fica);
        List<int>[] viz = Vizinhos(p);
        // a borda da região: o vértice de dentro com um vizinho de fora
        var borda = new bool[p.Pos.Count];
        for (int v = 0; v < borda.Length; v++) borda[v] = w[v] <= 0.5f || viz[v].Any(u => w[u] <= 0.5f);
        var para = Enumerable.Range(0, p.Pos.Count).ToArray();
        int Raiz(int v)
        {
            while (para[v] != v) v = para[v] = para[para[v]];
            return v;
        }
        var tris = p.Tris.ToList();
        int conta = naRegiao;
        // as arestas de dentro, da mais curta para a mais longa
        var arestas = new SortedSet<(float, int, int)>();
        foreach (var (a, b, c) in tris)
            foreach (var (x, y) in new[] { (a, b), (b, c), (c, a) })
                if (x < y && !borda[x] && !borda[y]) arestas.Add((Vector3.Distance(p.Pos[x], p.Pos[y]), x, y));
        var morto = new bool[p.Pos.Count];
        foreach (var (_, x0, y0) in arestas.ToList())
        {
            if (conta <= alvo) break;
            int x = Raiz(x0), y = Raiz(y0);
            if (x == y || morto[x] || morto[y]) continue;
            // junta y em x, no meio
            p.Pos[x] = (p.Pos[x] + p.Pos[y]) / 2;
            p.Cor[x] = (p.Cor[x] + p.Cor[y]) / 2;
            para[y] = x;
            morto[y] = true;
            // os triângulos que somem (os que tinham a aresta)
            int antes = 0, depois = 0;
            for (int t = 0; t < tris.Count; t++)
            {
                var (a, b, c) = tris[t];
                int ra = Raiz(a), rb = Raiz(b), rc = Raiz(c);
                bool tinha = a != b && b != c && a != c;
                bool fica2 = ra != rb && rb != rc && ra != rc;
                if (tinha) antes++;
                if (fica2) depois++;
                tris[t] = (ra, rb, rc);
            }
            conta -= antes - depois;
        }
        // tira os degenerados e os vértices que sobraram
        var nt = new List<(int, int, int)>();
        var ns = new List<Vector2[]?>();
        var nf = new List<FaixaCor>();
        for (int t = 0; t < tris.Count; t++)
        {
            var (a, b, c) = (Raiz(tris[t].Item1), Raiz(tris[t].Item2), Raiz(tris[t].Item3));
            if (a == b || b == c || a == c) continue;
            nt.Add((a, b, c));
            ns.Add(p.St[t]);
            nf.Add(p.FaixaTri[t]);
        }
        var usado = new bool[p.Pos.Count];
        foreach (var (a, b, c) in nt) usado[a] = usado[b] = usado[c] = true;
        var novo = new int[p.Pos.Count];
        int k = 0;
        for (int v = 0; v < novo.Length; v++) novo[v] = usado[v] ? k++ : -1;
        p.Pos = [.. p.Pos.Where((_, v) => usado[v])];
        p.Cor = [.. p.Cor.Where((_, v) => usado[v])];
        p.Rig = new IaRigResultado(p.Rig.Ossos, [.. p.Rig.Pesos.Where((_, v) => usado[v])], p.Rig.Clipes, p.Rig.Ajuste);
        p.Expressoes = [.. p.Expressoes.Select(m => m with { Delta = [.. m.Delta.Where((_, v) => usado[v])] })];
        p.Tris = [.. nt.Select(t => (novo[t.Item1], novo[t.Item2], novo[t.Item3]))];
        p.St = ns;
        p.FaixaTri = nf;
    }

    // ------------------------------------------------------------------ o orçamento

    /// <summary>
    /// Confere o orçamento do destino: null = cabe; senão o motivo (o editor oferece reduzir a malha ou desfazer a
    /// mudança).
    /// </summary>
    public static string? PassaDoOrcamento(PersonagemEditavel p, DestinoPersonagem d)
    {
        int lim = Limite(d), t = p.Triangulos;
        string onde = d switch { DestinoPersonagem.Ps2Jogador => "o jogador do PS2", DestinoPersonagem.Ps2Ator => "um ator do PS2", _ => "um personagem do PS1" };
        return t <= lim ? null : $"{t} triângulos: passa do limite de {lim} para {onde}";
    }

    /// <summary>O limite de triângulos de cada destino do personagem.</summary>
    public static int Limite(DestinoPersonagem d) => d switch
    {
        DestinoPersonagem.Ps2Jogador => IaHumano.MaxTriangulos,
        DestinoPersonagem.Ps2Ator => IaHumano.MaxTriangulosAtor,
        _ => World.CharacterBuilder.MaxTriangles,
    };
}

/// <summary>Para onde vai o personagem (o orçamento muda).</summary>
public enum DestinoPersonagem
{
    Ps2Jogador,
    Ps2Ator,
    Ps1,
}
