using Ps1Engine.Core.Textures;

namespace Ps1Engine.Core.Scene;

/// <summary>O papel do modelo no jogo, que decide o orçamento.</summary>
public enum TipoModelo
{
    Heroi,
    Npc,
    Inimigo,
    Objeto,
    Acessorio,
    Cenario,
}

/// <summary>
/// Um perfil de modelo 3D: o orçamento de um tipo num console. null = sem número medido para aquele campo (o teto da
/// engine vale, e o painel diz "não medido"). <see cref="Fonte"/> diz de onde cada número saiu.
/// </summary>
public sealed record PerfilModelo(string Console, TipoModelo Tipo, string Rotulo, int? MaxTriangulos, int? TexturaLado, int? Bits,
    string Esqueleto, string Fonte)
{
    /// <summary>Os triângulos têm número medido (no gate de FPS e de RAM de um jogo de verdade).</summary>
    public bool Medido => MaxTriangulos != null;
}

/// <summary>
/// Os perfis de modelo 3D (item 11 do pedido 2, 04/11/2026): o orçamento por console e por tipo (herói, NPC, inimigo,
/// objeto, acessório, cenário), com os números que já foram medidos nos jogos do projeto. Nada aqui é estimado: o que não
/// tem medida fica null e o perfil diz "não medido". <see cref="Conferir"/> compara um modelo com o perfil e
/// <see cref="Reduzir"/> leva a malha ao número de triângulos dele (o QEM do Studio).
/// </summary>
public static class PerfisModelo3D
{
    public const string Ps1 = "PS1", Ps2 = "PS2";

    private const string Hollow = "projects/ValeDoEspinho/MAPA_DO_JOGO.md";

    public static readonly IReadOnlyList<PerfilModelo> Todos =
    [
        new(Ps1, TipoModelo.Heroi, "Herói (o jogador)", 640, 128, 8, "11 peças rígidas",
            $"A Claire do Hollow Creek: 640 triângulos no orçamento, textura de 128×128 em 8 bits ({Hollow})."),
        new(Ps1, TipoModelo.Npc, "NPC", 420, 128, 8, "11 peças rígidas",
            $"O Arthur do Hollow Creek: o orçamento de 420; com 621 as salas ficaram lentas e com 800 estourou a RAM do build de teste ({Hollow})."),
        new(Ps1, TipoModelo.Inimigo, "Inimigo", 468, null, null, "11 peças rígidas",
            $"O Otis do Hollow Creek: 468 triângulos ({Hollow}). A textura do inimigo não foi medida (vem do pacote)."),
        new(Ps1, TipoModelo.Acessorio, "Acessório preso no osso", 70, null, null, "preso numa peça",
            $"A câmera de ombro do Arthur: 70 triângulos de cor chapada; a pistola da Claire tem 32 ({Hollow})."),
        new(Ps1, TipoModelo.Objeto, "Objeto / móvel", null, 64, 4, "sem esqueleto",
            "Os triângulos não foram medidos num jogo; a esteira da Produção IA usa 120 faces e 64 px de 16 cores (IaTipos)."),
        new(Ps1, TipoModelo.Cenario, "Cenário (paredes e chão)", null, 128, 8, "sem esqueleto",
            $"As texturas do Hollow: 128×128 em 8 bits nas paredes e chãos de perto, 64×64 no resto ({Hollow}). Os triângulos são da sala inteira (o orçamento do quadro), não de um modelo."),
        new(Ps2, TipoModelo.Heroi, "Herói (o jogador)", 1400, null, 8, "esqueleto com até 2 pesos por vértice",
            "O jogador do Farol: 1.400 triângulos, o que passa na rodada de percurso com 3 remotos (DT-302, docs/DIVIDAS_TECNICAS.md)."),
        new(Ps2, TipoModelo.Npc, "NPC / companheiro", 300, null, 8, "esqueleto com até 2 pesos por vértice",
            "O companheiro do Farol (o corpo dos outros jogadores): 300 triângulos (DT-302)."),
        new(Ps2, TipoModelo.Inimigo, "Inimigo / ator", 2000, null, 8, "esqueleto com até 2 pesos por vértice",
            "O ator por IA: com 3 atores de 4.500 triângulos e o jogador, os 2 pacotes do quadro não couberam na RAM do jogo de teste (medido no PCSX2); com 2.000 por ator sobra (IaHumano.MaxTriangulosAtor)."),
        new(Ps2, TipoModelo.Acessorio, "Acessório", null, null, 8, "preso num osso", "Não medido."),
        new(Ps2, TipoModelo.Objeto, "Objeto / móvel", null, null, 8, "sem esqueleto",
            "Não medido num jogo; a esteira da Produção IA usa até 2.000 faces e 256 px no PS2 (IaPerfil.Ps2)."),
        new(Ps2, TipoModelo.Cenario, "Cenário", null, null, 8, "sem esqueleto", "Não medido."),
    ];

    public static PerfilModelo Perfil(string console, TipoModelo tipo) =>
        Todos.First(p => p.Console == console && p.Tipo == tipo);

    /// <summary>O que o modelo passa do perfil (vazio = dentro). A textura entra quando o perfil tem o número.</summary>
    public static List<string> Conferir(PerfilModelo p, int triangulos, int? texturaLado, int? bits)
    {
        var r = new List<string>();
        if (p.MaxTriangulos is { } max && triangulos > max) r.Add($"{triangulos} triângulos: o perfil {p.Rotulo} ({p.Console}) é de até {max}.");
        if (p.TexturaLado is { } lado && texturaLado is { } t && t > lado) r.Add($"textura de {t} px: o perfil é de até {lado} px.");
        if (p.Bits is { } b && bits is { } tb && tb > b) r.Add($"textura de {tb} bits: o perfil é de até {b} bits.");
        return r;
    }

    /// <summary>Confere uma malha e a textura dela (a da biblioteca, ou null).</summary>
    public static List<string> Conferir(PerfilModelo p, SceneMesh m, TextureEntry? t) =>
        Conferir(p, m.Triangles.Count, t is { Width: > 0 } ? Math.Max(t.Width, t.Height) : null, t is { Width: > 0, Bpp: 4 or 8 } ? t.Bpp : null);

    /// <summary>A malha reduzida para os triângulos do perfil (o QEM), ou null se ela já cabe ou o perfil não tem número.</summary>
    public static SceneMesh? Reduzir(PerfilModelo p, SceneMesh m) =>
        p.MaxTriangulos is { } max && m.Triangles.Count > max ? MeshQem.Simplify(m, max) : null;
}
