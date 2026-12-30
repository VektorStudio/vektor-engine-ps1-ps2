using Ps1Engine.Core.Build;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// "Atualizar a engine do projeto" (DT-125) no PS1: uma cópia da CasaFechada como ela era antes do inventory.c e do
/// sprite3d.c (<see cref="Envelhecer"/>) recebe o código do jogo de referência, sem perder os dados gerados nem os
/// assets, guarda o que foi trocado e compila depois.
/// </summary>
public class AtualizarEngineTests
{
    /// <summary>
    /// A CasaFechada do repositório já está na engine única (P07, 15/11): a cópia volta a ser um projeto de antes dela, com
    /// a engine copiada no src/ e no include/ (do <c>engines/ps1</c> do repositório, sem o inventory e o sprite3d, como
    /// antes de 22/10) e um Makefile antigo, o ponto de partida destes testes.
    /// </summary>
    internal static void Envelhecer(string casa)
    {
        string engine = Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "engines", "ps1");
        foreach (string pasta in new[] { "src", "include" })
        {
            foreach (string f in Directory.EnumerateFiles(Path.Combine(engine, pasta)))
            {
                string nome = Path.GetFileNameWithoutExtension(f);
                if (nome is "inventory" or "sprite3d") continue;
                File.Copy(f, Path.Combine(casa, pasta, Path.GetFileName(f)), overwrite: true);
            }
        }
        string mk = Path.Combine(casa, "Makefile");
        File.WriteAllText(mk, "# o Makefile de antes da engine única\n" + File.ReadAllText(mk));
    }

    private static string CopiarCasaFechada(string reference)
    {
        string src = Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "CasaFechada");
        string dst = Path.Combine(reference, "..", "CasaFechada");
        foreach (string file in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(src, file);
            if (rel.Split(Path.DirectorySeparatorChar)[0] is "build" or "output" or ".tmp" or AtualizarEngine.PastaDaCopia) continue;
            string to = Path.Combine(dst, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }
        Envelhecer(dst);
        return Path.GetFullPath(dst);
    }

    private static string Hash(string path) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));

    [Fact]
    [Trait("Category", "Integration")]
    public void ACasaFechadaPassaParaAEngineUnicaECompila()
    {
        string reference = CliContractsTests.CopyGameProjectToTemp(); // <tmp>/projects/MeuJogoPS1 + engines/ps1 + sdk + tools
        try
        {
            string casa = CopiarCasaFechada(reference);
            Assert.True(File.Exists(Path.Combine(casa, "src", "main.c")));
            string rooms = Hash(Path.Combine(casa, "rooms.json"));
            string dados = Hash(Path.Combine(casa, "src", "world_rooms_data.c"));
            string makeAntes = File.ReadAllText(Path.Combine(casa, "Makefile"));
            string mainAntes = File.ReadAllText(Path.Combine(casa, "src", "main.c"));
            File.WriteAllText(Path.Combine(casa, "src", "meu_modulo.c"), "int meu_modulo;\n");

            PlanoDaEngine plano = AtualizarEngine.Planejar(reference, casa, ps2: false);
            Assert.NotNull(plano.EngineUnica);
            Assert.Contains("src/main.c", plano.Removidos);
            Assert.Contains("include/assets.h", plano.Removidos);
            Assert.Empty(plano.Novos); // o inventory e o sprite3d vêm da engine única, nada é copiado
            Assert.Equal(["Makefile"], plano.Trocados);
            Assert.Contains("src/world_rooms_data.c", plano.Gerados);
            Assert.Contains("src/characters_data.c", plano.Gerados);
            Assert.Equal(["src/meu_modulo.c"], plano.SoNoProjeto);
            Assert.Contains("o Makefile novo não compila src/meu_modulo.c", plano.Texto(), StringComparison.Ordinal);
            Assert.DoesNotContain(plano.Removidos, f => f.EndsWith("_data.c", StringComparison.Ordinal));
            Assert.True(File.Exists(Path.Combine(casa, "src", "main.c"))); // o plano não mexe em nada
            File.Delete(Path.Combine(casa, "src", "meu_modulo.c"));

            AtualizacaoFeita feita = AtualizarEngine.Aplicar(reference, casa, ps2: false, new DateTime(2026, 10, 17, 12, 0, 0));
            Assert.Equal(Path.Combine(casa, "engine_anterior", "2026-10-17_120000"), feita.CopiaDeSeguranca);
            Assert.Equal(makeAntes, File.ReadAllText(Path.Combine(feita.CopiaDeSeguranca!, "Makefile")));
            Assert.Equal(mainAntes, File.ReadAllText(Path.Combine(feita.CopiaDeSeguranca!, "src", "main.c")));
            foreach (string t in feita.Plano.Trocados.Concat(feita.Plano.Removidos)) Assert.True(File.Exists(Path.Combine(feita.CopiaDeSeguranca!, t)), t);
            foreach (string t in feita.Plano.Removidos) Assert.False(File.Exists(Path.Combine(casa, t)), t);
            Assert.Equal(rooms, Hash(Path.Combine(casa, "rooms.json")));
            Assert.Equal(dados, Hash(Path.Combine(casa, "src", "world_rooms_data.c")));
            Assert.True(AtualizarEngine.Planejar(reference, casa, ps2: false).NadaAMudar);

            var toolchain = new ToolchainManager(WorldRoomsCodegenTests.RepoRoot());
            Assert.True(toolchain.CheckPs1().Ready, "a toolchain do PS1 é preciso para provar que compila");
            Ps1BuildResult result = Ps1ProjectBuilder.BuildProject(casa, null, toolchain);
            Assert.True(result.Success, string.Join("\n", result.Errors));
            Assert.Null(Ps1ProjectBuilder.ValidatePsxExe(Path.Combine(casa, "build", "MAIN.EXE")));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(reference);
        }
    }

    [Fact]
    public void NaoAtualizaAPropriaEngineNemApagaNada()
    {
        string root = Directory.CreateTempSubdirectory("ps1engine_").FullName;
        try
        {
            string refe = Path.Combine(root, "ref"), proj = Path.Combine(root, "proj");
            Directory.CreateDirectory(Path.Combine(refe, "src"));
            Directory.CreateDirectory(Path.Combine(proj, "src"));
            File.WriteAllText(Path.Combine(refe, "Makefile"), "all:\n");
            File.WriteAllText(Path.Combine(proj, "Makefile"), "all:\r\n"); // só o fim de linha: igual
            File.WriteAllText(Path.Combine(refe, "src", "a.c"), "int a = 2;\n");
            File.WriteAllText(Path.Combine(proj, "src", "a.c"), "int a = 1;\n");
            File.WriteAllText(Path.Combine(refe, "src", "x_ia.c"), "int ia;\n");
            Directory.CreateDirectory(Path.Combine(refe, "include"));
            File.WriteAllText(Path.Combine(refe, "include", "game_flow.h"), "/* do roteiro */\n");
            File.WriteAllText(Path.Combine(refe, "src", "fonte.c"), "/* AUTO-GERADO por uma ferramenta, mas da engine */\n");
            File.WriteAllText(Path.Combine(proj, "src", "meu.c"), "int meu;\n");

            Assert.Throws<InvalidOperationException>(() => AtualizarEngine.Planejar(refe, refe, ps2: false));
            PlanoDaEngine p = AtualizarEngine.Planejar(refe, proj, ps2: false);
            Assert.Equal(["Makefile"], p.Iguais);
            Assert.Equal(["src/a.c"], p.Trocados);
            Assert.Equal(["src/fonte.c"], p.Novos); // a marca "gerado" não conta: só a lista dos geradores
            Assert.Equal(["include/game_flow.h", "src/x_ia.c"], p.Gerados.Order(StringComparer.Ordinal));
            Assert.Equal(["src/meu.c"], p.SoNoProjeto);
            AtualizacaoFeita f = AtualizarEngine.Aplicar(refe, proj, ps2: false);
            Assert.Equal("int a = 2;\n", File.ReadAllText(Path.Combine(proj, "src", "a.c")));
            Assert.Equal("int meu;\n", File.ReadAllText(Path.Combine(proj, "src", "meu.c")));
            Assert.False(File.Exists(Path.Combine(proj, "src", "x_ia.c")));
            Assert.Equal("int a = 1;\n", File.ReadAllText(Path.Combine(f.CopiaDeSeguranca!, "src", "a.c")));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}

/// <summary>O botão "🔄 Atualizar a engine" das Configurações do Studio do PS1: mostra antes e só então aplica.</summary>
[Collection("Studio")]
public sealed class AtualizarEngineUiTests : IDisposable
{
    private readonly string _reference;
    private readonly string _casa;
    private readonly string _oldCwd;

    public AtualizarEngineUiTests()
    {
        _reference = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_reference, "..", ".."));
        _casa = Path.Combine(root, "projects", "CasaFechada");
        string src = Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "CasaFechada");
        foreach (string file in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(src, file);
            if (rel.Split(Path.DirectorySeparatorChar)[0] is "build" or "output" or ".tmp" or AtualizarEngine.PastaDaCopia) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(_casa, rel))!);
            File.Copy(file, Path.Combine(_casa, rel));
        }
        AtualizarEngineTests.Envelhecer(_casa);
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _casa + "\n");
        Ps1Engine.Studio.ProjectContext.SetProject(_casa);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        try
        {
            CliContractsTests.DeleteTempProject(_reference);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void MostraOQueMudaESoDepoisAtualiza()
    {
        var w = new Ps1Engine.Studio.MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.False(w.BtnEngineApply!.IsEnabled);
        w.OnEngineApplyClick(null, null); // sem ter mostrado: só mostra
        Assert.True(File.Exists(Path.Combine(_casa, "src", "main.c")));
        w.OnEnginePreviewClick(null, null);
        Assert.Contains("- sai (a engine única): src/main.c", w.EngineUpdatePlanText!.Text, StringComparison.Ordinal);
        Assert.True(w.BtnEngineApply.IsEnabled);
        Assert.True(File.Exists(Path.Combine(_casa, "src", "main.c")));
        w.OnEngineApplyClick(null, null);
        Assert.False(File.Exists(Path.Combine(_casa, "src", "main.c")));
        Assert.Contains("Feito.", w.EngineUpdatePlanText.Text, StringComparison.Ordinal);
        Assert.False(w.BtnEngineApply.IsEnabled);
        Assert.True(Directory.Exists(Path.Combine(_casa, AtualizarEngine.PastaDaCopia)));
        w.Close();
    }
}
