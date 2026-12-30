using System;

namespace Ps1Engine.Core.CdRom;

/// <summary>
/// Flags de submodo do sub-cabeçalho de 8 bytes de setores CD-XA Mode 2.
/// </summary>
[Flags]
public enum Ps1CdXaSubmode : byte
{
    None = 0x00,
    EndOfRecord = 0x01,
    Video = 0x02,
    Audio = 0x04,
    Data = 0x08,
    Trigger = 0x10,
    Form2 = 0x20,
    RealTime = 0x40,
    EndOfFile = 0x80
}

/// <summary>
/// Estrutura canônica do sub-cabeçalho CD-XA de 8 bytes.
/// </summary>
public readonly struct Ps1CdXaSubheader
{
    public byte FileNumber { get; }
    public byte ChannelNumber { get; }
    public Ps1CdXaSubmode Submode { get; }
    public byte CodingInfo { get; }

    public Ps1CdXaSubheader(byte fileNumber, byte channelNumber, Ps1CdXaSubmode submode, byte codingInfo)
    {
        FileNumber = fileNumber;
        ChannelNumber = channelNumber;
        Submode = submode;
        CodingInfo = codingInfo;
    }

    public bool IsAudio => (Submode & Ps1CdXaSubmode.Audio) != 0;
    public bool IsVideo => (Submode & Ps1CdXaSubmode.Video) != 0;
    public bool IsData => (Submode & Ps1CdXaSubmode.Data) != 0;
    public bool IsRealTime => (Submode & Ps1CdXaSubmode.RealTime) != 0;
    public bool IsForm2 => (Submode & Ps1CdXaSubmode.Form2) != 0;
}

/// <summary>
/// Cabeçalho de setor de 32 bytes do formato STR, conforme o <b>File Formats</b> da Sony (Technical Reference
/// 1998, cap. 1, "STR: Streaming (Movie) Data", figuras 1-3 e 1-5), tudo little endian:
/// 0 StSTATUS (id de formato 0110 + versão = 0x0160), 2 StTYPE (MDEC = 0x8001 | canal&lt;&lt;10),
/// 4 StSECTOR_OFFSET, 6 StSECTOR_SIZE, 8 StFRAME_NO (começa em 1), 12 StFRAME_SIZE (em palavras de 4 bytes),
/// 16 StMOVIE_WIDTH, 18 StMOVIE_HEIGHT, 20/24 reservados ao sistema. Cada setor tem 2048 bytes: 32 de
/// cabeçalho + 2016 de dados. Antes o projeto esperava 0x6001 e tratava StFRAME_SIZE como bytes (DT-47).
/// </summary>
public readonly struct Ps1StrSectorHeader
{
    public const ushort StatusMdec = 0x0160;
    public const ushort TypeMdec = 0x8001;
    public const int HeaderBytes = 32;
    public const int DataBytesPerSector = 2016;

    public ushort Status { get; init; }
    public ushort Type { get; init; }
    public ushort SectorOffset { get; init; }
    public ushort SectorCount { get; init; }
    public uint FrameNumber { get; init; }
    public uint FrameSizeWords { get; init; }
    public ushort Width { get; init; }
    public ushort Height { get; init; }

    /// <summary>Canal (multi-canal); 0 no streaming comum.</summary>
    public int Channel => (Type >> 10) & 0x1F;

    public uint FrameSizeBytes => FrameSizeWords * 4;

    /// <summary>Setor de animação MDEC válido segundo o Filefrmt.</summary>
    public bool IsValidMdec => Status == StatusMdec && (Type & 0x83FF) == TypeMdec
        && SectorCount > 0 && SectorOffset < SectorCount && FrameNumber >= 1;

    /// <summary>Monta os 32 bytes do cabeçalho (os campos reservados ficam em zero).</summary>
    public byte[] ToBytes()
    {
        var b = new byte[HeaderBytes];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(b, Status);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), Type);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(4), SectorOffset);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(6), SectorCount);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), FrameNumber);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(12), FrameSizeWords);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(16), Width);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(18), Height);
        return b;
    }

    /// <summary>Cabeçalho de um setor MDEC (canal 0..31).</summary>
    public static Ps1StrSectorHeader Mdec(int channel, ushort sectorOffset, ushort sectorCount, uint frameNumber,
        uint frameSizeWords, ushort width, ushort height) => new()
    {
        Status = StatusMdec,
        Type = (ushort)(TypeMdec | ((channel & 0x1F) << 10)),
        SectorOffset = sectorOffset,
        SectorCount = sectorCount,
        FrameNumber = frameNumber,
        FrameSizeWords = frameSizeWords,
        Width = width,
        Height = height,
    };
}

