using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// "Atualizar a engine do projeto" (DT-125) no PS2: o modelo do projeto (engines/ps2/&lt;modelo&gt;, dito no
/// ps2projeto.json) vai para o src/ do projeto sem tocar nos arquivos gerados pelo build (os *_ia.c, o script_jogo.c, o
/// video_intro.c, a fonte_ps2.c) nem nos scripts e assets.
/// </summary>
[Collection("Ps2")]
public class Ps2AtualizarEngineTests(Xunit.Abstractions.ITestOutputHelper saida)
{
    [Fact]
    public void UmProjetoAntigoRecebeOModeloSemPerderOQueOBuildGerou()
    {
        string raiz = Raiz.Repo();
        string modelo = Path.Combine(raiz, "engines", "ps2", "modelo3d");
        string tmp = Directory.CreateTempSubdirectory("ps2engine_").FullName;
        try
        {
            string proj = Path.Combine(tmp, "JogoAntigo");
            foreach (string f in Directory.EnumerateFiles(modelo, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(modelo, f);
                if (rel.StartsWith("build", StringComparison.Ordinal)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(proj, rel))!);
                File.Copy(f, Path.Combine(proj, rel));
            }
            File.WriteAllText(Path.Combine(proj, "ps2projeto.json"), "{ \"nome\": \"JogoAntigo\", \"modelo\": \"modelo3d\" }");
            Directory.CreateDirectory(Path.Combine(proj, "scripts"));
            File.WriteAllText(Path.Combine(proj, "scripts", "jogo.lua"), "-- o jogo do usuário\n");
            // um projeto antigo: sem um módulo novo, com um módulo velho e com os dados que o build dele gerou
            string[] modulos = [.. Directory.GetFiles(Path.Combine(modelo, "src"), "*.c").Select(Path.GetFileName)
                .Where(n => !AtualizarEngine.Gerado("src/" + n, ps2: true)).Order(StringComparer.Ordinal)!];
            string novo = modulos[0], velho = modulos[1];
            File.Delete(Path.Combine(proj, "src", novo));
            File.AppendAllText(Path.Combine(proj, "src", velho), "\n/* versão antiga */\n");
            File.WriteAllText(Path.Combine(proj, "src", "modelos_ia.c"), "/* os objetos deste jogo */\n");
            File.WriteAllText(Path.Combine(proj, "src", "script_jogo.c"), "/* o jogo.lua deste jogo */\n");

            Assert.Equal(modelo, AtualizarEngine.ReferenciaPs2(proj, raiz));
            PlanoDaEngine plano = AtualizarEngine.Planejar(modelo, proj, ps2: true);
            Assert.Equal(["src/" + novo], plano.Novos);
            Assert.Equal(["src/" + velho], plano.Trocados);
            Assert.Contains("src/modelos_ia.c", plano.Gerados);
            Assert.Contains("src/script_jogo.c", plano.Gerados);
            Assert.Contains("src/crash_fonte.c", plano.Iguais); // diz AUTO-GERADO, mas é da engine

            AtualizacaoFeita feita = AtualizarEngine.Aplicar(modelo, proj, ps2: true);
            Assert.True(File.Exists(Path.Combine(proj, "src", novo)));
            Assert.Equal(File.ReadAllText(Path.Combine(modelo, "src", velho)), File.ReadAllText(Path.Combine(proj, "src", velho)));
            Assert.Contains("versão antiga", File.ReadAllText(Path.Combine(feita.CopiaDeSeguranca!, "src", velho)), StringComparison.Ordinal);
            Assert.Equal("/* os objetos deste jogo */\n", File.ReadAllText(Path.Combine(proj, "src", "modelos_ia.c")));
            Assert.Equal("/* o jogo.lua deste jogo */\n", File.ReadAllText(Path.Combine(proj, "src", "script_jogo.c")));
            Assert.Equal("-- o jogo do usuário\n", File.ReadAllText(Path.Combine(proj, "scripts", "jogo.lua")));
            Assert.True(AtualizarEngine.Planejar(modelo, proj, ps2: true).NadaAMudar);
        }
        finally
        {
            Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public void OsProjetosDeDemonstracaoDoPs2SeguemOModelo()
    {
        // 23/11 (o usuário: "Sim, só avisar"): as demos só recebem a engine quando o usuário pede, a cada mudança; a
        // diferença entre a engine e o MeuJogoPS2 vira aviso no registro do teste, não reprova o gate (o Farol fora dos
        // testes, 27/11)
        string raiz = Raiz.Repo();
        string modelo = Path.Combine(raiz, "engines", "ps2", "modelo3d");
        foreach (string p in new[] { "MeuJogoPS2" })
        {
            PlanoDaEngine plano = AtualizarEngine.Planejar(modelo, Path.Combine(raiz, "projects_ps2", p), ps2: true);
            if (!plano.NadaAMudar)
                saida.WriteLine($"AVISO: a demo {p} está diferente da engine (leve só se o usuário pedir):\n{plano.Texto()}");
        }
    }

    [AvaloniaFact]
    public void OBotaoDaJanelaMostraAntesESoDepoisAtualiza()
    {
        var f = new Ps2Ferramentas(Raiz.Repo());
        string tmp = Directory.CreateTempSubdirectory("ps2engjan_").FullName;
        try
        {
            string p = Ps2Projeto.Criar(f, tmp, "JogoVelho");
            string main = Path.Combine(p, "src", "main.c");
            string original = File.ReadAllText(main);
            File.AppendAllText(main, "\n/* versão antiga */\n");
            var w = new Ps2Window(p, f);
            w.Show();
            T Achar<T>(string nome) where T : Control => w.GetLogicalDescendants().OfType<T>().First(x => x.Name == nome);
            Button ver = Achar<Button>("EngineVerBotao"), atualizar = Achar<Button>("EngineAtualizarBotao");
            SelectableTextBlock texto = Achar<SelectableTextBlock>("EnginePlanoText");
            Assert.False(atualizar.IsEnabled); // nada aplica sem mostrar antes
            ver.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Contains("~ trocado: src/main.c", texto.Text, StringComparison.Ordinal);
            Assert.True(atualizar.IsEnabled);
            Assert.Contains("versão antiga", File.ReadAllText(main), StringComparison.Ordinal); // mostrar não muda nada
            atualizar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(original, File.ReadAllText(main));
            Assert.Contains("Feito.", texto.Text, StringComparison.Ordinal);
            Assert.False(atualizar.IsEnabled);
            Assert.Single(Directory.GetDirectories(Path.Combine(p, AtualizarEngine.PastaDaCopia)));
            w.Close();
        }
        finally
        {
            Directory.Delete(tmp, true);
        }
    }
}
