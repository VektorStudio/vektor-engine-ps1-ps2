using System.Numerics;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Luz;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A oclusão de ambiente e o rebote de cor do PS2 (item 52a, <see cref="Ps2Oclusao"/>): o canto do chão com a parede (os
/// objetos postos como o ps2.objeto põe, no espaço do jogo: Y para cima) escurece e a parede vermelha tinge o chão branco;
/// as corridas da tabela do C vão e voltam iguais; a conta do lugar é a do mundo.c; o salas.lua no Lua do PC anota os
/// objetos de cada sala; e o robô de QA (as linhas do teste/robo.lua e as cores do mapa de calor).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2OclusaoTests
{
    /// <summary>Uma caixa de triângulos soltos (como o modelos_ia.c) de min a max, com a cor dada.</summary>
    private static Ps2Projeto.Ps2ModeloColetado Caixa(string nome, Vector3 mn, Vector3 mx, Vector3 cor)
    {
        Vector3 V(int i) => new((i & 1) != 0 ? mx.X : mn.X, (i & 2) != 0 ? mx.Y : mn.Y, (i & 4) != 0 ? mx.Z : mn.Z);
        int[] f = [0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5];
        var pos = f.Select(V).ToList();
        return new Ps2Projeto.Ps2ModeloColetado(nome, new Ps2Projeto.Ps2Malha(pos, [.. pos.Select(_ => cor)], null), null);
    }

    private static readonly Dictionary<string, Ps2Projeto.Ps2ModeloColetado> Modelos = new()
    {
        // o piso: 6 x 6 m, 10 cm de espessura, o topo em y = 0; a parede: 10 cm de espessura, 3 m de alto, 6 m de largo
        ["piso"] = Caixa("piso", new Vector3(-3, -0.1f, -3), new Vector3(3, 0, 3), Vector3.One),
        ["parede"] = Caixa("parede", new Vector3(-0.05f, 0, -3), new Vector3(0.05f, 3, 3), new Vector3(1, 0.1f, 0.1f)),
    };

    [Fact]
    public void AParedeVermelhaEscureceETingeOChaoBrancoNoCanto()
    {
        // a parede posta em x = -2,95 (encostada na borda do piso); o piso no meio
        var sala = new List<Ps2Colocacao>
        {
            new("casa", "piso", 0, 0, 0, 0, 1),
            new("casa", "parede", -2.95f, 0, 0, 0, 1),
        };
        List<Ps2OclusaoObjeto> r = Ps2Oclusao.Calcular(sala, Modelos, new OclusaoParametros(1f, 128, 1f, 0.6f));
        Assert.Equal(2, r.Count);
        Ps2OclusaoObjeto piso = r[0];
        Assert.Equal(36, piso.Verts);
        // os vértices do topo do piso (y = 0): os de x = -3 (embaixo da parede, no canto) escurecem e ficam avermelhados;
        // os de x = 3 (longe) não mudam
        var pos = Modelos["piso"].Malha.Pos;
        int escuro = 0, longe = 0;
        for (int v = 0; v < 36; v++)
        {
            if (MathF.Abs(pos[v].Y) > 1e-4f) continue;
            byte R = piso.Fatores[v * 3], G = piso.Fatores[v * 3 + 1], B = piso.Fatores[v * 3 + 2];
            if (pos[v].X > 2.9f)
            {
                Assert.Equal((128, 128, 128), ((int, int, int))(R, G, B));
                longe++;
            }
        }
        Assert.True(longe > 0);
        // o canto de verdade: o ponto do chão a 5 cm da parede (x = -2,85), pela mesma conta
        var oc = new OclusaoAmbiente(sala.SelectMany(c => Enumerable.Range(0, Modelos[c.Modelo].Malha.Pos.Count / 3)
            .Select(t => new TrianguloOclusor(Ps2Oclusao.NoMundo(Modelos[c.Modelo].Malha.Pos[t * 3], c), Ps2Oclusao.NoMundo(Modelos[c.Modelo].Malha.Pos[t * 3 + 1], c),
                Ps2Oclusao.NoMundo(Modelos[c.Modelo].Malha.Pos[t * 3 + 2], c), Ps2Oclusao.CorMedia(Modelos[c.Modelo]))))
            .ToList());
        Vector3 f = oc.Fator(new Vector3(-2.85f, 0, 0), Vector3.UnitY, new OclusaoParametros(1f, 128, 1f, 0.6f));
        Assert.True(f.X < 1f && f.X > f.Y + 0.15f, $"o canto: {f}");
        Assert.Equal(f.Y, f.Z);
        escuro += piso.Escurecidos;
        Assert.True(escuro > 0);
        // a parede também escurece embaixo (o chão tapa os raios que descem)
        Assert.True(r[1].Escurecidos > 0);
    }

    [Fact]
    public void AsNormaisEOLugarSaoOsDoMundoC()
    {
        // giro de 90 graus em volta de Y: (1, 0, 0) do modelo vai para (0, 0, -1) (x' = x·cos + z·sen; z' = -x·sen + z·cos)
        var c = new Ps2Colocacao("s", "m", 10, 2, 5, MathF.PI / 2, 2);
        Vector3 p = Ps2Oclusao.NoMundo(new Vector3(1, 1, 0), c);
        Assert.InRange(p.X, 10 - 1e-4f, 10 + 1e-4f);
        Assert.Equal(4f, p.Y);
        Assert.InRange(p.Z, 3 - 1e-4f, 3 + 1e-4f);
        // as normais de uma caixa com as faces todas para dentro viram todas para fora (o Luz_Normais)
        var pos = Modelos["piso"].Malha.Pos;
        Vector3[] n = Ps2Oclusao.NormaisDasFaces(pos);
        Vector3 centro = pos.Aggregate(Vector3.Zero, (a, b) => a + b) / pos.Count;
        float soma = 0;
        for (int t = 0; t < pos.Count; t += 3) soma += Vector3.Dot(n[t], (pos[t] + pos[t + 1] + pos[t + 2]) / 3 - centro);
        Assert.True(soma > 0);
        Vector3[] invertida = Ps2Oclusao.NormaisDasFaces([.. pos.Chunk(3).SelectMany(t => new[] { t[0], t[2], t[1] })]);
        Assert.Equal(n[0], invertida[0]);
    }

    [Fact]
    public void AsCorridasVaoEVoltamIguais()
    {
        var rnd = new Random(52);
        foreach (int verts in new[] { 0, 1, 7, 300, 1000 })
        {
            byte[] f = new byte[verts * 3];
            for (int v = 0; v < verts; v++)
            {
                bool neutro = (v / 40) % 2 == 0 || rnd.Next(4) == 0;
                for (int e = 0; e < 3; e++) f[v * 3 + e] = neutro ? (byte)128 : (byte)rnd.Next(20, 128);
            }
            byte[] c = Ps2Oclusao.Corridas(f, verts);
            Assert.Equal(f, Ps2Oclusao.DasCorridas(c, verts));
            if (verts == 1000) Assert.True(c.Length < f.Length);
        }
        // 600 vértices sem mudança: as corridas de 255 em 255 (3 pares e nada mais)
        byte[] todos = Enumerable.Repeat((byte)128, 600 * 3).ToArray();
        Assert.Equal(new byte[] { 255, 0, 255, 0, 90, 0 }, Ps2Oclusao.Corridas(todos, 600));
        // o C: a tabela com as corridas e a contagem
        var o = new Ps2OclusaoObjeto(new Ps2Colocacao("casa", "mesa", 200, 0, 2, 0, 1), 3, [128, 128, 128, 64, 64, 64, 128, 32, 32]);
        string cc = Ps2Oclusao.C([o]);
        Assert.Contains("static const unsigned char s_ao0[8] = {1,2,64,64,64,128,32,32};", cc);
        Assert.Contains("{ \"casa\", \"mesa\", 200.0f, 0.0f, 2.0f, 0.0f, 1.0f, 3, 8, s_ao0 }", cc);
        Assert.Contains("const int g_OclusoesIaCount = 1;", cc);
        Assert.Contains("const int g_OclusoesIaCount = 0;", Ps2Oclusao.C([]));
        Assert.Equal(2, o.Escurecidos);
    }

    [Fact]
    public void ASaidaDoSalasLuaEOsNomesDasSalas()
    {
        var problemas = new List<string>();
        List<Ps2Colocacao> c = Ps2Oclusao.Ler("OBJ\tcasa\tmesa\t200.000000\t0.000000\t2.000000\t0.000000\t1.000000\r\nERRO\tilha\tentrar_sala: x\nlixo\n", problemas);
        Assert.Single(c);
        Assert.Equal(new Ps2Colocacao("casa", "mesa", 200, 0, 2, 0, 1), c[0]);
        Assert.Single(problemas);
        List<string> salas = Ps2Oclusao.NomesDasSalas("if nome == \"ilha\" then ps2.ir_para(\"casa\", 1, 2, 3) end\nPERCURSO = { { sala = \"porao\" } }\nif sala == \"ilha\" then end",
            [new SalaCena { Nome = "sotao" }]);
        Assert.Equal(["ilha", "casa", "porao", "sotao"], salas);
    }

    [Fact]
    public void OSalasLuaNoLuaDoPcAnotaOsObjetosDeCadaSala()
    {
        string repo = Raiz.Repo();
        string? lua = Ps2Oclusao.LuaPc(repo);
        Assert.True(lua != null, "falta o Lua do PC (sh tools/ps2_setup/lua_pc.sh): a oclusão do PS2 roda o entrar_sala nele");
        string script = """
            local M_LUZ = 5
            local function parede(cx, cz) ps2.objeto("parede", cx - 2, 0, cz + 4) ps2.objeto("parede", cx + 2, 0, cz + 4, 1.5708) end
            function entrar_sala(nome)
              local x, y, z = ps2.jogador()
              if nome == "casa" then
                parede(200, 0)
                if not ps2.marca(M_LUZ) then ps2.objeto("lampiao", 200.5, 1, 2, 0, 1.5, false) end
                ps2.luz_assada(200, 2, 0, 1, 1, 1, 6, true)
                cinematica_que_nao_existe()
              elseif nome == "ilha" then
                ps2.objeto(2, 1, 2, 3)
              end
            end
            """;
        var problemas = new List<string>();
        List<Ps2Colocacao>? c = Ps2Oclusao.Capturar(lua!, Path.Combine(repo, "tools", "ps2_lua", "salas.lua"), script, ["casa", "ilha", "nada"], problemas);
        Assert.NotNull(c);
        Assert.Equal(4, c!.Count);
        Assert.Equal(new Ps2Colocacao("casa", "parede", 198, 0, 4, 0, 1), c[0]);
        Assert.Equal(new Ps2Colocacao("casa", "parede", 202, 0, 4, 1.5708f, 1), c[1]);
        Assert.Equal(new Ps2Colocacao("casa", "lampiao", 200.5f, 1, 2, 0, 1.5f, Colide: false), c[2]); // (MJ6: o false do ps2.objeto)
        Assert.Equal(new Ps2Colocacao("ilha", "#2", 1, 2, 3, 0, 1), c[3]);
        // o erro depois dos objetos (a função que não existe no PC) vira aviso, e os objetos ficam
        Assert.Single(problemas);
        Assert.Contains("casa", problemas[0]);
    }

    [Fact]
    public void ORoboDoPs2LeAsLinhasEPintaPelaRegraDoFps()
    {
        string[] linhas =
        [
            "PS2ENGINE:LUA ROBO ilha -30.0 2.10 -30.0 16.7 9000 0",
            "ROBO casa 197.6 0.00 -2.4 16.7 14500 0",
            "ROBO casa 200.0 0.00 0.0 16.7 8000 1 atravessou",
            "ROBO farol 400.0 0.50 2.4 33.4 9000 1 quadro_lento",
            "ROBO PULADO casa 202.4 -2.4 dentro de um objeto",
            "ROBO SPAWN casa 2 0",
            "ROBO PORTA casa 1 ilha ok",
            "ROBO FIM 4 pontos, 2 falhas",
        ];
        List<RoboPonto> p = Ps2Robo.Ler(linhas);
        Assert.Equal(4, p.Count);
        Assert.Equal(new Vector3(-30, -2.1f, -30), p[0].Lugar); // o Y do jogo virado (o Studio guarda Y para baixo)
        Assert.Equal(CalorNivel.Verde, p[0].Nivel);
        Assert.Equal(CalorNivel.Amarelo, p[1].Nivel);   // o EE acima de 80% de 16,7 ms
        Assert.Equal(CalorNivel.Vermelho, p[2].Nivel);  // atravessou
        Assert.Equal("atravessou", p[2].Motivos);
        Assert.Equal(CalorNivel.Vermelho, p[3].Nivel);  // um quadro acima de 20 ms
        Assert.Equal(33.4, p[3].Medida, 3);
        Assert.Equal(Path.Combine("x", "cache", "robo_qa.txt"), RoboQa.Caminho("x"));
    }

    [Fact]
    public void TelemetriaPrdsViraPontosDoMapa()
    {
        // ES8: as linhas do telemetria.c (a troca de sala fica de fora; o resto do registro também)
        string[] linhas =
        [
            "PS2ENGINE:BOOT_OK modelo 3D",
            "PRDS:POS q=10 sala=casa x=1.00 y=0.50 z=-2.00 cam=0.10 chao=1 ms=16.0",
            "PRDS:POS q=20 sala=casa x=1.50 y=0.50 z=-2.00 cam=0.10 chao=1 ms=12.0",
            "PRDS:POS q=30 sala=casa x=2.00 y=0.50 z=-2.00 cam=0.10 chao=1 ms=25.0",
            "PRDS:EVT q=31 tipo=lento sala=casa x=2.00 y=0.50 z=-2.00 ms=25.0",
            "PRDS:EVT q=40 tipo=sala sala=ilha x=0.00 y=0.00 z=0.00 de=casa para=ilha",
            "PRDS:EVT q=50 tipo=queda sala=ilha x=3.00 y=-2.00 z=4.00 chao=0.00",
        ];
        List<RoboPonto> p = Ps2Robo.LerTelemetria(linhas);
        Assert.Equal(5, p.Count);
        Assert.Equal(new Vector3(1, -0.5f, -2), p[0].Lugar);
        Assert.Equal(CalorNivel.Amarelo, p[0].Nivel);  // 16 ms passa de 80% do quadro
        Assert.Equal(CalorNivel.Verde, p[1].Nivel);
        Assert.Equal(CalorNivel.Vermelho, p[2].Nivel); // acima de 20 ms
        Assert.Equal("lento q=31", p[3].Motivos);
        Assert.Equal(1, p[3].Falhas);
        Assert.Equal("ilha", p[4].Sala);
        Assert.Equal("queda q=50", p[4].Motivos);
    }

    /// <summary>
    /// DT-200 (b): o salas.lua roda de novo as salas do PERCURSO com as marcas que o percurso do gate liga até cada ponto
    /// (as globais e as de cada ponto, somadas), e o objeto que só existe numa versão entra na tabela com a 9ª coluna.
    /// </summary>
    [Fact]
    public void OSalasLuaRodaAsVersoesDasMarcasDoPercurso()
    {
        string repo = Raiz.Repo();
        string? lua = Ps2Oclusao.LuaPc(repo);
        Assert.True(lua != null, "falta o Lua do PC (sh tools/ps2_setup/lua_pc.sh)");
        string script = """
            PERCURSO = {
              marcas = { 6 },
              { sala = "casa", x0 = 0, x1 = 0, z0 = 0, z1 = 0 },
              { sala = "ilha", x0 = 0, x1 = 0, z0 = 0, z1 = 0 },
              { sala = "ilha", marcas = { 5 }, x0 = 0, x1 = 0, z0 = 0, z1 = 0 },
              { sala = "casa", x0 = 0, x1 = 0, z0 = 0, z1 = 0 },
            }
            function entrar_sala(nome)
              if nome == "ilha" then
                ps2.objeto("farol", 0, 0, 10)
                if ps2.marca(5) then ps2.objeto("lampiao", 0, 8, 10) end
              elseif nome == "casa" then
                if not ps2.marca(6) then ps2.objeto("fusivel", 1, 1, 1) end
                ps2.marca(7, true)
                if ps2.marca(7) then ps2.objeto("mesa", 2, 0, 2) end
              end
            end
            """;
        var problemas = new List<string>();
        List<Ps2Colocacao> c = Ps2Oclusao.Capturar(lua!, Path.Combine(repo, "tools", "ps2_lua", "salas.lua"), script, ["ilha", "casa"], problemas)!;
        Assert.Empty(problemas);
        string[] linhas = [.. c.Select(x => $"{x.Sala}/{x.Marcas}/{x.Modelo}")];
        Assert.Equal(["ilha//farol", "casa//fusivel", "casa//mesa",          // a sala como começa (as marcas desligadas)
                      "casa/6/mesa", "ilha/6/farol",                         // com a marca global do percurso
                      "ilha/5,6/farol", "ilha/5,6/lampiao",                  // a ilha do fim (a marca 5 do ponto)
                      "casa/5,6/mesa"], linhas.ToList());                             // e a casa depois dela (as marcas ficam)
        // a saída com a 9ª coluna volta igual
        List<Ps2Colocacao> l = Ps2Oclusao.Ler("OBJ\tilha\tlampiao\t0.000000\t8.000000\t10.000000\t0.000000\t1.000000\t5,6\n", problemas);
        Assert.Equal(new Ps2Colocacao("ilha", "lampiao", 0, 8, 10, 0, 1, "5,6"), Assert.Single(l));
    }

    /// <summary>
    /// DT-200 (a): o terreno escurece em volta do objeto (os vértices da grade embaixo e ao lado da caixa), longe dele
    /// fica igual; a tabela do C tem a sala, os objetos achados e a assinatura da mesma conta do mundo.c, a amostra é o
    /// vértice mais escuro e a cor esperada é a do terreno vezes o fator, como o jogo calcula.
    /// </summary>
    [Fact]
    public void OTerrenoEscureceEmVoltaDosObjetosDaVersaoDaSala()
    {
        // um terreno plano de 8 x 8 m (9 x 9 vértices, 1 m entre eles), cinza claro; a parede vermelha em pé no meio
        int lado = 9;
        var terreno = new Ps2TerrenoDados(lado, 8f, new float[lado * lado], Enumerable.Repeat(new Vector3(0.8f, 0.8f, 0.8f), lado * lado).ToArray(), "teste");
        var sala = new List<Ps2Colocacao> { new("ilha", "parede", 0.06f, 0, 0, 0, 1) };
        var par = new OclusaoParametros(1f, 64, 1f, 0.6f);
        byte[] f = Ps2Oclusao.CalcularTerreno(sala, Modelos, par, terreno)!;
        Assert.NotNull(f);
        int V(int i, int k) => (k * lado + i) * 3;
        // o vértice (4, 4) é o (0, 0) do mundo, encostado na parede: escuro e avermelhado; o (0, 0) é o canto, a 4 m: igual
        Assert.True(f[V(4, 4)] < 128 && f[V(4, 4) + 1] < f[V(4, 4)], $"no pé da parede: {f[V(4, 4)]},{f[V(4, 4) + 1]},{f[V(4, 4) + 2]}");
        Assert.Equal((128, 128, 128), (f[V(0, 0)], f[V(0, 0) + 1], f[V(0, 0) + 2]));
        // a versão vai para a tabela do terreno com a assinatura do objeto achado na tabela dos objetos
        List<Ps2OclusaoObjeto> tabela = Ps2Oclusao.Calcular(sala, Modelos, par);
        var versoes = sala.GroupBy(x => (x.Sala, x.Marcas)).ToList();
        Ps2OclusaoTerreno t = Assert.Single(Ps2Oclusao.TerrenoDasVersoes(versoes, tabela, Modelos, par, terreno));
        Assert.Equal(("ilha", 1, Ps2Oclusao.Assinatura([0]), lado * lado), (t.Sala, t.Objetos, t.Assinatura, t.Verts));
        Assert.True(t.Escurecidos > 0);
        int menor = Enumerable.Range(0, lado * lado).Min(k => f[k * 3] + f[k * 3 + 1] + f[k * 3 + 2]);
        Assert.Equal(menor, t.Fatores[t.Amostra * 3] + t.Fatores[t.Amostra * 3 + 1] + t.Fatores[t.Amostra * 3 + 2]);
        Assert.Equal(Ps2Oclusao.CorInteira(0.8f, t.Fatores[t.Amostra * 3]), t.Esperado[0]);
        Assert.True(t.Esperado[1] < (int)(0.8f * 128f), "a cor esperada é mais escura que a do terreno");
        // a mesma versão duas vezes (as marcas não mudaram os objetos) entra uma vez só
        var dobro = sala.Concat(sala.Select(x => x with { Marcas = "6" })).GroupBy(x => (x.Sala, x.Marcas)).ToList();
        Assert.Single(Ps2Oclusao.TerrenoDasVersoes(dobro, tabela, Modelos, par, terreno));
        // o C: a tabela com as corridas e a amostra
        string c = Ps2Oclusao.CTerreno([t]);
        Assert.Contains($"{{ \"ilha\", 1, {Ps2Oclusao.Assinatura([0])}u, 81, ", c, StringComparison.Ordinal);
        Assert.Contains($", s_aot0, {t.Amostra}, {{ {t.Esperado[0]}, {t.Esperado[1]}, {t.Esperado[2]} }} }}", c, StringComparison.Ordinal);
        Assert.Contains("const int g_OclusoesTerrIaCount = 1;", c, StringComparison.Ordinal);
        Assert.Contains("const int g_OclusoesTerrIaCount = 0;", Ps2Oclusao.CTerreno([]), StringComparison.Ordinal);
        Assert.Equal(f, Ps2Oclusao.DasCorridas(Ps2Oclusao.Corridas(f, lado * lado), lado * lado));
    }

    /// <summary>A assinatura da versão é a soma de (índice + 1) x 2654435761 em 32 bits (a do mundo.c): sem ordem.</summary>
    [Fact]
    public void AAssinaturaDaVersaoEAContaDoMundoC()
    {
        Assert.Equal(2654435761u, Ps2Oclusao.Assinatura([0]));
        Assert.Equal(unchecked(2654435761u * 3u), Ps2Oclusao.Assinatura([0, 1]));
        Assert.Equal(Ps2Oclusao.Assinatura([4, 1, 7]), Ps2Oclusao.Assinatura([7, 4, 1]));
        Assert.NotEqual(Ps2Oclusao.Assinatura([0, 1]), Ps2Oclusao.Assinatura([2]) + 1);
        // o mundo.c faz a mesma conta, e o terreno_ia.h tem os campos na ordem da tabela
        string mundo = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "mundo.c"));
        Assert.Contains("s_ao_assin += (unsigned int)(ao - g_OclusoesIa + 1) * 2654435761u;", mundo, StringComparison.Ordinal);
        string h = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "terreno_ia.h"));
        int a = h.IndexOf("const char *sala;", StringComparison.Ordinal), b = h.IndexOf("int objetos;", StringComparison.Ordinal),
            c = h.IndexOf("unsigned int assinatura;", StringComparison.Ordinal), d = h.IndexOf("unsigned char esperado[3];", StringComparison.Ordinal);
        Assert.True(a > 0 && a < b && b < c && c < d);
        // o Achar daqui é o do mundo.c: 1 cm sim, 5 cm não, outra sala não, outro número de vértices não
        var t = new List<Ps2OclusaoObjeto> { new(new Ps2Colocacao("casa", "mesa", 1, 0, 2, 0.5f, 1), 6, new byte[18]) };
        Assert.Equal(0, Ps2Oclusao.Achar(t, new Ps2Colocacao("casa", "mesa", 1.005f, 0, 2, 0.5f, 1), 6));
        Assert.Equal(-1, Ps2Oclusao.Achar(t, new Ps2Colocacao("casa", "mesa", 1.05f, 0, 2, 0.5f, 1), 6));
        Assert.Equal(-1, Ps2Oclusao.Achar(t, new Ps2Colocacao("porao", "mesa", 1, 0, 2, 0.5f, 1), 6));
        Assert.Equal(-1, Ps2Oclusao.Achar(t, new Ps2Colocacao("casa", "mesa", 1, 0, 2, 0.5f, 1), 9));
    }

    /// <summary>
    /// DT-200 (a), o build: o terreno_ia.c leva a tabela do terreno quando o terreno_ia.h do projeto a declara (a engine
    /// de agora) e o projeto tem terreno; a engine antiga (sem a declaração) fica sem ela.
    /// </summary>
    [Fact]
    public void OTerrenoIaCLevaATabelaDaOclusaoDoTerreno()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ps2aot_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "src"));
            Ps2Terreno.MorroDeTeste(Path.Combine(dir, "assets", "terreno", "altura.png"));
            Ps2Projeto.Salvar(dir, new Ps2ProjetoInfo { TerrenoTamanho = 32, TerrenoAltura = 4, TerrenoLado = 33 });
            string tabela = Ps2Oclusao.CTerreno([]).Replace("Count = 0", "Count = 0 /* a tabela */", StringComparison.Ordinal);
            // a engine antiga (o terreno_ia.h sem a tabela): o terreno_ia.c sem ela
            File.WriteAllText(Path.Combine(dir, "src", "terreno_ia.h"), "extern const int g_TerrLado;\n");
            Assert.Equal(32 * 32 * 2, Ps2Terreno.Gerar(dir, [], tabela));
            Assert.DoesNotContain("g_OclusoesTerrIa", File.ReadAllText(Path.Combine(dir, "src", "terreno_ia.c")), StringComparison.Ordinal);
            // a de agora
            File.Copy(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "terreno_ia.h"), Path.Combine(dir, "src", "terreno_ia.h"), true);
            Ps2Terreno.Gerar(dir, [], tabela);
            Assert.Contains("/* a tabela */", File.ReadAllText(Path.Combine(dir, "src", "terreno_ia.c")), StringComparison.Ordinal);
            // sem a tabela dada (o build sem a oclusão): a tabela vazia, para o símbolo existir
            Ps2Terreno.Gerar(dir, []);
            Assert.Contains("const int g_OclusoesTerrIaCount = 0;", File.ReadAllText(Path.Combine(dir, "src", "terreno_ia.c")), StringComparison.Ordinal);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    private static readonly System.Text.Json.JsonSerializerOptions Camel = new() { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase };

    [Fact]
    public void AOpcaoDoProjetoComecaDesligadaEVaiNoJson()
    {
        var info = new Ps2ProjetoInfo();
        Assert.False(info.Oclusao.Ligada);
        string json = System.Text.Json.JsonSerializer.Serialize(info, Camel);
        Assert.Contains("\"oclusao\":{\"ligada\":false", json);
    }
}
