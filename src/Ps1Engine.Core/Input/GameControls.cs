using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ps1Engine.Core.Input;

/// <summary>Botões do controle do PS1, com os bits do PSn00bSDK (<c>psxpad.h</c>: 0 = apertado no hardware).</summary>
[Flags]
public enum PadButton : ushort
{
    None = 0,
    Select = 1 << 0,
    L3 = 1 << 1,
    R3 = 1 << 2,
    Start = 1 << 3,
    Up = 1 << 4,
    Right = 1 << 5,
    Down = 1 << 6,
    Left = 1 << 7,
    L2 = 1 << 8,
    R2 = 1 << 9,
    L1 = 1 << 10,
    R1 = 1 << 11,
    Triangle = 1 << 12,
    Circle = 1 << 13,
    Cross = 1 << 14,
    Square = 1 << 15,
}

/// <summary>Um botão: id do <c>controls.json</c>, nome na tela e o nome no C.</summary>
public sealed record PadButtonInfo(PadButton Button, string Id, string Label, string CName);

/// <summary>O que um eixo do analógico faz.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AxisFunction>))]
public enum AxisFunction
{
    Nada,
    Girar,
    Andar,
    Lado,
}

/// <summary>Uma ação do jogador: id (nome no C e no json), nome, botões padrão, animação que ela mostra e ajuda.</summary>
public sealed record GameActionDef(string Id, string Label, string[] DefaultButtons, string Clip, string Help);

/// <summary>Analógico (DualShock): ligado pelo jogador no botão ANALOG (luz vermelha); a engine só lê.</summary>
public sealed class AnalogSettings
{
    public bool Enabled { get; set; } = true;

    /// <summary>Zona morta em % do curso (analógicos ficam um pouco tortos em repouso).</summary>
    public int DeadzonePercent { get; set; } = 25;

    public AxisFunction LeftX { get; set; } = AxisFunction.Girar;
    public AxisFunction LeftY { get; set; } = AxisFunction.Andar;
    public AxisFunction RightX { get; set; } = AxisFunction.Lado;
    public AxisFunction RightY { get; set; } = AxisFunction.Nada;

    /// <summary>Empurrar o direcional de andar até o fim (85% ou mais) corre.</summary>
    public bool RunAtEdge { get; set; } = true;

    public AnalogSettings Clone() => (AnalogSettings)MemberwiseClone();
}

/// <summary>Estado simulado (ou lido) do controle: botões apertados (1 = apertado) e direcionais (0..255, centro 128).</summary>
public sealed record PadSnapshot(PadButton Pressed, bool AnalogMode = false, byte Lx = 128, byte Ly = 128, byte Rx = 128, byte Ry = 128);

/// <summary>
/// O que o jogo entende do controle num quadro (a mesma conta de <c>input_map.c</c>). Frente, lado e giro em Q12
/// (−4096..4096: 4096 = botão ou direcional no fim); lado e giro positivos = para a direita.
/// </summary>
public sealed record ResolvedInput(uint Held, int Forward, int Side, int Turn, bool Run, bool Aim, bool Fire, bool Move, string Clip);

/// <summary>
/// <c>controls.json</c> do projeto: o botão (ou a combinação de dois) de cada ação, o analógico e as regras.
/// Vira <c>src/controls_data.c</c> (a tabela que o jogo lê em <c>input_map.c</c>).
/// </summary>
public sealed class ControlsFile
{
    public const string FileName = "controls.json";
    public const string GeneratorMarker = "AUTO-GERADO PELO PS1 ENGINE (GameControls)";

    public int Version { get; set; } = 1;

    /// <summary>Ação → ids dos botões (0, 1 ou 2; dois = segurar os dois juntos).</summary>
    public Dictionary<string, List<string>> Bindings { get; set; } = [];

    public AnalogSettings Analog { get; set; } = new();

    /// <summary>Atirar só enquanto mira (como em Resident Evil). Desligado: atirar já põe a arma na posição.</summary>
    public bool FireNeedsAim { get; set; } = true;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string PathIn(string projectDir) => Path.Combine(projectDir, FileName);

    public static ControlsFile Defaults() => new()
    {
        Bindings = GameControls.Actions.ToDictionary(a => a.Id, a => a.DefaultButtons.ToList(), StringComparer.Ordinal),
    };

