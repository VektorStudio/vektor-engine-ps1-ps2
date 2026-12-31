using System.Text.RegularExpressions;
using Ps1Engine.Core.Common;

namespace Ps1Engine.Core.Build;

/// <summary>Status resumido de um target (compatível com a CLI).</summary>
public sealed class ToolchainStatus
{
    public bool IsAvailable { get; set; }
    public string CompilerPath { get; set; } = string.Empty;
    public string? MissingReason { get; set; }
}

/// <summary>Uma ferramenta localizada e EXECUTADA (versão lida da saída real de --version).</summary>
public sealed record ToolInfo(string Name, string? Path, string? Version, string? Problem)
{
    public bool Ok => Path != null && Problem == null;
}

/// <summary>Relatório da toolchain do PS1.</summary>
public sealed class Ps1ToolchainReport
{
    public ToolInfo Gcc { get; init; } = new("mipsel-none-elf-gcc", null, null, "não verificado");
    public ToolInfo Make { get; init; } = new("make", null, null, "não verificado");
    public ToolInfo Python { get; init; } = new("python", null, null, "não verificado");
    public ToolInfo Elf2Exe { get; init; } = new("elf2exe", null, null, "não verificado");
    public bool Ready => Gcc.Ok && Make.Ok && Python.Ok && Elf2Exe.Ok;
    public IEnumerable<ToolInfo> All => [Gcc, Make, Python, Elf2Exe];

    /// <summary>PATH com as pastas do GCC MIPS, do make e do Python na frente (para rodar o Makefile).</summary>
    public string BuildPath(string currentPath)
    {
        var dirs = All.Where(t => t.Path != null).Select(t => System.IO.Path.GetDirectoryName(t.Path!)!).Distinct();
        return string.Join(System.IO.Path.PathSeparator, dirs.Append(currentPath));
    }
}

/// <summary>
/// Localiza e verifica a toolchain do PS1 executando cada ferramenta (bug R-03: antes só checava um caminho
/// fixo que nem existia). Ordem de busca do GCC: variável PS1_GCC_BIN → tools/toolchains/ps1/bin → PATH →
/// %USERPROFILE%/Downloads/gcc-mipsel-none-elf-12.3.0-windows/bin. O PS2 (engine separada) é checado por Ps2.Ps2Ferramentas.
/// </summary>
public sealed partial class ToolchainManager
{
    private readonly string _root;

    public ToolchainManager(string? workspaceRoot = null)
    {
        _root = workspaceRoot ?? WorkspaceLocator.FindRoot() ?? Directory.GetCurrentDirectory();
    }

    public string WorkspaceRoot => _root;

    /// <summary>O conversor ELF → PS-EXE (o elf2x do PSn00bSDK): o da variável ELF2EXE (o container Linux; o Makefile do
    /// jogo aceita a mesma variável), o do pacote PS1 Lite (<c>bin/elf2exe.exe</c>), senão o tools/elf2exe.exe do Windows.</summary>
    public string GetElf2ExePath()
    {
        if (Environment.GetEnvironmentVariable("ELF2EXE") is { Length: > 0 } e && File.Exists(e)) return e;
        string exeName = OperatingSystem.IsWindows() ? "elf2exe.exe" : "elf2exe";
        if (AtualizarEngine.LiteHomePs1() is { } lite)
        {
            string liteBin = Path.Combine(lite, "bin", exeName);
            if (File.Exists(liteBin)) return liteBin;
        }
        string localBin = Path.Combine(AppContext.BaseDirectory, "bin", exeName);
        if (File.Exists(localBin)) return localBin;
        return Environment.GetEnvironmentVariable("ELF2EXE") is { Length: > 0 } raw ? raw
            : Path.Combine(_root, "tools", exeName);
    }

    /// <summary>O script masterizador de CD-ROM (<c>cdrom_master.py</c>): Lite (<c>bin/</c>), AppContext ou repositório.</summary>
    public string GetCdromMasterPath()
    {
        if (AtualizarEngine.LiteHomePs1() is { } lite)
        {
            string liteBin = Path.Combine(lite, "bin", "cdrom_master.py");
            if (File.Exists(liteBin)) return liteBin;
        }
        string localBin = Path.Combine(AppContext.BaseDirectory, "bin", "cdrom_master.py");
        if (File.Exists(localBin)) return localBin;
        return Path.Combine(_root, "tools", "cdrom_master.py");
    }

