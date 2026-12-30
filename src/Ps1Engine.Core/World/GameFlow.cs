using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Ps1Engine.Core.World;

/// <summary>
/// Roteiro do jogo (<c>game_flow.json</c> no projeto): o que o jogo mostra do começo ao fim, depois da logo da Sony
/// (a BIOS do PS1 desenha a logo ao ligar, antes do jogo):
/// <list type="number">
/// <item>tela de início: o título do jogo e "aperte START" piscando;</item>
/// <item>menu (Game Director, submódulo 2): Novo jogo começa na sala inicial (<see cref="StartRoom"/>);</item>
/// <item>jogo: entrar na <b>área do final</b> (uma caixa numa sala) termina o jogo;</item>
/// <item>tela do final: as linhas de texto por alguns segundos (START pula);</item>
/// <item>créditos (submódulo 4) e de volta à tela de início.</item>
/// </list>
/// O jogo escreve com a fonte da BIOS (ASCII, 36 colunas): os textos vão sem acento para o C (<see cref="ForBiosFont"/>).
/// </summary>
public sealed class GameFlowDef
{
    public const string FileName = "game_flow.json";
    public const int MaxColumns = 34;
    public const int MaxEndingLines = 12;

    /// <summary>Letras por linha na fonte da BIOS: 34 (36 colunas), ou 28 na tela de 256 (30 colunas).</summary>
    public static int MaxColumnsFor(int screenWidth) => screenWidth == 256 ? 28 : MaxColumns;

    public string Title { get; set; } = "MEU JOGO PS1";
    public string PressStart { get; set; } = "APERTE START";
    public string Footer { get; set; } = "(C) 2026";

    /// <summary>
    /// F1 (27/10): a versão do jogo (ex.: "1.0.3"). O build junta a data e o commit do git e mostra no canto da tela de
    /// início, no TTY (<c>PS1ENGINE:VERSAO</c>) e em <c>output/VERSAO.txt</c>, para saber qual disco foi testado.
    /// </summary>
    public string Version { get; set; } = "0.1.0";

    /// <summary>Sala do final (id do rooms.json); 0 = o jogo não tem final.</summary>
    public uint EndingRoom { get; set; }

    /// <summary>Área do final (metros, mundo da sala): o jogador com os pés dentro dela termina o jogo.</summary>
    public float[] EndingMin { get; set; } = [-1, -2, -1];
    public float[] EndingMax { get; set; } = [1, 0, 1];

    public List<string> EndingLines { get; set; } = ["FIM"];

    /// <summary>
    /// Os outros finais (25/10, os 3 finais do Hollow Creek): até <see cref="MaxOtherEndings"/> textos; o eventos.ps1s
    /// escolhe com <c>final N</c> (1 = o primeiro daqui; 0 = <see cref="EndingLines"/>) antes de o jogador chegar à área do
    /// final, ou termina na hora com <c>terminar</c> (o tempo da fuga que acaba).
    /// </summary>
    public List<List<string>> OtherEndings { get; set; } = [];

    public const int MaxOtherEndings = 3;
    public int EndingSeconds { get; set; } = 6;

    /// <summary>Onde o jogador começa o Novo jogo, na sala inicial (metros, pés no chão).</summary>
    public float[] StartPosition { get; set; } = [0, 0, 8];

    /// <summary>Sala do Novo jogo (id do rooms.json; Game Director, Estrutura do jogo); 0 = a primeira da lista.</summary>
    public uint StartRoom { get; set; }

    /// <summary>Vídeo de abertura (id do videos.json): toca depois do logo da BIOS, antes da tela de início. Vazio = nenhum.</summary>
    public string IntroVideo { get; set; } = string.Empty;

    // ---- abertura do estúdio (Game Director, submódulo 1): imagem e texto legal, antes do vídeo de abertura ----

    /// <summary>TIM de 16 bits no projeto (assets/splash/*.tim, feita pelo Studio a partir de PNG/BMP/JPG), ou vazio.</summary>
    public string SplashImage { get; set; } = string.Empty;

    /// <summary>
    /// A imagem de fundo das telas de "aperte Start" e do menu (07/11/2026): TIM de 16 bits no projeto, como a da abertura
    /// (assets/splash/*.tim). Vazia, o fundo é a imagem da abertura, se ela for do jogo; o logo gerado não vira fundo.
    /// </summary>
    public string TitleImage { get; set; } = string.Empty;

    /// <summary>Até 4 linhas de texto (aviso legal, "apresenta"...), na fonte da BIOS, embaixo.</summary>
    public List<string> SplashLines { get; set; } = [];

    /// <summary>Quadros (60/s) para aparecer, ficar e sumir.</summary>
    public int SplashFadeIn { get; set; } = 30;

    public int SplashHold { get; set; } = 120;

    public int SplashFadeOut { get; set; } = 30;

    public bool SplashSkippable { get; set; } = true;

    /// <summary>Espaço de som (aba Sons) que toca quando a abertura começa, ou vazio.</summary>
    public string SplashSound { get; set; } = string.Empty;

    /// <summary>Faixa de música do CD (2 em diante) enquanto a abertura fica na tela; 0 = nenhuma.</summary>
    public int SplashTrack { get; set; }

    /// <summary>Resolução da tela do jogo (ver <see cref="ScreenMode"/>): largura 256/320/368/512/640, altura 240 ou 480 (entrelaçado).</summary>
    public int ScreenWidth { get; set; } = ScreenMode.DefaultWidth;

    public int ScreenHeight { get; set; } = ScreenMode.DefaultHeight;

    /// <summary>Larguras que o jogador também pode escolher nas Opções (altura 240); vazio = só a do roteiro.</summary>
    public List<int> PlayerScreenWidths { get; set; } = [];

    /// <summary>Tela de carregamento (troca de sala, enquanto o CD lê): o texto, com os pontos animados. Vazio = "CARREGANDO".</summary>
    public string LoadingText { get; set; } = "CARREGANDO";

    /// <summary>Quadros mínimos da tela de carregamento (60 = 1 s), para ela não piscar quando a leitura é rápida.</summary>
    public int LoadingMinFrames { get; set; } = 20;

    /// <summary>Lanterna do jogador (ver <see cref="Flashlight"/>): o jogo tem, começa ligada, alcance (m), abertura do cone (°, inteiro) e cor.</summary>
    public bool FlashlightEnabled { get; set; }

    public bool FlashlightStartOn { get; set; } = true;

    public float FlashlightRange { get; set; } = 8;

    public int FlashlightAngle { get; set; } = 40;

