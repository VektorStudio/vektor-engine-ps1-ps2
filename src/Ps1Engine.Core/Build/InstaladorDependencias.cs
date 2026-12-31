using System.Diagnostics;
using System.Text;
using Ps1Engine.Core.Ps2.Captura;

namespace Ps1Engine.Core.Build;

/// <summary>Uma dependência externa/opcional do Studio Lite que pode ser instalada com 1 clique.</summary>
public sealed record DependenciaInstalavel(
    string Id,
    string Nome,
    string Descricao,
    bool Obrigatoria,
    bool Instalada,
    string ComandoExecutavel,
    string[] Argumentos,
    string? WingetId = null,
    string? AptPacote = null,
    string DicaManual = "");

/// <summary>
/// Verifica e instala com 1 clique todas as dependências externas/opcionais de PS1 e PS2
/// tanto no <b>Windows</b> (via <c>winget</c> / scripts SHA-256 do repositório) quanto no
/// <b>Debian/Ubuntu/Mint</b> (via <c>pkexec apt-get</c> / <c>apt-get</c>).
/// </summary>
public static class InstaladorDependencias
{
    public static IReadOnlyList<DependenciaInstalavel> Listar(bool ehPs2, string raiz) =>
        OperatingSystem.IsWindows() ? ListarWindows(ehPs2, raiz) : ListarLinux(ehPs2, raiz);

