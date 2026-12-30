namespace Ps1Engine.Core.Producao;

/// <summary>O que a esteira está produzindo: decide o tamanho, o limite de faces, a textura e o jeito de modelar.</summary>
public enum IaTipo
{
    ItemMinusculo,
    Item,
    Arma,
    Objeto,
    Porta,
    Portao,
    Personagem,
    Monstro,

    /// <summary>Só no PS2: a malha da IA de modelagem com o esqueleto ajustado e as animações (<see cref="IaHumano"/>).</summary>
    PersonagemIa,

    /// <summary>Só no PS2: o monstro (cão, aranha, corvo) da malha da IA com o esqueleto ajustado e as animações.</summary>
    MonstroIa,
}

/// <summary>Como a malha do tipo é feita.</summary>
public enum IaModelagem
{
    /// <summary>A IA de modelagem (TripoSR) a partir da imagem, reduzida para o limite de faces.</summary>
    Ia,

    /// <summary>A porta pronta (Props "Porta") na altura do tipo, com a textura da IA: uma porta precisa ser plana e abrir.</summary>
    PortaPronta,

    /// <summary>O esqueleto de um personagem pronto (com todas as animações) na altura pedida, com as cores da imagem da IA.</summary>
    Esqueleto,

    /// <summary>Só no PS2: a malha da IA (até 4.500 triângulos) com o esqueleto de um personagem pronto ajustado a ela,
    /// os pesos e as animações (<see cref="IaRig"/>); sai um .glb para o jogador ou um ator.</summary>
    IaEsqueleto,
}

/// <summary>
/// As regras de um tipo: a medida (a altura, ou o maior lado para o que fica deitado ou na mão), o limite de faces, o
/// lado da textura (TIM de 4 bits, 16 cores), a dica para a IA de imagem e o jeito de modelar.
/// </summary>
public sealed record IaTipoRegra(IaTipo Tipo, string Rotulo, float Medida, bool PorMaiorLado, int MaxFaces, int TexturaLado,
    IaModelagem Modelagem, string DicaImagem, string Exemplos);

/// <summary>A tabela de tipos da Produção IA (PS1).</summary>
public static class IaTipos
{
    public static readonly IaTipoRegra[] Todos =
    [
        new(IaTipo.ItemMinusculo, "Item minúsculo (chave, moeda)", 0.08f, true, 40, 32, IaModelagem.Ia,
            "tiny object, close-up, simple chunky shape", "chave, moeda, anel, bala"),
        new(IaTipo.Item, "Item (frasco, livro, ferramenta)", 0.3f, true, 80, 64, IaModelagem.Ia,
            "small handheld object", "frasco, livro, lanterna de mão, rádio"),
        new(IaTipo.Arma, "Arma (na mão do personagem)", 0.5f, true, 120, 64, IaModelagem.Ia,
            "single weapon, side view, horizontal", "pistola, faca, cano de ferro, espingarda"),
        new(IaTipo.Objeto, "Objeto / móvel", 1f, false, 120, 64, IaModelagem.Ia,
            "single object", "baú, mesa, cadeira, estátua"),
        new(IaTipo.Porta, "Porta", 2.1f, false, 60, 128, IaModelagem.PortaPronta,
            "front view of a closed door, flat, filling the frame", "porta de madeira, porta de ferro"),
        new(IaTipo.Portao, "Portão", 2.5f, false, 80, 128, IaModelagem.Ia,
            "front view of a gate", "portão de ferro, grade, portão de madeira"),
        new(IaTipo.Personagem, "Personagem (com animações)", 1.75f, false, 1500, 64, IaModelagem.Esqueleto,
            "full body character, front view, standing straight, arms down, plain clothes colors", "policial, enfermeira, menino"),
        new(IaTipo.Monstro, "Monstro (com animações)", 1.2f, false, 1500, 64, IaModelagem.Esqueleto,
            "full body monster, front view, standing", "cão podre, aranha gigante, zumbi"),
        new(IaTipo.PersonagemIa, "Personagem humano por IA (malha da IA + esqueleto, PS2)", 1.75f, false, IaHumano.MaxTriangulos, IaHumano.LadoTextura, IaModelagem.IaEsqueleto,
            IaHumano.DicaImagem("Humano"), "pescador de capa de chuva, faroleiro velho, menina de vestido"),
        new(IaTipo.MonstroIa, "Monstro por IA (malha da IA + esqueleto, PS2)", 0.9f, false, IaHumano.MaxTriangulos, IaHumano.LadoTextura, IaModelagem.IaEsqueleto,
            IaHumano.DicaImagem("Cão monstro"), "cão podre, aranha gigante, corvo"),
    ];

