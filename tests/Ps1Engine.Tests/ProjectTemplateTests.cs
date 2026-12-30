using Ps1Engine.Core.Build;
using Xunit;

namespace Ps1Engine.Tests;

public class ProjectTemplateTests
{
    [Fact]
    [Trait("Category", "Integration")]
    public void NewProjectIsACleanCopyOfTheReferenceGameAndBuilds()
    {
        string reference = CliContractsTests.CopyGameProjectToTemp(); // <tmp>/projects/MeuJogoPS1 + sdk + tools
        string root = Path.GetFullPath(Path.Combine(reference, "..", ".."));
        try
        {
            // sujeira de build no projeto de referência não pode ir para o projeto novo
            Directory.CreateDirectory(Path.Combine(reference, "build"));
            File.WriteAllText(Path.Combine(reference, "build", "lixo.o"), "x");
            File.WriteAllText(Path.Combine(reference, "MAIN.EXE"), "x");

            string dir = ProjectTemplate.Create(root, "NovoJogo");
            Assert.Equal(Path.Combine(root, "projects", "NovoJogo"), dir);
            Assert.True(File.Exists(Path.Combine(dir, "Makefile")));
            // P07: o projeto novo leva só os dados dele; o main.c é o da engine única (engines/ps1)
            Assert.False(File.Exists(Path.Combine(dir, "src", "main.c")));
            Assert.True(File.Exists(Ps1Engine.Core.Build.AtualizarEngine.CaminhoPs1(dir, "src/main.c")));
            Assert.False(Directory.Exists(Path.Combine(dir, "build")));
            Assert.False(File.Exists(Path.Combine(dir, "MAIN.EXE")));

            var toolchain = new ToolchainManager(WorldRoomsCodegenTests.RepoRoot());
            Ps1BuildResult result = Ps1ProjectBuilder.BuildProject(dir, null, toolchain);
            if (!toolchain.CheckPs1().Ready)
            {
                Assert.False(result.Success);
                return;
            }
            Assert.True(result.Success, string.Join("\n", result.Errors));
            Assert.Null(Ps1ProjectBuilder.ValidatePsxExe(Path.Combine(dir, "build", "MAIN.EXE")));
        }
        finally
        {
            CliContractsTests.DeleteTempProject(reference);
        }
    }

    [Fact]
    public void RefusesExistingProjectsAndInvalidNames()
    {
        string root = Directory.CreateTempSubdirectory("ps1tpl_").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "projects", "MeuJogoPS1"));
            File.WriteAllText(Path.Combine(root, "projects", "MeuJogoPS1", "Makefile"), "all:");
            Directory.CreateDirectory(Path.Combine(root, "projects", "Existente"));
            File.WriteAllText(Path.Combine(root, "projects", "Existente", "main.c"), "int x;");

            Assert.Throws<IOException>(() => ProjectTemplate.Create(root, "Existente"));
            Assert.Equal("int x;", File.ReadAllText(Path.Combine(root, "projects", "Existente", "main.c")));
            Assert.Throws<ArgumentException>(() => ProjectTemplate.Create(root, "../fora"));
            Assert.Throws<ArgumentException>(() => ProjectTemplate.Create(root, "com espaço"));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
