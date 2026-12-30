using Ps1Engine.Core.Build;
using Xunit;

namespace Ps1Engine.Tests;

public sealed class AtualizarLiteRollbackTests
{
    private static string FindRepoRoot() =>
        WorkspaceLocator.FindRoot() ?? throw new InvalidOperationException("Raiz do repositório não encontrada.");

    [Fact]
    public void AtualizarLitePs1PreservaDadosUsuarioEPerfazRollbackCompleto()
    {
        string repo = FindRepoRoot();
        string liteHome = Path.Combine(repo, "VektorEngineLite", "PS1");
        string sandbox = Path.Combine(Path.GetTempPath(), "upd_lite_ps1_" + Guid.NewGuid().ToString("N")[..8]);
        string projeto = Path.Combine(sandbox, "JogoPs1");
        Directory.CreateDirectory(projeto);
        try
        {
            string makeAntigo = "# Makefile antigo do usuario\nTARGET = jogo\n";
            File.WriteAllText(Path.Combine(projeto, "Makefile"), makeAntigo);
            Directory.CreateDirectory(Path.Combine(projeto, "src"));
            Directory.CreateDirectory(Path.Combine(projeto, "include"));
            Directory.CreateDirectory(Path.Combine(projeto, "assets"));
            Directory.CreateDirectory(Path.Combine(projeto, "codigo"));
            File.WriteAllText(Path.Combine(projeto, "src", "world_data.c"), "/* dados gerados */");
            File.WriteAllText(Path.Combine(projeto, "include", "world_rooms.h"), "/* salas geradas */");
            File.WriteAllText(Path.Combine(projeto, "assets", "textura.png"), "PNG_USER");
            File.WriteAllText(Path.Combine(projeto, "codigo", "jogo.c"), "void jogo_iniciar(void) {}");

            PlanoDaEngine plano = AtualizarEngine.PlanejarLite(liteHome, projeto, ps2: false);
            Assert.Contains("Makefile", plano.Trocados);
            Assert.Contains("ps1_custom.ld", plano.Novos);
            Assert.Contains("src/world_data.c", plano.Gerados);
            Assert.Contains("include/world_rooms.h", plano.Gerados);

            AtualizacaoFeita feita = AtualizarEngine.AplicarLite(liteHome, projeto, ps2: false, agora: new DateTime(2026, 12, 13, 8, 0, 0));
            Assert.NotNull(feita.CopiaDeSeguranca);
            Assert.True(File.Exists(Path.Combine(feita.CopiaDeSeguranca!, AtualizarEngine.ArquivoManifestoRollback)));
            Assert.NotEqual(makeAntigo, File.ReadAllText(Path.Combine(projeto, "Makefile")));
            Assert.True(File.Exists(Path.Combine(projeto, "ps1_custom.ld")));
            Assert.Equal("PNG_USER", File.ReadAllText(Path.Combine(projeto, "assets", "textura.png")));

            IReadOnlyList<CopiaEngineInfo> copias = AtualizarEngine.ListarCopias(projeto);
            Assert.Single(copias);

            RestauracaoFeita rest = AtualizarEngine.RestaurarCopia(projeto);
            Assert.Equal(copias[0].Nome, rest.CopiaRestaurada);
            Assert.Equal(makeAntigo, File.ReadAllText(Path.Combine(projeto, "Makefile")));
            Assert.False(File.Exists(Path.Combine(projeto, "ps1_custom.ld")));
            Assert.Equal("PNG_USER", File.ReadAllText(Path.Combine(projeto, "assets", "textura.png")));
            Assert.Equal("void jogo_iniciar(void) {}", File.ReadAllText(Path.Combine(projeto, "codigo", "jogo.c")));
        }
        finally
        {
            if (Directory.Exists(sandbox)) Directory.Delete(sandbox, recursive: true);
        }
    }

    [Fact]
    public void AtualizarLitePs2PreservaScriptsGeradosEFazRollbackSeletivo()
    {
        string repo = FindRepoRoot();
        string liteHome = Path.Combine(repo, "VektorEngineLite", "PS2");
        string sandbox = Path.Combine(Path.GetTempPath(), "upd_lite_ps2_" + Guid.NewGuid().ToString("N")[..8]);
        string projeto = Path.Combine(sandbox, "JogoPs2");
        Directory.CreateDirectory(projeto);
        try
        {
            string makeAntigo = "# Makefile ps2 antigo\n";
            File.WriteAllText(Path.Combine(projeto, "Makefile"), makeAntigo);
            File.WriteAllText(Path.Combine(projeto, "ps2projeto.json"), "{\"nome\":\"JogoPs2\",\"variante\":\"vu1_t32_dev\"}");
            Directory.CreateDirectory(Path.Combine(projeto, "scripts"));
            Directory.CreateDirectory(Path.Combine(projeto, "src"));
            File.WriteAllText(Path.Combine(projeto, "scripts", "jogo.lua"), "function iniciar() end\n");
            File.WriteAllText(Path.Combine(projeto, "src", "modelos_ia.c"), "/* modelos */");
            File.WriteAllText(Path.Combine(projeto, "src", "script_jogo.c"), "/* script */");

            // Atualização seletiva apenas do Makefile
            AtualizacaoFeita feita = AtualizarEngine.AplicarLite(liteHome, projeto, ps2: true, somenteArquivos: ["Makefile"]);
            Assert.Equal(["Makefile"], feita.Plano.Trocados);
            Assert.Empty(feita.Plano.Novos);
            Assert.False(File.Exists(Path.Combine(projeto, "linkfile")));
            Assert.Equal("function iniciar() end\n", File.ReadAllText(Path.Combine(projeto, "scripts", "jogo.lua")));

            RestauracaoFeita rest = AtualizarEngine.RestaurarCopia(projeto);
            Assert.Equal(1, rest.Restaurados);
            Assert.Equal(makeAntigo, File.ReadAllText(Path.Combine(projeto, "Makefile")));
            Assert.Equal("/* modelos */", File.ReadAllText(Path.Combine(projeto, "src", "modelos_ia.c")));
        }
        finally
        {
            if (Directory.Exists(sandbox)) Directory.Delete(sandbox, recursive: true);
        }
    }