    public int[] FlashlightColor { get; set; } = [255, 236, 190];
    /// <summary>03/11 (DT-445): a sombra da lanterna (os móveis e paredes tapam o facho). Custa ~80 linhas por quadro numa
    /// sala cheia; o Hollow desliga.</summary>
    public bool FlashlightShadows { get; set; } = true;
    /// <summary>03/11 (DT-445): o facho da lanterna longa desenhado no chão como um leque em funil (16 triângulos), para o
    /// chão de fora, que tem poucos vértices. Desligado: só a luz por vértice.</summary>
    public bool FlashlightFunnel { get; set; }
    /// <summary>
    /// 09/11/2026: o estilo da lanterna. 0 = a clássica (na mão, o cone por vértice ou o funil). 1 = a dos survival horror do
    /// PS1: nasce no osso do tronco e balança com a animação, aponta com inércia (massa-mola) e se inclina para o item perto,
    /// o cone tem a assinatura do refletor (a LUT), a luz depende do ângulo da face (N·L), os polígonos debaixo do facho são
    /// divididos, a luz rasga a neblina escura, 5 raios cortam a luz na parede e a lente brilha (estrela, halo e anéis)
    /// quando a lanterna encara a câmera. Com 1, a borda de dentro do cone fica na metade da de fora (90° = 22,5° e 45°).
    /// </summary>
    public int FlashlightStyle { get; set; }

    /// <summary>
    /// Textura perto da câmera (ideia do PSoXide, código próprio): 0 = desligada, 1 = normal (divide quando a textura
    /// entortaria mais de 16 px), 2 = alta (8 px). Custa CPU nos triângulos divididos: na sala 1 do exemplo, +23% na
    /// normal e +55% na alta (TEXSUBCURVE, medido no emulador; docs/TEXTURA_PERTO_DA_CAMERA.md).
    /// </summary>
    public int TextureCorrection { get; set; } = 1;

    /// <summary>
    /// Letterbox cinematográfico via DR_AREA + barras (zero risco de dessincronismo CRT):
    /// 0 = 320×240 (cheio), 1 = 320×208 (−13,3% fillrate GPU), 2 = 320×192 (−20,0% fillrate GPU).
    /// </summary>
    public int LetterboxMode { get; set; }

    /// <summary>
    /// Tremor da câmera por "trauma" (item 52d): 0 = desligado, 1 = fraco, 2 = normal, 3 = forte. Cada golpe no jogador
    /// soma trauma, que cai em 1 s; a câmera fixa da sala não muda, só a vista desenhada treme (custo de uma matriz).
    /// </summary>
    public int CameraShake { get; set; } = 2;

    /// <summary>
    /// O alvo de quadros por segundo do jogo (22/10, a regra de FPS do PS1): 60 (o quadro cabe em 263 linhas de varredura
    /// do NTSC) ou 30 (em 2 quadros de vídeo, 526 linhas). O robô de QA do gate mede o quadro inteiro (a sala, o jogador,
    /// os inimigos da sala e a barra de vida) em cada ponto de cada sala e reprova o que passar do orçamento do alvo.
    /// </summary>
    public int FramesPerSecond { get; set; } = 60;

    /// <summary>
    /// O modo demonstração (item 58, 4b): com a tela de início parada estes segundos, o jogo toca a fita DEMO.BIN do
    /// disco (posta pelo ▶ Jogar, "Usar como demonstração"); qualquer botão volta ao início. 0 = desligado.
    /// </summary>
    public int DemoSeconds { get; set; } = 20;

    /// <summary>
    /// A arma presa a um item (25/10, o Hollow Creek): sem o item <see cref="WeaponItem"/> (1 a 16) o jogador não mira nem
    /// atira; 0 = armado desde o começo. Com <see cref="AmmoItem"/> (1 a 16), cada tiro gasta 1 da quantidade desse item
    /// no inventário e, sem nenhuma, o tiro não sai (o som "VAZIO", se o jogo tiver); 0 = munição sem fim.
    /// </summary>
    public int WeaponItem { get; set; }

    public int AmmoItem { get; set; }

    /// <summary>G5 (27/10): a granulação de filme na tela do jogo, de 0 (desligada) a 100 (forte).</summary>
    public int Granulacao { get; set; }

    /// <summary>G2 (27/10): a troca entre as câmeras fixas da sala (os gatilhos): 0 = corte seco (como Resident Evil), 1 =
    /// escurecer rápido (a tela some no preto e volta em 1/6 s, mais suave).</summary>
    public int CameraCut { get; set; }

    /// <summary>
    /// O jogador e o cansaço (01/11, o Hollow Creek): andar e correr em m/s; o fôlego da corrida em segundos (0 = corre
    /// sem cansar) e os segundos para recuperar o fôlego todo parado ou andando. Sem fôlego, só anda até recuperar 40%.
    /// O dos inimigos é igual (0 = correm sem cansar). <see cref="JumpEnabled"/>: o botão de pular faz alguma coisa.
    /// </summary>
    public float PlayerWalkSpeed { get; set; } = 1.4f;

    public float PlayerRunSpeed { get; set; } = 4f;

    public float StaminaSeconds { get; set; }

    public float StaminaRecoverSeconds { get; set; } = 6f;

    public float EnemyStaminaSeconds { get; set; }

    public float EnemyRecoverSeconds { get; set; } = 4f;

    public bool JumpEnabled { get; set; } = true;

    /// <summary>Q5 (28/11/2026): os segundos depois da morte até o corpo do inimigo esmaecer e sair, liberando a vaga (0 = o corpo fica; até 120).</summary>
    public int CorpoSomeSegundos { get; set; }

    /// <summary>H3 (11/11/2026): o índice de tensão (PTI). Desligado por padrão: ligar e os pesos são escolha do jogo.</summary>
    public TensaoDef Tensao { get; set; } = new();

    /// <summary>As linhas de varredura do NTSC que cabem num quadro do alvo (263 por quadro de vídeo).</summary>
    public static int LinesBudget(int fps) => fps == 30 ? 2 * 263 : 263;

    /// <summary>O limite em pixels que vai para o jogo (0 = desligada).</summary>
    public static int TextureErrorPx(int level) => level switch { 1 => 16, 2 => 8, _ => 0 };

    /// <summary>Tela de Opções do jogo (menu → Opções): quais itens aparecem e os valores com que o jogo começa.</summary>
    public GameOptionsDef OptionsScreen { get; set; } = new();

    /// <summary>
    /// Abertura em fases (depois da abertura do estúdio, antes do vídeo): cada fase é uma tela com cor de fundo, imagem
    /// opcional, som ou música, e o tempo de aparecer, ficar e sumir com a curva escolhida (linear ou suave). Até
    /// <see cref="SplashPhase.MaxPhases"/>. Genérica: a arte e o som são do projeto (nada da abertura da Sony).
    /// </summary>
    public List<SplashPhase> SplashPhases { get; set; } = [];

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasSplash => !string.IsNullOrEmpty(SplashImage) || SplashLines.Any(l => !string.IsNullOrEmpty(l));

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static string PathIn(string projectDir) => Path.Combine(projectDir, FileName);

