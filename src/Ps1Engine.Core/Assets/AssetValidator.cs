using System.Buffers.Binary;
using System.Globalization;

namespace Ps1Engine.Core.Assets;

/// <summary>
/// Validação estrutural de assets do PS1 (mesmas regras do tools/verify/verify.py).
/// Cada método devolve a lista de problemas; vazia = válido.
/// </summary>
public static class AssetValidator
{
    public static List<string> Validate(string path, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(data);
        return Path.GetExtension(path).ToUpperInvariant() switch
        {
            ".TIM" => Tim(data),
            ".TMD" => Tmd(data),
            ".VAG" => Vag(data),
            ".STR" => [.. Video.StrFile.Read(data).Problems],
            _ => [],
        };
    }

    public static List<string> Tim(ReadOnlySpan<byte> d)
    {
        var p = new List<string>();
        if (d.Length < 8 || BinaryPrimitives.ReadUInt32LittleEndian(d) != 0x10) { p.Add("magic TIM (0x10) ausente"); return p; }
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(d[4..]);
        int off = 8;
        int blocks = (flags & 8) != 0 ? 2 : 1;
        for (int b = 0; b < blocks; b++)
        {
            if (off + 12 > d.Length) { p.Add("bloco truncado"); return p; }
            uint len = BinaryPrimitives.ReadUInt32LittleEndian(d[off..]);
            int w = BinaryPrimitives.ReadUInt16LittleEndian(d[(off + 8)..]);
            int h = BinaryPrimitives.ReadUInt16LittleEndian(d[(off + 10)..]);
            if (len != 12 + (uint)(w * h * 2)) p.Add(string.Create(CultureInfo.InvariantCulture, $"bloco {b}: tamanho {len} incoerente com {w}x{h}"));
            off += (int)len;
        }
        if (off != d.Length) p.Add(string.Create(CultureInfo.InvariantCulture, $"fim calculado {off} != tamanho {d.Length}"));
        return p;
    }

    public static List<string> Tmd(ReadOnlySpan<byte> d)
    {
        var p = new List<string>();
        if (d.Length < 12 || BinaryPrimitives.ReadUInt32LittleEndian(d) != 0x41) { p.Add("magic TMD (0x41) ausente"); return p; }
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(d[4..]);
        uint nobj = BinaryPrimitives.ReadUInt32LittleEndian(d[8..]);
        if (nobj == 0 || 12 + nobj * 28 > d.Length) { p.Add("tabela de objetos inválida"); return p; }
        long rel = (flags & 1) != 0 ? 0 : 12;
        for (int o = 0; o < nobj; o++)
        {
            ReadOnlySpan<byte> e = d[(12 + o * 28)..];
            uint vt = BinaryPrimitives.ReadUInt32LittleEndian(e), nv = BinaryPrimitives.ReadUInt32LittleEndian(e[4..]);
            uint nt = BinaryPrimitives.ReadUInt32LittleEndian(e[8..]), nn = BinaryPrimitives.ReadUInt32LittleEndian(e[12..]);
            uint pt = BinaryPrimitives.ReadUInt32LittleEndian(e[16..]), np = BinaryPrimitives.ReadUInt32LittleEndian(e[20..]);
            if (nv == 0) p.Add($"objeto {o}: zero vértices");
            if (rel + vt + nv * 8L > d.Length) p.Add($"objeto {o}: vértices além do fim");
            if (rel + nt + nn * 8L > d.Length) p.Add($"objeto {o}: normais além do fim");
            long pos = rel + pt;
            for (int i = 0; i < np; i++)
            {
                if (pos + 4 > d.Length) { p.Add($"objeto {o}: primitiva {i} além do fim"); break; }
                int ilen = d[(int)pos + 1];
                if (ilen == 0) { p.Add($"objeto {o}: primitiva {i} com ilen 0"); break; }
                pos += 4 + ilen * 4;
                if (pos > d.Length) { p.Add($"objeto {o}: primitiva {i} termina além do fim"); break; }
            }
        }
        return p;
    }

    public static List<string> Vag(ReadOnlySpan<byte> d)
    {
        var p = new List<string>();
        if (d.Length < 64 || !d[..4].SequenceEqual("VAGp"u8)) { p.Add("assinatura VAGp ausente"); return p; }
        uint version = BinaryPrimitives.ReadUInt32BigEndian(d[4..]);
        uint size = BinaryPrimitives.ReadUInt32BigEndian(d[12..]);
        uint rate = BinaryPrimitives.ReadUInt32BigEndian(d[16..]);
        if (version is not (2 or 3 or 4 or 0x20)) p.Add(string.Create(CultureInfo.InvariantCulture, $"versão {version} inválida (cabeçalho deve ser big-endian)"));
        if (size != d.Length - 48) p.Add(string.Create(CultureInfo.InvariantCulture, $"tamanho de dados {size} != {d.Length - 48}"));
        if (rate is < 1000 or > 48000) p.Add(string.Create(CultureInfo.InvariantCulture, $"taxa {rate} Hz fora de 1000..48000"));
        if ((d.Length - 48) % 16 != 0) p.Add("dados não múltiplos de 16 bytes");
        else p.AddRange(VagBlocks(d[48..]));
        return p;
    }

    /// <summary>
    /// Regras dos blocos SPU-ADPCM (psx-spx, "Sample Data" e "Flag Bits"; "CD-XA ADPCM" para o shift):
    /// filtro 0..4, shift 0..12 (13..15 reservados), bits 3..7 do byte de flags em zero e pelo menos um bloco com
    /// Loop End (bit 0) — sem ele a voz continua tocando o que vier depois na Sound RAM. As combinações 01h
    /// (fim + silêncio) e 03h (fim + repetição) são válidas; a regra "SPU-01" dos prompts proibia 01h, o que
    /// reprovaria VAGs corretos (inclusive os do próprio encoder da engine).
    /// </summary>
    public static List<string> VagBlocks(ReadOnlySpan<byte> blocks)
    {
        var p = new List<string>();
        bool hasEnd = false;
        int badFilter = -1, badShift = -1, badFlags = -1;
        for (int b = 0; b + 16 <= blocks.Length; b += 16)
        {
            byte head = blocks[b], flags = blocks[b + 1];
            if (badFilter < 0 && ((head >> 4) & 7) > 4) badFilter = b / 16;
            if (badShift < 0 && (head & 15) > 12) badShift = b / 16;
            if (badFlags < 0 && (flags & 0xF8) != 0) badFlags = b / 16;
            if ((flags & 1) != 0) hasEnd = true;
        }
        if (badFilter >= 0) p.Add(string.Create(CultureInfo.InvariantCulture, $"bloco {badFilter}: filtro > 4 (o SPU-ADPCM tem 5 filtros, 0..4)"));
        if (badShift >= 0) p.Add(string.Create(CultureInfo.InvariantCulture, $"bloco {badShift}: shift 13..15 é reservado (age como 9)"));
        if (badFlags >= 0) p.Add(string.Create(CultureInfo.InvariantCulture, $"bloco {badFlags}: bits 3..7 das flags deveriam ser 0"));
        if (blocks.Length >= 16 && !hasEnd) p.Add("nenhum bloco com Loop End (flag bit 0): a voz tocaria o que vem depois na Sound RAM");
        return p;
    }
}
