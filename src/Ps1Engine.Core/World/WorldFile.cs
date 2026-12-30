using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ps1Engine.Core.World;

/// <summary>Tipo de ambiente da sala: fechado (interior) ou aberto (exterior com céu/horizonte).</summary>
public enum TipoEspacoSala
{
    Fechado = 0,
    Aberto = 1,
}

/// <summary>Sala do mundo (medidas em metros, eixos do PS1: Y para baixo).</summary>
public sealed class WorldRoomDef
{
    public uint Id { get; set; }
    public string Name { get; set; } = "Sala";

    /// <summary>Cena da sala no viewport, relativa ao projeto (ex.: <c>scenes/sala_1.ps1scene.json</c>).</summary>
    public string Scene { get; set; } = string.Empty;

    public float[] BoundsMin { get; set; } = [-2, -1, -2];
    public float[] BoundsMax { get; set; } = [2, 1, 2];
    public byte Atmosphere { get; set; }
    public byte ReverbMode { get; set; } = 1;

    /// <summary>
    /// O reverb escolhido à mão (item 52b). false = automático: o build escolhe pelo volume da sala
    /// (<see cref="Audio.SpuReverbPresets.ModoPeloVolume"/>). null (salas gravadas antes do item 52b): à mão se o modo não é o
    /// padrão (Room), para não trocar o que o usuário já tinha escolhido.
    /// </summary>
    public bool? ReverbManual { get; set; }

    /// <summary>Se o modo desta sala vale como está (à mão) ou é escolhido pelo tamanho no build.</summary>
    [JsonIgnore]
    public bool ReverbIsManual => ReverbManual ?? ReverbMode != 1;
    public byte CddaTrack { get; set; }
    public uint AmbientSfxId { get; set; }
    public uint EstimatedRamBytes { get; set; } = 65536;
    public string TimAsset { get; set; } = string.Empty;

    /// <summary>Terreno do piso da sala onde nenhum objeto diz outro (som dos passos); automático = passo padrão.</summary>
    public SurfaceKind Surface { get; set; }

    /// <summary>Multi-CD (DT-119): o disco onde a sala fica, de 1 a 4; 0 (o campo ausente) é o disco 1.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public byte Disco { get; set; }

    public static string DefaultScenePath(uint id) => $"scenes/sala_{id}.ps1scene.json";

    /// <summary>Zonas de perigo da sala (fogo, ácido, espinhos...).</summary>
    public List<WorldHazardDef> Hazards { get; set; } = [];

    /// <summary>Luz da sala (direção, cor e ambiente); o padrão é a luz de sempre do jogo.</summary>
    public WorldLightDef Light { get; set; } = new();

    /// <summary>Interações da sala (mensagens e itens), até <see cref="WorldInteractionDef.MaxPerRoom"/>.</summary>
    public List<WorldInteractionDef> Interactions { get; set; } = [];

    /// <summary>Os sprites 2D postos na sala (item 45d): o atlas (a pasta de assets/sprites), o pé em metros (o mesmo
    /// sistema do ponto de chegada dos portais), a altura, o quadro e a velocidade.</summary>
    public List<WorldSpriteDef> Sprites { get; set; } = [];

    /// <summary>Neblina em metros: onde começa (<see cref="FogNear"/>) e onde fecha (<see cref="FogFar"/>); 0 e 0 = a da atmosfera.</summary>
    public float FogNear { get; set; }

    public float FogFar { get; set; }

    /// <summary>
    /// A cor livre da neblina da GTE (aval 23/10): [r, g, b] de 0 a 255; também é a cor de fundo da tela. null = a cor
    /// da atmosfera escolhida (Limpo, Silent Hill, Res. Evil, MGS).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int[]? FogColor { get; set; }

    /// <summary>
    /// A paleta animada (item 58, 1c): faixas de cores da paleta de uma textura da sala que giram no jogo (água, fogo,
    /// neon), sem mudar a textura. null ou vazio = nenhuma.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<WorldPaletteCycleDef>? PaletteCycles { get; set; }

    /// <summary>
    /// Textura até (item 58, 1a): além desta distância da câmera (metros), os triângulos do cenário com textura são
    /// desenhados lisos, na cor média da textura (a GPU desenha mais rápido; longe, perto da neblina, o detalhe já some).
    /// 0 = sempre com textura.
    /// </summary>
    public float TexFar { get; set; }

    /// <summary>
    /// 29/10: o teto da subdivisão pela luz assada (A3) nesta sala, em % de triângulos a mais; -1 = o do mundo
    /// (<c>luzAssada.extraMax</c>). As salas de fora com o terreno em placas já têm a malha fina: 0 economiza o desenho.
    /// </summary>
    public int LuzExtraMax { get; set; } = -1;