    /// <summary>O roteiro do projeto, ou o padrão se ainda não existir.</summary>
    public static GameFlowDef Load(string projectDir)
    {
        string p = PathIn(projectDir);
        if (!File.Exists(p)) return new GameFlowDef();
        return JsonSerializer.Deserialize<GameFlowDef>(File.ReadAllText(p), Options) ?? new GameFlowDef();
    }

    public void Save(string projectDir)
    {
        string p = PathIn(projectDir);
        File.WriteAllText(p + ".tmp", JsonSerializer.Serialize(this, Options));
        File.Move(p + ".tmp", p, overwrite: true);
    }

    public GameFlowDef Clone() => new()
    {
        Title = Title, PressStart = PressStart, Footer = Footer, Version = Version, EndingRoom = EndingRoom, EndingMin = [.. EndingMin], EndingMax = [.. EndingMax],
        EndingLines = [.. EndingLines], OtherEndings = [.. (OtherEndings ?? []).Select(e => new List<string>(e))], EndingSeconds = EndingSeconds, StartPosition = [.. StartPosition], StartRoom = StartRoom, IntroVideo = IntroVideo,
        SplashImage = SplashImage, TitleImage = TitleImage, SplashLines = [.. SplashLines], SplashFadeIn = SplashFadeIn, SplashHold = SplashHold, SplashFadeOut = SplashFadeOut,
        SplashSkippable = SplashSkippable, SplashSound = SplashSound, SplashTrack = SplashTrack,
        SplashPhases = [.. SplashPhases.Select(x => x with { })], LoadingText = LoadingText, LoadingMinFrames = LoadingMinFrames,
        ScreenWidth = ScreenWidth, ScreenHeight = ScreenHeight, PlayerScreenWidths = [.. PlayerScreenWidths ?? []],
        FlashlightEnabled = FlashlightEnabled, FlashlightStartOn = FlashlightStartOn, FlashlightRange = FlashlightRange,
        FlashlightAngle = FlashlightAngle, FlashlightColor = [.. FlashlightColor], FlashlightShadows = FlashlightShadows, FlashlightFunnel = FlashlightFunnel, FlashlightStyle = FlashlightStyle, OptionsScreen = (OptionsScreen ?? new()).Clone(), TextureCorrection = TextureCorrection, LetterboxMode = LetterboxMode,
        CameraShake = CameraShake, FramesPerSecond = FramesPerSecond, DemoSeconds = DemoSeconds,
        WeaponItem = WeaponItem, AmmoItem = AmmoItem, Granulacao = Granulacao, CameraCut = CameraCut,
        PlayerWalkSpeed = PlayerWalkSpeed, PlayerRunSpeed = PlayerRunSpeed, StaminaSeconds = StaminaSeconds,
        StaminaRecoverSeconds = StaminaRecoverSeconds, EnemyStaminaSeconds = EnemyStaminaSeconds,
        EnemyRecoverSeconds = EnemyRecoverSeconds, JumpEnabled = JumpEnabled, CorpoSomeSegundos = CorpoSomeSegundos, Tensao = (Tensao ?? new()).Clone(),
    };

