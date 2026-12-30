using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Fonts;
using Ps1Engine.Core.Scripting;

namespace Ps1Engine.Core.World;

/// <summary>Descrição e exemplo pronto de cada um dos 7 tipos de puzzle suportados pela engine do PS1.</summary>
public sealed record EnigmaModelo(
    int Tipo,
    string Id,
    string Rotulo,
    string Descricao,
    string FormatoDados,
    string ExemploTitulo,
    string ExemploDados,
    string ExemploDica);

/// <summary>
/// As ações do painel 🎯 Ação do objeto (07/11/2026 + expansão Falas & Puzzles). A mensagem, o item e a porta usam o
/// que o jogo já tem; cadeados, falas em cena/item e os 7 tipos de puzzle geram script no build (<see cref="GerarScript"/>).
/// </summary>
public static partial class AcoesObjeto
{
    /// <summary>A folga em volta do objeto (metros), para o jogador alcançar a área ao chegar perto.</summary>
    public const float Folga = 0.3f;

    /// <summary>Os 7 arquétipos de puzzle da engine PS1 (<c>enigma.h</c> / <c>enigma.c</c>).</summary>
    public static readonly IReadOnlyList<EnigmaModelo> EnigmaModelos =
    [
        new(0, "cofre", "Cofre rotativo",
            "Mostrador estilo Resident Evil / Silent Hill: gire alternando direita e esquerda.",
            "Números 0..39 separados por vírgula (ex: 5,12,3).",
            "COFRE DO ESCRITORIO", "5,12,3", "DIREITA 5, ESQ 12, DIR 3"),
        new(1, "tubos", "Circuito / Grade de tubos",
            "Conecte o canto superior esquerdo ao inferior direito girando os canos.",
            "W,H;linhas com | - L r 7 J T + . (até 6x6).",
            "CAIXA DE ENERGIA", "3,3;L-7;|+|;L-|", "GIRE AS CONEXOES ATE FECHAR O CIRCUITO"),
        new(2, "codigo", "Teclado / Senha numérica",
            "Digite o código secreto de 3 a 6 dígitos usando o controle.",
            "3 a 6 dígitos de 0 a 9 (ex: 4829).",
            "PAINEL DA PORTA", "4829", "HORARIO DA TORRE"),
        new(3, "sequencia", "Sequência de alavancas / estátuas",
            "Acione as alavancas ou estátuas na ordem correta (erro reinicia).",
            "Ordem 1-based de 3 a 6 números (ex: 3,1,4,2).",
            "ALAVANCAS DO ALTAR", "3,1,4,2", "DO MAIOR PARA O MENOR"),
        new(4, "deslizante", "Quebra-cabeça deslizante 3x3",
            "Ordene as 8 peças de 1 a 8 deixando o espaço vazio no fim.",
            "Permutação de 0..8 onde 0 é o vazio (ex: 123450786).",
            "QUADRO DESLIZANTE", "123450786", "ORDENE DE 1 A 8"),
        new(5, "luzes", "Luzes lógicas (Lights Out 3x3)",
            "Problema lógico: acionar um botão inverte ele e os vizinhos até acender tudo.",
            "9 bits 0=apagada, 1=acesa (ex: 101000101).",
            "MATRIZ DE LUZ", "101000101", "ACENDA TODAS AS 9 LUZES"),
        new(6, "charada", "Charada / Pergunta lógica (3 opções)",
            "Desafio de dedução ou lógica com 3 alternativas e resposta certa (1..3).",
            "PERGUNTA|OPCAO 1|OPCAO 2|OPCAO 3|CORRETA(1..3)",
            "ESFINGE DE PEDRA", "O QUE TEM CHAVES MAS NAO ABRE PORTAS?|UM PIANO|UM MAPA|UMA FECHADURA|1", "PENSE EM MUSICA"),
    ];

