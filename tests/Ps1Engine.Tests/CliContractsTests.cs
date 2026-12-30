using System.Text.Json;
using Ps1Engine.Cli.Contracts;
using Ps1Engine.Core.Build;
using Xunit;

namespace Ps1Engine.Tests;

public class CliContractsTests
{
    private static readonly string[] PastasCopiadas =
        ["sdk", Path.Combine("engines", "ps1", "src"), Path.Combine("engines", "ps1", "include")];

    [Fact]
    public void CliResponseSerializesAndDeserializesCorrectly()
    {
        CliResponse<string> original = new()
        {
            Command = "build",
            Success = true,
            Target = "PlayStation1",
            ExitCode = 0,
            Data = "Build completed",
            Telemetry = new HardwareTelemetry
            {
                RamUsedBytes = 1048576,
                RamMaxBytes = 2097152,
                ActivePolyCount = 1200
            }
        };

        string json = JsonSerializer.Serialize(original);
        CliResponse<string>? deserialized = JsonSerializer.Deserialize<CliResponse<string>>(json);

        Assert.NotNull(deserialized);
        Assert.Equal("build", deserialized.Command);
        Assert.True(deserialized.Success);
        Assert.Equal("PlayStation1", deserialized.Target);
        Assert.Equal(1200, deserialized.Telemetry.ActivePolyCount);
    }

    [Fact]
    public void CliDiagnosticErrorSupportsFixSuggestion()
    {
        CliDiagnosticError error = new()
        {
            Code = "ERR_FLOAT_FORBIDDEN",
            File = "player.c",
            Line = 42,
            Column = 10,
            Severity = "fatal_rule_violation",
            Message = "Uso de float detectado no PS1.",
            FixSuggestion = "Substitua float por fix16_t e use TO_FIX16()."
        };

        Assert.Equal("ERR_FLOAT_FORBIDDEN", error.Code);
        Assert.NotEmpty(error.FixSuggestion);
    }

