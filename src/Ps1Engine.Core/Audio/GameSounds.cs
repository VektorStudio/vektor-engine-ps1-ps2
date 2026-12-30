using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ps1Engine.Core.Assets.Audio;

namespace Ps1Engine.Core.Audio;

/// <summary>
/// Um "espaço de som" do jogo: o momento em que o jogo toca um som (tiro, passo, porta...). O id (até 6 letras)
/// é o nome no C e no CD (<c>\ASSETS\AUDIO\M_&lt;ID&gt;.VAG</c>).
/// </summary>
/// <summary>Espaço de som do jogo. <paramref name="Synth"/>: som sintetizado de reserva (sem a biblioteca no computador).</summary>
public sealed record SoundSlot(string Id, string Name, string When, string DefaultSample, float MaxSeconds, int Rate, int Volume, string Synth = "")
{
    /// <summary>Variação de tom padrão a cada vez que toca (centésimos de semitom), para os passos não soarem repetidos.</summary>
    public int Variation { get; init; }

    /// <summary>Item 61c: o som repete sem parar (o laço do VAG no som inteiro) até o jogo parar a voz (a chuva).</summary>
    public bool Laco { get; init; }

    /// <summary>
    /// Item 61c: o som entra no banco só se couber na Sound RAM; se não couber, sai com um aviso (o projeto que já estava
    /// perto do limite continua compilando depois de ganhar o trovão e a chuva). O jogo procura pelo id e segue sem ele.
    /// </summary>
    public bool Opcional { get; init; }
}

/// <summary>Escolha de som para um espaço (o que vai no <c>sounds.json</c> do projeto).</summary>
public sealed class SoundChoice
{
    /// <summary>Caminho dentro da biblioteca (ex.: <c>percussion_strange/door.wav</c>); vazio = sem som.</summary>
    public string Sample { get; set; } = string.Empty;
    public int Volume { get; set; } = 80;
    public int Rate { get; set; } = 22050;
    public float MaxSeconds { get; set; } = 1f;

    /// <summary>Tom em semitons (−12 a +12): o PS1 toca mais rápido (agudo) ou mais devagar (grave).</summary>
    public int Pitch { get; set; }

    /// <summary>Variação de tom a cada vez que toca, para cima ou para baixo (0 a 300 centésimos de semitom).</summary>
    public int Variation { get; set; }

    /// <summary>
    /// Abafado atrás da parede (DT-181): o build grava também uma cópia do som com o passa-baixa
    /// (<see cref="GameSounds.Abafar"/>), que o PS1 toca quando há parede entre o som e quem ouve. Ocupa a Sound RAM dela.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Abafar { get; set; }
}

/// <summary>
/// <c>sounds.json</c> do projeto (versionado): só as escolhas (caminhos dentro da biblioteca), nunca o áudio.
/// </summary>
public sealed class SoundsFile
{
    public const string FileName = "sounds.json";
    public int Version { get; set; } = 1;
    public Dictionary<string, SoundChoice> Slots { get; set; } = [];

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string PathIn(string projectDir) => Path.Combine(projectDir, FileName);

    /// <summary>As escolhas padrão (os sons escolhidos para cada espaço).</summary>
    public static SoundsFile Defaults() => new()
    {
        Slots = GameSounds.Slots.ToDictionary(s => s.Id, s => new SoundChoice
        {
            Sample = s.DefaultSample, Volume = s.Volume, Rate = s.Rate, MaxSeconds = s.MaxSeconds, Variation = s.Variation,
        }, StringComparer.Ordinal),
    };

    /// <summary>Lê o sounds.json (espaços que faltam ficam com o padrão); sem arquivo, os padrões.</summary>
    public static SoundsFile LoadOrDefaults(string projectDir)
    {
        string p = PathIn(projectDir);
        SoundsFile f = Defaults();
        if (!File.Exists(p)) return f;
        string texto = File.ReadAllText(p);
        SoundsFile loaded = JsonSerializer.Deserialize<SoundsFile>(texto, Options) ?? throw new InvalidDataException("sounds.json vazio.");
        // G4 (11/11/2026): os sounds.json gravados antes da variação de tom não trazem "variation"; sem ela o espaço ficava
        // com 0 e os passos do jogo tocavam sempre no mesmo tom. O espaço sem o campo fica com a variação do padrão.
        var semVariacao = new HashSet<string>(StringComparer.Ordinal);
        using (var doc = JsonDocument.Parse(texto))
        {
            if (doc.RootElement.TryGetProperty("slots", out JsonElement slots) && slots.ValueKind == JsonValueKind.Object)
                foreach (JsonProperty sp in slots.EnumerateObject())
                    if (sp.Value.ValueKind == JsonValueKind.Object && !sp.Value.TryGetProperty("variation", out _)) semVariacao.Add(sp.Name);
        }
        foreach (var (id, c) in loaded.Slots)
        {
            if (GameSounds.Slots.All(s => s.Id != id)) continue; // espaço que não existe mais
            if (semVariacao.Contains(id)) c.Variation = GameSounds.Slots.First(s => s.Id == id).Variation;
            if (c.Volume is < 0 or > 100) throw new InvalidDataException($"sounds.json: volume de '{id}' fora de 0..100.");
            if (!GameSounds.Rates.Contains(c.Rate)) throw new InvalidDataException($"sounds.json: taxa de '{id}' deve ser 11025, 22050 ou 44100 Hz.");
            if (c.MaxSeconds is <= 0 or > 8) throw new InvalidDataException($"sounds.json: duração de '{id}' fora de 0..8 s.");
            if (c.Pitch is < -12 or > 12) throw new InvalidDataException($"sounds.json: tom de '{id}' fora de −12..+12 semitons.");
            if (c.Variation is < 0 or > 300) throw new InvalidDataException($"sounds.json: variação de '{id}' fora de 0..300 centésimos.");
            f.Slots[id] = c;
        }
        return f;
    }

    public void Save(string projectDir)
    {
        string p = PathIn(projectDir);
        File.WriteAllText(p + ".tmp", JsonSerializer.Serialize(this, Options));
        File.Move(p + ".tmp", p, overwrite: true);
    }
}

public sealed record SoundBuildResult(List<string> Problems, List<string> Log, int Sounds, int SpuBytes, bool DataWritten)
{
    public bool Ok => Problems.Count == 0;
}

/// <summary>
/// Sons do jogo (efeitos na SPU). Cada espaço tem um som padrão da biblioteca local (Music 2000); o usuário troca
/// no Studio. A conversão: lê o WAV, corta no tamanho máximo do espaço, suaviza o fim (sem estalo), baixa para a taxa
/// do espaço com filtro (passa-baixas), ajusta o pico para −1 dBFS e codifica em VAG (ADPCM da SPU).
/// <para>Os VAG convertidos (<c>assets/audio/m_*.vag</c>) e <c>src/sound_bank_data.c</c> são gerados e ficam fora do
/// git (sons de terceiros). Sem a biblioteca no computador, os VAG já convertidos continuam valendo; sem nenhum, o
/// jogo fica sem esses sons (o banco vazio vem de <c>src/sound_bank.c</c>).</para>
/// </summary>
public static class GameSounds
{
    public static readonly int[] Rates = [11025, 22050, 44100];

    /// <summary>
    /// Área da Sound RAM para o banco: do fim dos sons globais (0x1800) até 0x60000 (378 KB; os sustos do music.json
    /// moram aqui também). Depois vem a pequena área de sala (0x60000-0x66FFF) e, no topo, o reverb (até 96 KB).
    /// </summary>
    public const int SpuStart = 0x1800, SpuEnd = 0x60000;