    /// <summary>
    /// 07/11/2026: o tamanho máximo (metros) da aresta de um triângulo com textura no cenário desta sala; maior que isso,
    /// o build divide (<see cref="Luz.LuzAssada.SubdividirTextura"/>, até 3 níveis). A parede grande perto da câmera não
    /// entorta a textura nem "pula" ao andar. 0 = não divide (o padrão).
    /// </summary>
    public float ArestaTextura { get; set; }

    /// <summary>O clima da sala (item 61a): chuva, neve ou folhas em volta da câmera. null = sem clima.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WorldWeatherDef? Clima { get; set; }

    /// <summary>
    /// As poças da sala (item 61e): retângulos no chão (y = 0), em metros [x0, z0, x1, z1], até
    /// <see cref="WorldWeatherDef.MaxPocas"/>. A poça brilha com o céu, faz ondas quando chove e acende com o raio, sem
    /// desenhar o cenário outra vez. null = nenhuma.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<float[]>? Pocas { get; set; }

    /// <summary>
    /// O terreno da sala aberta (10/11/2026): a grade das alturas com o mesmo corte da malha desenhada; o jogo tira a
    /// altura dos pés dela (<see cref="WorldTerrainDef"/>). null = o chão só pelas caixas de piso, como antes.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WorldTerrainDef? Terreno { get; set; }

    /// <summary>O céu da sala (N1, 11/11/2026), ver <see cref="WorldSkyDef"/>. null = sem céu (o fundo é a cor da neblina).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WorldSkyDef? Ceu { get; set; }

    /// <summary>O mar da sala (bloco AQ, 17/11/2026), ver <see cref="WorldSeaDef"/>. null = sem mar.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WorldSeaDef? Mar { get; set; }

    /// <summary>Preset visual por sala (Item 13/15): "padrao", "noir", "quente", "frio" ou "terror".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? VisualPreset { get; set; }

    /// <summary>Ativa/desativa dither de hardware GP0(E1h) bit 9 nesta sala. null = herda o global.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? DitheringAtivo { get; set; }

    /// <summary>Transição de entrada na sala (Item 14/15): "fade", "wipe_h", "wipe_v", "iris" ou "dissolve".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TransicaoEntrada { get; set; }

    /// <summary>Orçamento máximo de partículas VFX simultâneas nesta sala (Item 15/15). null = padrão.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? OrcamentoVfx { get; set; }

    /// <summary>Habilita câmera livre twin-stick nesta sala (Item 12/15). null = padrão.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? CameraLivre { get; set; }

    /// <summary>Problemas das poças (até 4, cada uma com 4 números finitos e lado de 0,1 a 16 m).</summary>
    public static List<string> ValidatePocas(List<float[]>? pocas)
    {
        var p = new List<string>();
        if (pocas == null) return p;
        if (pocas.Count > WorldWeatherDef.MaxPocas) p.Add($"poças: até {WorldWeatherDef.MaxPocas} por sala");
        foreach (float[] q in pocas)
        {
            if (q is not { Length: 4 } || q.Any(v => !float.IsFinite(v) || MathF.Abs(v) > 31))
            {
                p.Add("poças: cada uma com 4 números [x0, z0, x1, z1] em metros, dentro de 31 m do centro");
                continue;
            }
            float w = MathF.Abs(q[2] - q[0]), d = MathF.Abs(q[3] - q[1]);
            if (w < 0.1f || d < 0.1f || w > 16 || d > 16) p.Add("poças: lado de 0,1 a 16 m");
        }
        return p;
    }

    /// <summary>Problemas da "textura até" (0, ou de 2 a 60 m).</summary>
    public static List<string> ValidateTexFar(float m) =>
        m == 0 || (float.IsFinite(m) && m >= 2 && m <= 60) ? [] : ["textura até: de 2 a 60 m (0 = sempre com textura)"];

    /// <summary>Problemas da cor da neblina (3 números de 0 a 255, ou vazio).</summary>
    public static List<string> ValidateFogColor(int[]? c) =>
        c == null || (c.Length == 3 && c.All(v => v is >= 0 and <= 255)) ? [] : ["cor da neblina: 3 números de 0 a 255 (vermelho, verde, azul) ou vazio para a da atmosfera"];

    /// <summary>A cor da neblina como o jogo a lê: 0 = a da atmosfera; 0x01RRGGBB = a cor livre.</summary>
    public static uint FogColorCode(int[]? c) =>
        ValidateFogColor(c).Count == 0 && c != null ? 0x01000000u | ((uint)c[0] << 16) | ((uint)c[1] << 8) | (uint)c[2] : 0u;

