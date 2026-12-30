using System.Diagnostics;
using System.Text.Json.Nodes;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>MJ11: os modelos de gênero (a fase dos moldes, o jogo.lua com o PERCURSO e o alvo de 30 fps).</summary>
[Collection("Ps2")]
public sealed class Ps2GenerosTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2generos_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2GenerosTests() => Directory.CreateDirectory(_dir);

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

    private string Rodar(string lua)
    {
        string luaPc = Path.Combine(Raiz.Repo(), "tools", "ps2", "lua_pc", OperatingSystem.IsWindows() ? "lua.exe" : "lua");
        Assert.True(File.Exists(luaPc), "falta o Lua do PC (sh tools/ps2_setup/lua_pc.sh)");
        string arq = Path.Combine(_dir, "t.lua");
        File.WriteAllText(arq, lua);
        var psi = new ProcessStartInfo(luaPc, [arq]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using Process pr = Process.Start(psi)!;
        string s = pr.StandardOutput.ReadToEnd() + pr.StandardError.ReadToEnd();
        pr.WaitForExit();
        return s;
    }

    [Theory]
    [InlineData("terceira", "camera_modo")]
    [InlineData("fixa", "camera_fixa")]
    [InlineData("primeira", "camera_modo")]
    [InlineData("plataforma", "degrau")]
    public void CadaGeneroRodaNoLuaComAFaseEOPercurso(string genero, string chamada)
    {
        string p = Ps2Projeto.Criar(_f, _dir, "G_" + genero);
        string arq = Ps2Generos.Aplicar(p, genero);
        // as funções da API anotadas: o script só chama o que a engine tem (o script.c) e põe os objetos da fase
        string api = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "script.c"));
        string saida = Rodar(
            "ps2 = setmetatable({}, { __index = function(_, k) return function(...) print('ps2.' .. k, ...) return false end end })\n" +
            File.ReadAllText(arq) + "\niniciar()\nquadro(1)\nprint('PONTOS', #PERCURSO, PERCURSO[1].sala)\n");
        Assert.True(saida.Contains("PONTOS\t1\t", StringComparison.Ordinal), saida);
        Assert.Contains("ps2." + chamada, saida, StringComparison.Ordinal);
        foreach (string linha in saida.Split('\n').Where(l => l.StartsWith("ps2.", StringComparison.Ordinal)))
        {
            string nome = linha.Split('\t')[0][4..];
            Assert.Contains($"{{ \"{nome}\", L_", api, StringComparison.Ordinal);
        }
        // os objetos da fase existem no projeto com o nome que o script usa
        foreach (string obj in saida.Split('\n').Where(l => l.StartsWith("ps2.objeto\t", StringComparison.Ordinal)).Select(l => l.Split('\t')[1]).Distinct())
            Assert.True(Directory.Exists(Path.Combine(p, "assets", "ia", Ps1Engine.Core.Producao.IaOrquestrador.Slug(obj))), $"falta o objeto {obj}");
        JsonObject o = JsonNode.Parse(File.ReadAllText(Path.Combine(p, Ps2ProjetoInfo.FileName)))!.AsObject();
        Assert.Equal(28, (int)o["fps_alvo"]!["media"]!);
        Assert.True(Ps2Projeto.Info(p)!.Queda30);
    }

    [Fact]
    public void OGeneroQueNaoExisteRecusaSemMexer()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "G_x");
        Assert.Throws<ArgumentException>(() => Ps2Generos.Aplicar(p, "corrida"));
        // o jogo.lua do projeto novo (o PERCURSO de um ponto, E1) fica como nasceu
        Assert.Equal(Ps1Engine.Core.Build.GddInicial.JogoLuaPs2.Replace("\r\n", "\n", StringComparison.Ordinal), File.ReadAllText(Path.Combine(p, "scripts", "jogo.lua")));
    }
}
