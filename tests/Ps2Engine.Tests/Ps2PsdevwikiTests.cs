using System.Buffers.Binary;
using System.Text;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O que o psdevwiki (docs/ps2/PSDEVWIKI_NOTAS.md) diz e o C# da engine segue: o SYSTEM.CNF com BOOT2, VER e VMODE
/// nessa ordem (com a versão e a região do projeto) e o superbloco do cartão de 8 MB com os valores do sistema de
/// arquivos descrito lá (assinatura, versão 1.2.0.0, páginas de 512, 2 por cluster, 16 por bloco, 8192 clusters, início
/// alocável 41, fim 8135, raiz em 0, blocos de reserva 1023 e 1022, FAT indireta no cluster 8, tipo 2).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2PsdevwikiTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2wiki_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2PsdevwikiTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [Fact]
    public void SystemCnfHasBoot2VerAndVmodeInOrderFromTheProject()
    {
        string iso = Path.Combine(_dir, "a.iso");
        Ps2Iso.Gravar(iso, [0x7F, (byte)'E', (byte)'L', (byte)'F'], new Dictionary<string, byte[]>(), "TESTE", "1.03", "pal");
        byte[] d = File.ReadAllBytes(iso);
        string texto = Encoding.ASCII.GetString(d);
        Assert.Contains("BOOT2 = cdrom0:\\JOGO.ELF;1\r\nVER = 1.03\r\nVMODE = PAL\r\n", texto, StringComparison.Ordinal);
        // uma versão fora do formato volta para 1.00, e qualquer outra região é NTSC
        Ps2Iso.Gravar(iso, [0x7F, (byte)'E', (byte)'L', (byte)'F'], new Dictionary<string, byte[]>(), "TESTE", "v2", "x");
        Assert.Contains("VER = 1.00\r\nVMODE = NTSC\r\n", Encoding.ASCII.GetString(File.ReadAllBytes(iso)), StringComparison.Ordinal);
    }

    [Fact]
    public void FormattedCardSuperblockMatchesTheWikiFileSystem()
    {
        Ps2Cartao c = Ps2Cartao.Formatar();
        byte[] s = c.Imagem.AsSpan(0, 512).ToArray();
        Assert.Equal("Sony PS2 Memory Card Format ", Encoding.ASCII.GetString(s, 0, 28));
        Assert.Equal("1.2.0.0", Encoding.ASCII.GetString(s, 28, 7));
        Assert.Equal((512, 2, 16), (BinaryPrimitives.ReadUInt16LittleEndian(s.AsSpan(40)), BinaryPrimitives.ReadUInt16LittleEndian(s.AsSpan(42)), BinaryPrimitives.ReadUInt16LittleEndian(s.AsSpan(44))));
        Assert.Equal((8192u, 41u, 8135u, 0u), (BinaryPrimitives.ReadUInt32LittleEndian(s.AsSpan(48)), BinaryPrimitives.ReadUInt32LittleEndian(s.AsSpan(52)), BinaryPrimitives.ReadUInt32LittleEndian(s.AsSpan(56)), BinaryPrimitives.ReadUInt32LittleEndian(s.AsSpan(60))));
        Assert.Equal((1023u, 1022u), (BinaryPrimitives.ReadUInt32LittleEndian(s.AsSpan(64)), BinaryPrimitives.ReadUInt32LittleEndian(s.AsSpan(68))));
        Assert.Equal(8u, BinaryPrimitives.ReadUInt32LittleEndian(s.AsSpan(80)));
        Assert.Equal(2, s[336]);
        // 1024 blocos de 16 páginas de 528 bytes (512 + 16 de ECC): 8.650.752 bytes
        Assert.Equal(8_650_752, c.Imagem.Length);
    }
}