    /// <summary>H1: o que fica livre entre o banco e o eco para a área de sala (o laço de ambiente da sala, scene_manager.c).</summary>
    public const int ReservaSala = 4096;

    /// <summary>
    /// H1: o teto do banco pelo eco das salas. O eco limpa e usa a área dele no topo da Sound RAM; com o eco pequeno das
    /// salas do projeto, o que o eco maior (96 KB) usaria fica para os sons. Nunca abaixo de <see cref="SpuEnd"/>; sem
    /// salas, <see cref="SpuEnd"/>. O jogo confere de novo no console (SOUNDROOFTEST) e recusa um eco que não caiba.
    /// </summary>
    public static int TetoDoBanco(IEnumerable<int> modosDeEco)
    {
        int area = -1;
        foreach (int m in modosDeEco)
            area = Math.Max(area, SpuReverbPresets.ReservedBytes(SpuReverbPresets.IsValidMode(m) ? m : 6));
        if (area < 0) return SpuEnd;
        int teto = (SpuReverbPresets.SpuRamBytes - area - ReservaSala) / SpuReverbPresets.WorkAreaAlign * SpuReverbPresets.WorkAreaAlign;
        return Math.Max(SpuEnd, teto);
    }

    /// <summary>
    /// H1: o teto pelo rooms.json, sem montar o mundo: a sala com o eco escolhido à mão conta o modo dela; a de eco
    /// automático (pelo volume) conta o maior automático (Space Echo). O build usa os modos já escolhidos (exato).
    /// </summary>
    public static int TetoDoProjeto(string projectDir)
    {
        try
        {
            var w = World.WorldFile.TryLoad(projectDir);
            if (w == null) return SpuEnd;
            return TetoDoBanco(w.Rooms.Select(r => r.ReverbIsManual ? (int)r.ReverbMode : 6));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
        {
            return SpuEnd;
        }
    }

    /// <summary>Os sustos (music.json): \ASSETS\AUDIO\S_&lt;ID&gt;.VAG.</summary>
    public static string ScareVagPath(string projectDir, string id) => Path.Combine(projectDir, "assets", "audio", "s_" + id.ToLowerInvariant() + ".vag");

    public static string ScareCdPath(string id) => $"\\ASSETS\\AUDIO\\S_{id.ToUpperInvariant()}.VAG;1";

    /// <summary>As falas da Produção IA no banco (item 52b): "FAL01", "FAL02"... na ordem das pastas de assets/ia e das falas.</summary>
    public const string FalaPrefix = "FAL";

    /// <summary>Até quantas falas entram no banco (o banco tem 80 lugares: 33 espaços + 32 sustos + estas).</summary>
    public const int MaxFalas = 15;

    public static string FalaVagPath(string projectDir, string id) => Path.Combine(projectDir, "assets", "audio", "f_" + id.ToLowerInvariant() + ".vag");

    public static string FalaCdPath(string id) => $"\\ASSETS\\AUDIO\\F_{id.ToUpperInvariant()}.VAG;1";

    /// <summary>O som de um filme da aba Filme 3D (item 54d) em assets/audio e no CD.</summary>
    public static string FilmeVagPath(string projectDir, string id) => Path.Combine(projectDir, "assets", "audio", "v_" + id.ToLowerInvariant() + ".vag");

    public static string FilmeCdPath(string id) => $"\\ASSETS\\AUDIO\\V_{id.ToUpperInvariant()}.VAG;1";

    /// <summary>
    /// As falas da Produção IA que já têm voz (o VAG na taxa do PS1), com o id no banco, o nome de quem fala (o nome do
    /// objeto: o personagem com esse nome mexe a boca) e o arquivo de onde sai a tabela do lip-sync (o .wav da fala; sem
    /// ele, o próprio .vag).
    /// </summary>
    public static List<(string Id, string Vag, string Fonte, string Falante, string Rotulo)> FalasIa(string projectDir)
    {
        var r = new List<(string, string, string, string, string)>();
        string ia = Path.Combine(projectDir, "assets", "ia");
        if (!Directory.Exists(ia)) return r;
        foreach (string dir in Directory.GetDirectories(ia).Order(StringComparer.Ordinal))
        {
            if (!File.Exists(Path.Combine(dir, Producao.IaObjeto.FileName))) continue;
            Producao.IaObjeto o;
            try
            {
                o = Producao.IaObjeto.Load(dir);
            }
            catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException)
            {
                continue; // a Produção IA já avisa do objeto.json quebrado
            }
            foreach (Producao.IaFala f in o.Falas)
            {
                if (f.Vag.Length == 0 || !File.Exists(Path.Combine(dir, f.Vag)) || r.Count >= MaxFalas) continue;
                string id = string.Create(CultureInfo.InvariantCulture, $"{FalaPrefix}{r.Count + 1:00}");
                string fonte = f.Wav.Length > 0 && File.Exists(Path.Combine(dir, f.Wav)) ? Path.Combine(dir, f.Wav) : Path.Combine(dir, f.Vag);
                r.Add((id, Path.Combine(dir, f.Vag), fonte, o.Nome, $"{o.Nome}/{f.Id}"));
            }
        }
        return r;
    }

    public const string GeneratorMarker = "AUTO-GERADO PELO PS1 ENGINE (GameSounds)";

