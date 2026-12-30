using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace Ps2Engine.Tests;

/// <summary>
/// DT-498 (29/11/2026): a trava do emulador dos gates (o tools/verify/gate_trava.py, TV1) nos testes que abrem o Play! ou o
/// PCSX2. A mesma pasta <c>&lt;base&gt;\ps2_gate_lock</c> pelo mkdir atômico e o mesmo dono.txt (pid, sessão, hora, gate); a
/// de um pid morto é assumida, a sem pid fica velha depois de 2 h. Ocupada por outro processo vivo: <see cref="PuladoException"/>
/// (o teste sai Skip com o dono, sem esperar). Dentro do gate, a trava é do pai (o <c>GATE_TRAVA_PS2</c> com o pid do dono).
/// </summary>
public sealed class TravaEmulador : IDisposable
{
    private readonly string? _pasta;

    private TravaEmulador(string? pasta) => _pasta = pasta;

    /// <summary>A pasta das travas: a do gate (GATE_TRAVA_DIR, que o verify.py passa aos filhos) ou o TEMP, como no Python.</summary>
    public static string Base => Environment.GetEnvironmentVariable("GATE_TRAVA_DIR") is { Length: > 0 } d ? d
        : Environment.GetEnvironmentVariable("TEMP") is { Length: > 0 } t ? t : Path.GetTempPath();

