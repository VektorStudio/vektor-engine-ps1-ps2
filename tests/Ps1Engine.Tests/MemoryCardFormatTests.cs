using Ps1Engine.Core.Assets.Save;
using Xunit;

namespace Ps1Engine.Tests;

public class MemoryCardFormatTests
{
    private static byte[] Header(int frames = 2, int blocks = 1)
    {
        var clut = new ushort[16];
        for (int i = 0; i < 16; i++) clut[i] = (ushort)(i * 0x0421);
        var icons = Enumerable.Range(0, frames).Select(f => Enumerable.Range(0, 128).Select(i => (byte)(i + f)).ToArray()).ToArray();
        return MemoryCardFormat.BuildSaveHeader(new SaveHeaderInfo("MEU JOGO 1", clut, icons, blocks));
    }

    [Fact]
    public void SaveHeaderFollowsTheScLayout()
    {
        byte[] h = Header();
        Assert.Equal(512, h.Length);
        Assert.Equal((byte)'S', h[0]);
        Assert.Equal((byte)'C', h[1]);
        Assert.Equal(0x12, h[2]);          // 2 quadros de ícone
        Assert.Equal(1, h[3]);             // 1 bloco
        Assert.Equal(new byte[] { 0x82, 0x6C }, h[4..6]);  // 'M' de largura total em Shift-JIS
        Assert.Equal(new byte[] { 0x81, 0x40 }, h[10..12]); // espaço de largura total
        Assert.Equal(0x0421, BitConverter.ToUInt16(h, 0x60 + 2)); // cor 1 da paleta
        Assert.Equal(1, h[0x100]);         // quadro 2 do ícone começa em 0x100
        Assert.All(h[0x180..0x200], b => Assert.Equal(0, b)); // quadro 3 ausente
    }

    [Fact]
    public void TitleIsLimitedTo32CharactersWithoutSplittingAPair()
    {
        byte[] t = MemoryCardFormat.EncodeTitle(new string('A', 40));
        Assert.Equal(64, t.Length);
        Assert.Equal(0x82, t[62]);
        Assert.Equal(0x60, t[63]);
    }

    [Fact]
    public void TitleNeverContainsSingleByteCharactersAsTheTrcRequires()
    {
        // TRC 1.3, 12.2.6: só Shift-JIS de 2 bytes (ASCII proibido). Acentos e "€" não existem no Shift-JIS.
        byte[] t = MemoryCardFormat.EncodeTitle("Ação é € ｱ ok?");
        int len = Array.IndexOf(t, (byte)0);
        Assert.True(len > 0 && len % 2 == 0);
        for (int i = 0; i < len; i += 2)
        {
            Assert.True(t[i] >= 0x81, $"byte {i} = 0x{t[i]:X2} não é início de par Shift-JIS");
        }
        Assert.Equal(new byte[] { 0x82, 0x60 }, t[0..2]); // "A" (o "ç" vira "c")
        Assert.Equal(new byte[] { 0x82, 0x83 }, t[2..4]); // "ｃ" de largura total
        Assert.Contains((byte)0x48, t[..len]);             // "？" no lugar de "€" e da katakana de meia largura
    }

    [Fact]
    public void AsciiFollowsTheSonyAscii2SjisTable()
    {
        // ascii2sjis() da Sony (sample/memcard/DONGLE/ASC2SJIS.C): três faixas + tabela de símbolos
        ushort[] k = [0x8140, 0x8149, 0x8168, 0x8194, 0x8190, 0x8193, 0x8195, 0x8166, 0x8169, 0x816a, 0x8196, 0x817b, 0x8143, 0x817c,
            0x8144, 0x815e, 0x8146, 0x8147, 0x8171, 0x8181, 0x8172, 0x8148, 0x8197, 0x816d, 0x818f, 0x816e, 0x814f, 0x8151, 0x8165,
            0x816f, 0x8162, 0x8170, 0x8150];
        static ushort Sony(int c, ushort[] k) => c switch
        {
            >= 0x30 and <= 0x39 => (ushort)(0x824f + c - 0x30),
            >= 0x41 and <= 0x5a => (ushort)(0x8260 + c - 0x41),
            >= 0x61 and <= 0x7a => (ushort)(0x8281 + c - 0x61),
            >= 0x20 and <= 0x2f => k[c - 0x20],
            >= 0x3a and <= 0x40 => k[c - 0x3a + 16],
            >= 0x5b and <= 0x60 => k[c - 0x5b + 23],
            _ => k[c - 0x7b + 29],
        };
        for (int c = 0x20; c <= 0x7e; c++)
        {
            byte[] t = MemoryCardFormat.EncodeTitle(((char)c).ToString());
            Assert.Equal(Sony(c, k), (ushort)((t[0] << 8) | t[1]));
        }
        // antes " e ' viravam 0xEEFC/0xEEFB (extensões NEC/IBM); Kanji nível 2 também não é permitido
        Assert.Equal(new byte[] { 0x81, 0x68, 0x81, 0x66 }, MemoryCardFormat.EncodeTitle("\"'")[..4]);
    }

