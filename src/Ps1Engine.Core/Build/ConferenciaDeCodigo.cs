using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scripting;

namespace Ps1Engine.Core.Build;

/// <summary>Um erro do código: o arquivo (relativo ao projeto), a linha e a mensagem (o Studio abre o arquivo na linha).</summary>
public sealed record ErroDeCodigo(string Arquivo, int Linha, string Mensagem)
{
    public override string ToString() => $"{Arquivo}:{Linha}: {Mensagem}";
}

/// <summary>O relatório da conferência: os erros, os ganchos usados, o custo de RAM e os avisos (a origem do código de fora).</summary>
public sealed record RelatorioDeCodigo(List<ErroDeCodigo> Erros, List<string> GanchosUsados, long Texto, long Dados, long Bss, string Orcamento, List<string> Avisos)
{
    public bool Ok => Erros.Count == 0;
}

/// <summary>
/// CP7 (28/11/2026): a conferência de todo código que entra no jogo (à mão, pela IA ou de fora), na pasta <c>codigo/</c>:
/// o C pelo compilador do console com <c>-Wall -Wextra -Werror</c> (o erro com o arquivo e a linha), o Lua pela checagem
/// de sintaxe do Lua do PC, o roteiro e a IA pelos compiladores do Studio; o que muda (os ganchos definidos e os que não
/// casam com a API, <see cref="GanchosDoJogo"/>), o custo de RAM (o <c>.text</c>, o <c>.data</c> e o <c>.bss</c> pelo
/// <c>size</c> do toolchain) e o código de fora sem a origem e a licença no <c>codigo/origem.json</c>. O custo de CPU é o
/// do gate da área (fica no relatório do gate).
/// </summary>
public static partial class ConferenciaDeCodigo
{
    public const string ArquivoOrigem = "origem.json";