    [Fact]
    public void ValidatePsxExeRejectsFabricatedAndRenamedElf()
    {
        string dir = Directory.CreateTempSubdirectory("ps1exe_").FullName;
        try
        {
            // O antigo GeneratePsxExecutable produzia exatamente isto: cabeçalho PS-X EXE + corpo zerado.
            string zeros = Path.Combine(dir, "zeros.exe");
            byte[] fake = new byte[0x800 + 2048];
            "PS-X EXE"u8.CopyTo(fake);
            BitConverter.GetBytes(2048u).CopyTo(fake, 0x1C);
            File.WriteAllBytes(zeros, fake);
            Assert.Contains("zerado", Ps1ProjectBuilder.ValidatePsxExe(zeros), StringComparison.Ordinal);

            string elf = Path.Combine(dir, "elf.exe");
            File.WriteAllBytes(elf, [0x7F, (byte)'E', (byte)'L', (byte)'F', 1, 1, 1, 0]);
            Assert.Contains("ELF", Ps1ProjectBuilder.ValidatePsxExe(elf), StringComparison.Ordinal);

            fake[0x900] = 0x08;
            File.WriteAllBytes(zeros, fake);
            Assert.Null(Ps1ProjectBuilder.ValidatePsxExe(zeros));

            // A antiga "imagem de CD" de 16 setores vazios.
            string bin = Path.Combine(dir, "g.bin");
            string cue = Path.Combine(dir, "g.cue");
            File.WriteAllBytes(bin, new byte[16 * 2352]);
            File.WriteAllText(cue, "FILE \"g.bin\" BINARY");
            Assert.NotNull(Ps1ProjectBuilder.ValidateDisc(bin, cue));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void ParseDiagnosticsExtractsGccErrors()
    {
        const string output = "src/main.c:42:7: error: 'foo' undeclared (first use in this function)\n" +
                              "C:/x/y/include/a.h:3:1: warning: unused variable 'z'\n" +
                              "make: *** [Makefile:28: build/main.o] Error 1";
        var diags = Ps1ProjectBuilder.ParseDiagnostics(output).ToList();
        Assert.Equal(2, diags.Count);
        Assert.Equal(("src/main.c", 42, 7, "error"), (diags[0].File, diags[0].Line, diags[0].Column, diags[0].Severity));
        Assert.Equal("C:/x/y/include/a.h", diags[1].File);
        Assert.Equal("warning", diags[1].Severity);
    }

    [Fact]
    public void Ps1ProjectBuilderDetectsSiliconViolationsCorrectly()
    {
        Assert.True(Ps1ProjectBuilder.HasSiliconFloatViolation("float speed = 1.5f;"));
        Assert.True(Ps1ProjectBuilder.HasSiliconFloatViolation("double angle = 0.5;"));
        Assert.False(Ps1ProjectBuilder.HasSiliconFloatViolation("// float x = 1.0f;"));
        Assert.False(Ps1ProjectBuilder.HasSiliconFloatViolation("#pragma GCC poison float double // ALLOW_FLOAT"));
        Assert.False(Ps1ProjectBuilder.HasSiliconFloatViolation("fix16_t speed = 6144;"));
    }

    [Fact]
    public void Ps1ProjectBuilderDetectsFpuInstructions()
    {
        Assert.True(Ps1ProjectBuilder.HasHardwareFpuInstructions("lwc1 $f0, 0($a0)"));
        Assert.True(Ps1ProjectBuilder.HasHardwareFpuInstructions("add.s $f0, $f1, $f2"));
        Assert.False(Ps1ProjectBuilder.HasHardwareFpuInstructions("addu $t0, $t1, $t2"));
    }

    /// <summary>Copia o jogo de exemplo para uma pasta temporária: os testes nunca compilam o projeto real (bug R-33).</summary>
    internal static string CopyGameProjectToTemp()
    {
        string root = WorldRoomsCodegenTests.RepoRoot();
        string tmp = Directory.CreateTempSubdirectory("ps1build_").FullName;
        string src = Path.Combine(root, "projects", "MeuJogoPS1");
        string dst = Path.Combine(tmp, "projects", "MeuJogoPS1");
        foreach (string file in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(src, file);
            string first = rel.Split(Path.DirectorySeparatorChar)[0];
            if (first is "build" or "output" or ".tmp")
            {
                continue;
            }
            string to = Path.Combine(dst, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }
        Directory.CreateDirectory(Path.Combine(tmp, "tools"));
        File.Copy(Path.Combine(root, "tools", "elf2exe.exe"), Path.Combine(tmp, "tools", "elf2exe.exe"));
        File.Copy(Path.Combine(root, "tools", "cdrom_master.py"), Path.Combine(tmp, "tools", "cdrom_master.py"));
        // SDK único do repositório (DT-27): o Makefile do jogo usa ../../sdk; e a engine única do PS1 (P07), ../../engines/ps1
        // (da engine, só o src e o include: o engines/ps1/terceiros, fora do git, tem repositórios com arquivos só de leitura)
        foreach (string pasta in PastasCopiadas)
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, pasta), "*", SearchOption.AllDirectories))
            {
                string to = Path.Combine(tmp, pasta, Path.GetRelativePath(Path.Combine(root, pasta), file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to);
            }
        }
        return dst;
    }

