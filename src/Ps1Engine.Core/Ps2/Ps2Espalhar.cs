using System.Numerics;

namespace Ps1Engine.Core.Ps2;

/// <summary>Um círculo onde nada é posto (a frente de uma porta, um lugar plano, um objeto que já está na sala): o centro
/// (x, z) e o raio em metros.</summary>
public sealed record Ps2Evitar(float X, float Z, float Raio);

/// <summary>
/// As regras de espalhar objetos numa sala do PS2 (GP2, 16/11/2026; a análise em
/// docs/pesquisas/2026-11-16_geracao_procedural_ps2.md). As medidas em metros e em graus, como o jogo (Y para cima).
/// </summary>
public sealed record Ps2EspalharRegras
{
    /// <summary>Os objetos do projeto sorteados para cada lugar (repetir um nome aumenta a chance dele).</summary>
    public List<string> Modelos { get; init; } = [];
    /// <summary>Quantos objetos pôr (no máximo as vagas da sala: <see cref="Ps2Cena.ObjetosPorSala"/>).</summary>
    public int Quantidade { get; init; } = 12;
    /// <summary>A distância mínima entre dois objetos (os espalhados e os que já estão na sala).</summary>
    public float DistanciaMin { get; init; } = 2f;
    /// <summary>A área [x0, z0, x1, z1]; null = o terreno inteiro menos 1 m de borda (sem terreno, de −20 a 20 m).</summary>
    public float[]? Area { get; init; }
    /// <summary>A faixa de altura do chão onde podem ficar (null = qualquer).</summary>
    public float? AlturaMin { get; init; }
    public float? AlturaMax { get; init; }
    /// <summary>A inclinação máxima do chão no lugar, em graus (a árvore não fica na ribanceira).</summary>
    public float InclinacaoMax { get; init; } = 20f;
    /// <summary>A distância mínima até o meio da estrada do terreno (a do gerador.json do GP1), contando a pista.</summary>
    public float LongeDaEstrada { get; init; } = 2f;
    /// <summary>Os círculos onde nada vai (as portas, os planos do terreno e os objetos da sala entram sozinhos).</summary>
    public List<Ps2Evitar> Evitar { get; init; } = [];
    /// <summary>A escala de cada objeto, sorteada entre as duas.</summary>
    public float EscalaMin { get; init; } = 0.85f;
    public float EscalaMax { get; init; } = 1.15f;
    /// <summary>O giro sorteado em volta do eixo vertical (false = todos olhando para +Z).</summary>
    public bool GiroLivre { get; init; } = true;
    /// <summary>Se o jogador esbarra (true) ou passa por dentro (false: o mato, a folhagem).</summary>
    public bool Colide { get; init; } = true;
    /// <summary>A semente: a mesma dá os mesmos lugares.</summary>
    public int Semente { get; init; } = 1;
    /// <summary>O raio da base de cada objeto em metros, na escala 1 (o Studio mede pela malha; o que falta vale 0,5 m).
    /// O objeto assenta pelo ponto mais baixo do chão debaixo da base (16/11, a 2ª correção do GP2): o PS2 só gira o
    /// objeto em volta do eixo vertical, então no morro ele enterra um pouco do lado de cima em vez de flutuar no de baixo.</summary>
    public Dictionary<string, float> RaiosBase { get; init; } = new(StringComparer.Ordinal);
}

/// <summary>O que o espalhador pôs e por que recusou os outros lugares sorteados.</summary>
public sealed record Ps2Espalhado(IReadOnlyList<ObjetoCena> Objetos, int Pedidos, IReadOnlyDictionary<string, int> Recusados,
    IReadOnlyList<string> Avisos);

