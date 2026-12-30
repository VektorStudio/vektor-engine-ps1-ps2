using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Ps1Engine.Core.Ps2;

/// <summary>Um ponto de spawn de uma sala do jogo de PS2 (item 41; as regras são as do <c>spawn.h</c> da engine).</summary>
public sealed class PontoSpawn
{
    /// <summary>Um nome para a onda seguinte achar este (o <see cref="Depois"/> dela).</summary>
    public string Nome { get; set; } = "";
    public string Sala { get; set; } = "";
    /// <summary>"npc", "mob" ou "chefe".</summary>
    public string Tipo { get; set; } = "mob";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    /// <summary>Em radianos.</summary>
    public float Yaw { get; set; }
    public int Maximo { get; set; } = 1;
    /// <summary>0 = sem fim (só com o renascer "sempre").</summary>
    public int Total { get; set; } = 1;
    /// <summary>"entrar", "perto" ou "onda".</summary>
    public string Gatilho { get; set; } = "entrar";
    public float Distancia { get; set; } = 5f;
    /// <summary>O gatilho "onda": o nome do spawn (da mesma sala) que tem de acabar antes.</summary>
    public string Depois { get; set; } = "";
    /// <summary>"sempre" ou "uma_vez".</summary>
    public string Renascer { get; set; } = "sempre";
    /// <summary>O "uma vez": a marca do mundo (1 a 32767); 0 = uma da faixa reservada (<see cref="Ps2Spawns.MarcaAuto"/>).</summary>
    public int Marca { get; set; }
    /// <summary>Os quadros entre um morto e o próximo (60 = 1 segundo).</summary>
    public int Recarga { get; set; } = 120;
    /// <summary>O número de um <c>ps2.rw_modelo</c> (0 = nenhum).</summary>
    public int Modelo { get; set; }
    /// <summary>O ator animado do atores.json (item 49f; vazio = nenhum): o inimigo anda, ataca e morre animado.</summary>
    public string Ator { get; set; } = "";
    /// <summary>
    /// A IA de cada entidade criada (07/11, o porte do perfil de IA do PS1); 0 = a de fábrica do tipo (o <c>Ent_Criar</c>:
    /// ver <see cref="Ps2IaSimulador.Padrao"/>). A visão e o alcance em metros, a velocidade em metros por quadro.
    /// </summary>
    public float Visao { get; set; }
    public float Alcance { get; set; }
    public float Velocidade { get; set; }
    public int Hp { get; set; }
    /// <summary>Os quadros entre dois ataques.</summary>
    public int Ataque { get; set; }
    /// <summary>A patrulha: x, z de cada ponto (até 8 pontos).</summary>
    public List<float> Patrulha { get; set; } = [];
    /// <summary>MJ9: a ficha do inimigo no fichas.json (vazio = nenhuma); o que este ponto deixa em 0 ou vazio vem dela.</summary>
    public string Ficha { get; set; } = "";
}

/// <summary>
/// Os spawns de entidades do jogo de PS2 (item 41, as partes 41b, 41c e 41e): o <c>spawns.json</c> do projeto, o
/// validador pelos limites reais da engine e o Lua gerado (a função <c>spawns_sala(nome)</c>, que a engine chama depois do
/// <c>entrar_sala</c> do jogo e que cria os spawns com <c>ps2.spawn</c>). O renascer "uma vez" fica numa marca do mundo
/// (marcas.c), que vai para o cartão com o save. O script do jogo pode usar o <c>ps2.spawn</c> direto também.
/// </summary>
public static class Ps2Spawns
{
    public const string Arquivo = "spawns.json";
    /// <summary>As regras do <c>spawn.h</c> / <c>entidade.h</c>.</summary>
    public const int SpawnsPorSala = 32, MaximoPorSpawn = 8, EntidadesMax = 64, AvisoCusto = 20;
    /// <summary>As marcas que o Studio dá aos "uma vez" sem marca: de cima para baixo a partir de 32767.</summary>
    public const int MarcaAuto = 32767;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly string[] Tipos = ["npc", "mob", "chefe"], Gatilhos = ["entrar", "perto", "onda"], Renasceres = ["sempre", "uma_vez"];

    public static List<PontoSpawn> Ler(string projectDir)
    {
        string p = Path.Combine(projectDir, Arquivo);
        if (!File.Exists(p)) return [];
        return JsonSerializer.Deserialize<List<PontoSpawn>>(File.ReadAllText(p), Json) ?? [];
    }

