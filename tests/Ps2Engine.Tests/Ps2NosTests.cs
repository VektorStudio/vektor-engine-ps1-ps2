using System.Diagnostics;
using Ps1Engine.Core.Scripting;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// Os scripts visuais por nós (item 52c, 2.3) do lado do PS2: o grafo vira o scripts/jogo.lua, conferido no Lua do PC
/// pelo tools/ps2_lua/validar.lua (a API ps2 com as mesmas checagens do script.c); todos os nós do catálogo passam na
/// conferência; o grafo de prova do gate (a rodada do relevo extremo roda o texto gerado no Play!) gera sempre o mesmo texto.
/// </summary>
public sealed class Ps2NosTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2nos_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2NosTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    private string Validar(string lua)
    {
        string luaPc = Path.Combine(Raiz.Repo(), "tools", "ps2", "lua_pc", OperatingSystem.IsWindows() ? "lua.exe" : "lua");
        Assert.True(File.Exists(luaPc), "falta o Lua do PC (sh tools/ps2_setup/lua_pc.sh)");
        string arq = Path.Combine(_dir, "jogo.lua");
        File.WriteAllText(arq, lua);
        var psi = new ProcessStartInfo(luaPc, [Path.Combine(Raiz.Repo(), "tools", "ps2_lua", "validar.lua"), arq, "300"])
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
        };
        using Process p = Process.Start(psi)!;
        string saida = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit(60000);
        return saida.Trim();
    }

    [Fact]
    public void OGrafoDeProvaDoGateGeraLuaValidoESempreIgual()
    {
        GrafoScript g = GrafoScript.Ler(Path.Combine(Raiz.Repo(), "tools", "verify", "nos", "jogo_relevo.nos.json"));
        TextoGerado r = g.Gerar();
        Assert.True(r.Ok, string.Join("; ", r.Erros));
        Assert.Equal(r.Texto, g.Gerar().Texto);
        Assert.Contains("function quadro(n)", r.Texto, StringComparison.Ordinal);
        Assert.Contains("ps2.log(\"NOSTEST OK script feito por nos: contagem=\" .. tostring(contagem))", r.Texto, StringComparison.Ordinal);
        Assert.StartsWith("VALIDO", Validar(r.Texto), StringComparison.Ordinal);
    }

    [Fact]
    public void TodosOsNosDoPs2PassamNoValidador()
    {
        GrafoScript g = TodosOsNos();
        TextoGerado r = g.Gerar();
        Assert.True(r.Ok, string.Join("; ", r.Erros));
        Assert.Empty(r.Avisos);
        foreach (string f in new[] { "function iniciar()", "function quadro(n)", "function entrar_sala(nome)", "function entidade_evento(n, evento, valor)", "function dialogo_fim(n)" })
            Assert.Single(r.Texto.Split('\n'), l => l == f);
        string v = Validar(r.Texto);
        Assert.True(v.StartsWith("VALIDO", StringComparison.Ordinal), v + "\n" + r.Texto);
    }

    [Fact]
    public void OsBlocosNovosDoFr3ValemNoLuaEVoltamDoTexto()
    {
        // FR3 (20/11/2026): o HUD 2D, a paleta, o lip-sync, o clipe, os sprites, a câmera e a entidade, com as escolhas
        var g = new GrafoScript { Alvo = AlvoGrafo.Ps2Lua };
        string ant = g.Adicionar("ao_iniciar", 0, 0).Id;
        foreach ((string id, (string k, string v)[] vals) in new (string, (string, string)[])[]
        {
            ("barra", [("valor", "0.5"), ("r", "40")]),
            ("retangulo", [("alfa", "64")]),
            ("falante", [("quem", "jogador")]),
            ("falante", [("quem", "ninguém")]),
            ("falante", [("quem", "entidade"), ("n", "3")]),
            ("clipe", [("nome", "acenar"), ("laco", "repetir"), ("mascara", "tronco")]),
            ("sprite_modo", [("modo", "esferico")]),
            ("sprite_animar", [("ini", "2"), ("quantos", "6"), ("fps", "12")]),
            ("entidade_paleta", [("n", "2"), ("k", "3")]),
            ("girar_camera", [("giro", "math.pi / 2")]),
            ("entidade_mover", [("n", "1"), ("giro", "1.5")]),
        })
        {
            NoGrafo n = g.Adicionar(id, 0, 0);
            foreach ((string k, string valor) in vals) n.Valores[k] = valor;
            Assert.True(g.Ligar(ant, GrafoScript.Seguinte, n.Id), id);
            ant = n.Id;
        }
        TextoGerado r = g.Gerar();
        Assert.True(r.Ok, string.Join("; ", r.Erros));
        foreach (string l in new[] { "ps2.falante(\"jogador\")", "ps2.falante(0)", "ps2.falante(3)", "ps2.clipe(\"acenar\", true, \"tronco\")",
                                     "ps2.sprite_modo(1, \"esferico\")", "ps2.girar_camera(math.pi / 2)", "ps2.entidade_mover(1, 0, 0, 0, 1.5)" })
            Assert.Contains(l, r.Texto, StringComparison.Ordinal);
        string v = Validar(r.Texto);
        Assert.True(v.StartsWith("VALIDO", StringComparison.Ordinal), v + "\n" + r.Texto);
        LeituraTexto lido = IdaEVolta(g);
        Assert.Equal(0, lido.Livres);
    }

    private static GrafoScript TodosOsNos()
    {
        var g = new GrafoScript { Alvo = AlvoGrafo.Ps2Lua };
        g.Adicionar("var", 0, 0);
        var eventos = CatalogoNos.Tipos(AlvoGrafo.Ps2Lua).Where(t => t.Categoria == CategoriaNo.Evento).Select(t => g.Adicionar(t.Id, 0, 0)).ToList();
        // a corrente das ações e condições vai no "ao iniciar"; cada evento ganha um log (as funções de cada grupo aparecem)
        string ant = eventos[0].Id;
        foreach (TipoNo t in CatalogoNos.Tipos(AlvoGrafo.Ps2Lua).Where(t => t.Categoria is CategoriaNo.Acao or CategoriaNo.Condicao && t.Id != "ir_para"))
        {
            NoGrafo n = g.Adicionar(t.Id, 0, 0);
            Assert.True(g.Ligar(ant, GrafoScript.Seguinte, n.Id), t.Id);
            ant = n.Id;
        }
        foreach (NoGrafo e in eventos.Skip(1)) Assert.True(g.Ligar(e.Id, GrafoScript.Seguinte, g.Adicionar("log", 0, 0).Id));
        // o ir_para dentro de um "se" que nunca é verdadeiro (trocar de sala no validador não tem sala)
        NoGrafo se = g.Adicionar("se", 0, 0);
        se.Valores["expr"] = "pontos < 0";
        Assert.True(g.Ligar(ant, GrafoScript.Seguinte, se.Id));
        Assert.True(g.Ligar(se.Id, GrafoScript.Sim, g.Adicionar("ir_para", 0, 0).Id));
        return g;
    }

    // ------------------------------------------------------------------ DT-210: o jogo.lua de volta para os nós

    /// <summary>Gera o jogo.lua, lê de volta, gera de novo: o mesmo texto (e mais uma volta, o mesmo).</summary>
    private static LeituraTexto IdaEVolta(GrafoScript g)
    {
        TextoGerado a = g.Gerar();
        Assert.True(a.Ok, string.Join("; ", a.Erros));
        LeituraTexto l = LeitorNos.Ler(AlvoGrafo.Ps2Lua, a.Texto);
        Assert.True(l.Ok, string.Join("; ", l.Erros) + "\n" + a.Texto);
        string b = l.Grafo.Gerar().Texto;
        Assert.True(l.Exato, a.Texto + "\n----\n" + b);
        Assert.Equal(a.Texto, b);
        Assert.Equal(a.Texto, LeitorNos.Ler(AlvoGrafo.Ps2Lua, b).Grafo.Gerar().Texto);
        return l;
    }

    [Fact]
    public void IdaEVoltaDoJogoLua()
    {
        // o grafo de prova do gate e o de todos os nós: cada nó volta como nó (só o texto livre do catálogo fica livre)
        LeituraTexto l = IdaEVolta(GrafoScript.Ler(Path.Combine(Raiz.Repo(), "tools", "verify", "nos", "jogo_relevo.nos.json")));
        Assert.Equal(0, l.Livres);
        GrafoScript todos = TodosOsNos();
        l = IdaEVolta(todos);
        Assert.Equal(1, l.Livres);
        foreach (string tipo in new[] { "se_botao", "se_marca", "se_no_chao", "texto_valor", "particulas", "marca", "vibrar", "dialogo", "a_cada_n", "no_quadro", "evento_entidade" })
            Assert.Contains(l.Grafo.Nos, n => n.Tipo == tipo);

        // o texto livre de fora (antes e depois das funções), um "se" com "senão" e um texto com aspas e barra
        var g = new GrafoScript { Alvo = AlvoGrafo.Ps2Lua };
        g.Adicionar("var", 0, 0);
        NoGrafo antes = g.Adicionar(CatalogoNos.IdLivreFora, 0, 0), depois = g.Adicionar(CatalogoNos.IdLivreFora, 0, 0);
        antes.Valores["texto"] = "local function ajuda(x)\n  return x * 2\nend";
        depois.Valores["texto"] = "-- no fim do arquivo";
        depois.Valores["lugar"] = CatalogoNos.LugarDepois;
        NoGrafo ev = g.Adicionar("a_cada_quadro", 0, 0), se = g.Adicionar("se", 0, 0), log = g.Adicionar("log", 0, 0), livre = g.Adicionar(CatalogoNos.IdLivre, 0, 0);
        se.Valores["expr"] = "ajuda(pontos) > 4";
        log.Valores["texto"] = "ele disse \"oi\" \\ fim";
        livre.Valores["texto"] = "    for i = 1, 3 do\n      pontos = pontos + i\n    end";
        Assert.True(g.Ligar(ev.Id, GrafoScript.Seguinte, se.Id));
        Assert.True(g.Ligar(se.Id, GrafoScript.Sim, log.Id));
        Assert.True(g.Ligar(se.Id, GrafoScript.Nao, livre.Id));
        l = IdaEVolta(g);
        Assert.Equal(3, l.Livres);
        Assert.StartsWith("VALIDO", Validar(g.Gerar().Texto), StringComparison.Ordinal);
    }

    [Fact]
    public void OJogoLuaMudadoAMaoVoltaParaOsNosSemPerderNenhumaLinha()
    {
        string gerado = GrafoScript.Ler(Path.Combine(Raiz.Repo(), "tools", "verify", "nos", "jogo_relevo.nos.json")).Gerar().Texto;
        const string corpo = """
              ps2.log("começo")   -- no fim da linha
              for i = 1, VIDAS do
                ps2.log("vida " .. i)
              end
              if VIDAS > 5 then
                ps2.log("muitas")
              elseif VIDAS > 2 then
                ps2.log("algumas")
              end
              local nota = [[um texto
            longo com end e if dentro
            ]]
              ps2.marca(3, true)

            """;
        int fimCab = gerado.IndexOf('\n', StringComparison.Ordinal) + 1;
        Assert.Contains("function iniciar()\n", gerado, StringComparison.Ordinal);
        string aMao = gerado[..fimCab] + "local VIDAS = 3 -- escrito à mão\n" + gerado[fimCab..].Replace("function iniciar()\n", "function iniciar()\n" + corpo, StringComparison.Ordinal) +
            "\nfunction ajuda(x)\n  return x * 2\nend\n";
        LeituraTexto l = LeitorNos.Ler(AlvoGrafo.Ps2Lua, aMao);
        Assert.True(l.Ok, string.Join("; ", l.Erros));
        string novo = l.Grafo.Gerar().Texto;
        // cada linha escrita à mão continua no texto (o "for", o "elseif" e o texto longo inteiros num texto livre)
        foreach (string linha in aMao.Split('\n').Where(x => x.Trim().Length > 0))
            Assert.Contains(linha.Trim(), novo.Split('\n').Select(x => x.Trim()));
        Assert.Contains("  for i = 1, VIDAS do\n    ps2.log(\"vida \" .. i)\n  end\n", novo, StringComparison.Ordinal);
        Assert.Contains("  if VIDAS > 5 then\n    ps2.log(\"muitas\")\n  elseif VIDAS > 2 then\n", novo, StringComparison.Ordinal);
        Assert.Contains("longo com end e if dentro\n]]\n", novo, StringComparison.Ordinal);
        // o que os nós cobrem virou nó (com o comentário do fim da linha guardado)
        Assert.Contains(l.Grafo.Nos, n => n.Tipo == "var" && n.Valores["nome"] == "VIDAS" && n.Valores[CatalogoNos.ChaveComentario] == " -- escrito à mão");
        Assert.Contains(l.Grafo.Nos, n => n.Tipo == "log" && n.Valores["texto"] == "começo" && n.Valores[CatalogoNos.ChaveComentario] == "   -- no fim da linha");
        Assert.Contains(l.Grafo.Nos, n => n.Tipo == "marca" && n.Valores["n"] == "3" && n.Valores["estado"] == "ligar");
        // a função que nenhum nó faz fica num texto livre depois das funções da engine
        Assert.Contains(l.Grafo.Nos, n => n.Tipo == CatalogoNos.IdLivreFora && n.Valores["lugar"] == CatalogoNos.LugarDepois && n.Valores["texto"] == "function ajuda(x)\n  return x * 2\nend");
        Assert.StartsWith("VALIDO", Validar(novo), StringComparison.Ordinal);
        // e gerar, ler e gerar de novo dá o mesmo texto
        Assert.Equal(novo, LeitorNos.Ler(AlvoGrafo.Ps2Lua, novo).Grafo.Gerar().Texto);
    }

    [Fact]
    public void OsJogoLuaDosProjetosVoltamParaOsNos()
    {
        foreach (string proj in new[] { "MeuJogoPS2", "MeshDepth" }) // (o Farol fora dos testes, 27/11)
        {
            string lua = File.ReadAllText(Path.Combine(Raiz.Repo(), "projects_ps2", proj, "scripts", "jogo.lua"));
            LeituraTexto l = LeitorNos.Ler(AlvoGrafo.Ps2Lua, lua);
            Assert.True(l.Ok, proj + ": " + string.Join("; ", l.Erros));
            string novo = l.Grafo.Gerar().Texto;
            Assert.Equal(novo, LeitorNos.Ler(AlvoGrafo.Ps2Lua, novo).Grafo.Gerar().Texto);
            if (proj == "MeuJogoPS2")
            {
                Assert.Contains(l.Grafo.Nos, n => n.Tipo == "a_cada_n" && n.Valores["n"] == "15");
                Assert.Contains(l.Grafo.Nos, n => n.Tipo == "se_botao" && n.Valores["botao"] == "triangulo");
                Assert.StartsWith("VALIDO", Validar(lua), StringComparison.Ordinal);
                Assert.StartsWith("VALIDO", Validar(novo), StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void OTextoDoLuaEscapaAspasENaoAceitaNomeReservado()
    {
        var g = new GrafoScript { Alvo = AlvoGrafo.Ps2Lua };
        NoGrafo ev = g.Adicionar("ao_iniciar", 0, 0), log = g.Adicionar("log", 0, 0);
        log.Valores["texto"] = "ele disse \"oi\" \\ fim\nlinha 2";
        g.Ligar(ev.Id, GrafoScript.Seguinte, log.Id);
        TextoGerado r = g.Gerar();
        Assert.Contains("ps2.log(\"ele disse \\\"oi\\\" \\\\ fim linha 2\")", r.Texto, StringComparison.Ordinal);
        Assert.StartsWith("VALIDO", Validar(r.Texto), StringComparison.Ordinal);
        g.Adicionar("var", 0, 0).Valores["nome"] = "end";
        Assert.Contains(g.Gerar().Erros, e => e.Contains("palavra reservada", StringComparison.Ordinal));
    }
}
