using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;

namespace Ps1Engine.Core.Producao.Editor;

/// <summary>
/// O histórico do editor (item 53e): cada mudança guarda o personagem de antes; desfazer e refazer andam nessa fila, e
/// o antes/depois da última conversa fica à mão para comparar.
/// </summary>
public sealed class Historico
{
    private readonly List<(string Texto, PersonagemEditavel Estado)> _passos = [];
    private int _atual = -1;

    /// <summary>O máximo de passos guardados (cada um é uma cópia do personagem).</summary>
    public const int Maximo = 40;

    public Historico(PersonagemEditavel inicio)
    {
        _passos.Add(("abrir", inicio.Clone()));
        _atual = 0;
    }

    /// <summary>O personagem de agora.</summary>
    public PersonagemEditavel Atual => _passos[_atual].Estado;

    public bool PodeDesfazer => _atual > 0;
    public bool PodeRefazer => _atual < _passos.Count - 1;

    /// <summary>A descrição de cada passo, do mais velho ao de agora.</summary>
    public IReadOnlyList<string> Passos => [.. _passos.Take(_atual + 1).Select(p => p.Texto)];

    /// <summary>
    /// Faz uma mudança numa cópia do personagem de agora: se <paramref name="mudar"/> não lança, a cópia vira o passo
    /// novo (o refazer some); se lança, nada muda.
    /// </summary>
    public PersonagemEditavel Mudar(string texto, Action<PersonagemEditavel> mudar)
    {
        PersonagemEditavel c = Atual.Clone();
        mudar(c);
        c.Mudou();
        _passos.RemoveRange(_atual + 1, _passos.Count - _atual - 1);
        _passos.Add((texto, c));
        if (_passos.Count > Maximo) _passos.RemoveAt(1); // o 1º (abrir) fica
        _atual = _passos.Count - 1;
        return c;
    }

    public PersonagemEditavel Desfazer()
    {
        if (PodeDesfazer) _atual--;
        return Atual;
    }

    public PersonagemEditavel Refazer()
    {
        if (PodeRefazer) _atual++;
        return Atual;
    }

    /// <summary>O antes e o depois do último passo (null se não houve mudança).</summary>
    public (PersonagemEditavel Antes, PersonagemEditavel Depois, string Texto)? AntesDepois =>
        _atual > 0 ? (_passos[_atual - 1].Estado, _passos[_atual].Estado, _passos[_atual].Texto) : null;
}

/// <summary>
/// A biblioteca de partes (item 53e): guardar uma peça (uma arma, um chapéu) ou uma parte do corpo (uma cabeça) e usar de
/// novo em outro personagem, por um encaixe. Cada peça é um arquivo <c>&lt;nome&gt;.peca.json</c> na pasta.
/// </summary>
public sealed class BibliotecaPartes(string pasta)
{
    public const string Extensao = ".peca.json";

    public string Pasta { get; } = pasta;

    private string Arquivo(string nome) => Path.Combine(Pasta, IaOrquestrador.Slug(nome) + Extensao);

    public bool Existe(string nome) => nome.Length > 0 && File.Exists(Arquivo(nome));

    /// <summary>Os nomes guardados.</summary>
    public List<string> Nomes() => Directory.Exists(Pasta)
        ? [.. Directory.GetFiles(Pasta, "*" + Extensao).Select(f => JsonNode.Parse(File.ReadAllText(f))?["nome"]?.GetValue<string>() ?? Path.GetFileName(f)[..^Extensao.Length]).Order()]
        : [];

    private static JsonArray Vs(IEnumerable<Vector3> vs) => [.. vs.SelectMany(v => new[] { v.X, v.Y, v.Z }).Select(x => (JsonNode)x)];

    private static List<Vector3> Vs(JsonNode? n)
    {
        float[] f = [.. n!.AsArray().Select(x => x!.GetValue<float>())];
        return [.. Enumerable.Range(0, f.Length / 3).Select(i => new Vector3(f[i * 3], f[i * 3 + 1], f[i * 3 + 2]))];
    }

