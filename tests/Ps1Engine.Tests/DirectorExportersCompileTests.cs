using Ps1Engine.Core.Build;
using Ps1Engine.Core.Director;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// DT-18: o código C que o Studio exporta (créditos e menu) precisa compilar dentro do jogo de verdade.
/// Gera os arquivos numa cópia temporária do jogo e roda o build real (GCC MIPS + ligação + ISO).
/// </summary>
public class DirectorExportersCompileTests
{
    [Fact]
    [Trait("Category", "Integration")]
    public void ExportedCreditsAndMenuCompileInsideTheGame()
    {
        string dir = CliContractsTests.CopyGameProjectToTemp();
        try
        {
            var credits = new Ps1CreditsDirectorState
            {
                TextRaw = "# PRODUÇÃO\nFulano \"o Bom\"\n\nObrigado por jogar!",
                BgAudioPath = "assets/audio/credits.vag",
                AudioType = CreditsAudioType.SpuVagLoop,
                SpuVagPath = "assets/audio/credits.vag",
            };
            Ps1CreditsDirectorService.ParseRawTextToLines(credits);
            Assert.True(Ps1CreditsDirectorService.BakeCreditsToProject(credits, dir));

            File.WriteAllText(Path.Combine(dir, "src", "title_menu_data.c"), TitleMenuCodegen.GenerateCSource(
                [new("JOGAR", TitleMenuActionKind.NewGame, 2048, 2048, 0), new("SAIR", TitleMenuActionKind.Exit, 2048, 2600, 0)],
                "a.tim", "b.tim", "c.vag", "d.vag"));

            var toolchain = new ToolchainManager(WorldRoomsCodegenTests.RepoRoot());
            Ps1BuildResult result = Ps1ProjectBuilder.BuildProject(dir, null, toolchain);
            if (!toolchain.CheckPs1().Ready)
            {
                Assert.False(result.Success); // sem toolchain o build tem de falhar, nunca fingir
                return;
            }
            Assert.True(result.Success, string.Join("\n", result.Diagnostics.Select(d => $"{d.File}:{d.Line}: {d.Message}")) + "\n" + string.Join("\n", result.Errors));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(dir);
        }
    }
}