    public static readonly SoundSlot[] Slots =
    [
        new("TIRO", "Tiro do jogador", "cada disparo (R2 + X)", SoundSynth.Prefix + "tiro", 0.5f, 22050, 90, "tiro") { Variation = 60 },
        new("PASSO", "Passo (andar)", "cada pé que toca o chão andando (quadros de contato da animação)", SoundSynth.Prefix + "passo", 0.2f, 22050, 55, "passo") { Variation = 60 },
        new("CORRER", "Passo (correr)", "cada pé que toca o chão correndo (quadros de contato da animação)", SoundSynth.Prefix + "corrida", 0.2f, 22050, 70, "corrida") { Variation = 60 },
        new("ITEM", "Pegar item", "o jogador pega um item (Interagir)", SoundSynth.Prefix + "item", 0.4f, 22050, 75, "item"),
        new("JDANO", "Jogador ferido", "golpe de inimigo no jogador", "percussion_human/aaahh.wav", 1f, 22050, 90, "dano"),
        new("JMORTE", "Jogador morre", "vida do jogador chega a zero", "sound effect_musical/nightmare.wav", 2.5f, 11025, 100, "dano"),
        new("IDANO", "Inimigo ferido", "tiro acerta um inimigo", "percussion_strange/shocked.wav", 0.6f, 22050, 80, "dano"),
        new("IMORTE", "Inimigo morre", "inimigo sem vida", "percussion_strange/insect death.wav", 1.2f, 22050, 90, "dano"),
        new("CAO", "Ataque do cão monstro", "bote do cão monstro", "sound effect_musical/horrid.wav", 1f, 22050, 90, "ataque"),
        new("CORVO", "Ataque do corvo", "mergulho do corvo", "sound effect_animal/squawk.wav", 0.8f, 22050, 85, "ataque"),
        new("ARANHA", "Ataque da aranha", "bote da aranha gigante", "sound effect_animal/reso cricket.wav", 0.8f, 22050, 80, "ataque"),
        new("ESTRAN", "Ataque da pessoa estranha", "golpe da pessoa estranha", "percussion_human/vocal rev 1.wav", 1f, 22050, 85, "ataque"),
        new("IATACA", "Ataque (outros inimigos)", "ataque de inimigo sem som próprio", "percussion_strange/hard hit.wav", 0.6f, 22050, 85, "dano"),
        new("PERIGO", "Zona de perigo", "zona de perigo queima o jogador", "percussion_strange/sub zapp.wav", 0.6f, 22050, 70, "dano"),
        new("PORTA", "Porta / troca de sala", "jogador entra num portal", "percussion_strange/door.wav", 1.2f, 22050, 80, "porta"),
        new("MENUMV", "Menu: mover", "cursor do menu do título", "percussion_human/finger click 1.wav", 0.2f, 22050, 70, "blip"),
        new("MENUOK", "Menu: confirmar", "escolha no menu do título", "percussion_metal/silver tap.wav", 0.5f, 22050, 80, "confirmar"),
        new("PMAD", "Passo em madeira", "andar num piso de madeira (terreno do objeto no Viewport)", SoundSynth.Prefix + "passo_madeira", 0.2f, 22050, 55, "passo_madeira") { Variation = 60 },
        new("CMAD", "Corrida em madeira", "correr num piso de madeira", SoundSynth.Prefix + "corrida_madeira", 0.2f, 22050, 70, "corrida_madeira") { Variation = 60 },
        new("PPED", "Passo em pedra/concreto", "andar num piso de pedra/concreto (terreno do objeto no Viewport)", SoundSynth.Prefix + "passo_pedra", 0.2f, 22050, 55, "passo_pedra") { Variation = 60 },
        new("CPED", "Corrida em pedra/concreto", "correr num piso de pedra/concreto", SoundSynth.Prefix + "corrida_pedra", 0.2f, 22050, 70, "corrida_pedra") { Variation = 60 },
        new("PTER", "Passo em terra/lama", "andar num piso de terra/lama (terreno do objeto no Viewport)", SoundSynth.Prefix + "passo_terra", 0.2f, 22050, 55, "passo_terra") { Variation = 60 },
        new("CTER", "Corrida em terra/lama", "correr num piso de terra/lama", SoundSynth.Prefix + "corrida_terra", 0.2f, 22050, 70, "corrida_terra") { Variation = 60 },
        new("PMOL", "Passo em chão molhado", "andar num piso de chão molhado (terreno do objeto no Viewport)", SoundSynth.Prefix + "passo_molhado", 0.2f, 22050, 55, "passo_molhado") { Variation = 60 },
        new("CMOL", "Corrida em chão molhado", "correr num piso de chão molhado", SoundSynth.Prefix + "corrida_molhado", 0.2f, 22050, 70, "corrida_molhado") { Variation = 60 },
        new("PGRA", "Passo em grama", "andar num piso de grama (terreno do objeto no Viewport)", SoundSynth.Prefix + "passo_grama", 0.2f, 22050, 55, "passo_grama") { Variation = 60 },
        new("CGRA", "Corrida em grama", "correr num piso de grama", SoundSynth.Prefix + "corrida_grama", 0.2f, 22050, 70, "corrida_grama") { Variation = 60 },
        new("PMET", "Passo em metal", "andar num piso de metal (terreno do objeto no Viewport)", SoundSynth.Prefix + "passo_metal", 0.2f, 22050, 55, "passo_metal") { Variation = 60 },
        new("CMET", "Corrida em metal", "correr num piso de metal", SoundSynth.Prefix + "corrida_metal", 0.2f, 22050, 70, "corrida_metal") { Variation = 60 },
        new("PCAR", "Passo em carpete", "andar num piso de carpete (terreno do objeto no Viewport)", SoundSynth.Prefix + "passo_carpete", 0.2f, 22050, 55, "passo_carpete") { Variation = 60 },
        new("CCAR", "Corrida em carpete", "correr num piso de carpete", SoundSynth.Prefix + "corrida_carpete", 0.2f, 22050, 70, "corrida_carpete") { Variation = 60 },
        new("PAGU", "Passo em água rasa", "andar num piso de água rasa (terreno do objeto no Viewport)", SoundSynth.Prefix + "passo_agua", 0.3f, 22050, 55, "passo_agua") { Variation = 60 },
        new("CAGU", "Corrida em água rasa", "correr num piso de água rasa", SoundSynth.Prefix + "corrida_agua", 0.28f, 22050, 70, "corrida_agua") { Variation = 60 },
        // o clima (item 61c): curtos de propósito, a Sound RAM do jogo de exemplo já passa de 340 KB dos 378
        new("TROVAO", "Trovão", "o raio do script (raio metros): depois do atraso do som pela distância", SoundSynth.Prefix + "trovao", 2f, 11025, 95, "trovao") { Opcional = true },
        new("CHUVA", "Chuva (laço)", "a sala com chuva no clima: toca sem parar enquanto chove (um laço de 2 s)", AmbientePrefix + "chuva", 2f, 11025, 55) { Laco = true, Opcional = true },
        // D1 (27/10): a camada de tensão da música: o laço sobe com o inimigo perto e some longe dele (music.c)
        new("TENSAO", "Tensão (laço da música)", "a camada de tensão: cresce quando um inimigo chega perto, por cima da música da sala (um laço de 2 s)", AmbientePrefix + "tensao", 2f, 11025, 80) { Laco = true, Opcional = true },
        // H1 (27/10): o esconderijo (G8): o batimento enquanto o jogador está no armário e a porta de entrar e sair
        // 10/11/2026 (a reforma do Hollow): o ofego de quem perde o fôlego correndo (o fôlego do game_flow.json); o jogo
        // escolhe a gravação pela voz do personagem (a do Hollow: a respiração feminina gravada, sons_reais.py)
        new("CANSA", "Cansaço (sem fôlego)", "o jogador corre até perder o fôlego: o ofego de quem para", SoundSynth.Prefix + "cansaco", 1.6f, 11025, 85, "cansaco") { Opcional = true },
        new("CORAC", "Coração (escondido)", "escondido no armário: mais rápido com o inimigo perto", SoundSynth.Prefix + "coracao", 0.75f, 11025, 70, "coracao") { Opcional = true },
        new("ARMAR", "Armário (entrar/sair)", "entrar e sair do esconderijo", SoundSynth.Prefix + "armario", 0.6f, 22050, 75, "armario") { Opcional = true },
        // 28/10: o clique da lanterna; se ficar de fora (Sound RAM cheia), o jogo toca o do menu (MENUMV), como antes
        new("LANTER", "Lanterna (ligar/desligar)", "o jogador liga ou desliga a lanterna", SoundSynth.Prefix + "lanterna", 0.3f, 22050, 80, "lanterna") { Opcional = true },
        // Bloco 1 (29/10): engatilhar ao levantar a arma (R1)
        new("ENGAT", "Engatilhar (mirar)", "o jogador levanta a arma para mirar", SoundSynth.Prefix + "engatilhar", 0.35f, 22050, 80, "engatilhar") { Opcional = true },
        // Bloco 3 (29/10): os 16 fonemas da voz dos NPCs num VAG só (768 bytes); o jogo toca um pedaço por letra (voz.c)
        new("FONEMA", "Voz por fonema (NPCs)", "a fala dos NPCs, letra a letra, no tom de quem fala", PhonemeVoice.Prefix + "padrao", 0.1f, 11025, 80) { Opcional = true },
    ];

