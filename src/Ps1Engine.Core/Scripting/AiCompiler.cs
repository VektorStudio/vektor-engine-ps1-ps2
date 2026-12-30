using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.Scripting;

/// <summary>Instruções do bytecode da IA (o número é o mesmo do ai_vm.c).</summary>
public enum AiOp : byte
{
    Fim = 0,
    Push = 1,      // i32
    Load = 2,      // u8 variável
    Store = 3,     // u8 variável
    Add = 4,
    Sub = 5,
    Mul = 6,
    Div = 7,
    Neg = 8,
    Lt = 9,
    Le = 10,
    Gt = 11,
    Ge = 12,
    Eq = 13,
    Ne = 14,
    And = 15,
    Or = 16,
    Not = 17,
    Jz = 18,       // u16
    Jmp = 19,      // u16
    Call = 20,     // u8 função
    Act = 21,      // u8 ação
    Goto = 22,     // u8 estado
    Mod = 23,
}

/// <summary>Funções que a IA lê (o número é o mesmo do ai_vm.c). Aridade em <see cref="AiCompiler.Funcs"/>.</summary>
public enum AiFunc : byte
{
    Distancia = 0, Angulo = 1, Ve = 2, Vida = 3, VidaMax = 4, VidaJogador = 5, Tempo = 6, Aleatorio = 7,
    Alcance = 8, Visao = 9, AnimacaoAcabou = 10, Abs = 11, Min = 12, Max = 13, Lanterna = 14,
    // Bloco 4 (29/10): os sensores novos
    Ouviu = 15, DeCostas = 16, Alerta = 17, Aliados = 18, Cobertura = 19,
    // E3 (04/12): o diretor de combate (a vaga de ataque)
    Vaga = 20,
}

/// <summary>Ações (o número é o mesmo do ai_vm.c).</summary>
public enum AiAct : byte
{
    Parar = 0, AndarParaJogador = 1, FugirDoJogador = 2, AndarFrente = 3, OlharParaJogador = 4, Girar = 5,
    Atacar = 6, Animar = 7, Som = 8, Emitir = 9, Agarrar = 10, Arremessar = 11,
    // Bloco 4 (29/10): avisar os outros, o tiro de longe, a cobertura e seguir o jogador pela porta
    Alertar = 12, Atirar = 13, IrParaCobertura = 14, PerseguirEntreSalas = 15,
    // E3 (04/12): as vagas de ataque da sala e o rodear de quem espera
    VagasAtaque = 16, RodearJogador = 17,
}

/// <summary>Um programa de IA compilado: de qual personagem, o bytecode, onde cada estado começa, variáveis e textos.</summary>
public sealed record AiProgram(string Character, byte[] Code, List<string> States, List<int> StateOffsets, List<string> Vars,
    List<int> VarInit, List<string> Strings, List<string> Errors, string File = "")
{
    public bool Ok => Errors.Count == 0;
}

/// <summary>O que o inimigo sente neste instante (o jogo preenche; o Studio simula). Distâncias em unidades (1 m = 1024).</summary>
public struct AiSense
{
    public int Dist { get; set; }
    public int Angle { get; set; }
    public int Visible { get; set; }
    public int Health { get; set; }
    public int HealthMax { get; set; }
    public int PlayerHealth { get; set; }
    public int StateMs { get; set; }
    public int AnimDone { get; set; }
    public int AttackRange { get; set; }
    public int SightRange { get; set; }

    /// <summary>27/10: a lanterna do jogador acesa (1) ou apagada (0) (a função <c>lanterna</c>).</summary>
    public int Flashlight { get; set; }

    /// <summary>Bloco 4: o barulho do jogador que chegou (0 nada, 1 passos, 2 tiro) — a função <c>ouviu</c>.</summary>
    public int Heard { get; set; }

    /// <summary>Bloco 4: o jogador de costas para este inimigo (1) — <c>de_costas</c>.</summary>
    public int Back { get; set; }

    /// <summary>Bloco 4: um aliado da sala alertou há menos de 10 s (1) — <c>alerta</c>.</summary>
    public int Alert { get; set; }

    /// <summary>Bloco 4: quantos outros inimigos vivos na sala — <c>aliados</c>.</summary>
    public int Allies { get; set; }

    /// <summary>Bloco 4: a distância até a cobertura mais perto (a caixa sólida da sala), -1 sem nenhuma — <c>cobertura</c>.</summary>
    public int Cover { get; set; }

    /// <summary>E3: este inimigo tem a vaga de ataque (1); sem <c>vagas_ataque</c> na sala, sempre 1 — a função <c>vaga</c>.</summary>
    public int Slot { get; set; }
}

/// <summary>O que a IA decidiu neste quadro.</summary>
public struct AiIntent
{
    public int Move { get; set; }    // 0 parado, 1 para o jogador, 2 fugindo, 3 para a frente
    public int Run { get; set; }     // 1 = correndo
    public int Look { get; set; }    // 1 = virar para o jogador
    public int Attack { get; set; }  // 1 = atacar (se estiver no alcance e sem recarga)
    public int Turn { get; set; }    // graus por segundo (girar)
    public int Anim { get; set; }    // texto do clipe, -1 = o da ação
    public int Sound { get; set; }   // texto do som, -1 = nenhum
    public int Signal { get; set; }  // emitir N (0 = nenhum)
    public int Overrun { get; set; } // passou do limite de instruções
    public int Alert { get; set; }   // Bloco 4: 1 = alertar os aliados da sala
    public int Stalk { get; set; }   // Bloco 4: 1 = seguir o jogador pela porta (o perseguidor)
    public int Slots { get; set; }   // E3: vagas_ataque N (0 = não mudou)
}

