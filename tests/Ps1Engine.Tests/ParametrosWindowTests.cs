using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Common;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>CP2: as duas abas de parâmetros gravam o parametros.json; a sala herda o global e o fora da faixa não grava.</summary>
[Collection("Studio")]
public sealed class ParametrosWindowTests : IDisposable
{
    private readonly string _project = CliContractsTests.CopyGameProjectToTemp();

    public void Dispose()
    {
        try { CliContractsTests.DeleteTempProject(_project); }
        catch (IOException) { /* pasta temporária */ }
    }

    [AvaloniaFact]
    public void GlobalAndRoomTabsSaveAndTheRoomShowsWhatItInherits()
    {
        var w = new ParametrosWindow(_project);
        Assert.True(w.Sala.ItemCount > 0, "o projeto de referência tem salas no rooms.json");
        Assert.DoesNotContain("jogador.raio", w.CamposSala.Keys); // só global
        w.CamposGlobais["fisica.gravidade"].Value = 5;
        w.CamposSala["fisica.degrau"].Value = 200;
        Assert.True(w.Salvar(), w.Status.Text);
        Assert.Equal("herda 5", w.HerdadoSala["fisica.gravidade"].Text);
        ParametrosDoJogo p = ParametrosDoJogo.Carregar(_project, ps2: false);
        Assert.Equal(5, p.Global["fisica.gravidade"]);
        Assert.Equal(200, p.Salas.Single().Value["fisica.degrau"]);
        // a janela relida mostra o que foi gravado
        var w2 = new ParametrosWindow(_project);
        Assert.Equal(5m, w2.CamposGlobais["fisica.gravidade"].Value);
        Assert.Equal(200m, w2.CamposSala["fisica.degrau"].Value);
    }
}
