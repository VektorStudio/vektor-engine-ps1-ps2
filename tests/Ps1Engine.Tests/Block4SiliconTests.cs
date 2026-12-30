using System;
using Xunit;
using Ps1Engine.Core.Controllers;

namespace Ps1Engine.Tests;

public class Block4SiliconTests
{
    [Fact]
    public void NegconTwistCalibrationRespectsDeadzoneAndLimits()
    {
        // Centro exato
        short center = Ps1ControllerPalSubsystem.CalibrateNegconTwist(128);
        Assert.Equal(0, center);

        // Dentro da Deadzone (128 +- 7)
        short nearCenter1 = Ps1ControllerPalSubsystem.CalibrateNegconTwist(125);
        short nearCenter2 = Ps1ControllerPalSubsystem.CalibrateNegconTwist(131);
        Assert.Equal(0, nearCenter1);
        Assert.Equal(0, nearCenter2);

        // Extremo Esquerdo (Min = 64)
        short minTwist = Ps1ControllerPalSubsystem.CalibrateNegconTwist(64);
        Assert.Equal(-4096, minTwist);

        // Extremo Direito (Max = 192)
        short maxTwist = Ps1ControllerPalSubsystem.CalibrateNegconTwist(192);
        Assert.Equal(4096, maxTwist);

        // Abaixo do mínimo deve clampar
        short underflow = Ps1ControllerPalSubsystem.CalibrateNegconTwist(10);
        Assert.Equal(-4096, underflow);
    }

    [Fact]
    public void NegconButtonCalibrationScalesToQ12()
    {
        // Abaixo de 16 = 0
        short zero = Ps1ControllerPalSubsystem.CalibrateNegconButton(10);
        Assert.Equal(0, zero);

        // Exatamente 16 = 0
        short min = Ps1ControllerPalSubsystem.CalibrateNegconButton(16);
        Assert.Equal(0, min);

        // Exatamente 192 = 4096
        short max = Ps1ControllerPalSubsystem.CalibrateNegconButton(192);
        Assert.Equal(4096, max);

        // Acima de 192 deve clampar em 4096
        short overflow = Ps1ControllerPalSubsystem.CalibrateNegconButton(250);
        Assert.Equal(4096, overflow);
    }

    [Fact]
    public void SpuReverbWorkAreaCalculationMatchesOfficialHardware()
    {
        // Modo Off
        var mapOff = Ps1ControllerPalSubsystem.CalculateSpuMemoryMap(Ps1ReverbMode.Off);
        Assert.Equal(0, mapOff.workAreaSize);
        Assert.Equal(524288, mapOff.startAddress);

        // Room: mínimo oficial 9920 bytes (Sony), reservado arredondado para 2 KB = 10240 (DT-46)
        var mapRoom = Ps1ControllerPalSubsystem.CalculateSpuMemoryMap(Ps1ReverbMode.Room);
        Assert.Equal(10240, mapRoom.workAreaSize);
        Assert.Equal(524288 - 10240, mapRoom.startAddress);

        // Space Echo: mínimo oficial 63168 bytes (0xF6C0), reservado 63488
        var mapSpace = Ps1ControllerPalSubsystem.CalculateSpuMemoryMap(Ps1ReverbMode.SpaceEcho);
        Assert.Equal(63488, mapSpace.workAreaSize);
        Assert.Equal(524288 - 63488, mapSpace.startAddress);
    }

    [Fact]
    public void PalNtscDeltaScaleAndSafeAreaCalculateCorrectly()
    {
        int ntscScale = Ps1ControllerPalSubsystem.GetDeltaTimeScaleQ16(false);
        int palScale = Ps1ControllerPalSubsystem.GetDeltaTimeScaleQ16(true);

        Assert.Equal(0x00010000, ntscScale);
        Assert.Equal(0x00013333, palScale);

        var (nx, ny, nw, nh) = Ps1ControllerPalSubsystem.GetActionSafeArea(false);
        Assert.True(nw < 320 && nw > 250);
        Assert.True(nh < 240 && nh > 180);

        var (px, py, pw, ph) = Ps1ControllerPalSubsystem.GetActionSafeArea(true);
        Assert.True(pw < 320 && pw > 250);
        Assert.True(ph < 256 && ph > 200);

        int savings = Ps1ControllerPalSubsystem.CalculateVagClearBlockSavings(100);
        Assert.Equal(1600, savings);
    }
}