    [Theory]
    [InlineData("BASLUS-00000SAVE?")]
    [InlineData("BASLUS-00000*")]
    public void WildcardsAreRejectedInFileNames(string name)
    {
        // TRC 1.3, 12.1.1: "?" e "*" são curingas da BIOS
        Assert.Throws<ArgumentException>(() => MemoryCardFormat.BuildCardImage([new(name, new byte[8192])]));
    }

    [Fact]
    public void FormattedEmptyCardIsValid()
    {
        byte[] card = MemoryCardFormat.BuildCardImage([]);
        var (problems, files) = MemoryCardFormat.Validate(card);
        Assert.Empty(problems);
        Assert.Empty(files);
        Assert.Equal(0xA0, card[128]);                         // bloco 1 livre
        Assert.Equal(0xFFFFFFFFu, BitConverter.ToUInt32(card, 16 * 128)); // nenhum setor defeituoso
        Assert.Equal(card[..128], card[(63 * 128)..(64 * 128)]); // quadro 63 = cópia do quadro 0
    }

    [Fact]
    public void FilesRoundTripIncludingMultiBlockChains()
    {
        byte[] one = new byte[8192];
        Header().CopyTo(one, 0);
        one[600] = 0x5A;
        byte[] two = new byte[16384];
        Header(1, 2).CopyTo(two, 0);
        two[9000] = 0xA5;
        byte[] card = MemoryCardFormat.BuildCardImage([new("BASLUS-01001SAVE", one), new("BASLUS-01001BIG", two)]);

        var (problems, files) = MemoryCardFormat.Validate(card);
        Assert.Empty(problems);
        Assert.Equal(2, files.Count);
        Assert.Equal("BASLUS-01001SAVE", files[0].FileName);
        Assert.Equal(one, files[0].Data);
        Assert.Equal(two, files[1].Data);
        Assert.Equal(0x51, card[2 * 128]);  // bloco 2: início do arquivo de 2 blocos
        Assert.Equal(0x53, card[3 * 128]);  // bloco 3: último
        Assert.Equal(2, BitConverter.ToUInt16(card, 2 * 128 + 8)); // próximo = bloco 3 (menos 1)
    }

    [Fact]
    public void ValidateDetectsCorruption()
    {
        byte[] data = new byte[8192];
        Header().CopyTo(data, 0);
        byte[] card = MemoryCardFormat.BuildCardImage([new("BASLUS-01001SAVE", data)]);
        card[128 + 20] ^= 1; // corrompe o quadro de diretório do bloco 1
        card[8192] = (byte)'X'; // e o cabeçalho SC
        var (problems, _) = MemoryCardFormat.Validate(card);
        Assert.Contains(problems, p => p.Contains("quadro 1", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("SC", StringComparison.Ordinal));
    }

    [Fact]
    public void GeneratedCSourceContainsTheExactHeaderBytes()
    {
        byte[] h = Header();
        string c = MemoryCardFormat.GenerateCSource("BASLUS-01001SAVE", "MEU JOGO \"1\"", h);
        Assert.Contains("g_SaveMcFileName[] = \"BASLUS-01001SAVE\"", c, StringComparison.Ordinal);
        Assert.Contains("MEU JOGO \\\"1\\\"", c, StringComparison.Ordinal);
        Assert.Contains("0x53, 0x43, 0x12, 0x01, 0x82, 0x6C", c, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => MemoryCardFormat.GenerateCSource("NOME-LONGO-DEMAIS-PARA-O-CARTAO", "x", h));
    }
}
