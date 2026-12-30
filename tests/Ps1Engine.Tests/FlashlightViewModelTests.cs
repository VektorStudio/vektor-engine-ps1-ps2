using Ps1Engine.Core.World;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Painel da lanterna no padrão MVVM (T11.2): a regra roda sem janela. Cada campo mudado grava um roteiro novo; mostrar
/// o roteiro não grava; uma mudança recusada some; <see cref="FlashlightViewModel.Set"/> muda vários campos e grava uma vez.
/// A tela ligada ao view model é testada em FlashlightTests (a janela de verdade).
/// </summary>
public sealed class FlashlightViewModelTests
{
    private GameFlowDef _stored = new();
    private readonly List<string> _saves = [];

    private FlashlightViewModel NewVm() => new(() => _stored, (next, label) =>
    {
        _saves.Add(label);
        if (next.FlashlightAngle < 10) return false; // como a validação do roteiro
        _stored = next;
        return true;
    });

    [Fact]
    public void LoadingDoesNotSave()
    {
        _stored.FlashlightEnabled = true;
        _stored.FlashlightRange = 6;
        FlashlightViewModel vm = NewVm();
        vm.Load();
        Assert.Empty(_saves);
        Assert.True(vm.Enabled);
        Assert.Equal(6m, vm.Range);
        Assert.Contains("Custa CPU", vm.Info, StringComparison.Ordinal);
    }

    [Fact]
    public void EachFieldSavesANewFlow()
    {
        FlashlightViewModel vm = NewVm();
        vm.Enabled = true;
        Assert.True(_stored.FlashlightEnabled);
        vm.Range = 4.5m;
        Assert.Equal(4.5f, _stored.FlashlightRange);
        vm.Red = 100;
        Assert.Equal(100, _stored.FlashlightColor![0]);
        Assert.Equal(3, _saves.Count);
        Assert.Equal("lanterna 4.5 m, 40°", _saves[^1]);
    }

    [Fact]
    public void RejectedChangeGoesBack()
    {
        FlashlightViewModel vm = NewVm();
        vm.Angle = 50;
        vm.Angle = 5;
        Assert.Equal(50, _stored.FlashlightAngle);
        Assert.Equal(50m, vm.Angle);
    }

    [Fact]
    public void OEstiloDaLanternaVaiParaORoteiro()
    {
        FlashlightViewModel vm = NewVm();
        Assert.Equal(0, vm.Style);
        vm.Style = 1;
        Assert.Equal(1, _stored.FlashlightStyle);
        vm.Style = 0;
        Assert.Equal(0, _stored.FlashlightStyle);
        Assert.Equal(2, FlashlightViewModel.Styles.Count);
    }

    [Fact]
    public void SetChangesManyFieldsAndSavesOnce()
    {
        FlashlightViewModel vm = NewVm();
        vm.Set(true, 7, 60);
        Assert.Empty(_saves);
        Assert.True(vm.Apply());
        Assert.Single(_saves);
        Assert.True(_stored.FlashlightEnabled);
        Assert.Equal(7f, _stored.FlashlightRange);
        Assert.Equal(60, _stored.FlashlightAngle);
    }
}