    /// <summary>
    /// A câmera que segue o jogador (DT-191): [distância atrás, altura acima], em metros. null = a câmera fixa da sala (a
    /// do Studio, estilo Resident Evil). Com ela, o jogo monta a vista pelo jogador a cada quadro, com o amortecimento, o
    /// olhar adiante e o braço que encosta na parede (a colisão da sala); o modo foto também usa.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float[]? CameraSeguir { get; set; }

    /// <summary>Espaço fechado (interior, contém bordas) ou aberto (exterior, céu e horizonte).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public TipoEspacoSala Espaco { get; set; }

    /// <summary>Permitir pulo nesta sala (null = segue o GameFlow global; false = bloqueia pulo nesta sala).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? PermitirPulo { get; set; }

    /// <summary>Verdadeiro = impede o jogador de caminhar por cima de bordas com queda maior que um degrau.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ImpedirQuedaBorda { get; set; }

    /// <summary>Altura mínima de queda (metros) para causar dano ao pousar; 0 = sem dano por queda.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float AlturaDanoQueda { get; set; }

    /// <summary>Problemas da câmera de seguir (distância de 1 a 12 m, altura de 0,3 a 6 m).</summary>
    public static List<string> ValidateFollow(float[]? c) =>
        c == null || (c.Length == 2 && float.IsFinite(c[0]) && float.IsFinite(c[1]) && c[0] >= 1 && c[0] <= 12 && c[1] >= 0.3f && c[1] <= 6)
            ? [] : ["câmera de seguir: distância de 1 a 12 m e altura de 0,3 a 6 m (vazio = a câmera fixa da sala)"];

    /// <summary>Neblina em imagem: camada de textura semitransparente andando com o vento (ver <see cref="WorldFogImageDef"/>).</summary>
    public WorldFogImageDef FogImage { get; set; } = new();

    /// <summary>
    /// Carregamento por distância (mapas grandes): o cenário é dividido em células e o jogo só mantém na memória as que
    /// estão a até <see cref="LoadRadius"/> metros do jogador (geometria e texturas). 0 = a sala inteira de uma vez.
    /// </summary>
    public float LoadRadius { get; set; }

    /// <summary>Lado da célula de carregamento: metade do raio, entre 2 e 16 m.</summary>
    public static float CellMeters(float loadRadius) => Math.Clamp(loadRadius / 2, 2f, 16f);

    public static List<string> ValidateLoadRadius(float r) =>
        r == 0 || (float.IsFinite(r) && r >= 4 && r <= 30) ? [] : ["carregar até: de 4 a 30 m (0 = a sala inteira)"];

    /// <summary>Problemas da neblina em metros (a faixa que a GTE aceita: SetFogNearFar da Sony).</summary>
    public static List<string> ValidateFog(float near, float far)
    {
        var p = new List<string>();
        if (near == 0 && far == 0) return p;
        if (!float.IsFinite(near) || !float.IsFinite(far) || near < 0.1f || far > 63f || far - near < 0.1f)
        {
            p.Add("neblina: início de 0,1 m em diante, fim até 63 m e pelo menos 0,1 m depois do início (0 0 = a da atmosfera)");
        }
        return p;
    }
}

/// <summary>O que acontece quando o jogador aperta "Interagir" dentro da área.</summary>
public enum InteractionKind : byte
{
    /// <summary>Mostra a mensagem (até 3 linhas) numa caixa embaixo da tela.</summary>
    Mensagem = 0,

    /// <summary>Pega o item (a 1ª linha é o nome dele); a entidade ligada a ele some da sala.</summary>
    Item = 1,

    /// <summary>G8 (27/10): o esconderijo (o armário): "Interagir" entra e sai; dentro, os inimigos perdem o jogador, a
    /// vista é pelas frestas e o coração bate. Não dá para entrar com um inimigo a menos de 3 m.</summary>
    Esconder = 2,

    /// <summary>G10 (27/10): o alvo (a válvula, o galão): só o tiro pega; faíscas e o evento "quando interagir SALA N"
    /// dos scripts.</summary>
    Alvo = 3,

    /// <summary>07/11/2026: o cadeado: "Interagir" confere as chaves (<see cref="WorldInteractionDef.Chaves"/>) e, com todas, libera a
    /// porta. A lógica sai em script no build (<see cref="AcoesObjeto"/>).</summary>
    Cadeado = 4,