    /// <summary>Guarda a peça (o ajuste fino fica no espaço dela).</summary>
    public string Guardar(PecaPresa p)
    {
        Directory.CreateDirectory(Pasta);
        Matrix4x4 aj = p.Ajuste();
        var j = new JsonObject
        {
            ["nome"] = p.Nome, ["encaixe"] = p.Encaixe, ["tipo"] = p.Tipo, ["faixa"] = (int)p.Faixa,
            ["pos"] = Vs(p.Pos.Select(v => Vector3.Transform(v, aj))),
            ["tris"] = new JsonArray([.. p.Tris.SelectMany(t => new[] { t.A, t.B, t.C }).Select(x => (JsonNode)x)]),
            ["cor"] = Vs(p.CorTri),
        };
        string f = Arquivo(p.Nome);
        File.WriteAllText(f, j.ToJsonString());
        return f;
    }

    public PecaPresa Carregar(string nome)
    {
        if (!Existe(nome)) throw new IaException($"A peça \"{nome}\" não está na biblioteca.");
        JsonNode j = JsonNode.Parse(File.ReadAllText(Arquivo(nome)))!;
        int[] t = [.. j["tris"]!.AsArray().Select(x => x!.GetValue<int>())];
        return new PecaPresa
        {
            Nome = j["nome"]!.GetValue<string>(), Encaixe = j["encaixe"]!.GetValue<string>(), Tipo = j["tipo"]?.GetValue<string>() ?? "",
            Faixa = (FaixaCor)j["faixa"]!.GetValue<int>(), Pos = Vs(j["pos"]), CorTri = Vs(j["cor"]),
            Tris = [.. Enumerable.Range(0, t.Length / 3).Select(i => (t[i * 3], t[i * 3 + 1], t[i * 3 + 2]))],
        };
    }

    /// <summary>
    /// Guarda uma parte do corpo (os triângulos de peso acima de 0,5 na região ou no osso de edição <paramref name="alvo"/>)
    /// como peça presa ao encaixe <paramref name="encaixe"/>, no espaço dele (para pôr em outro personagem).
    /// </summary>
    public string GuardarParte(PersonagemEditavel p, string alvo, string encaixe, string nome)
    {
        EsqueletoEditado e = p.Edicao;
        float[] w = e.Regiao(alvo) is int r and >= 0 ? e.PesoRegiao(r, p.Pos)
            : e.Osso(alvo) is int b and >= 0 ? e.PesoParte(b, p.Pos.Count)
            : throw new IaException($"\"{alvo}\" não é uma parte nem uma região deste personagem.");
        EncaixeEditado enc = Encaixes.Ajustar(e).FirstOrDefault(x => x.Nome == encaixe) ?? throw new IaException($"O encaixe \"{encaixe}\" não existe.");
        Matrix4x4.Invert(enc.Espaco, out Matrix4x4 inv);
        var mapa = new Dictionary<int, int>();
        var peca = new PecaPresa { Nome = nome, Encaixe = encaixe };
        for (int t = 0; t < p.Tris.Count; t++)
        {
            var (a, bb, c) = p.Tris[t];
            if (w[a] <= 0.5f || w[bb] <= 0.5f || w[c] <= 0.5f) continue;
            int V(int v)
            {
                if (mapa.TryGetValue(v, out int i)) return i;
                peca.Pos.Add(Vector3.Transform(p.Pos[v], inv));
                return mapa[v] = peca.Pos.Count - 1;
            }
            peca.Tris.Add((V(a), V(bb), V(c)));
            peca.CorTri.Add(p.CorDoTri(t));
        }
        if (peca.Tris.Count == 0) throw new IaException($"A parte \"{alvo}\" não tem triângulos para guardar.");
        return Guardar(peca);
    }
}

/// <summary>Uma variação de NPC: o personagem e o que mudou nele.</summary>
public sealed record VariacaoNpc(PersonagemEditavel Personagem, string Descricao);

