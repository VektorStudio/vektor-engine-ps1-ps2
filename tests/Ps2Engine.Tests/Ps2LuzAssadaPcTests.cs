using System.Numerics;
using Ps1Engine.Core.Luz;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// MJ6 (27/11/2026): a luz assada das lâmpadas feita no PC no build (<see cref="Ps2LuzAssada.Assar"/>): a mesma conta do
/// luz_assada.c (o lado de frente acende, o de trás de outra caixa fica na sombra), a chave que o jogo confere, as linhas
/// do salas.lua e a tabela em C com a cor de cada vértice.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2LuzAssadaPcTests
{
    private static Ps2Projeto.Ps2ModeloColetado Cubo(string nome, float lado, Vector3 cor)
    {
        float h = lado / 2;
        Vector3 V(int i) => new((i & 1) != 0 ? h : -h, (i & 2) != 0 ? lado : 0, (i & 4) != 0 ? h : -h);
        int[] f = [0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5];
        var pos = f.Select(V).ToList();
        return new Ps2Projeto.Ps2ModeloColetado(nome, new Ps2Projeto.Ps2Malha(pos, [.. pos.Select(_ => cor)], null), null);
    }

    private static readonly Dictionary<string, Ps2Projeto.Ps2ModeloColetado> Modelos = new()
    {
        ["caixa"] = Cubo("caixa", 1, new Vector3(0.5f)),
    };

    // a lâmpada em x = 0; a caixa A em x = 3 (de frente para ela) e a B em x = 6, atrás da A
    private static (List<Ps2OclusaoObjeto> Tabela, List<Ps2Colocacao> Sala, Ps2SalaLuz Luz) Sala(bool sombra = true)
    {
        var sala = new List<Ps2Colocacao> { new("casa", "caixa", 3, 0, 0, 0, 1), new("casa", "caixa", 6, 0, 0, 0, 1) };
        var tabela = sala.Select(c => new Ps2OclusaoObjeto(c, 36, [.. Enumerable.Repeat((byte)128, 36 * 3)])).ToList();
        var luz = new Ps2SalaLuz();
        luz.Lampadas.Add(new LampadaPs2(new Vector3(0, 0.5f, 0), Vector3.One, 10, sombra));
        return (tabela, sala, luz);
    }

    [Fact]
    public void AFrenteDaCaixaAcendeEAOutraFicaNaSombra()
    {
        var (tabela, sala, luz) = Sala();
        Assert.Equal(2, Ps2LuzAssada.Assar(tabela, 0, sala, Modelos, luz));
        var pos = Modelos["caixa"].Malha.Pos;
        int frenteA = 0, frenteB = 0;
        for (int v = 0; v < 36; v++)
        {
            int t = v / 3 * 3;
            if (pos[t].X > -0.49f || pos[t + 1].X > -0.49f || pos[t + 2].X > -0.49f) continue; // a face de -X: a que olha para a lâmpada
            // A: ambiente 0,25 + (1 - 2,5/10)^2 x n.l; a cor 0,5: acima da ambiente pura (0,5 x 0,25 x 128 = 16)
            Assert.True(tabela[0].Luz![v * 3] > 40, $"a face de frente da A devia acender: {tabela[0].Luz![v * 3]}");
            // B: atrás da A, só a ambiente
            Assert.Equal(16, tabela[1].Luz![v * 3]);
            frenteA++;
            frenteB++;
        }
        Assert.Equal(6, frenteA);
        Assert.Equal(6, frenteB);
        Assert.Equal(tabela[0].LuzChave, tabela[1].LuzChave);
        Assert.NotEqual(0u, tabela[0].LuzChave);

        // sem sombra, a B também acende
        var (t2, s2, l2) = Sala(sombra: false);
        Ps2LuzAssada.Assar(t2, 0, s2, Modelos, l2);
        int frente = Enumerable.Range(0, 12).First(t => pos[t * 3].X < -0.49f && pos[t * 3 + 1].X < -0.49f && pos[t * 3 + 2].X < -0.49f) * 3;
        Assert.True(t2[1].Luz![frente * 3] > 16);
        Assert.NotEqual(tabela[0].LuzChave, t2[0].LuzChave); // a chave muda com a sombra da lâmpada
    }

    [Fact]
    public void AMesmaContaDaEngineNoVerticeEAChaveConfere()
    {
        var (tabela, sala, luz) = Sala();
        Ps2LuzAssada.Assar(tabela, 0, sala, Modelos, luz);
        // um vértice da A pela conta direta (a caixa dela é a 0, a própria; a B é a 1)
        var caixas = new List<(Vector3, Vector3)> { (new(2.5f, 0, -0.5f), new(3.5f, 1, 0.5f)), (new(5.5f, 0, -0.5f), new(6.5f, 1, 0.5f)) };
        Vector3[] w = [.. Modelos["caixa"].Malha.Pos.Select(p => Ps2Oclusao.NoMundo(p, sala[0]))];
        Vector3[] n = Ps2LuzAssada.NormaisSuaves(w);
        for (int v = 0; v < 36; v++)
        {
            Vector3 f = Ps2LuzAssada.Pintar(new Vector3(0.5f), Ps2LuzAssada.Luz(w[v], n[v], luz.Lampadas, luz.Ambiente, caixas, 0));
            Assert.Equal((int)(f.X * 128f), tabela[0].Luz![v * 3]);
        }
        // a chave: as lâmpadas, a ambiente, as paredes, 2 caixas e a assinatura dos 2 achados (índices 0 e 1)
        Assert.Equal(unchecked(Ps2LuzAssada.Chave(luz.Lampadas, luz.Ambiente, [], 2) + Ps2Oclusao.Assinatura([0, 1])), tabela[0].LuzChave);
        // a chave não muda com o ruído do float, muda com 1 cm
        var perto = new LampadaPs2(new Vector3(0.0001f, 0.5f, 0), Vector3.One, 10, true);
        var longe = new LampadaPs2(new Vector3(0.01f, 0.5f, 0), Vector3.One, 10, true);
        Assert.Equal(Ps2LuzAssada.Chave(luz.Lampadas, luz.Ambiente, [], 2), Ps2LuzAssada.Chave([perto], luz.Ambiente, [], 2));
        Assert.NotEqual(Ps2LuzAssada.Chave(luz.Lampadas, luz.Ambiente, [], 2), Ps2LuzAssada.Chave([longe], luz.Ambiente, [], 2));
    }

    [Fact]
    public void SemLampadaOuComObjetoForaDaTabelaNadaMuda()
    {
        var (tabela, sala, _) = Sala();
        Assert.Equal(0, Ps2LuzAssada.Assar(tabela, 0, sala, Modelos, new Ps2SalaLuz()));
        var (t2, s2, l2) = Sala();
        s2.Add(new Ps2Colocacao("casa", "caixa", 9, 0, 0, 0, 1)); // o jogo não acharia este: a chave dele não fecharia
        Assert.Equal(0, Ps2LuzAssada.Assar(t2, 0, s2, Modelos, l2));
        Assert.All(t2, o => Assert.Null(o.Luz));
    }

    [Fact]
    public void AsLinhasDoSalasLuaEATabelaEmC()
    {
        var l = Ps2Oclusao.LerLuzes(
            "SALA\tcasa\t\nLUZ\tcasa\t1.0\t2.0\t3.0\t1.0\t0.5\t0.25\t6.0\t1\t\nAMB\tcasa\t0.1\t0.2\t0.3\t\nPAR\tcasa\t0\t0\t0\t1\t2\t0\t\n" +
            "PAR\tcasa\t0\t0\t0\t2\t2\t2\t\nSALA\tilha\t5\nLUZ\tilha\t0\t0\t0\t1\t1\t1\t0\t0\t5\nLUZ\tilha\t0\t0\t0\t1\t1\t1\t4\t0\t5\nLUZLIMPAR\tilha\t5\n");
        Ps2SalaLuz casa = l[("casa", "")];
        Assert.Equal(new LampadaPs2(new Vector3(1, 2, 3), new Vector3(1, 0.5f, 0.25f), 6, true), Assert.Single(casa.Lampadas));
        Assert.Equal(new Vector3(0.1f, 0.2f, 0.3f), casa.Ambiente);
        Assert.Equal((Vector3.Zero, new Vector3(2)), Assert.Single(casa.Paredes)); // a sem volume em z fica de fora
        Assert.Empty(l[("ilha", "5")].Lampadas); // o alcance 0 não entra e o limpar tira a outra

        var (tabela, sala, luz) = Sala();
        Ps2LuzAssada.Assar(tabela, 0, sala, Modelos, luz);
        string c = Ps2Oclusao.C(tabela, comLuz: true);
        Assert.Contains("static const unsigned char s_luz0[108]", c);
        Assert.Contains($", {tabela[0].LuzChave}u, s_luz0 }}", c);
        Assert.DoesNotContain("s_luz", Ps2Oclusao.C(tabela));
        Assert.Contains(", 0u, 0 }", Ps2Oclusao.C([], comLuz: true));
    }

    [Fact]
    public void OSalasLuaAnotaAsLampadasEAsParedesDaSala()
    {
        string repo = Raiz.Repo();
        string? lua = Ps2Oclusao.LuaPc(repo);
        Assert.True(lua != null, "falta o Lua do PC (sh tools/ps2_setup/lua_pc.sh)");
        string script = """
            function entrar_sala(nome)
              if nome == "casa" then
                ps2.objeto("caixa", 3, 0, 0)
                ps2.luz_assada(0, 0.5, 0, 1, 1, 1, 10, true)
                ps2.luz_assada_ambiente(0.2, 0.2, 0.3)
                ps2.parede(-1, 0, -1, -0.5, 2, 1)
              end
            end
            """;
        var problemas = new List<string>();
        var luzes = new Dictionary<(string Sala, string Marcas), Ps2SalaLuz>();
        List<Ps2Colocacao>? c = Ps2Oclusao.Capturar(lua!, Path.Combine(repo, "tools", "ps2_lua", "salas.lua"), script, ["casa", "ilha"], problemas, luzes);
        Assert.Single(c!);
        Ps2SalaLuz s = luzes[("casa", "")];
        Assert.Equal(new LampadaPs2(new Vector3(0, 0.5f, 0), Vector3.One, 10, true), Assert.Single(s.Lampadas));
        Assert.Equal(new Vector3(0.2f, 0.2f, 0.3f), s.Ambiente);
        Assert.Equal((new Vector3(-1, 0, -1), new Vector3(-0.5f, 2, 1)), Assert.Single(s.Paredes));
        Assert.Empty(luzes[("ilha", "")].Lampadas);
        Assert.Empty(problemas);
    }
}