/// <summary>
/// Gerenciador e decodificador lógico de CD-XA, CdlFILTER e STR Cinema.
/// </summary>
public static class Ps1CdXaStreamer
{
    public const int SpuCdMaxVolume = 0x7FFF; // 32767

    /// <summary>
    /// Calcula a razão de interleave de setores (Data/Gap ratio) baseada na tabela oficial SCEE.
    /// </summary>
    public static int GetInterleaveGap(bool doubleSpeed, bool is18kHz, bool isStereo)
    {
        if (doubleSpeed)
        {
            if (!is18kHz)
            {
                return isStereo ? 8 : 16;
            }
            return isStereo ? 16 : 32;
        }

        if (!is18kHz)
        {
            return isStereo ? 4 : 8;
        }
        return isStereo ? 8 : 16;
    }

    /// <summary>
    /// Valida integridade do subheader CD-XA verificando duplicação de bytes.
    /// </summary>
    public static bool ValidateSubheaderBytes(ReadOnlySpan<byte> subheader8Bytes)
    {
        if (subheader8Bytes.Length < 8)
        {
            return false;
        }

        return subheader8Bytes[0] == subheader8Bytes[4] &&
               subheader8Bytes[1] == subheader8Bytes[5] &&
               subheader8Bytes[2] == subheader8Bytes[6] &&
               subheader8Bytes[3] == subheader8Bytes[7];
    }

    /// <summary>
    /// Parser do subheader CD-XA a partir de um bloco de 8 bytes.
    /// </summary>
    public static Ps1CdXaSubheader ParseSubheader(ReadOnlySpan<byte> subheader8Bytes)
    {
        if (subheader8Bytes.Length < 8)
        {
            return new Ps1CdXaSubheader(0, 0, Ps1CdXaSubmode.None, 0);
        }

        return new Ps1CdXaSubheader(
            subheader8Bytes[0],
            subheader8Bytes[1],
            (Ps1CdXaSubmode)subheader8Bytes[2],
            subheader8Bytes[3]
        );
    }

    /// <summary>
    /// Parser do cabeçalho de setor de vídeo STR de 32 bytes.
    /// </summary>
    public static bool TryParseStrHeader(ReadOnlySpan<byte> sectorData, out Ps1StrSectorHeader header)
    {
        if (sectorData.Length < Ps1StrSectorHeader.HeaderBytes)
        {
            header = default;
            return false;
        }
        header = new Ps1StrSectorHeader
        {
            Status = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(sectorData),
            Type = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(sectorData[2..]),
            SectorOffset = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(sectorData[4..]),
            SectorCount = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(sectorData[6..]),
            FrameNumber = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(sectorData[8..]),
            FrameSizeWords = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(sectorData[12..]),
            Width = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(sectorData[16..]),
            Height = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(sectorData[18..]),
        };
        return header.IsValidMdec;
    }

    /// <summary>
    /// Limita e normaliza o volume de entrada de CD na SPU (0..32767).
    /// </summary>
    public static (int left, int right) ClampSpuCdVolume(int left, int right)
    {
        int l = Math.Clamp(left, 0, SpuCdMaxVolume);
        int r = Math.Clamp(right, 0, SpuCdMaxVolume);
        return (l, r);
    }

    /// <summary>
    /// A linha do I-Cache de um endereço: 4 KB com mapeamento direto, 256 linhas de 16 bytes; a linha são os bits 11..4
    /// do endereço (psx-spx, "Memory Map", i-Cache).
    /// </summary>
    public static int ICacheLine(uint addr) => (int)((addr >> 4) & 0xFF);

    /// <summary>A etiqueta (tag) da linha: os bits 31..12 do endereço físico (KUSEG, KSEG0 e KSEG1 são a mesma RAM).</summary>
    public static uint ICacheTag(uint addr) => (addr & 0x1FFFFFFF) >> 12;

    /// <summary>
    /// Dois endereços disputam o I-Cache quando caem na mesma linha (bits 11..4) com etiquetas diferentes: um tira o
    /// outro do cache a cada vez (psx-spx: 80001234h e 800F1234h usam a mesma linha 23h). Na mesma linha e com a mesma
    /// etiqueta é o mesmo bloco de 16 bytes, que cabe junto.
    /// </summary>
    public static bool CheckICacheThrashing(uint addr1, uint addr2) =>
        ICacheLine(addr1) == ICacheLine(addr2) && ICacheTag(addr1) != ICacheTag(addr2);
}