    /// <summary>Item 61c: o laço do sintetizador de ambiente do Studio (<see cref="AmbienteSynth"/>) como amostra de um espaço.</summary>
    public const string AmbientePrefix = "ambiente:";

    /// <summary>Os sons de passo de um terreno (SurfaceKind; Automático = PASSO e CORRER).</summary>
    public static (string Walk, string Run) TerrainSlots(World.SurfaceKind kind) => kind switch
    {
        World.SurfaceKind.Madeira => ("PMAD", "CMAD"),
        World.SurfaceKind.Pedra => ("PPED", "CPED"),
        World.SurfaceKind.Terra => ("PTER", "CTER"),
        World.SurfaceKind.Molhado => ("PMOL", "CMOL"),
        World.SurfaceKind.Grama => ("PGRA", "CGRA"),
        World.SurfaceKind.Metal => ("PMET", "CMET"),
        World.SurfaceKind.Carpete => ("PCAR", "CCAR"),
        World.SurfaceKind.Agua => ("PAGU", "CAGU"),
        _ => ("PASSO", "CORRER"),
    };

    public static string VagPath(string projectDir, string id) => Path.Combine(projectDir, "assets", "audio", "m_" + id.ToLowerInvariant() + ".vag");

    public static string CdPath(string id) => $"\\ASSETS\\AUDIO\\M_{id.ToUpperInvariant()}.VAG;1";

    /// <summary>A cópia abafada de um som (DT-181): <c>assets/audio/a_&lt;id&gt;.vag</c>, no CD <c>A_&lt;ID&gt;.VAG</c>, no banco "&lt;ID&gt;~".</summary>
    public static string AbafadoVagPath(string projectDir, string id) => Path.Combine(projectDir, "assets", "audio", "a_" + id.ToLowerInvariant() + ".vag");

    public static string AbafadoCdPath(string id) => $"\\ASSETS\\AUDIO\\A_{id.ToUpperInvariant()}.VAG;1";

    /// <summary>O sufixo do id da cópia abafada no banco (sound_bank.c: SoundBank_Muffled).</summary>
    public const char AbafadoSufixo = '~';

    /// <summary>
    /// O corte do passa-baixa da cópia abafada: 1 kHz, o mesmo dos pontos de ambiente do PS2 (ambiente.c, AMB_FILTRO_K).
    /// Escolha da engine (o som atrás da parede perde os agudos), não valor de hardware: a SPU do PS1 não tem filtro
    /// por voz, então o filtro é feito aqui, no PC, uma vez.
    /// </summary>
    public const double AbafadoCorteHz = 1000;

    /// <summary>O passa-baixa de um polo (y += k·(x − y), k = 1 − e^(−2π·corte/taxa)), ida e volta (sem atraso de fase).</summary>
    public static short[] Abafar(short[] pcm, int rate, double corteHz = AbafadoCorteHz)
    {
        if (pcm.Length == 0 || rate <= 0) return [.. pcm];
        double k = 1 - Math.Exp(-2 * Math.PI * corteHz / rate);
        var y = new double[pcm.Length];
        double acc = pcm[0];
        for (int i = 0; i < pcm.Length; i++) y[i] = acc += k * (pcm[i] - acc);
        acc = y[^1];
        for (int i = pcm.Length - 1; i >= 0; i--) y[i] = acc += k * (y[i] - acc);
        var outp = new short[pcm.Length];
        for (int i = 0; i < pcm.Length; i++) outp[i] = (short)Math.Clamp((int)Math.Round(y[i]), short.MinValue, short.MaxValue);
        return outp;
    }

    /// <summary>A cópia abafada de um VAG já convertido (lê, filtra e grava de novo no formato da SPU).</summary>
    public static byte[] AbafarVag(byte[] vag, string id)
    {
        var (pcm, rate) = VagDecoder.Decode(vag);
        return VagAdpcmEncoder.Encode(Abafar(pcm, (int)rate), rate, "A_" + id.ToUpperInvariant());
    }

    /// <summary>Tamanho que o som ocupa na Sound RAM (dados ADPCM arredondados para os blocos de 64 bytes do DMA).</summary>
    public static int SpuSize(int adpcmBytes) => (adpcmBytes + 63) & ~63;

    /// <summary>
    /// 44100 → taxa do espaço por decimação inteira com filtro passa-baixas (seno janelado, corte em 0,45 da taxa
    /// nova): sem o filtro, as frequências altas viram chiado (dobramento).
    /// </summary>
    public static short[] Resample(short[] input, uint fromRate, int toRate)
    {
        if (fromRate == toRate) return (short[])input.Clone();
        if (toRate <= 0 || fromRate == 0) throw new ArgumentException($"Taxa inválida ({fromRate} → {toRate} Hz).", nameof(toRate));
        if (fromRate % toRate != 0) return ResampleFractional(input, fromRate, toRate);
        int k = (int)(fromRate / toRate);
        const int Half = 16;
        double cutoff = 0.45 / k; // em ciclos por amostra da taxa original
        var taps = new double[2 * Half + 1];
        double sum = 0;
        for (int i = -Half; i <= Half; i++)
        {
            double x = i == 0 ? 2 * cutoff : Math.Sin(2 * Math.PI * cutoff * i) / (Math.PI * i);
            double w = 0.54 + 0.46 * Math.Cos(Math.PI * i / Half); // Hamming
            taps[i + Half] = x * w;
            sum += taps[i + Half];
        }
        for (int i = 0; i < taps.Length; i++) taps[i] /= sum;
        var output = new short[input.Length / k];
        for (int o = 0; o < output.Length; o++)
        {
            int c = o * k;
            double acc = 0;
            for (int t = -Half; t <= Half; t++)
            {
                int idx = c + t;
                if (idx >= 0 && idx < input.Length) acc += input[idx] * taps[t + Half];
            }
            output[o] = (short)Math.Clamp(Math.Round(acc), short.MinValue, short.MaxValue);
        }
        return output;
    }

    /// <summary>
    /// Taxa qualquer (os samplers usam 27778, 30000, 31250 Hz...): seno janelado (Hamming) posto na posição exata de
    /// cada amostra nova, com corte em 0,45 da menor das duas taxas (sem dobramento ao baixar) e os pesos normalizados.
    /// </summary>
    private static short[] ResampleFractional(short[] input, uint fromRate, int toRate)
    {
        const int Half = 16;
        double step = fromRate / (double)toRate;                  // amostras de entrada por amostra de saída
        double cutoff = 0.45 * Math.Min(1.0, toRate / (double)fromRate); // ciclos por amostra de entrada
        var output = new short[(int)(input.Length / step)];
        for (int o = 0; o < output.Length; o++)
        {
            double x = o * step;
            int c = (int)Math.Floor(x);
            double acc = 0, wsum = 0;
            for (int i = c - Half + 1; i <= c + Half; i++)
            {
                double d = x - i;
                double s = Math.Abs(d) < 1e-12 ? 2 * cutoff : Math.Sin(2 * Math.PI * cutoff * d) / (Math.PI * d);
                double w = Math.Abs(d) >= Half ? 0 : 0.54 + 0.46 * Math.Cos(Math.PI * d / Half);
                double k = s * w;
                wsum += k;
                if (i >= 0 && i < input.Length) acc += input[i] * k;
            }
            output[o] = (short)Math.Clamp(Math.Round(wsum != 0 ? acc / wsum : 0), short.MinValue, short.MaxValue);
        }
        return output;
    }