    /// <summary>Problemas do roteiro (com o mundo para conferir a sala do final).</summary>
    public List<string> Validate(WorldFile? world)
    {
        var p = new List<string>();
        void Text(string name, string? s, bool required)
        {
            if (required && string.IsNullOrWhiteSpace(s)) p.Add($"roteiro: {name} vazio");
            else if (s != null && ForBiosFont(s).Length > MaxColumnsFor(ScreenWidth)) p.Add($"roteiro: {name} com mais de {MaxColumnsFor(ScreenWidth)} letras (a fonte da BIOS tem {MaxColumnsFor(ScreenWidth) + 2} colunas na tela)");
        }
        Text("título", Title, true);
        Text("texto de início", PressStart, true);
        Text("rodapé", Footer, false);
        if (string.IsNullOrWhiteSpace(Version) || Version.Length > 12 || !Version.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '-'))
        {
            p.Add("roteiro: a versão tem de ter até 12 letras, números, pontos ou traços (ex.: 1.0.3)");
        }
        if (StartPosition is not { Length: 3 } || StartPosition.Any(v => !float.IsFinite(v) || MathF.Abs(v) > 31))
        {
            p.Add("roteiro: posição inicial do jogador: 3 números em metros, até 31 m do centro da sala");
        }
        if (StartRoom != 0 && world != null && world.Rooms.All(r => r.Id != StartRoom)) p.Add($"roteiro: a sala inicial ({StartRoom}) não existe no rooms.json");
        if (SplashLines.Count > 4) p.Add("abertura do estúdio: até 4 linhas de texto");
        Text("texto da tela de carregamento", LoadingText, false);
        p.AddRange(ScreenMode.Validate(ScreenWidth, ScreenHeight));
        p.AddRange(ScreenMode.ValidatePlayer(ScreenWidth, ScreenHeight, PlayerScreenWidths));
        if (!float.IsFinite(FlashlightRange) || FlashlightRange < 1 || FlashlightRange > 20) p.Add("lanterna: alcance de 1 a 20 m");
        if (FlashlightAngle is < 10 or > 120) p.Add("lanterna: abertura do cone de 10 a 120 graus");
        if (FlashlightStyle is < 0 or > 1) p.Add("lanterna: o estilo é 0 (a clássica) ou 1 (presa ao tronco, com o brilho na lente)");
        if (FlashlightColor is not { Length: 3 } || FlashlightColor.Any(c => c is < 0 or > 255)) p.Add("lanterna: cor com 3 valores de 0 a 255");
        p.AddRange((OptionsScreen ?? new()).Validate());
        if (TextureCorrection is < 0 or > 2) p.Add("textura perto da câmera: 0 (desligada), 1 (normal) ou 2 (alta)");
        if (LetterboxMode is < 0 or > 2) p.Add("letterbox: 0 (320×240), 1 (320×208) ou 2 (320×192)");
        if (CameraShake is < 0 or > 3) p.Add("tremor da câmera: 0 (desligado), 1 (fraco), 2 (normal) ou 3 (forte)");
        if (FramesPerSecond is not (60 or 30)) p.Add("quadros por segundo: 60 ou 30");
        if (!float.IsFinite(PlayerWalkSpeed) || !float.IsFinite(PlayerRunSpeed) || PlayerWalkSpeed is < 0.3f or > 4f || PlayerRunSpeed < PlayerWalkSpeed || PlayerRunSpeed > 8f)
            p.Add("jogador: andar de 0,3 a 4 m/s e correr do andar até 8 m/s");
        if (!float.IsFinite(StaminaSeconds) || !float.IsFinite(EnemyStaminaSeconds) || StaminaSeconds is < 0 or > 60 || EnemyStaminaSeconds is < 0 or > 60)
            p.Add("cansaço: o fôlego de 0 (sem cansaço) a 60 s");
        if (!float.IsFinite(StaminaRecoverSeconds) || !float.IsFinite(EnemyRecoverSeconds) || StaminaRecoverSeconds is < 0.5f or > 60 || EnemyRecoverSeconds is < 0.5f or > 60)
            p.Add("cansaço: recuperar o fôlego de 0,5 a 60 s");
        p.AddRange((Tensao ?? new()).Validate());
        if (CorpoSomeSegundos is < 0 or > 120) p.Add("o corpo que some: de 0 (o corpo fica) a 120 s depois da morte");
        if (DemoSeconds != 0 && DemoSeconds is < 5 or > 120) p.Add("demonstração: de 5 a 120 s parado na tela de início (0 = desligada)");
        if (WeaponItem is < 0 or > WorldInteractionDef.MaxItemId || AmmoItem is < 0 or > WorldInteractionDef.MaxItemId)
            p.Add($"arma e munição: o item de 0 (sem) a {WorldInteractionDef.MaxItemId}");
        if (LoadingMinFrames is < 0 or > 300) p.Add("tela de carregamento: de 0 a 300 quadros (5 s) no mínimo");
        if (SplashPhases.Count > SplashPhase.MaxPhases) p.Add($"abertura em fases: no máximo {SplashPhase.MaxPhases} fases");
        for (int i = 0; i < SplashPhases.Count; i++)
        {
            SplashPhase ph = SplashPhases[i];
            string w = $"fase {i + 1} da abertura";
            if (ph.FadeIn is < 0 or > 120 || ph.FadeOut is < 0 or > 120) p.Add($"{w}: aparecer e sumir de 0 a 120 quadros (2 s)");
            if (ph.Hold is < 1 or > 1800) p.Add($"{w}: ficar na tela de 1 a 1800 quadros (30 s)");
            if (ph.Color is not { Length: 3 } || ph.Color.Any(c => c is < 0 or > 255)) p.Add($"{w}: cor de fundo com 3 valores de 0 a 255");
            if (ph.Track is < 0 or > 99 || ph.Track == 1) p.Add($"{w}: faixa de música de 2 a 99 (a 1 é a de dados) ou 0");
            if (!string.IsNullOrEmpty(ph.Sound) && Audio.GameSounds.Slots.All(sl => sl.Id != ph.Sound)) p.Add($"{w}: o som '{ph.Sound}' não existe (aba Sons)");
        }
        for (int i = 0; i < SplashLines.Count; i++) Text($"linha {i + 1} da abertura do estúdio", SplashLines[i], false);
        if (SplashFadeIn is < 0 or > 120 || SplashFadeOut is < 0 or > 120) p.Add("abertura do estúdio: aparecer e sumir de 0 a 120 quadros (2 s)");
        if (SplashHold is < 1 or > 1800) p.Add("abertura do estúdio: ficar na tela de 1 a 1800 quadros (30 s)");
        if (SplashTrack is < 0 or > 99 || SplashTrack == 1) p.Add("abertura do estúdio: faixa de música de 2 a 99 (a 1 é a de dados) ou 0");
        if (!string.IsNullOrEmpty(SplashSound) && Audio.GameSounds.Slots.All(s => s.Id != SplashSound)) p.Add($"abertura do estúdio: o som '{SplashSound}' não existe (aba Sons)");
        if (EndingRoom != 0)
        {
            if (world != null && world.Rooms.All(r => r.Id != EndingRoom)) p.Add($"roteiro: a sala do final ({EndingRoom}) não existe no rooms.json");
            if (EndingMin is not { Length: 3 } || EndingMax is not { Length: 3 } || Enumerable.Range(0, 3).Any(i => !(EndingMin[i] < EndingMax[i])))
            {
                p.Add("roteiro: área do final precisa de mínimo menor que o máximo nos 3 eixos");
            }
            else if (EndingMin.Concat(EndingMax).Any(v => MathF.Abs(v) > 31)) p.Add("roteiro: área do final além de 31 m do centro da sala");
            if (EndingLines is null || EndingLines.Count == 0 || EndingLines.Count > MaxEndingLines) p.Add($"roteiro: o final precisa de 1 a {MaxEndingLines} linhas de texto");
            else for (int i = 0; i < EndingLines.Count; i++) Text($"linha {i + 1} do final", EndingLines[i], false);
            if ((OtherEndings?.Count ?? 0) > MaxOtherEndings) p.Add($"roteiro: no máximo {MaxOtherEndings} outros finais");
            for (int k = 0; k < (OtherEndings?.Count ?? 0); k++)
            {
                List<string> e = OtherEndings![k];
                if (e is null || e.Count == 0 || e.Count > MaxEndingLines) p.Add($"roteiro: o final {k + 1} precisa de 1 a {MaxEndingLines} linhas de texto");
                else for (int i = 0; i < e.Count; i++) Text($"linha {i + 1} do final {k + 1}", e[i], false);
            }
            if (EndingSeconds is < 2 or > 30) p.Add("roteiro: o final fica de 2 a 30 segundos na tela");
        }
        return p;
    }

    /// <summary>Texto para a fonte da BIOS: sem acentos (ã → a, ç → c), só ASCII visível; o resto vira '?'.</summary>
    public static string ForBiosFont(string s)
    {
        var sb = new StringBuilder();
        foreach (char ch in s.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(ch is >= ' ' and <= '~' ? ch : '?');
        }
        return sb.ToString();
    }
}

/// <summary>Curva do aparecer e sumir de uma fase: linear, ou suave (começa e termina devagar, (1 − cos πt) / 2).</summary>
public enum SplashCurve
{
    Linear,
    Suave,
}

/// <summary>Uma fase da abertura: cor de fundo (0..255), imagem TIM de 16 bits (opcional), som ou faixa, tempos (quadros).</summary>
public sealed record SplashPhase
{
    public const int MaxPhases = 6;

    public int[] Color { get; init; } = [0, 0, 0];

    /// <summary>TIM de 16 bits no projeto (assets/splash), ou vazio (só a cor).</summary>
    public string Image { get; init; } = string.Empty;

    public string Sound { get; init; } = string.Empty;

    public int Track { get; init; }

    public int FadeIn { get; init; } = 30;

    public int Hold { get; init; } = 90;

    public int FadeOut { get; init; } = 30;

    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public SplashCurve Curve { get; init; } = SplashCurve.Suave;
}

