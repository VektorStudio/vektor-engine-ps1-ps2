using System.Buffers.Binary;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Assets.Save;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// P32 (12/11/2026, a análise Reversa): o save do PS1 em duas cópias alternadas com a sequência e o CRC32 nos últimos 16
/// bytes do bloco. O CRC32 por nibble do memcard.c confere com o CRC32 padrão (o valor de referência e uma conta bit a
/// bit), a tabela do C é a mesma do Core, e o nome da cópia B segue a regra do BuildPath.
/// </summary>
public class SaveDuasCopiasTests
{
    /// <summary>O CRC32 bit a bit (o polinômio refletido 0xEDB88320), a referência.</summary>
    private static uint Crc32BitABit(ReadOnlySpan<byte> data)
    {
        uint c = 0xFFFFFFFFu;
        foreach (byte b in data)
        {
            c ^= b;
            for (int k = 0; k < 8; k++) c = (c & 1u) != 0 ? (c >> 1) ^ 0xEDB88320u : c >> 1;
        }
        return ~c;
    }

    [Fact]
    public void OCrc32PorNibbleEOPadrao()
    {
        Assert.Equal(0xCBF43926u, MemoryCardFormat.Crc32("123456789"u8)); // o valor de verificação do CRC-32
        var rnd = new Random(32);
        for (int n = 0; n < 64; n++)
        {
            byte[] d = new byte[rnd.Next(0, 9000)];
            rnd.NextBytes(d);
            Assert.Equal(Crc32BitABit(d), MemoryCardFormat.Crc32(d));
        }
    }

    [Fact]
    public void ATabelaDoMemcardCEAMesmaDoCore()
    {
        string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string c = File.ReadAllText(Path.Combine(root, "engines", "ps1", "src", "memcard.c"));
        Match m = Regex.Match(c, @"k_crc_nib\[16\]\s*=\s*\{([^}]*)\}");
        Assert.True(m.Success, "a tabela k_crc_nib do memcard.c");
        uint[] daC = [.. Regex.Matches(m.Groups[1].Value, @"0x([0-9A-Fa-f]{8})u").Select(x => Convert.ToUInt32(x.Groups[1].Value, 16))];
        Assert.Equal(16, daC.Length);
        // cada entrada é o CRC do nibble i com 4 passos do polinômio
        for (uint i = 0; i < 16; i++)
        {
            uint e = i;
            for (int k = 0; k < 4; k++) e = (e & 1u) != 0 ? (e >> 1) ^ 0xEDB88320u : e >> 1;
            Assert.Equal(e, daC[i]);
        }
    }

    [Theory]
    [InlineData("BASLUS-00000MEUJOGO", "BASLUS-00000MEUJOGOB")]  // 19 letras: ganha o "B"
    [InlineData("BASLUS-00000HOLLOWCK", "BASLUS-00000HOLLOWCB")] // já tem 20: a última vira "B"
    [InlineData("BASLUS-00000HOLLOWCB", "BASLUS-00000HOLLOWCC")] // e se já era "B", vira "C" (não repete a A)
    public void ONomeDaCopiaB(string a, string b)
    {
        Assert.Equal(b, MemoryCardFormat.CopyBName(a));
        Assert.True(b.Length <= MemoryCardFormat.MaxFileNameLength);
        Assert.NotEqual(a, b);
    }

    private static byte[] Bloco(uint seq)
    {
        byte[] b = new byte[MemoryCardFormat.BlockSize];
        b[0] = (byte)'S';
        b[1] = (byte)'C';
        for (int i = 512; i < 600; i++) b[i] = (byte)i;
        int ofs = b.Length - MemoryCardFormat.TrailerSize;
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(ofs), MemoryCardFormat.TrailerMagic);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(ofs + 4), seq);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(ofs + 8), (uint)ofs);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(ofs + 12), MemoryCardFormat.Crc32(b.AsSpan(0, ofs)));
        return b;
    }

    [Fact]
    public void ASequenciaDoFimDoBloco()
    {
        Assert.Equal(7u, MemoryCardFormat.SaveSequence(Bloco(7)));
        byte[] estragado = Bloco(7);
        estragado[4100] ^= 1; // a metade de trás mudou: a gravação interrompida
        Assert.Null(MemoryCardFormat.SaveSequence(estragado));
        byte[] antigo = Bloco(7);
        Array.Clear(antigo, antigo.Length - MemoryCardFormat.TrailerSize, MemoryCardFormat.TrailerSize);
        Assert.Equal(0u, MemoryCardFormat.SaveSequence(antigo)); // o save de antes (sem o fim) vale com a sequência 0
    }
}