    public static IReadOnlyList<DependenciaInstalavel> ListarWindows(bool ehPs2, string raiz)
    {
        var lista = new List<DependenciaInstalavel>();
        string? appPasta = AppCelular.Pasta(raiz);

        // Visual C++ Redistributable (Play!, DuckStation, PCSX2, OpenMVS, COLMAP)
        bool temVc = File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "vcruntime140_1.dll"));
        lista.Add(new DependenciaInstalavel(
            "vcredist",
            "Visual C++ Redistributable (x64)",
            ehPs2 ? "Necessário para Play!, PCSX2, COLMAP e OpenMVS" : "Necessário para DuckStation, COLMAP e OpenMVS",
            Obrigatoria: true,
            Instalada: temVc,
            ComandoExecutavel: "winget",
            Argumentos: ["install", "--id", "Microsoft.VCRedist.2015+.x64", "-e", "--accept-package-agreements", "--accept-source-agreements", "--silent"],
            WingetId: "Microsoft.VCRedist.2015+.x64",
            DicaManual: "https://aka.ms/vs/17/release/vc_redist.x64.exe"));

        // Android Platform Tools (adb) para instalar PS2Scan3D v1.9 pelo cabo USB
        bool temAdb = appPasta != null ? AppCelular.Adb(appPasta) != null : AcharNoPath("adb.exe") != null;
        lista.Add(new DependenciaInstalavel(
            "adb",
            "Android Platform Tools (adb)",
            "Instalar o app PS2Scan3D (v1.9) no celular pelo cabo USB",
            Obrigatoria: false,
            Instalada: temAdb,
            ComandoExecutavel: "winget",
            Argumentos: ["install", "--id", "Google.PlatformTools", "-e", "--accept-package-agreements", "--accept-source-agreements", "--silent"],
            WingetId: "Google.PlatformTools",
            DicaManual: "Sem cabo, use o botão \"📡 Enviar atualização via Wi-Fi\" no app."));

        if (ehPs2)
        {
            bool temPcsx2 = Ps1Engine.Core.Ps2.Ps2Ferramentas.Pcsx2Status().Pronta;
            lista.Add(new DependenciaInstalavel(
                "pcsx2",
                "PCSX2 (Emulador PS2 extra)",
                "Testar jogos PS2 além do Play! portátil já embutido",
                Obrigatoria: false,
                Instalada: temPcsx2,
                ComandoExecutavel: "winget",
                Argumentos: ["install", "--id", "PCSX2Team.PCSX2", "-e", "--accept-package-agreements", "--accept-source-agreements", "--silent"],
                WingetId: "PCSX2Team.PCSX2",
                DicaManual: "https://pcsx2.net/downloads/"));
        }

        bool temGit = AcharNoPath("git.exe") != null;
        lista.Add(new DependenciaInstalavel(
            "git",
            "Git",
            "Necessário para baixar e atualizar módulos/repositórios opcionais de IA",
            Obrigatoria: false,
            Instalada: temGit,
            ComandoExecutavel: "winget",
            Argumentos: ["install", "--id", "Git.Git", "-e", "--accept-package-agreements", "--accept-source-agreements", "--silent"],
            WingetId: "Git.Git",
            DicaManual: "https://git-scm.com/download/win"));

        bool temPython = AcharNoPath("python.exe") != null || File.Exists(Path.Combine(raiz, "tools", "python", "python.exe"));
        lista.Add(new DependenciaInstalavel(
            "python",
            "Python 3.12",
            "Captura webcam, FreeMoCap, fotogrametria e workers de IA",
            Obrigatoria: false,
            Instalada: temPython,
            ComandoExecutavel: "winget",
            Argumentos: ["install", "--id", "Python.Python.3.12", "-e", "--accept-package-agreements", "--accept-source-agreements", "--silent"],
            WingetId: "Python.Python.3.12",
            DicaManual: "https://www.python.org/downloads/windows/"));

        bool temBlender = AcharNoPath("blender.exe") != null || Directory.Exists(@"C:\Program Files\Blender Foundation");
        lista.Add(new DependenciaInstalavel(
            "blender",
            "Blender",
            "Assar oclusão de ambiente, conversão de malhas e scripts 3D",
            Obrigatoria: false,
            Instalada: temBlender,
            ComandoExecutavel: "winget",
            Argumentos: ["install", "--id", "BlenderFoundation.Blender", "-e", "--accept-package-agreements", "--accept-source-agreements", "--silent"],
            WingetId: "BlenderFoundation.Blender",
            DicaManual: "https://www.blender.org/download/"));

        string scriptFoto = Path.Combine(raiz, "tools", "fotogrametria_setup", "instalar.sh");
        bool temFoto = File.Exists(Path.Combine(raiz, "tools", "fotogrametria", "colmap", "COLMAP.bat")) ||
                       Directory.Exists(Path.Combine(raiz, "tools", "fotogrametria", "colmap"));
        string? bash = AcharBashWindows();
        if (File.Exists(scriptFoto) && bash != null)
        {
            lista.Add(new DependenciaInstalavel(
                "fotogrametria",
                "COLMAP + OpenMVS (Fotogrametria)",
                "Reconstrução 3D exata de pessoas e objetos a partir das fotos do celular",
                Obrigatoria: false,
                Instalada: temFoto,
                ComandoExecutavel: bash,
                Argumentos: [scriptFoto.Replace('\\', '/')],
                DicaManual: "Execute sh tools/fotogrametria_setup/instalar.sh no Git Bash."));
        }

        return lista;
    }

    public static IReadOnlyList<DependenciaInstalavel> ListarLinux(bool ehPs2, string raiz)
    {
        var itens = new List<(string Id, string Nome, string Desc, bool Obrig, string Bin, string Apt)>
        {
            ("make", "GNU make", "Compilar projetos PS1/PS2", true, "make", "make"),
            ("python3", "Python 3 + venv/pip", "Masterização CD-ROM, captura e scripts IA", true, "python3", "python3 python3-venv python3-pip"),
            ("ffmpeg", "FFmpeg", "Vídeos, áudio e cutscenes", true, "ffmpeg", "ffmpeg"),
            ("curl", "curl + unzip", "Downloads e extração automática de pacotes", true, "curl", "curl unzip"),
            ("git", "Git", "Baixar módulos opcionais de IA", false, "git", "git"),
            ("adb", "Android Platform Tools (adb)", "Instalar o app PS2Scan3D (v1.9) via cabo USB", false, "adb", "adb"),
            ("blender", "Blender", "Conversão 3D, bake e scripts", false, "blender", "blender"),
        };
        if (ehPs2)
        {
            itens.Add(("lua5.4", "Lua 5.4", "Validar scripts Lua antes do build PS2", false, "lua5.4", "lua5.4"));
        }

        var lista = new List<DependenciaInstalavel>();
        bool temPkexec = AcharNoPath("pkexec") != null;
        foreach (var (id, nome, desc, obrig, bin, apt) in itens)
        {
            bool ok = AcharNoPath(bin) != null;
            string[] pkgs = apt.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string cmd = temPkexec ? "pkexec" : "apt-get";
            string[] args = temPkexec
                ? ["apt-get", "install", "-y", .. pkgs]
                : ["install", "-y", .. pkgs];
            lista.Add(new DependenciaInstalavel(
                id, nome, desc, obrig, ok, cmd, args, AptPacote: apt,
                DicaManual: $"sudo apt-get install -y {apt}"));
        }
        return lista;
    }

    public static async Task<(bool Ok, string Saida)> InstalarAsync(
        DependenciaInstalavel dep,
        Action<string>? progresso = null,
        CancellationToken ct = default)
    {
        if (dep.Instalada) return (true, $"✔ {dep.Nome} já está instalado.");

        if (OperatingSystem.IsWindows() && dep.ComandoExecutavel == "winget" && AcharNoPath("winget.exe") == null)
            return (false, $"✖ O winget não está disponível neste Windows. Instale manualmente: {dep.DicaManual}");

        progresso?.Invoke($"⬇ Instalando {dep.Nome}…");
        var psi = new ProcessStartInfo(dep.ComandoExecutavel)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string a in dep.Argumentos) psi.ArgumentList.Add(a);

        try
        {
            using var p = Process.Start(psi) ?? throw new InvalidOperationException($"Não iniciou {dep.ComandoExecutavel}.");
            var sb = new StringBuilder();
            p.OutputDataReceived += (_, e) => { if (e.Data != null) { lock (sb) sb.AppendLine(e.Data); progresso?.Invoke(e.Data); } };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) { lock (sb) sb.AppendLine(e.Data); progresso?.Invoke(e.Data); } };
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            await p.WaitForExitAsync(ct).ConfigureAwait(false);
            string saida = sb.ToString();
            if (p.ExitCode == 0)
                return (true, $"✔ {dep.Nome} instalado com sucesso!");
            return (false, $"✖ Falha ao instalar {dep.Nome} (código {p.ExitCode}). Dica: {dep.DicaManual}\n{string.Join("\n", saida.Split('\n').TakeLast(6))}");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return (false, $"✖ {dep.Nome}: {ex.Message}. Dica: {dep.DicaManual}");
        }
    }

    public static async Task<(int Ok, int Falhas, string Resumo)> InstalarTodasFaltantesAsync(
        bool ehPs2,
        string raiz,
        Action<string>? progresso = null,
        CancellationToken ct = default)
    {
        var faltantes = Listar(ehPs2, raiz).Where(d => !d.Instalada).ToList();
        if (faltantes.Count == 0) return (0, 0, "✔ Todas as dependências já estão instaladas!");

        int ok = 0, falhas = 0;
        var linhas = new List<string>();
        foreach (DependenciaInstalavel dep in faltantes)
        {
            ct.ThrowIfCancellationRequested();
            var (sucesso, msg) = await InstalarAsync(dep, progresso, ct).ConfigureAwait(false);
            if (sucesso) ok++; else falhas++;
            linhas.Add(msg);
        }
        return (ok, falhas, $"Resumo: {ok} instalada(s), {falhas} falha(s).\n" + string.Join("\n", linhas));
    }

    private static string? AcharNoPath(string exe)
    {
        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string cand = Path.Combine(dir.Trim(), exe);
                if (File.Exists(cand)) return cand;
            }
            catch (ArgumentException) { }
        }
        return null;
    }

    private static string? AcharBashWindows()
    {
        string[] candidatos =
        [
            @"C:\Program Files\Git\bin\bash.exe",
            @"C:\Program Files (x86)\Git\bin\bash.exe",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Git", "bin", "bash.exe"),
        ];
        return candidatos.FirstOrDefault(File.Exists) ?? AcharNoPath("bash.exe");
    }
}
