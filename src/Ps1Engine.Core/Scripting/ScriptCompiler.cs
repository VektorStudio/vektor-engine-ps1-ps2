using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.Scripting;

/// <summary>Eventos que disparam scripts (o número é o mesmo do script_vm.h).</summary>
public enum ScriptEvent
{
    Inicio = 1,
    EntrarSala = 2,
    PegarItem = 3,
    InimigoMorto = 4,
    Interagir = 5,
    Sinal = 6,
    /// <summary>P34 (14/11/2026): as áreas de evento (o argumento é o número da área): ao entrar, a cada N quadros dentro e ao sair.</summary>
    AreaEntrar = 7,
    AreaFicar = 8,
    AreaSair = 9,
}

/// <summary>
/// P34: uma área de evento ("area N sala R x0 z0 x1 z1 [cada Q] [uma_vez]", em metros no texto, em unidades aqui): a caixa
/// no chão da sala R; o jogo manda o entrar_area N, o ficar_area N a cada Q quadros dentro e o sair_area N.
/// </summary>
public sealed record ScriptAreaDef(int Id, int Room, int X0, int Z0, int X1, int Z1, int Cada, bool UmaVez, int Line);

/// <summary>Instruções do bytecode (o número é o mesmo do script_vm.c).</summary>
public enum ScriptOp : byte
{
    Fim = 0,
    Esperar = 1,
    Mensagem = 2,
    Som = 3,
    Musica = 4,
    Escurecer = 5,
    LigarFlag = 6,
    DesligarFlag = 7,
    PularSeNaoFlag = 8,
    PularSeNaoItem = 9,
    Pular = 10,
    DarItem = 11,
    TirarItem = 12,
    Emitir = 13,
    Cena = 14,
    Teleportar = 15,

    /// <summary>Tremor da câmera: u16 com o trauma em Q12 (4096 = 1,0); o main soma no tremor (Shake_Add).</summary>
    Tremer = 16,

    /// <summary>
    /// Esconder ou mostrar uma entidade (22/10): u8 (0 esconde, 1 mostra), u16 a sala (0 = a sala onde o jogador está),
    /// u32 o número do nome (<see cref="ScriptCompiler.NomeHash"/>). A colisão dela some junto (room_state.c).
    /// </summary>
    Objeto = 17,

    /// <summary>Girar uma entidade em volta do eixo de pé: u16 a sala, u32 o nome, i16 os graus, u16 os quadros.</summary>
    Girar = 18,

    /// <summary>Apagar ou acender a luz pontual n (1..4): u16 a sala (0 = a atual), u8 n, u8 (0 apaga, 1 acende).</summary>
    Luz = 19,

    /// <summary>A expressão do rosto do jogador (DT-312): u16 a frase com o nome da expressão (o rosto com textura, DT-233).</summary>
    Expressao = 20,

    /// <summary>A frente de um sprite da sala (DT-340, 23/10): u8 o número do sprite (1.., a ordem no rooms.json), i16 os graus.</summary>
    VirarSprite = 21,
    Relampago = 22,
    Rastro = 23,
    Distorcer = 24,

    /// <summary>Item 61a: o clima agora (u8 tipo: 0 nenhum, 1 chuva, 2 neve, 3 folhas; u8 intensidade 0..100; 255 = a da sala).</summary>
    Clima = 25,

    /// <summary>Item 61b: o raio (u16 metros 0..3000: o atraso do trovão; u8 força 1..255).</summary>
    Raio = 26,

    /// <summary>25/10: dar_item N Q: u8 o item, u8 a quantidade somada no inventário (a munição; o bit do item liga).</summary>
    SomarItem = 27,

    /// <summary>25/10: curar N: soma N (1..255) à vida do jogador, até a cheia (o kit de primeiros socorros).</summary>
    Curar = 28,

    /// <summary>25/10: matar_inimigos: todos os inimigos vivos da sala morrem (a explosão, o fim do chefe).</summary>
    MatarInimigos = 29,

    /// <summary>25/10: ferir N: tira N (1..255) da vida do jogador, sem a espera de 1 s do golpe (o tempo que acabou).</summary>
    Ferir = 30,

    /// <summary>25/10: final N: o texto do final (0 = o do roteiro; 1..3 = os outros finais do game_flow.json).</summary>
    Final = 31,

    /// <summary>25/10: terminar: o jogo vai para a tela do final agora (sem a área do final).</summary>
    Terminar = 32,

    /// <summary>
    /// 29/10: pele "Personagem" "variação": u16 a frase do personagem, u16 a frase da variação da pele
    /// (<see cref="Scene.CharacterProfile.CorpoVariantes"/>; "" = a pele original de volta).
    /// </summary>
    Pele = 33,

    /// <summary>29/10: queimar_inimigos [segundos]: os inimigos vivos da sala pegam fogo e morrem no fim (u8 1..60; 4 se faltar).</summary>
    Queimar = 34,

    /// <summary>EF59 (03/12/2026): a mensagem com escolhas: u8 a 1ª flag, u8 n (2..3), n × u16 as opções; a escolha k liga a flag + k - 1.</summary>
    Escolha = 35,

    /// <summary>EF59 (04/12/2026): o retrato das mensagens seguintes: u8 o atlas de sprites (1..8; 0 tira), u8 o quadro.</summary>
    Retrato = 36,

    /// <summary>EF58 (04/12/2026): o autosave: o jogo grava no Slot 0 do cartão (no "quando entrar_sala" ou num ponto de salvar).</summary>
    Salvar = 37,

    /// <summary>Fala do personagem com timbre de fonema: u8 timbre (VOZ_* ou 255 = sem voz), u8 n (1..3), n × u16 linhas.</summary>
    Falar = 38,

    /// <summary>Puzzle interativo (0..6): u8 tipo, u8 flag_ok, u8 item_ok, u16 titulo, u16 dados, u16 dica.</summary>
    Enigma = 39,

    /// <summary>Define a textura TIM no CD (\ASSETS\TEXTURES\...) para o próximo OP_ENIGMA: u16 string_idx.</summary>
    EnigmaTex = 40,

    /// <summary>Soma ou subtrai ouro do jogador (RPG/Loja): s16 delta.</summary>
    DarOuro = 41,

    /// <summary>Soma XP ao jogador (RPG): u16 xp.</summary>
    DarXp = 42,

    /// <summary>Abre a loja de NPC id_loja (0..3): u8 loja.</summary>
    AbrirLoja = 43,

    /// <summary>Inicia batalha por turnos: u8 template_inimigo, u8 flag_vitoria.</summary>
    BatalhaTurno = 44,

    /// <summary>Ativa barra e fases de chefe para o inimigo N: u8 enemy_idx, u16 nome_str.</summary>
    Chefe = 45,