/// <summary>
/// As variações de NPC (item 53e): N moradores diferentes de um só, trocando as proporções (altura, pernas, cabeça,
/// barriga, braços), as cores das faixas (pele, cabelo, roupa 1 e 2: no console, só a paleta muda) e os acessórios da
/// biblioteca, sempre dentro do orçamento do console. A mesma semente dá as mesmas variações.
/// </summary>
public static class Variacoes
{
    /// <summary>Os tons de pele (do mais claro ao mais escuro) e de cabelo que as variações sorteiam.</summary>
    public static readonly Vector3[] Peles =
    [
        new(0.96f, 0.80f, 0.69f), new(0.91f, 0.72f, 0.58f), new(0.80f, 0.60f, 0.45f), new(0.66f, 0.47f, 0.33f),
        new(0.52f, 0.36f, 0.24f), new(0.38f, 0.25f, 0.17f), new(0.27f, 0.18f, 0.12f),
    ];

    public static readonly Vector3[] Cabelos =
    [
        new(0.08f, 0.06f, 0.05f), new(0.25f, 0.16f, 0.09f), new(0.45f, 0.30f, 0.15f), new(0.80f, 0.65f, 0.35f),
        new(0.55f, 0.20f, 0.08f), new(0.70f, 0.70f, 0.70f), new(0.92f, 0.92f, 0.90f),
    ];

    public static readonly Vector3[] Roupas =
    [
        new(0.20f, 0.25f, 0.45f), new(0.45f, 0.15f, 0.12f), new(0.25f, 0.35f, 0.20f), new(0.50f, 0.42f, 0.30f),
        new(0.30f, 0.30f, 0.32f), new(0.60f, 0.55f, 0.20f), new(0.15f, 0.15f, 0.15f), new(0.55f, 0.50f, 0.48f),
    ];