    public static IaTipoRegra Regra(IaTipo t) => Todos.First(x => x.Tipo == t);

    /// <summary>Os personagens prontos que servem de esqueleto para cada tipo (o primeiro é o padrão).</summary>
    public static string[] Esqueletos(IaTipo t) => t switch
    {
        IaTipo.Personagem => ["Humano", "Soldado"],
        IaTipo.Monstro => ["Cão monstro", "Pessoa estranha", "Aranha gigante", "Corvo"],
        IaTipo.PersonagemIa => ["Humano", "Pessoa estranha", "Soldado"],
        IaTipo.MonstroIa => ["Cão monstro", "Aranha gigante", "Corvo", "Pessoa estranha"],
        _ => [],
    };
}

/// <summary>
/// Os limites da esteira por console. O PS1 é a tabela de <see cref="IaTipos"/> como está (TIM de 4 bits, 16 cores, voz a
/// 11025 Hz). O PS2 (projetos com <c>ps2projeto.json</c>, a engine separada de <c>engines/ps2</c>) aguenta bem mais: mais
/// faces por objeto, textura de 128 ou 256 px com 256 cores (8 bits, a paleta CLUT do GS) e voz a 24000 Hz (o SPU2 toca
/// qualquer taxa até 48000 Hz). Personagem, monstro e porta continuam vindo das peças prontas (as faces são as delas).
/// </summary>
public sealed record IaPerfil(string Plataforma, int Cores, int TaxaAudio, int ResolucaoModelagem, IReadOnlyDictionary<IaTipo, (int MaxFaces, int TexturaLado)> Limites)
{
    public static readonly IaPerfil Ps1 = new("PS1", 16, 11025, 96, IaTipos.Todos.ToDictionary(r => r.Tipo, r => (r.MaxFaces, r.TexturaLado)));

    public static readonly IaPerfil Ps2 = new("PS2", 256, 24000, 128, new Dictionary<IaTipo, (int, int)>
    {
        [IaTipo.ItemMinusculo] = (300, 128),
        [IaTipo.Item] = (600, 128),
        [IaTipo.Arma] = (1500, 128),
        [IaTipo.Objeto] = (2000, 256),
        [IaTipo.Porta] = (60, 256),
        [IaTipo.Portao] = (1500, 256),
        [IaTipo.Personagem] = (1500, 256),
        [IaTipo.Monstro] = (1500, 256),
        [IaTipo.PersonagemIa] = (IaHumano.MaxTriangulos, IaHumano.LadoTextura),
        [IaTipo.MonstroIa] = (IaHumano.MaxTriangulos, IaHumano.LadoTextura),
    });

    public bool EhPs2 => Plataforma == "PS2";

    /// <summary>Os tipos que este console oferece: o personagem e o monstro por IA (com o rig e o .glb) são só do PS2.</summary>
    public IReadOnlyList<IaTipoRegra> Tipos => [.. IaTipos.Todos.Where(t => EhPs2 || t.Modelagem != IaModelagem.IaEsqueleto)];

    /// <summary>O perfil do projeto: PS2 se tem a marca <c>ps2projeto.json</c>, senão PS1.</summary>
    public static IaPerfil Do(string projectDir) => Ps1Engine.Core.Ps2.Ps2Projeto.EhPs2(projectDir) ? Ps2 : Ps1;

    /// <summary>A regra do tipo com os limites deste console (a medida, a dica e o jeito de modelar são os mesmos).</summary>
    public IaTipoRegra Regra(IaTipo t)
    {
        IaTipoRegra r = IaTipos.Regra(t);
        var (faces, lado) = Limites[t];
        return r with { MaxFaces = faces, TexturaLado = lado };
    }
}
