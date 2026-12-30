using System.Buffers.Binary;
using Ps1Engine.Core.Assets.Save;
using Ps1Engine.Core.Saves;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Os saves do jogo de PS1 no cartão do PC (itens 40e e 40f): ler, mudar com a soma refeita e apagar.</summary>
public class SavesPs1Tests
{
    private static byte[] Save(short vida, uint flags)
    {
        var clut = new ushort[16];
        clut[1] = 0x001F; // vermelho
        var quadro = new byte[128];
        Array.Fill(quadro, (byte)0x11);
        byte[] h = MemoryCardFormat.BuildSaveHeader(new SaveHeaderInfo("MEU JOGO 1", clut, [quadro]));
        var d = new byte[MemoryCardFormat.BlockSize];
        h.CopyTo(d, 0);
        var p = d.AsSpan(SavePs1.Payload);
        BinaryPrimitives.WriteUInt32LittleEndian(p, SavePs1.Magia);
        BinaryPrimitives.WriteUInt32LittleEndian(p[4..], 2);
        BinaryPrimitives.WriteUInt32LittleEndian(p[8..], 3);
        BinaryPrimitives.WriteInt16LittleEndian(p[26..], vida);
        BinaryPrimitives.WriteUInt32LittleEndian(p[28..], flags);
        BinaryPrimitives.WriteUInt32LittleEndian(p[32..], 600);
        BinaryPrimitives.WriteUInt32LittleEndian(p[40..], SavesPc.SomaPs1(d));
        return d;
    }

    [Fact]
    public void SaveIsReadEditedWithANewChecksumAndDeleted()
    {
        byte[] cartao = MemoryCardFormat.BuildCardImage([new MemoryCardFile("BASLUS-00000JOGO", Save(80, 0x0003_0005)), new MemoryCardFile("OUTRO", Save(10, 0))]);
        List<SavePs1> saves = SavesPc.ListarPs1(cartao);
        Assert.Equal(2, saves.Count);
        SavePs1 s = saves.Single(x => x.Arquivo == "BASLUS-00000JOGO");
        Assert.True(s.DaEngine && s.SomaOk);
        Assert.Equal("MEU JOGO 1", s.Titulo);
        Assert.Equal((3u, (short)80, (ushort)5, (ushort)3, 600u), (s.Sala, s.Vida, s.Itens, s.Cenas, s.Segundos));
        Assert.Equal(0xFF0000F8u, s.Icone[0]); // a cor 1 da paleta (o vermelho 5 bits)
        // dá o item 4 e enche a vida: a soma é refeita e o jogo aceita o save
        s.Vida = 100;
        s.Itens |= 1 << 3;
        byte[] novo = SavesPc.GravarPs1(cartao, s);
        SavePs1 lido = SavesPc.ListarPs1(novo).Single(x => x.Arquivo == "BASLUS-00000JOGO");
        Assert.True(lido.SomaOk);
        Assert.Equal(((short)100, (ushort)13, (ushort)3), (lido.Vida, lido.Itens, lido.Cenas));
        Assert.Empty(MemoryCardFormat.Validate(novo).Problems);
        // apagar tira só aquele
        byte[] sem = SavesPc.ApagarPs1(novo, "OUTRO");
        Assert.Equal(["BASLUS-00000JOGO"], SavesPc.ListarPs1(sem).Select(x => x.Arquivo));
    }

    /// <summary>O bloco INVT como o memcard.c do jogo grava (item 48c): depois do payload (44) e das opções (20).</summary>
    private static void Inventario(byte[] d, params (int Id, ushort Qtd)[] itens)
    {
        var b = d.AsSpan(SavePs1.Payload + 44 + 20, 76);
        BinaryPrimitives.WriteUInt32LittleEndian(b, 0x54564E49); // "INVT"
        BinaryPrimitives.WriteUInt32LittleEndian(b[4..], 1);
        foreach (var (id, q) in itens) BinaryPrimitives.WriteUInt16LittleEndian(b[(8 + (id - 1) * 2)..], q);
        uint x = 0;
        for (int i = 0; i < 18; i++) x ^= BinaryPrimitives.ReadUInt32LittleEndian(b[(i * 4)..]);
        BinaryPrimitives.WriteUInt32LittleEndian(b[72..], x ^ 0x1A7E5u);
    }

