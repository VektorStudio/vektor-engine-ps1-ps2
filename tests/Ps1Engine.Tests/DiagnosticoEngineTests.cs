using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Video;
using Ps1Engine.Core.Video.Editing;
using Xunit;

namespace Ps1Engine.Tests;

[Collection("LiteEnv")]
public sealed class DiagnosticoEngineTests
{
    [Fact]
    public void TodosOsCodigosVektorSaoUnicosESeguemOPadrao()
    {
        IReadOnlyList<string> codigos = CatalogoErrosEngine.TodosCodigos;
        Assert.NotEmpty(codigos);
        Assert.Equal(codigos.Count, codigos.Distinct(StringComparer.Ordinal).Count());
        Assert.All(codigos, c => Assert.StartsWith("VEKTOR-", c, StringComparison.Ordinal));
    }

    [Fact]
    public void EmitirGravaLogECriticoGeraArquivoDeCrash()
    {
        string tempLogs = Path.Combine(Path.GetTempPath(), "diag_test_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            DiagnosticoEngine.DefinirPastaLogsParaTeste(tempLogs);

            var aviso = CatalogoErrosEngine.Dependencia(
                CatalogoErrosEngine.DepOpenBios,
                SeveridadeDiagnostico.Aviso,
                "OpenBIOS",
                "Teste de aviso.",
                "tools/openbios/openbios.bin",
                "Copiar openbios.bin.");
            Assert.Null(DiagnosticoEngine.Emitir(aviso, "PS1 Lite"));
            Assert.True(File.Exists(DiagnosticoEngine.CaminhoLogPrincipal()));
            Assert.Contains(CatalogoErrosEngine.DepOpenBios, File.ReadAllText(DiagnosticoEngine.CaminhoLogPrincipal()), StringComparison.Ordinal);

            var critico = CatalogoErrosEngine.BootFatal(new InvalidOperationException("Falha simulada"));
            string? crash = DiagnosticoEngine.Emitir(critico, "PS1 Lite");
            Assert.NotNull(crash);
            Assert.True(File.Exists(crash));
            Assert.Contains("VEKTOR ENGINE CRASH REPORT", File.ReadAllText(crash!), StringComparison.Ordinal);
        }
        finally
        {
            DiagnosticoEngine.DefinirPastaLogsParaTeste(null);
            if (Directory.Exists(tempLogs)) Directory.Delete(tempLogs, recursive: true);
        }
    }

