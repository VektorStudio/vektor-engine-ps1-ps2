using System.Text;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Saves;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>Os saves da engine no cartão do PS2 do PC (itens 40e e 40f): o texto, o inventário, o ícone e apagar.</summary>
public class SavesPs2Tests
{
    [Fact]
    public void EngineSaveIsReadEditedAndDeleted()
    {
        Ps2Cartao c = Ps2Cartao.Formatar();
        c.CriarPasta(Ps2Cartao.PastaDaEngine);
        c.Gravar(Ps2Cartao.PastaDaEngine + "/SAVE.BIN", Ps2Cartao.SaveDaEngine(Encoding.UTF8.GetBytes("vida=10")));
        c.Gravar(Ps2Cartao.PastaDaEngine + "/INVENT.BIN", Ps2Cartao.SaveDaEngine(SavesPc.InventarioBytes([(1, 3), (7, 1)])));
        c.Gravar(Ps2Cartao.PastaDaEngine + "/JOGO.ICN", Ps2Icone.Icn(Ps2Icone.Cubo()));
        SavePs2 s = SavesPc.ListarPs2(c).Single();
        Assert.True(s.SomaOk);
        Assert.Equal("vida=10", s.Texto);
        Assert.Equal([((ushort)1, (ushort)3), ((ushort)7, (ushort)1)], s.Inventario);
        Assert.Equal(128 * 128, s.Icone.Length);
        Assert.Equal(0xFFF8F8F8u, s.Icone[0]); // a textura branca do cubo (5 bits por cor)
        s.Texto = "vida=99";
        s.Inventario = [(1, 5)];
        SavesPc.GravarPs2(c, s);
        Ps2Cartao reaberto = Ps2Cartao.Abrir(c.Imagem);
        SavePs2 l = SavesPc.ListarPs2(reaberto).Single();
        Assert.Equal("vida=99", l.Texto);
        Assert.Equal([((ushort)1, (ushort)5)], l.Inventario);
        // o jogo confere a soma do mesmo jeito (o Cartao_Carregar): os dados voltam iguais
        Assert.Equal("vida=99", Encoding.UTF8.GetString(Ps2Cartao.DadosDoSave(reaberto.Ler(Ps2Cartao.PastaDaEngine + "/SAVE.BIN"))));
        SavesPc.ApagarPs2(reaberto, Ps2Cartao.PastaDaEngine);
        Assert.Empty(SavesPc.ListarPs2(reaberto));
    }

    [Fact]
    public void TamperedSaveShowsTheBadChecksum()
    {
        Ps2Cartao c = Ps2Cartao.Formatar();
        c.CriarPasta("/PS2ENGINE");
        byte[] s = Ps2Cartao.SaveDaEngine(Encoding.UTF8.GetBytes("abc"));
        s[^1] ^= 0xFF;
        c.Gravar("/PS2ENGINE/SAVE.BIN", s);
        SavePs2 l = SavesPc.ListarPs2(c).Single();
        Assert.False(l.SomaOk);
        Assert.Null(l.Texto);
        Assert.Throws<InvalidDataException>(() => SavesPc.InventarioDe([1, 2, 3]));
    }
}
