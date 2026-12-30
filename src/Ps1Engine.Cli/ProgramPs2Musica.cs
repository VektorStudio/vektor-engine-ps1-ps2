using System.Globalization;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Cli;

/// <summary>
/// <c>ps1cli ps2 compor &lt;nome&gt; [projeto] [--estilo E] [--tom T] [--bpm B] [--compassos C] [--semente S]</c> (item
/// 49i): o compositor de músicas grava assets/musica/&lt;nome&gt;.mid, a faixa &lt;nome&gt; do jogo (no Lua,
/// <c>ps2.musica("nome")</c>).
/// </summary>
public static partial class Program
{
    /// <summary><c>ps1cli ps2 sons [projeto] [--efeitos blip,confirmar,...] [--ambientes vento,agua,...]</c>: os efeitos do
    /// sintetizador do Studio (assets/sons/&lt;id&gt;.vag) e os laços de ambiente (assets/sons/amb_&lt;id&gt;.vag, item 49j).</summary>
    private static int ExecuteSonsPs2(string[] args, string root)
    {
        string? Opt(string n)
        {
            int i = Array.FindIndex(args, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        var livres = args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !args[i - 1].StartsWith("--", StringComparison.Ordinal))).ToList();
        string projeto = Path.GetFullPath(livres.Count > 0 ? livres[0] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
        string[] efeitos = (Opt("--efeitos") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string[] ambientes = (Opt("--ambientes") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (efeitos.Length + ambientes.Length == 0)
        {
            Console.Error.WriteLine("Uso: ps1cli ps2 sons [projeto] [--efeitos " + string.Join(",", Ps1Engine.Core.Audio.SoundSynth.Presets.Select(p => p.Id)) +
                                    "] [--ambientes " + string.Join(",", Ps1Engine.Core.Audio.AmbienteSynth.Lacos.Select(l => l.Id)) + "]");
            return 2;
        }
        try
        {
            foreach (string e in efeitos) Console.WriteLine("[PS2 SOM OK] " + Path.GetRelativePath(projeto, Ps2Projeto.AdicionarSomSintetizado(projeto, e)));
            foreach (string a in ambientes) Console.WriteLine("[PS2 SOM OK] " + Path.GetRelativePath(projeto, Ps2Projeto.AdicionarAmbiente(projeto, a)));
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }

    /// <summary><c>ps1cli ps2 musica-ia &lt;nome&gt; [projeto] [--clima C | --descricao "..."] [--segundos S] [--semente N]</c>: a
    /// música por IA (o ACE-Step, item 42a) em assets/musica/&lt;nome&gt;.ogg.</summary>
    private static int ExecuteMusicaIaPs2(string[] args, string root)
    {
        string? Opt(string n)
        {
            int i = Array.FindIndex(args, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        int Num(string n, int padrao) => int.TryParse(Opt(n), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : padrao;
        var livres = args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !args[i - 1].StartsWith("--", StringComparison.Ordinal))).ToList();
        if (livres.Count == 0)
        {
            Console.Error.WriteLine($"Uso: ps1cli ps2 musica-ia <nome> [projeto] [--clima {string.Join("|", Ps2MusicaIa.Climas.Select(c => c.Nome))} | --descricao \"...\"] [--segundos S] [--semente N]");
            return 2;
        }
        string projeto = Path.GetFullPath(livres.Count > 1 ? livres[1] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
        string clima = Opt("--clima") ?? "terror";
        string descricao = Opt("--descricao") ?? Ps2MusicaIa.Climas.FirstOrDefault(c => c.Nome == clima).Descricao ?? "";
        var ia = new Ps2MusicaIa(root, new Ps1Engine.Core.Producao.IaExecutorProcesso());
        var r = ia.GerarAsync(projeto, livres[0], new PedidoMusicaIa { Descricao = descricao, Segundos = Num("--segundos", 60), Semente = Num("--semente", 1) },
            l => { if (l.StartsWith("ACESTEP", StringComparison.Ordinal)) Console.WriteLine(l); }).GetAwaiter().GetResult();
        Console.WriteLine((r.Ok ? "[PS2 MUSICA IA OK] " : "[PS2 MUSICA IA FAIL] ") + r.Mensagem);
        return r.Ok ? 0 : 1;
    }

    /// <summary>ps1cli ps2 script "pedido" [--modelo qwen25|qwen3] [--saida arquivo.lua]: o script do jogo pela IA de código,
    /// conferido no Lua do PC (o mesmo gerador da aba 📜 Lógica (Lua) do Studio).</summary>
    private static int ExecuteScriptIaPs2(string[] args, string root)
    {
        string? Opt(string n)
        {
            int i = Array.FindIndex(args, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        var livres = args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !args[i - 1].StartsWith("--", StringComparison.Ordinal))).ToList();
        if (livres.Count == 0)
        {
            Console.Error.WriteLine("Uso: ps1cli ps2 script \"pedido\" [--modelo qwen25|qwen3] [--saida arquivo.lua]");
            return 2;
        }
        var ia = new Ps2ScriptIa(root, new Ps1Engine.Core.Producao.IaExecutorProcesso()) { ModeloForcado = Opt("--modelo") };
        var t0 = System.Diagnostics.Stopwatch.StartNew();
        Ps2ScriptGerado r = ia.Gerar(livres[0], l => Console.WriteLine("  " + l)).GetAwaiter().GetResult();
        if (Opt("--saida") is { } saida) File.WriteAllText(saida, r.Script);
        Console.WriteLine(r.Script);
        Console.WriteLine($"[PS2 SCRIPT IA {(r.Ok ? "OK" : "FAIL")}] {ia.NomeModelo}, {r.Tentativas} tentativa(s), {t0.Elapsed.TotalSeconds:0} s: {r.Conferencia}");
        return r.Ok ? 0 : 1;
    }

    private static int ExecuteComporPs2(string[] args, string root)
    {
        string? Opt(string n)
        {
            int i = Array.FindIndex(args, a => a.Equals(n, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        int Num(string n, int padrao) => int.TryParse(Opt(n), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : padrao;
        var livres = args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !args[i - 1].StartsWith("--", StringComparison.Ordinal))).ToList();
        if (livres.Count == 0)
        {
            Console.Error.WriteLine($"Uso: ps1cli ps2 compor <nome> [projeto] [--estilo {string.Join("|", Ps2Compositor.Estilos)}] [--tom 0-11] [--bpm B] [--compassos C] [--semente S]");
            return 2;
        }
        string projeto = Path.GetFullPath(livres.Count > 1 ? livres[1] : Path.Combine(root, "projects_ps2", "MeuJogoPS2"));
        var pedido = new PedidoMusica
        {
            Estilo = Opt("--estilo") ?? "calmo", Tom = Num("--tom", 0), Bpm = Num("--bpm", 0), Compassos = Num("--compassos", 16), Semente = Num("--semente", 1),
        };
        try
        {
            var (arq, m) = Ps2Compositor.Salvar(projeto, livres[0], pedido);
            Console.WriteLine($"[PS2 COMPOR OK] {Path.GetRelativePath(projeto, arq)}: {m.Resumo}");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }
}
