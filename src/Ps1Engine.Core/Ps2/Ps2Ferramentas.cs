using System.Runtime.InteropServices;

namespace Ps1Engine.Core.Ps2;

/// <summary>Uma ferramenta do PS2 e se está pronta.</summary>
public sealed record Ps2Ferramenta(string Nome, string Caminho, bool Pronta, string Detalhe);

/// <summary>
/// As ferramentas da engine de PS2 (só do PS2; nada aqui serve ao PS1). Ficam em <c>tools/ps2/</c>, fora do git,
/// instaladas por <c>tools/ps2_setup/instalar.sh</c>:
/// <list type="bullet">
/// <item><b>ps2dev</b> (<c>tools/ps2/ps2dev/ps2dev</c>): os compiladores do EE (mips64r5900el-ps2-elf-gcc) e do IOP
/// (mipsel-none-elf-gcc), o ps2sdk (AFL-2.0) e o gsKit; a versão pronta para Windows é de 32 bits (MSYS2) e precisa
/// das DLLs do MinGW de 32 bits ao lado (<c>tools/ps2_setup/msys_dlls.py</c>);</item>
/// <item><b>Play!</b> (<c>tools/ps2/play/Play.exe</c>, BSD): o emulador dos testes; tem BIOS própria (não precisa da
/// BIOS do console) e abre um ELF direto (<c>--elf</c>); a pasta <c>vfs/host</c> dele é o <c>host:</c> do jogo;</item>
/// <item><b>make</b>: o mesmo do PS1 (w64devkit). O make não aceita espaços nos caminhos: tudo vai pelo nome curto do
/// Windows (8.3).</item>
/// </list>
/// </summary>
public sealed class Ps2Ferramentas
{
    public string RepoRoot { get; }

    public Ps2Ferramentas(string repoRoot)
    {
        RepoRoot = repoRoot;
    }

    /// <summary>Pasta do pacote PS2 Lite quando presente (<c>PS2ENGINE_LITE_HOME</c> ou ao lado do executável).</summary>
    public static string? ResolverLiteHome()
    {
        string? env = Environment.GetEnvironmentVariable("PS2ENGINE_LITE_HOME");
        string[] candidatos = env is { Length: > 0 }
            ? [env, AppContext.BaseDirectory]
            : Environment.GetEnvironmentVariable("PS2ENGINE_LITE") == "1"
                ? [AppContext.BaseDirectory]
                : [];
        foreach (string c in candidatos)
        {
            string full = Path.GetFullPath(c);
            if (File.Exists(Path.Combine(full, "lib", "variantes.json")) &&
                Directory.Exists(Path.Combine(full, "include")))
            {
                return full;
            }
        }
        return null;
    }

    public string? LiteHome => ResolverLiteHome() ?? (File.Exists(Path.Combine(RepoRoot, "lib", "variantes.json")) ? RepoRoot : null);

    public string? PastaModeloLite => LiteHome is { } l ? Path.Combine(l, "templates", "starter") : null;

