using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>O orçamento da sala (item 49e): o que ela usa contra os limites reais da engine, com o aviso perto e o estouro.</summary>
public sealed class Ps2OrcamentoTests
{
    [Fact]
    public void RoomBudgetSumsWhatIsPlacedAndWarnsNearAndOverTheLimit()
    {
        var modelos = new List<GastoModelo> { new("parede", 3000, 66 * 1024), new("cadeira", 600, 10 * 1024), new("lustre", 900, 0) };
        var sala = new SalaCena
        {
            Nome = "hall",
            Objetos = [.. Enumerable.Range(0, 4).Select(_ => new ObjetoCena { Modelo = "parede" }), .. Enumerable.Range(0, 6).Select(_ => new ObjetoCena { Modelo = "cadeira" })],
            Luzes = [new LuzCena(), new LuzCena()],
            Portas = [new PortaCena()],
        };
        var spawns = new List<PontoSpawn> { new() { Sala = "hall", Maximo = 8 }, new() { Sala = "hall", Maximo = 8 }, new() { Sala = "hall", Maximo = 8 }, new() { Sala = "outra", Maximo = 8 } };
        List<LinhaOrcamento> o = Ps2Orcamento.Sala(sala, modelos, spawns);
        LinhaOrcamento Item(string nome) => o.Single(l => l.Item.StartsWith(nome, StringComparison.Ordinal));
        // 4 x 3000 + 6 x 600 = 15.600 vértices de 30.000: com folga
        Assert.Equal((15600, 30000, false, ""), (Item("vértices").Usado, Item("vértices").Limite, Item("vértices").Estourou, Item("vértices").Aviso));
        Assert.Equal(10, Item("objetos").Usado);
        Assert.Equal(15600 * 80 / 1024, Item("RAM").Usado);
        Assert.Equal(76, Item("VRAM").Usado); // as texturas são do jogo inteiro: 66 + 10 + 0 KB
        // 3 spawns de 8 nesta sala (o da outra não conta): 24, acima do aviso de custo
        Assert.Equal(24, Item("entidades").Usado);
        Assert.Contains("pesa no EE", Item("entidades").Aviso, StringComparison.Ordinal);
        Assert.Equal((2, 1), (Item("lâmpadas").Usado, Item("portas").Usado));
        // perto do limite (mais de 80%) avisa; passando, estoura
        sala.Objetos = [.. Enumerable.Range(0, 9).Select(_ => new ObjetoCena { Modelo = "parede" })];
        LinhaOrcamento v = Ps2Orcamento.Sala(sala, modelos, spawns).Single(l => l.Item.StartsWith("vértices", StringComparison.Ordinal));
        Assert.Equal(("perto do limite", false), (v.Aviso, v.Estourou));
        sala.Objetos = [.. Enumerable.Range(0, 11).Select(_ => new ObjetoCena { Modelo = "parede" })];
        v = Ps2Orcamento.Sala(sala, modelos, spawns).Single(l => l.Item.StartsWith("vértices", StringComparison.Ordinal));
        Assert.True(v.Estourou);
        Assert.StartsWith("✖", v.ToString(), StringComparison.Ordinal);
        // os limites são os da engine
        Assert.Equal(Ps2Projeto.MaxVertsModelos, Item("vértices").Limite);
        Assert.Equal(Ps2Spawns.EntidadesMax, Item("entidades").Limite);
        // a VRAM que sobra pela tela (DT-113): 4 MB menos as 2 telas e o zbuffer de 640x448
        Assert.Equal(4194304 - 3 * 640 * 448 * 4, Ps2Orcamento.VramLivre("32"));
        Assert.Equal(4194304 - 3 * 640 * 448 * 2, Ps2Orcamento.VramLivre("16"));
        Assert.Equal(736, Item("sobra da VRAM").Limite);
        var grande = new List<GastoModelo> { new("parede", 3000, 900 * 1024) };
        LinhaOrcamento t32 = Ps2Orcamento.Sala(sala, grande, spawns, "32").Single(l => l.Item.StartsWith("sobra da VRAM", StringComparison.Ordinal));
        Assert.Contains("anel", t32.Aviso, StringComparison.Ordinal);
        Assert.Contains("16 bits", t32.Aviso, StringComparison.Ordinal);
        Assert.False(t32.Estourou); // o que passa vai pelo anel, não fica de fora
        LinhaOrcamento t16 = Ps2Orcamento.Sala(sala, grande, spawns, "16").Single(l => l.Item.StartsWith("sobra da VRAM", StringComparison.Ordinal));
        Assert.Equal(("sobra da VRAM na tela de 16 bits", ""), (t16.Item, t16.Aviso));
    }
}
