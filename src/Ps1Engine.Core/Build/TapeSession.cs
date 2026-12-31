using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Ps1Engine.Core.Build;

/// <summary>Resultado de uma repetição: se o estado bateu, o gráfico e o resumo do custo por quadro.</summary>
public sealed record TapeReplayResult(bool Ok, string Detail, string? ChartPath, int Frames, string Summary);

/// <summary>
/// Gravar e repetir uma partida (ideia do playtest do PSoXide; código próprio; o jogo é o tape.c):
/// <list type="bullet">
/// <item><see cref="StartRecording"/>: compila o build de gravação (PS1_HOTRELOAD + PS1_RECORD), liga o PCDrv e abre o
/// DuckStation: a pessoa joga a partir da tela de início;</item>
/// <item><see cref="StopRecording"/>: escreve "parar" em FITA.TXT na pasta do PC; o jogo grava FITA.BIN, que vai para
/// <c>fitas/partida_AAAAMMDD_HHMMSS.fita</c> do projeto;</item>
/// <item><see cref="Replay"/>: põe a fita no CD do build de repetição (PS1_REPLAY), roda sem janela pelo
/// tools/verify/run_game.py, confere o REPLAYTEST (o estado no fim igual ao gravado) e gera o gráfico do custo por
/// quadro (tools/verify/vblank_chart.py) em <c>build/fita_grafico.html</c>.</item>
/// </list>
/// Ver docs/GRAVAR_E_REPETIR.md.
/// </summary>
public static class TapeSession
{
    public const string Folder = "fitas";
    public const string Extension = ".fita";

    /// <summary>O modo demonstração (item 58, 4b): a fita no disco que a tela de início toca sozinha.</summary>
    public const string DemoFile = "DEMO.BIN";

    /// <summary>A maior demonstração (o tape.c guarda até 3600 quadros: 60 s a 60 quadros por segundo).</summary>
    public const int DemoMaxFrames = 3600;