/// <summary>
/// Espalha objetos numa sala do PS2 por regra (GP2, aprovado pelo usuário em 16/11/2026): sorteia lugares na área pela
/// semente (um gerador próprio, o SplitMix64: o resultado não muda com a versão do .NET), recusa os que ficam fora da faixa
/// de altura, na inclinação acima do limite, perto da estrada, dentro de um círculo a evitar ou perto de outro objeto, e põe
/// o objeto no chão do jogo (o <see cref="Ps2Terreno.Altura"/>, a mesma conta dos pés), com o giro e a escala sorteados.
/// O resultado são objetos da cena (<see cref="ObjetoCena"/>), os mesmos que o editor põe à mão: o cena.json, o
/// <c>ps2.objeto</c> no jogo e o orçamento de sempre. A engine tem <see cref="Ps2Cena.ObjetosPorSala"/> vagas por sala
/// (os objetos da Produção IA não têm o instancing, que é só dos modelos RenderWare): o que não cabe é avisado.
/// </summary>
public static class Ps2Espalhar
{
    public static Ps2Espalhado Espalhar(Ps2EspalharRegras r, Ps2TerrenoDados? terreno, Ps2TerrenoReceita? receitaTerreno,
        IReadOnlyList<ObjetoCena> naSala, IEnumerable<Ps2Evitar>? portas = null)
    {
        var avisos = new List<string>();
        var recusados = new Dictionary<string, int>(StringComparer.Ordinal);
        void Recusa(string motivo) => recusados[motivo] = recusados.GetValueOrDefault(motivo) + 1;
        var modelos = r.Modelos.Where(m => !string.IsNullOrWhiteSpace(m)).ToList();
        if (modelos.Count == 0) return new Ps2Espalhado([], 0, recusados, ["Escolha pelo menos um objeto para espalhar."]);
        int vagas = Ps2Cena.ObjetosPorSala - naSala.Count;
        int pedidos = Math.Max(0, r.Quantidade);
        if (pedidos > vagas)
        {
            avisos.Add($"A sala tem {naSala.Count} de {Ps2Cena.ObjetosPorSala} objetos: cabem só mais {Math.Max(0, vagas)} (pedidos {pedidos}).");
            pedidos = Math.Max(0, vagas);
        }
        float meio = terreno != null ? terreno.Tamanho / 2 - 1 : 20f;
        float[] a = r.Area is { Length: 4 } ar ? ar : [-meio, -meio, meio, meio];
        float x0 = Math.Min(a[0], a[2]), x1 = Math.Max(a[0], a[2]), z0 = Math.Min(a[1], a[3]), z1 = Math.Max(a[1], a[3]);

        // o que evitar: os círculos dados, as portas, os planos do terreno (com 1 m a mais) e os objetos da sala
        var evitar = new List<Ps2Evitar>(r.Evitar);
        if (portas != null) evitar.AddRange(portas);
        if (receitaTerreno != null) evitar.AddRange(receitaTerreno.Planos.Select(p => new Ps2Evitar(p.X, p.Z, p.Raio + 1)));
        var postos = naSala.Select(o => new Vector2(o.X, o.Z)).ToList();
        List<(Vector2 A, Vector2 B)> estrada = receitaTerreno == null ? []
            : [.. receitaTerreno.Estrada.Zip(receitaTerreno.Estrada.Skip(1), (p, q) => (new Vector2(p[0], p[1]), new Vector2(q[0], q[1])))];
        float meiaPista = receitaTerreno == null ? 0 : receitaTerreno.LarguraEstrada / 2 + receitaTerreno.LarguraValeta;

        var rng = new SplitMix(r.Semente);
        var saida = new List<ObjetoCena>();
        int tentativas = Math.Max(50, pedidos * 40);
        float tanMax = MathF.Tan(Math.Clamp(r.InclinacaoMax, 0f, 89f) * MathF.PI / 180f);
        for (int t = 0; t < tentativas && saida.Count < pedidos; t++)
        {
            var p = new Vector2(x0 + (x1 - x0) * rng.Float(), z0 + (z1 - z0) * rng.Float());
            string modelo = modelos[(int)(rng.Float() * modelos.Count) % modelos.Count];
            float escala = r.EscalaMin + (r.EscalaMax - r.EscalaMin) * rng.Float();
            float giro = r.GiroLivre ? rng.Float() * MathF.Tau : 0f;
            float raio = r.RaiosBase.GetValueOrDefault(modelo, 0.5f) * escala;
            float y = terreno != null ? ChaoDaBase(terreno, p, raio) : 0f;
            if (terreno != null && Math.Max(Math.Abs(p.X), Math.Abs(p.Y)) > terreno.Tamanho / 2) { Recusa("fora do terreno"); continue; }
            if ((r.AlturaMin is { } hmin && y < hmin) || (r.AlturaMax is { } hmax && y > hmax)) { Recusa("fora da faixa de altura"); continue; }
            if (terreno != null && Inclinacao(terreno, p) > tanMax) { Recusa("chão inclinado demais"); continue; }
            if (estrada.Count > 0 && estrada.Min(s => Distancia(p, s.A, s.B)) < meiaPista + r.LongeDaEstrada) { Recusa("perto da estrada"); continue; }
            if (evitar.Any(e => Vector2.Distance(p, new Vector2(e.X, e.Z)) < e.Raio + raio)) { Recusa("num lugar a evitar (porta, item, gatilho, spawn, plano)"); continue; }
            if (postos.Any(q => Vector2.Distance(p, q) < r.DistanciaMin)) { Recusa("perto de outro objeto"); continue; }
            postos.Add(p);
            saida.Add(new ObjetoCena { Modelo = modelo, X = p.X, Y = y, Z = p.Y, Giro = giro, Escala = escala, Colide = r.Colide });
        }
        if (saida.Count < pedidos)
            avisos.Add($"Couberam {saida.Count} de {pedidos}: as regras recusaram os outros lugares sorteados (afrouxe a distância, a inclinação ou aumente a área).");
        return new Ps2Espalhado(saida, pedidos, recusados, avisos);
    }

