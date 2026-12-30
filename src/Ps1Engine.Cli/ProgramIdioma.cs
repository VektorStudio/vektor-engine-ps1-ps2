using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Ps1Engine.Core.World;

namespace Ps1Engine.Cli;

/// <summary>
/// E3 (27/10): <c>ps1cli idioma iniciar|traduzir &lt;projeto&gt;</c>. O <c>iniciar</c> cria o <c>traducao_en.json</c> com os
/// textos que o jogo mostra (dos dados do último build); o <c>traduzir</c> pede à IA de texto local (o llama.cpp do
/// <c>tools/ia</c>; o Qwen2.5-Coder 14B quando está lá, senão o Qwen2.5 1.5B; o 30B saiu em 24/11) o inglês dos que faltam, em lotes de linhas
/// seguidas (as vizinhas dão o contexto: uma frase que continua na linha de baixo continua em inglês) e grava depois de
/// cada lote. Depois, o build gera a tabela e o jogo ganha o item IDIOMA nas Opções.
/// </summary>
public static partial class Program
{
    private static int ExecuteIdioma(string[] args)
    {
        if (args.Length < 2 || args[0] is not ("iniciar" or "traduzir"))
        {
            Console.Error.WriteLine("Uso: ps1cli idioma iniciar <projeto>     (cria o traducao_en.json com os textos do jogo; rode depois de um build)");
            Console.Error.WriteLine("     ps1cli idioma traduzir <projeto> [--lote 16] [--modelo arquivo.gguf]  (a IA local traduz o que falta)");
            return 2;
        }
        string proj = Path.GetFullPath(args[1]);
        if (!Directory.Exists(Path.Combine(proj, "src")))
        {
            Console.Error.WriteLine($"{proj} não é um projeto de PS1 (sem a pasta src).");
            return 1;
        }
        ArquivoTraducao a = Idiomas.Ler(proj) ?? new ArquivoTraducao();
        List<string> agora = Idiomas.Coletar(proj);
        if (args[0] == "iniciar")
        {
            // o iniciar arruma o arquivo: só os textos que o jogo mostra hoje, na ordem do jogo (as traduções feitas ficam)
            var prontos = a.Textos.GroupBy(t => t.Pt, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().En, StringComparer.Ordinal);
            a.Textos = [.. agora.Where(s => !Idiomas.DaEngine.ContainsKey(s)).Select(s => new TextoTraduzido { Pt = s, En = prontos.GetValueOrDefault(s, "") })];
        }
        var tem = new HashSet<string>(a.Textos.Select(t => t.Pt), StringComparer.Ordinal);
        foreach (string s in agora.Where(s => !tem.Contains(s) && !Idiomas.DaEngine.ContainsKey(s))) a.Textos.Add(new TextoTraduzido { Pt = s });
        Idiomas.Gravar(proj, a);
        Console.WriteLine($"{Idiomas.Arquivo}: {a.Textos.Count} textos, {a.Textos.Count(t => t.En.Length == 0)} sem tradução.");
        if (args[0] == "iniciar") return 0;

        string? Opt(string n) => Array.IndexOf(args, n) is int i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        int lote = int.TryParse(Opt("--lote"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int l) && l > 0 ? l : 16;
        string? raiz = AcharRaiz(proj);
        if (raiz == null)
        {
            Console.Error.WriteLine("Não achei a pasta tools/ia (a IA local) subindo a partir do projeto.");
            return 1;
        }
        var f = Ps1Engine.Core.Producao.IaFerramentas.DoRepositorio(raiz);
        string modelo = Opt("--modelo") is { } m ? f.Modelo(m)
            : new[] { Ps1Engine.Core.Ps2.Ps2ScriptIa.Modelo, Ps1Engine.Core.Producao.IaFerramentas.ModeloTexto }.Select(f.Modelo).FirstOrDefault(File.Exists) ?? "";
        if (!File.Exists(f.Llama) || !File.Exists(modelo))
        {
            Console.Error.WriteLine($"A IA de texto não está instalada ({f.Llama} / {modelo}).");
            return 1;
        }
        Console.WriteLine($"IA: {Path.GetFileName(modelo)}.");
        int feitos = 0;
        for (int i = 0; i < a.Textos.Count; i++)
        {
            if (a.Textos[i].En.Length > 0) continue;
            // o lote: estas linhas e as seguintes sem tradução (até o tamanho do lote), com as vizinhas de antes como contexto
            var idx = new List<int>();
            for (int k = i; k < a.Textos.Count && idx.Count < lote; k++)
            {
                if (a.Textos[k].En.Length == 0) idx.Add(k);
                else break;
            }
            var antes = Enumerable.Range(Math.Max(0, i - 3), i - Math.Max(0, i - 3)).Select(k => a.Textos[k]).ToList();
            Dictionary<int, string> r = Traduzir(f.Llama, modelo, antes, idx.Select(k => a.Textos[k].Pt).ToList());
            foreach (var (n, en) in r)
            {
                if (n < 1 || n > idx.Count) continue;
                a.Textos[idx[n - 1]].En = en;
                feitos++;
            }
            Idiomas.Gravar(proj, a);
            Console.WriteLine($"  {Math.Min(i + idx.Count, a.Textos.Count)}/{a.Textos.Count}: {r.Count} de {idx.Count} traduzidos");
            i += idx.Count - 1;
        }
        Console.WriteLine($"Traduzidos agora: {feitos}. Faltam: {a.Textos.Count(t => t.En.Length == 0)}. Confira o {Idiomas.Arquivo} e rode o build.");
        return 0;
    }

    private static string? AcharRaiz(string dir)
    {
        for (DirectoryInfo? d = new(dir); d != null; d = d.Parent)
        {
            if (Directory.Exists(Path.Combine(d.FullName, "tools", "ia"))) return d.FullName;
        }
        return null;
    }

    private static readonly Regex LinhaTraduzida = new(@"^\s*(\d+)\s*\|\s*(.*?)\s*$", RegexOptions.Compiled);

    /// <summary>Um lote: as linhas numeradas, o modelo responde "N|texto" (a mesma quantidade de linhas, até 34 letras).</summary>
    private static Dictionary<int, string> Traduzir(string llama, string modelo, List<TextoTraduzido> contexto, List<string> linhas)
    {
        var sb = new StringBuilder();
        sb.Append("<|im_start|>system\nYou translate the text of a PlayStation 1 horror game from Brazilian Portuguese to English. ");
        sb.Append("Each numbered line is shown on its own line on the screen; consecutive lines often continue the same sentence, so translate them together and split the English the same way. ");
        sb.Append("Rules: keep exactly one output line per input line, in the form N|text; at most 34 characters per line; keep the same capitalization style ");
        sb.Append("(UPPERCASE stays UPPERCASE); keep names (CLAIRE, ARTHUR, OTIS, HANNAH, HOLLOW CREEK), numbers and symbols like [X] or : as they are; ");
        sb.Append("no accents; answer with the lines only.<|im_end|>\n<|im_start|>user\n");
        if (contexto.Count > 0)
        {
            sb.Append("Previous lines (already translated, for context):\n");
            foreach (TextoTraduzido t in contexto) sb.Append(t.Pt).Append(" => ").Append(t.En).Append('\n');
            sb.Append('\n');
        }
        sb.Append("Translate:\n");
        for (int i = 0; i < linhas.Count; i++) sb.Append(i + 1).Append('|').Append(linhas[i].Replace("\n", " ", StringComparison.Ordinal)).Append('\n');
        sb.Append("<|im_end|>\n<|im_start|>assistant\n");
        var psi = new ProcessStartInfo(llama)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (string x in new[] { "-m", modelo, "-p", sb.ToString(), "-n", (linhas.Count * 40 + 64).ToString(CultureInfo.InvariantCulture),
                     "-no-cnv", "--no-display-prompt", "--temp", "0.2", "-ngl", "99" }) psi.ArgumentList.Add(x);
        using var p = Process.Start(psi)!;
        p.ErrorDataReceived += (_, _) => { };
        p.BeginErrorReadLine();
        string saida = p.StandardOutput.ReadToEnd();
        p.WaitForExit(600_000);
        var r = new Dictionary<int, string>();
        foreach (string linha in saida.Split('\n'))
        {
            Match m = LinhaTraduzida.Match(linha);
            if (!m.Success) continue;
            string en = GameFlowDef.ForBiosFont(m.Groups[2].Value.Replace("[end of text]", "", StringComparison.Ordinal).Trim());
            if (en.Length > 0 && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && !r.ContainsKey(n)) r[n] = en;
        }
        return r;
    }
}
