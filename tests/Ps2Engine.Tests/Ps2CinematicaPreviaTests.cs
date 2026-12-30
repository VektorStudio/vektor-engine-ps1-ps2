using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A frente de usabilidade de 21/10, item C: a linha do tempo e a prévia das cinemáticas. A conta da prévia
/// (<see cref="Ps2CinematicaPrevia"/>) é a do cinematica.c: a mesma cena do autoteste CINEMATEST dá os mesmos números.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2CinematicaPreviaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2cinprev_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2CinematicaPreviaTests() => Directory.CreateDirectory(_dir);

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

    /// <summary>A cena do CenaTeste do cinematica.c, com as marcas fora de ordem como lá.</summary>
    private static Cinematica CenaDoAutoteste() => new()
    {
        Nome = "teste",
        Marcas =
        [
            new() { T = 3, Tipo = "fim" },
            new() { T = 2, Tipo = "camera", Camera = [4, 2, -5, 0, 1, 0] },
            new() { T = 0, Tipo = "camera", Camera = [0, 2, -5, 0, 1, 0] },
            new() { T = 0.5f, Tipo = "fala", Quem = "Velho", Texto = "Cuidado.", Segundos = 1 },
            new() { T = 2, Tipo = "escuro", Alfa = 128, Segundos = 0.5f },
        ],
    };

    [Fact]
    public void PreviewMatchesTheEngineMath()
    {
        Cinematica c = CenaDoAutoteste();
        Assert.Equal(3f, Ps2Cinematicas.Duracao(c));
        // t = 1 s: o meio do caminho das duas câmeras (o smoothstep de 0,5 é 0,5), como o CINEMATEST confere no jogo
        Ps2CinematicaQuadro q = Ps2CinematicaPrevia.Em(c, 1f);
        Assert.Equal(2f, q.Camera![0], 2);
        Assert.Equal(-5f, q.Camera[2], 2);
        Assert.Equal("Velho: Cuidado.", q.Legenda); // a fala de 0,5 s a 1,5 s
        Assert.Equal(0f, q.Escuro);
        // a 1/4 do caminho o suave anda menos que a reta (0,15625 e não 0,25)
        Assert.Equal(4f * 0.15625f, Ps2CinematicaPrevia.Em(c, 0.5f).Camera![0], 3);
        Assert.Null(Ps2CinematicaPrevia.Em(c, 1.6f).Legenda);
        // o escuro: a reta de 0 a 128 em 0,5 s a partir de 2 s
        Assert.Equal(64f, Ps2CinematicaPrevia.Em(c, 2.25f).Escuro, 0);
        Assert.Equal(128f, Ps2CinematicaPrevia.Em(c, 2.9f).Escuro, 0);
        // antes da 1ª marca de câmera não há câmera (no jogo, a câmera de seguir continua)
        Assert.Null(Ps2CinematicaPrevia.Em(new Cinematica { Marcas = [new() { T = 1, Tipo = "camera" }] }, 0.5f).Camera);
    }

    // (27/11) o teste de tela que copiava o projeto do Farol saiu: o Farol fora dos testes
}
