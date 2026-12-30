using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// H3 (11/11/2026): o índice de tensão no game_flow.json. Desligado por padrão (nenhum jogo muda sem pedir); os pesos e
/// o tempo longe da sala segura vão para o g_GameFlow do C, presos no que o C aceita; peso fora de 0..100, tempo fora de
/// 10..3600 s ou ligado com todos os pesos em 0 é recusado.
/// </summary>
public class TensaoTests
{
    [Fact]
    public void DesligadoPorPadraoEOsNumerosVaoParaOC()
    {
        var f = new GameFlowDef();
        Assert.False(f.Tensao.Ligado);
        Assert.Contains("    0, 25, 30, 30, 15, 0, 0, 0,\n    300, 0,\n};", GameFlowCodegen.Source(f), StringComparison.Ordinal);
        f.Tensao = new TensaoDef { Ligado = true, PesoEscuro = 10, PesoVida = 20, PesoInimigos = 30, PesoLonge = 40, LongeSegundos = 120, InclinarCamera = true };
        Assert.Contains("    1, 10, 20, 30, 40, 1, 0, 0,\n    120, 0,\n};", GameFlowCodegen.Source(f), StringComparison.Ordinal);
        Assert.Contains("pti_on, pti_escuro, pti_vida, pti_inimigos, pti_longe, pti_inclinar, pti_tremer", GameFlowCodegen.Header, StringComparison.Ordinal);
        GameFlowDef copia = f.Clone();
        copia.Tensao.PesoVida = 99;
        Assert.Equal(20, f.Tensao.PesoVida); // a cópia não divide o objeto
    }

    [Fact]
    public void ValoresForaSaoRecusados()
    {
        Assert.Empty(new TensaoDef().Validate());
        Assert.NotEmpty(new TensaoDef { PesoVida = 101 }.Validate());
        Assert.NotEmpty(new TensaoDef { LongeSegundos = 5 }.Validate());
        Assert.NotEmpty(new TensaoDef { Ligado = true, PesoEscuro = 0, PesoVida = 0, PesoInimigos = 0, PesoLonge = 0 }.Validate());
    }
}