    /// <summary>Pega a trava <paramref name="qual"/> (ps1 ou ps2) ou lança <see cref="PuladoException"/> com o dono.</summary>
    public static TravaEmulador Pegar(string qual, string gate, string? baseDir = null, string? pidDoPai = null)
    {
        string pasta = Path.Combine(baseDir ?? Base, qual + "_gate_lock");
        pidDoPai ??= Environment.GetEnvironmentVariable("GATE_TRAVA_" + qual.ToUpperInvariant());
        for (int tentativa = 0; tentativa < 2; tentativa++)
        {
            if (CriarAtomico(pasta))
            {
                File.WriteAllText(Path.Combine(pasta, "dono.txt"), string.Create(CultureInfo.InvariantCulture,
                    $"pid={Environment.ProcessId}\nsessao={Environment.CurrentDirectory}\nhora={DateTime.Now:yyyy-MM-dd HH:mm:ss}\ngate={gate}\n"));
                return new TravaEmulador(pasta);
            }
            Dictionary<string, string> dono = LerDono(pasta);
            string pid = dono.GetValueOrDefault("pid", "");
            if (pid.Length > 0 && pid == pidDoPai) return new TravaEmulador(null); // a do gate que rodou este teste
            if (tentativa == 0 && Velha(pasta, pid))
            {
                try { Directory.Delete(pasta, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                continue;
            }
            throw new PuladoException($"a trava {qual} do emulador está ocupada (pid {(pid.Length > 0 ? pid : "?")}, gate {dono.GetValueOrDefault("gate", "?")}, " +
                                      $"desde {dono.GetValueOrDefault("hora", "?")}): o teste não abre o emulador agora");
        }
        throw new PuladoException($"a trava {qual} do emulador não pôde ser pega ({pasta})");
    }

    public void Dispose()
    {
        if (_pasta == null || LerDono(_pasta).GetValueOrDefault("pid") != Environment.ProcessId.ToString(CultureInfo.InvariantCulture)) return;
        try { Directory.Delete(_pasta, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    internal static Dictionary<string, string> LerDono(string pasta)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        string f = Path.Combine(pasta, "dono.txt");
        if (!File.Exists(f)) return d;
        foreach (string l in File.ReadAllLines(f))
        {
            int i = l.IndexOf('=', StringComparison.Ordinal);
            if (i > 0) d[l[..i]] = l[(i + 1)..];
        }
        return d;
    }

    private static bool Velha(string pasta, string pid)
    {
        if (int.TryParse(pid, NumberStyles.None, CultureInfo.InvariantCulture, out int n)) return !Vivo(n);
        try { return DateTime.Now - Directory.GetLastWriteTime(pasta) > TimeSpan.FromHours(2); }
        catch (IOException) { return true; }
    }

    private static bool Vivo(int pid)
    {
        try
        {
            using Process p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return true; } // existe, sem permissão de olhar
    }

    /// <summary>O mkdir que falha se a pasta já existe (o Directory.CreateDirectory aceitaria a de outro processo).</summary>
    private static bool CriarAtomico(string pasta)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(pasta)!);
        if (OperatingSystem.IsWindows()) return CreateDirectoryW(pasta, IntPtr.Zero);
        if (Directory.Exists(pasta)) return false;
        Directory.CreateDirectory(pasta);
        return true;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateDirectoryW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateDirectoryW(string caminho, IntPtr seguranca);
}

/// <summary>O teste não pôde rodar agora (a trava do emulador ocupada): o <see cref="FactEmuladorAttribute"/> o mostra como Skip.</summary>
public sealed class PuladoException : Exception
{
    public PuladoException() { }
    public PuladoException(string motivo) : base(motivo) { }
    public PuladoException(string motivo, Exception interna) : base(motivo, interna) { }
}

/// <summary>Um [Fact] que vira Skip (com o motivo) quando o teste lança <see cref="PuladoException"/>: o xunit 2 não tem o
/// Skip em tempo de execução. O Skip não é aprovação: a prova do teste é rodar com a trava livre.</summary>
[XunitTestCaseDiscoverer("Ps2Engine.Tests.FactEmuladorDescobridor", "Ps2Engine.Tests")]
[AttributeUsage(AttributeTargets.Method)]
public sealed class FactEmuladorAttribute : FactAttribute
{
}

public sealed class FactEmuladorDescobridor(IMessageSink diagnostico) : IXunitTestCaseDiscoverer
{
    public IEnumerable<IXunitTestCase> Discover(ITestFrameworkDiscoveryOptions discoveryOptions, ITestMethod testMethod, IAttributeInfo factAttribute)
    {
        ArgumentNullException.ThrowIfNull(discoveryOptions);
        yield return new CasoEmulador(diagnostico, discoveryOptions.MethodDisplayOrDefault(), discoveryOptions.MethodDisplayOptionsOrDefault(), testMethod);
    }
}

public sealed class CasoEmulador : XunitTestCase
{
    [Obsolete("Só para a serialização do xunit", true)]
    public CasoEmulador() { }

    public CasoEmulador(IMessageSink diagnostico, TestMethodDisplay exibicao, TestMethodDisplayOptions opcoes, ITestMethod metodo)
        : base(diagnostico, exibicao, opcoes, metodo) { }

    public override async Task<RunSummary> RunAsync(IMessageSink diagnosticMessageSink, IMessageBus messageBus, object[] constructorArguments,
                                                    ExceptionAggregator aggregator, CancellationTokenSource cancellationTokenSource)
    {
        using var filtro = new BarramentoPulado(messageBus);
        RunSummary r = await base.RunAsync(diagnosticMessageSink, filtro, constructorArguments, aggregator, cancellationTokenSource).ConfigureAwait(false);
        if (filtro.Pulados > 0)
        {
            r.Failed -= filtro.Pulados;
            r.Skipped += filtro.Pulados;
        }
        return r;
    }
}

internal sealed class BarramentoPulado(IMessageBus interno) : IMessageBus
{
    public int Pulados { get; private set; }

    public bool QueueMessage(IMessageSinkMessage message)
    {
        if (message is ITestFailed f && f.ExceptionTypes.Length > 0 && f.ExceptionTypes[0] == typeof(PuladoException).FullName)
        {
            Pulados++;
            return interno.QueueMessage(new TestSkipped(f.Test, f.Messages[0]));
        }
        return interno.QueueMessage(message);
    }

    public void Dispose() { }
}