    public ControlsFile Clone() => new()
    {
        Version = Version,
        Bindings = Bindings.ToDictionary(kv => kv.Key, kv => kv.Value.ToList(), StringComparer.Ordinal),
        Analog = Analog.Clone(),
        FireNeedsAim = FireNeedsAim,
    };

    /// <summary>Lê o controls.json (ações que faltam ficam com o padrão); sem arquivo, o padrão. Erros param o build.</summary>
    public static ControlsFile LoadOrDefaults(string projectDir)
    {
        string p = PathIn(projectDir);
        ControlsFile f = Defaults();
        if (!File.Exists(p)) return f;
        ControlsFile loaded = JsonSerializer.Deserialize<ControlsFile>(File.ReadAllText(p), Options) ?? throw new InvalidDataException("controls.json vazio.");
        foreach (var (id, buttons) in loaded.Bindings)
        {
            if (GameControls.Actions.Any(a => a.Id == id)) f.Bindings[id] = buttons ?? [];
        }
        // ação nova (o arquivo é de antes dela): se o botão padrão já é de outra ação do projeto, fica sem botão (a
        // pessoa escolhe na aba Controles); assim um projeto antigo nunca deixa de compilar por causa dela
        foreach (GameActionDef a in GameControls.Actions.Where(a => !loaded.Bindings.ContainsKey(a.Id)))
        {
            List<string> def = f.Bindings[a.Id];
            bool taken = loaded.Bindings.Any(kv => kv.Key != a.Id && kv.Value is { Count: > 0 } v &&
                                                  v.Count == def.Count && !v.Except(def, StringComparer.Ordinal).Any());
            if (taken) f.Bindings[a.Id] = [];
        }
        f.Analog = loaded.Analog ?? new AnalogSettings();
        f.FireNeedsAim = loaded.FireNeedsAim;
        List<string> errors = GameControls.Check(f).Errors;
        if (errors.Count > 0) throw new InvalidDataException("controls.json: " + string.Join(" ", errors));
        return f;
    }

    public void Save(string projectDir)
    {
        string p = PathIn(projectDir);
        File.WriteAllText(p + ".tmp", JsonSerializer.Serialize(this, Options));
        File.Move(p + ".tmp", p, overwrite: true);
    }

    /// <summary>Máscara dos botões da ação (0 = sem botão).</summary>
    public PadButton Mask(string actionId)
    {
        PadButton m = PadButton.None;
        foreach (string b in Bindings.GetValueOrDefault(actionId) ?? [])
        {
            if (GameControls.ButtonById(b) is { } info) m |= info.Button;
        }
        return m;
    }
}

public sealed record ControlsBuildResult(List<string> Problems, List<string> Warnings, bool DataWritten)
{
    public bool Ok => Problems.Count == 0;
}

/// <summary>
/// Controles do jogo: as ações do jogador, os botões do PS1, a conta que transforma o controle em movimento e
/// animação (igual à do C) e o gerador de <c>src/controls_data.c</c>.
/// <para>Regra das combinações: quando uma ação de dois botões está apertada (ex.: START+△ = salvar), as ações de um
/// botão só que usam um desses botões não valem naquele quadro (apertar START+△ não faz o △ sozinho agir).</para>
/// <para>Os menus (título, créditos, memory card) e o "FIM DE JOGO" usam botões fixos: direcional, ✕ e START.</para>
/// </summary>
public static class GameControls
{
    public static readonly PadButtonInfo[] Buttons =
    [
        new(PadButton.Up, "CIMA", "↑ Cima", "PAD_UP"),
        new(PadButton.Down, "BAIXO", "↓ Baixo", "PAD_DOWN"),
        new(PadButton.Left, "ESQUERDA", "← Esquerda", "PAD_LEFT"),
        new(PadButton.Right, "DIREITA", "→ Direita", "PAD_RIGHT"),
        new(PadButton.Triangle, "TRIANGULO", "△ Triângulo", "PAD_TRIANGLE"),
        new(PadButton.Circle, "CIRCULO", "○ Círculo", "PAD_CIRCLE"),
        new(PadButton.Cross, "XIS", "✕ Xis", "PAD_CROSS"),
        new(PadButton.Square, "QUADRADO", "□ Quadrado", "PAD_SQUARE"),
        new(PadButton.L1, "L1", "L1", "PAD_L1"),
        new(PadButton.L2, "L2", "L2", "PAD_L2"),
        new(PadButton.R1, "R1", "R1", "PAD_R1"),
        new(PadButton.R2, "R2", "R2", "PAD_R2"),
        new(PadButton.Start, "START", "START", "PAD_START"),
        new(PadButton.Select, "SELECT", "SELECT", "PAD_SELECT"),
        new(PadButton.L3, "L3", "L3 (apertar o analógico esquerdo)", "PAD_L3"),
        new(PadButton.R3, "R3", "R3 (apertar o analógico direito)", "PAD_R3"),
    ];