/// <summary>H3 (11/11/2026): o índice de tensão de um jogo (o PTI, 0 a 100). Os pesos são escolha do jogo (não valor de
/// hardware): o padrão divide 100 entre a escuridão (25), a vida baixa (30), os inimigos alertas por perto (30) e o tempo
/// longe de uma sala sem inimigos (15, cheio em 5 minutos). Ligado, ele sobe a camada de tensão da música e o coração
/// no controle (o que já existia) e, se o jogo quiser, inclina a câmera de 4 a 7 graus e treme a mira acima de 70.</summary>
public sealed class TensaoDef
{
    public bool Ligado { get; set; }
    public int PesoEscuro { get; set; } = 25;
    public int PesoVida { get; set; } = 30;
    public int PesoInimigos { get; set; } = 30;
    public int PesoLonge { get; set; } = 15;
    public int LongeSegundos { get; set; } = 300;
    public bool InclinarCamera { get; set; }
    public bool TremerMira { get; set; }

    public TensaoDef Clone() => (TensaoDef)MemberwiseClone();

    public List<string> Validate()
    {
        var p = new List<string>();
        int[] pesos = [PesoEscuro, PesoVida, PesoInimigos, PesoLonge];
        if (pesos.Any(x => x is < 0 or > 100)) p.Add("tensão: cada peso de 0 a 100");
        else if (Ligado && pesos.Sum() == 0) p.Add("tensão: ligada com todos os pesos em 0");
        if (LongeSegundos is < 10 or > 3600) p.Add("tensão: o tempo longe da sala segura de 10 a 3600 s");
        return p;
    }
}

/// <summary>Gera <c>include/game_flow.h</c> e <c>src/game_flow_data.c</c> do roteiro (ver <see cref="GameFlowDef"/>).</summary>
public static class GameFlowCodegen
{
    public const string Header = """
/* Gerado pelo PS1 Engine Studio (GameFlowCodegen) a partir do game_flow.json. Não edite à mão. */
#ifndef GAME_FLOW_H
#define GAME_FLOW_H

#include <stdint.h>
#include "world_rooms.h"

/*
 * Roteiro do jogo: tela de início (título, "aperte START", rodapé), a área do final (sala e caixa em unidades; o
 * jogador com os pés dentro dela termina o jogo), as linhas da tela do final e quanto tempo ela fica (segundos).
 */
typedef struct GameFlow {
    const char *title;
    const char *press_start;
    const char *footer;
    uint32_t ending_room;        /* 0 = sem final */
    RoomAABB ending_box;
    uint32_t ending_line_count;
    const char *const *ending_lines;
    uint32_t ending_seconds;
    SVECTOR start_pos;           /* onde o jogador começa o Novo jogo, na sala inicial (unidades) */
    /* abertura do estúdio (antes do vídeo de abertura): imagem TIM de 16 bits do CD (ou NULL) e texto */
    const char *splash_image;
    uint32_t splash_line_count;  /* 0 e sem imagem = sem abertura do estúdio */
    const char *const *splash_lines;
    uint16_t splash_fade_in, splash_hold, splash_fade_out; /* quadros (60/s) */
    uint8_t splash_skippable;
    uint8_t splash_track;        /* faixa de música do CD, 0 = nenhuma */
    const char *splash_sound;    /* espaço de som, ou NULL */
    uint8_t splash_check[3];     /* autoteste: cor média 8x8 do centro da imagem (0..255) */
    /* abertura em fases (depois da do estúdio): cada uma com cor, imagem, som/faixa, tempos e curva */
    uint32_t splash_phase_count;
    const struct SplashPhase *splash_phases;
    /* tela de carregamento (troca de sala): o texto e os quadros mínimos na tela */
    const char *loading_text;
    uint32_t loading_min_frames;
    /* lanterna do jogador: alcance em unidades, cos (Q12) da borda do cone interno e externo, cor */
    uint8_t flash_enabled, flash_start_on, flash_r, flash_g, flash_b, flash_shadows, flash_funnel, flash_estilo;
    int32_t flash_range, flash_cos_in, flash_cos_out;
    uint32_t start_room;         /* sala do Novo jogo (id); 0 = a primeira do rooms.json */
    /* tela de Opções: os itens que aparecem (bits OPT_ITEM_*, options.h) e os valores com que o jogo começa */
    uint16_t opt_items;
    int8_t opt_brightness;       /* -4..4 */
    uint8_t opt_music, opt_sfx;  /* 0..10 */
    uint8_t opt_mono, opt_difficulty, opt_text_speed, opt_auto_aim; /* 0/1, 0..2, 0..3, 0/1 */
    /* textura perto da câmera: erro máximo da textura em pixels antes de dividir o triângulo (0 = desligada) */
    int16_t tex_error_px;
    uint8_t shake_level;         /* tremor da câmera (item 52d): 0 = desligado, 1 fraco, 2 normal, 3 forte */
    uint8_t fps_target;          /* o alvo de quadros por segundo (60 ou 30): o orçamento do robô de QA (22/10) */
    uint8_t demo_seconds;        /* modo demonstração (item 58, 4b): segundos parado na tela de início; 0 = desligado */
    uint8_t weapon_item;         /* 25/10: sem este item (1..16) não mira nem atira; 0 = armado desde o começo */
    uint8_t ammo_item;           /* 25/10: cada tiro gasta 1 deste item do inventário; 0 = munição sem fim */
    uint8_t granulacao;          /* G5: a granulação de filme, 0 (desligada) a 100 */
    uint8_t camera_cut;          /* G2: a troca entre as câmeras da sala: 0 = corte seco, 1 = escurecer rápido */
    /* 01/11: andar e correr do jogador (mm/s); o fôlego da corrida e o tempo de recuperar tudo (ms; fôlego 0 = sem
     * cansaço), o mesmo dos inimigos, e o pulo (0 = o botão de pular não faz nada) */
    int32_t walk_mms, run_mms;
    int32_t stamina_ms, stamina_recover_ms, enemy_stamina_ms, enemy_recover_ms;
    uint8_t jump_enabled, corpo_some_s, jump_pad[2]; /* Q5: os segundos até o corpo do inimigo sumir (0 = fica) */
    /* H3 (11/11/2026): o índice de tensão (0 a 100): ligado, os pesos da escuridão, da vida, dos inimigos alertas e da
     * distância da última sala segura (sem inimigos), a inclinação da câmera e o tremor da mira acima de 70 (opções do
     * jogo) e os segundos longe da sala segura que valem o peso inteiro */
    uint8_t pti_on, pti_escuro, pti_vida, pti_inimigos, pti_longe, pti_inclinar, pti_tremer, letterbox_mode;
    uint16_t pti_longe_s, pti_pad2;
} GameFlow;

/* FLASHTEST: pontos (lanterna na origem olhando para +Z) e a intensidade (Q12) que o Studio calculou */
typedef struct FlashCheck {
    int32_t x, y, z, expected;
} FlashCheck;
extern const FlashCheck g_FlashCheck[12];

/* Uma fase da abertura. curve: 0 = linear, 1 = suave. check: cor esperada no centro (autoteste). */
typedef struct SplashPhase {
    const char *image;           /* TIM de 16 bits do CD, ou NULL (só a cor) */
    const char *sound;           /* espaço de som, ou NULL */
    uint16_t fade_in, hold, fade_out;
    uint8_t r, g, b, curve, track, pad;
    uint8_t check[3], pad2;
} SplashPhase;

extern const GameFlow g_GameFlow;
/* 07/11/2026: a imagem da tela de título (caminho do CD, ou NULL) e se a abertura do estúdio é o logo gerado pelo Studio
 * (ele só aparece nos autotestes). */
extern const char *const g_TitleImage;
extern const uint8_t g_SplashDaEngine;

/* 25/10: os outros finais (o script escolhe com "final N": 1 = g_GameFlowEndings[0]; 0 = ending_lines) */
typedef struct GameFlowEnding {
    uint32_t line_count;
    const char *const *lines;
} GameFlowEnding;
extern const GameFlowEnding g_GameFlowEndings[];
extern const uint32_t g_GameFlowEndingCount;

/* P4 (30/10): o orçamento declarado no certificacao.json (0 = o do hardware): as linhas do quadro do robô de QA
 * ("linhas_quadro", no máximo as do alvo de FPS) e a folga mínima da pilha além da sonda do STACKTEST ("pilha_livre_kb",
 * no mínimo 16 KB) */
extern const uint16_t g_OrcamentoLinhas __attribute__((weak));
extern const uint16_t g_OrcamentoPilhaKb __attribute__((weak));

#endif

""";