    [Fact]
    public void InventoryBlockIsReadAndRewrittenWithItsOwnChecksum()
    {
        byte[] d = Save(80, 0x0000_0005);
        Inventario(d, (1, 30), (3, 1));
        byte[] cartao = MemoryCardFormat.BuildCardImage([new MemoryCardFile("BASLUS-00000JOGO", d), new MemoryCardFile("VELHO", Save(10, 1))]);
        var saves = SavesPc.ListarPs1(cartao);
        SavePs1 s = saves.Single(x => x.Arquivo == "BASLUS-00000JOGO");
        Assert.True(s.TemInventario && s.InventarioOk && s.SomaOk);
        Assert.Equal([((ushort)1, (ushort)30), ((ushort)3, (ushort)1)], s.Inventario);
        // o save de antes do inventário: sem o bloco (o jogo conta 1 de cada item pelos bits)
        Assert.False(saves.Single(x => x.Arquivo == "VELHO").TemInventario);
        // pegou mais munição e o item 7: o bloco inteiro é refeito com a soma nova
        s.Inventario = [(1, 42), (3, 1), (7, 2)];
        byte[] novo = SavesPc.GravarPs1(cartao, s);
        SavePs1 lido = SavesPc.ListarPs1(novo).Single(x => x.Arquivo == "BASLUS-00000JOGO");
        Assert.True(lido.InventarioOk && lido.SomaOk);
        Assert.Equal([((ushort)1, (ushort)42), ((ushort)3, (ushort)1), ((ushort)7, (ushort)2)], lido.Inventario);
        byte[] esperado = (byte[])d.Clone();
        Inventario(esperado, (1, 42), (3, 1), (7, 2));
        byte[] gravado = MemoryCardFormat.Validate(novo).Files.Single(f => f.FileName == "BASLUS-00000JOGO").Data;
        Assert.Equal(esperado.AsSpan(SavePs1.PosInventario, SavePs1.InventarioBytes).ToArray(), gravado.AsSpan(SavePs1.PosInventario, SavePs1.InventarioBytes).ToArray());
        // o item fora de 1..32 é recusado
        lido.Inventario = [(33, 1)];
        Assert.Throws<InvalidDataException>(() => SavesPc.GravarPs1(novo, lido));
    }

    [Fact]
    public void Ps1GameUsesTheSameInventoryLayoutAsTheStudio()
    {
        // os tamanhos que o memcard.c confere na compilação são os mesmos que o Studio usa
        string h = File.ReadAllText(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "engines", "ps1", "include", "memcard.h"));
        Assert.Contains("#define MEMCARD_PAYLOAD_BYTES   44", h, StringComparison.Ordinal);
        Assert.Contains("#define MEMCARD_OPTIONS_BYTES   20", h, StringComparison.Ordinal);
        Assert.Contains($"#define MEMCARD_INVENTORY_BYTES {SavePs1.InventarioBytes}", h, StringComparison.Ordinal);
        Assert.Contains("0x54564E49", h, StringComparison.Ordinal);
        Assert.Equal(SavePs1.Payload + 44 + 20, SavePs1.PosInventario);
    }

    [Fact]
    public void BrokenChecksumIsShownAndForeignSavesAreNotEdited()
    {
        byte[] d = Save(50, 0);
        d[SavePs1.Payload + 26] ^= 1; // a vida mudou sem refazer a soma
        var estranho = new byte[MemoryCardFormat.BlockSize];
        MemoryCardFormat.BuildSaveHeader(new SaveHeaderInfo("OUTRO JOGO", new ushort[16], [new byte[128]])).CopyTo(estranho, 0);
        byte[] cartao = MemoryCardFormat.BuildCardImage([new MemoryCardFile("A", d), new MemoryCardFile("B", estranho)]);
        var saves = SavesPc.ListarPs1(cartao);
        Assert.False(saves.Single(x => x.Arquivo == "A").SomaOk);
        SavePs1 b = saves.Single(x => x.Arquivo == "B");
        Assert.False(b.DaEngine);
        Assert.Throws<InvalidDataException>(() => SavesPc.GravarPs1(cartao, b));
    }
}
