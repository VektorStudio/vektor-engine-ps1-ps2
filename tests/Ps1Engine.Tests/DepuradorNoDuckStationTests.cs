using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A aba 🐞 Depurador contra o DuckStation de verdade (item 8, a prova que faltava em 23/10). Só roda quando o gate
/// <c>depurador</c> abre o jogo no DuckStation e passa <c>PS1_DUCKSTATION_GDB="porta;pasta do jogo compilado"</c>; sem a
/// variável (o gate <c>dotnet</c>), não há DuckStation para conectar e o teste não faz nada.
/// </summary>
public class DepuradorNoDuckStationTests
{
    [Fact]
    public void ATabConectaPausaPoePontoEParaNoJogoDeVerdade()
    {
        string? cfg = Environment.GetEnvironmentVariable("PS1_DUCKSTATION_GDB");
        if (string.IsNullOrEmpty(cfg)) return;
        string[] p = cfg.Split(';');
        using var vm = new DepuradorViewModel(() => p[1]) { Porta = int.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture) };
        // o DuckStation acabou de abrir: o servidor GDB leva uns segundos para atender
        for (int i = 0; i < 30 && !vm.Conectado; i++)
        {
            vm.Conectar();
            if (!vm.Conectado) Thread.Sleep(1000);
        }
        Assert.True(vm.Conectado, vm.Status);
        Assert.Contains("símbolos", vm.Status, StringComparison.Ordinal);    // o MAIN.ELF do jogo lido
        // pausado onde estava (pode ser dentro da BIOS): o pc lido, com os 38 registradores
        Assert.Matches("^pc = [0-9A-F]{8}", vm.Pc);
        Assert.Equal(38, vm.Registradores.Count);
        // a memória: o começo do programa (o EXE carrega em 0x80010000)
        vm.EnderecoMemoria = "80010000";
        vm.LerMemoria();
        Assert.StartsWith("80010000", vm.Memoria, StringComparison.Ordinal);
        // o ponto de parada no VSync (chamado a cada quadro em qualquer tela do jogo), pelo nome do ELF; o jogo para nele
        vm.NovoPonto = "VSync";
        vm.PorPonto();
        Assert.Single(vm.Pontos);
        vm.Continuar();
        for (int i = 0; i < 100 && vm.Rodando; i++) vm.VerParada(100);
        Assert.False(vm.Rodando, vm.Status);
        Assert.Contains("VSync", vm.Pc, StringComparison.Ordinal);
        Assert.StartsWith("pc = 80", vm.Pc, StringComparison.Ordinal);       // agora na RAM do jogo, com a pilha dele
        Assert.Contains(vm.Registradores, r => r.Nome == "sp" && r.Valor.StartsWith("801", StringComparison.Ordinal));
        // um passo anda uma instrução; tirar o ponto e seguir; pausar de novo
        string antes = vm.Pc;
        vm.Passo();
        Assert.NotEqual(antes, vm.Pc);
        vm.PontoEscolhido = vm.Pontos[0];
        vm.TirarPonto();
        Assert.Empty(vm.Pontos);
        vm.Continuar();
        Assert.True(vm.Rodando);
        Thread.Sleep(300);
        vm.Pausar();
        Assert.False(vm.Rodando, vm.Status);
        vm.Continuar();
        vm.Desconectar();
        Assert.False(vm.Conectado);
    }
}
