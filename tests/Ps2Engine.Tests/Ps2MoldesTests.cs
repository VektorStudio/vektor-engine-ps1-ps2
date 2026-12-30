using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>MJ8b: os moldes por parâmetro do kit de fase (a casa, a rua, o poste e a cerca), no tamanho pedido e com a colisão no build.</summary>
[Collection("Ps2")]
public sealed class Ps2MoldesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2moldes_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2MoldesTests() => Directory.CreateDirectory(_dir);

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

    private static (float L, float A, float P) Tamanho(SceneMesh m)
    {
        var (mn, mx) = m.Bounds();
        return (mx.X - mn.X, mx.Y - mn.Y, mx.Z - mn.Z);
    }

    [Fact]
    public void OsMoldesSaemNoTamanhoPedido()
    {
        var (l, a, p) = Tamanho(Moldes.Casa(8, 6, 2, duasAguas: false));
        Assert.Equal(8.2f, l, 3); // o telhado plano passa 10 cm de cada lado
        Assert.Equal(2 * 2.8f + 0.2f, a, 3);
        Assert.Equal(6.2f, p, 3);
        Assert.Equal(5.6f + 2f, Tamanho(Moldes.Casa(8, 6, 2)).A, 3); // a cumeeira a 1/3 do fundo
        var rua = Tamanho(Moldes.Rua(12, 6, 1.5f));
        Assert.Equal(6 + 2 * (0.15f + 1.5f), rua.L, 3);
        Assert.Equal(12, rua.P, 3);
        Assert.Equal(0.15f, rua.A, 3);
        Assert.Equal(5, Tamanho(Moldes.Poste(5)).A, 3);
        Assert.Equal(1.2f, Tamanho(Moldes.Cerca(6, 1.2f)).A, 3);
        Assert.Throws<ArgumentOutOfRangeException>(() => Moldes.Casa(1, 6));
        Assert.Throws<ArgumentOutOfRangeException>(() => Moldes.Poste(20));
    }

    [Fact]
    public void ACasaOcaGanhaAsCaixasDaMalhaNoBuild()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "Moldes");
        var (pasta, nome) = Moldes.Criar(p, "casa", Moldes.Casa(), "6 x 5 m");
        Assert.Equal("Casa", nome);
        Assert.Equal("Casa 2", Moldes.Criar(p, "casa", Moldes.Casa(), "6 x 5 m").Nome); // o nome não repete
        var problemas = new List<string>();
        var casa = Ps2Projeto.ColetarModelos(p, problemas).First(c => c.Nome == "Casa");
        Assert.NotNull(casa.Colisao);
        Assert.InRange(casa.Colisao!.Count, 2, Ps2Colisao.MaxCaixasDaMalha); // as paredes, não a caixa inteira: dá para entrar pela porta
        Assert.True(Directory.Exists(pasta));
    }

    [Fact]
    public void OBotaoDoStudioCriaOMolde()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "MoldesStudio");
        var vm = new Ps2ModelagemViewModel(p) { MoldeIndex = 1, MoldeLargura = 10, MoldeMedida = 6 };
        vm.CriarMolde();
        Assert.StartsWith("✔ Rua", vm.Status, StringComparison.Ordinal);
        Assert.Contains("rua", vm.Assets);
        vm.MoldeIndex = 2;
        vm.MoldeMedida = 50;
        vm.CriarMolde();
        Assert.StartsWith("✖", vm.Status, StringComparison.Ordinal);
    }
}
