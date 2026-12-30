using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ps1Engine.Core.Build;

namespace Ps1Engine.Cli;

/// <summary>
/// F12: comandos para um agente de IA criar jogos pela linha de comando (ver docs/IA_CRIANDO_JOGOS.md).
/// <list type="bullet">
/// <item><c>ps1cli run [projeto] [--seconds N] [--until MARCADOR]... [--sem-build] [--json]</c>: compila, roda no
/// DuckStation (tools/verify/run_game.py, o mesmo boot do gate) e devolve os autotestes e a sonda da tela.</item>
/// <item><c>ps1cli describe [projeto] --json</c>: limites, formatos, arquivos do projeto, linguagens, comandos e a API C
/// lida dos cabeçalhos do projeto.</item>
/// </list>
/// </summary>
public static partial class Program
{
    private static readonly JsonSerializerOptions DescribeJson = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions RunJson = new()
    {
        WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static string ProjectArg(string[] args) =>
        Path.GetFullPath(args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)) ?? Path.Combine("projects", "MeuJogoPS1"));

    /// <summary>A pasta do repositório (onde está tools/verify), subindo a partir do executável e da pasta atual.</summary>
    private static string? RepoRoot()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (DirectoryInfo? d = new(start); d != null; d = d.Parent)
            {
                if (File.Exists(Path.Combine(d.FullName, "tools", "verify", "run_game.py"))) return d.FullName;
            }
        }
        return null;
    }

    private static int ExecuteRun(string[] args, bool isJson)
    {
        string project = ProjectArg(args.Where((a, i) => i == 0 || !IsValueOf(args, i)).ToArray());
        // (DT-406, 22/10) o mesmo prazo da rodada "jogo" do gate (emulator.py): os autotestes do começo e uma cena no
        // começo do jogo passavam dos 60 s de antes ("marcadores ausentes: FRAME 240"); o run para assim que chega
        int seconds = 165;
        var until = new List<string>();
        bool build = true;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--seconds" && i + 1 < args.Length && int.TryParse(args[i + 1], out int s)) seconds = Math.Clamp(s, 10, 600);
            else if (args[i] == "--until" && i + 1 < args.Length) until.Add(args[i + 1]);
            else if (args[i] == "--sem-build") build = false;
        }
        var outp = new JsonObject { ["command"] = "run", ["project"] = project };
        if (build)
        {
            Ps1BuildResult b = Ps1ProjectBuilder.BuildProject(project, isJson ? null : Console.WriteLine);
            outp["build"] = new JsonObject
            {
                ["success"] = b.Success, ["ms"] = b.DurationMs,
                ["errors"] = new JsonArray([.. b.Errors.Select(e => (JsonNode)e!)]),
                ["diagnostics"] = new JsonArray([.. b.Diagnostics.Where(d => d.Severity == "error").Select(d => (JsonNode)$"{d.File}:{d.Line}: {d.Message}"!)]),
            };
            if (!b.Success)
            {
                outp["success"] = false;
                return Emit(outp, isJson, 1, "[BUILD FALHOU] " + string.Join("; ", b.Errors.Take(3)));
            }
        }
        string? root = RepoRoot();
        string cue = Path.Combine(project, "output", "game.cue");
        if (root == null)
        {
            outp["success"] = false;
            return Emit(outp, isJson, 2, "tools/verify/run_game.py não encontrado (rode de dentro do repositório)");
        }
        var psi = new ProcessStartInfo("python") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        psi.ArgumentList.Add(Path.Combine(root, "tools", "verify", "run_game.py"));
        psi.ArgumentList.Add(cue);
        psi.ArgumentList.Add("--seconds");
        psi.ArgumentList.Add(seconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (until.Count > 0)
        {
            psi.ArgumentList.Add("--until");
            foreach (string u in until) psi.ArgumentList.Add(u);
        }
        psi.ArgumentList.Add("--shots");
        psi.ArgumentList.Add(Path.Combine(project, "build", "telas"));
        psi.ArgumentList.Add("--json");
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        using Process? p = Process.Start(psi);
        if (p == null)
        {
            outp["success"] = false;
            return Emit(outp, isJson, 2, "não deu para iniciar o python");
        }
        string stdout = p.StandardOutput.ReadToEnd();
        string stderr = p.StandardError.ReadToEnd();
        p.WaitForExit();
        JsonNode? run;
        try
        {
            run = JsonNode.Parse(stdout);
        }
        catch (JsonException)
        {
            run = new JsonObject { ["ok"] = false, ["reason"] = "saída do run_game.py ilegível: " + (stderr.Length > 0 ? stderr : stdout) };
        }
        outp["emulator"] = run;
        bool ok = run?["ok"]?.GetValue<bool>() == true;
        outp["success"] = ok;
        string summary = ok ? "[RODOU] " + cue : "[FALHOU] " + (run?["reason"]?.GetValue<string>() ?? "?");
        return Emit(outp, isJson, ok ? 0 : 1, summary, run);
    }

    private static bool IsValueOf(string[] args, int i) => i > 0 && (args[i - 1] is "--seconds" or "--until" or "--modelo" or "--emulador" or "--id" or "--genero");

    private static int Emit(JsonObject o, bool isJson, int code, string summary, JsonNode? run = null)
    {
        if (isJson)
        {
            Console.WriteLine(o.ToJsonString(RunJson));
            return code;
        }
        Console.WriteLine(summary);
        if (run?["markers"] is JsonObject markers)
        {
            foreach (var (name, v) in markers.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                Console.WriteLine($"  {v?["status"],-4} {name}");
            }
        }
        return code;
    }

    /// <summary>
    /// ps1cli vivo iniciar|atualizar|parar [projeto]: atualização ao vivo (LiveSession). iniciar = compila no modo ao vivo,
    /// liga o PCDrv só para os discos da engine e abre o DuckStation; atualizar = manda a versão nova (o jogo recarrega a
    /// sala sem reiniciar); parar = devolve a configuração do emulador (o próximo build volta ao modo normal sozinho).
    /// </summary>
    private static int ExecuteLive(string[] args, bool isJson)
    {
        string sub = args.Length > 0 ? args[0].ToLowerInvariant() : string.Empty;
        string project = ProjectArg(args.Skip(1).ToArray());
        var o = new JsonObject { ["command"] = "vivo " + sub, ["project"] = project };
        switch (sub)
        {
            case "atualizar":
                {
                    LiveUpdateResult u = LiveSession.Update(project, isJson ? null : Console.WriteLine);
                    o["success"] = u.Ok;
                    o["version"] = u.Version;
                    o["changed"] = new JsonArray([.. u.Changed.Select(c => (JsonNode)c!)]);
                    o["problems"] = new JsonArray([.. u.Problems.Select(c => (JsonNode)c!)]);
                    return Emit(o, isJson, u.Ok ? 0 : 1, u.Ok ? $"[AO VIVO] versão {u.Version}: {u.Changed.Count} arquivo(s)" : "[FALHOU] " + string.Join("; ", u.Problems.Take(3)));
                }
            case "iniciar":
                {
                    var problems = new List<string>();
                    string emu = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? string.Empty, "Programs", "DuckStation", "duckstation-qt-x64-ReleaseLTCG.exe");
                    emu = Environment.GetEnvironmentVariable("PS1_DUCKSTATION") ?? emu;
                    using Process? p = LiveSession.Start(project, emu, problems, isJson ? null : Console.WriteLine);
                    o["success"] = p != null;
                    o["problems"] = new JsonArray([.. problems.Select(c => (JsonNode)c!)]);
                    return Emit(o, isJson, p != null ? 0 : 1, p != null ? "[AO VIVO] DuckStation aberto; use 'ps1cli vivo atualizar' a cada mudança" : "[FALHOU] " + string.Join("; ", problems.Take(3)));
                }
            case "parar":
                LiveSession.DisablePcDrv();
                o["success"] = true;
                return Emit(o, isJson, 0, "[AO VIVO] parado: configuração do emulador devolvida; o próximo build volta ao modo normal");
            default:
                Console.Error.WriteLine("Uso: ps1cli vivo iniciar|atualizar|parar [projeto] [--json]");
                return 2;
        }
    }

    /// <summary>
    /// ps1cli pilha [projeto]: o pior caminho de pilha do último build (os build/*.ci do GCC) contra a RAM livre entre o
    /// fim das variáveis e o topo da pilha. Código 0 = cabe com a folga; 1 = não cabe, recursão ou sem build.
    /// </summary>
    /// <summary>
    /// NC1 (28/11/2026): <c>ps1cli ram [projeto]</c>: o mapa da RAM do PS1 do último build do projeto (o
    /// <c>build/output.map</c>; o gate do emulador lê o do disco, <c>make FINAL=1</c>): as regiões dos 2 MB, a scratchpad, o
    /// malloc/free no código do jogo e o piso da sobra. O mesmo texto do log do build no Studio. Sai 1 quando reprova.
    /// </summary>
    private static int ExecuteRam(string[] args)
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false); // o gate do emulador lê a tabela em UTF-8
        string project = ProjectArg(args);
        RamMapaResultado? r = RamMapa.Ler(project, new ToolchainManager().CheckPs1().Gcc.Path);
        if (r == null)
        {
            Console.Error.WriteLine("✖ sem o build/output.map: compile o projeto (ps1cli build) antes");
            return 2;
        }
        Console.Write(RamMapa.Tabela(r));
        return r.Ok ? 0 : 1;
    }

    /// <summary>
    /// ES12 (28/11/2026): <c>ps1cli console-teste</c> lista os commits que ainda não rodaram no console (desde a marca em
    /// <c>dados/teste_no_console.json</c>); <c>ps1cli console-teste marcar ["o que foi testado"]</c> marca o commit atual.
    /// </summary>
    private static int ExecuteConsoleTeste(string[] args)
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        string? repo = WorkspaceLocator.FindRoot();
        if (repo == null)
        {
            Console.Error.WriteLine("✖ não achei a pasta do repositório");
            return 2;
        }
        if (args.Length > 0 && args[0] == "marcar")
        {
            TesteNoConsoleMarca? m = TesteNoConsole.Marcar(repo, string.Join(' ', args.Skip(1)));
            if (m == null)
            {
                Console.Error.WriteLine("✖ sem o git: não deu para marcar");
                return 1;
            }
            Console.WriteLine($"✔ o commit {m.Commit} marcado como testado no console ({m.Data})");
        }
        Console.WriteLine(TesteNoConsole.Texto(repo));
        return 0;
    }

    private static int ExecuteStack(string[] args, bool isJson)
    {
        // P39: --ps2 lê a engine do PS2 (ou um projeto dela) contra o _stack_size do linkfile
        bool ps2 = args.Contains("--ps2");
        string project = ProjectArg(args.Where(a => a != "--ps2").ToArray());
        StackReport? r = ps2 ? Ps1Engine.Core.Ps2.Ps2Pilha.Analisar(project) : StackCheck.Analyze(project);
        if (r == null)
        {
            string why = ps2 ? "sem build/*.ci ou sem o _stack_size no linkfile: compile a engine do PS2 (o Makefile com -fstack-usage -fcallgraph-info=su)"
                             : "sem build/*.ci: compile o projeto (o Makefile precisa de -fstack-usage -fcallgraph-info=su)";
            if (isJson) Console.WriteLine(JsonSerializer.Serialize(new { ok = false, error = why }, DescribeJson));
            else Console.Error.WriteLine("✖ " + why);
            return 1;
        }
        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                ok = r.Ok,
                worstBytes = r.WorstBytes,
                freeBytes = r.FreeBytes,
                marginBytes = StackReport.Margin,
                path = r.Path.Select(p => new { function = p.Function, bytes = p.Bytes }),
                indirectCalls = r.IndirectCalls,
                recursion = r.Recursion,
                outsideGraph = r.Unknown,
                functions = r.Functions,
            }, DescribeJson));
        }
        else
        {
            Console.WriteLine((r.Ok ? "✔ " : "✖ ") + StackCheck.Describe(r));
            foreach ((string f, int b) in r.Path) Console.WriteLine($"   {b,6} bytes  {f}");
            if (r.Recursion.Count > 0) Console.WriteLine("   recursão (o grafo não tem fim): " + string.Join(", ", r.Recursion));
        }
        return r.Ok ? 0 : 1;
    }

    /// <summary>
    /// ps1cli animacoes [projeto]: os personagens do projeto (characters/ e cenas) ganham as animações novas do personagem
    /// pronto de que vieram (ex.: "pular"); as que já têm ficam como estão. Código 0 sempre (nada a fazer também é ok).
    /// </summary>
    private static int ExecuteUpdateClips(string[] args, bool isJson)
    {
        string project = ProjectArg(args);
        var report = Ps1Engine.Core.Scene.CharacterPresets.UpdateProjectFiles(project);
        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { ok = true, updated = report.Select(r => new { file = r.File, character = r.Character, added = r.Added }) }, DescribeJson));
        }
        else if (report.Count == 0)
        {
            Console.WriteLine("✔ Todos os personagens já têm as animações do modelo.");
        }
        else
        {
            foreach (var (file, character, added) in report) Console.WriteLine($"✔ {file}: '{character}' ganhou {string.Join(", ", added)}");
        }
        return 0;
    }

    /// <summary>
    /// ps1cli fita gravar|parar|repetir [projeto] [--fita arquivo] [--seconds N]: grava uma partida (o DuckStation abre
    /// com o build de gravação), para (a fita vai para fitas/ do projeto) e repete sem janela (REPLAYTEST + gráfico).
    /// </summary>
    private static int ExecuteTape(string[] args, bool isJson)
    {
        string sub = args.FirstOrDefault() ?? "";
        string[] rest = args.Skip(1).ToArray();
        string? tapeArg = null;
        int seconds = 180;
        var plain = new List<string>();
        for (int i = 0; i < rest.Length; i++)
        {
            if (rest[i] == "--fita" && i + 1 < rest.Length) tapeArg = rest[++i];
            else if (rest[i] == "--seconds" && i + 1 < rest.Length) seconds = int.Parse(rest[++i], System.Globalization.CultureInfo.InvariantCulture);
            else plain.Add(rest[i]);
        }
        string project = ProjectArg([.. plain]);
        var o = new JsonObject { ["command"] = "fita " + sub, ["project"] = project };
        var problems = new List<string>();
        switch (sub)
        {
            case "gravar":
            {
                string emu = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? string.Empty, "Programs", "DuckStation", "duckstation-qt-x64-ReleaseLTCG.exe");
                emu = Environment.GetEnvironmentVariable("PS1_DUCKSTATION") ?? emu;
                using Process? p = TapeSession.StartRecording(project, emu, problems, isJson ? null : Console.WriteLine);
                o["success"] = p != null;
                return Emit(o, isJson, p != null ? 0 : 1, p != null ? "[GRAVANDO] jogue no DuckStation a partir da tela de início; 'ps1cli fita parar' termina" : "[FALHOU] " + string.Join("; ", problems.Take(3)));
            }
            case "parar":
            {
                string? tape = TapeSession.StopRecording(project, TimeSpan.FromSeconds(20), problems);
                o["success"] = tape != null;
                o["tape"] = tape;
                if (tape != null && TapeSession.ReadHeader(tape) is { } h) o["frames"] = h.Frames;
                return Emit(o, isJson, tape != null ? 0 : 1, tape != null ? "[FITA] " + tape : "[FALHOU] " + string.Join("; ", problems));
            }
            case "repetir":
            {
                string? tape = tapeArg ?? TapeSession.Latest(project);
                string? root = RepoRoot();
                if (tape == null || !File.Exists(tape) || root == null)
                {
                    o["success"] = false;
                    return Emit(o, isJson, 1, tape == null ? "[FALHOU] nenhuma fita em fitas/ (grave uma com 'ps1cli fita gravar')" : "[FALHOU] fita ou tools/verify não encontrados");
                }
                TapeReplayResult r = TapeSession.Replay(project, tape, root, seconds, isJson ? null : Console.WriteLine);
                o["success"] = r.Ok;
                o["tape"] = tape;
                o["frames"] = r.Frames;
                o["verdict"] = r.Detail;
                o["chart"] = r.ChartPath;
                o["summary"] = r.Summary;
                return Emit(o, isJson, r.Ok ? 0 : 1, (r.Ok ? "[REPETIU] " : "[FALHOU] ") + r.Detail + (r.ChartPath != null ? " — gráfico: " + r.ChartPath : ""));
            }
            default:
                o["success"] = false;
                return Emit(o, isJson, 2, "use: ps1cli fita gravar|parar|repetir [projeto] [--fita arquivo] [--seconds N]");
        }
    }

    private static int ExecuteDescribe(string[] args, bool isJson)
    {
        string project = ProjectArg(args);
        EngineDescription d = EngineDescription.Build(project);
        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(d, DescribeJson));
            return 0;
        }
        Console.WriteLine($"{d.Engine} — projeto {project}");
        Console.WriteLine("Comandos:");
        foreach (string c in d.Commands) Console.WriteLine("  " + c);
        Console.WriteLine($"API do jogo: {d.RuntimeApi.Sum(h => h.Functions.Count)} funções em {d.RuntimeApi.Count} cabeçalhos (use --json para a lista).");
        return 0;
    }
}
