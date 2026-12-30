using System.Diagnostics;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// Os sons de ambiente do PS2 (item 49j): os laços do sintetizador próprio emendam sem estalo, vão para assets/sons, e a
/// aba 🏠 Cena põe a zona e o ponto de cada sala no cena.json, que vira o ps2.ambiente e o ps2.ambiente_ponto na
/// cena_sala (rodada no Lua do PC).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2AmbienteTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2amb_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2AmbienteTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void EveryLoopJoinsWithoutAClick()
    {
        foreach (AmbienteSynth.Laco l in AmbienteSynth.Lacos)
        {
            short[] s = AmbienteSynth.Generate(l.Id);
            Assert.Equal((int)(l.Seconds * AmbienteSynth.Rate), s.Length);
            Assert.Equal(s, AmbienteSynth.Generate(l.Id)); // o mesmo som em qualquer computador
            // tem som (o pico em -3 dBFS) e a emenda do fim com o começo é um passo como os de dentro do som (não um estalo):
            // menor que o 99,9º percentil dos passos entre duas amostras seguidas
            Assert.InRange(s.Max(v => Math.Abs((int)v)), 22000, 23500);
            var passos = Enumerable.Range(0, s.Length - 1).Select(i => Math.Abs(s[i + 1] - s[i])).Order().ToList();
            int p999 = passos[(int)(passos.Count * 0.999)];
            int emenda = Math.Abs(s[0] - s[^1]);
            Assert.True(emenda <= Math.Max(p999, 64), $"{l.Id}: a emenda {emenda}, os passos de dentro até {p999}");
        }
        Assert.Throws<ArgumentException>(() => AmbienteSynth.Generate("nao_existe"));
    }

    [Fact]
    public void SceneTabPutsTheAmbienceInTheRoomScript()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoAmb");
        // o laço pela aba 📦 Conteúdo entra como "sons/amb_vento"
        var pvm = new Ps2ProjetoViewModel(p, _f) { AmbienteIndex = Array.FindIndex(AmbienteSynth.Lacos, x => x.Id == "vento") };
        pvm.AdicionarAmbiente();
        Assert.StartsWith("✔", pvm.Status, StringComparison.Ordinal);
        Assert.Contains("sons/amb_vento", Ps2Projeto.ColetarSons(p, []).Select(x => x.Nome));
        // a aba 🏠 Cena: uma sala com a zona de vento (com o eco dentro) e um ponto
        var vm = new Ps2CenaViewModel(p);
        vm.NovaSalaCommand.Execute(null);
        vm.NovoAmbienteCommand.Execute(null);
        Assert.Equal("sons/amb_vento", vm.AmbSom);
        vm.AmbX = 2;
        vm.AmbZ = -1;
        vm.AmbReverb = "eco";
        vm.NovoAmbienteCommand.Execute(null);
        vm.AmbTipo = "ponto";
        vm.AmbX = 5;
        vm.AmbY = 1;
        vm.AmbZ = 5;
        vm.AmbVolume = 60;
        Assert.Equal(2, vm.Ambientes.Count);
        Assert.Contains("ponto", vm.Ambientes[1], StringComparison.Ordinal);
        Assert.Equal(2, vm.CaixasAmbientes().Count());
        vm.SalvarCommand.Execute(null);
        List<SalaCena> salas = Ps2Cena.Ler(p);
        Assert.Equal(2, salas[0].Ambientes.Count);
        string lua = Ps2Cena.Lua(salas, Ps2Projeto.NomesModelos(p));
        Assert.Contains("do local s = ps2.som_id(\"sons/amb_vento\") if s then ps2.ambiente(s, -1, 0, -4, 5, 3, 2, 80, 3, \"eco\") end end", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.ambiente_ponto(s, 5, 1, 5, 60, 12)", lua, StringComparison.Ordinal);
        // no Lua do PC: a cena_sala chama o ps2.ambiente com o número do som (e nada quando o som não existe)
        string luaPc = Path.Combine(Raiz.Repo(), "tools", "ps2", "lua_pc", OperatingSystem.IsWindows() ? "lua.exe" : "lua");
        Assert.True(File.Exists(luaPc), "falta o Lua do PC (sh tools/ps2_setup/lua_pc.sh)");
        string arq = Path.Combine(_dir, "amb.lua");
        File.WriteAllText(arq,
            "ps2 = {}\n" +
            "function ps2.som_id(n) if n == 'sons/amb_vento' then return 3 end end\n" +
            "function ps2.ambiente(s, ...) print('ZONA ' .. s .. ' ' .. table.concat({...}, ',')) end\n" +
            "function ps2.ambiente_ponto(s, ...) print('PONTO ' .. s .. ' ' .. table.concat({...}, ',')) end\n" +
            "for _, f in ipairs({'objeto', 'luz_assada', 'luz_assada_ambiente', 'porta'}) do ps2[f] = function() end end\n" +
            lua + "cena_sala('" + salas[0].Nome + "')\n");
        var psi = new ProcessStartInfo(luaPc, [arq]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using Process pr = Process.Start(psi)!;
        string saida = pr.StandardOutput.ReadToEnd() + pr.StandardError.ReadToEnd();
        pr.WaitForExit(30000);
        Assert.True(pr.ExitCode == 0, saida);
        Assert.Contains("ZONA 3 -1,0,-4,5,3,2,80,3,eco", saida, StringComparison.Ordinal);
        Assert.Contains("PONTO 3 5,1,5,60,12", saida, StringComparison.Ordinal);
        // o validador recusa o que a engine não aceitaria
        salas[0].Ambientes.Add(new AmbienteCena { Som = "", Tipo = "nuvem", Volume = 300, Reverb = "catedral", L = 0 });
        List<string> erros = Ps2Cena.Validar(salas, Ps2Projeto.NomesModelos(p)).Erros;
        Assert.Contains(erros, e => e.Contains("sem o som", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("zona ou ponto", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("de 0 a 100", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("\"catedral\" não existe", StringComparison.Ordinal));
    }
}