    public static RelatorioDeCodigo Conferir(string repo, string projeto, bool ps2, Func<string, IReadOnlyList<string>, (int Codigo, string Saida)>? rodar = null)
    {
        rodar ??= Rodar;
        string dir = Path.Combine(projeto, GanchosDoJogo.Pasta);
        var erros = new List<ErroDeCodigo>();
        var avisos = new List<string>(GanchosDoJogo.Conferir(projeto));
        long texto = 0, dados = 0, bss = 0;
        if (!Directory.Exists(dir)) return new(erros, [], 0, 0, 0, "sem codigo/", avisos);
        File.WriteAllText(Path.Combine(dir, GanchosDoJogo.Cabecalho), GanchosDoJogo.TextoCabecalho()); // o da engine, sempre o atual
        string? gcc = ps2 ? new Ps2Ferramentas(repo).GccEe : new ToolchainManager(repo).CheckPs1().Gcc.Path;
        string tmp = Path.Combine(Path.GetTempPath(), "codigo_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmp);
        try
        {
            foreach (string c in Directory.GetFiles(dir, "*.c").OrderBy(f => f, StringComparer.Ordinal))
            {
                if (gcc == null || !File.Exists(gcc))
                {
                    erros.Add(new(Rel(projeto, c), 0, "o compilador do console não foi achado"));
                    break;
                }
                string obj = Path.Combine(tmp, Path.GetFileNameWithoutExtension(c) + ".o");
                var (cod, saida) = rodar(gcc, ["-c", "-O2", "-Wall", "-Wextra", "-Werror", "-I", dir, c, "-o", obj]);
                if (cod != 0)
                {
                    var linhas = ReErroGcc().Matches(saida).Select(m => new ErroDeCodigo(Rel(projeto, c), int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Value.Trim())).ToList();
                    erros.AddRange(linhas.Count > 0 ? linhas : [new(Rel(projeto, c), 0, saida.Trim())]);
                    continue;
                }
                string size = gcc[..gcc.LastIndexOf("gcc", StringComparison.Ordinal)] + "size" + Path.GetExtension(gcc);
                var (cs, ss) = File.Exists(size) ? rodar(size, [obj]) : (1, "");
                Match t = ReSize().Match(ss);
                if (cs == 0 && t.Success)
                {
                    texto += long.Parse(t.Groups[1].Value, CultureInfo.InvariantCulture);
                    dados += long.Parse(t.Groups[2].Value, CultureInfo.InvariantCulture);
                    bss += long.Parse(t.Groups[3].Value, CultureInfo.InvariantCulture);
                }
            }
        }
        finally
        {
            Directory.Delete(tmp, true);
        }
        foreach (string lua in Directory.GetFiles(dir, "*.lua"))
        {
            string luaPc = Path.Combine(repo, "tools", "ps2", "lua_pc", OperatingSystem.IsWindows() ? "lua.exe" : "lua");
            if (!File.Exists(luaPc))
            {
                avisos.Add($"{Rel(projeto, lua)}: sem o Lua do PC para conferir a sintaxe (sh tools/ps2_setup/lua_pc.sh)");
                continue;
            }
            var (cod, saida) = rodar(luaPc, ["-e", "local f, e = loadfile(arg[1]); if not f then io.write(e); os.exit(1) end", lua]);
            if (cod != 0)
            {
                Match m = ReErroLua().Match(saida);
                erros.Add(new(Rel(projeto, lua), m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0, m.Success ? m.Groups[2].Value.Trim() : saida.Trim()));
            }
        }
        foreach (string ia in Directory.GetFiles(dir, "*.ps1ia"))
            foreach (string e in AiCompiler.Compile(File.ReadAllText(ia), Path.GetFileName(ia)).Errors) erros.Add(DeLinha(projeto, ia, e));
        foreach (string sc in Directory.GetFiles(dir, "*.ps1s"))
            foreach (string e in ScriptCompiler.Compile(File.ReadAllText(sc)).Errors) erros.Add(DeLinha(projeto, sc, e));
        avisos.AddRange(SemOrigem(projeto));
        var usados = Api(dir);
        long ram = texto + dados + bss;
        string orc = ps2 ? $"{ram} bytes do código do jogo (o heap do PS2 tem ~16 MB; o MEMMAPA do gate mede)"
            : World.Ps1Budget.RamFromMap(projeto) is { } usada ? $"{ram} bytes de {2048 * 1024 - usada} livres na RAM do último build" : $"{ram} bytes (a RAM livre: não medida, falta o build)";
        return new(erros, usados, texto, dados, bss, orc, avisos);
    }

    /// <summary>O código de fora: todo arquivo da pasta (menos o que a engine gera) precisa da origem e da licença no origem.json.</summary>
    public static List<string> SemOrigem(string projeto)
    {
        string dir = Path.Combine(projeto, GanchosDoJogo.Pasta);
        string arq = Path.Combine(dir, ArquivoOrigem);
        JsonObject reg = File.Exists(arq) ? JsonNode.Parse(File.ReadAllText(arq))?.AsObject() ?? [] : [];
        var proprios = new[] { GanchosDoJogo.Cabecalho, GanchosDoJogo.ArquivoVersao, LinguagensDoConsole.ArquivoEscolha, ArquivoOrigem };
        var r = new List<string>();
        foreach (string f in Directory.GetFiles(dir).Select(Path.GetFileName).OfType<string>().Where(f => !proprios.Contains(f)).OrderBy(f => f, StringComparer.Ordinal))
        {
            JsonNode? o = reg[f];
            string origem = o?["origem"]?.GetValue<string>() ?? "", licenca = o?["licenca"]?.GetValue<string>() ?? "";
            if (origem.Length == 0 || (origem != "proprio" && licenca.Length == 0))
                r.Add($"codigo/{f}: diga a origem (proprio, ia ou de fora) e, se de fora, a licença no codigo/{ArquivoOrigem}");
        }
        return r;
    }

    private static List<string> Api(string dir) =>
        Directory.GetFiles(dir, "*.c").SelectMany(File.ReadAllLines)
            .SelectMany(l => GanchosDoJogo.Api.Where(g => Regex.IsMatch(l, @"^\s*[\w\s\*]+\b" + g.Nome + @"\s*\(")).Select(g => g.Nome))
            .Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();

    private static ErroDeCodigo DeLinha(string projeto, string arq, string e)
    {
        Match m = Regex.Match(e, @"linha (\d+): (.*)");
        return new(Rel(projeto, arq), m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0, m.Success ? m.Groups[2].Value : e);
    }

    private static string Rel(string projeto, string f) => Path.GetRelativePath(projeto, f).Replace('\\', '/');

    private static (int, string) Rodar(string exe, IReadOnlyList<string> args)
    {
        var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string a in args) psi.ArgumentList.Add(a);
        psi.Environment["PATH"] = Path.GetDirectoryName(exe) + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        using Process p = Process.Start(psi) ?? throw new InvalidOperationException(exe + " não abriu");
        Task<string> o = p.StandardOutput.ReadToEndAsync(), e = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(120_000))
        {
            p.Kill(true);
            return (-1, "passou de 120 s");
        }
        return (p.ExitCode, o.Result + e.Result);
    }

    [GeneratedRegex(@"^[^\n]*?:(\d+):\d+: (?:fatal )?error: ([^\n]*)", RegexOptions.Multiline)]
    private static partial Regex ReErroGcc();

    [GeneratedRegex(@"^\s*(\d+)\s+(\d+)\s+(\d+)\s+\d+", RegexOptions.Multiline)]
    private static partial Regex ReSize();

    [GeneratedRegex(@":(\d+): (.*)")]
    private static partial Regex ReErroLua();
}
