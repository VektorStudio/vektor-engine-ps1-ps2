using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scripting;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// DS11 k (20/11/2026): os blocos do morph, da pausa e do online do PS2, e os eventos que a engine chama no online
/// (online_comecar, online_evento, online_item, online_lider, online_frase) com os argumentos do script.c. O script
/// passa no Lua do PC e volta para os nós; o trecho que a aba 🌐 Rede põe no jogo (o online_item_modo) também passa.
/// </summary>
public sealed class Ps2NosOnlineTests
{
    private static GrafoScript Cena()
    {
        var g = new GrafoScript { Alvo = AlvoGrafo.Ps2Lua };
        NoGrafo inicio = g.Adicionar("ao_iniciar", 0, 0);
        string ant = inicio.Id;
        foreach (string t in new[] { "morph", "pausa", "pausa_item", "online_falas", "online_item_modelo", "online_mostrar_item", "online_lobby" })
        {
            NoGrafo n = g.Adicionar(t, 0, 0);
            Assert.True(g.Ligar(ant, GrafoScript.Seguinte, n.Id), t);
            ant = n.Id;
        }
        NoGrafo ev = g.Adicionar("online_evento_tipo", 0, 0);
        ev.Valores["tipo"] = "7";
        NoGrafo responde = g.Adicionar("online_mandar", 0, 0);
        responde.Valores["v1"] = "v1 + 1";
        Assert.True(g.Ligar(ev.Id, GrafoScript.Seguinte, responde.Id));
        NoGrafo lider = g.Adicionar("online_novo_lider", 0, 0);
        NoGrafo log = g.Adicionar("log_valor", 0, 0);
        log.Valores["texto"] = "lider=";
        log.Valores["expr"] = "lider";
        Assert.True(g.Ligar(lider.Id, GrafoScript.Seguinte, log.Id));
        return g;
    }

    [Fact]
    public void OsEventosDoOnlineTemOsArgumentosDaEngine()
    {
        TextoGerado r = Cena().Gerar();
        Assert.True(r.Ok, string.Join("; ", r.Erros));
        Assert.Contains("function online_evento(quem, tipo, v1, v2, v3, v4)", r.Texto, StringComparison.Ordinal);
        Assert.Contains("if tipo == 7 then", r.Texto, StringComparison.Ordinal);
        Assert.Contains("ps2.online_evento(1, v1 + 1, 0, 0, 0)", r.Texto, StringComparison.Ordinal);
        Assert.Contains("function online_lider(lider)", r.Texto, StringComparison.Ordinal);
        Assert.Contains("ps2.morph(\"boca_a\", 1)", r.Texto, StringComparison.Ordinal);
        Assert.Contains("ps2.online_item_modelo(1, \"lanterna\", \"\", 1)", r.Texto, StringComparison.Ordinal);
        LeituraTexto l = LeitorNos.Ler(AlvoGrafo.Ps2Lua, r.Texto);
        Assert.True(l.Ok && l.Exato, string.Join("; ", l.Erros));
        Assert.Contains(l.Grafo.Nos, n => n.Tipo == "online_evento_tipo" && n.Valores["tipo"] == "7");
    }

    [Fact]
    public void UmaVariavelNaoPodeTerONomeDeUmArgumentoDoOnline()
    {
        var g = new GrafoScript { Alvo = AlvoGrafo.Ps2Lua };
        NoGrafo v = g.Adicionar("var", 0, 0);
        v.Valores["nome"] = "lider";
        Assert.False(g.Gerar().Ok);
    }

    [Fact]
    public async Task OScriptDoOnlineEOTrechoDaAbaRedePassamNoLuaDoPc()
    {
        var ia = new Ps2ScriptIa(Raiz.Repo(), new IaExecutorProcesso());
        if (!File.Exists(ia.LuaPc)) return; // sem o Lua do PC (sh tools/ps2_setup/lua_pc.sh): o gate ps2 cobre
        string lua = Cena().Gerar().Texto + Ps2Projeto.ItemSalaEsperaLua("3d");
        var (ok, linha) = await ia.Conferir(lua);
        Assert.True(ok, linha);
    }
}
