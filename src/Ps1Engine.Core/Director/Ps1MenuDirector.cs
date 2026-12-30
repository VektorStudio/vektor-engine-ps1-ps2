using System;

namespace Ps1Engine.Core.Director;

public enum MenuTransitionType
{
    None = 0,
    FadeBlack = 1,
    Dissolve = 2,
    SlideHoriz = 3,
    Wipe = 4
}

public enum MenuTransitionState
{
    Idle = 0,
    In = 1,
    Active = 2,
    Out = 3
}

public enum MenuAbrMode
{
    Abr50B50F = 0,
    Abr100B100F = 1,
    Abr100BSub100F = 2,
    Abr100B25F = 3
}

public sealed class MenuFxConfig
{
    public MenuTransitionType TransitionType { get; set; } = MenuTransitionType.FadeBlack;
    public int DurationFrames { get; set; } = 30;
    public bool LogoWaveEnabled { get; set; } = true;
    public short LogoWaveSpeedQ12 { get; set; } = 64;
    public short LogoWaveAmpQ12 { get; set; } = 32;
    public bool CursorPulseEnabled { get; set; } = true;
    public short CursorPulseSpeed { get; set; } = 30;
    public byte BackgroundDarkenPct { get; set; } = 20;
    public MenuAbrMode WindowAbrMode { get; set; } = MenuAbrMode.Abr50B50F;
}

public sealed class MenuFxRuntime
{
    public MenuTransitionState CurrentState { get; set; } = MenuTransitionState.Idle;
    public int CurrentFrame { get; set; }
    public short ProgressQ12 { get; set; } = 4096;
    public short FadeAlphaQ12 { get; set; }
    public short LogoOffsetYQ12 { get; set; }
    public short CursorScaleQ12 { get; set; } = 4096;
    public int WaveAngleAccum { get; set; }
    public bool IsTransitionComplete { get; set; } = true;
}

public sealed class MenuSiliconTelemetry
{
    public short VramBgTpageX { get; set; } = 320;
    public short VramBgTpageY { get; set; }
    public short VramFontClutX { get; set; }
    public short VramFontClutY { get; set; } = 480;
    public int OrderingTableDepth { get; set; } = 8;
    public int EstimatedGteCycles { get; set; } = 280;
    public int RamConsumedBytes { get; set; } = 768;
    public bool IsVramSafe { get; set; } = true;
    public bool IsBandwidthSafe { get; set; } = true;
}

public static class Ps1MenuDirectorService
{
    private static readonly short[] SinLut64 =
    [
        0, 100, 201, 301, 401, 501, 601, 700,
        799, 897, 995, 1092, 1189, 1285, 1380, 1474,
        1567, 1660, 1751, 1842, 1931, 2019, 2106, 2191,
        2275, 2357, 2438, 2517, 2595, 2671, 2745, 2817,
        2887, 2956, 3022, 3086, 3148, 3208, 3266, 3321,
        3374, 3425, 3473, 3519, 3562, 3603, 3641, 3676,
        3709, 3739, 3766, 3790, 3811, 3829, 3844, 3856,
        3865, 3871, 3874, 3874, 3871, 3865, 3856, 3844,
        4096
    ];

    public static short GetSinQ12(int angle4096)
    {
        int a = angle4096 & 4095;
        int quad = a >> 10;
        int idx = (a & 1023) * 64 / 1024;
        if (idx > 64) idx = 64;

        return quad switch
        {
            0 => SinLut64[idx],
            1 => SinLut64[64 - idx],
            2 => (short)(-SinLut64[idx]),
            _ => (short)(-SinLut64[64 - idx])
        };
    }