    /// <summary>07/11/2026: a travessia (o gancho, a tirolesa, o salto longo): "Interagir" leva o jogador voando até
    /// <see cref="WorldInteractionDef.Destino"/>, nesta sala ou em outra.</summary>
    Travessia = 5,

    /// <summary>Puzzle / Enigma interativo (7 tipos: cofre, tubos, código, sequência, deslizante 3×3, luzes lógicas, charada).</summary>
    Enigma = 6,

    /// <summary>Fala do personagem (texto + timbre/áudio) em cena ou área específica.</summary>
    FalaCena = 7,
}

/// <summary>
/// Interação da sala: área (metros) onde o jogador aperta "Interagir" para ler uma mensagem ou pegar um item. Um item
/// tem número (1 a 16, único no jogo) e pode ter um objeto da cena (uma entidade, pelo nome) que some quando é pego. Os
/// itens abrem portas trancadas (portal com "precisa do item").
/// </summary>
public sealed class WorldInteractionDef
{
    public const int MaxPerRoom = 8, MaxLines = 3, MaxItemId = 16;
    public static readonly string[] KindNames = ["Mensagem", "Item"];

    public InteractionKind Kind { get; set; }
    public float[] Min { get; set; } = [-0.5f, -2f, -0.5f];
    public float[] Max { get; set; } = [0.5f, 0f, 0.5f];

    /// <summary>Texto (até 3 linhas de até 34 letras); no item, a 1ª linha é o nome dele.</summary>
    public List<string> Lines { get; set; } = ["..."];

    /// <summary>Item: número de 1 a 16 (o mesmo que o portal pede).</summary>
    public byte ItemId { get; set; }

    /// <summary>Item: nome da entidade da cena que some quando o jogador pega (vazio = nenhuma).</summary>
    public string ItemObject { get; set; } = string.Empty;

    /// <summary>O estilo de texto da mensagem (o nome em fonts.json: a fonte, a cor, o tamanho e o efeito); vazio = o do jogo.</summary>
    public string Estilo { get; set; } = string.Empty;

    /// <summary>Cadeado: os números dos itens que abrem (de 1 a <see cref="MaxChaves"/> chaves).</summary>
    public List<byte> Chaves { get; set; } = [];

    /// <summary>Cadeado: o item escondido que ele dá ao abrir; a porta trancada pede este número.</summary>
    public byte Libera { get; set; }

    /// <summary>Cadeado: abrir gasta as chaves.</summary>
    public bool GastaChaves { get; set; }

    /// <summary>Cadeado: a flag dos scripts que ele liga ao abrir, para um puzzle (0 = nenhuma).</summary>
    public byte LigaFlag { get; set; }

    /// <summary>Cadeado: a cena (cutscene) que toca ao abrir, como a vista de perto; vazio = nenhuma.</summary>
    public string CenaId { get; set; } = string.Empty;

    /// <summary>Cadeado: a mensagem sem todas as chaves.</summary>
    public string TextoFalta { get; set; } = "PRECISO DA CHAVE.";

    /// <summary>Cadeado: a mensagem ao abrir.</summary>
    public string TextoAbriu { get; set; } = "ABRIU.";

    public const int MaxChaves = 4;

    /// <summary>Travessia: onde o jogador chega (metros, nas coordenadas da sala de destino).</summary>
    public float[] Destino { get; set; } = [0, 0, 0];

    /// <summary>Travessia: a sala de destino (0 = esta).</summary>
    public uint SalaDestino { get; set; }

    /// <summary>Travessia: quanto o voo sobe acima da linha reta, no meio do caminho (metros; 0 = reto).</summary>
    public float Arco { get; set; } = 1;

    /// <summary>Travessia: quantos quadros de vídeo o voo leva (60 = 1 s em NTSC).</summary>
    public int Quadros { get; set; } = 60;

    /// <summary>Fala opcional do personagem (ao pegar item, em cena/área ou ao resolver puzzle): até 3 linhas.</summary>
    public string[] FalaTexto { get; set; } = ["", "", ""];

    /// <summary>Nome do som/voz WAV→VAG no banco SPU (opcional; tocado antes da fala).</summary>
    public string FalaAudio { get; set; } = string.Empty;

    /// <summary>Timbre da voz sintética por fonemas (0 = sem voz, 1=Homem, 2=Mulher, 3=Idoso, 4=Monstro, 5=Rádio).</summary>
    public int FalaTimbre { get; set; }

    /// <summary>FalaCena: true = dispara automaticamente ao entrar na área; false = dispara ao interagir.</summary>
    public bool FalaAoEntrar { get; set; } = true;

