using System.Diagnostics;
using System.Numerics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A cena do PS2 (itens 49a e 49b): o editor grava o cena.json, ele vira a cena_sala com o ps2.objeto e o ps2.porta, e o
/// vértice posto no viewport do Studio cai no mesmo lugar que a conta da engine (mundo.c, MontarObjetos) calcula.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2CenaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2cena_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2CenaTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    /// <summary>Um objeto com um canto que não é simétrico (para pegar um sinal trocado), nos eixos do Studio (Y para baixo).</summary>
    private static SceneMesh Peca()
    {
        var m = new SceneMesh { Name = "Peca" };
        m.Positions.AddRange([new Vector3(0.3f, -0.7f, 0.1f), new Vector3(-0.2f, 0, 0.4f), new Vector3(0.1f, 0, -0.5f), new Vector3(0, -0.2f, 0)]);
        m.Triangles.Add(new MeshTriangle(0, 1, 2, 200, 50, 50));
        m.Triangles.Add(new MeshTriangle(0, 2, 3, 50, 200, 50));
        return m;
    }

    private static readonly string[] EventosEsperados = ["ENTRAR porta_rangeu 0", "FICAR 4", "FICAR 8", "SAIR 10", "FIM"];

    [Fact]
    public void EventTriggerGivesOneEnterTheStayRhythmAndOneExit()
    {
        // P34: o volume genérico do roteiro: um caminho que entra, fica 10 quadros e sai dá 1 entrar, o ficar a cada 4
        // quadros (2 vezes) e 1 sair; a 2ª passada com a marca não chama mais nada
        var salas = new List<SalaCena>
        {
            new()
            {
                Nome = "hall",
                Gatilhos = [new GatilhoCena { Acao = "evento", Valor = "porta_rangeu", X = 0, Y = 0, Z = 5, L = 2, A = 2, P = 2, Cada = 4, Marca = 77 }],
            },
        };
        Assert.Empty(Ps2Cena.Validar(salas, []).Erros);
        Assert.NotEmpty(Ps2Cena.Validar([new SalaCena { Nome = "x", Gatilhos = [new GatilhoCena { Acao = "evento", Valor = "com espaço" }] }], []).Erros);
        string lua = Ps2Cena.Lua(salas, []); // (com gatilho, ele já traz o quadro da cena)
        Assert.Contains("cada = 4", lua, StringComparison.Ordinal);
        string luaPc = Path.Combine(Raiz.Repo(), "tools", "ps2", "lua_pc", OperatingSystem.IsWindows() ? "lua.exe" : "lua");
        Assert.True(File.Exists(luaPc), "falta o Lua do PC (sh tools/ps2_setup/lua_pc.sh)");
        string arq = Path.Combine(_dir, "evento.lua");
        File.WriteAllText(arq,
            "local pz, marcas = 0, {}\n" +
            "ps2 = setmetatable({}, { __index = function(_, k) return function() end end })\n" +
            "function ps2.jogador() return 0, 0.5, pz end\n" +
            "function ps2.marca(m, v) if v ~= nil then marcas[m] = v end return marcas[m] or false end\n" +
            "function ps2.inventario_qtd() return 0 end\n" +
            lua +
            "ps2.ao_entrar('porta_rangeu', function(n, q) print('ENTRAR ' .. n .. ' ' .. q) end)\n" +
            "ps2.ao_ficar('porta_rangeu', function(n, q) print('FICAR ' .. q) end)\n" +
            "ps2.ao_sair('porta_rangeu', function(n, q) print('SAIR ' .. q) end)\n" +
            "cena_sala('hall')\n" +
            "local caminho = {}\n" +
            "for _ = 1, 3 do caminho[#caminho + 1] = 0 end\n" +
            "for _ = 1, 11 do caminho[#caminho + 1] = 5 end\n" +
            "for _ = 1, 3 do caminho[#caminho + 1] = 9 end\n" +
            "for _ = 1, 5 do caminho[#caminho + 1] = 5 end\n" +
            "for i, z in ipairs(caminho) do pz = z quadro(i) end\n" +
            "print('FIM')\n");
        var psi = new ProcessStartInfo(luaPc, [arq]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
                                         StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8 };
        using Process p = Process.Start(psi)!;
        string saida = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit(30000);
        Assert.True(p.ExitCode == 0, saida);
        string[] linhas = saida.Replace("\r", "", StringComparison.Ordinal).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(EventosEsperados, linhas);
    }

    [Fact]
    public void LuaPlacesObjectsAndDoorsAndValidatorRefusesWhatTheEngineWould()
    {
        var salas = new List<SalaCena>
        {
            new()
            {
                Nome = "hall",
                Objetos = [new ObjetoCena { Modelo = "mesa", X = 1, Y = 0, Z = 3 }, new ObjetoCena { Modelo = "tapete", X = 0, Y = 0.01f, Z = 2, Giro = 1.5708f, Escala = 1.5f, Colide = false }],
                Portas = [new PortaCena { Min = [4, 0, -1], Max = [5, 2, 1], Destino = "porao", X = 0, Y = 0, Z = 10, Giro = 3.14f, Marca = 120 }],
            },
            new() { Nome = "porao" },
        };
        string[] modelos = ["mesa", "tapete"];
        Assert.Empty(Ps2Cena.Validar(salas, modelos).Erros);
        string lua = Ps2Cena.Lua(salas, modelos);
        Assert.Contains("function cena_sala(sala)", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.objeto(\"mesa\", 1, 0, 3)", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.objeto(\"tapete\", 0, 0.01, 2, 1.571, 1.5, false)", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.porta(4, 0, -1, 5, 2, 1, \"porao\", 0, 0, 10, 3.14, 120)", lua, StringComparison.Ordinal);
        Assert.Contains("elseif sala == \"porao\" then", lua, StringComparison.Ordinal);
        // HE2 etapa 3: o porão sem objetos não pede nada; com objetos, o que colide vem antes da decoração
        Assert.DoesNotContain("ps2.sala_vizinha", lua, StringComparison.Ordinal);
        salas[1].Objetos = [new ObjetoCena { Modelo = "tapete", Colide = false }, new ObjetoCena { Modelo = "mesa" }];
        salas[1].Portas = [new PortaCena { Min = [0, 0, 0], Max = [1, 2, 1], Destino = "hall" }];
        Assert.Equal(["mesa", "tapete"], Ps2Cena.Vizinhos(salas[0], salas));
        lua = Ps2Cena.Lua(salas, modelos);
        Assert.Contains("ps2.sala_vizinha({ \"mesa\", \"tapete\" }, \"porao\")", lua, StringComparison.Ordinal);
        // o que a engine recusaria: o objeto que não existe, a caixa virada, a sala repetida, a escala 0
        var ruins = new List<SalaCena>
        {
            new() { Nome = "a", Objetos = [new ObjetoCena { Modelo = "nao_existe" }, new ObjetoCena { Modelo = "mesa", Escala = 0 }],
                    Portas = [new PortaCena { Min = [1, 0, 0], Max = [0, 2, 1], Destino = "a" }] },
            new() { Nome = "a" },
        };
        var (erros, _) = Ps2Cena.Validar(ruins, modelos);
        Assert.Contains(erros, e => e.Contains("nao_existe", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("escala", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("virada", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("duas vezes", StringComparison.Ordinal));
        var problemas = new List<string>();
        Assert.Equal("", Ps2Cena.Lua(ruins, modelos, problemas));
        Assert.NotEmpty(problemas);
    }

    /// <summary>A conta da prévia é a mesma do luz_assada.c: os 5 casos do LUZASSADATEST da engine, com os mesmos números.</summary>
    [Fact]
    public void BakedLightPreviewMatchesTheEngineTestCases()
    {
        var lamp = new List<LampadaPs2> { new(new Vector3(0, 2, 0), Vector3.One, 4, true) };
        var amb = new Vector3(0.25f);
        var parede = new List<(Vector3, Vector3)> { (new Vector3(1.4f, 0.5f, -1), new Vector3(1.6f, 1.5f, 1)) };
        float L(Vector3 p, Vector3 n, List<LampadaPs2> l) => Ps2LuzAssada.Luz(p, n, l, amb, parede, -1).X;
        Assert.Equal(0.5f, L(Vector3.Zero, Vector3.UnitY, lamp), 4);                 // embaixo da lâmpada
        Assert.Equal(0.25f, L(Vector3.Zero, -Vector3.UnitY, lamp), 4);               // de costas
        Assert.Equal(0.25f, L(new Vector3(3, 0, 0), Vector3.UnitY, lamp), 4);        // atrás da parede (na sombra)
        Assert.Equal(0.25f, L(new Vector3(10, 0, 0), Vector3.UnitY, lamp), 4);       // longe
        Assert.Equal(2.0f, Ps2LuzAssada.Pintar(new Vector3(2), new Vector3(L(new Vector3(0, 1.9f, 0), Vector3.UnitY, lamp))).X, 4); // o teto
        var semSombra = new List<LampadaPs2> { lamp[0] with { Sombra = false } };
        float d = MathF.Sqrt(13), a = 1 - d / 4;
        Assert.Equal(0.25f + a * a * (2 / d), L(new Vector3(3, 0, 0), Vector3.UnitY, semSombra), 4);
        string c = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "luz_assada.c"));
        Assert.Contains("float a = 1.0f - d / l->alcance, f = a * a * nl;", c, StringComparison.Ordinal);
        Assert.Contains("pos[i][0] + nrm[i][0] * 0.02f", c, StringComparison.Ordinal);
    }

    /// <summary>F55: a sonda do Core dá os números do SONDATEST da engine (a lâmpada vermelha, a parede em x = -3).</summary>
    [Fact]
    public void LightProbeMatchesTheEngineTest()
    {
        var lamp = new List<LampadaPs2> { new(new Vector3(0, 2.5f, 0), new Vector3(1, 0, 0), 5, true) };
        var parede = new List<(Vector3, Vector3)> { (new Vector3(-3.2f, 0, -4), new Vector3(-2.8f, 5, 4)) };
        Vector3 s = Ps2LuzAssada.Sonda(new Vector3(-1, -2.5f + 10f / 3f, -1), lamp, parede);
        Assert.Equal(0.3168f, s.X, 4);                                                   // a sonda do SONDATEST
        Assert.Equal(0f, s.Y + s.Z);
        Assert.Equal(0f, Ps2LuzAssada.Sonda(new Vector3(-4, 1, 0), lamp, parede).X);     // atrás da parede
        Assert.True(Ps2LuzAssada.Sonda(new Vector3(4, 1, 0), lamp, parede).X > 0);       // do outro lado
        Assert.Equal(0f, Ps2LuzAssada.Sonda(new Vector3(9, 1, 0), lamp, parede).X);      // fora do alcance
        string c = File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "luz_assada.c"));
        Assert.Contains("for (int e = 0; e < 3; e++) cor[e] += l->cor[e] * a * a;", c, StringComparison.Ordinal);
    }

    /// <summary>F54: o lightmap do chão (2 triângulos de 8 x 8 m): a lâmpada acende o canto dela, a parede apaga o de
    /// trás, o S/T cai dentro da textura e a tabela em C leva os texels e o S/T.</summary>
    [Fact]
    public void LightmapBakesLightAndShadowPerTexelTest()
    {
        Vector3[] w = [new(-4, 0, -4), new(-4, 0, 4), new(4, 0, -4), new(4, 0, 4), new(4, 0, -4), new(-4, 0, 4)];
        var lamp = new List<LampadaPs2> { new(new Vector3(2, 2, 2), Vector3.One, 6, true) };
        var parede = new List<(Vector3, Vector3)> { (new Vector3(-1, 0, -4.5f), new Vector3(-0.6f, 3, 4.5f)) };
        Ps2LuzMapa.Mapa? m = Ps2LuzMapa.Assar(w, lamp, Vector3.Zero, parede, -1);
        Assert.NotNull(m);
        Assert.True(m.Lado is >= Ps2LuzMapa.LadoMin and <= Ps2LuzMapa.LadoMax && (m.Lado & (m.Lado - 1)) == 0);
        Assert.Equal(m.Lado * m.Lado, m.Texels.Length);
        Assert.Equal(w.Length * 2, m.St.Length);
        Assert.All(m.St, s => Assert.InRange(s, 0f, 1f));
        byte Texel(int v) => m.Texels[(int)(m.St[v * 2 + 1] * m.Lado) * m.Lado + (int)(m.St[v * 2] * m.Lado)];
        Assert.Equal(0, Texel(0));               // (-4, 0, -4): atrás da parede, sem ambiente
        Assert.True(Texel(3) > 5);               // (4, 0, 4): a 3,5 m da lâmpada (0,42² x n.l 0,58 = 13 de 128)
        int perto = Ps2LuzMapa.Valor(Ps2LuzAssada.Luz(new Vector3(4, 0, 4), Vector3.UnitY, lamp, Vector3.Zero, parede, -1));
        Assert.InRange(Texel(3), perto - 12, perto + 12); // o texel do canto (meio texel para dentro)
        var obj = new Ps2OclusaoObjeto(new Ps2Colocacao("sala", "chao", 0, 0, 0, 0, 1), 6, new byte[18], new byte[18], 7u, m);
        string c = Ps2Oclusao.C([obj], comLuz: true, comMapa: true);
        Assert.Contains($"static const unsigned char s_lmt0[{m.Lado * m.Lado}]", c, StringComparison.Ordinal);
        Assert.Contains($", 7u, s_luz0, {m.Lado}, s_lmt0, s_lms0 }}", c, StringComparison.Ordinal);
        Assert.DoesNotContain("s_lmt0", Ps2Oclusao.C([obj], comLuz: true), StringComparison.Ordinal);
    }

    [Fact]
    public void EngineCallsTheSceneBeforeTheGameScriptAndTheLuaApiExists()
    {
        string src = Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src");
        string main = File.ReadAllText(Path.Combine(src, "main.c"));
        Assert.True(main.IndexOf("Script_CenaSala(nome)", StringComparison.Ordinal) < main.IndexOf("Script_EntrarSala(nome)", StringComparison.Ordinal));
        string script = File.ReadAllText(Path.Combine(src, "script.c"));
        foreach (string f in new[] { "\"objeto\"", "\"objeto_mover\"", "\"objeto_esconder\"", "\"objetos_limpar\"", "\"modelos\"", "\"cena_sala\"" })
            Assert.Contains(f, script, StringComparison.Ordinal);
        Assert.Equal(Ps2Cena.PortasPorSala, int.Parse(System.Text.RegularExpressions.Regex.Match(File.ReadAllText(Path.Combine(src, "sala.h")), @"#define SALA_PORTAS (\d+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
    }

    [AvaloniaFact]
    public void EditorPlacesMovesTurnsAndSavesAndTheVertexLandsWhereTheEngineDrawsIt()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoCena");
        Ps2Modelagem.CriarAsset(p, "Peca", Peca(), new OrigemAsset { Fonte = "teste", Licenca = "do autor" });
        var w = new Ps2Window(p, _f) { Width = 1280, Height = 800 };
        w.Show();
        var painel = w.GetLogicalDescendants().OfType<Ps2CenaPanel>().First();
        var vm = (Ps2CenaViewModel)painel.DataContext!;
        Assert.Equal(["Peca"], vm.Modelos);
        vm.NovaSalaCommand.Execute(null);
        vm.NomeSala = "hall";
        vm.RenomearSalaCommand.Execute(null);
        Assert.Equal(("hall", 0, "hall"), (vm.Salas[0], vm.SalaIndex, vm.NomeSala));
        vm.PorModeloCommand.Execute(null);
        SceneObject o = Assert.Single(vm.Documento.Objects);
        // no viewport (eixos do Studio): 1 m para a direita, 0,5 m para cima (Y negativo), 2 m para a frente, girado 90 graus e dobrado
        o.Position = new Vector3(1, -0.5f, 2);
        o.RotationDegrees = new Vector3(0, 90, 0);
        o.Scale = new Vector3(2);
        vm.Documento.DuplicateSelected();
        vm.TrocarColisaoCommand.Execute(null); // a cópia deixa o jogador passar
        // o orçamento da sala (item 49e): as 2 cópias da peça (2 triângulos = 6 vértices cada)
        Assert.Contains("vértices dos objetos: 12 de 30.000", vm.Orcamento.Replace(" ", " ", StringComparison.Ordinal).Replace(",", ".", StringComparison.Ordinal), StringComparison.Ordinal);
        vm.NovaPortaCommand.Execute(null);
        vm.PortaDestino = "porao";
        vm.PortaMarca = 7;
        // a lâmpada perto da peça: a prévia acende o vértice de perto e deixa o de longe na penumbra
        vm.NovaLuzCommand.Execute(null);
        vm.LuzX = 1;
        vm.LuzY = 1.5;
        vm.LuzZ = 2;
        vm.LuzAlcance = 3;
        Assert.True(vm.UsaPreviaLuz);
        var item = new Ps1Engine.Studio.ViewportItem(o.Mesh, vm.Documento.WorldMatrix(o), Id: o.Id);
        var cinza = Avalonia.Media.Color.FromRgb(128, 128, 128);
        Vector3 perto = new(1, -1.2f, 2), longe = new(30, 0, 30);
        // (o lado de fora da face sai da malha, pela maioria das faces, como na engine: um dos dois lados acende)
        var cA = vm.LuzVertice(item, -Vector3.UnitY, perto, cinza);
        var cB = vm.LuzVertice(item, Vector3.UnitY, perto, cinza);
        var cPerto = cA.R >= cB.R ? cA : cB;
        var cLonge = vm.LuzVertice(item, -Vector3.UnitY, longe, cinza);
        Assert.True(cPerto.R > cLonge.R, $"perto {cPerto} x longe {cLonge}");
        Assert.InRange(cLonge.R, (byte)31, (byte)33); // longe: só a penumbra, 128 x 0,25 = 32
        w.FindControl<TabItem>("AbaMundo")!.IsSelected = true; // a 🏠 Cena fica no 🗺 Mundo (as 6 abas de 2026-10-16)
        var aba = w.GetLogicalDescendants().OfType<TabItem>().First(t => Equals(t.Header, "🏠 Cena"));
        aba.IsSelected = true;
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "ps2_cena.png"));
        vm.SalvarCommand.Execute(null);
        Assert.StartsWith("✔", vm.Status, StringComparison.Ordinal);
        SalaCena s = Assert.Single(Ps2Cena.Ler(p));
        Assert.Equal("hall", s.Nome);
        Assert.Equal(2, s.Objetos.Count);
        ObjetoCena oc = s.Objetos[0];
        Assert.Equal(("Peca", 1f, 0.5f, 2f, 2f, true), (oc.Modelo, oc.X, oc.Y, oc.Z, oc.Escala, oc.Colide));
        Assert.Equal(MathF.PI / 2, oc.Giro, 4);
        Assert.False(s.Objetos[1].Colide);
        Assert.Equal(("porao", 7), (s.Portas[0].Destino, s.Portas[0].Marca));
        // o vértice 0 da peça: onde o viewport do Studio desenha (com o Y trocado de sinal) e onde a engine põe
        // (a malha do PS2 do Ps2Projeto.MalhaDoObjeto, girada x' = x cos + z sen, z' = -x sen + z cos, escalada e levada)
        Vector3 studio = Vector3.Transform(Peca().Positions[0], vm.Documento.WorldMatrix(o));
        var noJogo = new Vector3(studio.X, -studio.Y, studio.Z);
        var ia = new List<string>();
        var malha = Ps2Projeto.ColetarModelos(p, ia).Single().Malha;
        Vector3 v = malha.Pos[0] * oc.Escala;
        float c = MathF.Cos(oc.Giro), sn = MathF.Sin(oc.Giro);
        var engine = new Vector3(v.X * c + v.Z * sn + oc.X, v.Y + oc.Y, -v.X * sn + v.Z * c + oc.Z);
        Assert.True(Vector3.Distance(noJogo, engine) < 0.001f, $"studio {noJogo} x engine {engine}");
        // abrir de novo: a sala volta igual no viewport
        var vm2 = new Ps2CenaViewModel(p);
        SceneObject o2 = vm2.Documento.Objects[0];
        Assert.Equal(new Vector3(1, -0.5f, 2), o2.Position);
        Assert.Equal(90f, o2.RotationDegrees.Y, 3);
        // o script do jogo leva a cena
        var problemas = new List<string>();
        Ps2Projeto.GerarScript(p, problemas);
        string c2 = File.ReadAllText(Path.Combine(p, "src", "script_jogo.c"));
        byte[] bytes = [.. System.Text.RegularExpressions.Regex.Match(c2, @"\{(?<b>[0-9,]+)\}").Groups["b"].Value.Split(',').Select(byte.Parse)];
        string lua = System.Text.Encoding.UTF8.GetString(bytes, 0, bytes.Length - 1);
        Assert.Contains("ps2.objeto(\"Peca\", 1, 0.5, 2, 1.571, 2)", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.porta(-0.5, 0, 4, 0.5, 2, 4.5, \"porao\", 0, 0, 0, 0, 7)", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.luz_assada_ambiente(0.25, 0.25, 0.25)", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.luz_assada(1, 1.5, 2, 1, 0.9, 0.75, 3, true)", lua, StringComparison.Ordinal);
        w.Close();
    }
}