    [Fact]
    public void PlanejarLiteBloqueiaPlataformaErradaEApeIncompativel()
    {
        string repo = FindRepoRoot();
        string litePs1 = Path.Combine(repo, "VektorEngineLite", "PS1");
        string litePs2 = Path.Combine(repo, "VektorEngineLite", "PS2");
        string sandbox = Path.Combine(Path.GetTempPath(), "upd_lite_err_" + Guid.NewGuid().ToString("N")[..8]);
        string projeto = Path.Combine(sandbox, "ProjetoMix");
        Directory.CreateDirectory(projeto);
        try
        {
            File.WriteAllText(Path.Combine(projeto, "Makefile"), "# test\n");
            File.WriteAllText(Path.Combine(projeto, "ps2projeto.json"), "{\"nome\":\"Mix\"}");

            // Projeto PS2 rejeita PS1 Lite
            Assert.Throws<InvalidOperationException>(() => AtualizarEngine.PlanejarLite(litePs1, projeto, ps2: false));

            // Projeto sem ps2projeto.json rejeita PS2 Lite
            File.Delete(Path.Combine(projeto, "ps2projeto.json"));
            Assert.Throws<InvalidOperationException>(() => AtualizarEngine.PlanejarLite(litePs2, projeto, ps2: true));

            // API_VERSAO maior que GanchosDoJogo.VersaoApi bloqueia atualização
            Directory.CreateDirectory(Path.Combine(projeto, "codigo"));
            File.WriteAllText(Path.Combine(projeto, "codigo", "API_VERSAO"), "999\n");
            Assert.Throws<InvalidOperationException>(() => AtualizarEngine.PlanejarLite(litePs1, projeto, ps2: false));
        }
        finally
        {
            if (Directory.Exists(sandbox)) Directory.Delete(sandbox, recursive: true);
        }
    }

    [Fact]
    public void ManifestoLiteDetectaAdulteracaoERollbackIaRestauraModulo()
    {
        string sandbox = Path.Combine(Path.GetTempPath(), "upd_lite_man_" + Guid.NewGuid().ToString("N")[..8]);
        string home = Path.Combine(sandbox, "LiteHome");
        string iaRoot = Path.Combine(sandbox, "ia");
        string modDir = Path.Combine(iaRoot, "llamacpp");
        string projetoAsset = Path.Combine(sandbox, "projects", "MeuJogo", "assets", "ia", "prop.png");
        Directory.CreateDirectory(Path.Combine(home, "bin"));
        Directory.CreateDirectory(modDir);
        Directory.CreateDirectory(Path.GetDirectoryName(projetoAsset)!);
        try
        {
            string binFile = Path.Combine(home, "bin", "tool.exe");
            File.WriteAllText(binFile, "BIN_ORIGINAL");
            ManifestoLite man = AtualizarLite.GerarManifesto(home, "ps1", "1.0.0", "PS1VektorStudioLite.exe", ["bin/tool.exe"]);
            AtualizarLite.GravarManifesto(home, man);

            ResultadoVerificacaoLite ok = AtualizarLite.VerificarIntegridade(home);
            Assert.True(ok.Integro);
            Assert.Equal(1, ok.TotalArquivos);

            File.WriteAllText(binFile, "BIN_ADULTERADO");
            ResultadoVerificacaoLite falha = AtualizarLite.VerificarIntegridade(home);
            Assert.False(falha.Integro);
            Assert.Equal(1, falha.Divergentes);

            // Backup & rollback de módulo IA preservando assets do usuário
            string workerBin = Path.Combine(modDir, "llama-completion.exe");
            File.WriteAllText(workerBin, "LLAMA_V1");
            File.WriteAllText(projetoAsset, "ASSET_DO_JOGO");

            BackupModuloIaInfo backup = AtualizarLite.BackupModuloIa(iaRoot, "runtime.llamacpp", modDir);
            Assert.Equal(1, backup.QuantidadeArquivos);
            File.WriteAllText(workerBin, "LLAMA_V2_QUEBRADO");

            AtualizarLite.RestaurarModuloIa(iaRoot, "runtime.llamacpp");
            Assert.Equal("LLAMA_V1", File.ReadAllText(workerBin));
            Assert.Equal("ASSET_DO_JOGO", File.ReadAllText(projetoAsset));
        }
        finally
        {
            if (Directory.Exists(sandbox)) Directory.Delete(sandbox, recursive: true);
        }
    }
}