    /// <summary>FalaCena: true = fala apenas uma vez (usa flag + uma_vez).</summary>
    public bool FalaUmaVez { get; set; } = true;

    /// <summary>Enigma: tipo do puzzle (0=cofre, 1=tubos, 2=código, 3=sequência, 4=deslizante, 5=luzes, 6=charada).</summary>
    public int EnigmaTipo { get; set; }

    /// <summary>Enigma: título mostrado no painel do puzzle.</summary>
    public string EnigmaTitulo { get; set; } = string.Empty;

    /// <summary>Enigma: configuração/solução no formato esperado pelo tipo escolhido.</summary>
    public string EnigmaDados { get; set; } = string.Empty;

    /// <summary>Enigma: dica opcional exibida no rodapé do puzzle.</summary>
    public string EnigmaDica { get; set; } = string.Empty;

    /// <summary>Enigma: item (1..16) entregue ao resolver (0 = nenhum).</summary>
    public byte EnigmaRecompensaItem { get; set; }

    /// <summary>Enigma: nome da textura PNG→TIM opcional usada como fundo/peças do puzzle.</summary>
    public string EnigmaTextura { get; set; } = string.Empty;

    public WorldInteractionDef Clone() => new()
    {
        Destino = [.. Destino], SalaDestino = SalaDestino, Arco = Arco, Quadros = Quadros,
        Estilo = Estilo, Chaves = [.. Chaves], Libera = Libera, GastaChaves = GastaChaves,
        LigaFlag = LigaFlag, CenaId = CenaId, TextoFalta = TextoFalta, TextoAbriu = TextoAbriu,
        Kind = Kind, Min = [.. Min], Max = [.. Max], Lines = [.. Lines], ItemId = ItemId, ItemObject = ItemObject,
        FalaTexto = [.. FalaTexto], FalaAudio = FalaAudio, FalaTimbre = FalaTimbre,
        FalaAoEntrar = FalaAoEntrar, FalaUmaVez = FalaUmaVez,
        EnigmaTipo = EnigmaTipo, EnigmaTitulo = EnigmaTitulo, EnigmaDados = EnigmaDados,
        EnigmaDica = EnigmaDica, EnigmaRecompensaItem = EnigmaRecompensaItem, EnigmaTextura = EnigmaTextura,
    };

    public List<string> Validate()
    {
        var p = new List<string>();
        if (Min is not { Length: 3 } || Max is not { Length: 3 } || Enumerable.Range(0, 3).Any(i => !(Min[i] < Max[i]))) p.Add("área com o mínimo menor que o máximo nos 3 eixos");
        else if (Min.Concat(Max).Any(v => MathF.Abs(v) > 31)) p.Add("área além de 31 m do centro da sala");
        if (Lines is null || Lines.Count == 0 || Lines.Count > MaxLines) p.Add($"de 1 a {MaxLines} linhas de texto");
        else if (Lines.Any(l => GameFlowDef.ForBiosFont(l ?? string.Empty).Length > GameFlowDef.MaxColumns)) p.Add($"linha com mais de {GameFlowDef.MaxColumns} letras");
        else if (Kind == InteractionKind.Item && string.IsNullOrWhiteSpace(Lines[0])) p.Add("o item precisa de nome (1ª linha)");
        if (Kind == InteractionKind.Item && ItemId is < 1 or > MaxItemId) p.Add($"item com número de 1 a {MaxItemId}");
        if (Kind == InteractionKind.Cadeado) p.AddRange(AcoesObjeto.ValidarCadeado(this));
        if (Kind == InteractionKind.Travessia) p.AddRange(AcoesObjeto.ValidarTravessia(this));
        if (Kind == InteractionKind.Enigma) p.AddRange(AcoesObjeto.ValidarEnigma(this));
        if (Kind == InteractionKind.FalaCena) p.AddRange(AcoesObjeto.ValidarFala(this));
        if (Kind == InteractionKind.Item) p.AddRange(AcoesObjeto.ValidarFalaOpcional(this));
        return p;
    }
}

/// <summary>Tipo de zona de perigo (só muda o nome e a cor no editor; o dano é o mesmo cálculo).</summary>
public enum HazardKind : byte
{
    Generico = 0,
    Fogo = 1,
    Acido = 2,
    Espinhos = 3,
    Eletrico = 4,
}

/// <summary>Zona de perigo da sala: o jogador dentro da caixa (metros) perde vida por segundo.</summary>
public sealed class WorldHazardDef
{
    public static readonly string[] KindNames = ["Genérico", "Fogo", "Ácido", "Espinhos", "Elétrico"];

