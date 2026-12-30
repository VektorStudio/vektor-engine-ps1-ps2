using System.Diagnostics;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A neblina e a lanterna por sala (o porte do PS1, 07/11): a 🏠 Cena grava no cena.json, o gerador põe o ps2.neblina,
/// o ps2.neblina_desligar e o ps2.lanterna na cena_sala (rodada no Lua do PC), e o validador recusa o que não faz sentido.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2AtmosferaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2atm_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    // a sala 1 duas vezes: a música não recomeça na 2ª (a mesma faixa)
    private static readonly string[] Esperado = ["NEBLINA 3,7,0.04,0.06,0.08", "LANTERNA true", "MUSICA tema", "NEBLINA 3,7,0.04,0.06,0.08", "LANTERNA true",
                                                 "SEM NEBLINA", "LANTERNA false", "SEM MUSICA"];

    public Ps2AtmosferaTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void EachRoomSetsItsFogAndFlashlight()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoAtm");
        var vm = new Ps2CenaViewModel(p);
        vm.NovaSalaCommand.Execute(null);
        vm.NeblinaModo = 1;
        vm.NeblinaPerto = 3;
        vm.NeblinaLonge = 7;
        vm.NeblinaR = 0.04;
        vm.NeblinaG = 0.06;
        vm.NeblinaB = 0.08;
        vm.LanternaModo = 1;
        vm.MusicaSala = "tema";
        vm.NovaSalaCommand.Execute(null);
        vm.NeblinaModo = 2;
        vm.LanternaModo = 2;
        vm.MusicaSala = "-";
        vm.SalaIndex = 0;
        Assert.Equal(1, vm.NeblinaModo); // reaberta: a sala volta com o que tinha
        Assert.Equal(7, vm.NeblinaLonge);
        Assert.Equal(1, vm.LanternaModo);
        vm.SalvarCommand.Execute(null);
        List<SalaCena> salas = Ps2Cena.Ler(p);
        Assert.Equal(7f, salas[0].NeblinaLonge);
        Assert.Equal(1, salas[0].Lanterna);
        Assert.True(salas[1].NeblinaLonge < 0);
        Assert.Equal(-1, salas[1].Lanterna);
        string lua = Ps2Cena.Lua(salas, Ps2Projeto.NomesModelos(p));
        Assert.Contains("ps2.neblina(3, 7, 0.04, 0.06, 0.08)", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.neblina_desligar()", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.lanterna(true)", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.lanterna(false)", lua, StringComparison.Ordinal);
        Assert.Contains("if ps2.musica_atual() ~= \"tema\" then ps2.musica(\"tema\") end", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.musica_parar()", lua, StringComparison.Ordinal);
        Assert.Contains("if ps2.musica_atual() ~= \"tema\" then ps2.musica(\"tema\") end", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.musica_parar()", lua, StringComparison.Ordinal);
        // no Lua do PC: cada sala chama o que é dela
        string luaPc = Path.Combine(Raiz.Repo(), "tools", "ps2", "lua_pc", OperatingSystem.IsWindows() ? "lua.exe" : "lua");
        Assert.True(File.Exists(luaPc), "falta o Lua do PC (sh tools/ps2_setup/lua_pc.sh)");
        string arq = Path.Combine(_dir, "atm.lua");
        File.WriteAllText(arq,
            "ps2 = {}\n" +
            "function ps2.neblina(...) print('NEBLINA ' .. table.concat({...}, ',')) end\n" +
            "function ps2.neblina_desligar() print('SEM NEBLINA') end\n" +
            "function ps2.lanterna(l) print('LANTERNA ' .. tostring(l)) end\n" +
            "local atual = nil\n" +
            "function ps2.musica_atual() return atual end\n" +
            "function ps2.musica(n) atual = n print('MUSICA ' .. n) end\n" +
            "function ps2.musica_parar() atual = nil print('SEM MUSICA') end\n" +
            "for _, f in ipairs({'objeto', 'luz_assada', 'luz_assada_ambiente', 'porta', 'som_id'}) do ps2[f] = function() end end\n" +
            lua + "cena_sala('" + salas[0].Nome + "')\ncena_sala('" + salas[0].Nome + "')\ncena_sala('" + salas[1].Nome + "')\n");
        var psi = new ProcessStartInfo(luaPc, [arq]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using Process pr = Process.Start(psi)!;
        string saida = pr.StandardOutput.ReadToEnd() + pr.StandardError.ReadToEnd();
        pr.WaitForExit(30000);
        Assert.True(pr.ExitCode == 0, saida);
        string[] linhas = saida.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(Esperado, linhas);
        // o validador: o começo depois do fim e a cor fora de 0 a 1
        salas[0].NeblinaPerto = 9;
        salas[1].NeblinaLonge = 5;
        salas[1].NeblinaCor = [2f, 0f, 0f];
        List<string> erros = Ps2Cena.Validar(salas, Ps2Projeto.NomesModelos(p)).Erros;
        Assert.Contains(erros, e => e.Contains("o começo tem de ser", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("cor da neblina", StringComparison.Ordinal));
    }
}
