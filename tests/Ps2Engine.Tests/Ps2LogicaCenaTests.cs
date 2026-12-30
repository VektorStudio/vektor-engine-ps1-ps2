using System.Diagnostics;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A lógica sem código da cena do PS2 (07/11/2026): os itens no chão, os gatilhos de área e as portas com chave. O Lua
/// gerado roda no Lua do PC (o mesmo do jogo) com uma imitação da API ps2: o jogador anda, pega o item com o X, a porta
/// destranca pela chave e o gatilho acontece uma vez só; o quadro do jogo continua a ser chamado.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2LogicaCenaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2logica_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2LogicaCenaTests() => Directory.CreateDirectory(_dir);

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

    private static List<SalaCena> Salas() =>
    [
        new()
        {
            Nome = "hall",
            Objetos = [new ObjetoCena { Modelo = "mesa", X = 0, Z = 0 }],
            Itens = [new ItemCena { Modelo = "chave", X = 2, Y = 0, Z = 0, Item = 5, Marca = 1001, Raio = 1, Mensagem = "Pegou a chave." }],
            Portas = [new PortaCena { Min = [4, 0, -1], Max = [5, 2, 1], Destino = "porao", Marca = 1002, Chave = 5, GastaChave = true, MensagemTrancada = "Trancada.", MensagemAbriu = "Abriu." }],
            Gatilhos = [new GatilhoCena { X = 0, Y = 0, Z = 5, L = 2, A = 2, P = 2, Acao = "mensagem", Valor = "Um barulho.", Marca = 1003 }],
        },
        new() { Nome = "porao" },
    ];

    [Fact]
    public void LuaHasTheItemsTriggersAndKeyedDoorsAndTheValidatorRefusesBadOnes()
    {
        string[] modelos = ["mesa", "chave"];
        List<SalaCena> salas = Salas();
        Assert.Empty(Ps2Cena.Validar(salas, modelos).Erros);
        string lua = Ps2Cena.Lua(salas, modelos);
        Assert.Contains("cena_vivos = {}", lua, StringComparison.Ordinal);
        Assert.Contains("if not ps2.marca(1001) then", lua, StringComparison.Ordinal);
        Assert.Contains("t = \"porta\"", lua, StringComparison.Ordinal);
        Assert.Contains("local quadro_do_jogo = quadro", lua, StringComparison.Ordinal);
        // sem lógica, nada da parte do quadro entra (o jogo antigo continua igual)
        Assert.DoesNotContain("cena_quadro", Ps2Cena.Lua([new SalaCena { Nome = "a" }], modelos), StringComparison.Ordinal);

        var ruins = new List<SalaCena>
        {
            new()
            {
                Nome = "a",
                Itens = [new ItemCena { Modelo = "nao_existe", Marca = 0, Botao = "l3" }],
                Gatilhos = [new GatilhoCena { Acao = "explodir", Valor = "x" }, new GatilhoCena { Acao = "marca", Valor = "abc" }, new GatilhoCena { Acao = "video", Valor = "nome comprido demais" }],
                Portas = [new PortaCena { Min = [0, 0, 0], Max = [1, 2, 1], Destino = "a", Chave = 3 }],
            },
        };
        var (erros, _) = Ps2Cena.Validar(ruins, modelos);
        Assert.Contains(erros, e => e.Contains("nao_existe", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("precisa de uma marca", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("o botão \"l3\"", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("a ação não existe", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("o número da marca", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("até 8 letras", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("tem chave mas não tem marca", StringComparison.Ordinal));
    }

    /// <summary>O roteiro roda no Lua do PC: a mesma lógica que o jogo roda a cada quadro.</summary>
    [Fact]
    public void TheGeneratedLogicRunsInRealLua()
    {
        string luaExe = Path.Combine(Raiz.Repo(), "tools", "ps2", "lua_pc", OperatingSystem.IsWindows() ? "lua.exe" : "lua");
        Assert.True(File.Exists(luaExe), "falta o Lua do PC (sh tools/ps2_setup/lua_pc.sh)");
        const string imitacao = """
            local marcas, inv, log = {}, {}, {}
            local jx, jy, jz, apertado = 0, 0, 0, false
            local escondidos, avisos = {}, {}
            ps2 = {
              texto = function(l, x, y, t) avisos[#avisos + 1] = l .. ":" .. t end,
              marca = function(n, v) if v ~= nil then marcas[n] = v end return marcas[n] == true end,
              objeto = function() return 7 end,
              objeto_esconder = function(id) escondidos[#escondidos + 1] = id end,
              jogador = function() return jx, jy, jz, true end,
              botao = function(b) return b == "x" and apertado end,
              inventario_adicionar = function(i, q) inv[i] = (inv[i] or 0) + q return true end,
              inventario_remover = function(i, q) inv[i] = (inv[i] or 0) - q return q end,
              inventario_qtd = function(i) return inv[i] or 0 end,
              legenda = function(t) log[#log + 1] = t end,
              porta = function() return true end,
              som_id = function() return nil end, som = function() end,
              video = function() end, ir_para = function() end,
            }
            quadros_do_jogo = 0
            function quadro(n) quadros_do_jogo = quadros_do_jogo + 1 end
            """;
        const string roteiro = """
            cena_sala("hall")
            local function passo(x, z, x_apertado) jx, jz = x, z apertado = x_apertado quadro(1) end
            passo(4.5, 0, false)          -- bate na porta sem a chave
            passo(0, 0, false)
            passo(2.3, 0, false)          -- perto do item, sem apertar: nada
            assert(ps2.inventario_qtd(5) == 0, "pegou sem apertar")
            passo(2.3, 0, true)           -- aperta o X
            assert(ps2.inventario_qtd(5) == 1, "não pegou o item")
            assert(escondidos[1] == 7, "o objeto do item não sumiu")
            passo(4.5, 0, false)          -- entra na porta com a chave: a marca liga, a chave some
            assert(ps2.marca(1002), "a porta não destrancou")
            assert(ps2.inventario_qtd(5) == 0, "a chave não sumiu")
            passo(0, 5, false) passo(0, 0, false) passo(0, 5, false)   -- o gatilho duas vezes: uma mensagem só
            cena_sala("hall")             -- reentrar: o item pego não volta
            for _, v in ipairs(cena_vivos) do assert(v.t ~= "item", "o item voltou") end
            print("LOG=" .. table.concat(log, "|"))
            print("QUADROS=" .. quadros_do_jogo)
            print("AVISOS=" .. table.concat(avisos, "|"))
            """;
        string cena = Ps2Cena.Lua(Salas(), ["mesa", "chave"]);
        // a imitação e o roteiro dividem os locais (marcas, inv, log, jx...) por estarem no mesmo trecho
        string arquivo = Path.Combine(_dir, "teste.lua");
        File.WriteAllText(arquivo, imitacao + "\n" + cena + "\n" + roteiro);
        var psi = new ProcessStartInfo(luaExe, $"\"{arquivo}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using Process p = Process.Start(psi)!;
        string saida = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        Assert.True(p.WaitForExit(20000));
        Assert.True(p.ExitCode == 0, saida);
        Assert.Contains("LOG=Trancada.|Pegou a chave.|Abriu.|Um barulho.", saida, StringComparison.Ordinal);
        Assert.Contains("QUADROS=8", saida, StringComparison.Ordinal);
        // 07/11: o aviso aparece perto do item e some depois de pegar (a linha 6 do HUD)
        Assert.Contains("AVISOS=6:X  PEGAR|6:", saida, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void TheEditorMakesItemsTriggersAndKeyedDoorsAndSavesThem()
    {
        File.WriteAllText(Path.Combine(_dir, Ps2Cena.Arquivo), "[]");
        var vm = new Ps2CenaViewModel(_dir);
        vm.NovaSalaCommand.Execute(null);
        vm.NovaSalaCommand.Execute(null);
        vm.SalaIndex = 0;
        vm.NovoItemCommand.Execute(null);
        Assert.Equal(0, vm.ItemIndex);
        Assert.Equal(1000, (int)vm.ItemMarca);
        vm.ItemX = 3;
        vm.ItemMensagem = "Pegou.";
        vm.NovaPortaCommand.Execute(null);
        vm.TrancarComChaveCommand.Execute(null);
        Assert.Equal(1001, (int)vm.PortaMarca);
        Assert.Equal(1, (int)vm.PortaChave);
        vm.NovoGatilhoCommand.Execute(null);
        vm.GatAcao = "som";
        vm.GatValor = "sons/porta";
        Assert.Contains(vm.Gatilhos, g => g.Contains("som", StringComparison.Ordinal));
        Assert.Contains(vm.CaixasLogica(), c => c.Rotulo.StartsWith('⚡'));
        vm.Salvar();
        SalaCena s = Ps2Cena.Ler(_dir)[0];
        ItemCena i = Assert.Single(s.Itens);
        Assert.Equal((3f, "Pegou.", 1000), (i.X, i.Mensagem, i.Marca));
        PortaCena porta = Assert.Single(s.Portas);
        Assert.Equal((1001, 1, "Está trancada."), (porta.Marca, porta.Chave, porta.MensagemTrancada));
        GatilhoCena g = Assert.Single(s.Gatilhos);
        Assert.Equal(("som", "sons/porta", 1002), (g.Acao, g.Valor, g.Marca));
    }

    // ---------------------------------------------------------------- M7 (o porte do PS1, 08/11/2026)

    private static List<SalaCena> SalasM7() =>
    [
        new()
        {
            Nome = "hall",
            Itens =
            [
                new ItemCena { X = 2, Z = 0, Item = 5, Marca = 1001, Raio = 1 },
                new ItemCena { X = -2, Z = 0, Item = 6, Marca = 1004, Raio = 1 },
            ],
            Portas = [new PortaCena { Min = [4, 0, -1], Max = [5, 2, 1], Destino = "porao", Marca = 1002, Folha = "porta", FolhaLugar = [4.5f, 0, 0, 0.5f], Dobradica = 1, Abre = -1 }],
            Gatilhos =
            [
                new GatilhoCena { Acao = "cadeado", X = 0, Z = -4, L = 2, A = 2, P = 2, Botao = "x", Marca = 1002, Chaves = [5, 6], GastaChaves = true, Valor = "Falta chave.", Abriu = "Abriu." },
                new GatilhoCena { Acao = "mensagem", X = 0, Z = 5, L = 2, A = 2, P = 2, Botao = "x", Valor = "Uma nota." },
            ],
        },
        new() { Nome = "porao" },
    ];

    /// <summary>
    /// O cadeado, o gatilho no botão e a folha da porta, no Lua do PC: sem as chaves o cadeado só avisa; o botão seguro não
    /// repete a ação; com as duas chaves ele abre (gasta as chaves e liga a marca da porta) e o aviso some; a nota no botão
    /// repete a cada aperto; a folha vai para o ps2.porta_modelo com a dobradiça e o lado.
    /// </summary>
    [Fact]
    public void TheLockTheButtonTriggerAndTheDoorLeafRunInRealLua()
    {
        string luaExe = Path.Combine(Raiz.Repo(), "tools", "ps2", "lua_pc", OperatingSystem.IsWindows() ? "lua.exe" : "lua");
        Assert.True(File.Exists(luaExe), "falta o Lua do PC (sh tools/ps2_setup/lua_pc.sh)");
        const string imitacao = """
            local marcas, inv, log = {}, {}, {}
            local jx, jy, jz, apertado = 0, 0, 0, false
            local avisos, folhas, objetos = {}, {}, {}
            ps2 = {
              texto = function(l, x, y, t) avisos[#avisos + 1] = t end,
              marca = function(n, v) if v ~= nil then marcas[n] = v end return marcas[n] == true end,
              objeto = function(nome, x, y, z, g, e, c) objetos[#objetos + 1] = nome .. "@" .. x .. "," .. z .. "," .. g .. "," .. tostring(c) return 7 end,
              objeto_esconder = function() end,
              porta_modelo = function(o, lado, sentido) folhas[#folhas + 1] = o .. ":" .. lado .. ":" .. sentido return true end,
              jogador = function() return jx, jy, jz, true end,
              botao = function(b) return b == "x" and apertado end,
              inventario_adicionar = function(i, q) inv[i] = (inv[i] or 0) + q return true end,
              inventario_remover = function(i, q) inv[i] = (inv[i] or 0) - q return q end,
              inventario_qtd = function(i) return inv[i] or 0 end,
              legenda = function(t) log[#log + 1] = t end,
              porta = function() return true end,
              som_id = function() return nil end, som = function() end,
              video = function() end, ir_para = function() end,
            }
            function quadro(n) end
            """;
        const string roteiro = """
            cena_sala("hall")
            local function passo(x, z, x_apertado) jx, jz = x, z apertado = x_apertado quadro(1) end
            passo(0, -4, false)                     -- no cadeado: o aviso, sem a ação
            assert(avisos[#avisos] == "X  USAR", "sem o aviso do cadeado: " .. tostring(avisos[#avisos]))
            passo(0, -4, true) passo(0, -4, true)   -- aperta e segura: uma legenda só
            passo(0, -4, false) passo(0, -4, true)  -- solta e aperta de novo: outra
            assert(not ps2.marca(1002), "abriu sem as chaves")
            passo(2, 0, true) passo(0, 0, false) passo(-2, 0, true) passo(0, 0, false)   -- pega as duas chaves
            assert(ps2.inventario_qtd(5) == 1 and ps2.inventario_qtd(6) == 1, "não pegou as chaves")
            passo(0, -4, false) passo(0, -4, true)  -- abre
            assert(ps2.marca(1002), "o cadeado não ligou a marca da porta")
            assert(ps2.inventario_qtd(5) == 0 and ps2.inventario_qtd(6) == 0, "as chaves não sumiram")
            passo(0, -4, false)
            assert(avisos[#avisos] == "", "o aviso não sumiu depois de abrir: " .. tostring(avisos[#avisos]))
            passo(0, 5, false) passo(0, 5, true) passo(0, 5, false) passo(0, 5, true)   -- a nota no botão: duas vezes
            print("LOG=" .. table.concat(log, "|"))
            print("FOLHAS=" .. table.concat(folhas, "|"))
            print("OBJETOS=" .. table.concat(objetos, "|"))
            """;
        string cena = Ps2Cena.Lua(SalasM7(), ["porta"]);
        Assert.Contains("ps2.porta_modelo(folha, 1, -1)", cena, StringComparison.Ordinal);
        string arquivo = Path.Combine(_dir, "m7.lua");
        File.WriteAllText(arquivo, imitacao + "\n" + cena + "\n" + roteiro);
        var psi = new ProcessStartInfo(luaExe, $"\"{arquivo}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using Process p = Process.Start(psi)!;
        string saida = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        Assert.True(p.WaitForExit(20000));
        Assert.True(p.ExitCode == 0, saida);
        Assert.Contains("LOG=Falta chave.|Falta chave.|Abriu.|Uma nota.|Uma nota.", saida, StringComparison.Ordinal);
        Assert.Contains("FOLHAS=7:1:-1", saida, StringComparison.Ordinal);
        // a folha sem colisão, no lugar e no giro dados
        Assert.Contains("OBJETOS=porta@4.5,0,0.5,false", saida, StringComparison.Ordinal);
    }

    [Fact]
    public void TheValidatorRefusesABadLockButtonOrLeaf()
    {
        var ruins = new List<SalaCena>
        {
            new()
            {
                Nome = "a",
                Gatilhos =
                [
                    new GatilhoCena { Acao = "cadeado", Valor = "falta", Chaves = [3, 3] },
                    new GatilhoCena { Acao = "perigo", Valor = "20 fogo", Botao = "x" },
                    new GatilhoCena { Acao = "mensagem", Valor = "oi", Botao = "l3", Aviso = "UMA PALAVRA COMPRIDA DEMAIS" },
                ],
                Portas = [new PortaCena { Min = [0, 0, 0], Max = [1, 2, 1], Destino = "a", Folha = "nao_existe", Dobradica = 0, Abre = 2 }],
            },
        };
        var (erros, _) = Ps2Cena.Validar(ruins, ["porta"]);
        Assert.Contains(erros, e => e.Contains("o cadeado abre no botão", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("precisa da marca que ele liga", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("chave repetida", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("não tem botão", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("o botão \"l3\"", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("o aviso tem até", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("\"nao_existe\" não existe", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("a dobradiça é -1", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("abre para 1 ou -1", StringComparison.Ordinal));
        Assert.Empty(Ps2Cena.Validar(SalasM7(), ["porta"]).Erros);
    }

    [AvaloniaFact]
    public void TheEditorPutsALockAndALeafOnTheDoorAndSavesThem()
    {
        File.WriteAllText(Path.Combine(_dir, Ps2Cena.Arquivo), "[]");
        var vm = new Ps2CenaViewModel(_dir);
        vm.NovaSalaCommand.Execute(null);
        vm.NovaSalaCommand.Execute(null);
        vm.SalaIndex = 0;
        vm.NovoItemCommand.Execute(null);
        vm.NovaPortaCommand.Execute(null);
        vm.NovoCadeadoCommand.Execute(null);
        Assert.True(vm.PortaMarca > 0);
        Assert.Equal("cadeado", vm.GatAcao);
        Assert.Equal("x", vm.GatBotao);
        vm.GatChaves = "1, 9";
        vm.GatGastaChaves = true;
        vm.PortaFolha = "folha";
        vm.PortaDobradicaNoFim = true;
        vm.PortaFolhaGiroGraus = 90;
        vm.Salvar();
        SalaCena s = Ps2Cena.Ler(_dir)[0];
        GatilhoCena g = Assert.Single(s.Gatilhos);
        Assert.Equal(("cadeado", "x", true), (g.Acao, g.Botao, g.GastaChaves));
        Assert.Equal([1, 9], g.Chaves);
        PortaCena porta = Assert.Single(s.Portas);
        Assert.Equal(g.Marca, porta.Marca);
        Assert.Equal(("folha", 1, 1), (porta.Folha, porta.Dobradica, porta.Abre));
        Assert.Equal(MathF.PI / 2, porta.FolhaLugar[3], 4);
        Assert.Equal([5, 6], Ps2CenaViewModel.ChavesDoTexto("5, x 6;"));
    }
}