    public float[] Min { get; set; } = [-0.5f, -0.5f, -0.5f];
    public float[] Max { get; set; } = [0.5f, 0f, 0.5f];

    /// <summary>Vida perdida por segundo (a vida cheia do jogador é 100).</summary>
    public int DamagePerSecond { get; set; } = 20;

    public HazardKind Kind { get; set; } = HazardKind.Fogo;

    public WorldHazardDef Clone() => new() { Min = (float[])Min.Clone(), Max = (float[])Max.Clone(), DamagePerSecond = DamagePerSecond, Kind = Kind };
}

/// <summary>Portal: caixa de disparo na sala de origem e ponto de chegada na sala de destino (metros).</summary>
public sealed class WorldPortalDef
{
    public uint From { get; set; }
    public uint To { get; set; }

    /// <summary>
    /// 0 = instantâneo, 1 = porta animada, 2 = streaming, 3 = sem tela de carregamento (item 59),
    /// 4 = estrada / caminho / passagem (dispara ao pisar com fade suave),
    /// 5 = corte rápido entre telas pré-renderizadas (dispara ao pisar com fade ágil).
    /// </summary>
    public uint Transition { get; set; } = 1;

    public const uint TransitionSeamless = 3;
    public const uint TransitionPassagem = 4;
    public const uint TransitionCortePreRender = 5;

    public float[] TriggerMin { get; set; } = [-0.5f, -1f, -0.5f];
    public float[] TriggerMax { get; set; } = [0.5f, 1f, 0.5f];
    public float[] Spawn { get; set; } = [0, 0, 0];

    /// <summary>Direção em graus (0..359) para onde o jogador olha ao chegar na sala destino (null = mantém a atual).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? SpawnYaw { get; set; }

    /// <summary>Índice da câmera fixa de chegada na sala destino (-1 = escolhe automaticamente pela zona).</summary>
    public int TargetCameraZone { get; set; } = -1;

    /// <summary>Rótulo amigável da passagem (ex.: "Porta do Templo", "Estrada para o Campo").</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string Rotulo { get; set; } = string.Empty;

    [JsonIgnore]
    public bool EhAutomatico => Transition is TransitionSeamless or TransitionPassagem or TransitionCortePreRender;

    public static int YawParaPs1(int? graus)
    {
        if (graus is not { } g) return -1;
        int norm = ((g % 360) + 360) % 360;
        return (int)MathF.Round(norm * (4096f / 360f)) & 4095;
    }

    /// <summary>Porta trancada: o portal só leva o jogador se ele tem este item (0 = aberta).</summary>
    public byte RequiresItem { get; set; }

    /// <summary>Mensagem quando o jogador chega à porta sem o item.</summary>
    public string LockedText { get; set; } = "ESTA TRANCADA.";

    /// <summary>07/11/2026: a entidade da cena que gira quando a porta abre (o nome); vazio = sem modelo. Gira em volta da origem dela.</summary>
    public string PortaObjeto { get; set; } = string.Empty;

    /// <summary>Quantos graus o modelo da porta gira ao abrir (negativo = para o outro lado).</summary>
    public int PortaGraus { get; set; } = 90;
}

/// <summary>Um sprite 2D posto numa sala (o "sprites" de cada sala no rooms.json, item 45d).</summary>
public sealed class WorldSpriteDef
{
    /// <summary>O nome da pasta do atlas em assets/sprites.</summary>
    public string Atlas { get; set; } = string.Empty;

    /// <summary>O pé do sprite em metros (o mesmo sistema do ponto de chegada dos portais).</summary>
    public float[] Pos { get; set; } = [0, 0, 0];

    /// <summary>A altura em metros (0 = a do sprite.json do atlas).</summary>
    public float Altura { get; set; }

    /// <summary>O quadro inicial.</summary>
    public int Quadro { get; set; }

    /// <summary>Quadros por segundo: -1 = o do atlas; 0 = parado no quadro.</summary>
    public int Fps { get; set; } = -1;

    /// <summary>Para onde o sprite olha, em graus no chão (0 = +Z, 90 = +X): num atlas de 8 direções escolhe a direção (DT-340).</summary>
    public float Frente { get; set; }

    public WorldSpriteDef Clone() => new() { Atlas = Atlas, Pos = [.. Pos], Altura = Altura, Quadro = Quadro, Fps = Fps, Frente = Frente };
}