/// <summary>Memória de um inimigo: estado atual, variáveis e o sorteio.</summary>
public sealed class AiMemory
{
    public int State { get; set; }

    public bool Changed { get; set; }

    public IList<int> Vars { get; } = new int[AiCompiler.MaxVars];

    public uint Rand { get; set; } = 12345;
}

/// <summary>
/// Linguagem de IA dos personagens (arquivos <c>ia/*.ps1ia</c>): máquina de estados com expressões inteiras em ponto
/// fixo (1 m = 1024, tempo em ms, ângulos em graus), compilada para o bytecode da VM do PS1 (ai_vm.c). A mesma VM existe
/// aqui (<see cref="Tick"/>) para o Studio simular e para o jogo conferir que interpreta igual (AIVMTEST).
/// <code>
/// personagem "Cão monstro"
/// var raiva = 0
/// estado vigiar
///   se distancia &lt; visao ou ve
///     ir perseguir
///   fim
///   girar 20
/// estado perseguir
///   andar_para_jogador correndo
///   se distancia &lt; alcance
///     atacar
///   fim
/// </code>
/// Ver docs/IA_DOS_PERSONAGENS.md.
/// </summary>
public static class AiCompiler
{
    public const string Folder = "ia";
    public const string Extension = ".ps1ia";
    public const int MaxVars = 8, MaxStates = 16, MaxStrings = 32, MaxCode = 8192, MaxStack = 16, MaxOps = 256;

