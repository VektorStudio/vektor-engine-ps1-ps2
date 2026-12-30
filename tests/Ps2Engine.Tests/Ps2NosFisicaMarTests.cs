using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scripting;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// DS11 j (20/11/2026): os blocos de nós da física e do mar do PS2 (funções que a engine já tinha). A cápsula vai como a
/// tabela {raio, altura}, como o script.c pede; o número do corpo fica na variável e os outros blocos usam; o script
/// passa no Lua do PC e volta para os nós.
/// </summary>
public sealed class Ps2NosFisicaMarTests
{
    private static GrafoScript Cena()
    {
        var g = new GrafoScript { Alvo = AlvoGrafo.Ps2Lua };
        NoGrafo var = g.Adicionar("var", 0, 0);
        var.Valores["nome"] = "barril";
        var.Valores["valor"] = "0";
        NoGrafo inicio = g.Adicionar("ao_iniciar", 0, 0);
        string ant = inicio.Id;
        void Depois(string tipo, Action<NoGrafo>? ajustar = null)
        {
            NoGrafo n = g.Adicionar(tipo, 0, 0);
            ajustar?.Invoke(n);
            Assert.True(g.Ligar(ant, GrafoScript.Seguinte, n.Id), tipo);
            ant = n.Id;
        }
        Depois("mar");
        Depois("corpo", n =>
        {
            n.Valores["var"] = "barril";
            n.Valores["forma"] = "capsula";
            n.Valores["tamanho"] = "0.4";
            n.Valores["altura"] = "0.8";
        });
        Depois("corpo_material", n => n.Valores["id"] = "barril");
        Depois("corpo_empurrar", n => n.Valores["id"] = "barril");
        Depois("boia");
        Depois("mar_jogar");
        Depois("impacto", n => n.Valores["tipo"] = "respingo");
        return g;
    }

    [Fact]
    public void ACapsulaVaiComoTabelaEOCorpoFicaNaVariavel()
    {
        TextoGerado r = Cena().Gerar();
        Assert.True(r.Ok, string.Join("; ", r.Erros));
        Assert.Contains("barril = ps2.corpo(\"capsula\", 0, 2, 0, { 0.4, 0.8 }, 1)", r.Texto, StringComparison.Ordinal);
        Assert.Contains("ps2.corpo_empurrar(barril, 0, 4, 0)", r.Texto, StringComparison.Ordinal);
        Assert.Contains("ps2.mar(-60, 20, 120, 60, 0, 0, 0, 1, 1, 1)", r.Texto, StringComparison.Ordinal);
        Assert.Contains("ps2.impacto(\"respingo\", 0, 0.5, 0, 1)", r.Texto, StringComparison.Ordinal);
        // e volta do texto para os mesmos nós
        LeituraTexto l = LeitorNos.Ler(AlvoGrafo.Ps2Lua, r.Texto);
        Assert.True(l.Ok && l.Exato, string.Join("; ", l.Erros));
        Assert.Contains(l.Grafo.Nos, n => n.Tipo == "corpo" && n.Valores["forma"] == "capsula" && n.Valores["altura"] == "0.8");
    }

    [Fact]
    public async Task ACenaDeFisicaEMarPassaNoLuaDoPc()
    {
        var ia = new Ps2ScriptIa(Raiz.Repo(), new IaExecutorProcesso());
        if (!File.Exists(ia.LuaPc)) return; // sem o Lua do PC (sh tools/ps2_setup/lua_pc.sh): o gate ps2 cobre
        var (ok, linha) = await ia.Conferir(Cena().Gerar().Texto);
        Assert.True(ok, linha);
    }
}
