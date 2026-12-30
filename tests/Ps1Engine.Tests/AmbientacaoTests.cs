using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>O módulo de ambientação (<see cref="Ambientacao"/>): os limites são os da engine e pôr e tirar não mexe no resto.</summary>
public sealed class AmbientacaoTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ambi_" + Guid.NewGuid().ToString("N"));

    public AmbientacaoTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária: o antivírus pode estar lendo um arquivo
        }
    }

    private static AmbienteSala Cheia() => new()
    {
        Atmosfera = 1, NeblinaPerto = 2, NeblinaLonge = 9, NeblinaCor = [10, 20, 30],
        Clima = new WorldWeatherDef { Tipo = WeatherKind.Neve, Intensidade = 30, VentoX = 1, VentoZ = -1 },
        NeblinaImagem = true, Pocas = [[0, 0, 1, 1]],
        Luz = new WorldLightDef { Color = [80, 80, 80], Ambient = [20, 20, 20], Points = [new PointLightDef()] },
        Eco = 5, EcoManual = true, SomAmbiente = 7, FaixaCd = 3,
    };

    [Fact]
    public void ACopiaNaoDivideNadaComAOriginal()
    {
        AmbienteSala a = Cheia(), c = a.Clone();
        c.NeblinaCor![0] = 99;
        c.Clima!.Intensidade = 99;
        c.Pocas![0][0] = 99;
        c.Luz.Color[0] = 99;
        Assert.Equal((10, 30, 0f, 80), (a.NeblinaCor![0], a.Clima!.Intensidade, a.Pocas![0][0], a.Luz.Color[0]));
    }

    [Fact]
    public void AAmbientacaoCertaPassa()
    {
        Assert.Empty(Cheia().Validar());
        Assert.Empty(new AmbienteSala().Validar());
    }

    public static TheoryData<Action<AmbienteSala>, string> Ruins => new()
    {
        { a => a.NeblinaLonge = 64, "neblina" },
        { a => (a.NeblinaPerto, a.NeblinaLonge) = (5, 5.05f), "neblina" },
        { a => a.NeblinaCor = [256, 0, 0], "cor da neblina" },
        { a => a.Clima!.Intensidade = 101, "clima" },
        { a => a.Clima!.VentoX = 21, "clima" },
        { a => a.Atmosfera = 4, "atmosfera" },
        { a => a.Eco = 10, "eco" },
        { a => a.Luz.Ambient = [201, 0, 0], "luz ambiente" },
        { a => a.Pocas = [[0, 0, 1, 1], [0, 0, 1, 1], [0, 0, 1, 1], [0, 0, 1, 1], [0, 0, 1, 1]], "poças" },
    };

    [Theory]
    [MemberData(nameof(Ruins))]
    public void ForaDoLimiteDaEngineERecusado(Action<AmbienteSala> estragar, string palavra)
    {
        AmbienteSala a = Cheia();
        estragar(a);
        Assert.Contains(a.Validar(), p => p.Contains(palavra, StringComparison.Ordinal));
    }

    [Fact]
    public void TodaReceitaPassaNasRegrasDaEngine()
    {
        Assert.NotEmpty(Ambientacao.Receitas);
        foreach (ReceitaAmbiente r in Ambientacao.Receitas)
        {
            AmbienteSala a = Cheia();
            r.Aplicar(a);
            Assert.Empty(a.Validar());
        }
    }

    [Fact]
    public void AReceitaSoMudaOQueDiz()
    {
        AmbienteSala a = Cheia();
        Ambientacao.Receita("chuva")!.Aplicar(a);
        Assert.Equal(WeatherKind.Chuva, a.Clima!.Tipo);
        Assert.Equal((1, 9f, true, 7u, 1), (a.Atmosfera, a.NeblinaLonge, a.NeblinaImagem, a.SomAmbiente, a.Pocas!.Count));

        AmbienteSala b = Cheia();
        Ambientacao.Receita("Limpo")!.Aplicar(b);
        Assert.Equal((0, 0f, (int[]?)null, (WorldWeatherDef?)null, false), (b.Atmosfera, b.NeblinaLonge, b.NeblinaCor, b.Clima, b.NeblinaImagem));
        Assert.Equal(7u, b.SomAmbiente);
        Assert.Null(Ambientacao.Receita("não existe"));
    }

    [Fact]
    public void CopiarDeOutraSalaMantemOsLugaresDestaSala()
    {
        AmbienteSala origem = Cheia(), destino = new() { Pocas = [[5, 5, 6, 6], [7, 7, 8, 8]], Luz = new WorldLightDef { Points = [new PointLightDef(), new PointLightDef()] } };
        AmbienteSala c = Ambientacao.CopiarDe(origem, destino);
        Assert.Equal(2, c.Pocas!.Count);
        Assert.Equal(5f, c.Pocas[0][0]);
        Assert.Equal(2, c.Luz.Points.Count);
        Assert.Equal(WeatherKind.Neve, c.Clima!.Tipo);
        Assert.Equal(80, c.Luz.Color[0]);
    }

    [Fact]
    public void AReceitaDoProjetoVaiEVoltaSemOsLugares()
    {
        Assert.Empty(Ambientacao.ReceitasDoProjeto(_dir));
        Ambientacao.GravarReceita(_dir, "Noite 1", Cheia());
        Assert.Equal(["Noite 1"], Ambientacao.ReceitasDoProjeto(_dir));
        AmbienteSala r = Ambientacao.LerReceita(_dir, "Noite 1");
        Assert.Equal((1, 9f, 7u), (r.Atmosfera, r.NeblinaLonge, r.SomAmbiente));
        Assert.Null(r.Pocas);
        Assert.Empty(r.Luz.Points);
    }

    [Theory]
    [InlineData("")]
    [InlineData("../fora")]
    [InlineData(" espaco")]
    [InlineData("a\\b")]
    public void ONomeDaReceitaNaoSaiDaPasta(string nome) =>
        Assert.Throws<ArgumentException>(() => Ambientacao.GravarReceita(_dir, nome, Cheia()));

    [Fact]
    public void AReceitaErradaNoDiscoEAvisada()
    {
        Ambientacao.GravarReceita(_dir, "ruim", Cheia());
        File.WriteAllText(Path.Combine(_dir, "assets", "ambientacao", "ruim.json"), """{ "Atmosfera": 200 }""");
        Assert.Throws<InvalidDataException>(() => Ambientacao.LerReceita(_dir, "ruim"));
        File.WriteAllText(Path.Combine(_dir, "assets", "ambientacao", "ruim.json"), "{ quebrado");
        Assert.Throws<InvalidDataException>(() => Ambientacao.LerReceita(_dir, "ruim"));
    }
}