    [Fact]
    public void ConferenciaSeparaFerramentasPs1EP2()
    {
        string fakeRoot = Path.Combine(Path.GetTempPath(), "diag_empty_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(fakeRoot);
        string? prevPs1 = Environment.GetEnvironmentVariable("PS1ENGINE_LITE");
        string? prevPs2 = Environment.GetEnvironmentVariable("PS2ENGINE_LITE");
        string? prevHome1 = Environment.GetEnvironmentVariable("PS1ENGINE_LITE_HOME");
        string? prevHome2 = Environment.GetEnvironmentVariable("PS2ENGINE_LITE_HOME");
        try
        {
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE", "1");
            Environment.SetEnvironmentVariable("PS2ENGINE_LITE", null);
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE_HOME", fakeRoot);
            Environment.SetEnvironmentVariable("PS2ENGINE_LITE_HOME", null);

            List<FerramentaConferida> ps1 = ConferenciaFerramentas.Conferir(fakeRoot);
            Assert.DoesNotContain(ps1, f => f.Nome.Contains("PS2DEV", StringComparison.OrdinalIgnoreCase) || f.Nome.Contains("Play!", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(ps1, f => f.Nome.Equals("cdrom_master.py", StringComparison.OrdinalIgnoreCase));

            List<EventoDiagnosticoEngine> evPs1 = ConferenciaFerramentas.ConferirEventosPs1(fakeRoot);
            Assert.DoesNotContain(evPs1, e => e.Codigo == CatalogoErrosEngine.DepPs2Toolchain);

            Environment.SetEnvironmentVariable("PS1ENGINE_LITE", null);
            Environment.SetEnvironmentVariable("PS2ENGINE_LITE", "1");
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE_HOME", null);
            Environment.SetEnvironmentVariable("PS2ENGINE_LITE_HOME", fakeRoot);

            List<FerramentaConferida> ps2 = ConferenciaFerramentas.Conferir(fakeRoot);
            Assert.DoesNotContain(ps2, f => f.Nome.Equals("psxavenc", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(ps2, f => f.Nome.Equals("cdrom_master.py", StringComparison.OrdinalIgnoreCase));

            List<EventoDiagnosticoEngine> evPs2 = ConferenciaFerramentas.ConferirEventosPs2(fakeRoot);
            Assert.DoesNotContain(evPs2, e => e.Codigo == CatalogoErrosEngine.DepPs1Gcc);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE", prevPs1);
            Environment.SetEnvironmentVariable("PS2ENGINE_LITE", prevPs2);
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE_HOME", prevHome1);
            Environment.SetEnvironmentVariable("PS2ENGINE_LITE_HOME", prevHome2);
            if (Directory.Exists(fakeRoot)) Directory.Delete(fakeRoot, recursive: true);
        }
    }

    [Fact]
    public void ResolversPriorizamLiteHomeAntesDoRepositorio()
    {
        string fakeLite = Path.Combine(Path.GetTempPath(), "diag_litehome_" + Guid.NewGuid().ToString("N")[..8]);
        string? prevPs1 = Environment.GetEnvironmentVariable("PS1ENGINE_LITE");
        string? prevHome1 = Environment.GetEnvironmentVariable("PS1ENGINE_LITE_HOME");
        try
        {
            string liteInc = Path.Combine(fakeLite, "include", "engine", "sistema.h");
            string liteLib = Path.Combine(fakeLite, "lib", "libvektor_ps1.a");
            string exeFfmpeg = Path.Combine(fakeLite, "tools", "ffmpeg", "bin", OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");
            string exePsxavenc = Path.Combine(fakeLite, "tools", "psxavenc", "bin", OperatingSystem.IsWindows() ? "psxavenc.exe" : "psxavenc");
            string exeCli = Path.Combine(fakeLite, "bin", OperatingSystem.IsWindows() ? "ps1cli.exe" : "ps1cli");
            string exeEmu = Path.Combine(fakeLite, "tools", "emuladores", "duckstation", OperatingSystem.IsWindows() ? "duckstation-qt-x64-ReleaseLTCG.exe" : "duckstation-qt");
            string cdrom = Path.Combine(fakeLite, "bin", "cdrom_master.py");
            string sf2 = Path.Combine(fakeLite, "tools", "soundfonts", "FluidR3_GM.sf2");
            string obios = Path.Combine(fakeLite, "tools", "openbios", "openbios.bin");

            foreach (string f in new[] { liteInc, liteLib, exeFfmpeg, exePsxavenc, exeCli, exeEmu, cdrom, sf2, obios })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(f)!);
                File.WriteAllText(f, "stub");
            }

            Environment.SetEnvironmentVariable("PS1ENGINE_LITE", "1");
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE_HOME", fakeLite);

            Assert.Equal(exeFfmpeg, Ffmpeg.Find(Directory.GetCurrentDirectory()));
            Assert.Equal(exePsxavenc, VideoEncoder.FindTool(Directory.GetCurrentDirectory()));
            Assert.Equal(exeCli, Ps1FerramentasCli.AcharPs1cli(Directory.GetCurrentDirectory()));
            Assert.Equal(exeEmu, ToolchainManager.FindDuckStation(Directory.GetCurrentDirectory()));
            Assert.Equal(cdrom, new ToolchainManager(Directory.GetCurrentDirectory()).GetCdromMasterPath());
            Assert.Equal(sf2, ConferenciaFerramentas.AcharSoundFont(Directory.GetCurrentDirectory()));
            Assert.Equal(obios, ConferenciaFerramentas.AcharOpenBios(Directory.GetCurrentDirectory()));
        }
        finally
        {
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE", prevPs1);
            Environment.SetEnvironmentVariable("PS1ENGINE_LITE_HOME", prevHome1);
            if (Directory.Exists(fakeLite)) Directory.Delete(fakeLite, recursive: true);
        }
    }
}