    /// <summary>Localiza o executável do DuckStation priorizando a cópia portátil do pacote Lite.</summary>
    public static string? FindDuckStation(string? root = null, string? configuredPath = null)
    {
        string exeName = OperatingSystem.IsWindows() ? "duckstation-qt-x64-ReleaseLTCG.exe" : "duckstation-qt";
        var candidatos = new List<string?>
        {
            Environment.GetEnvironmentVariable("PS1ENGINE_DUCKSTATION"),
            AtualizarEngine.LiteHomePs1() is { } lite ? Path.Combine(lite, "tools", "emuladores", "duckstation", exeName) : null,
            Path.Combine(AppContext.BaseDirectory, "tools", "emuladores", "duckstation", exeName),
            root != null ? Path.Combine(root, "tools", "emuladores", "duckstation", exeName) : null,
            configuredPath,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DuckStation", exeName),
        };
        foreach (string pDir in PathDirs())
            candidatos.Add(Path.Combine(pDir.Trim('"'), exeName));
        if (!OperatingSystem.IsWindows())
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            candidatos.Add("/usr/bin/duckstation-qt");
            candidatos.Add("/usr/local/bin/duckstation-qt");
            candidatos.Add("/opt/duckstation/duckstation-qt");
            candidatos.Add(Path.Combine(home, ".local", "bin", "duckstation-qt"));
        }
        return candidatos.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p));
    }

    public Ps1ToolchainReport CheckPs1()
    {
        string exe = OperatingSystem.IsWindows() ? ".exe" : string.Empty;
        string appTools = Path.Combine(AppContext.BaseDirectory, "tools");
        string userTools = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VektorEngineLite", "tools");
        string? liteHome = AtualizarEngine.LiteHomePs1();
        var gccDirs = new List<string?>
        {
            Environment.GetEnvironmentVariable("PS1_GCC_BIN"),
            liteHome is null ? null : Path.Combine(liteHome, "tools", "toolchains", "ps1", "bin"),
            Path.Combine(appTools, "toolchains", "ps1", "bin"),
            Path.Combine(userTools, "toolchains", "ps1", "bin"),
            Path.Combine(_root, "tools", "toolchains", "ps1", "bin"),
        };
        gccDirs.AddRange(PathDirs());
        gccDirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "gcc-mipsel-none-elf-12.3.0-windows", "bin"));

        var makeDirs = new List<string?>
        {
            liteHome is null ? Path.Combine(appTools, "make") : Path.Combine(liteHome, "tools", "make"),
            Path.Combine(appTools, "make"),
            Path.Combine(userTools, "make"),
            @"C:\w64devkit\bin",
        };
        makeDirs.AddRange(PathDirs());
        string elf2exe = GetElf2ExePath();

        ToolInfo python = Probe("python", new List<string?> { liteHome is null ? null : Path.Combine(liteHome, "tools", "python"), Path.Combine(appTools, "python"), Path.Combine(userTools, "python") }.Concat(PathDirs()), (OperatingSystem.IsWindows() ? "python" : "python3") + exe, ["--version"]);
        if (!python.Ok && !OperatingSystem.IsWindows())
        {
            // Debian/Ubuntu trazem o python3; algumas distros só têm o alias "python"
            ToolInfo alt = Probe("python", PathDirs(), "python", ["--version"]);
            if (alt.Ok) python = alt;
        }

        return new Ps1ToolchainReport
        {
            Gcc = Probe("mipsel-none-elf-gcc", gccDirs, "mipsel-none-elf-gcc" + exe, ["--version"]),
            Make = Probe("make", makeDirs, "make" + exe, ["--version"]),
            Python = python,
            Elf2Exe = File.Exists(elf2exe)
                ? new ToolInfo("elf2exe", elf2exe, "presente", null)
                : new ToolInfo("elf2exe", null, null, $"não encontrado em {elf2exe}"),
        };
    }

    /// <summary>Compatibilidade com a CLI: resume o relatório em um ToolchainStatus.</summary>
    public ToolchainStatus CheckPlatformToolchain(EnginePlatform platform)
    {
        if (platform == EnginePlatform.PlayStation2)
        {
            // a engine de PS2 é separada (engines/ps2, ferramentas em tools/ps2): ver Ps2.Ps2Ferramentas
            var ps2 = new Ps1Engine.Core.Ps2.Ps2Ferramentas(_root);
            List<Ps1Engine.Core.Ps2.Ps2Ferramenta> st = ps2.Status();
            return new ToolchainStatus
            {
                IsAvailable = st.All(s => s.Pronta),
                CompilerPath = File.Exists(ps2.GccEe) ? ps2.GccEe : string.Empty,
                MissingReason = st.All(s => s.Pronta) ? null : string.Join("; ", st.Where(s => !s.Pronta).Select(s => $"{s.Nome}: {s.Detalhe}")),
            };
        }
        Ps1ToolchainReport r = CheckPs1();
        return new ToolchainStatus
        {
            IsAvailable = r.Ready,
            CompilerPath = r.Gcc.Path ?? string.Empty,
            MissingReason = r.Ready ? null : string.Join("; ", r.All.Where(t => !t.Ok).Select(t => $"{t.Name}: {t.Problem}")),
        };
    }

    public static string GetPs1DefaultFlags() =>
        "-O2 -march=r3000 -mabi=32 -EL -msoft-float -mno-hard-float -mno-gpopt -nostdlib -G0 -fno-builtin -Wdouble-promotion -D__NO_FLOAT__";

    private static string[] PathDirs() =>
        (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

    private static ToolInfo Probe(string name, IEnumerable<string?> dirs, string fileName, string[] versionArgs)
    {
        string? found = dirs.Where(d => !string.IsNullOrWhiteSpace(d))
                            .Select(d => Path.Combine(d!.Trim('"'), fileName))
                            .FirstOrDefault(File.Exists);
        if (found == null)
        {
            return new ToolInfo(name, null, null, "não encontrado");
        }
        ProcessResult r = ProcessRunner.Run(found, versionArgs, null, TimeSpan.FromSeconds(20));
        if (!r.Succeeded)
        {
            return new ToolInfo(name, found, null, r.StartError ?? (r.TimedOut ? "timeout ao executar --version" : $"--version saiu com código {r.ExitCode}"));
        }
        string first = r.CombinedOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? string.Empty;
        Match m = VersionRegex().Match(first);
        return new ToolInfo(name, found, m.Success ? m.Value : first, null);
    }

    [GeneratedRegex(@"\d+\.\d+(\.\d+)?")]
    private static partial Regex VersionRegex();
}

/// <summary>Localiza a raiz do repositório (pasta que contém Ps1EngineStudio.sln).</summary>
public static class WorkspaceLocator
{
    public const string SolutionFile = "Ps1EngineStudio.sln";

    public static string? FindRoot(string? start = null)
    {
        foreach (string? s in new[] { start, Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            if (string.IsNullOrWhiteSpace(s))
            {
                continue;
            }
            var dir = new DirectoryInfo(Path.GetFullPath(s));
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, SolutionFile)))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
        }
        return null;
    }
}