    /// <summary>Ações do jogador, na ordem do enum do C (<c>ACT_*</c> em <c>input_map.h</c>).</summary>
    public static readonly GameActionDef[] Actions =
    [
        new("FRENTE", "Andar para a frente", ["CIMA"], "andar", "anda para onde o personagem olha"),
        new("TRAS", "Andar para trás", ["BAIXO"], "andar", "anda de costas, mais devagar"),
        new("GIRAR_ESQ", "Girar para a esquerda", ["ESQUERDA"], "parado", "gira no lugar (controle tanque)"),
        new("GIRAR_DIR", "Girar para a direita", ["DIREITA"], "parado", "gira no lugar (controle tanque)"),
        new("LADO_ESQ", "Andar de lado (esquerda)", ["L1"], "andar", "passo lateral, mais devagar"),
        new("LADO_DIR", "Andar de lado (direita)", ["R1"], "andar", "passo lateral, mais devagar"),
        new("CORRER", "Correr", ["CIRCULO"], "correr", "segure junto com andar para a frente"),
        new("MIRAR", "Mirar", ["R2"], "mirar", "para e aponta a arma"),
        new("ATIRAR", "Atirar", ["XIS"], "atirar", "um tiro por disparo (segurando, atira de novo ao fim da animação)"),
        new("SALVAR", "Salvar no memory card", ["START", "TRIANGULO"], "parado", "grava no cartão 1 (uma vez por aperto)"),
        new("CARREGAR", "Carregar o save", ["START", "QUADRADO"], "parado", "lê o cartão 1 (uma vez por aperto)"),
        new("TITULO", "Voltar ao título", ["START", "SELECT"], "parado", "sai do jogo para a tela de título"),
        new("INTERAGIR", "Interagir (examinar, pegar, abrir)", ["QUADRADO"], "parado", "lê a mensagem ou pega o item da área em que o jogador está; fecha a mensagem"),
        new("LANTERNA", "Ligar/desligar a lanterna", ["L2"], "parado", "acende ou apaga a lanterna (se o roteiro tiver lanterna)"),
        new("PULAR", "Pular", ["TRIANGULO"], "parado", "pula ~50 cm (um pulo por aperto, só com os pés no chão); dá para subir em caixas de até ~85 cm"),
        new("FOTO", "Modo foto", ["START", "R1"], "parado", "congela o jogo e solta a câmera: direcional gira e sobe/desce, L1/R1 perto/longe; aperte de novo para voltar"),
    ];

    /// <summary>Animações que a área de controles mostra (as primeiras do jogador, na ordem de CLIP_* do main.c).</summary>
    public static readonly string[] Clips = ["parado", "andar", "correr", "mirar", "atirar"];

    /// <summary>Empurrar 85% ou mais (Q12) = "no fim" (correr).</summary>
    public const int EdgeQ12 = 3482;

    public static PadButtonInfo? ButtonById(string id) => Buttons.FirstOrDefault(b => b.Id == id);

    public static PadButtonInfo Info(PadButton b) => Buttons.First(x => x.Button == b);

    public static int ActionIndex(string id) => Array.FindIndex(Actions, a => a.Id == id);

    /// <summary>Nome dos botões de uma ação para a tela ("START + △ Triângulo", "sem botão").</summary>
    public static string Describe(ControlsFile f, string actionId)
    {
        List<string> b = f.Bindings.GetValueOrDefault(actionId) ?? [];
        return b.Count == 0 ? "sem botão" : string.Join(" + ", b.Select(id => ButtonById(id)?.Label ?? id));
    }

