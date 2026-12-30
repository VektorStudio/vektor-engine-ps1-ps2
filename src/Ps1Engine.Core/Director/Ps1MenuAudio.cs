using System;

namespace Ps1Engine.Core.Director;

public enum MenuBgmMode
{
    None = 0,
    Cdda = 1,
    Xa = 2,
    VagLoop = 3
}

public enum MenuSfxId
{
    NavMove = 0,
    NavConfirm = 1,
    NavCancel = 2,
    NavDeny = 3
}

public enum MenuSpuReverbMode
{
    Off = 0,
    Room = 1,
    StudioA = 2,
    StudioB = 3,
    Hall = 4
}

public sealed class MenuSfxEntry
{
    public string Name { get; set; } = string.Empty;
    public string VagPath { get; set; } = string.Empty;
    public uint SpuRamOffset { get; set; }
    public uint SizeBytes { get; set; }
    public short VolumeLeft { get; set; } = 0x3FFF;
    public short VolumeRight { get; set; } = 0x3FFF;
    public ushort PitchQ12 { get; set; } = 4096;
    public byte SpuChannel { get; set; }
    public bool IsLooping { get; set; }
}

public sealed class MenuAudioConfig
{
    public MenuBgmMode BgmMode { get; set; } = MenuBgmMode.Cdda;
    public int CddaTrack { get; set; } = 2;
    public int XaChannel { get; set; }
    public string XaFilePath { get; set; } = @"cdrom:\AUDIO\MENU.XA;1";
    public string VagLoopPath { get; set; } = "assets/audio/title_bgm.vag";
    public uint VagLoopSpuOffset { get; set; } = 0x020000;
    public uint VagLoopSizeBytes { get; set; } = 49152;
    public short BgmVolume { get; set; } = 0x3FFF;
    public short SfxVolume { get; set; } = 0x3FFF;
    public MenuSpuReverbMode ReverbMode { get; set; } = MenuSpuReverbMode.Room;
    public short ReverbDepthQ12 { get; set; } = 1024;
    public MenuSfxEntry[] SfxEntries { get; set; } = new MenuSfxEntry[4];
}

public sealed class MenuAudioRuntime
{
    public bool IsBgmPlaying { get; set; } = true;
    public int BgmPlaybackTicks { get; set; }
    public int ActiveSfxMask { get; set; }
    public int[] SfxCooldownFrames { get; set; } = new int[4];
    public uint SoundRamUsedBytes { get; set; }
}

public sealed class MenuAudioTelemetry
{
    public uint SoundRamTotalKb { get; set; } = 512;
    public uint SoundRamMenuKb { get; set; }
    public uint CdBandwidthKbs { get; set; }
    public int ActiveSpuVoices { get; set; }
    public bool BufferUnderrunWarning { get; set; }
    public bool SramOverflowWarning { get; set; }
}

public static class Ps1MenuAudioService
{
    public const int SfxCount = 4;
    public const short VolMax = 0x3FFF;
    public const uint SramBudgetKb = 128;

    public static void InitDefaults(MenuAudioConfig config, MenuAudioRuntime runtime)
    {
        if (config == null || runtime == null) return;

        config.BgmMode = MenuBgmMode.Cdda;
        config.CddaTrack = 2;
        config.XaChannel = 0;
        config.XaFilePath = @"cdrom:\AUDIO\MENU.XA;1";
        config.VagLoopPath = "assets/audio/title_bgm.vag";
        config.VagLoopSpuOffset = 0x020000;
        config.VagLoopSizeBytes = 49152;
        config.BgmVolume = VolMax;
        config.SfxVolume = VolMax;
        config.ReverbMode = MenuSpuReverbMode.Room;
        config.ReverbDepthQ12 = 1024;

        string[] names = ["SFX_NAV_MOVE", "SFX_NAV_CONFIRM", "SFX_NAV_CANCEL", "SFX_NAV_DENY"];
        string[] paths =
        [
            "assets/audio/cursor_move.vag",
            "assets/audio/cursor_select.vag",
            "assets/audio/cursor_cancel.vag",
            "assets/audio/cursor_deny.vag"
        ];
        uint[] offsets = [0x010000, 0x014000, 0x018000, 0x01C000];
        uint[] sizes = [8192, 12288, 10240, 8192];

        for (int i = 0; i < SfxCount; i++)
        {
            config.SfxEntries[i] = new MenuSfxEntry
            {
                Name = names[i],
                VagPath = paths[i],
                SpuRamOffset = offsets[i],
                SizeBytes = sizes[i],
                VolumeLeft = VolMax,
                VolumeRight = VolMax,
                PitchQ12 = 4096,
                SpuChannel = (byte)(1 + i),
                IsLooping = false
            };
        }

        runtime.IsBgmPlaying = true;
        runtime.BgmPlaybackTicks = 0;
        runtime.ActiveSfxMask = 0;
        for (int i = 0; i < SfxCount; i++)
        {
            runtime.SfxCooldownFrames[i] = 0;
        }
    }

