using System;

namespace Ps1Engine.Core.Controllers;

/// <summary>
/// Modos de Reverb oficiais da SPU do PlayStation 1.
/// </summary>
public enum Ps1ReverbMode
{
    Off = 0,
    Room = 1,
    StudioSmall = 2,
    StudioMedium = 3,
    StudioLarge = 4,
    Hall = 5,
    SpaceEcho = 6,
    Echo = 7,
    Delay = 8,
    Pipe = 9
}

/// <summary>
/// Subsistema Core para Controles Avançados, Proteção CD-ROM, PAL/NTSC e Memória SPU.
/// </summary>
public static class Ps1ControllerPalSubsystem
{
    public const int SpuRamTotalBytes = 512 * 1024; // 524,288 bytes

    // NeGcon Constants
    public const int NegconTwistMin = 64;
    public const int NegconTwistMax = 192;
    public const int NegconTwistCenter = 128;
    public const int NegconTwistDeadzone = 8;
    public const int NegconBtnMin = 16;
    public const int NegconBtnMax = 192;

    // DualShock: 2 motores (o grande de 00h a FFh, o pequeno liga/desliga; psx-spx, "Controllers - Vibration/Rumble")
    public const int DualshockMaxConcurrentMotors = 2;

    /// <summary>
    /// Quadros de espera depois de trocar a velocidade do leitor antes de mover a cabeça: a nota técnica CDSWITCH
    /// (SCEI, ago/1996) pede "mais de 3 vsyncs"; 4 é o menor inteiro que cumpre.
    /// </summary>
    public const int CdSpeedSwitchGuardFrames = 4;

    /// <summary>Margem da área segura nas bordas, em pixels: o guia PAL da Sony pede de 8 a 16 (usamos 16, o lado seguro).</summary>
    public const int SafeMarginPixels = 16;

    // PAL vs NTSC Constants
    public const int NtscWidth = 320;
    public const int NtscHeight = 240;
    public const int NtscHz = 60;
    public const int PalWidth = 320;
    public const int PalHeight = 256;
    public const int PalHz = 50;

    public const int DeltaScaleNtscQ16 = 0x00010000; // 1.0 (65536)
    public const int DeltaScalePalQ16 = 0x00013333;  // 1.2 (78643)

    /// <summary>
    /// Decodifica e calibra a torção (twist) do NeGcon retornando em Q12 (-4096 a +4096).
    /// </summary>
    public static short CalibrateNegconTwist(byte raw)
    {
        int clamped = Math.Clamp((int)raw, NegconTwistMin, NegconTwistMax);
        int diff = clamped - NegconTwistCenter;

        if (diff > -NegconTwistDeadzone && diff < NegconTwistDeadzone)
        {
            return 0;
        }

        if (diff > 0)
        {
            diff -= NegconTwistDeadzone;
            int maxDiff = NegconTwistMax - NegconTwistCenter - NegconTwistDeadzone;
            return (short)((diff * 4096) / maxDiff);
        }
        else
        {
            diff += NegconTwistDeadzone;
            int minDiff = NegconTwistCenter - NegconTwistMin - NegconTwistDeadzone;
            return (short)((diff * 4096) / minDiff);
        }
    }

    /// <summary>
    /// Decodifica e calibra um botão analógico do NeGcon (I, II ou L) para Q12 (0 a 4096).
    /// </summary>
    public static short CalibrateNegconButton(byte raw)
    {
        if (raw < NegconBtnMin)
        {
            return 0;
        }
        if (raw > NegconBtnMax)
        {
            return 4096;
        }
        int val = raw - NegconBtnMin;
        return (short)((val * 4096) / (NegconBtnMax - NegconBtnMin));
    }

    /// <summary>
    /// Obtém o tamanho da área de trabalho de Reverb na SPU Sound RAM para o modo indicado.
    /// </summary>
    /// <summary>Área de reverb reservada (tabela oficial em <see cref="Ps1Engine.Core.Audio.SpuReverbPresets"/>, DT-46).</summary>
    public static int GetReverbWorkAreaSize(Ps1ReverbMode mode) =>
        Ps1Engine.Core.Audio.SpuReverbPresets.IsValidMode((int)mode) ? Ps1Engine.Core.Audio.SpuReverbPresets.ReservedBytes((int)mode) : 0;

    /// <summary>
    /// Calcula o mapa de memória SPU considerando o modo de reverb.
    /// </summary>
    public static (int workAreaSize, int startAddress, int userRamAvailable) CalculateSpuMemoryMap(Ps1ReverbMode mode)
    {
        int size = GetReverbWorkAreaSize(mode);
        int start = SpuRamTotalBytes - size;
        return (size, start, start);
    }

    /// <summary>
    /// Calcula a economia de RAM ao remover o bloco de 16 bytes SPU IRQ Clear Block de arquivos VAG sem loop.
    /// </summary>
    public static int CalculateVagClearBlockSavings(int vagSampleCount)
    {
        return vagSampleCount * 16;
    }

    /// <summary>
    /// Retorna o multiplicador de delta time em ponto fixo Q16.16 para sincronização física e de gameplay.
    /// </summary>
    public static int GetDeltaTimeScaleQ16(bool isPal)
    {
        return isPal ? DeltaScalePalQ16 : DeltaScaleNtscQ16;
    }

    /// <summary>
    /// A área segura para texto e placar: a tela menos <see cref="SafeMarginPixels"/> em cada borda (o guia PAL da Sony,
    /// "Overscan and safe areas": nada importante a menos de 8 ou 16 pixels das bordas, conforme a resolução).
    /// </summary>
    public static (int x, int y, int width, int height) GetActionSafeArea(bool isPal)
    {
        int totalW = isPal ? PalWidth : NtscWidth;
        int totalH = isPal ? PalHeight : NtscHeight;
        return (SafeMarginPixels, SafeMarginPixels, totalW - (SafeMarginPixels * 2), totalH - (SafeMarginPixels * 2));
    }
}