    /// <summary>Erros (param o build) e avisos do mapa de botões.</summary>
    public static (List<string> Errors, List<string> Warnings) Check(ControlsFile f)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var seen = new Dictionary<PadButton, string>();
        foreach (GameActionDef a in Actions)
        {
            List<string> b = f.Bindings.GetValueOrDefault(a.Id) ?? [];
            foreach (string id in b.Where(id => ButtonById(id) == null)) errors.Add($"'{a.Label}': botão '{id}' não existe.");
            if (b.Count > 2) errors.Add($"'{a.Label}': no máximo 2 botões (uma combinação).");
            if (b.Count == 2 && b[0] == b[1]) errors.Add($"'{a.Label}': o mesmo botão duas vezes.");
            if (b.Count == 0)
            {
                warnings.Add($"'{a.Label}' está sem botão: o jogador não consegue fazer isso.");
                continue;
            }
            PadButton m = f.Mask(a.Id);
            if (m == PadButton.None) continue;
            if (seen.TryGetValue(m, out string? other)) errors.Add($"'{a.Label}' e '{other}' usam os mesmos botões ({Describe(f, a.Id)}).");
            else seen[m] = a.Label;
            if ((m & (PadButton.L3 | PadButton.R3)) != 0)
            {
                warnings.Add($"'{a.Label}' usa L3/R3: só existem no controle analógico (DualShock) com o analógico ligado; no controle comum ninguém consegue apertar.");
            }
        }
        if (f.Analog.DeadzonePercent is < 5 or > 60) errors.Add("Zona morta do analógico deve ficar entre 5% e 60%.");
        AxisFunction[] axes = [f.Analog.LeftX, f.Analog.LeftY, f.Analog.RightX, f.Analog.RightY];
        if (f.Analog.Enabled && axes.All(x => x == AxisFunction.Nada)) warnings.Add("Analógico ligado, mas nenhum eixo faz nada.");
        if (f.Analog.Enabled && !axes.Contains(AxisFunction.Andar) && f.Analog.RunAtEdge)
        {
            warnings.Add("'Correr empurrando até o fim' precisa de um eixo com a função Andar.");
        }
        return (errors, warnings);
    }

    /// <summary>Zona morta em unidades do direcional (0..127).</summary>
    public static int DeadzoneRaw(ControlsFile f) => f.Analog.DeadzonePercent * 128 / 100;

    /// <summary>A raiz quadrada inteira (para baixo): a mesma do console (<c>isqrt_u32</c> do input_map.c).</summary>
    public static int Isqrt(uint n)
    {
        uint r = 0, b = 1u << 30;
        while (b > n) b >>= 2;
        while (b != 0)
        {
            if (n >= r + b)
            {
                n -= r + b;
                r = (r >> 1) + b;
            }
            else r >>= 1;
            b >>= 2;
        }
        return (int)r;
    }

    /// <summary>
    /// P29 (14/11/2026): a zona morta radial de um direcional (x e y de 0..255) em Q12 nos dois eixos; Y: para cima é
    /// positivo. Dentro do círculo da zona morta os dois zeram; fora, a força s = (|v| − dz) · 4096 / (127 − dz) vai por
    /// eixo pela parte dele no eixo maior (a direção fica, e a diagonal toda inclinada continua 4096 nos dois). A mesma
    /// conta do <c>stick_q12</c> do console (inteiros, a divisão truncando para o zero como no C).
    /// </summary>
    public static (int X, int Y) StickQ12(byte rawX, byte rawY, int deadzone)
    {
        int x = Math.Max(rawX - 128, -127), y = Math.Min(-(rawY - 128), 127); // o curso de -128 a 127: o -128 vira -127
        int m2 = x * x + y * y;
        if (m2 <= deadzone * deadzone) return (0, 0);
        int m = Isqrt((uint)m2);
        int s = Math.Min(4096, (m - deadzone) * 4096 / (127 - deadzone));
        int n = Math.Max(Math.Abs(x), Math.Abs(y));
        if (s <= 0 || n == 0) return (0, 0);
        return (Clamp(x * s / n), Clamp(y * s / n));
    }

    private static int Clamp(int v) => Math.Clamp(v, -4096, 4096);

    /// <summary>
    /// O que o jogo faz com este controle (mesma conta de <c>Input_Update</c> e da escolha de animação do main.c).
    /// </summary>
    public static ResolvedInput Resolve(ControlsFile f, PadSnapshot pad)
    {
        // ações apertadas; as de um botão só que fazem parte de uma combinação apertada não valem
        uint held = 0;
        PadButton combo = PadButton.None;
        var masks = Actions.Select(a => f.Mask(a.Id)).ToArray();
        for (int i = 0; i < masks.Length; i++)
        {
            PadButton m = masks[i];
            if (m == PadButton.None || (pad.Pressed & m) != m) continue;
            held |= 1u << i;
            if (((ushort)m & ((ushort)m - 1)) != 0) combo |= m;
        }
        for (int i = 0; i < masks.Length; i++)
        {
            PadButton m = masks[i];
            if ((held & (1u << i)) != 0 && ((ushort)m & ((ushort)m - 1)) == 0 && (m & combo) != 0) held &= ~(1u << i);
        }
        bool H(string id) => (held & (1u << ActionIndex(id))) != 0;

        int fwd = (H("FRENTE") ? 4096 : 0) - (H("TRAS") ? 4096 : 0);
        int side = (H("LADO_DIR") ? 4096 : 0) - (H("LADO_ESQ") ? 4096 : 0);
        int turn = (H("GIRAR_DIR") ? 4096 : 0) - (H("GIRAR_ESQ") ? 4096 : 0);
        int stickWalk = 0;
        if (f.Analog.Enabled && pad.AnalogMode)
        {
            int dz = DeadzoneRaw(f);
            var (lx, ly) = StickQ12(pad.Lx, pad.Ly, dz); // P29: a zona morta por direcional, radial
            var (rx, ry) = StickQ12(pad.Rx, pad.Ry, dz);
            foreach (var (fn, q) in new[] { (f.Analog.LeftX, lx), (f.Analog.LeftY, ly), (f.Analog.RightX, rx), (f.Analog.RightY, ry) })
            {
                switch (fn)
                {
                    case AxisFunction.Andar: fwd += q; stickWalk = Math.Max(stickWalk, q); break;
                    case AxisFunction.Lado: side += q; break;
                    case AxisFunction.Girar: turn += q; break;
                }
            }
        }
        fwd = Clamp(fwd);
        side = Clamp(side);
        turn = Clamp(turn);
        bool run = H("CORRER") || (f.Analog.RunAtEdge && stickWalk >= EdgeQ12);
        bool fire = H("ATIRAR") && (!f.FireNeedsAim || H("MIRAR"));
        bool aim = H("MIRAR") || fire;
        bool move = !aim && (fwd != 0 || side != 0);
        string clip = aim ? (fire ? "atirar" : "mirar") : move ? (run && fwd > 0 ? "correr" : "andar") : "parado";
        return new ResolvedInput(held, fwd, side, turn, run && fwd > 0, aim, fire, move, clip);
    }

    /// <summary>Gera <c>src/controls_data.c</c> com o mapa e os casos do autoteste INPUTTEST (calculados aqui).</summary>
    public static string Generate(ControlsFile f)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("/* " + ControlsFile.GeneratorMarker + " a partir de controls.json: não edite à mão (Studio → aba 🎮 Controles). */");
        sb.AppendLine("#include \"input_map.h\"");
        sb.AppendLine();
        sb.AppendLine("const ControlsConfig g_Controls = {");
        sb.AppendLine("    {");
        foreach (GameActionDef a in Actions)
        {
            List<string> b = f.Bindings.GetValueOrDefault(a.Id) ?? [];
            string mask = b.Count == 0 ? "0" : string.Join(" | ", b.Select(id => ButtonById(id)!.CName));
            sb.AppendLine(inv, $"        {mask}, /* ACT_{a.Id}: {a.Label} */");
        }
        sb.AppendLine("    },");
        string Axis(AxisFunction x) => "AXIS_" + x.ToString().ToUpperInvariant();
        sb.AppendLine(inv, $"    {(f.Analog.Enabled ? 1 : 0)}, /* analógico */");
        sb.AppendLine(inv, $"    {DeadzoneRaw(f)}, /* zona morta ({f.Analog.DeadzonePercent}%) */");
        sb.AppendLine(inv, $"    {(f.Analog.RunAtEdge ? 1 : 0)}, /* correr empurrando até o fim */");
        sb.AppendLine(inv, $"    {(f.FireNeedsAim ? 1 : 0)}, /* atirar só mirando */");
        sb.AppendLine(inv, $"    {{ {Axis(f.Analog.LeftX)}, {Axis(f.Analog.LeftY)}, {Axis(f.Analog.RightX)}, {Axis(f.Analog.RightY)} }}");
        sb.AppendLine("};");
        sb.AppendLine();
        sb.AppendLine("#ifdef PS1_SELFTEST_GAMEPLAY");
        sb.AppendLine("/* INPUTTEST: o controle (botões no formato do hardware, 0 = apertado) e o que o Studio calculou para ele */");
        sb.AppendLine("const InputTestCase g_InputTestCases[] = {");
        List<PadSnapshot> cases = TestCases(f);
        foreach (PadSnapshot c in cases)
        {
            ResolvedInput r = Resolve(f, c);
            int flags = (r.Run ? 1 : 0) | (r.Aim ? 2 : 0) | (r.Fire ? 4 : 0) | (r.Move ? 8 : 0);
            sb.AppendLine(inv, $"    {{ 0x{(ushort)~(ushort)c.Pressed:X4}, {(c.AnalogMode ? "PAD_ID_ANALOG" : "PAD_ID_DIGITAL")}, {c.Rx}, {c.Ry}, {c.Lx}, {c.Ly}, 0x{r.Held:X4}, {r.Forward}, {r.Side}, {r.Turn}, {flags}, {Array.IndexOf(Clips, r.Clip)} }},");
        }
        sb.AppendLine("};");
        sb.AppendLine(inv, $"const uint32_t g_InputTestCaseCount = {cases.Count};");
        sb.AppendLine("#endif");
        return sb.ToString();
    }

    /// <summary>Casos do autoteste: cada ação sozinha, combinações, nada apertado e o analógico (ligado e desligado no controle).</summary>
    public static List<PadSnapshot> TestCases(ControlsFile f)
    {
        var list = new List<PadSnapshot> { new(PadButton.None) };
        foreach (GameActionDef a in Actions) if (f.Mask(a.Id) != PadButton.None) list.Add(new PadSnapshot(f.Mask(a.Id)));
        list.Add(new PadSnapshot(f.Mask("FRENTE") | f.Mask("CORRER")));
        list.Add(new PadSnapshot(f.Mask("MIRAR") | f.Mask("ATIRAR")));
        list.Add(new PadSnapshot(f.Mask("FRENTE") | f.Mask("GIRAR_DIR") | f.Mask("LADO_ESQ")));
        list.Add(new PadSnapshot(f.Mask("SALVAR") | f.Mask("FRENTE")));
        list.Add(new PadSnapshot(PadButton.None, true, Ly: 0));         // esquerdo todo para cima
        list.Add(new PadSnapshot(PadButton.None, true, Ly: 64));        // metade
        list.Add(new PadSnapshot(PadButton.None, true, Lx: 140, Ly: 118)); // dentro da zona morta
        list.Add(new PadSnapshot(PadButton.None, true, Lx: 255, Rx: 0)); // esquerdo à direita, direito à esquerda
        list.Add(new PadSnapshot(PadButton.None, true, Ry: 255, Ly: 255)); // para baixo
        list.Add(new PadSnapshot(f.Mask("CORRER"), true, Ly: 30));
        list.Add(new PadSnapshot(PadButton.None, false, Ly: 0));        // controle no modo digital: direcional ignorado
        return list.Distinct().ToList();
    }

    /// <summary>Grava controls_data.c (só se mudou). Erros no controls.json param.</summary>
    public static ControlsBuildResult Build(string projectDir)
    {
        var problems = new List<string>();
        ControlsFile f;
        try
        {
            f = ControlsFile.LoadOrDefaults(projectDir);
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException)
        {
            problems.Add(ex.Message);
            return new ControlsBuildResult(problems, [], false);
        }
        List<string> warnings = Check(f).Warnings;
        string path = Path.Combine(projectDir, "src", "controls_data.c");
        string code = Generate(f);
        bool write = !File.Exists(path) || File.ReadAllText(path) != code;
        if (write)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, code);
        }
        return new ControlsBuildResult(problems, warnings, write);
    }
}