    /// <summary>O ps2dev: o da variável PS2DEV quando ela aponta uma pasta (o container Linux, docker/linux-ci), senão o de
    /// tools/ps2 (no Windows) ou o da pasta de dados do usuário da Lite.</summary>
    public string Ps2Dev
    {
        get
        {
            if (Environment.GetEnvironmentVariable("PS2DEV") is { Length: > 0 } e && Directory.Exists(e)) return e;
            string? liteHome = LiteHome;
            string appDev = Path.Combine(AppContext.BaseDirectory, "tools", "ps2", "ps2dev", "ps2dev");
            if (Directory.Exists(appDev)) return appDev;
            if (liteHome is { } liteDev)
            {
                string packagedDev = Path.Combine(liteDev, "tools", "ps2", "ps2dev", "ps2dev");
                if (Directory.Exists(packagedDev)) return packagedDev;
            }
            string repoDev = Path.Combine(RepoRoot, "tools", "ps2", "ps2dev", "ps2dev");
            if (Directory.Exists(repoDev)) return repoDev;
            if (!OperatingSystem.IsWindows())
            {
                // Linux: o ps2dev oficial costuma ficar em /usr/local/ps2dev ou em ~/ps2dev
                if (Directory.Exists("/usr/local/ps2dev")) return "/usr/local/ps2dev";
                string homeDev = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "ps2dev");
                if (Directory.Exists(homeDev)) return homeDev;
            }
            string localDev = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VektorEngineLite", "tools", "ps2", "ps2dev", "ps2dev");
            return Directory.Exists(localDev) ? localDev : repoDev;
        }
    }

    /// <summary>O nome de um programa no sistema: com ".exe" só no Windows.</summary>
    public static string Exe(string nome) => OperatingSystem.IsWindows() ? nome + ".exe" : nome;
    public string Ps2Sdk => Path.Combine(Ps2Dev, "ps2sdk");
    public string GccEe => Path.Combine(Ps2Dev, "ee", "bin", Exe("mips64r5900el-ps2-elf-gcc"));
    public string Play
    {
        get
        {
            if (Environment.GetEnvironmentVariable("VEKTOR_PS2_PLAY") is { Length: > 0 } e && File.Exists(e)) return e;
            string appPlay = Path.Combine(AppContext.BaseDirectory, "tools", "ps2", "play", Exe("Play"));
            if (File.Exists(appPlay)) return appPlay;
            if (LiteHome is { } lite && File.Exists(Path.Combine(lite, "tools", "ps2", "play", Exe("Play"))))
                return Path.Combine(lite, "tools", "ps2", "play", Exe("Play"));
            string repoPlay = Path.Combine(RepoRoot, "tools", "ps2", "play", Exe("Play"));
            if (File.Exists(repoPlay)) return repoPlay;
            if (!OperatingSystem.IsWindows() && Ps1Engine.Core.Common.SistemaOperacional.EncontrarExecutavelNoPath("Play", "play") is { } playPath) return playPath;
            string localPlay = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VektorEngineLite", "tools", "ps2", "play", Exe("Play"));
            return File.Exists(localPlay) ? localPlay : repoPlay;
        }
    }
    /// <summary>O stub do ps2gdb compilado (tools/ps2_setup/ps2gdb.sh; licença só não comercial: só para depurar).</summary>
    public string Ps2Gdb => Path.Combine(RepoRoot, "tools", "ps2", "ps2gdb");
    public string Modelos => Path.Combine(RepoRoot, "engines", "ps2");

    /// <summary>
    /// O PCSX2 (GPL-3.0, o segundo emulador, opcional): o do usuário em Arquivos de Programas (ou o da variável
    /// PS1ENGINE_PCSX2). Diferente do Play!, ele não tem BIOS própria: precisa da BIOS de um PS2 de verdade na pasta bios
    /// dele (Documentos\PCSX2\bios), que só o dono do console pode tirar do próprio aparelho.
    /// </summary>
    public static string Pcsx2 => Environment.GetEnvironmentVariable("PS1ENGINE_PCSX2") is { Length: > 0 } e ? e
        : OperatingSystem.IsWindows() ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PCSX2", "pcsx2-qt.exe")
        : Ps1Engine.Core.Common.SistemaOperacional.EncontrarExecutavelNoPath("pcsx2-qt", "pcsx2") ?? "/usr/bin/pcsx2-qt";

    /// <summary>A pasta de BIOS do PCSX2 (a do modo normal, em Documentos).</summary>
    public static string Pcsx2Bios => OperatingSystem.IsWindows()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PCSX2", "bios")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "PCSX2", "bios");

    /// <summary>O PCSX2: instalado? com BIOS? (opcional: não conta para o Pronto)</summary>
    public static Ps2Ferramenta Pcsx2Status()
    {
        if (!File.Exists(Pcsx2)) return new Ps2Ferramenta("emulador PCSX2 (opcional)", Pcsx2, false, "não instalado (opcional: o Play! já basta para os testes)");
        bool bios = Directory.Exists(Pcsx2Bios) && Directory.EnumerateFiles(Pcsx2Bios).Any(f => new FileInfo(f).Length >= 4 * 1024 * 1024);
        return new Ps2Ferramenta("emulador PCSX2 (opcional)", Pcsx2, bios,
            bios ? "pronto (com BIOS)" : $"instalado, mas sem a BIOS do PS2 em {Pcsx2Bios}: copie a BIOS tirada do seu console (o PCSX2 não tem BIOS própria)");
    }

    /// <summary>O make (o do w64devkit, o mesmo do PS1).</summary>
    public static string? Make(string? liteHome = null)
    {
        string[] internos =
        [
            Path.Combine(AppContext.BaseDirectory, "tools", "make"),
            Path.Combine(liteHome ?? ResolverLiteHome() ?? AppContext.BaseDirectory, "tools", "make"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VektorEngineLite", "tools", "make"),
            @"C:\w64devkit\bin",
        ];
        foreach (string d in internos.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)))
        {
            if (d.Length == 0) continue;
            string f = Path.Combine(d, OperatingSystem.IsWindows() ? "make.exe" : "make");
            if (File.Exists(f)) return f;
        }
        return null;
    }

    /// <summary>A pasta "host:" do Play! (onde o jogo grava o registro dos autotestes).</summary>
    public static string PastaHostPlay() => OperatingSystem.IsWindows()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Play Data Files", "vfs", "host")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share", "Play Data Files", "vfs", "host");

    /// <summary>Localiza o executável lua.exe (validador offline) no pacote Lite ou no repositório.</summary>
    public static string? FindLuaPc(string? root = null)
    {
        string exe = Exe("lua");
        string?[] candidatos =
        [
            Environment.GetEnvironmentVariable("PS1ENGINE_LUA_PC"),
            Path.Combine(AppContext.BaseDirectory, "tools", "ps2", "lua_pc", exe),
            ResolverLiteHome() is { } l ? Path.Combine(l, "tools", "ps2", "lua_pc", exe) : null,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VektorEngineLite", "tools", "ps2", "lua_pc", exe),
            root != null ? Path.Combine(root, "tools", "ps2", "lua_pc", exe) : null,
        ];
        string? achado = candidatos.FirstOrDefault(p => p != null && File.Exists(p));
        if (achado == null && !OperatingSystem.IsWindows())
            achado = Ps1Engine.Core.Common.SistemaOperacional.EncontrarExecutavelNoPath("lua5.4", "lua5.3", "lua");
        return achado;
    }

    /// <summary>Localiza o script validar.lua no pacote Lite ou no repositório.</summary>
    public static string? FindValidadorLua(string? root = null)
    {
        string?[] candidatos =
        [
            Path.Combine(AppContext.BaseDirectory, "tools", "ps2_lua", "validar.lua"),
            ResolverLiteHome() is { } l ? Path.Combine(l, "tools", "ps2_lua", "validar.lua") : null,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VektorEngineLite", "tools", "ps2_lua", "validar.lua"),
            root != null ? Path.Combine(root, "tools", "ps2_lua", "validar.lua") : null,
        ];
        return candidatos.FirstOrDefault(p => p != null && File.Exists(p));
    }

    /// <summary>Localiza o executável ps2servidor.exe (servidor UDP autoritativo) no pacote Lite ou no build do workspace.</summary>
    public static string? FindPs2Servidor(string? root = null)
    {
        string exe = Exe("ps2servidor");
        string?[] candidatos =
        [
            Path.Combine(AppContext.BaseDirectory, "bin", exe),
            ResolverLiteHome() is { } l ? Path.Combine(l, "bin", exe) : null,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VektorEngineLite", "bin", exe),
            root != null ? Path.Combine(root, "bin", exe) : null,
            root != null ? Path.Combine(root, "tools", "bin", exe) : null,
            root != null ? Path.Combine(root, "src", "Ps2Servidor", "bin", "Release", "net8.0", exe) : null,
        ];
        return candidatos.FirstOrDefault(p => p != null && File.Exists(p));
    }

    public List<Ps2Ferramenta> Status()
    {
        bool lite = LiteHome != null;
        string dicaDev = !OperatingSystem.IsWindows()
            ? "falta: instale o ps2dev em /usr/local/ps2dev ou defina a variável PS2DEV"
            : lite ? @"falta: verifique tools\ps2\ps2dev\ps2dev\ na raiz do PS2 Lite" : "falta: rode sh tools/ps2_setup/instalar.sh";
        string dicaDll = lite ? @"falta: verifique as DLLs MinGW 32 bits em tools\ps2\ps2dev\ps2dev\ee\bin\" : "falta: rode python tools/ps2_setup/msys_dlls.py tools/ps2/ps2dev/ps2dev";
        string dicaPlay = !OperatingSystem.IsWindows()
            ? "falta: instale o emulador Play! no PATH (/usr/bin/Play) ou defina VEKTOR_PS2_PLAY"
            : lite ? @"falta: verifique tools\ps2\play\Play.exe na raiz do PS2 Lite" : "falta: rode sh tools/ps2_setup/instalar.sh";
        Ps2Ferramenta F(string nome, string caminho, string falta) => new(nome, caminho, File.Exists(caminho), File.Exists(caminho) ? "pronto" : falta);
        string? make = Make(LiteHome);
        var r = new List<Ps2Ferramenta>
        {
            F("compilador do EE (ps2dev)", GccEe, dicaDev),
            F("ps2sdk", Path.Combine(Ps2Sdk, "samples", "Makefile.eeglobal"), dicaDev),
        };
        // as DLLs do MinGW de 32 bits só existem no ps2dev do Windows (o do Linux, no container Linux, não precisa)
        if (OperatingSystem.IsWindows())
            r.Add(F("DLLs do MinGW 32 bits", Path.Combine(Ps2Dev, "ee", "bin", "libgcc_s_dw2-1.dll"), dicaDll));
        r.Add(F(NomePlay, Play, dicaPlay));
        r.Add(new Ps2Ferramenta("make", make ?? "make", make != null, make != null ? "pronto" : @"falta: verifique tools\make\make.exe (ou o make do w64devkit)"));
        return r;
    }

    private const string NomePlay = "emulador Play!";

    /// <summary>Pronto para compilar: tudo menos o emulador (o container Linux compila sem o Play!; rodar o jogo precisa dele).</summary>
    public bool ProntoParaCompilar => Status().Where(s => s.Nome != NomePlay).All(s => s.Pronta);

    public bool Pronto => Status().All(s => s.Pronta);

    /// <summary>As ferramentas opcionais (não contam para o Pronto): o PCSX2 e o par ps2link/ps2client do console real.</summary>
    public List<Ps2Ferramenta> Opcionais()
    {
        string link = Ps2Console.Ps2Link(this), cli = Ps2Console.Ps2Client(this);
        return
        [
            Pcsx2Status(),
            new("ps2link (o jogo num PS2 de verdade)", link, File.Exists(link), File.Exists(link) ? "pronto" : "falta: rode sh tools/ps2_setup/ps2link.sh"),
            new("ps2client (o lado do PC do ps2link)", cli, File.Exists(cli), File.Exists(cli) ? "pronto" : "falta: vem no ps2dev (sh tools/ps2_setup/instalar.sh)"),
        ];
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetShortPathNameW")]
    private static extern uint GetShortPathNameW(string longPath, [Out] char[] shortPath, uint bufferSize);

    /// <summary>
    /// O caminho sem espaços (o nome curto 8.3 do Windows), com "/" (o make e o sh gostam). Erro claro se não houver
    /// nome curto (volume sem 8.3) e o caminho tiver espaço.
    /// </summary>
    public static string SemEspacos(string path)
    {
        string full = Path.GetFullPath(path);
        if (!full.Contains(' ', StringComparison.Ordinal)) return full.Replace('\\', '/');
        if (OperatingSystem.IsWindows())
        {
            var buf = new char[1024];
            uint n = GetShortPathNameW(full, buf, (uint)buf.Length);
            string s = n > 0 && n < buf.Length ? new string(buf, 0, (int)n) : "";
            if (s.Length > 0 && !s.Contains(' ', StringComparison.Ordinal)) return s.Replace('\\', '/');
        }
        throw new InvalidOperationException($"O caminho tem espaço e o Windows não deu um nome curto para ele: {full}. Mova o projeto para uma pasta sem espaços.");
    }

    /// <summary>As variáveis do ps2dev para o make (PS2DEV, PS2SDK e o PATH com os compiladores e as DLLs).</summary>
    public Dictionary<string, string> Ambiente()
    {
        string dev = SemEspacos(Ps2Dev);
        string path = string.Join(Path.PathSeparator, new[] { Path.Combine(dev, "bin"), Path.Combine(dev, "ee", "bin"), Path.Combine(dev, "iop", "bin") }
            .Select(p => p.Replace('/', Path.DirectorySeparatorChar)));
        string? make = Make(LiteHome);
        if (make != null) path += Path.PathSeparator + Path.GetDirectoryName(make);
        return new Dictionary<string, string>
        {
            ["PS2DEV"] = dev,
            ["PS2SDK"] = dev + "/ps2sdk",
            ["GSKIT"] = dev + "/gsKit",
            ["PATH"] = path + Path.PathSeparator + (Environment.GetEnvironmentVariable("PATH") ?? ""),
        };
    }
}