    // em UTF-8 com acento (as fontes do fonts.json têm acento); o jogo tira os acentos para a fonte da BIOS (Text_Ascii)
    private static string C(string s) => CText.Literal(s ?? string.Empty);

    public static string Source(GameFlowDef f, (byte R, byte G, byte B)? splashCenter = null, IReadOnlyList<(byte, byte, byte)?>? phaseCenters = null)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("/* Gerado pelo PS1 Engine Studio (GameFlowCodegen) a partir do game_flow.json. Não edite à mão. */\n");
        sb.Append("#include \"game_flow.h\"\n\n");
        List<string> lines = f.EndingLines is { Count: > 0 } l ? l : [""];
        sb.Append(ci, $"static const char *const s_EndingLines[{lines.Count}] = {{\n");
        foreach (string line in lines) sb.Append(ci, $"    \"{C(line)}\",\n");
        sb.Append("};\n\n");
        static int U(float m) => (int)MathF.Round(m * WorldBuilder.UnitsPerMeter);
        float[] mn = f.EndingMin is { Length: 3 } a ? a : [0, 0, 0], mx = f.EndingMax is { Length: 3 } b ? b : [0, 0, 0];
        sb.Append(string.IsNullOrEmpty(f.TitleImage) ? "const char *const g_TitleImage = NULL;\n"
            : $"const char *const g_TitleImage = \"{SplashImage.CdPath(f.TitleImage).Replace("\\", "\\\\", StringComparison.Ordinal)}\";\n");
        sb.Append(ci, $"const uint8_t g_SplashDaEngine = {(f.SplashImage == SplashImage.GeneratedLogo ? 1 : 0)};\n\n");
        sb.Append("const GameFlow g_GameFlow = {\n");
        sb.Append(ci, $"    \"{C(f.Title)}\",\n    \"{C(f.PressStart)}\",\n    \"{C(f.Footer ?? string.Empty)}\",\n");
        sb.Append(ci, $"    {f.EndingRoom},\n");
        sb.Append(ci, $"    {{ {{{U(mn[0])}, {U(mn[1])}, {U(mn[2])}, 0}}, {{{U(mx[0])}, {U(mx[1])}, {U(mx[2])}, 0}} }},\n");
        float[] st = f.StartPosition is { Length: 3 } sp ? sp : [0, 0, 8];
        sb.Append(ci, $"    {(f.EndingRoom != 0 ? lines.Count : 0)},\n    s_EndingLines,\n    {f.EndingSeconds},\n");
        sb.Append(ci, $"    {{{U(st[0])}, {U(st[1])}, {U(st[2])}, 0}},\n");
        List<string> splash = f.SplashLines.Where(x => x != null).ToList();
        sb.Append(string.IsNullOrEmpty(f.SplashImage) ? "    NULL,\n" : $"    \"{SplashImage.CdPath(f.SplashImage == SplashImage.GeneratedLogo ? "logo.tim" : f.SplashImage).Replace("\\", "\\\\", StringComparison.Ordinal)}\",\n");
        sb.Append(ci, $"    {splash.Count},\n    s_SplashLines,\n    {f.SplashFadeIn}, {f.SplashHold}, {f.SplashFadeOut},\n    {(f.SplashSkippable ? 1 : 0)},\n    {f.SplashTrack},\n");
        sb.Append(string.IsNullOrEmpty(f.SplashSound) ? "    NULL,\n" : $"    \"{C(f.SplashSound)}\",\n");
        var (cr, cg, cb) = splashCenter ?? ((byte)0, (byte)0, (byte)0);
        sb.Append(ci, $"    {{ {cr}, {cg}, {cb} }},\n");
        sb.Append(ci, $"    {f.SplashPhases.Count},\n    {(f.SplashPhases.Count > 0 ? "s_SplashPhases" : "NULL")},\n");
        sb.Append(ci, $"    \"{C(string.IsNullOrWhiteSpace(f.LoadingText) ? "CARREGANDO" : f.LoadingText)}\",\n    {f.LoadingMinFrames},\n");
        var (range, cosIn, cosOut) = FlashParams(f);
        static int Mms(float v, float padrao) => (int)MathF.Round((float.IsFinite(v) ? Math.Clamp(v, 0.3f, 8f) : padrao) * 1000f);
        static int Ms(float v, float padrao) => (int)MathF.Round((float.IsFinite(v) ? Math.Clamp(v, 0f, 60f) : padrao) * 1000f);
        // H3: o índice de tensão, com os números presos no que o C aceita
        static (int Ligado, int PesoEscuro, int PesoVida, int PesoInimigos, int PesoLonge, int Inclinar, int Tremer, int LongeSegundos) T(GameFlowDef g)
        {
            TensaoDef t = g.Tensao ?? new();
            return (t.Ligado ? 1 : 0, Math.Clamp(t.PesoEscuro, 0, 100), Math.Clamp(t.PesoVida, 0, 100), Math.Clamp(t.PesoInimigos, 0, 100),
                Math.Clamp(t.PesoLonge, 0, 100), t.InclinarCamera ? 1 : 0, t.TremerMira ? 1 : 0, Math.Clamp(t.LongeSegundos, 10, 3600));
        }
        int[] lamp = f.FlashlightColor is { Length: 3 } fc ? fc : [255, 236, 190];
        sb.Append(ci, $"    {(f.FlashlightEnabled ? 1 : 0)}, {(f.FlashlightStartOn ? 1 : 0)}, {lamp[0]}, {lamp[1]}, {lamp[2]}, {(f.FlashlightShadows ? 1 : 0)}, {(f.FlashlightFunnel ? 1 : 0)}, {Math.Clamp(f.FlashlightStyle, 0, 1)},\n    {range}, {cosIn}, {cosOut},\n    {f.StartRoom},\n    {(f.OptionsScreen ?? new()).ItemBits}, {(f.OptionsScreen ?? new()).Brightness}, {(f.OptionsScreen ?? new()).Music}, {(f.OptionsScreen ?? new()).Sfx},\n    {((f.OptionsScreen ?? new()).Mono ? 1 : 0)}, {(f.OptionsScreen ?? new()).Difficulty}, {(f.OptionsScreen ?? new()).TextSpeed}, {((f.OptionsScreen ?? new()).AutoAim ? 1 : 0)},\n    {GameFlowDef.TextureErrorPx(f.TextureCorrection)}, {Math.Clamp(f.CameraShake, 0, 3)}, {(f.FramesPerSecond == 30 ? 30 : 60)}, {Math.Clamp(f.DemoSeconds, 0, 120)}, {Math.Clamp(f.WeaponItem, 0, 16)}, {Math.Clamp(f.AmmoItem, 0, 16)}, {Math.Clamp(f.Granulacao, 0, 100)}, {Math.Clamp(f.CameraCut, 0, 1)},\n    {Mms(f.PlayerWalkSpeed, 1.4f)}, {Mms(f.PlayerRunSpeed, 4f)},\n    {Ms(f.StaminaSeconds, 0)}, {Ms(f.StaminaRecoverSeconds, 6f)}, {Ms(f.EnemyStaminaSeconds, 0)}, {Ms(f.EnemyRecoverSeconds, 4f)},\n    {(f.JumpEnabled ? 1 : 0)}, {Math.Clamp(f.CorpoSomeSegundos, 0, 120)}, {{ 0, 0 }},\n    {T(f).Ligado}, {T(f).PesoEscuro}, {T(f).PesoVida}, {T(f).PesoInimigos}, {T(f).PesoLonge}, {T(f).Inclinar}, {T(f).Tremer}, {Math.Clamp(f.LetterboxMode, 0, 2)},\n    {T(f).LongeSegundos}, 0,\n}};\n");
        sb.Append("\n/* FLASHTEST: x, y, z (unidades) e a intensidade esperada (Q12) da World.Flashlight do Studio */\n");
        sb.Append("const FlashCheck g_FlashCheck[12] = {\n");
        foreach (var (x, y, z) in Flashlight.CheckPoints(range))
        {
            sb.Append(ci, $"    {{ {x}, {y}, {z}, {Flashlight.Intensity(0, 0, 0, 0, 4096, range, cosIn, cosOut, x, y, z, 0, Math.Clamp(f.FlashlightStyle, 0, 1))} }},\n");
        }
        sb.Append("};\n");
        string lines2 = string.Join(string.Empty, (splash.Count > 0 ? splash : [""]).Select(x => $"    \"{C(x)}\",\n"));
        var phases = new StringBuilder();
        if (f.SplashPhases.Count > 0)
        {
            phases.Append(ci, $"static const SplashPhase s_SplashPhases[{f.SplashPhases.Count}] = {{\n");
            for (int i = 0; i < f.SplashPhases.Count; i++)
            {
                SplashPhase ph = f.SplashPhases[i];
                int[] col = ph.Color is { Length: 3 } cc ? cc : [0, 0, 0];
                // a cor esperada no centro: a da imagem (se tem) ou a do fundo, já como o framebuffer de 15 bits a guarda
                var (kr, kg, kb) = phaseCenters != null && i < phaseCenters.Count && phaseCenters[i] is { } pc ? pc
                    : ((byte)(col[0] >> 3 << 3), (byte)(col[1] >> 3 << 3), (byte)(col[2] >> 3 << 3));
                string img = string.IsNullOrEmpty(ph.Image) ? "NULL" : $"\"{SplashImage.CdPath(ph.Image).Replace("\\", "\\\\", StringComparison.Ordinal)}\"";
                string snd = string.IsNullOrEmpty(ph.Sound) ? "NULL" : $"\"{C(ph.Sound)}\"";
                phases.Append(ci, $"    {{ {img}, {snd}, {ph.FadeIn}, {ph.Hold}, {ph.FadeOut}, {col[0]}, {col[1]}, {col[2]}, {(int)ph.Curve}, {ph.Track}, 0, {{ {kr}, {kg}, {kb} }}, 0 }},\n");
            }
            phases.Append("};\n\n");
        }
        // 25/10: os outros finais
        var outros = new StringBuilder();
        List<List<string>> extra = [.. (f.OtherEndings ?? []).Take(GameFlowDef.MaxOtherEndings).Select(e => e is { Count: > 0 } ? e : [""])];
        for (int k = 0; k < extra.Count; k++)
        {
            outros.Append(ci, $"static const char *const s_EndingAlt{k + 1}[{extra[k].Count}] = {{\n");
            foreach (string line in extra[k]) outros.Append(ci, $"    \"{C(line)}\",\n");
            outros.Append("};\n");
        }
        outros.Append(ci, $"const GameFlowEnding g_GameFlowEndings[{Math.Max(1, extra.Count)}] = {{\n");
        if (extra.Count == 0) outros.Append("    { 0, NULL },\n");
        for (int k = 0; k < extra.Count; k++) outros.Append(ci, $"    {{ {extra[k].Count}, s_EndingAlt{k + 1} }},\n");
        outros.Append(ci, $"}};\nconst uint32_t g_GameFlowEndingCount = {extra.Count};\n");
        sb.Append('\n').Append(outros);
        return sb.ToString().Replace("const GameFlow g_GameFlow = {", $"static const char *const s_SplashLines[{Math.Max(1, splash.Count)}] = {{\n{lines2}}};\n\n{phases}const GameFlow g_GameFlow = {{", StringComparison.Ordinal);
    }

    /// <summary>
    /// P4 (30/10): o orçamento declarado no <c>certificacao.json</c> do projeto para o console: <c>linhas_quadro</c> (o
    /// limite do robô de QA, mais apertado que o do hardware) e <c>pilha_livre_kb</c> (a folga mínima da pilha do
    /// STACKTEST); 0 = o padrão da engine.
    /// </summary>
    public static string OrcamentoSource(string projectDir)
    {
        Build.CertificationFile cert = Build.CertificationFile.LoadOrDefault(projectDir);
        long Valor(string k, long max) => cert.Subsistemas.TryGetValue(k, out long v) && v > 0 ? Math.Min(v, max) : 0;
        return string.Create(CultureInfo.InvariantCulture,
            $"\n/* P4: o orçamento declarado no certificacao.json (0 = o padrão da engine) */\nconst uint16_t g_OrcamentoLinhas = {Valor("linhas_quadro", 2 * Ps1Budget.LinesPerFrame)};\nconst uint16_t g_OrcamentoPilhaKb = {Valor("pilha_livre_kb", 1024)};\n");
    }

    /// <summary>Alcance (unidades) e os cos (Q12) do cone: externo na metade da abertura, interno em 60% dela.</summary>
    public static (int Range, int CosIn, int CosOut) FlashParams(GameFlowDef f)
    {
        ArgumentNullException.ThrowIfNull(f);
        int range = (int)MathF.Round(Math.Clamp(f.FlashlightRange, 1, 20) * WorldBuilder.UnitsPerMeter);
        int half = Math.Clamp(f.FlashlightAngle, 10, 120);
        return (range, Flashlight.CosQ12(half * (f.FlashlightStyle == 1 ? 0.5 : 0.6) / 2), Flashlight.CosQ12(half / 2.0));
    }

    /// <summary>Grava o .h e o .c no projeto (só se mudaram).</summary>
    public static void WriteToProject(string projectDir, GameFlowDef f)
    {
        void Write(string rel, string text)
        {
            string p = Path.Combine(projectDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            if (!File.Exists(p) || File.ReadAllText(p) != text) File.WriteAllText(p, text);
        }
        Write(Path.Combine("include", "game_flow.h"), Header.Replace("\r\n", "\n", StringComparison.Ordinal));
        (byte, byte, byte)? center = null;
        if (!string.IsNullOrEmpty(f.SplashImage))
        {
            string rel = SplashImage.Resolve(projectDir, f.SplashImage);
            if (File.Exists(Path.Combine(projectDir, rel))) center = SplashImage.CenterColor(File.ReadAllBytes(Path.Combine(projectDir, rel)));
        }
        Write(Path.Combine("src", "game_flow_data.c"), Source(f, center) + OrcamentoSource(projectDir));
        string versao = VersionText(projectDir, f);
        Write(Path.Combine("include", "versao.h"), VersionHeader(versao));
        Directory.CreateDirectory(Path.Combine(projectDir, "output"));
        Write(Path.Combine("output", "VERSAO.txt"), versao + "\n");
    }

    /// <summary>ENG1 (29/11): a versão da engine (a mesma do ENGINE_VERSAO do Makefile do PS2).</summary>
    public const string EngineVersao = "1.0";

    /// <summary>F1: "V1.0.3 E1.0 2026-10-27 5c2eaf7" (a versão do roteiro, a da engine, a data do build e o commit; sem
    /// git, sem o commit).</summary>
    public static string VersionText(string projectDir, GameFlowDef f, DateTime? when = null)
    {
        ArgumentNullException.ThrowIfNull(f);
        string v = string.IsNullOrWhiteSpace(f.Version) ? "0.1.0" : f.Version.Trim();
        string date = (when ?? DateTime.Now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string commit = GitCommit(projectDir);
        return commit.Length > 0 ? $"V{v} E{EngineVersao} {date} {commit}" : $"V{v} E{EngineVersao} {date}";
    }

    public static string VersionHeader(string versao) =>
        "/* Gerado pelo build (F1) a partir do game_flow.json, da data e do git. Não edite à mão. */\n" +
        $"#ifndef VERSAO_H\n#define VERSAO_H\n#define JOGO_VERSAO \"{C(versao)}\"\n#endif\n";

    private static string GitCommit(string dir)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("git", "rev-parse --short=7 HEAD")
            {
                WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            };
            using var p = System.Diagnostics.Process.Start(psi);
            if (p == null) return "";
            string o = p.StandardOutput.ReadToEnd().Trim();
            p.WaitForExit(5000);
            return p.ExitCode == 0 && o.Length is > 0 and <= 12 && o.All(char.IsAsciiHexDigit) ? o : "";
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return "";
        }
    }
}