    /// <summary>D2 (27/10): o alvo da régua comum dos sons da SPU, em dBFS de RMS com portão (o mesmo número das músicas, −16 LUFS).</summary>
    public const double ReguaAlvoDb = -16.0;

    /// <summary>O teto do pico depois da régua (−1 dBFS, o de antes).</summary>
    public const double ReguaPicoDb = -1.0;

    /// <summary>
    /// D2: o volume que se ouve de um som, em dBFS: o RMS das janelas de 50 ms que soam (o portão: acima de −50 dBFS),
    /// para o silêncio do começo e do fim não baixar a conta. Não é o LUFS (sem o filtro K), é a aproximação simples.
    /// Devolve −∞ para o som mudo.
    /// </summary>
    public static double VolumeOuvidoDb(short[] s, uint rate)
    {
        int jan = Math.Max(1, (int)(rate / 20));
        double soma = 0;
        int n = 0;
        for (int i = 0; i < s.Length; i += jan)
        {
            int fim = Math.Min(s.Length, i + jan);
            double p = 0;
            for (int j = i; j < fim; j++) p += (double)s[j] * s[j];
            p /= (fim - i);
            if (10 * Math.Log10(Math.Max(p, 1e-12) / (32768.0 * 32768.0)) < -50) continue;
            soma += p * (fim - i);
            n += fim - i;
        }
        return n == 0 ? double.NegativeInfinity : 10 * Math.Log10(soma / n / (32768.0 * 32768.0));
    }

    /// <summary>
    /// D2: a régua comum: o som vai para <see cref="ReguaAlvoDb"/> de volume ouvido, sem o pico passar de
    /// <see cref="ReguaPicoDb"/> (o que vier primeiro). Devolve o volume medido antes e o ganho aplicado (dB).
    /// </summary>
    public static (double AntesDb, double GanhoDb) AplicarRegua(short[] r, uint rate)
    {
        int peak = r.Length == 0 ? 0 : r.Max(s => Math.Abs((int)s));
        if (peak == 0) return (double.NegativeInfinity, 0);
        double antes = VolumeOuvidoDb(r, rate);
        double picoDb = 20 * Math.Log10(peak / 32768.0);
        double ganho = Math.Min(double.IsNegativeInfinity(antes) ? double.PositiveInfinity : ReguaAlvoDb - antes, ReguaPicoDb - picoDb);
        double k = Math.Pow(10, ganho / 20);
        for (int i = 0; i < r.Length; i++) r[i] = (short)Math.Clamp(Math.Round(r[i] * k), short.MinValue, short.MaxValue);
        return (antes, ganho);
    }

    /// <summary>Prepara o som de um espaço: corta, suaviza o fim, baixa a taxa e passa pela régua comum (D2).</summary>
    public static short[] Prepare(short[] samples, uint rate, SoundChoice c) => Prepare(samples, rate, c, out _);

    /// <summary>O mesmo, com o volume medido e o ganho da régua (para o relatório do build).</summary>
    public static short[] Prepare(short[] samples, uint rate, SoundChoice c, out (double AntesDb, double GanhoDb) regua)
    {
        int max = (int)Math.Min(samples.Length, c.MaxSeconds * rate);
        var cut = samples[..max];
        int fade = Math.Min(cut.Length, (int)(rate * 0.015)); // 15 ms
        for (int i = 0; i < fade; i++)
        {
            int j = cut.Length - fade + i;
            cut[j] = (short)(cut[j] * (fade - i) / fade);
        }
        short[] r = Resample(cut, rate, c.Rate);
        regua = AplicarRegua(r, (uint)c.Rate);
        return r;
    }

    /// <summary>A linha do relatório da régua (D2) de um som.</summary>
    public static string ReguaTexto(string nome, (double AntesDb, double GanhoDb) g) =>
        double.IsNegativeInfinity(g.AntesDb)
            ? $"Sons (régua): '{nome}' mudo."
            : string.Create(CultureInfo.InvariantCulture, $"Sons (régua): '{nome}' ouvido {g.AntesDb:0.0} dB -> {g.AntesDb + g.GanhoDb:0.0} dB ({(g.GanhoDb >= 0 ? "+" : "")}{g.GanhoDb:0.0} dB).");