    /// <summary>Ativa/desativa modo 2 jogadores em tela dividida: u8 modo (0=off, 1=coop, 2=versus).</summary>
    Coop2P = 46,

    /// <summary>Abre a tela visual de inventario e armas.</summary>
    AbrirInventario = 47,

    /// <summary>Inicia/encerra Motor 2D nativo: u8 modo (0=off, 1=plataforma, 2=luta2d), u8 win_flag.</summary>
    Modo2D = 48,
}

/// <summary>Um "quando": o evento, o argumento (0 = qualquer) e onde o código dele começa.</summary>
public sealed record ScriptHandler(ScriptEvent Event, int Arg, int Offset, int Line);

/// <summary>Resultado da compilação: o bytecode, as frases, os "quando" e os erros (com a linha).</summary>
public sealed record CompiledScript(byte[] Code, List<string> Strings, List<ScriptHandler> Handlers, List<string> Errors)
{
    public bool Ok => Errors.Count == 0;

    /// <summary>Os objetos citados por esconder/mostrar/girar (a sala, 0 = a atual; o nome; a linha), para o build conferir.</summary>
    public List<(int Sala, string Nome, int Linha)> Objetos { get; init; } = [];

    /// <summary>P34: as áreas de evento declaradas (a linha "area ...").</summary>
    public List<ScriptAreaDef> Areas { get; init; } = [];

    /// <summary>As luzes citadas por apagar_luz/acender_luz (a sala, 0 = a atual; a luz 1..4; a linha).</summary>
    public List<(int Sala, int Luz, int Linha)> Luzes { get; init; } = [];
}

/// <summary>
/// Compilador da linguagem de eventos do jogo (arquivo <c>eventos.ps1s</c> do projeto) para o bytecode da VM do PS1
/// (script_vm.c). Uma linha por comando, <c>#</c> começa comentário, texto entre aspas.
/// <code>
/// quando entrar_sala 2          # inicio | entrar_sala N | pegar_item N | inimigo_morto | interagir N | sinal N
///   se_flag 1                   # se_flag N / se_item N ... [senao] ... fim
///     parar
///   fim
///   ligar_flag 1
///   mensagem "O CORREDOR ESTA FRIO." | "ALGO SE MEXE."
///   som SINO
///   esperar 30                  # quadros (60 = 1 s)
///   escurecer 20 / clarear 20   # tela vai ao preto / volta, em quadros
///   musica 3 / dar_item 2 / tirar_item 2 / desligar_flag 1 / emitir 5 / cena INTRO / teleportar 0 8 (metros)
///   tremer 50                   # tremor da câmera: 1..100 % de trauma (100 = o golpe que mata)
///   esconder "Porta secreta"    # a entidade do Viewport some (e a colisão dela); mostrar "..." volta
///   esconder 3 "Porta"          # o número da sala antes do nome; sem ele, a sala onde o jogador está
///   girar "Portão" 90 30        # gira 90 graus em volta do eixo de pé, em 30 quadros (a colisão não gira)
///   apagar_luz 1 / acender_luz 1  # a luz pontual 1..4 da sala atual (apagar_luz 3 2: a luz 2 da sala 3)
///   expressao "medo"            # o rosto do jogador (o rosto com textura do editor de personagem) troca de expressão
///   pele "Otis" "sem_mascara"   # a variação da pele de um personagem (CorpoVariantes); "" volta a original
/// </code>
/// Até 255 flags (1..255, vão no save: as 1..32 no payload, as outras no bloco "FLG2", 30/10), itens 1..16. Cada "quando" acaba no próximo "quando" (ou no fim do arquivo).
/// </summary>
public static class ScriptCompiler
{
    public const string FileName = "eventos.ps1s";

    /// <summary>
    /// Os itens que o script dá (<c>dar_item N</c>, com ou sem a quantidade) e a sala em que isso acontece: a do
    /// <c>quando entrar_sala R</c>, ou 0 nos outros eventos (a interação, o sinal e o item pego não dizem a sala). Para a
    /// checagem do final alcançável (<see cref="World.WorldBuilder.EndingUnreachable"/>).
    /// </summary>
    public static List<(uint Room, byte Item)> ItensDados(string source)
    {
        var r = new List<(uint, byte)>();
        uint sala = 0;
        foreach (string raw in source.Split('\n'))
        {
            string l = raw.Split('#')[0].Trim();
            string[] t = l.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (t.Length == 0) continue;
            if (t[0] == "quando")
                sala = t.Length >= 3 && (t[1] == "entrar_sala" || (t[1] == "interagir" && t.Length >= 4)) && uint.TryParse(t[2], out uint s) ? s : 0;
            else if (t[0] == "dar_item" && t.Length >= 2 && byte.TryParse(t[1], out byte n) && n is >= 1 and <= MaxItems)
                r.Add((sala, n));
            else if (t[0] == "enigma" && t.Length >= 4 && byte.TryParse(t[3], out byte it) && it is >= 1 and <= MaxItems)
                r.Add((sala, it));
        }
        return r;
    }
    public const int MaxFlags = 255, MaxItems = 16, MaxHandlers = 64, MaxCode = 16384;

    /// <summary>As interações por sala (o mesmo limite do mundo): o "quando interagir SALA N" guarda N em 4 bits.</summary>
    public const int WorldInteractionMax = 8;

    /// <summary>Os eventos de "quando" (para o ps1cli describe).</summary>
    public static IEnumerable<string> EventNames => Events.Keys.Order(StringComparer.Ordinal);

    /// <summary>Os comandos que o compilador aceita (para o ps1cli describe).</summary>
    public static readonly string[] CommandNames =
    [
        "mensagem \"linha\" | \"linha\"", "escolha N \"opção\" | \"opção\"", "retrato atlas [quadro]", "salvar", "som ID", "musica N", "esperar quadros", "escurecer quadros", "clarear quadros",
        "ligar_flag N", "desligar_flag N", "se_flag N", "se_item N", "senao", "fim", "dar_item N [quantidade]", "tirar_item N",
        "emitir N", "cena ID", "curar N", "ferir N", "matar_inimigos", "final N", "terminar", "teleportar x z", "tremer N", "parar",
        "esconder [sala] \"nome\"", "mostrar [sala] \"nome\"", "girar [sala] \"nome\" graus quadros", "apagar_luz [sala] N", "acender_luz [sala] N", "expressao \"nome\"", "pele \"Personagem\" \"variação\"", "queimar_inimigos [segundos]", "virar_sprite N graus", "relampago quadros [força]", "clima nenhum|chuva|neve|folhas [intensidade]", "raio [metros] [força]", "rastro quadros", "distorcer quadros [força]",
        "falar timbre \"linha 1\" | \"linha 2\"", "enigma tipo flag item \"TITULO\" \"DADOS\" [\"DICA\"]", "enigma_tex \"CAMINHO_TIM\"",
        "dar_ouro valor", "dar_xp valor", "abrir_loja id", "batalha_turno inimigo flag", "chefe indice \"NOME\"", "coop2p 0|1|2", "abrir_inventario", "modo_2d 0|1|2 [flag]",
    ];

