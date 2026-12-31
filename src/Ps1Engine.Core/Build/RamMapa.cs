using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Build;

/// <summary>Um arquivo do programa (o .o ou a biblioteca) e quanto ele ocupa em cada parte da RAM.</summary>
public sealed record RamModulo(string Nome, long Codigo, long Constantes, long Dados, long Zerados)
{
    public long Total => Codigo + Constantes + Dados + Zerados;
}

/// <summary>O mapa da RAM de um build: as partes do programa, o que sobra para a pilha e os maiores arquivos e variáveis.</summary>
public sealed record RamMapaResultado(long FimDoPrograma, long Codigo, long Constantes, long Dados, long Zerados,
    IReadOnlyList<RamModulo> Modulos, IReadOnlyList<(string Nome, long Bytes)> Variaveis, StackReport? Pilha)
{
    /// <summary>O que sobra entre o fim do programa e o topo dos 2 MB (a pilha desce do topo).</summary>
    public long Livres => RamMapa.RamTotal - FimDoPrograma;

    /// <summary>NC1: os 2 MB por região (o kernel, o código, os dados, a OT e as primitivas, o mundo, os sons, o resto, a pilha e a sobra).</summary>
    public IReadOnlyList<(string Nome, long Bytes)> Regioes { get; init; } = [];

    /// <summary>NC1: a scratchpad (1.024 bytes): cada uso e quanto (o mapa do ps1_spad_map.h e o que o linker pôs nela).</summary>
    public IReadOnlyList<(string Quem, long Bytes)> Scratchpad { get; init; } = [];

    /// <summary>NC1: as chamadas de malloc/calloc/realloc/free no código do jogo (arquivo:linha), que reprovam.</summary>
    public IReadOnlyList<string> Malloc { get; init; } = [];

    /// <summary>NC1: o que sobra depois da pilha no pior caminho (ou dos livres, sem a pilha medida).</summary>
    public long Sobra => Livres - (Pilha != null ? Pilha.WorstBytes + StackReport.Margin : 0);

    /// <summary>NC1: passa quando nada chama malloc/free e a sobra fica no piso (<see cref="RamMapa.SobraMinima"/>) ou acima.</summary>
    public bool Ok => Malloc.Count == 0 && Sobra >= RamMapa.SobraMinima;
}

/// <summary>
/// H6 (27/10): o mapa da RAM de 2 MB do PS1 depois do build. Lê o <c>build/output.map</c> do linker (cada seção de cada
/// arquivo .o: código, constantes, dados e zerados) e, com o <c>mipsel-none-elf-nm</c> ao lado do GCC, as maiores
/// variáveis do <c>MAIN.ELF</c> (as estáticas também). O build escreve as linhas no log (<c>RAM (mapa H6)</c>, que o
/// relatório de entrega mostra) e a tabela inteira em <c>build/ram_mapa.txt</c>.
/// </summary>
public static class RamMapa
{
    public const long RamTotal = 2 * 1024 * 1024;

    /// <summary>Os 64 KB do começo da RAM são do kernel da BIOS (o programa começa em 0x80010000).</summary>
    public const long Kernel = 64 * 1024;

    /// <summary>
    /// P16 (14/11/2026): o pool de primitivas do quadro do jogo (o <c>PRIM_POOL_SIZE</c> do <c>main.c</c>, 128 KB, um por
    /// buffer: 256 KB) e a OT de 4096 entradas (16 KB por buffer). A HAL (<c>runtime/</c>) define os mesmos números à parte; a
    /// definição única fica para o P07 (a HAL como a base comum). A medida (a linha <c>PS1ENGINE:POOL</c> do jogo, no gate
    /// emulator de 14/11): a sala 1 do MeuJogoPS1 chega a 15.804 bytes no pico, 12% do pool. A redução espera a medida da
    /// maior cena (o Hollow Creek no gate sala): até lá o pool fica como está.
    /// </summary>
    public const long PoolPrimitivas = 128 * 1024;