    /// <summary>
    /// Gera os sons do jogo: converte os escolhidos (se a biblioteca estiver no computador) e escreve
    /// <c>src/sound_bank_data.c</c> com os VAG presentes. <paramref name="libraryRoot"/> null = procurar.
    /// </summary>
    public static SoundBuildResult Build(string projectDir, string? libraryRoot = null, IReadOnlyCollection<int>? modosDeEco = null)
    {
        int teto = modosDeEco is { Count: > 0 } ? TetoDoBanco(modosDeEco) : TetoDoProjeto(projectDir);
        var problems = new List<string>();
        var log = new List<string>();
        SoundsFile file;
        try
        {
            file = SoundsFile.LoadOrDefaults(projectDir);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
        {
            return new SoundBuildResult([$"sounds.json inválido: {ex.Message}"], log, 0, 0, false);
        }
        libraryRoot ??= Environment.GetEnvironmentVariable("PS1_SOUND_LIBRARY") is { Length: > 0 } env ? env : SoundLibrary.FindDefault(projectDir);
        bool haveLibrary = libraryRoot != null && Directory.Exists(libraryRoot);
        string? samplerRoot = SamplerLibrary.FindDefault(projectDir);
        if (samplerRoot != null) log.Add($"Sons: samplers em {samplerRoot}.");
        log.Add(haveLibrary ? $"Sons: biblioteca em {libraryRoot}." : "Sons: biblioteca de sons não encontrada neste computador; uso os sons já convertidos.");
        Directory.CreateDirectory(Path.Combine(projectDir, "assets", "audio"));
        foreach (SoundSlot slot in Slots)
        {
            SoundChoice c = file.Slots[slot.Id];
            string vag = VagPath(projectDir, slot.Id);
            if (c.Sample.Length == 0)
            {
                if (File.Exists(vag)) File.Delete(vag);
                log.Add($"Sons: '{slot.Name}' sem som.");
                continue;
            }
            // item 61c: o laço de ambiente do Studio (a chuva): repete o som inteiro, sem o fim suavizado (a emenda já é
            // feita pelo sintetizador)
            if (c.Sample.StartsWith(AmbientePrefix, StringComparison.Ordinal))
            {
                string aid = c.Sample[AmbientePrefix.Length..];
                if (Array.Find(AmbienteSynth.Lacos, l => l.Id == aid) == null)
                {
                    problems.Add($"Sons: '{slot.Name}': laço de ambiente desconhecido '{aid}'.");
                    continue;
                }
                short[] amb = Resample(AmbienteSynth.Generate(aid, c.MaxSeconds), AmbienteSynth.Rate, c.Rate); // o laço no tamanho do espaço
                log.Add(ReguaTexto(slot.Name, AplicarRegua(amb, (uint)c.Rate)));
                byte[] adata = slot.Laco
                    ? VagAdpcmEncoder.EncodeLooped(amb, 0, amb.Length, (uint)c.Rate, "M_" + slot.Id).Vag
                    : VagAdpcmEncoder.Encode(amb, (uint)c.Rate, "M_" + slot.Id);
                if (!File.Exists(vag) || !File.ReadAllBytes(vag).AsSpan().SequenceEqual(adata)) File.WriteAllBytes(vag, adata);
                continue;
            }
            // Bloco 3: o banco de fonemas (os pedaços com o laço de cada um; sem régua nem rampa: cada pedaço já emenda)
            if (c.Sample.StartsWith(PhonemeVoice.Prefix, StringComparison.Ordinal))
            {
                byte[] fdata = PhonemeVoice.BuildVag();
                log.Add($"Sons: '{slot.Name}': {PhonemeVoice.Count} fonemas de {PhonemeVoice.SamplesEach} amostras ({fdata.Length - 48} bytes).");
                if (!File.Exists(vag) || !File.ReadAllBytes(vag).AsSpan().SequenceEqual(fdata)) File.WriteAllBytes(vag, fdata);
                continue;
            }
            // de onde vem o som: sintetizado pelo Studio, da biblioteca, ou (sem a biblioteca e sem o VAG já convertido)
            // o sintetizado de reserva do espaço, para o jogo não ficar mudo em outro computador
            string? synth = SoundSynth.Find(c.Sample)?.Id;
            // efeito da IA (Producao/IaEfeitos: o Stable Audio Open): o WAV fica no próprio projeto, em sons_ia/
            if (Producao.IaEfeitos.Resolver(c.Sample, projectDir) is { } iaWav)
            {
                if (!File.Exists(iaWav))
                {
                    if (File.Exists(vag)) continue; // o VAG já convertido vale
                    problems.Add($"Sons: '{slot.Name}': '{c.Sample}' não existe em {Producao.IaEfeitos.PastaPs1}/.");
                    continue;
                }
                try
                {
                    var (ipcm, irate) = WavReader.Read(iaWav);
                    byte[] idata = VagAdpcmEncoder.Encode(Prepare(ipcm, irate, c, out var ig), (uint)c.Rate, "M_" + slot.Id);
                    log.Add(ReguaTexto(slot.Name, ig));
                    if (!File.Exists(vag) || !File.ReadAllBytes(vag).AsSpan().SequenceEqual(idata)) File.WriteAllBytes(vag, idata);
                }
                catch (InvalidDataException ex)
                {
                    problems.Add($"Sons: '{slot.Name}' ({c.Sample}): {ex.Message}");
                }
                continue;
            }
            // amostra de sampler (biblioteca/samplers, só no computador do usuário)
            if (c.Sample.StartsWith(SamplerLibrary.Prefix, StringComparison.Ordinal))
            {
                string? sw = SamplerLibrary.Resolve(c.Sample, samplerRoot);
                if (sw == null || !File.Exists(sw))
                {
                    if (File.Exists(vag)) continue; // sem a biblioteca de samplers: vale o VAG já convertido
                    if (slot.Synth.Length > 0)
                    {
                        synth = slot.Synth;
                        log.Add($"Sons: '{slot.Name}': sem a biblioteca de samplers, uso o som sintetizado '{synth}'.");
                    }
                    else
                    {
                        problems.Add($"Sons: '{slot.Name}': '{c.Sample}' não existe na biblioteca de samplers.");
                        continue;
                    }
                }
                else
                {
                    try
                    {
                        var (spcm, srate) = WavReader.Read(sw);
                        byte[] sdata = VagAdpcmEncoder.Encode(Prepare(spcm, srate, c, out var sg), (uint)c.Rate, "M_" + slot.Id);
                        log.Add(ReguaTexto(slot.Name, sg));
                        if (!File.Exists(vag) || !File.ReadAllBytes(vag).AsSpan().SequenceEqual(sdata)) File.WriteAllBytes(vag, sdata);
                    }
                    catch (InvalidDataException ex)
                    {
                        problems.Add($"Sons: '{slot.Name}' ({c.Sample}): {ex.Message}");
                    }
                    continue;
                }
            }
            if (synth == null && !haveLibrary)
            {
                if (File.Exists(vag) || slot.Synth.Length == 0) continue;
                synth = slot.Synth;
                log.Add($"Sons: '{slot.Name}': sem a biblioteca, uso o som sintetizado '{synth}'.");
            }
            string wav = synth == null ? Path.Combine(libraryRoot!, c.Sample.Replace('/', Path.DirectorySeparatorChar)) : string.Empty;
            if (synth == null && !File.Exists(wav))
            {
                problems.Add($"Sons: '{slot.Name}': '{c.Sample}' não existe na biblioteca.");
                continue;
            }
            if (SoundSynth.IsSynth(c.Sample) && synth == null)
            {
                problems.Add($"Sons: '{slot.Name}': som sintetizado desconhecido '{c.Sample}'.");
                continue;
            }
            try
            {
                var (pcm, rate) = synth != null ? (SoundSynth.Generate(synth), (uint)SoundSynth.Rate) : WavReader.Read(wav);
                short[] prepared = Prepare(pcm, rate, c, out var pg);
                log.Add(ReguaTexto(slot.Name, pg));
                byte[] data = VagAdpcmEncoder.Encode(prepared, (uint)c.Rate, "M_" + slot.Id);
                if (!File.Exists(vag) || !File.ReadAllBytes(vag).AsSpan().SequenceEqual(data)) File.WriteAllBytes(vag, data);
            }
            catch (InvalidDataException ex)
            {
                problems.Add($"Sons: '{slot.Name}' ({c.Sample}): {ex.Message}");
            }
        }
        // sustos do music.json: o arquivo do projeto (WAV direto; outros formatos pelo FFmpeg), cortado e na taxa do susto
        MusicFile music;
        try
        {
            music = MusicFile.Load(projectDir);
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            music = new MusicFile();
            problems.Add($"Sons: music.json inválido: {ex.Message}");
        }
        foreach (string old in Directory.GetFiles(Path.Combine(projectDir, "assets", "audio"), "s_*.vag"))
        {
            string id = Path.GetFileNameWithoutExtension(old)[2..].ToUpperInvariant();
            if (music.Scares.All(sc => sc.Id != id)) File.Delete(old); // susto apagado: não vai para o CD
        }
        foreach (ScareDef sc in music.Scares)
        {
            string src = Path.Combine(projectDir, sc.Source);
            string vag = ScareVagPath(projectDir, sc.Id);
            if (!File.Exists(src))
            {
                if (!File.Exists(vag)) problems.Add($"Sons: susto '{sc.Id}': '{sc.Source}' não existe no projeto.");
                continue;
            }
            string wav = src;
            string? tmp = null;
            try
            {
                if (!src.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                {
                    string? ff = Video.Editing.Ffmpeg.Find(projectDir);
                    if (ff == null)
                    {
                        if (!File.Exists(vag)) problems.Add($"Sons: susto '{sc.Id}': precisa do FFmpeg para ler '{Path.GetExtension(src)}'.");
                        continue;
                    }
                    tmp = Path.Combine(Path.GetTempPath(), $"ps1susto_{Guid.NewGuid():N}.wav");
                    string? why = Video.Editing.Ffmpeg.Run(ff, ["-v", "error", "-y", "-t", (sc.Clip + 0.5).ToString("0.###", CultureInfo.InvariantCulture), "-i", src, "-ac", "1", "-ar", "44100", "-c:a", "pcm_s16le", tmp]);
                    if (why != null)
                    {
                        problems.Add($"Sons: susto '{sc.Id}': {why}");
                        continue;
                    }
                    wav = tmp;
                }
                var (pcm, rate) = WavReader.Read(wav);
                short[] prepared = Prepare(pcm, rate, new SoundChoice { Rate = sc.Rate, MaxSeconds = (float)sc.Clip, Volume = sc.Volume }, out var scg);
                log.Add(ReguaTexto("susto " + sc.Id, scg));
                byte[] data = VagAdpcmEncoder.Encode(prepared, (uint)sc.Rate, "S_" + sc.Id);
                if (!File.Exists(vag) || !File.ReadAllBytes(vag).AsSpan().SequenceEqual(data)) File.WriteAllBytes(vag, data);
            }
            catch (InvalidDataException ex)
            {
                problems.Add($"Sons: susto '{sc.Id}' ({sc.Source}): {ex.Message}");
            }
            finally
            {
                if (tmp != null && File.Exists(tmp)) File.Delete(tmp);
            }
        }

        // as falas da Produção IA (item 52b): o VAG copiado para assets/audio (vai para o CD) e a tabela do lip-sync
        var falas = FalasIa(projectDir);
        foreach (string old in Directory.GetFiles(Path.Combine(projectDir, "assets", "audio"), "f_*.vag"))
        {
            string id = Path.GetFileNameWithoutExtension(old)[2..].ToUpperInvariant();
            if (falas.All(f => f.Id != id)) File.Delete(old); // fala apagada: não vai para o CD
        }
        var lips = new List<(string Id, string Falante, byte[] Tabela)>();
        foreach (var (id, vagIa, fonte, falante, rotulo) in falas)
        {
            try
            {
                byte[] data = File.ReadAllBytes(vagIa);
                string vag = FalaVagPath(projectDir, id);
                if (!File.Exists(vag) || !File.ReadAllBytes(vag).AsSpan().SequenceEqual(data)) File.WriteAllBytes(vag, data);
                byte[] tab = LipSync.TabelaDoArquivo(fonte);
                lips.Add((id, falante, tab));
                log.Add(string.Create(CultureInfo.InvariantCulture, $"Sons: fala {id} = {rotulo} ({tab.Length} passos de lip-sync a {LipSync.Hz} por segundo)."));
            }
            catch (InvalidDataException ex)
            {
                problems.Add($"Sons: fala '{rotulo}': {ex.Message}");
            }
        }

        // banco: os VAG presentes, na ordem dos espaços, e depois os sustos e as falas
        var entries = new List<(string Id, string CdPath, uint Rate, int Bytes, int Volume, int Variation)>();
        (int Bytes, uint Rate)? ReadVag(string vag)
        {
            byte[] b = File.ReadAllBytes(vag);
            if (b.Length < 64 || b[0] != (byte)'V' || b[1] != (byte)'A' || b[2] != (byte)'G' || b[3] != (byte)'p')
            {
                problems.Add($"Sons: {Path.GetFileName(vag)} não é um VAG.");
                return null;
            }
            return ((b[12] << 24) | (b[13] << 16) | (b[14] << 8) | b[15], (uint)((b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19]));
        }
        int spu = 0;
        foreach (SoundSlot slot in Slots)
        {
            string vag = VagPath(projectDir, slot.Id);
            if (!File.Exists(vag) || file.Slots[slot.Id].Sample.Length == 0) continue;
            if (ReadVag(vag) is not var (bytes, rate)) continue;
            // o tom vai na taxa de reprodução: +1 semitom = taxa x 2^(1/12) (o PS1 toca mais rápido)
            SoundChoice ch = file.Slots[slot.Id];
            uint playRate = (uint)Math.Round(rate * Math.Pow(2, ch.Pitch / 12.0));
            entries.Add((slot.Id, CdPath(slot.Id), playRate, bytes, ch.Volume, ch.Variation));
            spu += SpuSize(bytes);
        }
        foreach (ScareDef sc in music.Scares)
        {
            string vag = ScareVagPath(projectDir, sc.Id);
            if (!File.Exists(vag) || ReadVag(vag) is not var (bytes, rate)) continue;
            entries.Add((sc.Id, ScareCdPath(sc.Id), rate, bytes, sc.Volume, 0));
            spu += SpuSize(bytes);
        }
        // os sons dos filmes da aba Filme 3D (item 54d): F3D01... a 11025 Hz, o VAG em assets/audio (vai para o CD)
        var filmes = Filme3d.Filme3dPs1.Sons(projectDir, problems);
        foreach (string old in Directory.GetFiles(Path.Combine(projectDir, "assets", "audio"), "v_f3d*.vag"))
            if (filmes.All(f => "v_" + f.Id.ToLowerInvariant() + ".vag" != Path.GetFileName(old))) File.Delete(old);
        foreach (var (id, pcm) in filmes)
        {
            byte[] data = VagAdpcmEncoder.Encode(pcm, (uint)Filme3d.Filme3dExportar.TaxaSomPs1, id);
            string vag = FilmeVagPath(projectDir, id);
            if (!File.Exists(vag) || !File.ReadAllBytes(vag).AsSpan().SequenceEqual(data)) File.WriteAllBytes(vag, data);
            int bytes = (data[12] << 24) | (data[13] << 16) | (data[14] << 8) | data[15]; // o tamanho dos dados no cabeçalho do VAG
            entries.Add((id, FilmeCdPath(id), (uint)Filme3d.Filme3dExportar.TaxaSomPs1, bytes, 100, 0));
            spu += SpuSize(bytes);
            log.Add(string.Create(CultureInfo.InvariantCulture, $"Sons: filme {id} ({pcm.Length / (double)Filme3d.Filme3dExportar.TaxaSomPs1:0.##} s a {Filme3d.Filme3dExportar.TaxaSomPs1} Hz)."));
        }
        // as cópias abafadas (DT-181): dos espaços e sustos marcados com "abafar", feitas do VAG já convertido
        var abafar = Slots.Where(s => file.Slots[s.Id].Abafar).Select(s => s.Id).Concat(music.Scares.Where(sc => sc.Abafar).Select(sc => sc.Id))
            .ToHashSet(StringComparer.Ordinal);
        foreach (string old in Directory.GetFiles(Path.Combine(projectDir, "assets", "audio"), "a_*.vag"))
        {
            string id = Path.GetFileNameWithoutExtension(old)[2..].ToUpperInvariant();
            if (!abafar.Contains(id) || entries.All(e => e.Id != id)) File.Delete(old); // não vai mais abafado: sai do CD
        }
        foreach (var e in entries.Where(e => abafar.Contains(e.Id)).ToList())
        {
            string src = e.CdPath.StartsWith("\\ASSETS\\AUDIO\\S_", StringComparison.Ordinal) ? ScareVagPath(projectDir, e.Id) : VagPath(projectDir, e.Id);
            string vag = AbafadoVagPath(projectDir, e.Id);
            try
            {
                byte[] data = AbafarVag(File.ReadAllBytes(src), e.Id);
                if (!File.Exists(vag) || !File.ReadAllBytes(vag).AsSpan().SequenceEqual(data)) File.WriteAllBytes(vag, data);
                if (ReadVag(vag) is not var (bytes, _)) continue;
                entries.Add((e.Id + AbafadoSufixo, AbafadoCdPath(e.Id), e.Rate, bytes, e.Volume, e.Variation));
                spu += SpuSize(bytes);
                log.Add(string.Create(CultureInfo.InvariantCulture, $"Sons: '{e.Id}' com a cópia abafada atrás da parede ({SpuSize(bytes) / 1024.0:0.0} KB)."));
            }
            catch (InvalidDataException ex)
            {
                problems.Add($"Sons: a cópia abafada de '{e.Id}': {ex.Message}");
            }
        }
        foreach (var (id, _, _) in lips)
        {
            string vag = FalaVagPath(projectDir, id);
            if (ReadVag(vag) is not var (bytes, rate)) continue;
            entries.Add((id, FalaCdPath(id), rate, bytes, 100, 0));
            spu += SpuSize(bytes);
        }
        // os opcionais (item 61c: o trovão e a chuva) saem se o banco não cabe; o resto continua valendo
        if (spu > teto - SpuStart)
        {
            foreach (SoundSlot o in Slots.Where(s => s.Opcional))
            {
                for (int i = entries.Count - 1; i >= 0 && spu > teto - SpuStart; i--)
                {
                    if (entries[i].Id != o.Id && entries[i].Id != o.Id + AbafadoSufixo) continue;
                    spu -= SpuSize(entries[i].Bytes);
                    log.Add(string.Create(CultureInfo.InvariantCulture,
                        $"⚠ Sons: '{o.Name}' ficou de fora: a Sound RAM está cheia (o jogo segue sem ele; diminua outros sons para ele entrar)."));
                    entries.RemoveAt(i);
                }
            }
        }
        if (spu > teto - SpuStart)
        {
            problems.Add(string.Create(CultureInfo.InvariantCulture,
                $"Sons: {spu / 1024} KB não cabem nos {(teto - SpuStart) / 1024} KB da Sound RAM reservados (diminua duração ou taxa)."));
        }
        log.Add(string.Create(CultureInfo.InvariantCulture,
            $"Sons: {entries.Count} de {Slots.Length + music.Scares.Count} prontos para o jogo ({music.Scares.Count} sustos), {spu / 1024.0:0.0} KB de {(teto - SpuStart) / 1024} KB da Sound RAM."));
        // H1: o plano da Sound RAM: o teto pelo eco e os maiores sons (onde diminuir primeiro)
        log.Add(string.Create(CultureInfo.InvariantCulture,
            $"Sons (plano H1): o banco vai de 0x{SpuStart:X5} a 0x{teto:X5} ({(teto - SpuStart) / 1024} KB; {(teto - SpuEnd) / 1024} KB a mais que o fixo de 0x{SpuEnd:X5}, pelo eco das salas); livres {(teto - SpuStart - spu) / 1024.0:0.0} KB."));
        var maiores = entries.OrderByDescending(e => e.Bytes).Take(8)
            .Select(e => string.Create(CultureInfo.InvariantCulture, $"{e.Id} {SpuSize(e.Bytes) / 1024.0:0.0} KB a {e.Rate} Hz"));
        if (entries.Count > 0) log.Add("Sons (plano H1): os maiores: " + string.Join(", ", maiores) + ".");
        bool written = false;
        if (problems.Count == 0)
        {
            string path = Path.Combine(projectDir, "src", "sound_bank_data.c");
            string code = Generate(entries, lips, teto);
            if (!File.Exists(path) || File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal) != code)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, code);
                written = true;
            }
        }
        return new SoundBuildResult(problems, log, entries.Count, spu, written);
    }

    /// <summary>Grupos de vozes da SPU (spu_audio.h): as 24 vozes repartidas para um tipo de som não calar outro.</summary>
    public const int GroupInterface = 0, GroupPlayer = 1, GroupEnemies = 2, GroupAmbience = 3, GroupScene = 4;

    /// <summary>Vozes de cada grupo (primeira, quantidade): interface 0-1, jogador 2-7, inimigos 8-15, ambiente 16-21, cena 22-23.</summary>
    public static readonly (int First, int Count)[] Groups = [(0, 2), (2, 6), (8, 8), (16, 6), (22, 2)];

    /// <summary>
    /// O grupo de um som pelo id: menu = interface; ataques, dano e morte de inimigo = inimigos; os sustos do music.json
    /// (ids que não são espaços) = ambiente; o resto (tiro, passos, dano do jogador, item, porta, perigo) = jogador.
    /// </summary>
    public static int GroupOf(string id) => id switch
    {
        "MENUMV" or "MENUOK" => GroupInterface,
        "IDANO" or "IMORTE" or "CAO" or "CORVO" or "ARANHA" or "ESTRAN" or "IATACA" => GroupEnemies,
        "TROVAO" or "CHUVA" => GroupAmbience, // o clima (item 61c): o trovão e o laço da chuva
        _ when Slots.All(s => s.Id != id) => GroupAmbience,
        _ => GroupPlayer,
    };

    private static string Generate(List<(string Id, string CdPath, uint Rate, int Bytes, int Volume, int Variation)> entries,
        List<(string Id, string Falante, byte[] Tabela)> lips, int teto = SpuEnd)
    {
        var falaIds = lips.Select(l => l.Id).ToHashSet(StringComparer.Ordinal);
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("/*\n * ").Append(GeneratorMarker).Append(".\n");
        sb.Append(" * Não edite e não versione: vem do sounds.json e dos VAG convertidos da biblioteca de sons local.\n */\n");
        sb.Append("#define _PSXGTE_NO_INLINE_NORMALCLIP 1 /* o lipsync.h traz o characters.h (ver character.c) */\n");
        sb.Append("#include \"sound_bank.h\"\n\n");
        if (entries.Count == 0)
        {
            sb.Append("/* nenhum som convertido: o banco vazio de sound_bank.c vale */\n");
            return sb.ToString();
        }
        sb.Append(ci, $"const SoundBankEntry g_SoundBank[{entries.Count}] = {{\n");
        foreach (var (id, cdPath, rate, bytes, volume, variation) in entries)
        {
            sb.Append(ci, $"    {{ \"{id}\", \"{cdPath.Replace("\\", "\\\\", StringComparison.Ordinal)}\", {rate}, {volume}, {bytes}, {variation}, {(falaIds.Contains(id) ? GroupScene : GroupOf(id.TrimEnd(AbafadoSufixo)))} }},\n");
        }
        sb.Append("};\n");
        sb.Append(ci, $"const uint32_t g_SoundBankCount = {entries.Count};\n");
        sb.Append(ci, $"const uint32_t g_SoundBankSpuEnd = 0x{teto:X5}; /* H1: o teto pelo eco das salas */\n");
        // o lip-sync das falas (item 52b, lipsync.h): a tabela de cada fala a 15 passos por segundo
        var noBanco = lips.Where(l => entries.Any(e => e.Id == l.Id)).ToList();
        if (noBanco.Count > 0)
        {
            sb.Append("\n#include \"lipsync.h\"\n\n");
            for (int i = 0; i < noBanco.Count; i++)
            {
                byte[] t = noBanco[i].Tabela;
                sb.Append(ci, $"static const uint8_t s_lip{i}[{Math.Max(1, t.Length)}] = {{\n    {(t.Length > 0 ? LipSync.ComoC(t) : "0x00,")}\n}};\n");
            }
            sb.Append(ci, $"const LipSyncEntry g_LipSync[{noBanco.Count}] = {{\n");
            for (int i = 0; i < noBanco.Count; i++)
            {
                string falante = noBanco[i].Falante.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
                sb.Append(ci, $"    {{ \"{noBanco[i].Id}\", \"{falante}\", {noBanco[i].Tabela.Length}, s_lip{i} }},\n");
            }
            sb.Append("};\n");
            sb.Append(ci, $"const uint32_t g_LipSyncCount = {noBanco.Count};\n");
        }
        return sb.ToString();
    }
}
