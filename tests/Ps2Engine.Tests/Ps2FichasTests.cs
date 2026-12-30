using System.Diagnostics;
using System.Text;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>MJ9: os componentes por dado (o fichas.json): o inimigo novo só pela ficha, as armas e os itens no FICHAS e o controlador do jogador.</summary>
[Collection("Ps2")]
public sealed class Ps2FichasTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2fichas_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2FichasTests() => Directory.CreateDirectory(_dir);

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

    private const string Json = """
        {
          "inimigos": { "zumbi": { "tipo": "mob", "hp": 5, "visao": 9, "alcance": 1.2, "velocidade": 0.03, "ataque": 50, "ator": "" } },
          "armas": { "pistola": { "dano": 2, "alcance": 15.5, "pente": 12, "municao": "balas", "automatica": false }, "faca de caça": { "dano": 1 } },
          "itens": { "balas": { "nome": "Balas 9 mm", "max": 60 } },
          "jogador": { "velocidade": 4, "folego": 5, "degrau": 0.3 }
        }
        """;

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

    [Fact]
    public void AsFichasViramOFichasEOControladorNoLua()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "Fichas");
        File.WriteAllText(Path.Combine(p, Ps2Fichas.Arquivo), Json);
        var problemas = new List<string>();
        Fichas f = Ps2Fichas.Ler(p, problemas);
        Assert.Empty(problemas);
        string lua = Ps2Fichas.Lua(f);
        string saida = Rodar(
            "ps2 = {}\nfor _, n in ipairs({'velocidade', 'folego', 'degrau'}) do ps2[n] = function(v) print(n .. ' ' .. v) end end\n" +
            "function iniciar() print('JOGO') end\n" + lua +
            "iniciar()\nprint(FICHAS.armas.pistola.dano, FICHAS.armas.pistola.alcance, FICHAS.armas.pistola.municao, FICHAS.armas.pistola.automatica, FICHAS.armas['faca de caça'].dano)\n" +
            "print(FICHAS.itens.balas.nome, FICHAS.itens.balas.max, FICHAS.inimigos.zumbi.hp)\n");
        Assert.Contains("velocidade 4\nfolego 5\ndegrau 0.3\nJOGO", saida.Replace("\r", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("2\t15.5\tbalas\tfalse\t1", saida, StringComparison.Ordinal);
        Assert.Contains("Balas 9 mm\t60\t5", saida, StringComparison.Ordinal);
    }

    [Fact]
    public void OInimigoNovoSoPelaFicha()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "FichasSpawn");
        File.WriteAllText(Path.Combine(p, Ps2Fichas.Arquivo), Json);
        Ps2Spawns.Salvar(p, [
            new PontoSpawn { Nome = "z1", Sala = "sala", Ficha = "zumbi" },
            new PontoSpawn { Nome = "z2", Sala = "sala", Ficha = "zumbi", Hp = 9 }, // o ponto manda no que ele diz
        ]);
        List<PontoSpawn> pontos = Ps2Spawns.Ler(p);
        Ps2Fichas.Aplicar(pontos, Ps2Fichas.Ler(p));
        Assert.Equal([5, 9], pontos.Select(x => x.Hp));
        Assert.All(pontos, x => Assert.Equal(9, x.Visao));
        Assert.All(pontos, x => Assert.Equal(50, x.Ataque));
        // o script inteiro do build leva o FICHAS e o spawn com a vida da ficha
        string script = Encoding.UTF8.GetString(Ps2Projeto.ScriptCompleto(p, []));
        Assert.Contains("FICHAS = {", script, StringComparison.Ordinal);
        Assert.Contains("hp = 5", script, StringComparison.Ordinal);
        Assert.Contains("hp = 9", script, StringComparison.Ordinal);
        // a ficha que não existe avisa
        var problemas = new List<string>();
        Ps2Fichas.Aplicar([new PontoSpawn { Nome = "x", Ficha = "lobo" }], Ps2Fichas.Ler(p), problemas);
        Assert.Contains(problemas, s => s.Contains("\"lobo\"", StringComparison.Ordinal));
        // o JSON quebrado avisa e não derruba
        File.WriteAllText(Path.Combine(p, Ps2Fichas.Arquivo), "{ nada");
        problemas.Clear();
        Assert.Empty(Ps2Fichas.Ler(p, problemas).Inimigos);
        Assert.NotEmpty(problemas);
    }
}
