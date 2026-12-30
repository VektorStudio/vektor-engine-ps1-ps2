using System;
using System.Runtime.InteropServices;

namespace Ps1Engine.Core.Audio;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Ps1VabHeaderDto
{
    public uint Magic;            // 'VABp' (0x56414270)
    public uint Version;          // 0x00000004
    public uint VabId;            // ID atribuído após carga
    public uint WaveformSize;     // Tamanho total do .VB em bytes
    public ushort Reserved1;
    public ushort NumPrograms;    // 1..128
    public ushort NumTones;       // 1..16
    public ushort NumVags;        // 1..256
    public byte MasterVol;        // 0..127
    public byte MasterPan;        // 0..127
    public byte Reserved2_0;
    public byte Reserved2_1;
    public byte Reserved2_2;
    public byte Reserved2_3;
    public byte Reserved2_4;
    public byte Reserved2_5;
}

public static class Ps1VabSoundBank
{
    public const uint VabMagic = 0x56414270; // 'VABp'
    public const int SpuRamTotalBytes = 524288; // 512 KB
    public const int SpuRamReservedBytes = 4096; // 4 KB base reservada

    public static uint DecodeVagSize(ushort tableEntry)
    {
        // Conforme documentação oficial: deslocado 3 bits à esquerda (size << 3)
        return (uint)tableEntry << 3;
    }

    public static ushort EncodeVagSize(uint sizeBytes)
    {
        return (ushort)(sizeBytes >> 3);
    }

    /// <summary>Área de reverb reservada no topo da Sound RAM (tabela oficial em <see cref="SpuReverbPresets"/>, DT-46).</summary>
    public static uint GetReverbWorkAreaSize(int reverbMode) =>
        SpuReverbPresets.IsValidMode(reverbMode) ? (uint)SpuReverbPresets.ReservedBytes(reverbMode) : 0;

    public static bool ComputeMemoryLayout(
        uint waveformSize,
        int reverbMode,
        out uint spuBaseAddr,
        out uint freeRamBytes,
        out uint reverbWorkAreaBytes)
    {
        reverbWorkAreaBytes = GetReverbWorkAreaSize(reverbMode);
        spuBaseAddr = SpuRamReservedBytes; // 0x1000

        uint endLimit = (uint)(SpuRamTotalBytes - reverbWorkAreaBytes);
        if (spuBaseAddr + waveformSize > endLimit)
        {
            freeRamBytes = 0;
            return false;
        }

        freeRamBytes = endLimit - (spuBaseAddr + waveformSize);
        return true;
    }
}