    /// <summary>P16: o pico do pool medido na sala 1 do MeuJogoPS1 (gate emulator, 14/11/2026).</summary>
    public const long PoolPicoMedidoMeuJogo = 15804;

    /// <summary>
    /// NC1 (28/11/2026): o piso da sobra dos 2 MB, depois da pilha no pior caminho com a folga. 64 KB: uma sala nova
    /// (os dados de uma arena cabem em 256 KB) não pode chegar ao topo sem o aviso. Medido no disco (FINAL=1) em 28/11:
    /// o ValeDoEspinho sobra 279 KB, o MeuJogoPS1 360, o Task_Fools 362, a CasaFechada 415 e o MeuJogoPS1_2D 1.523.
    /// </summary>
    public const long SobraMinima = 64 * 1024;

    /// <summary>NC1: as variáveis da OT e das primitivas (os 2 buffers do main.c) e das arenas das salas (scene_manager.c).</summary>
    private static readonly string[] OtEPrimitivas = ["s_ot", "s_prim_pool", "s_link_ot"];
    private static readonly string[] Mundo = ["s_ArenaBufferA", "s_ArenaBufferB"];

    /// <summary>NC1: os arquivos do som (o banco, a SPU, a música e o CD-DA/XA): os zerados deles são a região dos sons.</summary>
    private static readonly string[] ArquivosDeSom = ["spu_audio.o", "sound_bank.o", "sound_bank_default.o", "music.o", "cd_audio.o", "cd_stream.o", "sons.o"];

