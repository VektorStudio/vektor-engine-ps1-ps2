using System.Diagnostics;
using System.Text;

namespace Ps1Engine.Core.Build;

/// <summary>Resultado de um processo externo. Nunca esconde falhas: código de saída, saídas e timeout são reais.</summary>
public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr, bool TimedOut, TimeSpan Duration, string? StartError = null)
{
    public bool Succeeded => StartError == null && !TimedOut && ExitCode == 0;
    public string CombinedOutput => StdOut + (StdErr.Length > 0 ? Environment.NewLine + StdErr : string.Empty);
}

/// <summary>
/// Executa processos externos com captura de saída e timeout. Em timeout a árvore inteira de processos é
/// encerrada e <see cref="ProcessResult.TimedOut"/> fica verdadeiro. Falha ao iniciar o processo é devolvida
/// em <see cref="ProcessResult.StartError"/> (sem lançar exceção nem fingir sucesso).
/// </summary>
public static class ProcessRunner
{
    public static ProcessResult Run(string exe, IEnumerable<string> args, string? workDir, TimeSpan timeout,
        IDictionary<string, string>? env = null, Action<string>? onOutputLine = null)
    {
        ArgumentNullException.ThrowIfNull(exe);
        ArgumentNullException.ThrowIfNull(args);
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = workDir ?? Directory.GetCurrentDirectory(),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string a in args)
        {
            psi.ArgumentList.Add(a);
        }
        if (env != null)
        {
            foreach (var kv in env)
            {
                psi.Environment[kv.Key] = kv.Value;
            }
        }

        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var sw = Stopwatch.StartNew();
        using var proc = new Process { StartInfo = psi };
        proc.OutputDataReceived += (_, e) => Append(stdout, e.Data, onOutputLine);
        proc.ErrorDataReceived += (_, e) => Append(stderr, e.Data, onOutputLine);
        try
        {
            proc.Start();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return new ProcessResult(-1, string.Empty, string.Empty, false, sw.Elapsed, $"Não foi possível iniciar '{exe}': {ex.Message}");
        }
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        bool finished = proc.WaitForExit((int)Math.Min(int.MaxValue, timeout.TotalMilliseconds));
        if (!finished)
        {
            try
            {
                proc.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // o processo terminou entre o timeout e o Kill
            }
            proc.WaitForExit();
            return new ProcessResult(-1, stdout.ToString(), stderr.ToString(), true, sw.Elapsed);
        }
        proc.WaitForExit(); // garante que os eventos assíncronos de saída terminaram
        return new ProcessResult(proc.ExitCode, stdout.ToString(), stderr.ToString(), false, sw.Elapsed);
    }

    private static void Append(StringBuilder sb, string? line, Action<string>? onOutputLine)
    {
        if (line == null)
        {
            return;
        }
        lock (sb)
        {
            sb.AppendLine(line);
        }
        onOutputLine?.Invoke(line);
    }
}
