using Ps1Engine.Core.World;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Painel da neblina em imagem no padrão MVVM (T11.2), sem janela: mostrar não grava; cada campo grava a sala; um valor
/// recusado volta ao gravado; sem sala aberta, o painel fica desligado e não grava nada. A tela de verdade está em
/// FogImageTests.StudioPanelSavesTheRoomLayer.
/// </summary>
public sealed class FogImageViewModelTests
{
    private WorldFogImageDef? _room = new();
    private readonly List<WorldFogImageDef> _saves = [];

    private FogImageViewModel NewVm() => new(() => _room, f =>
    {
        _saves.Add(f);
        if (f.Validate().Count > 0) return false; // como o SaveFogImage da janela
        _room = f;
        return true;
    });

    [Fact]
    public void ShowsWithoutSavingAndSavesEachField()
    {
        _room = new WorldFogImageDef { Enabled = true, Blend = FogImageBlend.Soma, SpeedU = 3 };
        FogImageViewModel vm = NewVm();
        Assert.Empty(_saves);
        Assert.True(vm.HasRoom);
        Assert.Equal((int)FogImageBlend.Soma, vm.BlendIndex);
        vm.SpeedV = -6;
        Assert.Equal(-6f, _room.SpeedV);
        Assert.Equal(3f, _room.SpeedU);
        vm.Red = 40;
        Assert.Equal(40, _room.Color[0]);
        Assert.Equal(2, _saves.Count);
    }

    [Fact]
    public void RefusedGoesBackAndNoRoomDoesNothing()
    {
        FogImageViewModel vm = NewVm();
        float before = _room!.SpeedU;
        vm.SpeedU = 500; // vento demais
        Assert.Equal((decimal)before, vm.SpeedU);
        Assert.Equal(before, _room!.SpeedU);
        _room = null;
        vm.Load();
        Assert.False(vm.HasRoom);
        int saves = _saves.Count;
        vm.Enabled = true;
        Assert.Equal(saves, _saves.Count);
        Assert.False(vm.Enabled); // voltou: não há sala
    }
}