    /// <summary>
    /// Volta arquivos ou pastas da cópia ao que está no git (HEAD); o que não está no git é apagado. Para testes que
    /// partem do projeto de exemplo, e não do trabalho em andamento na pasta (um vídeo novo, a pasta edits/...).
    /// Mexe só na cópia temporária.
    /// </summary>
    internal static void UseCommitted(string projectCopy, params string[] relPaths)
    {
        string root = WorldRoomsCodegenTests.RepoRoot();
        foreach (string rel in relPaths)
        {
            string target = Path.Combine(projectCopy, rel);
            if (Directory.Exists(target)) Directory.Delete(target, true);
            else if (File.Exists(target)) File.Delete(target);
            var psi = new System.Diagnostics.ProcessStartInfo("git", ["show", "HEAD:projects/MeuJogoPS1/" + rel.Replace('\\', '/')])
            {
                WorkingDirectory = root,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            using var proc = System.Diagnostics.Process.Start(psi)!;
            using var ms = new MemoryStream();
            proc.StandardOutput.BaseStream.CopyTo(ms);
            proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            // senão não está no git: fica apagado. Uma pasta do git (o "git show" dela devolve a lista "tree ...") também fica
            // apagada: gravar a lista virava um arquivo com o nome da pasta (12/11/2026, o "edits" do MeuJogoPS1)
            byte[] dados = ms.ToArray();
            bool pasta = dados.Length >= 5 && dados.AsSpan(0, 5).SequenceEqual("tree "u8);
            if (proc.ExitCode == 0 && !pasta) File.WriteAllBytes(target, dados);
        }
    }

    /// <summary>
    /// Os testes das abas de vídeo partem do vídeo de exemplo do modelo (a ABERTURA) e sem edição nenhuma: desde 12/11/2026
    /// o MeuJogoPS1 do git traz também a "Nova edição" (EDICAO) e a pasta edits, feitas pelo usuário no Studio.
    /// </summary>
    internal static void UseExampleVideos(string projectCopy)
    {
        UseCommitted(projectCopy, "videos.json", "edits");
        Ps1Engine.Core.Video.VideosFile v = Ps1Engine.Core.Video.VideosFile.Load(projectCopy);
        v.Videos.RemoveAll(x => x.Id != "ABERTURA");
        v.Save(projectCopy);
    }

    internal static void DeleteTempProject(string dir) =>
        Directory.Delete(Path.GetFullPath(Path.Combine(dir, "..", "..")), true);

    [Fact]
    [Trait("Category", "Integration")]
    public void CliBuildCompilesRealProjectCopyOrFailsWithoutToolchain()
    {
        string dir = CopyGameProjectToTemp();
        try
        {
            bool ready = new ToolchainManager(WorldRoomsCodegenTests.RepoRoot()).CheckPs1().Ready;
            int exitCode = Ps1Engine.Cli.Program.Main(["build", dir, "--json"]);
            if (!ready)
            {
                Assert.Equal(1, exitCode); // sem toolchain o build precisa FALHAR, nunca fingir sucesso
                return;
            }
            Assert.Equal(0, exitCode);
            Assert.Null(Ps1ProjectBuilder.ValidatePsxExe(Path.Combine(dir, "build", "MAIN.EXE")));
            Assert.Null(Ps1ProjectBuilder.ValidateDisc(Path.Combine(dir, "output", "game.bin"), Path.Combine(dir, "output", "game.cue")));
        }
        finally
        {
            DeleteTempProject(dir);
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public void BuildWithSyntaxErrorFailsWithGccDiagnostic()
    {
        string dir = CopyGameProjectToTemp();
        try
        {
            var toolchain = new ToolchainManager(WorldRoomsCodegenTests.RepoRoot());
            // (P07: o main.c é da engine única; o erro vai num arquivo do jogo que o build não gera de novo)
            File.AppendAllText(Path.Combine(dir, "src", "save_mc_data.c"), "\nint erro_de_sintaxe_proposital = ;\n");
            Ps1BuildResult result = Ps1ProjectBuilder.BuildProject(dir, null, toolchain);
            Assert.False(result.Success);
            if (toolchain.CheckPs1().Ready)
            {
                Assert.Contains(result.Diagnostics, d => d.Severity == "error" && d.File.EndsWith("save_mc_data.c", StringComparison.Ordinal));
                Assert.False(File.Exists(Path.Combine(dir, "build", "MAIN.EXE")));
            }
        }
        finally
        {
            DeleteTempProject(dir);
        }
    }

    [Fact]
    public void Ps1ProjectBuilderParsesMemoryMapAndDetectsOverflow()
    {
        string mapValid = @".text           0x80010000     0x10000
.rodata         0x80020000      0x4000
.data           0x80024000      0x2000
.bss            0x80026000      0x8000
.scratchpad     0x1f800000       0x180";

        var resValid = new Ps1BuildResult();
        Ps1ProjectBuilder.ParseAndValidateMemoryMap(mapValid, resValid);
        Assert.False(resValid.RamOverflow);
        Assert.False(resValid.ScratchpadOverflow);
        Assert.Equal(0x10000u, resValid.TextBytes);
        Assert.Equal(0x4000u, resValid.RodataBytes);
        Assert.Equal(0x2000u, resValid.DataBytes);
        Assert.Equal(0x8000u, resValid.BssBytes);
        Assert.Equal(0x180u, resValid.ScratchpadBytes);
        Assert.Equal(122880u, resValid.TotalRamUsedBytes);

        string mapOverflowRam = @".text           0x80010000    0x1F0000
.data           0x80200000     0x10000";
        var resOvRam = new Ps1BuildResult();
        Ps1ProjectBuilder.ParseAndValidateMemoryMap(mapOverflowRam, resOvRam);
        Assert.True(resOvRam.RamOverflow);
        Assert.NotEmpty(resOvRam.Errors);

        string mapOverflowSp = @".text           0x80010000      0x1000
.scratchpad     0x1f800000       0x500";
        var resOvSp = new Ps1BuildResult();
        Ps1ProjectBuilder.ParseAndValidateMemoryMap(mapOverflowSp, resOvSp);
        Assert.True(resOvSp.ScratchpadOverflow);
        Assert.NotEmpty(resOvSp.Errors);
    }
}
