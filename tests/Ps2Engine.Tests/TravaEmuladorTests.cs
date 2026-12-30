using System.Diagnostics;
using System.Globalization;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>DT-498: o TravaEmulador pega a mesma trava do gate_trava.py (a pasta e o dono.txt), recusa a de um processo vivo,
/// assume a de um morto e deixa passar a do gate pai.</summary>
public sealed class TravaEmuladorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "travaemu_" + Guid.NewGuid().ToString("N")[..8]);

    public TravaEmuladorTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private string Pasta => Path.Combine(_dir, "ps2_gate_lock");

    private void Dono(string pid)
    {
        Directory.CreateDirectory(Pasta);
        File.WriteAllText(Path.Combine(Pasta, "dono.txt"), $"pid={pid}\nsessao=outra\nhora=2026-11-29 12:00:00\ngate=ps2\n");
    }

    [Fact]
    public void LivrePegaComODonoESoltaNoFim()
    {
        using (TravaEmulador.Pegar("ps2", "teste", _dir, pidDoPai: ""))
        {
            Assert.Equal(Environment.ProcessId.ToString(CultureInfo.InvariantCulture), TravaEmulador.LerDono(Pasta)["pid"]);
            Assert.Equal("teste", TravaEmulador.LerDono(Pasta)["gate"]);
            // a segunda, do mesmo processo mas fora do gate, também recusa: o mkdir é atômico
            Assert.Throws<PuladoException>(() => TravaEmulador.Pegar("ps2", "outro", _dir, pidDoPai: ""));
        }
        Assert.False(Directory.Exists(Pasta));
    }

    [Fact]
    public void ADeUmProcessoVivoViraPuladoComODono()
    {
        using Process vivo = Process.GetProcesses().First(p => p.Id != Environment.ProcessId && p.Id > 4 && Vivo(p));
        Dono(vivo.Id.ToString(CultureInfo.InvariantCulture));
        PuladoException e = Assert.Throws<PuladoException>(() => TravaEmulador.Pegar("ps2", "teste", _dir, pidDoPai: ""));
        Assert.Contains($"pid {vivo.Id}", e.Message, StringComparison.Ordinal);
        Assert.True(Directory.Exists(Pasta)); // a do outro fica
    }

    [Fact]
    public void ADeUmPidMortoEAssumidaEADoGatePaiPassaSemPegar()
    {
        Dono("999999");
        using (TravaEmulador.Pegar("ps2", "teste", _dir, pidDoPai: ""))
            Assert.Equal(Environment.ProcessId.ToString(CultureInfo.InvariantCulture), TravaEmulador.LerDono(Pasta)["pid"]);
        Dono("4242");
        using (TravaEmulador.Pegar("ps2", "teste", _dir, pidDoPai: "4242"))
            Assert.Equal("4242", TravaEmulador.LerDono(Pasta)["pid"]);
        Assert.True(Directory.Exists(Pasta)); // a do pai não é solta pelo filho
    }

    private static bool Vivo(Process p)
    {
        try { return !p.HasExited; }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }
}