    public const int MaxPointLights = 4;

    /// <summary>
    /// O número do nome de uma entidade (FNV-1a de 32 bits sobre o UTF-8): o mesmo que o build grava em cada entidade da
    /// sala (WorldBuilder), para o jogo achar o objeto sem guardar o texto (o texto das mensagens perde os acentos).
    /// </summary>
    public static uint NomeHash(string nome)
    {
        uint h = 2166136261;
        foreach (byte b in System.Text.Encoding.UTF8.GetBytes(nome))
        {
            h ^= b;
            h *= 16777619;
        }
        return h == 0 ? 1u : h;
    }

    private static readonly Dictionary<string, ScriptEvent> Events = new(StringComparer.OrdinalIgnoreCase)
    {
        ["inicio"] = ScriptEvent.Inicio, ["entrar_sala"] = ScriptEvent.EntrarSala, ["pegar_item"] = ScriptEvent.PegarItem,
        ["inimigo_morto"] = ScriptEvent.InimigoMorto, ["interagir"] = ScriptEvent.Interagir, ["sinal"] = ScriptEvent.Sinal,
        ["entrar_area"] = ScriptEvent.AreaEntrar, ["ficar_area"] = ScriptEvent.AreaFicar, ["sair_area"] = ScriptEvent.AreaSair,
    };

    /// <summary>P34: o máximo de áreas (o bitmap do "estava dentro" do jogo) e o ritmo do "ficar".</summary>
    public const int AreasMax = 32, AreaCadaMax = 600;