    internal static readonly Dictionary<string, (AiFunc F, int Args)> Funcs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["distancia"] = (AiFunc.Distancia, 0), ["angulo"] = (AiFunc.Angulo, 0), ["ve"] = (AiFunc.Ve, 0), ["vida"] = (AiFunc.Vida, 0),
        ["vida_max"] = (AiFunc.VidaMax, 0), ["vida_jogador"] = (AiFunc.VidaJogador, 0), ["tempo"] = (AiFunc.Tempo, 0),
        ["aleatorio"] = (AiFunc.Aleatorio, 1), ["alcance"] = (AiFunc.Alcance, 0), ["visao"] = (AiFunc.Visao, 0),
        ["animacao_acabou"] = (AiFunc.AnimacaoAcabou, 0), ["abs"] = (AiFunc.Abs, 1), ["min"] = (AiFunc.Min, 2), ["max"] = (AiFunc.Max, 2),
        ["lanterna"] = (AiFunc.Lanterna, 0),
        ["ouviu"] = (AiFunc.Ouviu, 0), ["de_costas"] = (AiFunc.DeCostas, 0), ["alerta"] = (AiFunc.Alerta, 0),
        ["aliados"] = (AiFunc.Aliados, 0), ["cobertura"] = (AiFunc.Cobertura, 0),
        ["vaga"] = (AiFunc.Vaga, 0),
    };

    private static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "personagem", "var", "estado", "se", "senao", "fim", "ir", "e", "ou", "nao", "verdadeiro", "falso", "jogador", "correndo",
        "parar", "atacar", "olhar_para_jogador", "andar_para_jogador", "fugir_do_jogador", "andar_frente", "girar", "animar", "som", "emitir",
        "agarrar", "arremessar", "alertar", "atirar", "ir_para_cobertura", "perseguir_entre_salas", "vagas_ataque", "rodear_jogador",
    };

    // ------------------------------------------------------------------ palavras

    private enum T { Num, Word, Str, Op, End }

    private readonly record struct Tok(T Kind, string Text, int Value);

    /// <summary>Divide a linha (sem o comentário). Números com unidade viram inteiros: m → ×1024, cm, s → ms, ms, ° e graus.</summary>
    private static List<Tok> Lex(string line, List<string> errs)
    {
        var t = new List<Tok>();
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
                if (j < 0)
                {
                    errs.Add("texto sem as aspas do fim");
                    break;
                }
                t.Add(new Tok(T.Str, line[(i + 1)..j], 0));
                i = j + 1;
                continue;
            }
            if (char.IsDigit(c))
            {
                int k = i;
                while (k < line.Length && (char.IsDigit(line[k]) || (line[k] == '.' && k + 1 < line.Length && char.IsDigit(line[k + 1])))) k++;
                // vírgula decimal (1,5m) só colada a uma unidade; fora disso a vírgula separa os valores de min(7,9)
                if (k + 1 < line.Length && line[k] == ',' && char.IsDigit(line[k + 1]))
                {
                    int e = k + 1;
                    while (e < line.Length && char.IsDigit(line[e])) e++;
                    if (e < line.Length && (char.IsLetter(line[e]) || line[e] == '°')) k = e;
                }
                string num = line[i..k].Replace(',', '.');
                int u = k;
                while (u < line.Length && (char.IsLetter(line[u]) || line[u] == '°')) u++;
                string unit = line[k..u].ToLowerInvariant();
                if (!decimal.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal d))
                {
                    errs.Add($"número inválido '{num}'");
                    d = 0;
                }
                decimal scale = unit switch { "" => 1, "m" => 1024, "cm" => 1024m / 100, "s" => 1000, "ms" => 1, "°" or "graus" or "grau" => 1, _ => -1 };
                if (scale < 0)
                {
                    errs.Add($"unidade desconhecida '{unit}' (use m, cm, s, ms ou °)");
                    scale = 1;
                }
                decimal v = d * scale;
                if (v != decimal.Truncate(v) && unit.Length == 0) errs.Add($"'{num}' tem vírgula: use uma unidade (1.5m, 0.5s)");
                if (Math.Abs(v) > int.MaxValue / 2) errs.Add($"'{num}{unit}' é grande demais");
                t.Add(new Tok(T.Num, line[i..u], (int)Math.Round(v, MidpointRounding.AwayFromZero)));
                i = u;
                continue;
            }
            if (char.IsLetter(c) || c == '_')
            {
                int k = i;
                while (k < line.Length && (char.IsLetterOrDigit(line[k]) || line[k] == '_')) k++;
                t.Add(new Tok(T.Word, line[i..k].ToLowerInvariant(), 0));
                i = k;
                continue;
            }
            string two = i + 1 < line.Length ? line.Substring(i, 2) : "";
            if (two is "<=" or ">=" or "==" or "!=")
            {
                t.Add(new Tok(T.Op, two, 0));
                i += 2;
                continue;
            }
            if ("<>+-*/%()=,".Contains(c, StringComparison.Ordinal))
            {
                t.Add(new Tok(T.Op, c.ToString(), 0));
                i++;
                continue;
            }
            errs.Add($"símbolo desconhecido '{c}'");
            i++;
        }
        t.Add(new Tok(T.End, "", 0));
        return t;
    }

    // ------------------------------------------------------------------ compilação

    public static AiProgram Compile(string source, string file = "")
    {
        ArgumentNullException.ThrowIfNull(source);
        var code = new List<byte>();
        var states = new List<string>();
        var stateOffsets = new List<int>();
        var vars = new List<string>();
        var varInit = new List<int>();
        var strings = new List<string>();
        var errors = new List<string>();
        var gotoPatches = new List<(int At, string Name, int Line)>();
        var blocks = new Stack<(int JzAt, int JmpAt, int Line)>();
        string character = "";
        int lineNo = 0;
        bool inState = false;

        void Err(string m) => errors.Add(string.Create(CultureInfo.InvariantCulture, $"linha {lineNo}: {m}"));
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
            if (strings.Count >= MaxStrings) Err($"mais de {MaxStrings} textos (clipes e sons)");
            strings.Add(s);
            return strings.Count - 1;
        }
        void CloseState()
        {
            if (!inState) return;
            while (blocks.Count > 0)
            {
                var b = blocks.Pop();
                errors.Add(string.Create(CultureInfo.InvariantCulture, $"linha {b.Line}: 'se' sem 'fim'"));
            }
            U8((int)AiOp.Fim);
        }

        foreach (string raw in source.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            lineNo++;
            var lexErr = new List<string>();
            List<Tok> tk = Lex(raw, lexErr);
            foreach (string e in lexErr) Err(e);
            if (tk[0].Kind == T.End) continue;
            int p = 0;
            Tok Next() => tk[Math.Min(p++, tk.Count - 1)];
            Tok Peek() => tk[Math.Min(p, tk.Count - 1)];
            bool At(string w) => Peek().Kind is T.Word or T.Op && Peek().Text == w;

            // ---- expressões (precedência: ou < e < nao < comparação < + - < * / % < unário)
            void Expr() => OrE();
            void OrE()
            {
                AndE();
                while (At("ou"))
                {
                    p++;
                    AndE();
                    U8((int)AiOp.Or);
                }
            }
            void AndE()
            {
                NotE();
                while (At("e"))
                {
                    p++;
                    NotE();
                    U8((int)AiOp.And);
                }
            }
            void NotE()
            {
                if (At("nao"))
                {
                    p++;
                    NotE();
                    U8((int)AiOp.Not);
                    return;
                }
                Cmp();
            }
            void Cmp()
            {
                Sum();
                string op = Peek().Kind == T.Op ? Peek().Text : "";
                AiOp? o = op switch { "<" => AiOp.Lt, "<=" => AiOp.Le, ">" => AiOp.Gt, ">=" => AiOp.Ge, "==" or "=" => AiOp.Eq, "!=" => AiOp.Ne, _ => null };
                if (o is { } oo)
                {
                    p++;
                    Sum();
                    U8((int)oo);
                }
            }
            void Sum()
            {
                Prod();
                while (At("+") || At("-"))
                {
                    bool add = Next().Text == "+";
                    Prod();
                    U8((int)(add ? AiOp.Add : AiOp.Sub));
                }
            }
            void Prod()
            {
                Unary();
                while (At("*") || At("/") || At("%"))
                {
                    string o = Next().Text;
                    Unary();
                    U8((int)(o == "*" ? AiOp.Mul : o == "/" ? AiOp.Div : AiOp.Mod));
                }
            }
            void Unary()
            {
                if (At("-"))
                {
                    p++;
                    Unary();
                    U8((int)AiOp.Neg);
                    return;
                }
                Primary();
            }
            void Primary()
            {
                Tok t = Next();
                if (t.Kind == T.Num)
                {
                    U8((int)AiOp.Push);
                    I32(t.Value);
                    return;
                }
                if (t.Kind == T.Op && t.Text == "(")
                {
                    Expr();
                    if (!At(")")) Err("falta ')'");
                    else p++;
                    return;
                }
                if (t.Kind == T.Word)
                {
                    if (t.Text is "verdadeiro" or "falso")
                    {
                        U8((int)AiOp.Push);
                        I32(t.Text == "verdadeiro" ? 1 : 0);
                        return;
                    }
                    if (Funcs.TryGetValue(t.Text, out var f))
                    {
                        int n = 0;
                        if (At("("))
                        {
                            p++;
                            if (At("jogador")) p++; // distancia(jogador): o alvo é sempre o jogador
                            else if (!At(")"))
                            {
                                Expr();
                                n++;
                                while (At(","))
                                {
                                    p++;
                                    Expr();
                                    n++;
                                }
                            }
                            if (!At(")")) Err($"falta ')' em {t.Text}");
                            else p++;
                        }
                        if (n != f.Args) Err($"{t.Text} recebe {f.Args} valor(es), veio {n}");
                        U8((int)AiOp.Call);
                        U8((int)f.F);
                        return;
                    }
                    int v = vars.IndexOf(t.Text);
                    if (v >= 0)
                    {
                        U8((int)AiOp.Load);
                        U8(v);
                        return;
                    }
                    Err($"'{t.Text}' não é variável nem função (veja a lista no manual)");
                    U8((int)AiOp.Push);
                    I32(0);
                    return;
                }
                Err(t.Kind == T.End ? "expressão incompleta" : $"'{t.Text}' fora de lugar");
                U8((int)AiOp.Push);
                I32(0);
            }
            void EndOfLine()
            {
                if (Peek().Kind != T.End) Err($"sobrou '{Peek().Text}' no fim da linha");
            }
            bool Running()
            {
                if (At("correndo"))
                {
                    p++;
                    return true;
                }
                return false;
            }
            void Act(AiAct a)
            {
                U8((int)AiOp.Act);
                U8((int)a);
            }

            Tok first = Next();
            string w = first.Kind == T.Word ? first.Text : "";
            if (w == "personagem")
            {
                Tok n = Next();
                if (n.Kind != T.Str || n.Text.Trim().Length == 0) Err("personagem \"Nome\" (o nome do personagem, entre aspas)");
                else if (character.Length > 0) Err("'personagem' duas vezes");
                else character = n.Text.Trim();
                EndOfLine();
                continue;
            }
            if (w == "var")
            {
                Tok n = Next();
                if (inState) Err("'var' vem antes do primeiro 'estado'");
                if (n.Kind != T.Word || Keywords.Contains(n.Text) || Funcs.ContainsKey(n.Text)) Err("var nome = valor (nome livre, sem acento)");
                else if (vars.Contains(n.Text)) Err($"variável '{n.Text}' duas vezes");
                else if (vars.Count >= MaxVars) Err($"no máximo {MaxVars} variáveis");
                else
                {
                    int init = 0;
                    if (At("="))
                    {
                        p++;
                        bool neg = At("-");
                        if (neg) p++;
                        Tok v = Next();
                        if (v.Kind != T.Num) Err("o valor inicial é um número (ex.: var raiva = 0)");
                        else init = neg ? -v.Value : v.Value;
                    }
                    vars.Add(n.Text);
                    varInit.Add(init);
                }
                EndOfLine();
                continue;
            }
            if (w == "estado")
            {
                Tok n = Next();
                CloseState();
                if (n.Kind != T.Word || Keywords.Contains(n.Text)) Err("estado nome (ex.: estado vigiar)");
                else if (states.Contains(n.Text)) Err($"estado '{n.Text}' duas vezes");
                else if (states.Count >= MaxStates) Err($"no máximo {MaxStates} estados");
                else
                {
                    states.Add(n.Text);
                    stateOffsets.Add(code.Count);
                }
                inState = true;
                EndOfLine();
                continue;
            }
            if (!inState)
            {
                Err("comando antes do primeiro 'estado'");
                continue;
            }
            switch (w)
            {
                case "se":
                    Expr();
                    U8((int)AiOp.Jz);
                    blocks.Push((code.Count, -1, lineNo));
                    U16(0);
                    EndOfLine();
                    break;
                case "senao":
                    if (blocks.Count == 0 || blocks.Peek().JmpAt >= 0)
                    {
                        Err("'senao' sem 'se'");
                        break;
                    }
                    {
                        var b = blocks.Pop();
                        U8((int)AiOp.Jmp);
                        int jmp = code.Count;
                        U16(0);
                        Patch(b.JzAt, code.Count);
                        blocks.Push((b.JzAt, jmp, b.Line));
                    }
                    EndOfLine();
                    break;
                case "fim":
                    if (blocks.Count == 0)
                    {
                        Err("'fim' sem 'se'");
                        break;
                    }
                    {
                        var b = blocks.Pop();
                        if (b.JmpAt >= 0) Patch(b.JmpAt, code.Count);
                        else Patch(b.JzAt, code.Count);
                    }
                    EndOfLine();
                    break;
                case "ir":
                    {
                        Tok n = Next();
                        if (n.Kind != T.Word) Err("ir nome_do_estado");
                        U8((int)AiOp.Goto);
                        gotoPatches.Add((code.Count, n.Text, lineNo));
                        U8(0);
                        EndOfLine();
                    }
                    break;
                case "parar": Act(AiAct.Parar); EndOfLine(); break;
                case "atacar": Act(AiAct.Atacar); EndOfLine(); break;
                case "agarrar": Act(AiAct.Agarrar); EndOfLine(); break; // Bloco 2 (29/10): o golpe vira o agarrão
                case "arremessar": Act(AiAct.Arremessar); EndOfLine(); break;
                case "alertar": Act(AiAct.Alertar); EndOfLine(); break; // Bloco 4 (29/10)
                case "atirar": Act(AiAct.Atirar); EndOfLine(); break;
                case "perseguir_entre_salas": Act(AiAct.PerseguirEntreSalas); EndOfLine(); break;
                case "ir_para_cobertura":
                    U8((int)AiOp.Push);
                    I32(Running() ? 1 : 0);
                    Act(AiAct.IrParaCobertura);
                    EndOfLine();
                    break;
                case "olhar_para_jogador": Act(AiAct.OlharParaJogador); EndOfLine(); break;
                case "andar_para_jogador":
                case "fugir_do_jogador":
                case "andar_frente":
                    U8((int)AiOp.Push);
                    I32(Running() ? 1 : 0);
                    Act(w == "andar_para_jogador" ? AiAct.AndarParaJogador : w == "fugir_do_jogador" ? AiAct.FugirDoJogador : AiAct.AndarFrente);
                    EndOfLine();
                    break;
                case "rodear_jogador": // E3: quem espera a vaga rodeia o jogador entre 2,5 e 4 m
                    U8((int)AiOp.Push);
                    I32(Running() ? 1 : 0);
                    Act(AiAct.RodearJogador);
                    EndOfLine();
                    break;
                case "vagas_ataque": // E3: no máximo N inimigos atacando de perto na sala
                    Expr();
                    Act(AiAct.VagasAtaque);
                    EndOfLine();
                    break;
                case "girar":
                    Expr();
                    Act(AiAct.Girar);
                    EndOfLine();
                    break;
                case "emitir":
                    Expr();
                    Act(AiAct.Emitir);
                    EndOfLine();
                    break;
                case "animar":
                case "som":
                    {
                        Tok n = Next();
                        if (n.Kind is not (T.Str or T.Word) || n.Text.Length == 0) Err($"{w} \"nome\"");
                        U8((int)AiOp.Push);
                        I32(Str(w == "som" ? n.Text.ToUpperInvariant() : n.Text));
                        Act(w == "som" ? AiAct.Som : AiAct.Animar);
                        EndOfLine();
                    }
                    break;
                default:
                    if (first.Kind == T.Word && vars.IndexOf(w) is var vi && vi >= 0 && At("="))
                    {
                        p++;
                        Expr();
                        U8((int)AiOp.Store);
                        U8(vi);
                        EndOfLine();
                    }
                    else
                    {
                        Err(first.Kind == T.Word && At("=") ? $"variável '{w}' não declarada (use 'var {w} = 0' no começo)" : $"comando desconhecido '{first.Text}'");
                    }
                    break;
            }
        }
        CloseState();
        foreach (var (at, name, line) in gotoPatches)
        {
            int s = states.IndexOf(name);
            if (s < 0) errors.Add(string.Create(CultureInfo.InvariantCulture, $"linha {line}: o estado '{name}' não existe"));
            else code[at] = (byte)s;
        }
        if (character.Length == 0 && source.Trim().Length > 0) errors.Add("falta a linha personagem \"Nome\" (de quem é esta IA)");
        if (states.Count == 0 && source.Trim().Length > 0) errors.Add("nenhum 'estado' (a IA começa no primeiro)");
        if (code.Count > MaxCode) errors.Add($"bytecode com {code.Count} bytes (máximo {MaxCode})");
        return new AiProgram(character, [.. code], states, stateOffsets, vars, varInit, strings, errors, file);
    }

    // ------------------------------------------------------------------ VM de referência (igual ao ai_vm.c)

    /// <summary>Um quadro da IA: roda o estado atual do começo até o fim (ou até um 'ir'). Devolve as instruções executadas.</summary>
    public static int Tick(AiProgram prog, AiMemory mem, in AiSense s, out AiIntent it)
    {
        ArgumentNullException.ThrowIfNull(prog);
        ArgumentNullException.ThrowIfNull(mem);
        it = new AiIntent { Anim = -1, Sound = -1 };
        mem.Changed = false;
        if (prog.StateOffsets.Count == 0) return 0;
        if (mem.State < 0 || mem.State >= prog.StateOffsets.Count) mem.State = 0;
        byte[] c = prog.Code;
        int pc = prog.StateOffsets[mem.State], sp = 0, ops = 0;
        var st = new int[MaxStack];
        int Pop() => sp > 0 ? st[--sp] : 0;
        void Push(int v)
        {
            if (sp < MaxStack) st[sp++] = v;
        }
        unchecked
        {
            while (pc < c.Length)
            {
                if (++ops > MaxOps)
                {
                    it.Overrun = 1;
                    break;
                }
                var op = (AiOp)c[pc++];
                switch (op)
                {
                    case AiOp.Fim: return ops;
                    case AiOp.Push: Push(c[pc] | c[pc + 1] << 8 | c[pc + 2] << 16 | c[pc + 3] << 24); pc += 4; break;
                    case AiOp.Load: Push(mem.Vars[c[pc++] & 7]); break;
                    case AiOp.Store: mem.Vars[c[pc++] & 7] = Pop(); break;
                    case AiOp.Add: { int b = Pop(), a = Pop(); Push(a + b); } break;
                    case AiOp.Sub: { int b = Pop(), a = Pop(); Push(a - b); } break;
                    case AiOp.Mul: { int b = Pop(), a = Pop(); Push((int)((uint)a * (uint)b)); } break;
                    case AiOp.Div: { int b = Pop(), a = Pop(); Push(b == 0 || (a == int.MinValue && b == -1) ? 0 : a / b); } break;
                    case AiOp.Mod: { int b = Pop(), a = Pop(); Push(b == 0 || (a == int.MinValue && b == -1) ? 0 : a % b); } break;
                    case AiOp.Neg: Push(-Pop()); break;
                    case AiOp.Lt: { int b = Pop(), a = Pop(); Push(a < b ? 1 : 0); } break;
                    case AiOp.Le: { int b = Pop(), a = Pop(); Push(a <= b ? 1 : 0); } break;
                    case AiOp.Gt: { int b = Pop(), a = Pop(); Push(a > b ? 1 : 0); } break;
                    case AiOp.Ge: { int b = Pop(), a = Pop(); Push(a >= b ? 1 : 0); } break;
                    case AiOp.Eq: { int b = Pop(), a = Pop(); Push(a == b ? 1 : 0); } break;
                    case AiOp.Ne: { int b = Pop(), a = Pop(); Push(a != b ? 1 : 0); } break;
                    case AiOp.And: { int b = Pop(), a = Pop(); Push(a != 0 && b != 0 ? 1 : 0); } break;
                    case AiOp.Or: { int b = Pop(), a = Pop(); Push(a != 0 || b != 0 ? 1 : 0); } break;
                    case AiOp.Not: Push(Pop() == 0 ? 1 : 0); break;
                    case AiOp.Jz: { int t = c[pc] | c[pc + 1] << 8; pc += 2; if (Pop() == 0) pc = t; } break;
                    case AiOp.Jmp: pc = c[pc] | c[pc + 1] << 8; break;
                    case AiOp.Call: Push(Call((AiFunc)c[pc++], s, mem, Pop)); break;
                    case AiOp.Act: Act((AiAct)c[pc++], ref it, Pop); break;
                    case AiOp.Goto:
                        mem.State = c[pc];
                        mem.Changed = true;
                        return ops;
                    default: return ops; // byte inválido: para (o compilador nunca gera)
                }
            }
        }
        return ops;
    }

    private static int Call(AiFunc f, in AiSense s, AiMemory m, Func<int> pop)
    {
        switch (f)
        {
            case AiFunc.Distancia: return s.Dist;
            case AiFunc.Angulo: return s.Angle;
            case AiFunc.Ve: return s.Visible;
            case AiFunc.Vida: return s.Health;
            case AiFunc.VidaMax: return s.HealthMax;
            case AiFunc.VidaJogador: return s.PlayerHealth;
            case AiFunc.Tempo: return s.StateMs;
            case AiFunc.Alcance: return s.AttackRange;
            case AiFunc.Visao: return s.SightRange;
            case AiFunc.AnimacaoAcabou: return s.AnimDone;
            case AiFunc.Lanterna: return s.Flashlight;
            case AiFunc.Ouviu: return s.Heard;
            case AiFunc.DeCostas: return s.Back;
            case AiFunc.Alerta: return s.Alert;
            case AiFunc.Aliados: return s.Allies;
            case AiFunc.Cobertura: return s.Cover;
            case AiFunc.Vaga: return s.Slot;
            case AiFunc.Aleatorio:
                {
                    int n = pop();
                    unchecked
                    {
                        m.Rand = m.Rand * 1103515245u + 12345u;
                    }
                    return n <= 0 ? 0 : (int)((m.Rand >> 16) % (uint)n);
                }
            case AiFunc.Abs: { int v = pop(); return v < 0 ? -v : v; }
            case AiFunc.Min: { int b = pop(), a = pop(); return a < b ? a : b; }
            case AiFunc.Max: { int b = pop(), a = pop(); return a > b ? a : b; }
            default: return 0;
        }
    }

    private static void Act(AiAct a, ref AiIntent it, Func<int> pop)
    {
        switch (a)
        {
            case AiAct.Parar: it.Move = 0; it.Turn = 0; break;
            case AiAct.AndarParaJogador: it.Run = pop() != 0 ? 1 : 0; it.Move = 1; break;
            case AiAct.FugirDoJogador: it.Run = pop() != 0 ? 1 : 0; it.Move = 2; break;
            case AiAct.AndarFrente: it.Run = pop() != 0 ? 1 : 0; it.Move = 3; break;
            case AiAct.OlharParaJogador: it.Look = 1; break;
            case AiAct.Girar: it.Turn = pop(); break;
            case AiAct.Atacar: it.Attack = 1; break;
            case AiAct.Agarrar: it.Attack = 2; break;
            case AiAct.Arremessar: it.Attack = 3; break;
            case AiAct.Animar: it.Anim = pop(); break;
            case AiAct.Som: it.Sound = pop(); break;
            case AiAct.Emitir: it.Signal = pop(); break;
            case AiAct.Alertar: it.Alert = 1; break;
            case AiAct.Atirar: it.Attack = 4; break;
            case AiAct.IrParaCobertura: it.Run = pop() != 0 ? 1 : 0; it.Move = 4; break;
            case AiAct.PerseguirEntreSalas: it.Stalk = 1; break;
            case AiAct.VagasAtaque: it.Slots = pop(); break;
            case AiAct.RodearJogador: it.Run = pop() != 0 ? 1 : 0; it.Move = 5; break;
        }
    }

    // ------------------------------------------------------------------ projeto e C

    public static string PathFor(string projectDir, string character)
    {
        string iso = Assets.AssetCdStager.ToIsoBase(character).ToLowerInvariant();
        return Path.Combine(projectDir, Folder, (iso.Length == 0 ? "personagem" : iso) + Extension);
    }

    /// <summary>
    /// Personagens do projeto (characters/ e os inimigos das cenas das salas), sem repetir, na ordem do build. Arquivo
    /// ilegível vai para <paramref name="problems"/> (o build do mundo e dos personagens também acusa).
    /// </summary>
    public static List<string> CharacterNames(string projectDir, List<string>? problems = null)
    {
        var names = new List<string>();
        string dir = Path.Combine(projectDir, World.CharacterBuilder.Folder);
        if (Directory.Exists(dir))
        {
            foreach (string f in Directory.EnumerateFiles(dir, "*" + World.CharacterBuilder.Extension).OrderBy(x => x, StringComparer.Ordinal))
            {
                try
                {
                    string n = World.CharacterBuilder.Load(f).Root.Name;
                    if (!names.Contains(n)) names.Add(n);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
                {
                    problems?.Add($"{Path.GetFileName(f)}: {ex.Message}");
                }
            }
        }
        if (World.WorldFile.TryLoadQuiet(projectDir, problems ?? []) is { } world)
        {
            foreach (World.WorldRoomDef room in world.Rooms)
            {
                string scene = Path.Combine(projectDir, room.Scene.Length > 0 ? room.Scene : World.WorldRoomDef.DefaultScenePath(room.Id));
                if (!File.Exists(scene)) continue;
                try
                {
                    foreach (Scene.SceneObject o in Scene.SceneFile.Load(scene).Where(o => o.Clips != null && o.Profile is { Role: Scene.CharacterRole.Inimigo }))
                    {
                        if (!names.Contains(o.Name)) names.Add(o.Name);
                    }
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
                {
                    problems?.Add($"{room.Scene}: {ex.Message}");
                }
            }
        }
        return names;
    }

    /// <summary>Um ponto de partida: a IA de sempre (vigiar, perseguir, atacar) escrita na linguagem, para editar.</summary>
    public static string Template(string character) => $$"""
# IA de {{character}} (a mesma de sempre, em script: mude à vontade)
personagem "{{character}}"
var raiva = 0

estado vigiar
  parar
  se ve ou distancia < 3m          # vê de frente, ou ouve de perto
    ir perseguir
  fim

estado perseguir
  se distancia <= alcance
    atacar
  senao
    se distancia > alcance * 3
      andar_para_jogador correndo
    senao
      andar_para_jogador
    fim
  fim
  se distancia > visao * 2 e tempo > 2s
    ir vigiar                       # perdeu o jogador de vista
  fim

""";

    /// <summary>Compila todos os ia/*.ps1ia do projeto.</summary>
    public static List<AiProgram> CompileProject(string projectDir)
    {
        var list = new List<AiProgram>();
        string dir = Path.Combine(projectDir, Folder);
        if (!Directory.Exists(dir)) return list;
        foreach (string f in Directory.EnumerateFiles(dir, "*" + Extension).OrderBy(x => x, StringComparer.Ordinal))
        {
            AiProgram p = Compile(File.ReadAllText(f), Path.GetFileName(f));
            if (list.Any(o => o.Character == p.Character && p.Character.Length > 0))
            {
                p.Errors.Add($"o personagem \"{p.Character}\" já tem IA em outro arquivo");
            }
            list.Add(p);
        }
        return list;
    }

    /// <summary>Grava src/ai_data.c. Erros vêm com o nome do arquivo e a linha; com erro não grava.</summary>
    public static List<string> BuildProject(string projectDir)
    {
        List<AiProgram> progs = CompileProject(projectDir);
        var errors = progs.SelectMany(p => p.Errors.Select(e => $"{p.File}: {e}")).ToList();
        List<string> names = progs.Count > 0 ? CharacterNames(projectDir, errors) : [];
        foreach (AiProgram p in progs.Where(p => p.Ok && !names.Contains(p.Character)))
        {
            errors.Add($"{p.File}: o personagem \"{p.Character}\" não existe no projeto (characters/ ou inimigos das salas)");
        }
        if (errors.Count > 0) return errors;
        string path = Path.Combine(projectDir, "src", "ai_data.c");
        string text = Codegen(progs);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path) || File.ReadAllText(path) != text) File.WriteAllText(path, text);
        return errors;
    }

    /// <summary>
    /// Sensações do autoteste (AIVMTEST): o jogador se aproxima de 20 m até 0,5 m e volta, dá a volta no inimigo, aparece
    /// e some da vista, a vida cai. O jogo roda o mesmo bytecode com elas e compara com <see cref="Tick"/>.
    /// </summary>
    public static AiSense[] CheckSenses(int count = 48)
    {
        var s = new AiSense[count];
        for (int i = 0; i < count; i++)
        {
            int half = count / 2;
            int k = i < half ? i : count - 1 - i;
            s[i] = new AiSense
            {
                Dist = 20480 - k * (20480 - 512) / Math.Max(1, half - 1),
                Angle = (i * 37) % 361 - 180,
                Visible = (i / 5) % 2 == 0 ? 1 : 0,
                Health = Math.Max(0, 100 - i * 3),
                HealthMax = 100,
                PlayerHealth = 100 - i,
                AnimDone = i % 3 == 0 ? 1 : 0,
                AttackRange = 1229,
                SightRange = 8192,
                Flashlight = (i / 3) % 2,
                Heard = i % 7 == 0 ? 2 : i % 4 == 0 ? 1 : 0,
                Back = (i / 4) % 2,
                Alert = i >= half ? 1 : 0,
                Allies = i % 3,
                Cover = i % 5 == 0 ? -1 : 1024 + i * 64,
                Slot = (i / 6) % 2 == 0 ? 1 : 0,
            };
        }
        return s;
    }

    /// <summary>Roda o roteiro de conferência no Studio (quadros de 100 ms; o tempo no estado zera ao trocar).</summary>
    public static List<(int State, AiIntent It)> RunCheck(AiProgram p, AiSense[] senses)
    {
        var mem = new AiMemory();
        for (int v = 0; v < p.VarInit.Count; v++) mem.Vars[v] = p.VarInit[v];
        var outp = new List<(int, AiIntent)>();
        int stateMs = 0;
        foreach (AiSense s0 in senses)
        {
            AiSense s = s0;
            s.StateMs = stateMs;
            Tick(p, mem, s, out AiIntent it);
            stateMs = mem.Changed ? 0 : stateMs + 100;
            outp.Add((mem.State, it));
        }
        return outp;
    }

    public static string Codegen(IReadOnlyList<AiProgram> progs)
    {
        ArgumentNullException.ThrowIfNull(progs);
        CultureInfo ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("/* Gerado pelo PS1 Engine Studio (AiCompiler) a partir de ia/<nome>.ps1ia. Não edite à mão. */\n");
        sb.Append("#include \"ai_vm.h\"\n\n");
        for (int i = 0; i < progs.Count; i++)
        {
            AiProgram p = progs[i];
            sb.Append(ci, $"/* {p.File}: IA de \"{p.Character.Replace("*/", "* /", StringComparison.Ordinal)}\" — estados: {string.Join(", ", p.States)} */\n");
            sb.Append(ci, $"static const uint8_t s_ai{i}_code[{Math.Max(1, p.Code.Length)}] = {{");
            for (int b = 0; b < p.Code.Length; b++) sb.Append(b % 24 == 0 ? "\n    " : " ").Append(ci, $"{p.Code[b]},");
            if (p.Code.Length == 0) sb.Append(" 0");
            sb.Append("\n};\n");
            sb.Append(ci, $"static const uint16_t s_ai{i}_states[{Math.Max(1, p.StateOffsets.Count)}] = {{ {(p.StateOffsets.Count > 0 ? string.Join(", ", p.StateOffsets) : "0")} }};\n");
            sb.Append(ci, $"static const int32_t s_ai{i}_vars[{MaxVars}] = {{ {string.Join(", ", Enumerable.Range(0, MaxVars).Select(v => v < p.VarInit.Count ? p.VarInit[v] : 0))} }};\n");
            sb.Append(ci, $"static const char *const s_ai{i}_strings[{Math.Max(1, p.Strings.Count)}] = {{ {(p.Strings.Count > 0 ? string.Join(", ", p.Strings.Select(x => $"\"{World.CText.Literal(x)}\"")) : "\"\"")} }};\n");
            sb.Append(ci, $"static const char *const s_ai{i}_names[{Math.Max(1, p.States.Count)}] = {{ {(p.States.Count > 0 ? string.Join(", ", p.States.Select(x => $"\"{World.CText.Literal(x)}\"")) : "\"\"")} }};\n\n");
        }
        sb.Append(ci, $"const AiProgram g_AiPrograms[{Math.Max(1, progs.Count)}] = {{\n");
        for (int i = 0; i < progs.Count; i++)
        {
            AiProgram p = progs[i];
            sb.Append(ci, $"    {{ \"{World.CText.Literal(p.Character)}\", s_ai{i}_code, {p.Code.Length}, s_ai{i}_states, {p.StateOffsets.Count}, s_ai{i}_vars, s_ai{i}_strings, {p.Strings.Count}, s_ai{i}_names }},\n");
        }
        if (progs.Count == 0) sb.Append("    { \"\", 0, 0, 0, 0, 0, 0, 0, 0 },\n");
        sb.Append("};\n");
        sb.Append(ci, $"const uint32_t g_AiProgramCount = {progs.Count};\n\n");
        // conferência: cada programa com o roteiro de sensações e o que o Studio decidiu em cada quadro
        AiSense[] senses = CheckSenses();
        sb.Append("/* AIVMTEST: sensações (dist, ângulo, vê, vida, vida máx, vida do jogador, -, acabou, alcance, visão, lanterna) e o esperado */\n");
        sb.Append(ci, $"const uint32_t g_AiCheckCount = {(progs.Count > 0 ? senses.Length : 0)};\n");
        sb.Append(ci, $"const AiSense g_AiCheckSense[{senses.Length}] = {{\n");
        foreach (AiSense s in senses)
        {
            sb.Append(ci, $"    {{ {s.Dist}, {s.Angle}, {s.Visible}, {s.Health}, {s.HealthMax}, {s.PlayerHealth}, 0, {s.AnimDone}, {s.AttackRange}, {s.SightRange}, {s.Flashlight}, {s.Heard}, {s.Back}, {s.Alert}, {s.Allies}, {s.Cover}, {s.Slot} }},\n");
        }
        sb.Append("};\n");
        // (DT-405, 22/10) o esperado de cada programa em sequência: o programa i começa em i * g_AiCheckCount (o 0 no
        // começo, como antes: as cópias velhas do main.c, que só olham o primeiro, continuam certas)
        var exp = progs.Count > 0 ? progs.SelectMany(pr => RunCheck(pr, senses)).ToList() : senses.Select(_ => (0, new AiIntent { Anim = -1, Sound = -1 })).ToList();
        sb.Append(ci, $"const AiCheckStep g_AiCheckExpect[{exp.Count}] = {{ /* estado, move, correr, olhar, atacar, girar, clipe, som, sinal, alertar, perseguir; um bloco por programa */\n");
        foreach (var (state, it) in exp)
        {
            sb.Append(ci, $"    {{ {state}, {it.Move}, {it.Run}, {it.Look}, {it.Attack}, {it.Turn}, {it.Anim}, {it.Sound}, {it.Signal}, {it.Alert}, {it.Stalk}, {it.Slots} }},\n");
        }
        sb.Append("};\n");
        return sb.ToString();
    }
}