    /// <summary>A altura em que o objeto assenta: o ponto mais baixo do chão do jogo no centro e em 8 pontos da borda da
    /// base (raio em metros). Sem raio, o chão do centro.</summary>
    public static float ChaoDaBase(Ps2TerrenoDados d, Vector2 p, float raio)
    {
        float y = Ps2Terreno.Altura(d, p.X, p.Y);
        if (raio <= 0) return y;
        for (int k = 0; k < 8; k++)
        {
            float a = k * MathF.PI / 4;
            y = Math.Min(y, Ps2Terreno.Altura(d, p.X + raio * MathF.Cos(a), p.Y + raio * MathF.Sin(a)));
        }
        return y;
    }

    /// <summary>
    /// O que já ocupa a sala e não pode ficar coberto (16/11, a 1ª correção do GP2): a frente das portas (2,5 m), cada
    /// item com o raio de pegar (no mínimo 1 m: a chave no chão não pode sumir debaixo de uma pedra), cada gatilho de área
    /// pela meia diagonal da caixa e cada spawn da sala (1,5 m: o lugar onde o NPC ou o monstro aparece).
    /// </summary>
    public static List<Ps2Evitar> EvitarDaSala(SalaCena sala, IEnumerable<PontoSpawn>? spawns)
    {
        var e = new List<Ps2Evitar>();
        e.AddRange(sala.Portas.Select(p => new Ps2Evitar(p.X, p.Z, 2.5f)));
        e.AddRange(sala.Itens.Select(i => new Ps2Evitar(i.X, i.Z, Math.Max(1f, i.Raio))));
        e.AddRange(sala.Gatilhos.Select(g => new Ps2Evitar(g.X, g.Z, MathF.Sqrt(g.L * g.L + g.P * g.P) / 2)));
        if (spawns != null)
            e.AddRange(spawns.Where(s => string.Equals(s.Sala, sala.Nome, StringComparison.Ordinal)).Select(s => new Ps2Evitar(s.X, s.Z, 1.5f)));
        return e;
    }

    /// <summary>GP7: acima do chão mais baixo debaixo da base, o objeto flutua a partir desta folga (m).</summary>
    public const float FolgaFlutua = 0.15f;
    /// <summary>GP7: o chão no centro acima da base do objeto, ele enterra a partir desta folga (m).</summary>
    public const float FolgaEnterra = 0.3f;

