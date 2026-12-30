using System;
using Ps1Engine.Core.CdRom;
using Xunit;

namespace Ps1Engine.Tests;

public class Block3SiliconTests
{
    [Fact]
    public void CdXaInterleaveGapCalculationMatchesSceeSpecs()
    {
        // Double Speed (2x), 37.8 kHz, Stereo => 1 sector / 7 gap => 8 total channels
        int gap2xStereo37 = Ps1CdXaStreamer.GetInterleaveGap(doubleSpeed: true, is18kHz: false, isStereo: true);
        Assert.Equal(8, gap2xStereo37);

        // Double Speed (2x), 37.8 kHz, Mono => 16 channels
        int gap2xMono37 = Ps1CdXaStreamer.GetInterleaveGap(doubleSpeed: true, is18kHz: false, isStereo: false);
        Assert.Equal(16, gap2xMono37);

        // Standard Speed (1x), 37.8 kHz, Stereo => 4 channels
        int gap1xStereo37 = Ps1CdXaStreamer.GetInterleaveGap(doubleSpeed: false, is18kHz: false, isStereo: true);
        Assert.Equal(4, gap1xStereo37);

        // Standard Speed (1x), 18.9 kHz, Mono => 16 channels
        int gap1xMono18 = Ps1CdXaStreamer.GetInterleaveGap(doubleSpeed: false, is18kHz: true, isStereo: false);
        Assert.Equal(16, gap1xMono18);
    }

    [Fact]
    public void CdXaSubheaderValidationAndParsing()
    {
        byte[] validSubheader = new byte[] {
            1, 2, (byte)(Ps1CdXaSubmode.Audio | Ps1CdXaSubmode.Form2 | Ps1CdXaSubmode.RealTime), 0x01,
            1, 2, (byte)(Ps1CdXaSubmode.Audio | Ps1CdXaSubmode.Form2 | Ps1CdXaSubmode.RealTime), 0x01
        };

        Assert.True(Ps1CdXaStreamer.ValidateSubheaderBytes(validSubheader));

        var parsed = Ps1CdXaStreamer.ParseSubheader(validSubheader);
        Assert.Equal(1, parsed.FileNumber);
        Assert.Equal(2, parsed.ChannelNumber);
        Assert.True(parsed.IsAudio);
        Assert.True(parsed.IsForm2);
        Assert.True(parsed.IsRealTime);
        Assert.False(parsed.IsVideo);

        byte[] corruptedSubheader = new byte[] {
            1, 2, (byte)Ps1CdXaSubmode.Audio, 0x01,
            1, 3, (byte)Ps1CdXaSubmode.Audio, 0x01 // Channel mismatch
        };
        Assert.False(Ps1CdXaStreamer.ValidateSubheaderBytes(corruptedSubheader));
    }

    [Fact]
    public void StrSectorHeaderFollowsTheSonyFileFormatsManual()
    {
        // Bytes montados à mão pelas figuras 1-3/1-5 do File Formats (Sony, cap. 1), little endian:
        // StSTATUS 0x0160, StTYPE 0x8001 | canal<<10, offset do setor, setores do quadro, nº do quadro (>= 1),
        // tamanho do quadro em palavras, largura, altura.
        byte[] sector = new byte[32];
        sector[0] = 0x60; sector[1] = 0x01;              // 0x0160
        sector[2] = 0x01; sector[3] = 0x8C;              // 0x8C01 = 0x8001 | (3 << 10)
        sector[4] = 4; sector[6] = 8;                    // setor 4 de 8
        sector[8] = 120;                                 // quadro 120
        sector[12] = 0xF8; sector[13] = 0x0F;            // 0x0FF8 palavras = 16352 bytes
        sector[16] = 0x40; sector[17] = 0x01;            // 320
        sector[18] = 0xF0;                               // 240

        Assert.True(Ps1CdXaStreamer.TryParseStrHeader(sector, out var h));
        Assert.Equal(3, h.Channel);
        Assert.Equal(4, h.SectorOffset);
        Assert.Equal(8, h.SectorCount);
        Assert.Equal(120u, h.FrameNumber);
        Assert.Equal(16352u, h.FrameSizeBytes);
        Assert.Equal(320, h.Width);
        Assert.Equal(240, h.Height);
        Assert.Equal(sector, h.ToBytes());

        // o "magic" 0x6001 que o projeto usava antes não é STR
        byte[] old = (byte[])sector.Clone();
        old[0] = 0x01; old[1] = 0x60;
        Assert.False(Ps1CdXaStreamer.TryParseStrHeader(old, out _));
        // número do quadro começa em 1; offset do setor tem de ser menor que o total
        byte[] frameZero = (byte[])sector.Clone();
        frameZero[8] = 0;
        Assert.False(Ps1CdXaStreamer.TryParseStrHeader(frameZero, out _));
        byte[] badOffset = (byte[])sector.Clone();
        badOffset[4] = 8;
        Assert.False(Ps1CdXaStreamer.TryParseStrHeader(badOffset, out _));
    }

    [Fact]
    public void ICacheThrashingAndVolumeClamping()
    {
        // Lower 12 bits match (0x040)
        uint funcA = 0x80010040;
        uint funcB = 0x80021040;
        Assert.True(Ps1CdXaStreamer.CheckICacheThrashing(funcA, funcB));

        // Different lower 12 bits
        uint funcC = 0x80010080;
        Assert.False(Ps1CdXaStreamer.CheckICacheThrashing(funcA, funcC));

        // Volume clamping
        var (left, right) = Ps1CdXaStreamer.ClampSpuCdVolume(-100, 50000);
        Assert.Equal(0, left);
        Assert.Equal(32767, right);
    }
}