    /// <summary>Divide a linha em palavras (texto entre aspas fica inteiro, com as aspas); tira o comentário.</summary>
    private static List<string> Tokens(string line)
    {
        var t = new List<string>();
        int i = 0;
        while (i < line.Length)
        {
            char c = line[i];
            if (c == '#') break;
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }
            if (c == '"')
            {
                int j = line.IndexOf('"', i + 1);
                if (j < 0) j = line.Length - 1;
                t.Add(line[i..(j + 1)]);
                i = j + 1;
                continue;
            }
            int k = i;
            while (k < line.Length && !char.IsWhiteSpace(line[k]) && line[k] != '"' && line[k] != '#') k++;
            t.Add(line[i..k]);
            i = k;
        }
        return t;
    }

    /// <summary>A força do "tremer N" (1..100 %) em trauma Q12: N × 4096 / 100 (100 = 4096, o máximo).</summary>
    public static int ShakeQ12(int percent) => percent * 4096 / 100;

    public static CompiledScript Compile(string source)
    {
        var code = new List<byte>();
        var strings = new List<string>();
        var handlers = new List<ScriptHandler>();
        var areas = new List<ScriptAreaDef>(); // P34
        var errors = new List<string>();
        var blocks = new Stack<(string Kind, int PatchAt, int Line, int ElsePatch)>();
        var objetos = new List<(int, string, int)>();
        var luzes = new List<(int, int, int)>();
        bool inHandler = false;
        int lineNo = 0;

        void U8(int v) => code.Add((byte)v);
        void U16(int v)
        {
            code.Add((byte)(v & 0xFF));
            code.Add((byte)((v >> 8) & 0xFF));
        }
        void I32(int v)
        {
            for (int s = 0; s < 32; s += 8) code.Add((byte)((v >> s) & 0xFF));
        }
        void Patch(int at, int target)
        {
            code[at] = (byte)(target & 0xFF);
            code[at + 1] = (byte)((target >> 8) & 0xFF);
        }
        int Str(string s)
        {
            int i = strings.IndexOf(s);
            if (i >= 0) return i;
            strings.Add(s);
            return strings.Count - 1;
        }
        void Err(string m) => errors.Add(string.Create(CultureInfo.InvariantCulture, $"linha {lineNo}: {m}"));
        bool Int(string s, int min, int max, out int v, string what)
        {
            if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) || v < min || v > max)
            {
                Err($"{what} tem de ser um número de {min} a {max} (veio '{s}')");
                return false;
            }
            return true;
        }
        void CloseHandler()
        {
            if (!inHandler) return;
            while (blocks.Count > 0)
            {
                var b = blocks.Pop();
                errors.Add(string.Create(CultureInfo.InvariantCulture, $"linha {b.Line}: '{b.Kind}' sem 'fim'"));
            }
            U8((int)ScriptOp.Fim);
        }

        foreach (string raw in source.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            lineNo++;
            List<string> t = Tokens(raw);
            if (t.Count == 0) continue;
            string cmd = t[0].ToLowerInvariant();
            if (cmd == "quando")
            {
                CloseHandler();
                inHandler = true;
                if (t.Count < 2 || !Events.TryGetValue(t[1], out ScriptEvent ev))
                {
                    Err($"evento desconhecido '{(t.Count > 1 ? t[1] : "")}' (use {string.Join(", ", Events.Keys)})");
                    continue;
                }
                int arg = 0;
                if (ev == ScriptEvent.Interagir && t.Count > 3)
                {
                    // 25/10: "quando interagir SALA N": a interação N só daquela sala (o jogo manda sala * 16 + N)
                    if (!Int(t[2], 1, 4095, out int sala, "a sala") || !Int(t[3], 1, WorldInteractionMax, out int qual, "a interação")) continue;
                    arg = sala * 16 + qual;
                }
                else if (t.Count > 2 && !Int(t[2], 0, 65535, out arg, "o argumento do evento")) continue;
                handlers.Add(new ScriptHandler(ev, arg, code.Count, lineNo));
                continue;
            }
            if (cmd == "area")
            {
                // P34: "area N sala R x0 z0 x1 z1 [cada Q] [uma_vez]" (metros), fora dos "quando" (a declaração, não um comando)
                CloseHandler();
                inHandler = false;
                float[] m = new float[4];
                bool ok = t.Count >= 8 && t[2].Equals("sala", StringComparison.OrdinalIgnoreCase);
                for (int k = 0; ok && k < 4; k++)
                    ok = float.TryParse(t[4 + k], NumberStyles.Float, CultureInfo.InvariantCulture, out m[k]) && MathF.Abs(m[k]) <= 31;
                if (!ok)
                {
                    Err("area <N> sala <R> <x0> <z0> <x1> <z1> [cada <quadros>] [uma_vez] (metros, até 31)");
                    continue;
                }
                if (!Int(t[1], 1, AreasMax, out int id, "o número da área") || !Int(t[3], 1, 4095, out int salaA, "a sala")) continue;
                int cada = 30;
                bool umaVez = false;
                for (int k = 8; k < t.Count; k++)
                {
                    if (t[k].Equals("uma_vez", StringComparison.OrdinalIgnoreCase)) umaVez = true;
                    else if (t[k].Equals("cada", StringComparison.OrdinalIgnoreCase) && k + 1 < t.Count) { if (!Int(t[++k], 1, AreaCadaMax, out cada, "o cada (quadros)")) ok = false; }
                    else { Err($"area: '{t[k]}' não vale (use cada <quadros> ou uma_vez)"); ok = false; }
                }
                if (!ok) continue;
                if (areas.Any(a => a.Id == id)) { Err($"a área {id} já foi declarada"); continue; }
                int U(float v) => (int)MathF.Round(v * 1024);
                areas.Add(new ScriptAreaDef(id, salaA, U(MathF.Min(m[0], m[2])), U(MathF.Min(m[1], m[3])), U(MathF.Max(m[0], m[2])),
                    U(MathF.Max(m[1], m[3])), cada, umaVez, lineNo));
                continue;
            }
            if (!inHandler)
            {
                Err("comando antes de qualquer 'quando'");
                continue;
            }
            int n, quadroRetrato = 0;
            switch (cmd)
            {
                case "parar":
                    U8((int)ScriptOp.Fim);
                    break;
                case "esperar":
                    if (t.Count == 2 && Int(t[1], 1, 65535, out n, "esperar (quadros)"))
                    {
                        U8((int)ScriptOp.Esperar);
                        U16(n);
                    }
                    else if (t.Count != 2) Err("esperar <quadros>");
                    break;
                case "mensagem":
                {
                    var lines = t.Skip(1).Where(x => x != "|").ToList();
                    if (lines.Count is 0 or > 3 || lines.Any(l => l.Length < 2 || l[0] != '"' || l[^1] != '"'))
                    {
                        Err("mensagem \"linha 1\" | \"linha 2\" | \"linha 3\" (de 1 a 3 linhas entre aspas)");
                        break;
                    }
                    U8((int)ScriptOp.Mensagem);
                    U8(lines.Count);
                    foreach (string l in lines) U16(Str(l[1..^1]));
                    break;
                }
                case "falar":
                {
                    if (t.Count < 3)
                    {
                        Err("falar <homem|mulher|idoso|monstro|radio|sem_voz> \"linha 1\" [| \"linha 2\" | \"linha 3\"]");
                        break;
                    }
                    int timbre = t[1].ToLowerInvariant() switch
                    {
                        "homem" or "0" => 0,
                        "mulher" or "1" => 1,
                        "idoso" or "2" => 2,
                        "monstro" or "3" => 3,
                        "radio" or "4" => 4,
                        "sem_voz" or "nenhuma" or "silencio" or "255" => 255,
                        _ => -1,
                    };
                    var lines = t.Skip(2).Where(x => x != "|").ToList();
                    if (timbre < 0 || lines.Count is 0 or > 3 || lines.Any(l => l.Length < 2 || l[0] != '"' || l[^1] != '"'))
                    {
                        Err("falar <homem|mulher|idoso|monstro|radio|sem_voz> \"linha 1\" [| \"linha 2\" | \"linha 3\"]");
                        break;
                    }
                    U8((int)ScriptOp.Falar);
                    U8(timbre);
                    U8(lines.Count);
                    foreach (string l in lines) U16(Str(l[1..^1]));
                    break;
                }
                case "enigma":
                {
                    if (t.Count is < 6 or > 7)
                    {
                        Err("enigma <cofre|tubos|codigo|sequencia|deslizante|luzes|charada> <flag_ok> <item_ok> \"TITULO\" \"DADOS\" [\"DICA\"]");
                        break;
                    }
                    int tipoE = t[1].ToLowerInvariant() switch
                    {
                        "cofre" or "0" => 0,
                        "tubos" or "1" => 1,
                        "codigo" or "2" => 2,
                        "sequencia" or "3" => 3,
                        "deslizante" or "4" => 4,
                        "luzes" or "5" => 5,
                        "charada" or "6" => 6,
                        _ => -1,
                    };
                    if (tipoE < 0)
                    {
                        Err("enigma: tipo inválido (use cofre, tubos, codigo, sequencia, deslizante, luzes ou charada)");
                        break;
                    }
                    if (!Int(t[2], 0, MaxFlags, out int flOk, "flag_ok") ||
                        !Int(t[3], 0, MaxItems, out int itOk, "item_ok"))
                        break;
                    if (t[4].Length < 2 || t[4][0] != '"' || t[4][^1] != '"' ||
                        t[5].Length < 2 || t[5][0] != '"' || t[5][^1] != '"' ||
                        (t.Count == 7 && (t[6].Length < 2 || t[6][0] != '"' || t[6][^1] != '"')))
                    {
                        Err("enigma: título, dados e dica precisam estar entre aspas");
                        break;
                    }
                    U8((int)ScriptOp.Enigma);
                    U8(tipoE);
                    U8(flOk);
                    U8(itOk);
                    U16(Str(t[4][1..^1]));
                    U16(Str(t[5][1..^1]));
                    U16(Str(t.Count == 7 ? t[6][1..^1] : ""));
                    break;
                }
                case "enigma_tex":
                    if (t.Count != 2 || t[1].Length < 3 || t[1][0] != '"' || t[1][^1] != '"')
                    {
                        Err("enigma_tex \"\\\\ASSETS\\\\TEXTURES\\\\ARQUIVO.TIM;1\"");
                        break;
                    }
                    U8((int)ScriptOp.EnigmaTex);
                    U16(Str(t[1][1..^1]));
                    break;
                case "dar_ouro":
                    if (t.Count == 2 && Int(t[1], -32768, 32767, out n, "ouro"))
                    {
                        U8((int)ScriptOp.DarOuro);
                        U16(n & 0xFFFF);
                    }
                    else if (t.Count != 2) Err("dar_ouro <valor>");
                    break;
                case "dar_xp":
                    if (t.Count == 2 && Int(t[1], 1, 65535, out n, "xp"))
                    {
                        U8((int)ScriptOp.DarXp);
                        U16(n);
                    }
                    else if (t.Count != 2) Err("dar_xp <1..65535>");
                    break;
                case "abrir_loja":
                    if (t.Count == 2 && Int(t[1], 0, 3, out n, "loja"))
                    {
                        U8((int)ScriptOp.AbrirLoja);
                        U8(n);
                    }
                    else if (t.Count != 2) Err("abrir_loja <0..3>");
                    break;
                case "batalha_turno":
                {
                    int batFlag = 0;
                    if (t.Count is < 2 or > 3 || !Int(t[1], 0, 255, out n, "inimigo") ||
                        (t.Count == 3 && !Int(t[2], 0, MaxFlags, out batFlag, "flag de vitoria")))
                    {
                        if (t.Count is < 2 or > 3) Err("batalha_turno <template> [flag_vitoria]");
                        break;
                    }
                    U8((int)ScriptOp.BatalhaTurno);
                    U8(n);
                    U8(batFlag);
                    break;
                }
                case "chefe":
                    if (t.Count == 3 && Int(t[1], 0, 7, out n, "indice do inimigo") &&
                        t[2].Length >= 2 && t[2][0] == '"' && t[2][^1] == '"')
                    {
                        U8((int)ScriptOp.Chefe);
                        U8(n);
                        U16(Str(t[2][1..^1]));
                    }
                    else Err("chefe <0..7> \"NOME\"");
                    break;
                case "coop2p":
                    if (t.Count == 2 && Int(t[1], 0, 2, out n, "modo 2 jogadores"))
                    {
                        U8((int)ScriptOp.Coop2P);
                        U8(n);
                    }
                    else if (t.Count != 2) Err("coop2p <0=off | 1=coop | 2=versus>");
                    break;
                case "abrir_inventario":
                    U8((int)ScriptOp.AbrirInventario);
                    break;
                case "modo_2d":
                    if (t.Count is 2 or 3 && Int(t[1], 0, 2, out n, "modo 2D (0=off, 1=plataforma, 2=luta2d)"))
                    {
                        int winFlag = 0;
                        if (t.Count == 3 && !Int(t[2], 0, MaxFlags, out winFlag, "flag de vitoria/meta")) break;
                        U8((int)ScriptOp.Modo2D);
                        U8(n);
                        U8(winFlag);
                    }
                    else if (t.Count is < 2 or > 3) Err("modo_2d <0=off | 1=plataforma | 2=luta2d> [flag]");
                    break;
                case "escolha":
                {
                    // EF59: escolha <flag> "opção 1" | "opção 2" [| "opção 3"]: a escolha k liga a flag + k - 1
                    var ops = t.Skip(2).Where(x => x != "|").ToList();
                    if (t.Count < 2 || !int.TryParse(t[1], out int fl) || ops.Count is < 2 or > 3 || fl < 1 || fl + ops.Count - 1 > MaxFlags ||
                        ops.Any(l => l.Length < 2 || l[0] != '"' || l[^1] != '"'))
                    {
                        Err($"escolha <flag> \"opção 1\" | \"opção 2\" [| \"opção 3\"] (2 ou 3 opções; a flag + o número de opções - 1 até {MaxFlags})");
                        break;
                    }
                    U8((int)ScriptOp.Escolha);
                    U8(fl);
                    U8(ops.Count);
                    foreach (string l in ops) U16(Str(l[1..^1]));
                    break;
                }
                case "retrato":
                    // EF59: retrato <atlas 1..8> [quadro] | retrato nenhum: o retrato em cima da caixa das próximas mensagens
                    if (t.Count == 2 && t[1] == "nenhum")
                    {
                        U8((int)ScriptOp.Retrato);
                        U8(0);
                        U8(0);
                    }
                    else if (t.Count is 2 or 3 && Int(t[1], 1, 8, out n, "o atlas (1 a 8)") && (t.Count == 2 || Int(t[2], 0, 255, out quadroRetrato, "o quadro (0 a 255)")))
                    {
                        U8((int)ScriptOp.Retrato);
                        U8(n);
                        U8(t.Count == 3 ? quadroRetrato : 0);
                    }
                    else if (t.Count is not (2 or 3)) Err("retrato <atlas 1 a 8> [quadro] | retrato nenhum");
                    break;
                case "som":
                case "cena":
                    if (t.Count != 2)
                    {
                        Err($"{cmd} <ID>");
                        break;
                    }
                    U8((int)(cmd == "som" ? ScriptOp.Som : ScriptOp.Cena));
                    U16(Str(t[1].ToUpperInvariant()));
                    break;
                case "musica":
                    if (t.Count == 2 && Int(t[1], 0, 99, out n, "musica (faixa)"))
                    {
                        U8((int)ScriptOp.Musica);
                        U8(n);
                    }
                    else if (t.Count != 2) Err("musica <faixa>");
                    break;
                case "escurecer":
                case "clarear":
                    if (t.Count == 2 && Int(t[1], 1, 600, out n, $"{cmd} (quadros)"))
                    {
                        U8((int)ScriptOp.Escurecer);
                        U16(cmd == "escurecer" ? n : -n & 0xFFFF);
                    }
                    else if (t.Count != 2) Err($"{cmd} <quadros>");
                    break;
                case "ligar_flag":
                case "desligar_flag":
                    if (t.Count == 2 && Int(t[1], 1, MaxFlags, out n, "a flag"))
                    {
                        U8((int)(cmd == "ligar_flag" ? ScriptOp.LigarFlag : ScriptOp.DesligarFlag));
                        U8(n);
                    }
                    else if (t.Count != 2) Err($"{cmd} <1..{MaxFlags}>");
                    break;
                case "dar_item" when t.Count == 3:
                    if (Int(t[1], 1, MaxItems, out n, "o item") && Int(t[2], 1, 255, out int qtd, "a quantidade"))
                    {
                        U8((int)ScriptOp.SomarItem);
                        U8(n);
                        U8(qtd);
                    }
                    break;
                case "dar_item":
                case "tirar_item":
                    if (t.Count == 2 && Int(t[1], 1, MaxItems, out n, "o item"))
                    {
                        U8((int)(cmd == "dar_item" ? ScriptOp.DarItem : ScriptOp.TirarItem));
                        U8(n);
                    }
                    else if (t.Count != 2) Err($"{cmd} <1..{MaxItems}>");
                    break;
                case "emitir":
                    if (t.Count == 2 && Int(t[1], 1, 65535, out n, "o sinal"))
                    {
                        U8((int)ScriptOp.Emitir);
                        U16(n);
                    }
                    else if (t.Count != 2) Err("emitir <sinal>");
                    break;
                case "teleportar":
                {
                    if (t.Count != 3 || !float.TryParse(t[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ||
                        !float.TryParse(t[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) || MathF.Abs(x) > 1000 || MathF.Abs(z) > 1000)
                    {
                        Err("teleportar <x> <z> (metros)");
                        break;
                    }
                    U8((int)ScriptOp.Teleportar);
                    I32((int)MathF.Round(x * 1024));
                    I32((int)MathF.Round(z * 1024));
                    break;
                }
                case "final":
                    if (t.Count == 2 && Int(t[1], 0, World.GameFlowDef.MaxOtherEndings, out n, "o final"))
                    {
                        U8((int)ScriptOp.Final);
                        U8(n);
                    }
                    else if (t.Count != 2) Err($"final <0..{World.GameFlowDef.MaxOtherEndings}>");
                    break;
                case "terminar":
                    if (t.Count == 1) U8((int)ScriptOp.Terminar);
                    else Err("terminar (sem números)");
                    break;
                case "matar_inimigos":
                    if (t.Count == 1) U8((int)ScriptOp.MatarInimigos);
                    else Err("matar_inimigos (sem números)");
                    break;
                case "salvar":
                    if (t.Count == 1) U8((int)ScriptOp.Salvar);
                    else Err("salvar (sem números)");
                    break;
                case "ferir":
                    if (t.Count == 2 && Int(t[1], 1, 255, out n, "ferir (vida)"))
                    {
                        U8((int)ScriptOp.Ferir);
                        U8(n);
                    }
                    else if (t.Count != 2) Err("ferir <1..255>");
                    break;
                case "curar":
                    if (t.Count == 2 && Int(t[1], 1, 255, out n, "curar (vida)"))
                    {
                        U8((int)ScriptOp.Curar);
                        U8(n);
                    }
                    else if (t.Count != 2) Err("curar <1..255>");
                    break;
                case "tremer":
                    if (t.Count == 2 && Int(t[1], 1, 100, out n, "tremer (% do trauma)"))
                    {
                        U8((int)ScriptOp.Tremer);
                        U16(ShakeQ12(n));
                    }
                    else if (t.Count != 2) Err("tremer <1..100>");
                    break;
                case "esconder":
                case "mostrar":
                case "girar":
                {
                    // [sala] "nome" (e, no girar, os graus e os quadros)
                    int k = 1, sala = 0;
                    bool girar = cmd == "girar";
                    string uso = girar ? "girar [sala] \"nome\" <graus> <quadros>" : $"{cmd} [sala] \"nome do objeto no Viewport\"";
                    if (t.Count > k && !t[k].StartsWith('"'))
                    {
                        // o número da sala antes do nome (sem aspas e sem número: o nome sem aspas)
                        if (!int.TryParse(t[k], NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                        {
                            Err(uso + " (o nome vai entre aspas)");
                            break;
                        }
                        if (!Int(t[k++], 1, 255, out sala, "a sala")) break;
                    }
                    if (t.Count != k + (girar ? 3 : 1) || !t[k].StartsWith('"') || t[k].Length < 3 || !t[k].EndsWith('"'))
                    {
                        Err(uso);
                        break;
                    }
                    string nome = t[k][1..^1];
                    if (girar)
                    {
                        if (!Int(t[k + 1], -3600, 3600, out int graus, "os graus") || !Int(t[k + 2], 1, 3600, out int quadros, "os quadros")) break;
                        U8((int)ScriptOp.Girar);
                        U16(sala);
                        I32(unchecked((int)NomeHash(nome)));
                        U16(graus & 0xFFFF);
                        U16(quadros);
                    }
                    else
                    {
                        U8((int)ScriptOp.Objeto);
                        U8(cmd == "mostrar" ? 1 : 0);
                        U16(sala);
                        I32(unchecked((int)NomeHash(nome)));
                    }
                    objetos.Add((sala, nome, lineNo));
                    break;
                }
                case "apagar_luz":
                case "acender_luz":
                {
                    int salaLuz = 0;
                    if (t.Count is < 2 or > 3)
                    {
                        Err($"{cmd} [sala] <1..{MaxPointLights}>");
                        break;
                    }
                    if (t.Count == 3 && !Int(t[1], 1, 255, out salaLuz, "a sala")) break;
                    if (!Int(t[^1], 1, MaxPointLights, out n, "a luz pontual")) break;
                    luzes.Add((salaLuz, n, lineNo));
                    U8((int)ScriptOp.Luz);
                    U16(salaLuz);
                    U8(n);
                    U8(cmd == "acender_luz" ? 1 : 0);
                    break;
                }
                case "virar_sprite":
                    // o sprite n da sala (a ordem no "sprites" do rooms.json) passa a olhar para os graus (0 = +Z, 90 = +X)
                    if (t.Count != 3 || !Int(t[1], 1, 32, out n, "o sprite (1 a 32)") || !Int(t[2], -360, 360, out int frente, "os graus (-360 a 360)"))
                    {
                        if (t.Count != 3) Err("virar_sprite <número do sprite na sala> <graus>");
                        break;
                    }
                    U8((int)ScriptOp.VirarSprite);
                    U8(n);
                    U16((ushort)(short)frente);
                    break;
                case "relampago":
                    // o clarão do relâmpago (item 58, 1c): quantos quadros dura e a força (o que soma à tela, 200 se faltar)
                    {
                        int forca = 200;
                        if (t.Count is < 2 or > 3 || !Int(t[1], 1, 120, out n, "os quadros (1 a 120)") ||
                            (t.Count == 3 && !Int(t[2], 1, 255, out forca, "a força (1 a 255)")))
                        {
                            if (t.Count is < 2 or > 3) Err("relampago <quadros> [força]");
                            break;
                        }
                        U8((int)ScriptOp.Relampago);
                        U8(n);
                        U8(forca);
                        break;
                    }
                case "raio":
                    // o raio (item 61b): o clarão, o raio desenhado, a neblina piscando e o trovão depois de metros x 0,175 quadros
                    {
                        int metros = 800, forca = 220;
                        if (t.Count > 3 || (t.Count >= 2 && !Int(t[1], 0, 3000, out metros, "os metros (0 a 3000)")) ||
                            (t.Count == 3 && !Int(t[2], 1, 255, out forca, "a força (1 a 255)")))
                        {
                            if (t.Count > 3) Err("raio [metros] [força]");
                            break;
                        }
                        U8((int)ScriptOp.Raio);
                        U16(metros);
                        U8(forca);
                        break;
                    }
                case "clima":
                    // o clima agora (item 61a): o tipo e a intensidade (0 a 100; sem ela, a da sala ou 60)
                    {
                        int intens = 255;
                        int tipo = t.Count >= 2 ? t[1] switch { "nenhum" => 0, "chuva" => 1, "neve" => 2, "folhas" => 3, _ => -1 } : -1;
                        if (t.Count is < 2 or > 3 || tipo < 0 || (t.Count == 3 && !Int(t[2], 0, 100, out intens, "a intensidade (0 a 100)")))
                        {
                            if (t.Count is < 2 or > 3 || tipo < 0) Err("clima nenhum|chuva|neve|folhas [intensidade]");
                            break;
                        }
                        U8((int)ScriptOp.Clima);
                        U8(tipo);
                        U8(intens);
                        break;
                    }
                case "rastro":
                    // o rastro (item 58, 2a): a tela anterior por cima, meio transparente, por N quadros (até 10 s)
                    if (t.Count != 2 || !Int(t[1], 1, 600, out n, "os quadros (1 a 600)"))
                    {
                        if (t.Count != 2) Err("rastro <quadros>");
                        break;
                    }
                    U8((int)ScriptOp.Rastro);
                    U16(n);
                    break;
                case "distorcer":
                    // a distorção (item 58, 2b): a tela em faixas numa onda, por N quadros, de 0 a 2 x força pixels (4 se faltar)
                    {
                        int forca = 4;
                        if (t.Count is < 2 or > 3 || !Int(t[1], 1, 600, out n, "os quadros (1 a 600)") ||
                            (t.Count == 3 && !Int(t[2], 1, 16, out forca, "a força (1 a 16 pixels)")))
                        {
                            if (t.Count is < 2 or > 3) Err("distorcer <quadros> [força]");
                            break;
                        }
                        U8((int)ScriptOp.Distorcer);
                        U16(n);
                        U8(forca);
                        break;
                    }
                case "queimar_inimigos":
                {
                    int seg = 4;
                    if (t.Count > 2 || (t.Count == 2 && !Int(t[1], 1, 60, out seg, "os segundos do fogo")))
                    {
                        if (t.Count > 2) Err("queimar_inimigos [segundos]");
                        break;
                    }
                    U8((int)ScriptOp.Queimar);
                    U8(seg);
                    break;
                }
                case "pele":
                    if (t.Count != 3 || !t[1].StartsWith('"') || t[1].Length < 3 || !t[1].EndsWith('"') || !t[2].StartsWith('"') ||
                        t[2].Length < 2 || !t[2].EndsWith('"'))
                    {
                        Err("pele \"Personagem\" \"variação\" (\"\" = a pele original)");
                        break;
                    }
                    U8((int)ScriptOp.Pele);
                    U16(Str(t[1][1..^1]));
                    U16(Str(t[2][1..^1]));
                    break;
                case "expressao":
                    if (t.Count != 2 || !t[1].StartsWith('"') || t[1].Length < 3 || !t[1].EndsWith('"'))
                    {
                        Err("expressao \"nome da expressão do rosto\"");
                        break;
                    }
                    U8((int)ScriptOp.Expressao);
                    U16(Str(t[1][1..^1]));
                    break;
                case "se_flag":
                case "se_item":
                {
                    int max = cmd == "se_flag" ? MaxFlags : MaxItems;
                    if (t.Count != 2 || !Int(t[1], 1, max, out n, cmd == "se_flag" ? "a flag" : "o item"))
                    {
                        if (t.Count != 2) Err($"{cmd} <número>");
                        break;
                    }
                    U8((int)(cmd == "se_flag" ? ScriptOp.PularSeNaoFlag : ScriptOp.PularSeNaoItem));
                    U8(n);
                    int at = code.Count;
                    U16(0);
                    blocks.Push((cmd, at, lineNo, -1));
                    break;
                }
                case "senao":
                {
                    if (blocks.Count == 0 || blocks.Peek().ElsePatch >= 0)
                    {
                        Err("'senao' fora de um 'se_flag'/'se_item'");
                        break;
                    }
                    var b = blocks.Pop();
                    U8((int)ScriptOp.Pular);
                    int jumpAt = code.Count;
                    U16(0);
                    Patch(b.PatchAt, code.Count); // o "se" falso vem para cá
                    blocks.Push((b.Kind, b.PatchAt, b.Line, jumpAt));
                    break;
                }
                case "fim":
                {
                    if (blocks.Count == 0)
                    {
                        Err("'fim' sem 'se_flag'/'se_item' aberto");
                        break;
                    }
                    var b = blocks.Pop();
                    if (b.ElsePatch >= 0) Patch(b.ElsePatch, code.Count);
                    else Patch(b.PatchAt, code.Count);
                    break;
                }
                default:
                    Err($"comando desconhecido '{t[0]}'");
                    break;
            }
        }
        CloseHandler();
        if (handlers.Count > MaxHandlers) errors.Add($"no máximo {MaxHandlers} 'quando' (tem {handlers.Count})");
        if (code.Count > MaxCode) errors.Add($"o código passou de {MaxCode} bytes ({code.Count})");
        if (areas.Count > AreasMax) errors.Add($"no máximo {AreasMax} áreas (tem {areas.Count})");
        return new CompiledScript([.. code], strings, handlers, errors) { Objetos = objetos, Luzes = luzes, Areas = areas };
    }

    /// <summary>O C do jogo (src/scripts_data.c): o bytecode, as frases e a tabela dos "quando".</summary>
    public static string Codegen(CompiledScript s)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("/* Gerado pelo PS1 Engine Studio (ScriptCompiler) a partir do eventos.ps1s. Não edite à mão. */\n");
        sb.Append("#include \"script_vm.h\"\n\n");
        byte[] code = s.Code.Length > 0 ? s.Code : [0];
        sb.Append(ci, $"const uint8_t g_ScriptCode[{code.Length}] = {{");
        for (int i = 0; i < code.Length; i++) sb.Append(i % 24 == 0 ? "\n    " : " ").Append(code[i].ToString(ci)).Append(',');
        sb.Append("\n};\n");
        sb.Append(ci, $"const uint32_t g_ScriptCodeSize = {s.Code.Length};\n\n");
        List<string> strs = s.Strings.Count > 0 ? s.Strings : [""];
        sb.Append(ci, $"const char *const g_ScriptStrings[{strs.Count}] = {{\n");
        foreach (string str in strs) sb.Append("    \"").Append(World.CText.Literal(str)).Append("\",\n");
        sb.Append("};\n\n");
        sb.Append(ci, $"const ScriptHandler g_ScriptHandlers[{Math.Max(1, s.Handlers.Count)}] = {{\n");
        foreach (ScriptHandler h in s.Handlers) sb.Append(ci, $"    {{ {(int)h.Event}, {h.Arg}, {h.Offset} }}, /* linha {h.Line} */\n");
        if (s.Handlers.Count == 0) sb.Append("    { 0, 0, 0 },\n");
        sb.Append("};\n");
        sb.Append(ci, $"const uint32_t g_ScriptHandlerCount = {s.Handlers.Count};\n");
        if (s.Areas.Count > 0)
        {
            // P34: só com áreas (o jogo lê por símbolo fraco: as engines que não têm as áreas compilam sem elas)
            sb.Append(ci, $"\nconst ScriptArea g_ScriptAreas[{s.Areas.Count}] = {{\n");
            foreach (ScriptAreaDef a in s.Areas)
                sb.Append(ci, $"    {{ .id = {a.Id}, .room = {a.Room}, .x0 = {a.X0}, .z0 = {a.Z0}, .x1 = {a.X1}, .z1 = {a.Z1}, .cada = {a.Cada}, .uma_vez = {(a.UmaVez ? 1 : 0)} }}, /* linha {a.Line} */\n");
            sb.Append("};\n");
            sb.Append(ci, $"const uint32_t g_ScriptAreaCount = {s.Areas.Count};\n");
        }
        return sb.ToString();
    }

    /// <summary>Compila o eventos.ps1s do projeto (se existe; senão um vazio) e grava src/scripts_data.c (só se mudou).</summary>
    /// <summary>
    /// O bytecode num arquivo (EVENTOS.BIN, atualização ao vivo; Script_LoadBlob do script_vm.c): "PSCR", versão 1,
    /// quantos "quando" (u16), tamanho do código (u32), quantos textos (u16); os "quando" (evento u16, argumento u16, onde
    /// começa u32); o código (alinhado em 4); os textos em UTF-8 terminados em 0.
    /// </summary>
    public static byte[] Blob(CompiledScript s)
    {
        ArgumentNullException.ThrowIfNull(s);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("PSCR"u8);
        w.Write((byte)1);
        w.Write((byte)0);
        w.Write((ushort)s.Handlers.Count);
        w.Write((uint)s.Code.Length);
        w.Write((ushort)s.Strings.Count);
        w.Write((ushort)0);
        foreach (ScriptHandler h in s.Handlers)
        {
            w.Write((ushort)h.Event);
            w.Write((ushort)h.Arg);
            w.Write((uint)h.Offset);
        }
        w.Write(s.Code);
        while (ms.Position % 4 != 0) w.Write((byte)0);
        foreach (string t in s.Strings)
        {
            w.Write(Encoding.UTF8.GetBytes(t));
            w.Write((byte)0);
        }
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>
    /// Os nomes de esconder/mostrar/girar têm de ser entidades (os objetos soltos do Viewport) das salas do rooms.json:
    /// na sala dada, ou em alguma sala quando o comando vale para a sala atual. O cenário é fixo no TMD da sala (não some
    /// nem gira); dois objetos com o mesmo nome na mesma sala não dá para escolher.
    /// </summary>
    public static void ConferirObjetos(string projectDir, CompiledScript s)
    {
        if (s.Objetos.Count == 0 && s.Luzes.Count == 0) return;
        string arq = World.WorldFile.PathIn(projectDir);
        if (!File.Exists(arq))
        {
            s.Errors.Add("esconder/mostrar/girar precisam do mundo do jogo (rooms.json), e o projeto não tem");
            return;
        }
        var porSala = new Dictionary<int, List<string>>();
        var pontos = new Dictionary<int, int>();
        foreach (World.WorldRoomDef r in World.WorldFile.Load(arq).Rooms)
        {
            pontos[(int)r.Id] = r.Light.Points.Count;
            string cena = Path.Combine(projectDir, r.Scene.Replace('/', Path.DirectorySeparatorChar));
            var nomes = new List<string>();
            if (File.Exists(cena))
            {
                var doc = new Scene.SceneDocument();
                doc.ReplaceAll(Scene.SceneFile.Load(cena));
                nomes.AddRange(World.WorldBuilder.EntidadesDaSala(doc));
            }
            porSala[(int)r.Id] = nomes;
        }
        foreach (var (sala, nome, linha) in s.Objetos)
        {
            string onde = sala == 0 ? "nenhuma sala" : $"a sala {sala}";
            IEnumerable<List<string>> salas = sala == 0 ? porSala.Values : porSala.TryGetValue(sala, out var l) ? [l] : [];
            if (sala != 0 && !porSala.ContainsKey(sala)) s.Errors.Add(string.Create(CultureInfo.InvariantCulture, $"linha {linha}: a sala {sala} não existe no rooms.json"));
            else if (!salas.Any(x => x.Contains(nome))) s.Errors.Add(string.Create(CultureInfo.InvariantCulture, $"linha {linha}: \"{nome}\" não é uma entidade (objeto solto) de {onde}; o cenário é fixo e não some nem gira"));
            else if (salas.Any(x => x.Count(n => n == nome) > 1)) s.Errors.Add(string.Create(CultureInfo.InvariantCulture, $"linha {linha}: há mais de uma entidade \"{nome}\" na mesma sala; dê nomes diferentes no Viewport"));
        }
        foreach (var (sala, luz, linha) in s.Luzes)
        {
            if (sala == 0 ? pontos.Values.All(p => p < luz) : !pontos.TryGetValue(sala, out int np) || np < luz)
                s.Errors.Add(string.Create(CultureInfo.InvariantCulture, $"linha {linha}: {(sala == 0 ? "nenhuma sala" : $"a sala {sala}")} tem a luz pontual {luz} (as luzes pontuais ficam no painel da sala, 1 a 4)"));
        }
    }

    public static CompiledScript BuildProject(string projectDir)
    {
        string path = Path.Combine(projectDir, FileName);
        // o que o painel 🎯 Ação do objeto pede vai depois do texto do usuário: as linhas dele não mudam nos erros
        string textoUsuario = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
        Dictionary<string, string>? texCdPaths = null;
        if (Directory.Exists(Path.Combine(projectDir, "assets", "textures")))
        {
            texCdPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var inputs = Assets.AssetCdStager.TextureInputs(projectDir);
            var lib = Textures.TextureLibrary.Scan(projectDir).ToDictionary(e => Path.GetFullPath(e.Path), StringComparer.OrdinalIgnoreCase);
            foreach (var (cdName, file, _) in inputs)
            {
                string cd = $"\\ASSETS\\TEXTURES\\{cdName};1";
                texCdPaths.TryAdd(Path.GetFileNameWithoutExtension(file), cd);
                if (lib.TryGetValue(Path.GetFullPath(file), out var entry)) texCdPaths.TryAdd(entry.Name, cd);
            }
        }
        string acoes = World.WorldFile.TryLoadQuiet(projectDir, []) is { } mundo ? World.AcoesObjeto.GerarScript(mundo, textoUsuario, texCdPaths) : string.Empty;
        CompiledScript s = Compile(textoUsuario + acoes);
        if (s.Ok) ConferirObjetos(projectDir, s);
        if (!s.Ok) return s;
        string c = Codegen(s);
        string outPath = Path.Combine(projectDir, "src", "scripts_data.c");
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        if (!File.Exists(outPath) || File.ReadAllText(outPath).Replace("\r\n", "\n", StringComparison.Ordinal) != c) File.WriteAllText(outPath, c);
        return s;
    }
}
