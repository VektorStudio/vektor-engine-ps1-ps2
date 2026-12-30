using System.Text.Json;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A aba 🎬 Diretor do PS2: os créditos gravados no creditos.json e relidos, a function Lua acrescentada uma vez só no
/// scripts/jogo.lua, o menu no ps2projeto.json sem perder os outros campos e os limites do runtime (creditos.h).
/// </summary>
[Collection("Ps2")]
public sealed partial class Ps2DiretorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2diretor_" + Guid.NewGuid().ToString("N")[..8]);
    private const string ScriptInicial = "-- o jogo\nfunction iniciar()\nend\n";

    public Ps2DiretorTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "scripts"));
        Directory.CreateDirectory(Path.Combine(_dir, Ps2Musica.PastaMusica));
        File.WriteAllBytes(Path.Combine(_dir, Ps2Musica.PastaMusica, "calma.mid"), [0x4D, 0x54, 0x68, 0x64]);
        File.WriteAllBytes(Path.Combine(_dir, Ps2Musica.PastaMusica, "fim.mid"), [0x4D, 0x54, 0x68, 0x64]);
        File.WriteAllText(Path.Combine(_dir, Ps2Diretor.Script), ScriptInicial);
        // um campo que esta versão do Studio não conhece tem de sobreviver à gravação do menu
        File.WriteAllText(Path.Combine(_dir, Ps2ProjetoInfo.FileName), "{\n  \"plataforma\": \"PS2\",\n  \"nome\": \"Velho\",\n  \"campoDoFuturo\": 42\n}\n");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void CreditsAreSavedAndReadBack()
    {
        var vm = new Ps2DiretorViewModel(_dir);
        vm.Ler();
        Assert.Equal([Ps2DiretorViewModel.SemMusica, "calma", "fim"], vm.Musicas);
        vm.LinhasTexto = "# Direcao\r\nFulana \"Tal\"\n\nObrigado!";
        vm.Velocidade = 3;
        vm.MusicaIndex = vm.Musicas.IndexOf("fim");
        vm.Avisos = true;
        vm.GravarCreditos();
        Assert.StartsWith("✔", vm.Status);
        Assert.Contains("próximo Compilar", vm.Status);

        Ps2Creditos lido = Ps2Diretor.Ler(_dir);
        Assert.Equal(["# Direcao", "Fulana \"Tal\"", "", "Obrigado!"], lido.Linhas);
        Assert.Equal(3, lido.Velocidade);
        Assert.Equal("fim", lido.Musica);
        Assert.True(lido.Avisos);

        var outra = new Ps2DiretorViewModel(_dir);
        outra.Ler();
        Assert.Equal("# Direcao\nFulana \"Tal\"\n\nObrigado!", outra.LinhasTexto);
        Assert.Equal(3, outra.Velocidade);
        Assert.Equal("fim", outra.Musicas[outra.MusicaIndex]);
        Assert.True(outra.Avisos);

        // o trecho chama o runtime como o script.c aceita: a tabela, os avisos, a música e a velocidade
        string lua = outra.ExemploLua;
        Assert.Contains("function mostrar_creditos()", lua);
        Assert.Contains("\"Fulana \\\"Tal\\\"\",", lua);
        Assert.Contains("for _, l in ipairs(ps2.creditos_avisos()) do linhas[#linhas + 1] = l end", lua);
        Assert.Contains("ps2.musica(\"fim\")", lua);
        Assert.Contains("ps2.creditos(linhas, 3)", lua);
    }

    [Fact]
    public void TheFunctionIsAppendedOnlyOnce()
    {
        var vm = new Ps2DiretorViewModel(_dir);
        vm.Ler();
        vm.LinhasTexto = "# Fim";
        Assert.False(vm.TemFuncao);
        vm.AcrescentarNoScript();
        Assert.StartsWith("✔", vm.Status);
        Assert.True(vm.TemFuncao);
        string depois1 = File.ReadAllText(Path.Combine(_dir, Ps2Diretor.Script));
        Assert.StartsWith(ScriptInicial, depois1, StringComparison.Ordinal);
        Assert.EndsWith(Ps2Diretor.Lua(vm.Creditos), depois1, StringComparison.Ordinal);

        vm.LinhasTexto = "# Outra coisa";
        vm.AcrescentarNoScript();
        Assert.Contains("já tem", vm.Status);
        string depois2 = File.ReadAllText(Path.Combine(_dir, Ps2Diretor.Script));
        Assert.Equal(depois1, depois2);
        Assert.Single(FuncaoRegex().Matches(depois2));
    }

    [Fact]
    public void WithoutTheScriptTheButtonSaysWhatIsMissing()
    {
        File.Delete(Path.Combine(_dir, Ps2Diretor.Script));
        var vm = new Ps2DiretorViewModel(_dir);
        vm.Ler();
        vm.AcrescentarNoScript();
        Assert.StartsWith("✖", vm.Status);
        Assert.False(File.Exists(Path.Combine(_dir, Ps2Diretor.Script)));
    }

    [Fact]
    public void TheMenuIsSavedWithoutLosingTheOtherFields()
    {
        var vm = new Ps2DiretorViewModel(_dir);
        vm.Ler();
        Assert.False(vm.Menu);
        Assert.Equal("Velho", vm.NomeDoJogo);
        vm.Menu = true;
        vm.NomeDoJogo = "Meu \"Jogo\" Novo";
        Assert.Equal("Na tela: MEU JOGO NOVO", vm.TituloNaTela); // o Ps2Icone tira as aspas e passa para maiúsculas
        vm.GravarMenu();
        Assert.StartsWith("✔", vm.Status);
        Assert.Contains("próximo Compilar", vm.Status);

        Ps2ProjetoInfo info = Ps2Projeto.Info(_dir)!;
        Assert.True(info.Menu);
        Assert.Equal("Meu \"Jogo\" Novo", info.Nome);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(_dir, Ps2ProjetoInfo.FileName)));
        Assert.Equal(42, doc.RootElement.GetProperty("campoDoFuturo").GetInt32());

        var outra = new Ps2DiretorViewModel(_dir);
        outra.Ler();
        Assert.True(outra.Menu);
        Assert.Equal("Meu \"Jogo\" Novo", outra.NomeDoJogo);
    }

    [Fact]
    public void WhatTheRuntimeRefusesIsNotSaved()
    {
        var vm = new Ps2DiretorViewModel(_dir);
        vm.Ler();
        // 96 linhas cabem (CREDITOS_LINHAS); com os avisos de terceiros passam
        vm.LinhasTexto = string.Join("\n", Enumerable.Range(1, Ps2Diretor.LinhasMax).Select(i => "Nome " + i));
        Assert.Empty(Ps2Diretor.Problemas(_dir, vm.Creditos));
        vm.Avisos = true;
        vm.GravarCreditos();
        Assert.StartsWith("✖", vm.Status);
        Assert.False(File.Exists(Path.Combine(_dir, Ps2Diretor.Arquivo)));

        // a linha com mais bytes que o CREDITOS_CHARS guarda e a música que não existe
        vm.Avisos = false;
        vm.LinhasTexto = new string('a', Ps2Diretor.LetrasMax + 1);
        Assert.Single(Ps2Diretor.Problemas(_dir, vm.Creditos));
        var c = new Ps2Creditos { Linhas = ["ok"], Musica = "nao_tem" };
        Assert.Single(Ps2Diretor.Problemas(_dir, c));
        c = new Ps2Creditos { Linhas = ["ok"], Velocidade = Ps2Diretor.VelocidadeMax + 1 };
        Assert.Single(Ps2Diretor.Problemas(_dir, c));
    }

    [Fact]
    public void ODiretorEmAbasEOsPaineisComAsPecasDoTema()
    {
        // DS7 P8 (28/11/2026): Créditos e Menu e pausa em abas; o gravar pela classe primario, sem a cor escrita
        string views = Path.Combine(Raiz.Repo(), "src", "Ps1Engine.Studio", "Views");
        string diretor = File.ReadAllText(Path.Combine(views, "Ps2DiretorPanel.axaml"));
        Assert.Contains("<TabControl x:Name=\"DiretorAbas\"", diretor, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Matches(diretor, "<TabItem ").Count);
        Match gravar = Regex.Match(diretor, "<Button x:Name=\"DiretorGravar\"[^>]*>");
        Assert.Contains("Classes=\"acao primario\"", gravar.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("Background=", gravar.Value, StringComparison.Ordinal);
        // DS7 P6: nenhum painel do PS2 monta o próprio botão com a cor e o espaço escritos (vem do Temas/Pecas)
        foreach (string f in Directory.GetFiles(views, "Ps2*.cs"))
        {
            string t = File.ReadAllText(f);
            Assert.DoesNotMatch(new Regex(@"static Button Botao\([^)]*\)\s*\{"), t);
            Assert.DoesNotMatch(new Regex(@"static TextBlock (Titulo|Bloco)\(string t\) => new\(\)"), t);
        }
    }

    [GeneratedRegex(@"function\s+mostrar_creditos\s*\(")]
    private static partial Regex FuncaoRegex();
}