/// <summary>
/// Mundo do jogo: <c>&lt;projeto&gt;/rooms.json</c> (versionado). É a fonte que o <see cref="WorldBuilder"/> usa para
/// gerar <c>world_rooms_data.c</c> e os TMD das salas — no F5 do Studio, no <c>ps1cli assets/build</c> e na esteira.
/// </summary>
public sealed class WorldFile
{
    public const string FileName = "rooms.json";
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;
    public string Title { get; set; } = "Mundo";
    public List<WorldRoomDef> Rooms { get; set; } = [];
    public List<WorldPortalDef> Portals { get; set; } = [];

    /// <summary>
    /// A oclusão de ambiente e o rebote de cor das salas (item 52a), calculados no PC na exportação e gravados no fim do
    /// TMD de cada sala (o console multiplica a luz pronta uma vez, na entrada da sala). Desligada por padrão.
    /// </summary>
    public Luz.OclusaoOpcao Oclusao { get; set; } = new();

    /// <summary>
    /// A luz pronta do cenário suavizada (item 60d): a normal de cada canto pela média das faces vizinhas até o ângulo de
    /// corte, gravada no fim do TMD de cada sala. Desligada por padrão (o cenário de hoje continua com uma normal por face).
    /// </summary>
    public Luz.SuavizacaoOpcao Suavizacao { get; set; } = new();

    /// <summary>
    /// A luz assada do cenário (A1, 26/10): o ambiente com sombra de contato, o sol e as lâmpadas fixas com sombra e o
    /// rebatimento, calculados no PC e gravados no fim do TMD de cada sala. Desligada por padrão.
    /// </summary>
    public Luz.LuzAssadaOpcao LuzAssada { get; set; } = new();

    /// <summary>
    /// LC2 (12/11/2026, o laço do cenário): os pares de triângulos vizinhos no mesmo plano do cenário viram quads no TMD
    /// (<see cref="Assets.Compilers.TmdWriter.Pares"/>), só dentro do mesmo pedaço. Desligado por padrão até o PS1 desenhar o
    /// quad e o gate de sala mostrar o ganho.
    /// </summary>
    public bool Quads { get; set; }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static string PathIn(string projectDir) => Path.Combine(projectDir, FileName);

    /// <summary>Como <see cref="TryLoad"/>, mas um rooms.json ilegível vira problema na lista em vez de exceção.</summary>
    public static WorldFile? TryLoadQuiet(string projectDir, List<string> problems)
    {
        try
        {
            return TryLoad(projectDir);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
        {
            problems.Add($"rooms.json inválido: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 11/11/2026: o Studio monta o rooms.json a partir do grafo das salas, que só conhece os campos que ele edita; o resto
    /// (o terreno, o céu, o teto da luz assada, a aresta da textura, as opções do mundo e o que vier depois) se perdia a cada
    /// gravação. Aqui, todo campo do mundo e de cada sala (pelo id) que não está em <paramref name="camposDoMundo"/> ou
    /// <paramref name="camposDaSala"/> vem do arquivo do disco. Sem o disco (projeto novo), nada muda.
    /// </summary>
    public static void PreservarDoDisco(WorldFile novo, WorldFile? disco, IReadOnlyCollection<string> camposDoMundo,
        IReadOnlyCollection<string> camposDaSala)
    {
        ArgumentNullException.ThrowIfNull(novo);
        ArgumentNullException.ThrowIfNull(camposDoMundo);
        ArgumentNullException.ThrowIfNull(camposDaSala);
        if (disco == null) return;
        foreach (System.Reflection.PropertyInfo p in typeof(WorldFile).GetProperties())
            if (p.CanWrite && p.GetIndexParameters().Length == 0 && !camposDoMundo.Contains(p.Name)) p.SetValue(novo, p.GetValue(disco));
        var porId = disco.Rooms.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First());
        foreach (WorldRoomDef r in novo.Rooms)
        {
            if (!porId.TryGetValue(r.Id, out WorldRoomDef? d)) continue;
            foreach (System.Reflection.PropertyInfo p in typeof(WorldRoomDef).GetProperties())
                if (p.CanWrite && p.GetIndexParameters().Length == 0 && !camposDaSala.Contains(p.Name)) p.SetValue(r, p.GetValue(d));
        }
    }

    public static WorldFile? TryLoad(string projectDir)
    {
        string p = PathIn(projectDir);
        return File.Exists(p) ? Load(p) : null;
    }

    public static WorldFile Load(string path)
    {
        WorldFile w = JsonSerializer.Deserialize<WorldFile>(File.ReadAllText(path), Options)
                      ?? throw new InvalidDataException("rooms.json vazio.");
        if (w.Version > CurrentVersion) throw new InvalidDataException($"rooms.json de uma versão mais nova (v{w.Version}).");
        var ids = new HashSet<uint>();
        foreach (WorldRoomDef r in w.Rooms)
        {
            if (!ids.Add(r.Id)) throw new InvalidDataException($"rooms.json: id de sala repetido ({r.Id}).");
            if (r.BoundsMin.Length != 3 || r.BoundsMax.Length != 3) throw new InvalidDataException($"Sala {r.Id}: limites precisam de 3 valores.");
            foreach (WorldHazardDef h in r.Hazards)
            {
                if (h.Min.Length != 3 || h.Max.Length != 3) throw new InvalidDataException($"Sala {r.Id}: zona de perigo com valores incompletos.");
                if (h.Min[0] > h.Max[0] || h.Min[1] > h.Max[1] || h.Min[2] > h.Max[2]) throw new InvalidDataException($"Sala {r.Id}: zona de perigo com mínimo maior que o máximo.");
                if (h.DamagePerSecond is < 1 or > 1000) throw new InvalidDataException($"Sala {r.Id}: dano da zona de perigo fora de 1..1000 por segundo.");
                if (!Enum.IsDefined(h.Kind)) throw new InvalidDataException($"Sala {r.Id}: tipo de zona de perigo desconhecido.");
            }
        }
        foreach (WorldPortalDef p in w.Portals)
        {
            if (!ids.Contains(p.From) || !ids.Contains(p.To)) throw new InvalidDataException($"Portal {p.From}->{p.To} aponta para sala inexistente.");
            if (p.TriggerMin.Length != 3 || p.TriggerMax.Length != 3 || p.Spawn.Length != 3) throw new InvalidDataException($"Portal {p.From}->{p.To}: valores incompletos.");
        }
        return w;
    }

    public void Save(string path)
    {
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Options));
        File.Move(tmp, path, overwrite: true);
    }
}

/// <summary>
/// Uma faixa da paleta que gira (item 58, 1c): a textura (o nome em assets/textures, sem o "tex_"), a 1ª cor da faixa,
/// quantas cores (par, de 2 a 64) e quantos quadros cada passo dura (1 a 60; a 60 por segundo).
/// </summary>
public sealed class WorldPaletteCycleDef
{
    public const int MaxPerRoom = 8;
    public const int MaxColors = 64;

