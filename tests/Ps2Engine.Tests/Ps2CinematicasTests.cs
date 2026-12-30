using System.Diagnostics;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// As cenas cinematográficas do PS2 (item 49h): a aba 🎬 Cinemáticas grava o cinematicas.json, ele vira a tabela
/// CINEMATICAS e a cinematica_tocar no fim do script, e o Lua gerado roda (no Lua do PC, com um ps2.cinematica de mentira
/// que mostra o que a engine receberia).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2CinematicasTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2cine_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2CinematicasTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static Cinematica Abertura() => new()
    {
        Nome = "abertura",
        Marcas =
        [
            new MarcaCinematica { T = 0, Tipo = "camera", Camera = [0, 2, -6, 0, 1, 0] },
            new MarcaCinematica { T = 0, Tipo = "escuro", Alfa = 0, Segundos = 1 },
            new MarcaCinematica { T = 1, Tipo = "fala", Quem = "Velho", Texto = "Não entre \"lá\".", Segundos = 2.5f, Voz = "VOZ/F1.VAG" },
            new MarcaCinematica { T = 1, Tipo = "andar", Entidade = "velho", X = 2, Z = 3, Segundos = 2 },
            new MarcaCinematica { T = 3, Tipo = "estado", Entidade = "2", Estado = "atacar" },
            new MarcaCinematica { T = 3.5f, Tipo = "musica", Volume = 40 },
            new MarcaCinematica { T = 4, Tipo = "camera", Camera = [3, 1.5f, -2, 2, 1, 3] },
            new MarcaCinematica { T = 5, Tipo = "fim" },
        ],
    };

    [Fact]
    public void ValidatorRefusesWhatTheEngineWouldNotPlay()
    {
        Assert.Empty(Ps2Cinematicas.Validar([Abertura()]).Erros);
        Assert.Equal(5f, Ps2Cinematicas.Duracao(Abertura()));
        Assert.Equal(3.5f, Ps2Cinematicas.Duracao(new Cinematica { Marcas = [new() { T = 1, Tipo = "fala", Texto = "a", Segundos = 2.5f }] }));
        Cinematica ruim = Abertura();
        ruim.Marcas.Add(new MarcaCinematica { Tipo = "fala", Quem = "X", Texto = new string('a', 100) });
        ruim.Marcas.Add(new MarcaCinematica { Tipo = "andar", Entidade = "os.exit()", Segundos = 1 });
        ruim.Marcas.Add(new MarcaCinematica { Tipo = "estado", Entidade = "1", Estado = "voar" });
        ruim.Marcas.Add(new MarcaCinematica { Tipo = "camera", Camera = [1, 1, 1, 1, 1, 1] });
        ruim.Marcas.Add(new MarcaCinematica { Tipo = "escuro", Alfa = 200 });
        ruim.Marcas.Add(new MarcaCinematica { Tipo = "girar" });
        ruim.Marcas.Add(new MarcaCinematica { T = 6, Tipo = "musica", Volume = 10 }); // depois do fim (5 s): só vale no pular
        var (erros, avisos) = Ps2Cinematicas.Validar([ruim, new Cinematica { Nome = "abertura", Marcas = [new() { Tipo = "fim" }] }]);
        Assert.Contains(erros, e => e.Contains("95 bytes", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("variável do Lua", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("\"voar\" não existe", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("mesmo ponto do alvo", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("0 (normal) a 128", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("o tipo não existe", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("aparece duas vezes", StringComparison.Ordinal));
        Assert.Contains(avisos, a => a.Contains("depois do fim", StringComparison.Ordinal));
        // com erro, nada entra no script
        var problemas = new List<string>();
        Assert.Equal("", Ps2Cinematicas.Lua([ruim], problemas));
        Assert.NotEmpty(problemas);
    }

    [Fact]
    public void GeneratedLuaRunsAndHandsTheEngineTheMarks()
    {
        string lua = Ps2Cinematicas.Lua([Abertura()]);
        Assert.Contains("function cinematica_tocar(nome)", lua, StringComparison.Ordinal);
        Assert.Contains("{t = 1, fala = {\"Velho\", \"Não entre \\\"lá\\\".\", 2.5, \"VOZ/F1.VAG\"}}", lua, StringComparison.Ordinal);
        Assert.Contains("{t = 1, andar = {velho, 2, 3, 2}}", lua, StringComparison.Ordinal);
        // no Lua do PC: o ps2.cinematica de mentira escreve cada marca; a entidade "velho" é lida na hora de tocar
        string luaPc = Path.Combine(Raiz.Repo(), "tools", "ps2", "lua_pc", OperatingSystem.IsWindows() ? "lua.exe" : "lua");
        Assert.True(File.Exists(luaPc), "falta o Lua do PC (sh tools/ps2_setup/lua_pc.sh)");
        string arq = Path.Combine(_dir, "cine.lua");
        File.WriteAllText(arq,
            "ps2 = { log = function(s) print('LOG ' .. s) end }\n" +
            "function ps2.cinematica(nome, m)\n" +
            "  for i, x in ipairs(m) do\n" +
            "    local k, v = next(x); if k == 't' then k, v = next(x, k) end\n" +
            "    local s = type(v) == 'table' and table.concat((function() local r = {} for _, y in ipairs(v) do r[#r + 1] = tostring(y) end return r end)(), ',') or tostring(v)\n" +
            "    print(string.format('%s %d t=%s %s=%s', nome, i, tostring(x.t), k, s))\n" +
            "  end\n" +
            "  return #m\n" +
            "end\n" + lua +
            "velho = 7\nprint('TOCOU ' .. cinematica_tocar('abertura'))\nprint('NADA ' .. cinematica_tocar('nao_tem'))\n");
        var psi = new ProcessStartInfo(luaPc, [arq]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
                                         StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8 };
        using Process p = Process.Start(psi)!;
        string saida = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit(30000);
        Assert.True(p.ExitCode == 0, saida);
        Assert.Contains("abertura 3 t=1 fala=Velho,Não entre \"lá\".,2.5,VOZ/F1.VAG", saida, StringComparison.Ordinal);
        Assert.Contains("abertura 4 t=1 andar=7,2,3,2", saida, StringComparison.Ordinal);
        Assert.Contains("abertura 5 t=3 estado=2,atacar", saida, StringComparison.Ordinal);
        Assert.Contains("abertura 8 t=5 fim=true", saida, StringComparison.Ordinal);
        Assert.Contains("TOCOU 8", saida, StringComparison.Ordinal);
        Assert.Contains("LOG cinematica: a cena nao_tem nao existe", saida, StringComparison.Ordinal);
        Assert.Contains("NADA 0", saida, StringComparison.Ordinal);
    }

    [Fact]
    public void StudioTabSavesTheJsonAndTheBuildPutsItInTheScript()
    {
        string proj = Ps2Projeto.Criar(_f, _dir, "JogoCine");
        var vm = new Ps2CinematicasViewModel(proj);
        Assert.Empty(vm.Cenas);
        vm.NovaCena();
        CinematicaLinha c = Assert.Single(vm.Cenas);
        Assert.Equal(("abertura", 2), (c.Nome, c.Marcas.Count));
        Assert.StartsWith("✔", vm.Validacao, StringComparison.Ordinal);
        // uma fala depois da câmera; sem texto o validador acusa, com texto passa
        vm.MarcaSelecionada = c.Marcas[0];
        vm.TipoNovo = "fala";
        vm.NovaMarca();
        Assert.Equal("fala", c.Marcas[1].Tipo);
        Assert.Contains("sem texto", vm.Validacao, StringComparison.Ordinal);
        c.Marcas[1].Quem = "Ana";
        c.Marcas[1].Texto = "Ouviu isso?";
        c.Marcas[1].T = 0.5;
        Assert.StartsWith("✔", vm.Validacao, StringComparison.Ordinal);
        // a câmera nova parte de onde a anterior estava
        vm.MarcaSelecionada = c.Marcas[2];
        vm.TipoNovo = "camera";
        vm.NovaMarca();
        MarcaLinha cam2 = c.Marcas[3];
        Assert.Equal((0.0, 2.0, -5.0), (cam2.Cx, cam2.Cy, cam2.Cz));
        cam2.Cx = 4;
        cam2.T = 2;
        vm.Ordenar();
        Assert.Equal(["camera", "fala", "camera", "fim"], c.Marcas.Select(m => m.Tipo));
        Assert.Equal("4 marca(s), 3 s", c.Resumo);
        vm.Salvar();
        Assert.StartsWith("✔", vm.Status, StringComparison.Ordinal);
        // de volta do disco
        var vm2 = new Ps2CinematicasViewModel(proj);
        Assert.Equal(4, Assert.Single(vm2.Cenas).Marcas.Count);
        Assert.Equal("Ouviu isso?", vm2.Cenas[0].Marcas[1].Texto);
        // a compilação põe a cena no fim do script
        var problemas = new List<string>();
        Ps2Projeto.GerarScript(proj, problemas);
        Assert.Empty(problemas);
        string c_ = File.ReadAllText(Path.Combine(proj, "src", "script_jogo.c"));
        int ini = c_.IndexOf('{', StringComparison.Ordinal) + 1;
        byte[] bytes = c_[ini..c_.IndexOf('}', ini)].Split(',').Select(byte.Parse).ToArray();
        string script = System.Text.Encoding.UTF8.GetString(bytes, 0, bytes.Length - 1);
        Assert.Contains("CINEMATICAS[\"abertura\"] = function() return {", script, StringComparison.Ordinal);
        Assert.Contains("{t = 0.5, fala = {\"Ana\", \"Ouviu isso?\", 2}}", script, StringComparison.Ordinal);
        Assert.Contains("{t = 2, camera = {4, 2, -5, 0, 1, 0}}", script, StringComparison.Ordinal);
    }
}
