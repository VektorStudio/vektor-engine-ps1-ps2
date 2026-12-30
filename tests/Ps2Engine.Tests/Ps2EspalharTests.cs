using System.Numerics;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// Espalhar objetos numa sala do PS2 por regra (GP2, 16/11/2026; <see cref="Ps2Espalhar"/>): a mesma semente dá os mesmos
/// lugares; cada objeto assenta no chão do jogo (a mesma conta dos pés); nenhum fica perto demais de outro, na inclinação
/// acima do limite, fora da faixa de altura, perto da estrada do terreno, num plano do terreno ou na frente de uma porta;
/// as vagas da sala (64 objetos) são respeitadas com o aviso.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2EspalharTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2esp_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2EspalharTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); }
        catch (IOException) { /* pasta temporária */ }
    }

    private (Ps2TerrenoDados D, Ps2TerrenoReceita R) Terreno(Ps2TerrenoReceita r)
    {
        string proj = Path.Combine(_dir, "t" + r.Semente);
        Ps2TerrenoGerador.Gerar(proj, r);
        return (Ps2Terreno.Ler(proj, [])!, r);
    }

    [Fact]
    public void AMesmaSementeDaOsMesmosLugaresEAssentaNoChao()
    {
        var (d, rec) = Terreno(new Ps2TerrenoReceita { Semente = 4, Morros = 0.5f });
        var regras = new Ps2EspalharRegras { Modelos = ["arvore", "pedra"], Quantidade = 30, DistanciaMin = 3, InclinacaoMax = 30, Semente = 9 };
        Ps2Espalhado a = Ps2Espalhar.Espalhar(regras, d, rec, []);
        Ps2Espalhado b = Ps2Espalhar.Espalhar(regras, d, rec, []);
        Assert.Equal(30, a.Objetos.Count);
        Assert.Equal(a.Objetos.Select(o => (o.Modelo, o.X, o.Y, o.Z, o.Giro, o.Escala)), b.Objetos.Select(o => (o.Modelo, o.X, o.Y, o.Z, o.Giro, o.Escala)));
        Ps2Espalhado c = Ps2Espalhar.Espalhar(regras with { Semente = 10 }, d, rec, []);
        Assert.NotEqual(a.Objetos.Select(o => o.X), c.Objetos.Select(o => o.X));
        foreach (ObjetoCena o in a.Objetos)
        {
            // o raio de base padrão (0,5 m) na escala do objeto: o chão mais baixo debaixo dela
            Assert.Equal(Ps2Espalhar.ChaoDaBase(d, new Vector2(o.X, o.Z), 0.5f * o.Escala), o.Y, 4);
            Assert.True(o.Y <= Ps2Terreno.Altura(d, o.X, o.Z) + 1e-4f);
            Assert.InRange(o.Escala, 0.85f, 1.15f);
            Assert.InRange(o.Giro, 0f, MathF.Tau);
        }
        Assert.Contains(a.Objetos, o => o.Modelo == "arvore");
        Assert.Contains(a.Objetos, o => o.Modelo == "pedra");
    }

    [Fact]
    public void RespeitaADistanciaAInclinacaoEAAltura()
    {
        var (d, rec) = Terreno(new Ps2TerrenoReceita { Semente = 6, Morros = 0.8f, EscalaMorros = 12, InclinacaoMax = 35 });
        var regras = new Ps2EspalharRegras { Modelos = ["arbusto"], Quantidade = 40, DistanciaMin = 4, InclinacaoMax = 12, AlturaMin = 1.5f, AlturaMax = 5f, Semente = 2 };
        Ps2Espalhado e = Ps2Espalhar.Espalhar(regras, d, rec, []);
        Assert.NotEmpty(e.Objetos);
        float tan12 = MathF.Tan(12 * MathF.PI / 180);
        for (int i = 0; i < e.Objetos.Count; i++)
        {
            ObjetoCena o = e.Objetos[i];
            Assert.InRange(o.Y, 1.5f, 5f);
            Assert.True(Ps2Espalhar.Inclinacao(d, new Vector2(o.X, o.Z)) <= tan12 + 1e-4f);
            for (int k = i + 1; k < e.Objetos.Count; k++)
                Assert.True(Vector2.Distance(new(o.X, o.Z), new(e.Objetos[k].X, e.Objetos[k].Z)) >= 4f - 1e-4f);
        }
        Assert.True(e.Recusados.Values.Sum() > 0, "num terreno de morros fortes, algum lugar tem de ser recusado");
    }

    [Fact]
    public void FicaLongeDaEstradaDosPlanosDasPortasEDosObjetosDaSala()
    {
        var rec = new Ps2TerrenoReceita
        {
            Semente = 8, Morros = 0.2f, Estrada = [[-30f, 0f], [30f, 0f]], LarguraEstrada = 4, LarguraValeta = 0.8f,
            Planos = [new Ps2TerrenoPlano(10, 10, 3, 1.6f)],
        };
        var (d, _) = Terreno(rec);
        var naSala = new List<ObjetoCena> { new() { Modelo = "casa", X = -10, Y = 0, Z = 10 } };
        var portas = new[] { new Ps2Evitar(-15, -10, 3) };
        var regras = new Ps2EspalharRegras { Modelos = ["pedra"], Quantidade = 60, DistanciaMin = 2.5f, InclinacaoMax = 40, LongeDaEstrada = 2, Semente = 3 };
        Ps2Espalhado e = Ps2Espalhar.Espalhar(regras, d, rec, naSala, portas);
        Assert.Equal(60, e.Pedidos); // os 60 pedidos cabem nas 63 vagas (64 menos a casa)
        foreach (ObjetoCena o in e.Objetos)
        {
            Assert.True(Math.Abs(o.Z) >= 2 + 0.8f + 2 - 1e-3f, $"pedra em z={o.Z:0.00}, em cima da estrada");
            Assert.True(Vector2.Distance(new(o.X, o.Z), new(10, 10)) >= 4f - 1e-3f, "pedra no plano do terreno");
            Assert.True(Vector2.Distance(new(o.X, o.Z), new(-15, -10)) >= 3f - 1e-3f, "pedra na frente da porta");
            Assert.True(Vector2.Distance(new(o.X, o.Z), new(-10, 10)) >= 2.5f - 1e-3f, "pedra encostada na casa");
        }
    }

    [Fact]
    public void NoMorroAssentaPeloChaoMaisBaixoESemFlutuar()
    {
        // uma rampa só (o barranco de um lado): o objeto de base larga não fica com a borda de baixo no ar
        var (d, rec) = Terreno(new Ps2TerrenoReceita { Semente = 12, Morros = 0, Base = 0.3f, Barranco = 0.6f, LarguraBarranco = 30, InclinacaoMax = 25 });
        var regras = new Ps2EspalharRegras
        {
            Modelos = ["carro"], Quantidade = 10, DistanciaMin = 4, InclinacaoMax = 25, EscalaMin = 1, EscalaMax = 1, Semente = 5,
            RaiosBase = new Dictionary<string, float> { ["carro"] = 1.5f },
        };
        Ps2Espalhado e = Ps2Espalhar.Espalhar(regras, d, rec, []);
        Assert.NotEmpty(e.Objetos);
        bool algumEmRampa = false;
        foreach (ObjetoCena o in e.Objetos)
        {
            float centro = Ps2Terreno.Altura(d, o.X, o.Z);
            for (int k = 0; k < 8; k++)
            {
                float a = k * MathF.PI / 4;
                float borda = Ps2Terreno.Altura(d, o.X + 1.5f * MathF.Cos(a), o.Z + 1.5f * MathF.Sin(a));
                Assert.True(o.Y <= borda + 1e-4f, $"a base flutua {o.Y - borda:0.000} m na borda {k}");
            }
            algumEmRampa |= centro - o.Y > 0.05f;
        }
        Assert.True(algumEmRampa, "na rampa, algum objeto tinha de descer abaixo do chão do centro");
    }

    [Fact]
    public void NaoCobreItensGatilhosNemSpawns()
    {
        var sala = new SalaCena
        {
            Nome = "patio",
            Portas = [new PortaCena { X = -15, Z = -10 }],
            Itens = [new ItemCena { X = 5, Z = 5, Raio = 1.2f }, new ItemCena { X = -5, Z = 5, Raio = 0.3f }],
            Gatilhos = [new GatilhoCena { X = 0, Z = -12, L = 6, P = 2 }],
        };
        var spawns = new List<PontoSpawn> { new() { Sala = "patio", X = 12, Z = -4 }, new() { Sala = "outra", X = 0, Z = 0 } };
        List<Ps2Evitar> ev = Ps2Espalhar.EvitarDaSala(sala, spawns);
        Assert.Contains(new Ps2Evitar(-15, -10, 2.5f), ev);
        Assert.Contains(new Ps2Evitar(5, 5, 1.2f), ev);
        Assert.Contains(new Ps2Evitar(-5, 5, 1f), ev);               // o raio de pegar pequeno vira 1 m
        Assert.Contains(ev, x => x.X == 0 && x.Z == -12 && Math.Abs(x.Raio - MathF.Sqrt(40) / 2) < 1e-4f);
        Assert.Contains(new Ps2Evitar(12, -4, 1.5f), ev);
        Assert.DoesNotContain(ev, x => x.X == 0 && x.Z == 0);         // o spawn de outra sala não conta
        Ps2Espalhado e = Ps2Espalhar.Espalhar(new Ps2EspalharRegras { Modelos = ["pedra"], Quantidade = 60, DistanciaMin = 1.5f, Semente = 2 },
            null, null, [], ev);
        Assert.NotEmpty(e.Objetos);
        foreach (ObjetoCena o in e.Objetos)
            foreach (Ps2Evitar x in ev)
                Assert.True(Vector2.Distance(new(o.X, o.Z), new(x.X, x.Z)) >= x.Raio + 0.5f * o.Escala - 1e-3f,
                    $"pedra em ({o.X:0.0}, {o.Z:0.0}) cobre o ponto ({x.X}, {x.Z})");
    }

    [Fact]
    public void AsVagasDaSalaSaoRespeitadasComOAviso()
    {
        var cheia = Enumerable.Range(0, 60).Select(i => new ObjetoCena { Modelo = "x", X = i, Z = 50 }).ToList();
        Ps2Espalhado e = Ps2Espalhar.Espalhar(new Ps2EspalharRegras { Modelos = ["m"], Quantidade = 20, DistanciaMin = 1, Semente = 1 }, null, null, cheia);
        Assert.Equal(4, e.Pedidos);
        Assert.Equal(4, e.Objetos.Count);
        Assert.Contains(e.Avisos, a => a.Contains("cabem só mais 4"));
        Assert.All(e.Objetos, o => Assert.Equal(0f, o.Y)); // sem terreno: o chão plano
        Assert.Contains("Escolha pelo menos um objeto", Assert.Single(Ps2Espalhar.Espalhar(new Ps2EspalharRegras(), null, null, []).Avisos));
    }

    /// <summary>GP7 (20/11/2026): o objeto assentado não dá aviso; o que flutua, o que enterra e o que cobre um item, um
    /// gatilho, a frente de uma porta ou um spawn dão; o que não colide (o tapete) não é conferido; os espalhados passam.</summary>
    [Fact]
    public void OAssentamentoAvisaOQueFlutuaEnterraOuCobre()
    {
        var (d, rec) = Terreno(new Ps2TerrenoReceita { Semente = 12, Morros = 0.4f });
        var raios = new Dictionary<string, float> { ["pedra"] = 0.4f };
        float Chao(float x, float z) => Ps2Espalhar.ChaoDaBase(d, new Vector2(x, z), 0.4f);
        var sala = new SalaCena
        {
            Nome = "campo",
            Objetos =
            [
                new ObjetoCena { Modelo = "pedra", X = -10, Z = -10, Y = Chao(-10, -10) },               // assentada
                new ObjetoCena { Modelo = "pedra", X = 10, Z = -10, Y = Chao(10, -10) + 0.5f },          // flutua 50 cm
                new ObjetoCena { Modelo = "pedra", X = -10, Z = 10, Y = Ps2Terreno.Altura(d, -10, 10) - 0.6f }, // enterra
                new ObjetoCena { Modelo = "pedra", X = 3, Z = 3, Y = Chao(3, 3) },                       // em cima do item
                new ObjetoCena { Modelo = "tapete", X = 10, Z = 10, Y = 5f, Colide = false },            // não conferido
            ],
            Itens = [new ItemCena { Item = 7, Marca = 1, X = 3.2f, Z = 3 }],
            Gatilhos = [new GatilhoCena { X = -3, Z = 8, L = 2, P = 2, Valor = "oi" }],
            Portas = [new PortaCena { Destino = "casa", X = 0, Z = -20 }],
        };
        sala.Objetos.Add(new ObjetoCena { Modelo = "pedra", X = -3, Z = 8.5f, Y = Chao(-3, 8.5f) });   // no gatilho
        sala.Objetos.Add(new ObjetoCena { Modelo = "pedra", X = 0.5f, Z = -20, Y = Chao(0.5f, -20) }); // na porta
        sala.Objetos.Add(new ObjetoCena { Modelo = "pedra", X = 15, Z = 15, Y = Chao(15, 15) });       // no spawn
        var spawns = new List<PontoSpawn> { new() { Sala = "campo", X = 15.3f, Z = 15 }, new() { Sala = "outra", X = -10, Z = -10 } };
        List<string> a = Ps2Espalhar.ConferirAssentamento([sala], d, raios, spawns);
        Assert.Contains(a, x => x.Contains("(10, -10) flutua 50 cm", StringComparison.Ordinal));
        Assert.Contains(a, x => x.Contains("(-10, 10) está 60 cm enterrado", StringComparison.Ordinal));
        Assert.Contains(a, x => x.Contains("(3, 3) cobre o item 7", StringComparison.Ordinal));
        Assert.Contains(a, x => x.Contains("cobre o gatilho \"mensagem\"", StringComparison.Ordinal));
        Assert.Contains(a, x => x.Contains("cobre a frente da porta para \"casa\"", StringComparison.Ordinal));
        Assert.Contains(a, x => x.Contains("(15, 15) cobre um spawn", StringComparison.Ordinal));
        Assert.DoesNotContain(a, x => x.Contains("(-10, -10)", StringComparison.Ordinal)); // o spawn é de outra sala
        Assert.DoesNotContain(a, x => x.Contains("tapete", StringComparison.Ordinal));
        Assert.Equal(6, a.Count);
        // os objetos que o 🌱 Espalhar põe passam na conferência (assentados e longe do que evitar)
        var regras = new Ps2EspalharRegras { Modelos = ["pedra"], Quantidade = 20, DistanciaMin = 3, InclinacaoMax = 40, Semente = 3, RaiosBase = raios };
        var limpa = new SalaCena { Nome = "campo", Itens = sala.Itens, Gatilhos = sala.Gatilhos, Portas = sala.Portas };
        limpa.Objetos.AddRange(Ps2Espalhar.Espalhar(regras, d, rec, [], Ps2Espalhar.EvitarDaSala(limpa, spawns)).Objetos);
        Assert.Empty(Ps2Espalhar.ConferirAssentamento([limpa], d, raios, spawns));
    }

    /// <summary>GP9 (20/11/2026): o objeto espalhado vai marcado no cena.json e volta marcado; o posto à mão não grava o
    /// campo; o cena.json antigo (sem o campo) continua abrindo, com tudo como posto à mão.</summary>
    [Fact]
    public void OEspalhadoVaiEVoltaMarcadoNoCenaJson()
    {
        string proj = Path.Combine(_dir, "gp9");
        Directory.CreateDirectory(proj);
        Ps2Cena.Salvar(proj, [new SalaCena { Nome = "campo", Objetos = [new ObjetoCena { Modelo = "pedra", X = 1, Espalhado = true }, new ObjetoCena { Modelo = "casa" }] }]);
        string json = File.ReadAllText(Path.Combine(proj, Ps2Cena.Arquivo));
        Assert.Equal(1, json.Split("\"espalhado\"").Length - 1); // só o espalhado grava o campo
        SalaCena s = Assert.Single(Ps2Cena.Ler(proj));
        Assert.True(s.Objetos[0].Espalhado);
        Assert.False(s.Objetos[1].Espalhado);
        File.WriteAllText(Path.Combine(proj, Ps2Cena.Arquivo), "[{\"nome\":\"velha\",\"objetos\":[{\"modelo\":\"pedra\",\"x\":2,\"y\":0,\"z\":3}]}]");
        ObjetoCena velho = Assert.Single(Assert.Single(Ps2Cena.Ler(proj)).Objetos);
        Assert.False(velho.Espalhado);
        Assert.Equal(3f, velho.Z);
    }
}
