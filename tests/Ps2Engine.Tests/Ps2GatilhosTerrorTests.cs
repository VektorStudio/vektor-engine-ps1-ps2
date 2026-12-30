using System.Diagnostics;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// As ações "perigo" e "esconder" dos gatilhos da 🏠 Cena (07/11, o V6 do porte do PS1): o Lua gerado registra a zona de
/// perigo da sala e liga e desliga o esconder ao entrar e sair da área (rodado no Lua do PC), e o validador recusa o valor
/// do perigo que não vale.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2GatilhosTerrorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2gat_" + Guid.NewGuid().ToString("N")[..8]);

    public Ps2GatilhosTerrorTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static List<SalaCena> Salas() =>
    [
        new SalaCena
        {
            Nome = "porao",
            Gatilhos =
            [
                new GatilhoCena { X = 0, Z = 4, L = 2, A = 2, P = 2, Acao = "perigo", Valor = "20 fogo" },
                new GatilhoCena { X = 5, Z = 0, L = 2, A = 2, P = 2, Acao = "esconder" },
            ],
        },
    ];

    [Fact]
    public void DangerAndHideAreasWorkInTheGeneratedLua()
    {
        string lua = Ps2Cena.Lua(Salas(), []);
        Assert.Contains("ps2.zona_perigo(-1, 3, 1, 5, 20, \"fogo\")", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.zonas_perigo_limpar()", lua, StringComparison.Ordinal);
        string luaPc = Path.Combine(Raiz.Repo(), "tools", "ps2", "lua_pc", OperatingSystem.IsWindows() ? "lua.exe" : "lua");
        Assert.True(File.Exists(luaPc), "falta o Lua do PC");
        string arq = Path.Combine(_dir, "gat.lua");
        File.WriteAllText(arq,
            "local jx, jy, jz = 0, 0, 0\n" +
            "ps2 = {}\n" +
            "function ps2.jogador() return jx, jy, jz end\n" +
            "function ps2.zona_perigo(...) print('ZONA ' .. table.concat({...}, ',')) end\n" +
            "function ps2.zonas_perigo_limpar() print('LIMPA') end\n" +
            "function ps2.esconder(e) print('ESCONDIDO ' .. tostring(e)) end\n" +
            "function ps2.marca() return false end\n" +
            "function ps2.texto() end\n" +
            "for _, f in ipairs({'objeto', 'porta', 'som_id', 'inventario_qtd'}) do ps2[f] = function() return 0 end end\n" +
            lua +
            "cena_sala('porao')\n" +
            "local function passo(x, z) jx, jz = x, z quadro(1) end\n" +
            "passo(0, 0) passo(5, 0) passo(5, 0.5) passo(9, 0)\n");
        var psi = new ProcessStartInfo(luaPc, [arq]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using Process pr = Process.Start(psi)!;
        string saida = pr.StandardOutput.ReadToEnd() + pr.StandardError.ReadToEnd();
        pr.WaitForExit(30000);
        Assert.True(pr.ExitCode == 0, saida);
        string[] linhas = saida.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        // entra na sala: limpa, desliga o esconder da anterior e registra a zona; entra na área (true) uma vez e sai (false)
        Assert.Equal(Esperado, linhas);
        // o validador
        Assert.Null(Ps2Cena.PerigoDoValor("muito fogo"));
        Assert.Null(Ps2Cena.PerigoDoValor("20 gelo"));
        Assert.Equal((5f, "acido"), Ps2Cena.PerigoDoValor("5 acido"));
        List<string> erros = Ps2Cena.Validar([new SalaCena { Nome = "s", Gatilhos = [new GatilhoCena { Acao = "perigo", Valor = "x" }] }], []).Erros;
        Assert.Contains(erros, e => e.Contains("valor do perigo", StringComparison.Ordinal));
    }

    private static readonly string[] Esperado = ["LIMPA", "ESCONDIDO false", "ZONA -1,3,1,5,20,fogo", "ESCONDIDO true", "ESCONDIDO false"];
}