    /// <summary>
    /// Põe a fita no disco como a demonstração (cd/DEMO.BIN); o jogo a toca com a tela de início parada (os segundos do
    /// roteiro, "demoSeconds"). Devolve o caminho no disco, ou null com o motivo em problems.
    /// </summary>
    public static string? UseAsDemo(string projectDir, string tapePath, List<string> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);
        if (!File.Exists(tapePath) || ReadHeader(tapePath) is not { } h)
        {
            problems.Add("não é uma fita (PS1FITA1 ou PS1FITA2)");
            return null;
        }
        if (h.Frames < 1 || h.Frames > DemoMaxFrames)
        {
            problems.Add($"a demonstração vai até {DemoMaxFrames} quadros (60 s); a fita tem {h.Frames}");
            return null;
        }
        string dest = Path.Combine(projectDir, "cd", DemoFile);
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        File.Copy(tapePath, dest, overwrite: true);
        return dest;
    }

    /// <summary>A fita mais nova do projeto, ou null.</summary>
    public static string? Latest(string projectDir)
    {
        string d = Path.Combine(projectDir, Folder);
        return Directory.Exists(d) ? Directory.GetFiles(d, "*" + Extension).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() : null;
    }

    /// <summary>Compila o build de gravação, prepara a pasta do PC e abre o DuckStation. Null com o motivo em problems.</summary>
    public static Process? StartRecording(string projectDir, string emulatorExe, List<string> problems, Action<string>? log = null,
        IReadOnlyList<string>? extraArgs = null)
    {
        ArgumentNullException.ThrowIfNull(problems);
        string vivo = LiveSession.VivoDir(projectDir);
        Directory.CreateDirectory(vivo);
        foreach (string f in new[] { "FITA.TXT", "FITA.BIN" }) File.Delete(Path.Combine(vivo, f));
        string? old = Environment.GetEnvironmentVariable(Ps1ProjectBuilder.TapeModeVariable);
        Environment.SetEnvironmentVariable(Ps1ProjectBuilder.TapeModeVariable, "gravar");
        try
        {
            return LiveSession.Start(projectDir, emulatorExe, problems, log, extraArgs);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Ps1ProjectBuilder.TapeModeVariable, old);
        }
    }

    /// <summary>
    /// Manda o jogo parar a gravação e espera a fita (até <paramref name="timeout"/>). Devolve o caminho da fita no
    /// projeto, ou null com o motivo. Devolve a configuração do emulador (DisablePcDrv) no fim.
    /// </summary>
    public static string? StopRecording(string projectDir, TimeSpan timeout, List<string> problems, string? emulatorSettingsFile = null)
    {
        ArgumentNullException.ThrowIfNull(problems);
        string vivo = LiveSession.VivoDir(projectDir), bin = Path.Combine(vivo, "FITA.BIN");
        try
        {
            File.WriteAllText(Path.Combine(vivo, "FITA.TXT"), "parar\n");
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < timeout)
            {
                // P2: a fita 2 existe desde o começo (o cabeçalho com 0 quadros): pronta quando o fim grava os quadros
                if (File.Exists(bin) && new FileInfo(bin).Length >= 24 && Pronta(bin)) break;
                Thread.Sleep(250);
            }
            if (!File.Exists(bin))
            {
                problems.Add("o jogo não gravou a fita: ele está rodando o build de gravação, com o PCDrv ligado?");
                return null;
            }
            Thread.Sleep(500); // a BIOS do PCDrv grava em pedaços: espera terminar
            string dest = Path.Combine(projectDir, Folder, "partida_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + Extension);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(bin, dest, overwrite: true);
            return dest;
        }
        finally
        {
            File.Delete(Path.Combine(vivo, "FITA.TXT"));
            LiveSession.DisablePcDrv(emulatorSettingsFile);
        }
    }

    /// <summary>Quadros e o resumo do estado gravados no cabeçalho da fita (null se não é uma fita).</summary>
    public static (int Frames, int EndFrame, uint EndHash)? ReadHeader(string tapePath)
    {
        byte[] b = File.ReadAllBytes(tapePath);
        if (b.Length < 24 || System.Text.Encoding.ASCII.GetString(b, 0, 8) is not ("PS1FITA1" or "PS1FITA2")) return null;
        return (BitConverter.ToInt32(b, 8), BitConverter.ToInt32(b, 12), BitConverter.ToUInt32(b, 16));
    }

    /// <summary>
    /// P2 (30/10): a fita terminada: a fita 1 (escrita de uma vez no fim) ou a fita 2 com os quadros no cabeçalho (o jogo
    /// reescreve o cabeçalho ao parar; antes disso ele diz 0 quadros).
    /// </summary>
    public static bool Pronta(string tapePath)
    {
        try
        {
            using var f = new FileStream(tapePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var b = new byte[24];
            if (f.Read(b, 0, 24) < 24) return false;
            string magic = System.Text.Encoding.ASCII.GetString(b, 0, 8);
            return magic == "PS1FITA1" || (magic == "PS1FITA2" && BitConverter.ToInt32(b, 8) > 0);
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// P2: os quadros de uma fita 2 (em trechos) abertos um por um (a fita 1, como está): 12 bytes por quadro, o controle
    /// e os VSyncs. Para conferir e para os testes.
    /// </summary>
    public static List<byte[]> Quadros(string tapePath)
    {
        byte[] b = File.ReadAllBytes(tapePath);
        var r = new List<byte[]>();
        if (b.Length < 24) return r;
        bool v2 = System.Text.Encoding.ASCII.GetString(b, 0, 8) == "PS1FITA2";
        for (int o = 24; o + 12 <= b.Length; o += 12)
        {
            int n = v2 ? Math.Max(1, b[o + 10] | (b[o + 11] << 8)) : 1;
            var q = new byte[12];
            Array.Copy(b, o, q, 0, 10);
            for (int k = 0; k < n; k++) r.Add(q);
        }
        return r;
    }

    /// <summary>Repete a fita sem janela e gera o gráfico. repoRoot: a pasta com tools/verify.</summary>
    public static TapeReplayResult Replay(string projectDir, string tapePath, string repoRoot, int seconds = 180, Action<string>? log = null)
    {
        if (ReadHeader(tapePath) is not { } h) return new TapeReplayResult(false, "não é uma fita (PS1FITA1 ou PS1FITA2)", null, 0, "");
        // P2 (30/10): a fita vai para a pasta do PC (o PCDrv): o build de repetição lê de lá aos pedaços (sem o limite do CD)
        string vivo = LiveSession.VivoDir(projectDir);
        Directory.CreateDirectory(vivo);
        string onDisc = Path.Combine(vivo, "FITA.BIN");
        File.Copy(tapePath, onDisc, overwrite: true);
        string? old = Environment.GetEnvironmentVariable(Ps1ProjectBuilder.TapeModeVariable);
        Environment.SetEnvironmentVariable(Ps1ProjectBuilder.TapeModeVariable, "repetir");
        Ps1BuildResult b;
        try
        {
            b = Ps1ProjectBuilder.BuildProject(projectDir, log);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Ps1ProjectBuilder.TapeModeVariable, old);
        }
        if (!b.Success) return new TapeReplayResult(false, "build de repetição falhou: " + string.Join("; ", b.Errors.Take(3)), null, h.Frames, "");

        var psi = new ProcessStartInfo("python") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        psi.ArgumentList.Add(Path.Combine(repoRoot, "tools", "verify", "run_game.py"));
        psi.ArgumentList.Add(b.CuePath);
        psi.ArgumentList.Add("--seconds");
        psi.ArgumentList.Add(Math.Max(seconds, h.Frames / 60 * 3 / 2 + 120).ToString(CultureInfo.InvariantCulture)); // P2: a partida inteira
        psi.ArgumentList.Add("--until");
        psi.ArgumentList.Add("PS1ENGINE:REPLAYTEST");
        psi.ArgumentList.Add("--json");
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        log?.Invoke($"Repetindo {h.Frames} quadros no DuckStation (sem janela; a fita lida da pasta do PC)...");
        string stdout;
        LiveSession.EnablePcDrv(vivo);
        try
        {
            using Process? p = Process.Start(psi);
            if (p == null) return new TapeReplayResult(false, "não deu para iniciar o python", null, h.Frames, "");
            stdout = p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit();
        }
        finally
        {
            LiveSession.DisablePcDrv();
            File.Delete(onDisc);
        }
        JsonNode? run;
        try
        {
            run = JsonNode.Parse(stdout);
        }
        catch (System.Text.Json.JsonException)
        {
            return new TapeReplayResult(false, "saída do run_game.py ilegível", null, h.Frames, "");
        }
        List<string> tty = run?["tty"]?.AsArray().Select(x => x?.GetValue<string>() ?? "").ToList() ?? [];
        string? verdict = tty.FirstOrDefault(l => l.Contains("REPLAYTEST", StringComparison.Ordinal));
        bool ok = verdict?.Contains("REPLAYTEST OK", StringComparison.Ordinal) == true;

        // gráfico: as linhas VBL vão para o vblank_chart.py
        string chart = Path.Combine(projectDir, "build", "fita_grafico.html");
        string txt = Path.Combine(projectDir, "build", "fita_tty.txt");
        File.WriteAllLines(txt, tty);
        var cp = new ProcessStartInfo("python") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        cp.ArgumentList.Add(Path.Combine(repoRoot, "tools", "verify", "vblank_chart.py"));
        cp.ArgumentList.Add(txt);
        cp.ArgumentList.Add(chart);
        cp.Environment["PYTHONIOENCODING"] = "utf-8";
        using Process? c = Process.Start(cp);
        string summary = c?.StandardOutput.ReadToEnd().Trim() ?? "";
        c?.WaitForExit();
        bool hasChart = c?.ExitCode == 0 && File.Exists(chart);
        return new TapeReplayResult(ok, verdict ?? (run?["reason"]?.GetValue<string>() ?? "sem REPLAYTEST"), hasChart ? chart : null, h.Frames, summary);
    }
}