/// <summary>
/// Tela de Opções do jogo (Game Director → Estrutura do jogo): os itens que o jogador vê e os valores com que o jogo
/// começa. O jogador muda na tela e o jogo grava no cartão junto com o save (options.c / memcard.c).
/// </summary>
public sealed class GameOptionsDef
{
    /// <summary>Os itens da tela, na ordem em que aparecem; o bit de cada um vai para o C (OPT_ITEM_*).</summary>
    public static readonly (string Id, string Name)[] Items =
    [
        ("brilho", "Brilho"), ("musica", "Volume da música"), ("efeitos", "Volume dos efeitos"), ("som", "Som (estéreo/mono)"),
        ("dificuldade", "Dificuldade"), ("texto", "Velocidade do texto"), ("mira", "Mira automática"), ("cartao", "Cartão de memória"),
        ("resolucao", "Resolução (só com larguras liberadas)"), ("botoes", "Trocar os botões"), ("idioma", "Idioma (só com o traducao_en.json)"),
        ("vibracao", "Vibração do DualShock (desligada por padrão)"),
    ];

    /// <summary>Ids dos itens que aparecem (os de <see cref="Items"/>).</summary>
    public List<string> Show { get; set; } = [.. Items.Select(i => i.Id)];

    /// <summary>Brilho inicial, de -4 (mais escuro) a 4 (mais claro); 0 = sem mudança (e sem custo).</summary>
    public int Brightness { get; set; }

