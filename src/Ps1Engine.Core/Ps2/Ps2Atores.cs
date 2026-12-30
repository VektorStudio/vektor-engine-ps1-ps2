using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Ps1Engine.Core.Ps2;

/// <summary>Um tipo de ator do jogo: o nome (o que o Lua e os spawns usam) e de onde vem ("preset:Cão monstro" ou um .glb do projeto).</summary>
public sealed class AtorDef
{
    public string Nome { get; set; } = "";
    public string Fonte { get; set; } = "";

    /// <summary>A altura do ator no jogo, em metros (DT-126; null = a do .glb, que o editor de personagem grava, ou 1,70 m).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public float? Altura { get; set; }

    /// <summary>
    /// DT-330 (23/10): o ator também recebe os clipes dos filmes da aba 🎬 Filme 3D (<c>f3d_nome</c>, adaptados ao
    /// esqueleto dele), para o jogo tocar o filme nele (<c>ps2.entidade_filme</c>). Desligado, não gasta memória: cada filme
    /// é uma matriz por osso por quadro.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Filmes { get; set; }

    /// <summary>I2 (28/11/2026): até 4 ossos por vértice; o ator vai pela Skin4Luz da VU1, com a luz (os outros vão sem).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Ossos4 { get; set; }

    /// <summary>F7 (29/11/2026): os sons nos quadros dos clipes (o clipe, o quadro a 30 por segundo, o som do jogo e o tom
    /// extra em centésimos de semitom, de -200 a 200), até 4 por clipe.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<AtorSomDef>? Sons { get; set; }
}

/// <summary>F7: um som num quadro do clipe do ator (o <c>som</c> é o nome da tabela de sons do jogo, ex.: "sons/golpe").</summary>
public sealed record AtorSomDef(string Clipe, int Quadro, string Som, int Tom = 0);

/// <summary>
/// Os atores do jogo de PS2 (item 49f): os personagens animados que não são o jogador (inimigos, NPCs, o chefe), listados
/// no <c>atores.json</c> do projeto. Cada um é lido como o personagem do jogador (<see cref="Ps2Personagem.Ler"/>: os
/// personagens prontos do Studio ou um .glb com esqueleto) e vai para o <c>src/atores_ia.c</c> com as mesmas tabelas,
/// com o nome de cada uma trocado (<c>g_Ator0_...</c>), e a tabela <c>g_AtoresIa</c> com os clipes extras: atacar, ser
/// atingido, morrer e correr. No jogo: <c>ps2.entidade_ator(n, nome)</c> e a opção <c>ator</c> dos spawns.
/// </summary>
public static class Ps2Atores
{
    public const string Arquivo = "atores.json";
    /// <summary>ATORES_MAX do ator.h.</summary>
    public const int Max = 8;
    /// <summary>PERS_MAX_VERTS do personagem.h: os vértices de um ator.</summary>
    public const int MaxVerts = 13500;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static List<AtorDef> Ler(string projectDir)
    {
        string p = Path.Combine(projectDir, Arquivo);
        if (!File.Exists(p)) return [];
        return JsonSerializer.Deserialize<List<AtorDef>>(File.ReadAllText(p), Json) ?? [];
    }

    public static void Salvar(string projectDir, IEnumerable<AtorDef> atores) =>
        File.WriteAllText(Path.Combine(projectDir, Arquivo), JsonSerializer.Serialize(atores.ToList(), Json));

