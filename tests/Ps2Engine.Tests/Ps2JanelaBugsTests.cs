using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// Os bugs da janela do PS2 achados na conferência de 07/11 (docs/ps2/PORTE_DA_ENGINE_PS1.md, seção 7.1): cada teste
/// refaz o caminho que quebrava.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2JanelaBugsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2bugs_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2JanelaBugsTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    /// <summary>C1: trocar de sala não grava o som de ambiente da sala anterior por cima do da sala nova.</summary>
    [Fact]
    public void ChangingRoomKeepsEachRoomAmbience()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoC1");
        var pvm = new Ps2ProjetoViewModel(p, _f) { AmbienteIndex = Array.FindIndex(AmbienteSynth.Lacos, x => x.Id == "vento") };
        pvm.AdicionarAmbiente();
        var vm = new Ps2CenaViewModel(p);
        vm.NovaSalaCommand.Execute(null);
        vm.NovoAmbienteCommand.Execute(null);
        vm.AmbX = 7;
        vm.NovaSalaCommand.Execute(null);
        vm.NovoAmbienteCommand.Execute(null);
        vm.AmbX = -3;
        vm.SalaIndex = 0;
        vm.SalaIndex = 1;
        vm.SalaIndex = 0;
        vm.SalvarCommand.Execute(null);
        List<SalaCena> salas = Ps2Cena.Ler(p);
        Assert.Equal(7f, salas[0].Ambientes[0].X);
        Assert.Equal("sons/amb_vento", salas[0].Ambientes[0].Som);
        Assert.Equal(-3f, salas[1].Ambientes[0].X);
        Assert.Equal("sons/amb_vento", salas[1].Ambientes[0].Som);
    }

    /// <summary>A18: a sala salva na 🏠 Cena aparece na lista das salas dos 👾 Spawns, sem reabrir a janela.</summary>
    [Fact]
    public void RoomSavedInTheSceneShowsUpInSpawns()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoA18");
        var spawns = new Ps2SpawnsViewModel(p, false);
        var cena = new Ps2CenaViewModel(p);
        cena.NovaSalaCommand.Execute(null);
        cena.NomeSala = "porao_novo";
        cena.RenomearSalaCommand.Execute(null);
        Assert.DoesNotContain("porao_novo", spawns.Salas);
        cena.SalvarCommand.Execute(null);
        Assert.Contains("porao_novo", spawns.Salas);
    }

    /// <summary>A15: a combinação inválida aparece na hora (o pacote abaixo do mínimo), e o recorte só vale na VU1.</summary>
    [Fact]
    public void InvalidOptionsWarnRightAway()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoA15");
        var vm = new Ps2ProjetoViewModel(p, _f) { PacoteKb = 512 };
        Assert.Contains("mínimo", vm.AvisoOpcoes, StringComparison.Ordinal);
        vm.PacoteKb = 0;
        Assert.Equal("", vm.AvisoOpcoes);
        vm.DesenhoIndex = Array.IndexOf(Ps2Projeto.Desenhos, "ee");
        Assert.False(vm.DesenhoVu1);
    }

    /// <summary>C2: a sala da vista nula (o combo sem a sala escolhida) não derruba o Studio.</summary>
    [Fact]
    public void NullRoomInTheCombosDoesNotCrash()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoC2");
        var spawns = new Ps2SpawnsViewModel(p);
        spawns.SalaVista = null!;
        Assert.Equal("", spawns.SalaVista);
        var cena = new Ps2CenaViewModel(p);
        cena.SalaMundo = null!;
        Assert.Equal("", cena.SalaMundo);
        var cine = new Ps2CinematicasViewModel(p);
        cine.SalaPrevia = null!;
        Assert.Equal("", cine.SalaPrevia);
    }
}