    public static void Salvar(string projectDir, IEnumerable<PontoSpawn> pontos) =>
        File.WriteAllText(Path.Combine(projectDir, Arquivo), JsonSerializer.Serialize(pontos.ToList(), Json));

    /// <summary>A marca de cada ponto "uma vez" (a dada ou a automática, na ordem do arquivo).</summary>
    public static Dictionary<PontoSpawn, int> Marcas(IReadOnlyList<PontoSpawn> pontos)
    {
        var r = new Dictionary<PontoSpawn, int>();
        int auto = MarcaAuto;
        foreach (PontoSpawn p in pontos)
            if (p.Renascer == "uma_vez") r[p] = p.Marca > 0 ? p.Marca : auto--;
        return r;
    }

    /// <summary>
    /// Os erros (o jogo recusaria o spawn) e os avisos (o custo). Por sala: até 32 spawns, cada um com 1 a 8 ao mesmo
    /// tempo; a soma dos máximos acima de 64 não cabe nas entidades e acima de 20 pesa no EE e na VU1.
    /// </summary>
    public static (List<string> Erros, List<string> Avisos) Validar(IReadOnlyList<PontoSpawn> pontos)
    {
        var erros = new List<string>();
        var avisos = new List<string>();
        Dictionary<PontoSpawn, int> marcas = Marcas(pontos);
        var usadas = new Dictionary<int, PontoSpawn>();
        for (int i = 0; i < pontos.Count; i++)
        {
            PontoSpawn p = pontos[i];
            string q = $"o spawn {i + 1}{(p.Nome.Length > 0 ? $" ({p.Nome})" : "")}";
            if (string.IsNullOrWhiteSpace(p.Sala)) erros.Add($"{q} não tem sala.");
            if (!Tipos.Contains(p.Tipo)) erros.Add($"{q}: o tipo \"{p.Tipo}\" não existe (npc, mob ou chefe).");
            if (!Gatilhos.Contains(p.Gatilho)) erros.Add($"{q}: o gatilho \"{p.Gatilho}\" não existe (entrar, perto ou onda).");
            if (!Renasceres.Contains(p.Renascer)) erros.Add($"{q}: o renascer \"{p.Renascer}\" não existe (sempre ou uma_vez).");
            if (p.Maximo < 1 || p.Maximo > MaximoPorSpawn) erros.Add($"{q}: o máximo ao mesmo tempo vai de 1 a {MaximoPorSpawn}.");
            if (p.Total < 0) erros.Add($"{q}: o total não pode ser negativo.");
            if (p.Renascer == "uma_vez" && p.Total == 0) erros.Add($"{q}: o \"uma vez\" precisa de um total (sem fim, o último nunca morre).");
            if (p.Gatilho == "perto" && p.Distancia <= 0) erros.Add($"{q}: o gatilho \"perto\" precisa de uma distância maior que 0.");
            if (p.Visao < 0 || p.Visao > 100) erros.Add($"{q}: a visão vai de 0 (a de fábrica) a 100 m.");
            if (p.Alcance < 0 || p.Alcance > 20) erros.Add($"{q}: o alcance vai de 0 (o de fábrica) a 20 m.");
            if (p.Velocidade < 0 || p.Velocidade > 0.5f) erros.Add($"{q}: a velocidade vai de 0 (a de fábrica) a 0,5 m por quadro (30 m/s).");
            if (p.Hp < 0 || p.Hp > 30000) erros.Add($"{q}: a vida vai de 0 (a de fábrica) a 30000.");
            if (p.Ataque < 0 || p.Ataque > 6000) erros.Add($"{q}: a recarga do ataque vai de 0 (a de fábrica) a 6000 quadros.");
            if (p.Patrulha.Count % 2 != 0 || p.Patrulha.Count > 16) erros.Add($"{q}: a patrulha tem de 1 a 8 pontos (x, z de cada).");
            if (p.Alcance > 0 && p.Visao > 0 && p.Alcance > p.Visao) avisos.Add($"{q}: o alcance ({p.Alcance} m) passa da visão ({p.Visao} m): ele ataca antes de ver.");
            if (p.Gatilho == "onda")
            {
                int antes = pontos.Take(i).ToList().FindIndex(o => o.Sala == p.Sala && o.Nome.Length > 0 && o.Nome == p.Depois);
                if (antes < 0) erros.Add($"{q}: a onda depende de \"{p.Depois}\", que tem de ser um spawn com esse nome antes dele, na mesma sala.");
            }
            if (marcas.TryGetValue(p, out int m))
            {
                if (m < 1 || m > 32767) erros.Add($"{q}: a marca vai de 1 a 32767.");
                else if (usadas.TryGetValue(m, out PontoSpawn? outro)) erros.Add($"{q}: a marca {m} já é de outro spawn ({outro.Nome}{(outro.Nome.Length > 0 ? ", " : "")}sala {outro.Sala}).");
                else usadas[m] = p;
            }
        }
        foreach (var g in pontos.GroupBy(p => p.Sala))
        {
            if (g.Count() > SpawnsPorSala) erros.Add($"a sala {g.Key} tem {g.Count()} spawns; o máximo é {SpawnsPorSala}.");
            int soma = g.Sum(p => Math.Max(0, p.Maximo));
            if (soma > EntidadesMax) erros.Add($"a sala {g.Key} pode ter {soma} entidades ao mesmo tempo; a engine tem {EntidadesMax}.");
            else if (soma > AvisoCusto) avisos.Add($"a sala {g.Key} pode ter {soma} entidades ao mesmo tempo: acima de {AvisoCusto} pesa no EE e na VU1 (cada uma anda, pensa e é desenhada).");
        }
        if (marcas.Count > 0) avisos.Add($"os spawns \"uma vez\" sem marca usam as marcas de {MarcaAuto} para baixo: não use essas no script.");
        return (erros, avisos);
    }

