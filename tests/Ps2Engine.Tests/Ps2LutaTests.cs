using System.Diagnostics;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O item 55 no lado do Studio (a prova no console é o LUTADORTEST, o DADOSTEST e as rodadas do Mesh Depth do gate ps2):
/// a pasta dados/ que vira o src/dados_ia.c (no ELF) ou DADOS/ (no disco), os módulos de scripts/ com o require, a opção
/// do multitap e o projeto do Mesh Depth com o combate da outra sessão igual à cópia dos scripts.
/// </summary>
public sealed class Ps2LutaTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("ps2luta_").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void OsDadosVaoParaOElfOuParaODisco()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "dados"));
        File.WriteAllBytes(Path.Combine(_dir, "dados", "quadros.mdq"), [1, 2, 255]);
        File.WriteAllBytes(Path.Combine(_dir, "dados", "nome ruim!.bin"), [9]);
        var problemas = new List<string>();
        Assert.Equal(3, Ps2Projeto.GerarDados(_dir, false, problemas));
        Assert.Contains(problemas, p => p.Contains("nome ruim!.bin", StringComparison.Ordinal));
        string c = File.ReadAllText(Path.Combine(_dir, "src", "dados_ia.c"));
        Assert.Contains("static const unsigned char s_dados0[3] __attribute__((aligned(16))) = {1,2,255};", c, StringComparison.Ordinal);
        Assert.Contains("{ \"QUADROS.MDQ\", 3, s_dados0 },", c, StringComparison.Ordinal);
        Assert.Contains("const int g_DadosIaCount = 1;", c, StringComparison.Ordinal);
        // no build do disco a tabela fica vazia e o arquivo vai para DADOS/ (a ISO e a pasta do OPL)
        Ps2Projeto.GerarDados(_dir, true, []);
        Assert.Contains("const int g_DadosIaCount = 0;", File.ReadAllText(Path.Combine(_dir, "src", "dados_ia.c")), StringComparison.Ordinal);
        Assert.Equal([1, 2, 255], Ps2Iso.ArquivosDoJogo(_dir)["DADOS/QUADROS.MDQ"]);
    }

    [Fact]
    public void OsModulosDeScriptsEntramComORequire()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "scripts"));
        File.WriteAllText(Path.Combine(_dir, "scripts", "jogo.lua"), "local m = require(\"util\")\nRESULTADO = m.dobro(21) .. \" \" .. tostring(require(\"util\") == m)\n");
        File.WriteAllText(Path.Combine(_dir, "scripts", "util.lua"), "﻿local U = {}\r\nfunction U.dobro(x) return 2 * x end\r\nreturn U");
        byte[] lua = Ps2Projeto.ScriptCompleto(_dir, []);
        string texto = System.Text.Encoding.UTF8.GetString(lua);
        Assert.Contains("__modulos[\"util\"] = function(...)", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("﻿", texto, StringComparison.Ordinal);
        // sem módulos, o script fica como está
        File.Delete(Path.Combine(_dir, "scripts", "util.lua"));
        Assert.Equal("", Ps2Projeto.ModulosLua(_dir));
        // e roda no Lua do PC (o mesmo de 32 bits do PS2), se ele estiver instalado
        File.WriteAllText(Path.Combine(_dir, "scripts", "util.lua"), "local U = {}\nfunction U.dobro(x) return 2 * x end\nreturn U\n");
        string? luaPc = Ps2Oclusao.LuaPc(Raiz.Repo());
        if (luaPc is null) return;
        string arq = Path.Combine(_dir, "junto.lua");
        File.WriteAllBytes(arq, [.. Ps2Projeto.ScriptCompleto(_dir, []), .. "\nprint(RESULTADO)\n"u8]);
        var psi = new ProcessStartInfo(luaPc, arq) { RedirectStandardOutput = true, UseShellExecute = false };
        using Process p = Process.Start(psi)!;
        string saida = p.StandardOutput.ReadToEnd().Trim();
        p.WaitForExit();
        Assert.Equal("42 true", saida);
    }

    [Fact]
    public void OProjetoDoMeshDepthUsaOCombateDaOutraSessaoSemMudanca()
    {
        string md = Path.Combine(Raiz.Repo(), "projects_ps2", "MeshDepth");
        // os módulos do jogo são os fontes (combate/ e fonte/) sem as linhas de comentário, as linhas em branco e o recuo:
        // o tools/montar_scripts.py (04/11/2026; o jogo inteiro tem de caber nos 64 KB de script com o percurso do gate)
        foreach (string m in (string[])["combate/combate.lua", "combate/quadros.lua", "fonte/jogo.lua", "fonte/menu.lua", "fonte/hud.lua", "fonte/rounds.lua"])
        {
            var linhas = File.ReadAllText(Path.Combine(md, m)).Replace("\r\n", "\n").Split('\n')
                .Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("--", StringComparison.Ordinal));
            string esperado = $"-- gerado por tools/montar_scripts.py de {m}: não edite\n" + string.Join("\n", linhas) + "\n";
            Assert.Equal(esperado, File.ReadAllText(Path.Combine(md, "scripts", Path.GetFileName(m))));
        }
        Ps2ProjetoInfo info = Ps2Projeto.Info(md)!;
        Assert.True(info.Queda30);
        Assert.Equal("Mesh Depth - PvP", info.Nome);
        byte[] mdq = File.ReadAllBytes(Path.Combine(md, "dados", "QUADROS.MDQ"));
        Assert.Equal("MDQ1"u8.ToArray(), mdq[..4]);
        // o jogo inteiro cabe nos 64 KB de script
        Assert.True(Ps2Projeto.ScriptCompleto(md, []).Length <= Ps2Projeto.ScriptMax);
    }
}