    public static void CalculateTelemetry(MenuAudioConfig config, MenuAudioTelemetry telemetry)
    {
        if (config == null || telemetry == null) return;

        telemetry.SoundRamTotalKb = 512;
        uint bytesSram = 0;

        for (int i = 0; i < SfxCount; i++)
        {
            if (config.SfxEntries[i] != null)
            {
                bytesSram += config.SfxEntries[i].SizeBytes;
            }
        }

        if (config.BgmMode == MenuBgmMode.VagLoop)
        {
            bytesSram += config.VagLoopSizeBytes;
        }

        telemetry.SoundRamMenuKb = (bytesSram + 1023) / 1024;

        telemetry.CdBandwidthKbs = config.BgmMode switch
        {
            MenuBgmMode.Cdda => 150,
            MenuBgmMode.Xa => 75,
            _ => 0
        };

        int voices = config.BgmMode == MenuBgmMode.VagLoop ? 1 : 0;
        voices += SfxCount;
        telemetry.ActiveSpuVoices = voices;

        telemetry.BufferUnderrunWarning = telemetry.CdBandwidthKbs > 300;
        telemetry.SramOverflowWarning = telemetry.SoundRamMenuKb > SramBudgetKb;
    }

    public static void UpdateRuntime(MenuAudioConfig config, MenuAudioRuntime runtime, int frameDelta)
    {
        if (config == null || runtime == null) return;

        if (runtime.IsBgmPlaying)
        {
            runtime.BgmPlaybackTicks += frameDelta;
        }

        for (int i = 0; i < SfxCount; i++)
        {
            if (runtime.SfxCooldownFrames[i] > 0)
            {
                runtime.SfxCooldownFrames[i] -= frameDelta;
                if (runtime.SfxCooldownFrames[i] <= 0)
                {
                    runtime.SfxCooldownFrames[i] = 0;
                    runtime.ActiveSfxMask &= ~(1 << i);
                }
            }
        }

        uint totalSram = 0;
        for (int i = 0; i < SfxCount; i++)
        {
            if (config.SfxEntries[i] != null)
            {
                totalSram += config.SfxEntries[i].SizeBytes;
            }
        }
        if (config.BgmMode == MenuBgmMode.VagLoop)
        {
            totalSram += config.VagLoopSizeBytes;
        }
        runtime.SoundRamUsedBytes = totalSram;
    }

    public static void TriggerSfx(MenuAudioConfig config, MenuAudioRuntime runtime, MenuSfxId sfxId)
    {
        if (config == null || runtime == null) return;
        int idx = (int)sfxId;
        if (idx < 0 || idx >= SfxCount) return;

        if (runtime.SfxCooldownFrames[idx] > 0) return;

        runtime.ActiveSfxMask |= (1 << idx);
        runtime.SfxCooldownFrames[idx] = 8;
    }

    public static void SetBgmMode(MenuAudioConfig config, MenuBgmMode mode)
    {
        if (config == null) return;
        config.BgmMode = mode;
    }

    public static void SetBgmVolume(MenuAudioConfig config, short volume)
    {
        if (config == null) return;
        if (volume < 0) volume = 0;
        if (volume > VolMax) volume = VolMax;
        config.BgmVolume = volume;
    }

    public static void SetSfxVolume(MenuAudioConfig config, short volume)
    {
        if (config == null) return;
        if (volume < 0) volume = 0;
        if (volume > VolMax) volume = VolMax;
        config.SfxVolume = volume;
        for (int i = 0; i < SfxCount; i++)
        {
            if (config.SfxEntries[i] != null)
            {
                config.SfxEntries[i].VolumeLeft = volume;
                config.SfxEntries[i].VolumeRight = volume;
            }
        }
    }
}