    private static string Texto(string s) => "\"" + s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    /// <summary>O C dos atores (o mesmo que o <see cref="Gerar"/> grava). Os que não abrem ou passam do limite ficam de fora, com o motivo.</summary>
    public static string Codigo(IReadOnlyList<AtorDef> atores, List<string> problemas, string? projectDir = null)
    {
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Atores.Gerar): os atores do atores.json (inimigos e NPCs animados). Não edite. */\n");
        sb.Append("#include \"ator.h\"\n\n");
        var tabela = new List<string>();
        var sons = new List<string>();
        var nomes = new HashSet<string>(StringComparer.Ordinal);
        foreach (AtorDef a in atores)
        {
            if (string.IsNullOrWhiteSpace(a.Nome) || !nomes.Add(a.Nome))
            {
                problemas.Add($"{Arquivo}: o ator \"{a.Nome}\" está sem nome ou repetido; ficou de fora.");
                continue;
            }
            if (tabela.Count >= Max)
            {
                problemas.Add($"{Arquivo}: o ator \"{a.Nome}\" ficou de fora: o jogo aceita até {Max} tipos.");
                continue;
            }
            Ps2PersonagemDados? d = Ps2Personagem.LerAtor(a.Fonte, problemas, a.Altura, a.Ossos4);
            if (d == null)
            {
                problemas.Add($"{Arquivo}: o ator \"{a.Nome}\" ({a.Fonte}) não abriu; ficou de fora.");
                continue;
            }
            if (a.Filmes && projectDir != null)
            {
                // DT-330: os filmes do projeto no esqueleto deste ator (sem o rosto: os alvos de morph são do jogador)
                List<Ps2PersClipe> filmes = Filme3d.Filme3dExportar.ClipesPs2(projectDir, a.Fonte, [], problemas);
                if (filmes.Count > 0) d = d with { Clipes = [.. d.Clipes, .. filmes] };
            }
            if (d.Pos.Count > MaxVerts)
            {
                problemas.Add($"{Arquivo}: o ator \"{a.Nome}\" tem {d.Pos.Count} vértices; o máximo é {MaxVerts}. Ficou de fora.");
                continue;
            }
            int k = tabela.Count;
            // as mesmas tabelas do personagem do jogador, com o nome trocado (as 2 primeiras linhas são o comentário e o include)
            string c = Ps2Personagem.Codigo(d);
            c = string.Join("\n", c.Split('\n').Skip(2));
            c = c.Replace("g_PersIaElf", $"g_Ator{k}Elf", StringComparison.Ordinal).Replace("g_PersIa", $"g_Ator{k}_", StringComparison.Ordinal);
            sb.Append(CultureInfo.InvariantCulture, $"/* {a.Nome}: {a.Fonte} ({d.Pos.Count / 3} triângulos, {d.NOssos} ossos, {d.Clipes.Count} clipes) */\n");
            sb.Append(c).Append('\n');
            // os nomes dos ossos (o ps2.hitbox_osso acha o osso pelo nome)
            var ossosNomes = Enumerable.Range(0, d.NOssos).Select(o => d.NomesOssos != null && o < d.NomesOssos.Count ? d.NomesOssos[o] : "").ToList();
            sb.Append(CultureInfo.InvariantCulture, $"static const char *const g_Ator{k}_OssosNomes[{Math.Max(1, ossosNomes.Count)}] = {{{(ossosNomes.Count == 0 ? "\"\"" : string.Join(", ", ossosNomes.Select(Texto)))}}};\n\n");
            var cl = d.Clipes.Select(x => x.Nome).ToList();
            SonsDoAtor(a, k, cl, sons, problemas);
            tabela.Add(string.Create(CultureInfo.InvariantCulture,
                $"    {{ {Texto(a.Nome)}, &g_Ator{k}Elf, {Ps2Personagem.Escolher(cl, "atacar")}, {Ps2Personagem.Escolher(cl, "dano")}, {Ps2Personagem.Escolher(cl, "morrer")}, {Ps2Personagem.Escolher(cl, "correr")}, g_Ator{k}_OssosNomes }},"));
        }
        sb.Append(CultureInfo.InvariantCulture, $"const AtorIa g_AtoresIa[{Math.Max(1, tabela.Count)}] = {{\n");
        sb.Append(tabela.Count == 0 ? "    { \"\", 0, -1, -1, -1, -1, 0 },\n" : string.Join("\n", tabela) + "\n");
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_AtoresIaCount = {tabela.Count};\n");
        if (sons.Count > 0)
        {
            // F7: sem sons, a engine tem a tabela vazia (fraca)
            sb.Append(CultureInfo.InvariantCulture, $"/* F7: os sons nos quadros dos clipes */\nconst AtorSom g_AtoresSons[{sons.Count}] = {{\n");
            sb.Append(string.Join("\n", sons)).Append('\n');
            sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_AtoresSonsCount = {sons.Count};\n");
        }
        return sb.ToString();
    }

    /// <summary>ATOR_SONS_MAX do ator.h.</summary>
    public const int MaxSons = 32;

    /// <summary>F7: as linhas da g_AtoresSons do ator k (o clipe pelo nome; o que não confere fica de fora, com o motivo).</summary>
    private static void SonsDoAtor(AtorDef a, int k, List<string> clipes, List<string> sons, List<string> problemas)
    {
        var porClipe = new Dictionary<int, int>();
        foreach (AtorSomDef s in a.Sons ?? [])
        {
            int c = clipes.FindIndex(n => string.Equals(n, s.Clipe, StringComparison.OrdinalIgnoreCase));
            string erro = c < 0 ? $"o clipe \"{s.Clipe}\" não existe" : s.Quadro is < 0 or > 600 ? "o quadro vai de 0 a 600"
                : s.Tom is < -200 or > 200 ? "o tom vai de -200 a 200" : string.IsNullOrWhiteSpace(s.Som) ? "falta o som"
                : porClipe.GetValueOrDefault(c) >= 4 ? "até 4 sons por clipe" : sons.Count >= MaxSons ? $"até {MaxSons} sons no jogo" : "";
            if (erro.Length > 0)
            {
                problemas.Add($"{Arquivo}: o som do clipe \"{s.Clipe} {s.Quadro} {s.Som}\" do ator \"{a.Nome}\": {erro}; ficou de fora.");
                continue;
            }
            porClipe[c] = porClipe.GetValueOrDefault(c) + 1;
            sons.Add(string.Create(CultureInfo.InvariantCulture, $"    {{ {k}, {c}, {s.Quadro}.0f, {Texto(s.Som)}, {s.Tom} }},"));
        }
    }

    /// <summary>Grava o <c>src/atores_ia.c</c> do projeto. Devolve quantos atores entraram.</summary>
    public static int Gerar(string projectDir, List<string> problemas)
    {
        List<AtorDef> atores;
        try
        {
            atores = Ler(projectDir);
        }
        catch (JsonException e)
        {
            problemas.Add($"{Arquivo} quebrado: {e.Message}");
            atores = [];
        }
        // o .glb do ator vem relativo ao projeto (assets/atores/x.glb)
        atores = [.. atores.Select(a => a.Fonte.StartsWith("preset:", StringComparison.Ordinal) || Path.IsPathRooted(a.Fonte)
            ? a : new AtorDef { Nome = a.Nome, Fonte = Path.Combine(projectDir, a.Fonte), Altura = a.Altura, Filmes = a.Filmes, Ossos4 = a.Ossos4, Sons = a.Sons })];
        string c = Codigo(atores, problemas, projectDir);
        Directory.CreateDirectory(Path.Combine(projectDir, "src"));
        File.WriteAllText(Path.Combine(projectDir, "src", "atores_ia.c"), c);
        return c.Split("&g_Ator", StringSplitOptions.None).Length - 1;
    }
}