    /// <summary>
    /// <paramref name="n"/> variações de <paramref name="p"/>. <paramref name="forma"/> = mudar as proporções (senão só as
    /// cores e os acessórios). Os acessórios vêm da <paramref name="biblioteca"/> (os que têm encaixe neste personagem).
    /// </summary>
    public static List<VariacaoNpc> Gerar(PersonagemEditavel p, int n, int semente, DestinoPersonagem destino, bool forma = true, BibliotecaPartes? biblioteca = null)
    {
        if (n < 1 || n > 32) throw new IaException("Peça de 1 a 32 variações.");
        var rnd = new Random(semente);
        float F(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        int limite = MalhaOps.Limite(destino);
        var encaixes = Encaixes.Ajustar(p.Edicao).Select(x => x.Nome).ToHashSet();
        var acessorios = biblioteca?.Nomes().Select(biblioteca.Carregar).Where(x => encaixes.Contains(x.Encaixe)).ToList() ?? [];
        bool gente = p.Edicao.Familia is FamiliaEdicao.Humano or FamiliaEdicao.Monstro;
        var r = new List<VariacaoNpc>();
        for (int i = 0; i < n; i++)
        {
            PersonagemEditavel v = p.Clone();
            var o = new List<string>();
            if (forma && gente)
            {
                var ops = new List<OperacaoMalha>
                {
                    new("alongar", "CoxaE", F(0.92f, 1.08f)), new("alongar", "CanelaE", F(0.92f, 1.08f)),
                    new("escalar", "Cabeça", F(0.93f, 1.07f)), new("engrossar", "Barriga", F(1f, 1.35f)),
                    new("engrossar", "BícepsE", F(1f, 1.2f)), new("espelhar"),
                };
                MalhaOps.Aplicar(v, ops);
                o.Add(string.Create(CultureInfo.InvariantCulture, $"pernas {ops[0].Valor:0.00}/{ops[1].Valor:0.00}, cabeça {ops[2].Valor:0.00}, barriga {ops[3].Valor:0.00}, braço {ops[4].Valor:0.00}"));
            }
            else if (forma)
            {
                MalhaOps.Aplicar(v, [new OperacaoMalha("escalar", v.Edicao.Ossos[0].Nome, F(0.9f, 1.1f))]);
            }
            v.CoresFaixa[FaixaCor.Roupa1] = Roupas[rnd.Next(Roupas.Length)];
            v.CoresFaixa[FaixaCor.Roupa2] = Roupas[rnd.Next(Roupas.Length)];
            if (gente)
            {
                v.CoresFaixa[FaixaCor.Pele] = Peles[rnd.Next(Peles.Length)];
                v.CoresFaixa[FaixaCor.Cabelo] = Cabelos[rnd.Next(Cabelos.Length)];
            }
            else
            {
                v.CoresFaixa[FaixaCor.Pele] = Roupas[rnd.Next(Roupas.Length)];
            }
            o.Add("cores: " + string.Join(", ", v.CoresFaixa.Select(kv => $"{kv.Key} #{(int)(kv.Value.X * 255):X2}{(int)(kv.Value.Y * 255):X2}{(int)(kv.Value.Z * 255):X2}")));
            if (acessorios.Count > 0 && rnd.NextDouble() < 0.6)
            {
                PecaPresa a = acessorios[rnd.Next(acessorios.Count)].Clone();
                if (v.Triangulos + a.Tris.Count <= limite)
                {
                    v.Pecas.RemoveAll(x => x.Encaixe == a.Encaixe);
                    v.Pecas.Add(a);
                    o.Add($"acessório {a.Nome} ({a.Encaixe})");
                }
            }
            if (v.Triangulos > limite) v = v.Reduzido(limite - v.Pecas.Sum(x => x.Tris.Count)).Also2(x => x.Pecas = v.Pecas);
            v.Nome = $"{p.Nome}_{i + 1}";
            v.Mudou();
            r.Add(new VariacaoNpc(v, string.Join("; ", o)));
        }
        return r;
    }

    private static PersonagemEditavel Also2(this PersonagemEditavel p, Action<PersonagemEditavel> a)
    {
        a(p);
        return p;
    }
}

/// <summary>
/// As expressões do rosto (item 53e): cada uma é uma lista de operações nas regiões do rosto, aplicada numa cópia; a
/// diferença de cada vértice vira um alvo de morph. No PS2 elas vão no .glb e o jogo mistura pelo <c>ps2.morph_pesos</c>
/// (DT-102, até 8, as 2 maiores ativas). No PS1 o rosto mexe pela peça da mandíbula (o lip-sync do 52b).
/// </summary>
public static class Expressoes
{
    /// <summary>As expressões prontas (a conversa pode pedir outras com as mesmas operações).</summary>
    public static readonly IReadOnlyDictionary<string, OperacaoMalha[]> Prontas = new Dictionary<string, OperacaoMalha[]>(StringComparer.Ordinal)
    {
        ["boca aberta"] = [new("inclinar", "Mandíbula", 14, "frente")],
        ["sorriso"] = [new("escalar", "Boca", 1.12f), new("alongar", "MaçãE", 1.06f), new("espelhar")],
        ["bravo"] = [new("inclinar", "SobrancelhaE", -10, "lado"), new("escalar", "Boca", 0.9f), new("espelhar")],
        ["surpresa"] = [new("escalar", "SobrancelhaE", 1.08f), new("inclinar", "Mandíbula", 9, "frente"), new("espelhar")],
        ["olhos fechados"] = [new("escalar", "OlhoE", 0.85f), new("espelhar")],
    };

    /// <summary>
    /// Cria (ou troca) a expressão <paramref name="nome"/> pelas operações: aplica numa cópia e guarda a diferença.
    /// Só operações que movem vértices (sem subdividir, reduzir ou peças: o morph precisa dos mesmos vértices).
    /// </summary>
    public static IaGlbMorph Criar(PersonagemEditavel p, string nome, IReadOnlyList<OperacaoMalha> ops)
    {
        if (ops.Any(o => o.Op is "subdividir" or "reduzir" or "por_peca" or "tirar_peca"))
            throw new IaException("Uma expressão só move os vértices: sem subdividir, reduzir ou peças.");
        PersonagemEditavel c = p.Clone();
        c.Expressoes = [];
        MalhaOps.Aplicar(c, ops);
        var delta = new Vector3[p.Pos.Count];
        for (int v = 0; v < delta.Length; v++) delta[v] = c.Pos[v] - p.Pos[v];
        var m = new IaGlbMorph(nome, delta);
        p.Expressoes.RemoveAll(x => x.Nome == nome);
        if (p.Expressoes.Count >= Ps2.Ps2Personagem.MaxMorphs) throw new IaException($"O PS2 aceita até {Ps2.Ps2Personagem.MaxMorphs} expressões.");
        p.Expressoes.Add(m);
        return m;
    }
}