    public static void StartTransition(MenuFxRuntime runtime, MenuTransitionType type, bool isIn, int duration)
    {
        if (runtime == null) return;

        runtime.CurrentState = isIn ? MenuTransitionState.In : MenuTransitionState.Out;
        runtime.CurrentFrame = 0;
        runtime.IsTransitionComplete = false;

        if (duration <= 0)
        {
            runtime.ProgressQ12 = isIn ? (short)4096 : (short)0;
            runtime.FadeAlphaQ12 = isIn ? (short)0 : (short)4096;
            runtime.CurrentState = isIn ? MenuTransitionState.Active : MenuTransitionState.Idle;
            runtime.IsTransitionComplete = true;
        }
        else
        {
            runtime.ProgressQ12 = isIn ? (short)0 : (short)4096;
            runtime.FadeAlphaQ12 = isIn ? (short)4096 : (short)0;
        }
    }

    public static void Update(MenuFxConfig config, MenuFxRuntime runtime)
    {
        if (config == null || runtime == null) return;

        runtime.CurrentFrame++;

        if (config.LogoWaveEnabled)
        {
            runtime.WaveAngleAccum = (runtime.WaveAngleAccum + config.LogoWaveSpeedQ12) & 4095;
            short sinVal = GetSinQ12(runtime.WaveAngleAccum);
            runtime.LogoOffsetYQ12 = (short)((sinVal * config.LogoWaveAmpQ12) / 4096);
        }
        else
        {
            runtime.LogoOffsetYQ12 = 0;
        }

        if (config.CursorPulseEnabled && config.CursorPulseSpeed > 0)
        {
            int pulseAngle = ((runtime.CurrentFrame % config.CursorPulseSpeed) * 4096) / config.CursorPulseSpeed;
            short pulseSin = GetSinQ12(pulseAngle);
            runtime.CursorScaleQ12 = (short)(4096 + (pulseSin * 410) / 4096);
        }
        else
        {
            runtime.CursorScaleQ12 = 4096;
        }

        int dur = config.DurationFrames > 0 ? config.DurationFrames : 30;
        if (runtime.CurrentState == MenuTransitionState.In)
        {
            if (runtime.CurrentFrame >= dur)
            {
                runtime.ProgressQ12 = 4096;
                runtime.FadeAlphaQ12 = 0;
                runtime.CurrentState = MenuTransitionState.Active;
                runtime.IsTransitionComplete = true;
            }
            else
            {
                runtime.ProgressQ12 = (short)((runtime.CurrentFrame * 4096) / dur);
                runtime.FadeAlphaQ12 = (short)(4096 - runtime.ProgressQ12);
            }
        }
        else if (runtime.CurrentState == MenuTransitionState.Out)
        {
            if (runtime.CurrentFrame >= dur)
            {
                runtime.ProgressQ12 = 0;
                runtime.FadeAlphaQ12 = 4096;
                runtime.CurrentState = MenuTransitionState.Idle;
                runtime.IsTransitionComplete = true;
            }
            else
            {
                runtime.FadeAlphaQ12 = (short)((runtime.CurrentFrame * 4096) / dur);
                runtime.ProgressQ12 = (short)(4096 - runtime.FadeAlphaQ12);
            }
        }
    }

    public static bool MoveButtonUp<T>(System.Collections.Generic.IList<T> list, int index)
    {
        if (list == null || index <= 0 || index >= list.Count) return false;
        (list[index], list[index - 1]) = (list[index - 1], list[index]);
        return true;
    }

    public static bool MoveButtonDown<T>(System.Collections.Generic.IList<T> list, int index)
    {
        if (list == null || index < 0 || index >= list.Count - 1) return false;
        (list[index], list[index + 1]) = (list[index + 1], list[index]);
        return true;
    }

    public static MenuSiliconTelemetry CalculateTelemetry(MenuFxConfig config, int buttonCount)
    {
        int quads = 4 + (buttonCount > 0 ? buttonCount : 4);
        return new MenuSiliconTelemetry
        {
            VramBgTpageX = 320,
            VramBgTpageY = 0,
            VramFontClutX = 0,
            VramFontClutY = 480,
            OrderingTableDepth = quads,
            EstimatedGteCycles = quads * 35,
            RamConsumedBytes = 512 + (quads * 32),
            IsVramSafe = true,
            IsBandwidthSafe = quads <= 32
        };
    }
}