    private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Texto(string s) => "\"" + s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    /// <summary>
    /// O Lua da função <c>spawns_sala(sala)</c> (vazio sem pontos). Cada sala cria os spawns dela; a onda recebe o número
    /// do spawn de antes. Os pontos com erro de validação não entram (o problema vai para a lista).
    /// </summary>
    public static string Lua(IReadOnlyList<PontoSpawn> pontos, List<string>? problemas = null)
    {
        if (pontos.Count == 0) return "";
        var (erros, _) = Validar(pontos);
        if (erros.Count > 0)
        {
            problemas?.AddRange(erros.Select(e => $"{Arquivo}: {e} Os spawns não entram no jogo."));
            return "";
        }
        Dictionary<PontoSpawn, int> marcas = Marcas(pontos);
        var sb = new StringBuilder();
        sb.Append("\n-- AUTO-GERADO pelo PS1 Engine Studio (Ps2Spawns.Lua): os spawns do spawns.json; a engine chama depois do entrar_sala.\n");
        sb.Append("function spawns_sala(sala)\n");
        bool primeira = true;
        foreach (var g in pontos.GroupBy(p => p.Sala))
        {
            sb.Append(primeira ? "  if" : "  elseif").Append(" sala == ").Append(Texto(g.Key)).Append(" then\n");
            primeira = false;
            sb.Append("    local s = {}\n");
            foreach (PontoSpawn p in g)
            {
                var op = new List<string>
                {
                    $"maximo = {p.Maximo}", $"total = {p.Total}", $"gatilho = \"{p.Gatilho}\"", $"renascer = \"{p.Renascer}\"",
                    $"recarga = {Math.Max(0, p.Recarga)}",
                };
                if (p.Gatilho == "perto") op.Add($"distancia = {F(p.Distancia)}");
                if (p.Gatilho == "onda") op.Add($"depois = s[{Texto(p.Depois)}]");
                if (marcas.TryGetValue(p, out int m)) op.Add($"marca = {m}");
                if (p.Modelo > 0) op.Add($"modelo = {p.Modelo}");
                if (p.Ator.Length > 0) op.Add($"ator = {Texto(p.Ator)}");
                if (p.Yaw != 0) op.Add($"yaw = {F(p.Yaw)}");
                // a IA (07/11): só o que troca a de fábrica
                if (p.Visao > 0) op.Add($"visao = {F(p.Visao)}");
                if (p.Alcance > 0) op.Add($"alcance = {F(p.Alcance)}");
                if (p.Velocidade > 0) op.Add($"velocidade = {F(p.Velocidade)}");
                if (p.Hp > 0) op.Add($"hp = {p.Hp}");
                if (p.Ataque > 0) op.Add($"ataque = {p.Ataque}");
                if (p.Patrulha.Count >= 2) op.Add($"patrulha = {{ {string.Join(", ", p.Patrulha.Select(F))} }}");
                string chamada = $"ps2.spawn(\"{p.Tipo}\", {F(p.X)}, {F(p.Y)}, {F(p.Z)}, {{ {string.Join(", ", op)} }})";
                sb.Append("    ").Append(p.Nome.Length > 0 ? $"s[{Texto(p.Nome)}] = " : "").Append(chamada).Append('\n');
            }
        }
        sb.Append("  end\nend\n");
        return sb.ToString();
    }
}
