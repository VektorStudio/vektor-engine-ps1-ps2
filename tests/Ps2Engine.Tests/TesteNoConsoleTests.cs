using System.Diagnostics;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// ES12 (28/11/2026): o painel "o que mudou desde o último teste no console" da aba 📡 Console. Num repositório git de
/// prova: sem a marca, o aviso; marcado o commit, os commits que vieram depois aparecem, o mais novo primeiro.
/// </summary>
public sealed class TesteNoConsoleTests : IDisposable
{
    private readonly string _repo = Path.Combine(Path.GetTempPath(), "console_teste_" + Guid.NewGuid().ToString("N")[..8]);

    public TesteNoConsoleTests() => Directory.CreateDirectory(_repo);

    public void Dispose()
    {
        try
        {
            foreach (string f in Directory.EnumerateFiles(_repo, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(_repo, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
        catch (UnauthorizedAccessException)
        {
            // o mesmo
        }
    }

    private static readonly string[] Identidade = ["-c", "user.name=teste", "-c", "user.email=teste@exemplo.invalid", "-c", "commit.gpgsign=false"];

    private bool Git(params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = _repo, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string a in Identidade.Concat(args)) psi.ArgumentList.Add(a);
        try
        {
            using Process p = Process.Start(psi)!;
            p.StandardOutput.ReadToEnd();
            p.WaitForExit(20000);
            return p.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private void Commit(string msg)
    {
        File.AppendAllText(Path.Combine(_repo, "a.txt"), msg + "\n");
        Assert.True(Git("add", "a.txt"));
        Assert.True(Git("commit", "-q", "-m", msg));
    }

    [Fact]
    public void OsCommitsDepoisDoTesteNoConsole()
    {
        Assert.True(Git("init", "-q"), "o git init falhou (o git é pedido pelo projeto inteiro)");
        Commit("o primeiro");
        Assert.StartsWith("Nenhum teste no console", TesteNoConsole.Texto(_repo), StringComparison.Ordinal);

        TesteNoConsoleMarca m = TesteNoConsole.Marcar(_repo, "a ISO de entrega", new DateTime(2026, 11, 28, 9, 30, 0))!;
        Assert.Equal("28/11/2026 09:30", m.Data);
        Assert.Equal(m, TesteNoConsole.Ler(_repo));
        Assert.Contains("Nada mudou desde então", TesteNoConsole.Texto(_repo), StringComparison.Ordinal);

        Commit("o segundo");
        Commit("o terceiro");
        List<string> depois = TesteNoConsole.CommitsDepois(_repo)!;
        Assert.Equal(2, depois.Count);
        Assert.EndsWith("o terceiro", depois[0], StringComparison.Ordinal);
        Assert.EndsWith("o segundo", depois[1], StringComparison.Ordinal);

        // o painel do Studio mostra o mesmo texto e o botão marca o commit atual
        var vm = new Ps2ProjetoViewModel(_repo, new Ps2Ferramentas(_repo));
        vm.AtualizarMudouDesdeOConsoleCommand.Execute(null);
        Assert.Contains("2 commit(s) ainda não rodaram no console", vm.MudouDesdeOConsole, StringComparison.Ordinal);
        vm.TesteNoConsoleOQue = "o menu";
        vm.MarcarTesteNoConsoleCommand.Execute(null);
        Assert.Contains("Nada mudou desde então", vm.MudouDesdeOConsole, StringComparison.Ordinal);
        Assert.Equal("o menu", TesteNoConsole.Ler(_repo)!.OQue);
    }
}