    /// <summary>
    /// GP7 (20/11/2026): confere o assentamento dos objetos da cena (os postos à mão e os espalhados). Com o terreno, o
    /// objeto que colide e está mais de <see cref="FolgaFlutua"/> acima do chão mais baixo debaixo da base flutua, e o
    /// que tem o chão do centro mais de <see cref="FolgaEnterra"/> acima da base enterra. Com ou sem terreno, o objeto que
    /// colide em cima da frente de uma porta, de um item, de um gatilho ou de um spawn (os círculos do
    /// <see cref="EvitarDaSala"/>) cobre o que o jogador precisa achar. São avisos, não erros: um objeto pode estar de
    /// propósito em cima de outro (o vaso na mesa). <paramref name="raios"/>: o raio da base de cada modelo, em metros
    /// (a metade do maior lado no chão); sem ele, 0,5 m.
    /// </summary>
    public static List<string> ConferirAssentamento(IReadOnlyList<SalaCena> salas, Ps2TerrenoDados? terreno,
        IReadOnlyDictionary<string, float> raios, IEnumerable<PontoSpawn>? spawns)
    {
        var avisos = new List<string>();
        List<PontoSpawn> sp = spawns?.ToList() ?? [];
        foreach (SalaCena s in salas)
        {
            List<Ps2Evitar> evitar = EvitarDaSala(s, sp);
            int portas = s.Portas.Count, itens = s.Itens.Count, gatilhos = s.Gatilhos.Count;
            foreach (ObjetoCena o in s.Objetos.Where(o => o.Colide))
            {
                string q = $"a sala \"{s.Nome}\", o objeto \"{o.Modelo}\" em ({o.X:0.#}, {o.Z:0.#})";
                float raio = raios.GetValueOrDefault(o.Modelo, 0.5f) * o.Escala;
                if (terreno != null && Math.Max(Math.Abs(o.X), Math.Abs(o.Z)) <= terreno.Tamanho / 2)
                {
                    var p = new Vector2(o.X, o.Z);
                    float baixo = ChaoDaBase(terreno, p, raio), centro = Ps2Terreno.Altura(terreno, o.X, o.Z);
                    if (o.Y - baixo > FolgaFlutua) avisos.Add($"{q} flutua {(o.Y - baixo) * 100:0} cm acima do chão (assente em y = {baixo:0.00}).");
                    else if (centro - o.Y > FolgaEnterra) avisos.Add($"{q} está {(centro - o.Y) * 100:0} cm enterrado no chão (o chão no centro fica em y = {centro:0.00}).");
                }
                for (int k = 0; k < evitar.Count; k++)
                {
                    Ps2Evitar e = evitar[k];
                    if (Vector2.Distance(new Vector2(o.X, o.Z), new Vector2(e.X, e.Z)) >= e.Raio + raio * 0.5f) continue;
                    string oque = k < portas ? $"a frente da porta para \"{s.Portas[k].Destino}\""
                        : k < portas + itens ? $"o item {s.Itens[k - portas].Item}"
                        : k < portas + itens + gatilhos ? $"o gatilho \"{s.Gatilhos[k - portas - itens].Acao}\""
                        : "um spawn";
                    avisos.Add($"{q} cobre {oque}.");
                }
            }
        }
        return avisos;
    }

    /// <summary>A inclinação (a tangente) do chão do jogo em p, pelas diferenças de meio metro para cada lado.</summary>
    public static float Inclinacao(Ps2TerrenoDados d, Vector2 p)
    {
        const float h = 0.5f;
        float dx = (Ps2Terreno.Altura(d, p.X + h, p.Y) - Ps2Terreno.Altura(d, p.X - h, p.Y)) / (2 * h);
        float dz = (Ps2Terreno.Altura(d, p.X, p.Y + h) - Ps2Terreno.Altura(d, p.X, p.Y - h)) / (2 * h);
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    private static float Distancia(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float l2 = ab.LengthSquared();
        float t = l2 > 0 ? Math.Clamp(Vector2.Dot(p - a, ab) / l2, 0, 1) : 0;
        return Vector2.Distance(p, a + ab * t);
    }

    /// <summary>O SplitMix64: o sorteio pela semente, igual em qualquer versão do .NET.</summary>
    private sealed class SplitMix(int semente)
    {
        private ulong _s = unchecked((ulong)semente * 0x9E3779B97F4A7C15UL + 0x632BE59BD9B4E019UL);

        public float Float()
        {
            unchecked
            {
                ulong z = _s += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                z ^= z >> 31;
                return (z >> 40) / (float)(1UL << 24);
            }
        }
    }
}