    public string Texture { get; set; } = "";
    public int First { get; set; }
    public int Count { get; set; } = 4;
    public int Frames { get; set; } = 4;

    /// <summary>Os problemas desta faixa numa paleta de <paramref name="colors"/> cores (16 em 4 bits, 256 em 8 bits).</summary>
    public List<string> Validate(int colors)
    {
        var p = new List<string>();
        if (Count < 2 || Count > MaxColors || Count % 2 != 0) p.Add($"paleta animada de '{Texture}': de 2 a {MaxColors} cores, em número par");
        if (First < 0 || First + Count > colors) p.Add($"paleta animada de '{Texture}': as cores {First} a {First + Count - 1} não cabem na paleta de {colors} cores");
        if (Frames < 1 || Frames > 60) p.Add($"paleta animada de '{Texture}': cada passo de 1 a 60 quadros");
        return p;
    }

    public WorldPaletteCycleDef Clone() => new() { Texture = Texture, First = First, Count = Count, Frames = Frames };

    /// <summary>O texto do painel: "textura 1ª_cor cores quadros", separados por ";" (ex.: "agua 1 8 4; fogo 0 6 3").</summary>
    public static string Format(IReadOnlyList<WorldPaletteCycleDef>? cycles) =>
        cycles == null ? "" : string.Join("; ", cycles.Select(c => $"{c.Texture} {c.First} {c.Count} {c.Frames}"));

    /// <summary>Lê o texto do painel; vazio = nenhuma. Os limites que dependem da textura (16 ou 256 cores) são do build.</summary>
    public static List<WorldPaletteCycleDef>? Parse(string? text, out List<string> problems)
    {
        problems = [];
        var list = new List<WorldPaletteCycleDef>();
        foreach (string item in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] t = item.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (t.Length != 4 || !int.TryParse(t[1], out int first) || !int.TryParse(t[2], out int count) || !int.TryParse(t[3], out int frames))
            {
                problems.Add($"paleta animada: '{item}' não é 'textura 1ª_cor cores quadros' (ex.: agua 1 8 4)");
                continue;
            }
            var c = new WorldPaletteCycleDef { Texture = t[0], First = first, Count = count, Frames = frames };
            problems.AddRange(c.Validate(256));
            list.Add(c);
        }
        if (list.Count > MaxPerRoom) problems.Add($"paleta animada: no máximo {MaxPerRoom} por sala");
        return list.Count == 0 ? null : list;
    }
}