    /// <summary>Volumes iniciais, de 0 a 10.</summary>
    public int Music { get; set; } = 10;

    public int Sfx { get; set; } = 10;

    public bool Mono { get; set; }

    /// <summary>0 = fácil (metade do dano), 1 = normal, 2 = difícil (o dobro do dano).</summary>
    public int Difficulty { get; set; } = 1;

    /// <summary>0 = lenta, 1 = normal, 2 = rápida, 3 = na hora.</summary>
    public int TextSpeed { get; set; } = 1;

    public bool AutoAim { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public int ItemBits => Items.Select((it, i) => Show.Contains(it.Id) ? 1 << i : 0).Sum();

    public GameOptionsDef Clone() => new()
    {
        Show = [.. Show], Brightness = Brightness, Music = Music, Sfx = Sfx, Mono = Mono, Difficulty = Difficulty, TextSpeed = TextSpeed, AutoAim = AutoAim,
    };

    public List<string> Validate()
    {
        var p = new List<string>();
        foreach (string id in Show.Where(id => Items.All(i => i.Id != id))) p.Add($"opções: o item '{id}' não existe");
        if (Brightness is < -4 or > 4) p.Add("opções: brilho de -4 a 4");
        if (Music is < 0 or > 10 || Sfx is < 0 or > 10) p.Add("opções: volumes de 0 a 10");
        if (Difficulty is < 0 or > 2) p.Add("opções: dificuldade 0 (fácil), 1 (normal) ou 2 (difícil)");
        if (TextSpeed is < 0 or > 3) p.Add("opções: velocidade do texto de 0 (lenta) a 3 (na hora)");
        return p;
    }
}
