using System.Text.RegularExpressions;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>Os spawns de entidades (item 41): os limites iguais aos da engine, o validador e o Lua da spawns_sala.</summary>
public sealed class Ps2SpawnsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2spawns_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static int Define(string arquivo, string nome)
    {
        string c = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", arquivo));
        Match m = Regex.Match(c, @"#define " + nome + @" (\d+)");
        Assert.True(m.Success, nome);
        return int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public void LimitsMatchTheEngine()
    {
        Assert.Equal(Ps2Spawns.SpawnsPorSala, Define("spawn.h", "SPAWN_MAX"));
        Assert.Equal(Ps2Spawns.MaximoPorSpawn, Define("spawn.h", "SPAWN_ENT"));
        Assert.Equal(Ps2Spawns.AvisoCusto, Define("spawn.h", "SPAWN_AVISO"));
        Assert.Equal(Ps2Spawns.EntidadesMax, Define("entidade.h", "ENT_MAX"));
        string script = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "script.c"));
        Assert.Contains("{ \"spawn\", L_spawn }", script, StringComparison.Ordinal);
        Assert.Contains("\"spawns_sala\"", script, StringComparison.Ordinal);
        // a cópia do projeto de exemplo é a mesma
        foreach (string a in new[] { "spawn.c", "spawn.h" })
            Assert.Equal(File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", a)),
                File.ReadAllText(Path.Combine(Raiz.Repo(), "projects_ps2", "MeuJogoPS2", "src", a)));
    }

    [Fact]
    public void ValidatorRefusesWhatTheEngineWouldRefuse()
    {
        var pontos = new List<PontoSpawn>
        {
            new() { Sala = "a", Tipo = "dragao" },
            new() { Sala = "a", Maximo = 9 },
            new() { Sala = "a", Renascer = "uma_vez", Total = 0 },
            new() { Sala = "a", Gatilho = "perto", Distancia = 0 },
            new() { Sala = "a", Gatilho = "onda", Depois = "nao_existe" },
            new() { Sala = "" },
            new() { Sala = "b", Renascer = "uma_vez", Marca = 5 },
            new() { Sala = "b", Renascer = "uma_vez", Marca = 5 },
        };
        var (erros, _) = Ps2Spawns.Validar(pontos);
        Assert.Contains(erros, e => e.Contains("dragao", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("de 1 a 8", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("precisa de um total", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("distância", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("nao_existe", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("não tem sala", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("a marca 5 já é", StringComparison.Ordinal));
        // o custo: 3 x 8 = 24 ao mesmo tempo é aviso; 9 x 8 = 72 não cabe nas 64 entidades
        var custo = Enumerable.Range(0, 3).Select(_ => new PontoSpawn { Sala = "c", Maximo = 8 }).ToList();
        var (e1, a1) = Ps2Spawns.Validar(custo);
        Assert.Empty(e1);
        Assert.Contains(a1, a => a.Contains("24 entidades", StringComparison.Ordinal));
        var demais = Enumerable.Range(0, 9).Select(_ => new PontoSpawn { Sala = "c", Maximo = 8 }).ToList();
        Assert.Contains(Ps2Spawns.Validar(demais).Erros, e => e.Contains("72 entidades", StringComparison.Ordinal));
    }

    [Fact]
    public void LuaCreatesEachRoomsSpawnsWithTheWaveAndTheMarks()
    {
        var pontos = new List<PontoSpawn>
        {
            new() { Nome = "guardas", Sala = "patio", Tipo = "mob", X = 1.5f, Z = -2, Maximo = 2, Total = 4, Recarga = 60 },
            new() { Sala = "patio", Tipo = "chefe", Gatilho = "onda", Depois = "guardas", Renascer = "uma_vez", Total = 1 },
            new() { Sala = "corredor", Tipo = "npc", Gatilho = "perto", Distancia = 3, Yaw = 1.25f },
        };
        Assert.Empty(Ps2Spawns.Validar(pontos).Erros);
        string lua = Ps2Spawns.Lua(pontos);
        Assert.Contains("function spawns_sala(sala)", lua, StringComparison.Ordinal);
        Assert.Contains("if sala == \"patio\" then", lua, StringComparison.Ordinal);
        Assert.Contains("elseif sala == \"corredor\" then", lua, StringComparison.Ordinal);
        Assert.Contains("s[\"guardas\"] = ps2.spawn(\"mob\", 1.5, 0, -2, { maximo = 2, total = 4, gatilho = \"entrar\", renascer = \"sempre\", recarga = 60 })", lua, StringComparison.Ordinal);
        Assert.Contains("depois = s[\"guardas\"]", lua, StringComparison.Ordinal);
        Assert.Contains($"marca = {Ps2Spawns.MarcaAuto}", lua, StringComparison.Ordinal);
        Assert.Contains("distancia = 3", lua, StringComparison.Ordinal);
        Assert.Contains("yaw = 1.25", lua, StringComparison.Ordinal);
        // com erro, nada entra e o problema é dito
        var problemas = new List<string>();
        Assert.Equal("", Ps2Spawns.Lua([new PontoSpawn { Sala = "x", Maximo = 0 }], problemas));
        Assert.Single(problemas);
    }

    [Fact]
    public void GeneratedScriptCarriesTheSpawnsAfterTheGameScript()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "scripts"));
        File.WriteAllText(Path.Combine(_dir, Ps2Projeto.ArquivoScript), "function entrar_sala(n) end\n");
        Ps2Spawns.Salvar(_dir, [new PontoSpawn { Sala = "sala1", Tipo = "mob" }]);
        Assert.Single(Ps2Spawns.Ler(_dir));
        var problemas = new List<string>();
        int n = Ps2Projeto.GerarScript(_dir, problemas);
        Assert.Empty(problemas);
        string c = File.ReadAllText(Path.Combine(_dir, "src", "script_jogo.c"));
        byte[] bytes = [.. Regex.Match(c, @"\{(?<b>[0-9,]+)\}").Groups["b"].Value.Split(',').Select(byte.Parse)];
        string lua = System.Text.Encoding.UTF8.GetString(bytes, 0, bytes.Length - 1);
        Assert.Equal(n, bytes.Length - 1);
        Assert.StartsWith("function entrar_sala(n) end\n", lua, StringComparison.Ordinal);
        Assert.Contains("function spawns_sala(sala)", lua, StringComparison.Ordinal);
    }
}