    /// <summary>Timbres de voz sintética por fonema PS1 (índice 0 = sem voz sintética; 1..5 mapeiam VOZ_HOMEM..VOZ_RADIO).</summary>
    public static readonly IReadOnlyList<string> TimbresVoz =
    [
        "Sem voz sintética (só texto / áudio)",
        "Homem (grave)",
        "Mulher (aguda)",
        "Idoso (trêmulo)",
        "Monstro (gutural)",
        "Rádio (picotado)",
    ];

    private static string TimbreToken(int timbreUi) => timbreUi switch
    {
        1 => "homem",
        2 => "mulher",
        3 => "idoso",
        4 => "monstro",
        5 => "radio",
        _ => "sem_voz",
    };

    private static bool TextoAceito(string t, int maxLen = GameFlowDef.MaxColumns) =>
        t.Length > 0 && !t.Contains('"') && !t.Contains('#') && !t.Contains('|') && !t.Contains('\n') &&
        GameFlowDef.ForBiosFont(t).Length <= maxLen;

    private static bool TextoSeguro(string t, int maxLen) =>
        !t.Contains('"') && !t.Contains('#') && !t.Contains('\n') && t.Length <= maxLen;

    private static string SanitizarAspas(string? t) => (t ?? "").Replace('"', '\'').Replace('#', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();

    /// <summary>Os problemas de um cadeado.</summary>
    public static List<string> ValidarCadeado(WorldInteractionDef c)
    {
        ArgumentNullException.ThrowIfNull(c);
        var p = new List<string>();
        if (c.Chaves.Count is 0 or > WorldInteractionDef.MaxChaves) p.Add($"cadeado: de 1 a {WorldInteractionDef.MaxChaves} chaves");
        if (c.Chaves.Any(k => k is < 1 or > WorldInteractionDef.MaxItemId)) p.Add($"cadeado: chave com número de 1 a {WorldInteractionDef.MaxItemId}");
        if (c.Chaves.Distinct().Count() != c.Chaves.Count) p.Add("cadeado: chave repetida");
        if (c.Libera is < 1 or > WorldInteractionDef.MaxItemId) p.Add($"cadeado: o item que ele libera é de 1 a {WorldInteractionDef.MaxItemId}");
        if (c.Chaves.Contains(c.Libera)) p.Add("cadeado: o item que ele libera não pode ser uma das chaves");
        if (!TextoAceito(c.TextoFalta)) p.Add($"cadeado: a mensagem de chave faltando precisa ter até {GameFlowDef.MaxColumns} letras, sem aspas, # ou |");
        if (!TextoAceito(c.TextoAbriu)) p.Add($"cadeado: a mensagem de abrir precisa ter até {GameFlowDef.MaxColumns} letras, sem aspas, # ou |");
        if (c.CenaId.Any(char.IsWhiteSpace)) p.Add("cadeado: a cena é o id dela, sem espaços");
        return p;
    }

    /// <summary>Os problemas de uma travessia. Os limites são os do jogo: sala de ±31 m, e o quadro do voo cabe na conta de 32 bits.</summary>
    public static List<string> ValidarTravessia(WorldInteractionDef t)
    {
        ArgumentNullException.ThrowIfNull(t);
        var p = new List<string>();
        if (t.Destino is not { Length: 3 } || t.Destino.Any(v => !float.IsFinite(v) || MathF.Abs(v) > 31)) p.Add("travessia: o destino são 3 números de -31 a 31 m");
        if (!float.IsFinite(t.Arco) || t.Arco is < 0 or > 16) p.Add("travessia: o arco vai de 0 a 16 m");
        if (t.Quadros is < 10 or > 600) p.Add("travessia: de 10 a 600 quadros");
        return p;
    }

    /// <summary>Valida uma fala em cena / área (<see cref="InteractionKind.FalaCena"/>).</summary>
    public static List<string> ValidarFala(WorldInteractionDef f)
    {
        ArgumentNullException.ThrowIfNull(f);
        var p = new List<string>();
        string[] linhas = [.. (f.FalaTexto ?? []).Select(l => (l ?? "").Trim()).Where(l => l.Length > 0)];
        string audio = (f.FalaAudio ?? "").Trim();
        if (linhas.Length == 0 && audio.Length == 0) p.Add("fala em cena: escreva pelo menos 1 linha de texto ou informe o som/voz");
        if (linhas.Any(l => !TextoAceito(l))) p.Add($"fala em cena: cada linha precisa ter até {GameFlowDef.MaxColumns} letras, sem aspas, # ou |");
        if (audio.Any(char.IsWhiteSpace)) p.Add("fala em cena: o nome do áudio é o ID sem espaços (ex: VOZ_PORTA)");
        if ((f.CenaId ?? "").Any(char.IsWhiteSpace)) p.Add("fala em cena: a cena é o id dela, sem espaços");
        return p;
    }

    /// <summary>Valida a fala opcional anexada a um item (<see cref="InteractionKind.Item"/>).</summary>
    public static List<string> ValidarFalaOpcional(WorldInteractionDef it)
    {
        ArgumentNullException.ThrowIfNull(it);
        var p = new List<string>();
        string[] linhas = [.. (it.FalaTexto ?? []).Select(l => (l ?? "").Trim()).Where(l => l.Length > 0)];
        string audio = (it.FalaAudio ?? "").Trim();
        if (linhas.Any(l => !TextoAceito(l))) p.Add($"fala do item: cada linha precisa ter até {GameFlowDef.MaxColumns} letras, sem aspas, # ou |");
        if (audio.Any(char.IsWhiteSpace)) p.Add("fala do item: o nome do áudio é o ID sem espaços");
        return p;
    }

    /// <summary>Valida um puzzle interativo (<see cref="InteractionKind.Enigma"/>).</summary>
    public static List<string> ValidarEnigma(WorldInteractionDef e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var p = new List<string>();
        if (e.EnigmaTipo < 0 || e.EnigmaTipo >= EnigmaModelos.Count)
        {
            p.Add($"enigma: tipo inválido ({e.EnigmaTipo})");
            return p;
        }
        string tit = (e.EnigmaTitulo ?? "").Trim();
        string dados = (e.EnigmaDados ?? "").Trim();
        string dica = (e.EnigmaDica ?? "").Trim();
        if (tit.Length == 0 || !TextoSeguro(tit, 34)) p.Add("enigma: dê um título curto (até 34 letras, sem aspas ou #)");
        if (!TextoSeguro(dica, 42)) p.Add("enigma: a dica tem no máximo 42 letras, sem aspas ou #");
        if (dados.Length == 0 || dados.Contains('"') || dados.Contains('#') || dados.Contains('\n'))
        {
            p.Add("enigma: preencha a configuração/solução do puzzle (sem aspas ou #)");
        }
        else
        {
            switch (e.EnigmaTipo)
            {
                case 0: // cofre: "5,12,3"
                {
                    var nums = dados.Split(';')[0].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (nums.Length is < 2 or > 6 || nums.Any(x => !int.TryParse(x, out int v) || v is < 0 or > 99))
                        p.Add("enigma cofre: informe de 2 a 6 números (0..99) separados por vírgula (ex: 5,12,3)");
                    break;
                }
                case 1: // tubos: "3,3;L-7;|+|;L-|"
                {
                    var partes = dados.Split(';');
                    var wh = partes[0].Split(',');
                    if (wh.Length != 2 || !int.TryParse(wh[0], out int w) || !int.TryParse(wh[1], out int h) ||
                        w is < 2 or > 6 || h is < 2 or > 6 || partes.Length < h + 1 ||
                        Enumerable.Range(1, h).Any(r => partes[r].Length < w))
                        p.Add("enigma tubos: use W,H;linhas de 2x2 até 6x6 (ex: 3,3;L-7;|+|;L-|)");
                    break;
                }
                case 2: // codigo: 3..6 digitos
                    if (dados.Length is < 3 or > 6 || dados.Any(ch => ch is < '0' or > '9'))
                        p.Add("enigma código: informe de 3 a 6 dígitos de 0 a 9 (ex: 4829)");
                    break;
                case 3: // sequencia: "3,1,4,2"
                {
                    var seq = dados.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (seq.Length is < 3 or > 6 || seq.Any(x => !int.TryParse(x, out int v) || v is < 1 or > 6))
                        p.Add("enigma sequência: informe de 3 a 6 números (1..6) separados por vírgula (ex: 3,1,4,2)");
                    break;
                }
                case 4: // deslizante: permutacao de 0..8
                    if (dados.Length != 9 || Enumerable.Range(0, 9).Any(d => !dados.Contains((char)('0' + d))))
                        p.Add("enigma deslizante 3x3: informe os 9 dígitos de 0 a 8 sem repetir (ex: 123450786)");
                    break;
                case 5: // luzes: 9 bits 0/1
                    if (dados.Length != 9 || dados.Any(ch => ch is not ('0' or '1')))
                        p.Add("enigma luzes: informe 9 dígitos 0 ou 1 para a grade 3x3 (ex: 101000101)");
                    break;
                case 6: // charada: "PERGUNTA|OP1|OP2|OP3|1"
                {
                    var ch = dados.Split('|');
                    if (ch.Length != 5 || ch[0].Length == 0 || ch[1].Length == 0 || ch[2].Length == 0 || ch[3].Length == 0 ||
                        ch[4] is not ("1" or "2" or "3"))
                        p.Add("enigma charada: use PERGUNTA|OP1|OP2|OP3|CORRETA(1, 2 ou 3)");
                    break;
                }
            }
        }
        if (e.EnigmaRecompensaItem > WorldInteractionDef.MaxItemId)
            p.Add($"enigma: item de recompensa vai de 0 a {WorldInteractionDef.MaxItemId}");
        if ((e.FalaAudio ?? "").Any(char.IsWhiteSpace)) p.Add("enigma: o áudio é o ID sem espaços");
        if ((e.CenaId ?? "").Any(char.IsWhiteSpace)) p.Add("enigma: a cena é o id dela, sem espaços");
        p.AddRange(ValidarFalaOpcional(e));
        return p;
    }

    [GeneratedRegex(@"\b(?:se_flag|ligar_flag|desligar_flag|escolha)\s+(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex RegexFlag();

    [GeneratedRegex(@"^\s*area\s+(\d+)\b", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex RegexArea();

    private static void AppendFalar(StringBuilder sb, CultureInfo ci, WorldInteractionDef w, string? fallbackLine = null)
    {
        string audio = (w.FalaAudio ?? "").Trim();
        if (audio.Length > 0) sb.Append(ci, $"som {audio.ToUpperInvariant()}\n");
        string[] linhas = [.. (w.FalaTexto ?? []).Select(SanitizarAspas).Where(l => l.Length > 0).Take(3)];
        if (linhas.Length == 0 && !string.IsNullOrEmpty(fallbackLine))
            linhas = [SanitizarAspas(fallbackLine)];
        if (linhas.Length > 0)
        {
            string timbre = TimbreToken(w.FalaTimbre);
            sb.Append(ci, $"falar {timbre} {string.Join(" | ", linhas.Select(l => $"\"{l}\""))}\n");
        }
    }

    /// <summary>
    /// O script de todos os cadeados, falas (ao pegar item ou em cena/área) e puzzles do mundo; vazio se não há nenhum.
    /// Vai depois do texto do <c>eventos.ps1s</c>.
    /// </summary>
    public static string GerarScript(WorldFile world) => GerarScript(world, string.Empty, null);

    /// <summary>Sobrecarga que evita colisão com flags e áreas já declaradas no <c>eventos.ps1s</c> do usuário.</summary>
    public static string GerarScript(WorldFile world, string scriptUsuario, IReadOnlyDictionary<string, string>? texCdPaths = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        var sb = new StringBuilder();
        var ci = CultureInfo.InvariantCulture;

        var flagsUsadas = new HashSet<int>();
        var areasUsadas = new HashSet<int>();
        if (!string.IsNullOrEmpty(scriptUsuario))
        {
            foreach (Match m in RegexFlag().Matches(scriptUsuario))
                if (int.TryParse(m.Groups[1].Value, out int f)) flagsUsadas.Add(f);
            foreach (Match m in RegexArea().Matches(scriptUsuario))
                if (int.TryParse(m.Groups[1].Value, out int a)) areasUsadas.Add(a);
        }
        foreach (WorldRoomDef s in world.Rooms)
            foreach (WorldInteractionDef w in s.Interactions)
                if (w.LigaFlag > 0) flagsUsadas.Add(w.LigaFlag);

        int AlocarFlag()
        {
            for (int f = ScriptCompiler.MaxFlags; f >= 180; f--)
                if (flagsUsadas.Add(f)) return f;
            return 0;
        }
        int AlocarArea()
        {
            for (int a = ScriptCompiler.AreasMax; a >= 1; a--)
                if (areasUsadas.Add(a)) return a;
            return 0;
        }

        var itensComFalaEmitidos = new HashSet<byte>();

        foreach (WorldRoomDef sala in world.Rooms)
        {
            for (int i = 0; i < sala.Interactions.Count; i++)
            {
                WorldInteractionDef w = sala.Interactions[i];
                if (w.Kind == InteractionKind.Cadeado && ValidarCadeado(w).Count == 0)
                {
                    sb.Append(ci, $"\n# cadeado do painel de ações: sala {sala.Id}, interação {i + 1}\nquando interagir {sala.Id} {i + 1}\n");
                    sb.Append(ci, $"se_item {w.Libera}\nmensagem \"{w.TextoAbriu}\"\nsenao\n");
                    foreach (byte k in w.Chaves) sb.Append(ci, $"se_item {k}\n");
                    if (w.GastaChaves)
                    {
                        foreach (byte k in w.Chaves) sb.Append(ci, $"tirar_item {k}\n");
                    }
                    sb.Append(ci, $"dar_item {w.Libera}\nsom ITEM\n");
                    if (w.LigaFlag > 0) sb.Append(ci, $"ligar_flag {w.LigaFlag}\n");
                    if (w.CenaId.Length > 0) sb.Append(ci, $"cena {w.CenaId}\n");
                    sb.Append(ci, $"mensagem \"{w.TextoAbriu}\"\n");
                    foreach (byte _ in w.Chaves) sb.Append(ci, $"senao\nmensagem \"{w.TextoFalta}\"\nfim\n");
                    sb.Append("fim\n");
                }
                else if (w.Kind == InteractionKind.Item && w.ItemId is >= 1 and <= WorldInteractionDef.MaxItemId &&
                         ValidarFalaOpcional(w).Count == 0 &&
                         ((w.FalaTexto ?? []).Any(l => !string.IsNullOrWhiteSpace(l)) || !string.IsNullOrWhiteSpace(w.FalaAudio)) &&
                         itensComFalaEmitidos.Add(w.ItemId))
                {
                    sb.Append(ci, $"\n# fala ao pegar objeto: item {w.ItemId}\nquando pegar_item {w.ItemId}\n");
                    AppendFalar(sb, ci, w);
                }
                else if (w.Kind == InteractionKind.FalaCena && ValidarFala(w).Count == 0)
                {
                    int flagGuarda = w.FalaUmaVez ? (w.LigaFlag > 0 ? w.LigaFlag : AlocarFlag()) : 0;
                    if (w.FalaAoEntrar)
                    {
                        int areaId = AlocarArea();
                        if (areaId <= 0) continue;
                        float x0 = Math.Clamp(MathF.Min(w.Min[0], w.Max[0]), -31f, 31f);
                        float z0 = Math.Clamp(MathF.Min(w.Min[2], w.Max[2]), -31f, 31f);
                        float x1 = Math.Clamp(MathF.Max(w.Min[0], w.Max[0]), -31f, 31f);
                        float z1 = Math.Clamp(MathF.Max(w.Min[2], w.Max[2]), -31f, 31f);
                        if (x1 - x0 < 0.6f) { x0 = Math.Max(-31f, x0 - 0.3f); x1 = Math.Min(31f, x1 + 0.3f); }
                        if (z1 - z0 < 0.6f) { z0 = Math.Max(-31f, z0 - 0.3f); z1 = Math.Min(31f, z1 + 0.3f); }
                        sb.Append(ci, $"\n# fala em cena/área: sala {sala.Id}, interação {i + 1}\n");
                        sb.Append(ci, $"area {areaId} sala {sala.Id} {x0:0.##} {z0:0.##} {x1:0.##} {z1:0.##}{(w.FalaUmaVez ? " uma_vez" : "")}\n");
                        sb.Append(ci, $"quando entrar_area {areaId}\n");
                    }
                    else
                    {
                        sb.Append(ci, $"\n# fala ao interagir: sala {sala.Id}, interação {i + 1}\nquando interagir {sala.Id} {i + 1}\n");
                    }

                    if (flagGuarda > 0) sb.Append(ci, $"se_flag {flagGuarda}\nparar\nfim\nligar_flag {flagGuarda}\n");
                    AppendFalar(sb, ci, w);
                    if (w.LigaFlag > 0 && w.LigaFlag != flagGuarda) sb.Append(ci, $"ligar_flag {w.LigaFlag}\n");
                    if (!string.IsNullOrWhiteSpace(w.CenaId)) sb.Append(ci, $"cena {w.CenaId.Trim()}\n");
                }
                else if (w.Kind == InteractionKind.Enigma && ValidarEnigma(w).Count == 0)
                {
                    int flagOk = w.LigaFlag > 0 ? w.LigaFlag : AlocarFlag();
                    if (flagOk <= 0) continue;
                    string tipoId = EnigmaModelos[w.EnigmaTipo].Id;
                    string tit = SanitizarAspas(w.EnigmaTitulo);
                    string dados = SanitizarAspas(w.EnigmaDados);
                    string dica = SanitizarAspas(w.EnigmaDica);
                    sb.Append(ci, $"\n# puzzle ({tipoId}): sala {sala.Id}, interação {i + 1}\nquando interagir {sala.Id} {i + 1}\n");
                    sb.Append(ci, $"se_flag {flagOk}\nfalar {TimbreToken(w.FalaTimbre)} \"JA FOI RESOLVIDO.\"\nparar\nfim\n");
                    string tex = (w.EnigmaTextura ?? "").Trim();
                    if (tex.Length > 0)
                    {
                        string cd = texCdPaths != null && texCdPaths.TryGetValue(tex, out string? mapped)
                            ? mapped
                            : $"\\ASSETS\\TEXTURES\\{Assets.AssetCdStager.ToIsoBase(tex)}.TIM;1";
                        sb.Append(ci, $"enigma_tex \"{SanitizarAspas(cd)}\"\n");
                    }
                    sb.Append(ci, $"enigma {tipoId} {flagOk} {w.EnigmaRecompensaItem} \"{tit}\" \"{dados}\" \"{dica}\"\n");
                    bool temReacao = (w.FalaTexto ?? []).Any(l => !string.IsNullOrWhiteSpace(l)) ||
                                     !string.IsNullOrWhiteSpace(w.FalaAudio) ||
                                     (w.Libera is >= 1 and <= WorldInteractionDef.MaxItemId && w.Libera != w.EnigmaRecompensaItem) ||
                                     !string.IsNullOrWhiteSpace(w.CenaId);
                    if (temReacao)
                    {
                        sb.Append(ci, $"se_flag {flagOk}\n");
                        if (w.Libera is >= 1 and <= WorldInteractionDef.MaxItemId && w.Libera != w.EnigmaRecompensaItem)
                            sb.Append(ci, $"dar_item {w.Libera}\n");
                        AppendFalar(sb, ci, w);
                        if (!string.IsNullOrWhiteSpace(w.CenaId)) sb.Append(ci, $"cena {w.CenaId.Trim()}\n");
                        sb.Append("fim\n");
                    }
                }
            }
        }
        return sb.ToString();
    }

    /// <summary>O número do estilo no jogo: 0 = o do jogo (vazio); n = o estilo n-1 do fonts.json. Estilo que não existe vira problema.</summary>
    public static byte IndiceDoEstilo(string projectDir, string? estilo, List<string> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);
        if (string.IsNullOrEmpty(estilo)) return 0;
        int i = FontsFile.Load(projectDir).Styles.FindIndex(s => s.Name == estilo);
        if (i < 0)
        {
            problems.Add($"a mensagem pede o estilo de texto '{estilo}', que não está nas Fontes e títulos");
            return 0;
        }
        return (byte)(i + 1);
    }

    /// <summary>A área de uma ação na caixa do objeto, com a <see cref="Folga"/>. A altura vai do chão ao alto da caixa (Y para baixo no PS1).</summary>
    public static (float[] Min, float[] Max) Area(System.Numerics.Vector3 min, System.Numerics.Vector3 max) =>
        ([min.X - Folga, min.Y - Folga, min.Z - Folga], [max.X + Folga, max.Y + Folga, max.Z + Folga]);

    /// <summary>
    /// A malha com a origem na borda onde fica a dobradiça: na ponta do lado mais comprido, no meio da grossura e na altura zero
    /// da malha (a borda sobre a qual ela gira não muda). Devolve também o deslocamento, que a posição do objeto recebe para ele
    /// não sair do lugar.
    /// </summary>
    public static (Scene.SceneMesh Malha, System.Numerics.Vector3 Deslocamento) DobradicaLocal(Scene.SceneMesh m)
    {
        ArgumentNullException.ThrowIfNull(m);
        float minX = m.Positions.Min(p => p.X), maxX = m.Positions.Max(p => p.X), minZ = m.Positions.Min(p => p.Z), maxZ = m.Positions.Max(p => p.Z);
        System.Numerics.Vector3 d = maxX - minX >= maxZ - minZ ? new(minX, 0, (minZ + maxZ) / 2) : new((minX + maxX) / 2, 0, minZ);
        Scene.SceneMesh c = m.Clone();
        for (int i = 0; i < c.Positions.Count; i++) c.Positions[i] -= d;
        return (c, d);
    }

    /// <summary>Põe "Interagir" no botão pedido. Quem já usava esse botão fica com o que "Interagir" usava, para não dar conflito.</summary>
    public static void InteragirCom(Input.ControlsFile f, string botao)
    {
        ArgumentNullException.ThrowIfNull(f);
        List<string> antes = f.Bindings.GetValueOrDefault("INTERAGIR") ?? [];
        foreach (string acao in f.Bindings.Keys.ToList())
        {
            if (acao != "INTERAGIR" && f.Bindings[acao] is { Count: 1 } b && b[0] == botao) f.Bindings[acao] = [.. antes];
        }
        f.Bindings["INTERAGIR"] = [botao];
    }

    /// <summary>O primeiro número de item livre no jogo (nos itens, nas chaves, nos cadeados e nos enigmas); 0 = acabaram.</summary>
    public static byte ItemLivre(IEnumerable<WorldInteractionDef> todas)
    {
        ArgumentNullException.ThrowIfNull(todas);
        var usados = new HashSet<byte>();
        foreach (WorldInteractionDef i in todas)
        {
            if (i.Kind == InteractionKind.Item) usados.Add(i.ItemId);
            if (i.Kind == InteractionKind.Cadeado)
            {
                usados.Add(i.Libera);
                usados.UnionWith(i.Chaves);
            }
            if (i.Kind == InteractionKind.Enigma)
            {
                if (i.EnigmaRecompensaItem > 0) usados.Add(i.EnigmaRecompensaItem);
                if (i.Libera > 0) usados.Add(i.Libera);
            }
        }
        return (byte)Enumerable.Range(1, WorldInteractionDef.MaxItemId).FirstOrDefault(n => !usados.Contains((byte)n));
    }
}