    private static readonly Regex ChamadaMalloc = new(@"\b(malloc|calloc|realloc|free)\s*\(", RegexOptions.CultureInvariant);
    private static readonly Regex Comentarios = new(@"/\*.*?\*/|//[^\n]*|""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])*'", RegexOptions.Singleline | RegexOptions.CultureInvariant);
    private static readonly Regex DefineNumero = new(@"^#define\s+(SPAD_\w+)\s+(\d+)u?\b", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    private static readonly Regex Entrada = new(@"^\s+(\.\S+)?\s*0x([0-9a-fA-F]+)\s+0x([0-9a-fA-F]+)\s+(\S+\.(?:o|a\([^)]*\)|obj))\s*$", RegexOptions.CultureInvariant);

    public static RamMapaResultado? Ler(string projectDir, string? gccPath)
    {
        string map = Path.Combine(projectDir, "build", "output.map");
        if (!File.Exists(map)) return null;
        long? fim = World.Ps1Budget.RamFromMap(projectDir);
        if (fim == null) return null;
        var mods = new Dictionary<string, long[]>(StringComparer.Ordinal);
        var spadLinker = new Dictionary<string, long>(StringComparer.Ordinal);
        string? secao = null;
        bool dentro = false;
        foreach (string linha in File.ReadLines(map))
        {
            // só a parte do mapa depois de "Linker script and memory map" tem os endereços de verdade
            if (linha.StartsWith("Linker script and memory map", StringComparison.Ordinal)) dentro = true;
            if (!dentro) continue;
            string t = linha.TrimStart();
            if (linha.StartsWith(" .", StringComparison.Ordinal) && !t.Contains(' ', StringComparison.Ordinal))
            {
                secao = t; // o nome comprido sozinho: o endereço e o tamanho vêm na linha de baixo
                continue;
            }
            Match m = Entrada.Match(linha);
            if (!m.Success)
            {
                secao = null;
                continue;
            }
            string sec = m.Groups[1].Success ? m.Groups[1].Value : secao ?? string.Empty;
            secao = null;
            long addr = long.Parse(m.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            long size = long.Parse(m.Groups[3].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (size > 0 && addr >= 0x1F800000L && addr < 0x1F800400L)
            {
                spadLinker[Path.GetFileName(m.Groups[4].Value)] = spadLinker.GetValueOrDefault(Path.GetFileName(m.Groups[4].Value)) + size;
                continue;
            }
            if (size == 0 || (addr & 0xFF000000L) != 0x80000000L) continue; // só o que fica na RAM principal
            int parte = sec.StartsWith(".text", StringComparison.Ordinal) ? 0
                : sec.StartsWith(".rodata", StringComparison.Ordinal) ? 1
                : sec.StartsWith(".data", StringComparison.Ordinal) || sec.StartsWith(".sdata", StringComparison.Ordinal) ? 2
                : sec.StartsWith(".bss", StringComparison.Ordinal) || sec.StartsWith(".sbss", StringComparison.Ordinal) || sec.StartsWith("COMMON", StringComparison.Ordinal) ? 3
                : -1;
            if (parte < 0) continue;
            string arq = m.Groups[4].Value;
            int p = arq.IndexOf(".a(", StringComparison.Ordinal);
            string nome = p >= 0 ? Path.GetFileName(arq[..(p + 2)]) : Path.GetFileName(arq);
            if (!mods.TryGetValue(nome, out long[]? v)) mods[nome] = v = new long[4];
            v[parte] += size;
        }
        var lista = mods.Select(kv => new RamModulo(kv.Key, kv.Value[0], kv.Value[1], kv.Value[2], kv.Value[3]))
            .OrderByDescending(x => x.Total).ToList();
        StackReport? pilha = null;
        try
        {
            pilha = StackCheck.Analyze(projectDir);
        }
        catch (IOException)
        {
            // sem os .su do build: o mapa sai sem a pilha
        }
        catch (InvalidDataException)
        {
            // o mesmo caso acima
        }
        catch (UnauthorizedAccessException)
        {
            // o mesmo caso acima
        }
        List<(string Nome, long Bytes)> simbolos = Variaveis(projectDir, gccPath);
        var r = new RamMapaResultado(fim.Value, lista.Sum(x => x.Codigo), lista.Sum(x => x.Constantes), lista.Sum(x => x.Dados),
            lista.Sum(x => x.Zerados), lista, simbolos.Take(12).ToList(), pilha);
        return r with
        {
            Regioes = Regioes(r, simbolos),
            Scratchpad = UsoDoScratchpad(projectDir, spadLinker),
            Malloc = ChamadasDeMalloc(projectDir),
        };
    }

    /// <summary>NC1: os 2 MB por região; a soma dá os 2 MB (o resto dos zerados é o que não é da OT, do mundo nem do som).</summary>
    private static List<(string, long)> Regioes(RamMapaResultado r, List<(string Nome, long Bytes)> simbolos)
    {
        long Soma(string[] nomes) => simbolos.Where(s => nomes.Contains(s.Nome, StringComparer.Ordinal)).Sum(s => s.Bytes);
        long ot = Soma(OtEPrimitivas), mundo = Soma(Mundo);
        long som = r.Modulos.Where(m => ArquivosDeSom.Contains(m.Nome, StringComparer.Ordinal)).Sum(m => m.Zerados);
        long pilha = r.Pilha != null ? r.Pilha.WorstBytes + StackReport.Margin : 0;
        // o que o linker põe entre as seções (alinhamento) e fora dos .o fica junto do resto dos zerados
        long resto = r.FimDoPrograma - Kernel - r.Codigo - r.Constantes - r.Dados - ot - mundo - som;
        return
        [
            ("o kernel da BIOS", Kernel), ("o código", r.Codigo), ("as constantes e os dados", r.Constantes + r.Dados),
            ("a OT e as primitivas (os 2 buffers)", ot), ("os pedaços do mundo (as arenas A e B)", mundo), ("os sons (os buffers do som)", som),
            ("o resto dos zerados (personagens, tabelas, buffers)", resto), ("a pilha (o pior caminho e a folga)", pilha), ("o que sobra", r.Sobra),
        ];
    }

    /// <summary>
    /// NC1: a scratchpad de 1.024 bytes: as áreas do <c>ps1_spad_map.h</c> da engine (o vídeo, a subdivisão, a área livre do
    /// jogo), quem usa cada uma (os .c que tocam o SPAD_) e o que o linker pôs nela (a seção .scratchpad, que tem de ficar vazia).
    /// </summary>
    private static List<(string, long)> UsoDoScratchpad(string projectDir, Dictionary<string, long> linker)
    {
        var l = new List<(string, long)>();
        string engine = AtualizarEngine.EngineUnicaPs1(projectDir) ?? projectDir;
        string mapa = Path.Combine(engine, "include", "ps1_spad_map.h");
        if (File.Exists(mapa))
        {
            var v = DefineNumero.Matches(File.ReadAllText(mapa)).ToDictionary(m => m.Groups[1].Value, m => long.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), StringComparer.Ordinal);
            string src = Path.Combine(engine, "src");
            string Quem(string marca) => string.Join(", ", Directory.Exists(src)
                ? Directory.EnumerateFiles(src, "*.c").Where(f => File.ReadAllText(f).Contains(marca, StringComparison.Ordinal)).Select(Path.GetFileName).Order(StringComparer.Ordinal)
                : []);
            if (v.TryGetValue("SPAD_TAMANHO", out long tam) && v.TryGetValue("SPAD_VLC_TAM", out long vlc))
            {
                l.Add(($"o vídeo: a tabela VLC do MDEC ({Quem("SPAD_VLC")})", vlc));
                l.Add(($"o jogo: a pilha da subdivisão, revezando com o vídeo na mesma área ({Quem("SPAD_SUBDIV")})", vlc));
                l.Add(($"o jogo: a área livre depois do vídeo ({(Quem("SPAD_JOGO") is { Length: > 0 } q ? q : "ninguém")})", tam - vlc));
            }
        }
        foreach (var (arq, b) in linker.OrderByDescending(x => x.Value)) l.Add(($"o linker (a seção .scratchpad, tem de ficar vazia): {arq}", b));
        return l;
    }

    /// <summary>
    /// NC1: as chamadas de malloc, calloc, realloc e free no código do jogo (o <c>src/</c> do projeto e a engine que ele
    /// compila), sem os comentários e os textos. A engine do PS1 não usa a memória dinâmica: tudo é fixo ou de arena.
    /// </summary>
    public static List<string> ChamadasDeMalloc(string projectDir)
    {
        var achadas = new List<string>();
        var pastas = new List<string> { Path.Combine(projectDir, "src") };
        if (AtualizarEngine.EngineUnicaPs1(projectDir) is { } e) pastas.Add(Path.Combine(e, "src"));
        foreach (string pasta in pastas.Where(Directory.Exists))
            foreach (string f in Directory.EnumerateFiles(pasta, "*.c", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                string limpo = Comentarios.Replace(File.ReadAllText(f), m => new string('\n', m.Value.Count(c => c == '\n')));
                foreach (Match m in ChamadaMalloc.Matches(limpo))
                    achadas.Add($"{Path.GetRelativePath(projectDir, f).Replace('\\', '/')}:{limpo.AsSpan(0, m.Index).Count('\n') + 1}: {m.Groups[1].Value}");
            }
        return achadas;
    }

    /// <summary>As variáveis e tabelas do MAIN.ELF, da maior para a menor (o nm ao lado do GCC; sem ele, nenhuma).</summary>
    private static List<(string, long)> Variaveis(string projectDir, string? gccPath)
    {
        var r = new List<(string, long)>();
        string elf = Path.Combine(projectDir, "build", "MAIN.ELF");
        if (gccPath == null || !File.Exists(elf)) return r;
        string nm = Path.Combine(Path.GetDirectoryName(gccPath) ?? string.Empty,
            Path.GetFileName(gccPath).Replace("gcc", "nm", StringComparison.Ordinal));
        if (!File.Exists(nm)) return r;
        var psi = new ProcessStartInfo(nm) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string a in new[] { "-S", "--size-sort", elf }) psi.ArgumentList.Add(a);
        using Process? pr = Process.Start(psi);
        if (pr == null) return r;
        string saida = pr.StandardOutput.ReadToEnd();
        pr.WaitForExit(30000);
        foreach (string l in saida.Split('\n'))
        {
            string[] c = l.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (c.Length < 4 || "bBdDrRgGsS".IndexOf(c[2][0], StringComparison.Ordinal) < 0) continue; // dados, não código
            if (long.TryParse(c[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long n)) r.Add((c[3], n));
        }
        return [.. r.OrderByDescending(x => x.Item2)];
    }

    private static string Kb(long b) => (b / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB";

    /// <summary>As linhas do log do build (o relatório de entrega pega as que começam com "RAM (mapa H6)").</summary>
    public static List<string> Linhas(RamMapaResultado r)
    {
        var l = new List<string>
        {
            $"RAM (mapa H6): o programa vai até {Kb(r.FimDoPrograma)} dos {Kb(RamTotal)} (o kernel da BIOS usa os primeiros {Kb(Kernel)}): " +
            $"código {Kb(r.Codigo)}, constantes {Kb(r.Constantes)}, dados {Kb(r.Dados)}, zerados (buffers e tabelas) {Kb(r.Zerados)}; " +
            $"livres no topo para a pilha: {Kb(r.Livres)}.",
        };
        if (r.Pilha != null)
            l.Add($"RAM (mapa H6): a pilha no pior caminho do código usa {Kb(r.Pilha.WorstBytes)} (com a folga de {Kb(StackReport.Margin)}): " +
                  (r.Pilha.Ok ? "cabe." : "NÃO cabe nos livres."));
        l.Add("RAM (mapa H6): os maiores arquivos: " + string.Join(", ", r.Modulos.Take(8).Select(m => $"{m.Nome} {Kb(m.Total)}")) + ".");
        if (r.Variaveis.Count > 0)
            l.Add("RAM (mapa H6): as maiores variáveis: " + string.Join(", ", r.Variaveis.Take(8).Select(v => $"{v.Nome} {Kb(v.Bytes)}")) + ".");
        if (r.Regioes.Count > 0)
            l.Add("RAM (mapa H6): por região: " + string.Join("; ", r.Regioes.Select(x => $"{x.Nome} {Kb(x.Bytes)}")) + ".");
        if (r.Scratchpad.Count > 0)
            l.Add("RAM (mapa H6): a scratchpad (1 KB): " + string.Join("; ", r.Scratchpad.Select(x => $"{x.Quem} {x.Bytes} B")) + ".");
        l.Add(r.Ok
            ? $"RAM (mapa H6): passa: nenhum malloc/free no código do jogo e a sobra de {Kb(r.Sobra)} fica acima do piso de {Kb(SobraMinima)}."
            : "RAM (mapa H6): REPROVA: " + string.Join("; ", r.Malloc.Select(x => "memória dinâmica em " + x)
                .Concat(r.Sobra < SobraMinima ? [$"a sobra de {Kb(r.Sobra)} fica abaixo do piso de {Kb(SobraMinima)}"] : [])) + ".");
        return l;
    }

    /// <summary>A tabela inteira (build/ram_mapa.txt): cada arquivo com as 4 partes.</summary>
    public static string Tabela(RamMapaResultado r)
    {
        var sb = new System.Text.StringBuilder();
        foreach (string x in Linhas(r)) sb.AppendLine(x);
        sb.AppendLine();
        if (r.Regioes.Count > 0)
        {
            sb.AppendLine("região dos 2 MB                                          bytes");
            foreach (var (n, b) in r.Regioes) sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{n,-52} {b,9}"));
            sb.AppendLine();
        }
        if (r.Scratchpad.Count > 0)
        {
            sb.AppendLine("a scratchpad (1.024 bytes em 0x1F800000)                 bytes");
            foreach (var (n, b) in r.Scratchpad) sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{n,-52} {b,9}"));
            sb.AppendLine();
        }
        sb.AppendLine("arquivo                          código  constantes   dados   zerados     total (bytes)");
        foreach (RamModulo m in r.Modulos)
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{m.Nome,-30} {m.Codigo,9} {m.Constantes,11} {m.Dados,7} {m.Zerados,9} {m.Total,9}"));
        if (r.Variaveis.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("as maiores variáveis (bytes):");
            foreach (var (n, b) in r.Variaveis) sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"  {n,-40} {b,9}"));
        }
        return sb.ToString();
    }
}
