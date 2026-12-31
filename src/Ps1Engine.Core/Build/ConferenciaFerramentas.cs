using Ps1Engine.Core.Common;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Video;
using Ps1Engine.Core.Video.Editing;

namespace Ps1Engine.Core.Build;

/// <summary>Uma ferramenta conferida: o nome, para que serve, se está no lugar e o que fazer quando falta.</summary>
public sealed record FerramentaConferida(string Nome, string ParaQue, bool Pronta, string Detalhe);

/// <summary>
/// A conferência das ferramentas que ficam fora do git (07/11/2026): o Studio a roda ao abrir e avisa o que falta, para
/// que uma pasta apagada (DT-450: o FFmpeg e o psxavenc sumiram sem aviso) apareça na hora, e não só quando o build
/// reprovar. Separa PS1 e PS2 para que o pacote PS1 Lite nunca cobre ferramentas de PS2 e vice-versa.
/// </summary>
public static class ConferenciaFerramentas
{
    public static List<FerramentaConferida> Conferir(string raiz)
    {
        bool somentePs1 = Environment.GetEnvironmentVariable("PS1ENGINE_LITE") == "1" && Environment.GetEnvironmentVariable("PS2ENGINE_LITE") != "1";
        bool somentePs2 = Environment.GetEnvironmentVariable("PS2ENGINE_LITE") == "1" && Environment.GetEnvironmentVariable("PS1ENGINE_LITE") != "1";
        if (somentePs1) return ConferirPs1(raiz);
        if (somentePs2) return ConferirPs2(raiz);

        var r = new List<FerramentaConferida>();
        r.AddRange(ConferirPs1(raiz));
        foreach (FerramentaConferida f in ConferirPs2(raiz))
            if (!r.Any(x => x.Nome.Equals(f.Nome, StringComparison.OrdinalIgnoreCase)))
                r.Add(f);
        return r;
    }

    public static List<EventoDiagnosticoEngine> ConferirEventos(string raiz)
    {
        bool somentePs1 = Environment.GetEnvironmentVariable("PS1ENGINE_LITE") == "1" && Environment.GetEnvironmentVariable("PS2ENGINE_LITE") != "1";
        bool somentePs2 = Environment.GetEnvironmentVariable("PS2ENGINE_LITE") == "1" && Environment.GetEnvironmentVariable("PS1ENGINE_LITE") != "1";
        if (somentePs1) return ConferirEventosPs1(raiz);
        if (somentePs2) return ConferirEventosPs2(raiz);

        var evs = new List<EventoDiagnosticoEngine>();
        evs.AddRange(ConferirEventosPs1(raiz));
        foreach (EventoDiagnosticoEngine ev in ConferirEventosPs2(raiz))
            if (!evs.Any(x => x.Codigo == ev.Codigo))
                evs.Add(ev);
        return evs;
    }

    public static List<FerramentaConferida> ConferirPs1(string raiz)
    {
        var r = new List<FerramentaConferida>();
        var tm = new ToolchainManager(raiz);
        Ps1ToolchainReport ps1 = tm.CheckPs1();
        foreach (ToolInfo t in ps1.All)
            r.Add(new FerramentaConferida(t.Name, "compilar o jogo do PS1", t.Ok, t.Ok ? "pronto" : "falta: " + t.Problem));

        string cdrom = tm.GetCdromMasterPath();
        r.Add(new FerramentaConferida("cdrom_master.py", "masterizar disco .bin/.cue do PS1", File.Exists(cdrom),
            File.Exists(cdrom) ? "pronto" : $"falta: não encontrado em {cdrom}"));

        string? cli = Ps1FerramentasCli.AcharPs1cli(raiz);
        r.Add(new FerramentaConferida("ps1cli", "painel de ferramentas e manuais do PS1", cli != null,
            cli != null ? "pronto" : "falta: coloque ps1cli.exe em bin/ ou tools/bin/"));

        string? ff = Ffmpeg.Find(raiz);
        r.Add(new FerramentaConferida("FFmpeg", "vídeos e editor de vídeo", ff != null,
            ff != null ? "pronto" : "falta: ponha o FFmpeg em tools/ffmpeg/bin (ou tools/ffmpeg/<pasta>/bin)"));

        string? psxavenc = VideoEncoder.FindTool(raiz);
        r.Add(new FerramentaConferida("psxavenc", "músicas XA e vídeos STR do PS1", psxavenc != null,
            psxavenc != null ? "pronto" : "falta: ponha o psxavenc em tools/psxavenc/bin"));

        string? sf2 = AcharSoundFont(raiz);
        r.Add(new FerramentaConferida("FluidR3_GM.sf2", "prévia e conversão MIDI", sf2 != null,
            sf2 != null ? "pronto" : "falta: ponha FluidR3_GM.sf2 em tools/soundfonts/"));

        string? emu = ToolchainManager.FindDuckStation(raiz);
        r.Add(new FerramentaConferida("DuckStation", "executar e testar jogos PS1", emu != null,
            emu != null ? "pronto" : "falta: extraia o DuckStation em tools/emuladores/duckstation/ ou instale no sistema"));

        return r;
    }

    public static List<FerramentaConferida> ConferirPs2(string raiz)
    {
        var r = new List<FerramentaConferida>();
        var ps2 = new Ps2Ferramentas(raiz);
        foreach (Ps2Ferramenta f in ps2.Status())
            r.Add(new FerramentaConferida(f.Nome, "compilar e rodar o jogo do PS2", f.Pronta, f.Detalhe));

        string? lua = Ps2Ferramentas.FindLuaPc(raiz);
        string? val = Ps2Ferramentas.FindValidadorLua(raiz);
        r.Add(new FerramentaConferida("Lua PC (validador)", "validar scripts Lua antes do build PS2", lua != null && val != null,
            lua != null && val != null ? "pronto" : @"falta: copie lua.exe e validar.lua para tools\ps2\lua_pc e tools\ps2_lua"));

        string? srv = Ps2Ferramentas.FindPs2Servidor(raiz);
        r.Add(new FerramentaConferida("ps2servidor", "servidor UDP para testes online PS2", srv != null,
            srv != null ? "pronto" : @"falta: copie ps2servidor.exe para bin\"));

        string? ff = Ffmpeg.Find(raiz);
        r.Add(new FerramentaConferida("FFmpeg", "vídeos, editor de vídeo e vídeos do PS2", ff != null,
            ff != null ? "pronto" : "falta: ponha o FFmpeg em tools/ffmpeg/bin (ou tools/ffmpeg/<pasta>/bin)"));

        string? sf2 = AcharSoundFont(raiz);
        r.Add(new FerramentaConferida("FluidR3_GM.sf2", "prévia e conversão MIDI", sf2 != null,
            sf2 != null ? "pronto" : "falta: ponha FluidR3_GM.sf2 em tools/soundfonts/"));

        string link = Ps2Console.Ps2Link(ps2);
        r.Add(new FerramentaConferida("PS2LINK.ELF", "boot e depuração em console PS2 real", File.Exists(link),
            File.Exists(link) ? "pronto" : @"falta: copie PS2LINK.ELF para tools\ps2\ps2link\"));
        return r;
    }

    public static List<EventoDiagnosticoEngine> ConferirEventosPs1(string raiz)
    {
        var evs = new List<EventoDiagnosticoEngine>();
        var tm = new ToolchainManager(raiz);
        Ps1ToolchainReport ps1 = tm.CheckPs1();

        if (!ps1.Gcc.Ok)
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.DepPs1Gcc, SeveridadeDiagnostico.Critico,
                "Compilador PS1 (GCC MIPS)", $"Compilador C do PS1 (mipsel-none-elf-gcc) não encontrado ou inválido: {ps1.Gcc.Problem}.",
                ps1.Gcc.Path ?? Path.Combine(raiz, "tools", "toolchains", "ps1", "bin"),
                @"Reextraia tools\toolchains\ps1\ ou configure a variável PS1_GCC_BIN."));

        if (!ps1.Make.Ok)
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.DepMake, SeveridadeDiagnostico.Critico,
                "GNU make", $"Utilitário GNU make ausente ou falhou: {ps1.Make.Problem}.",
                ps1.Make.Path ?? Path.Combine(raiz, "tools", "make"),
                @"Reextraia tools\make\ completo."));

        if (!ps1.Python.Ok)
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.DepPython, SeveridadeDiagnostico.Critico,
                "Python 3", $"Python portável não encontrado: {ps1.Python.Problem}; geração de CD-ROM (.bin/.cue) bloqueada.",
                ps1.Python.Path ?? Path.Combine(raiz, "tools", "python", "python.exe"),
                @"Inclua Python 3 Windows Embeddable em tools\python\ ou adicione Python ao PATH."));

        string cdrom = tm.GetCdromMasterPath();
        if (!ps1.Elf2Exe.Ok || !File.Exists(cdrom))
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.DepPs1Empacotador, SeveridadeDiagnostico.Critico,
                "Empacotador PS1", $"Ferramenta de empacotamento PS1 ausente ({(!ps1.Elf2Exe.Ok ? "elf2exe.exe" : "cdrom_master.py")}).",
                !ps1.Elf2Exe.Ok ? tm.GetElf2ExePath() : cdrom,
                @"Verifique a pasta bin\ na raiz do PS1 Lite."));

        if (Ps1FerramentasCli.AcharPs1cli(raiz) == null)
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.DepPs1Cli, SeveridadeDiagnostico.Erro,
                "ps1cli.exe", "Ferramenta auxiliar CLI (ps1cli.exe) não encontrada; comandos de ferramentas e manuais falharão.",
                Path.Combine(raiz, "bin", "ps1cli.exe"),
                @"Copie ps1cli.exe para bin\ ou tools\bin\."));

        if (Ffmpeg.Find(raiz) == null)
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.DepFfmpeg, SeveridadeDiagnostico.Erro,
                "FFmpeg", "FFmpeg não encontrado; editor de vídeo, FMV e Vitrine ficarão indisponíveis.",
                Path.Combine(raiz, "tools", "ffmpeg", "bin", "ffmpeg.exe"),
                @"Copie ffmpeg.exe Win64 para tools\ffmpeg\bin\."));

        if (VideoEncoder.FindTool(raiz) == null)
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.DepPsxavenc, SeveridadeDiagnostico.Erro,
                "psxavenc", "Codificador psxavenc não encontrado; músicas XA e vídeos STR não podem ser gerados.",
                Path.Combine(raiz, "tools", "psxavenc", "bin", "psxavenc.exe"),
                @"Copie psxavenc.exe para tools\psxavenc\bin\."));

        if (AcharSoundFont(raiz) == null)
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.DepSoundFont, SeveridadeDiagnostico.Erro,
                "FluidR3_GM.sf2", "SoundFont FluidR3_GM.sf2 não encontrado; prévia e conversão MIDI indisponíveis.",
                Path.Combine(raiz, "tools", "soundfonts", "FluidR3_GM.sf2"),
                @"Copie FluidR3_GM.sf2 para tools\soundfonts\."));

        if (AcharOpenBios(raiz) == null)
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.DepOpenBios, SeveridadeDiagnostico.Aviso,
                "OpenBIOS", "BIOS aberta (openbios.bin) não encontrada em tools\\openbios\\.",
                Path.Combine(raiz, "tools", "openbios", "openbios.bin"),
                @"Copie openbios.bin para tools\openbios\ ou selecione sua própria BIOS no emulador."));

        if (ToolchainManager.FindDuckStation(raiz) == null)
            evs.Add(CatalogoErrosEngine.EmuladorAusente(CatalogoErrosEngine.EmuDuckStationAusente, "DuckStation",
                Path.Combine(raiz, "tools", "emuladores", "duckstation"),
                @"Extraia o DuckStation portátil em tools\emuladores\duckstation\ ou aponte o executável nas configurações."));

        if (OperatingSystem.IsWindows() && raiz.Contains(' '))
        {
            try { _ = Ps2Ferramentas.SemEspacos(raiz); }
            catch (InvalidOperationException) { evs.Add(CatalogoErrosEngine.CaminhoComEspacos(raiz)); }
        }

        return evs;
    }

    public static List<EventoDiagnosticoEngine> ConferirEventosPs2(string raiz)
    {
        var evs = new List<EventoDiagnosticoEngine>();
        var ps2 = new Ps2Ferramentas(raiz);
        if (!File.Exists(ps2.GccEe) || !File.Exists(Path.Combine(ps2.Ps2Sdk, "samples", "Makefile.eeglobal")))
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.DepPs2Toolchain, SeveridadeDiagnostico.Critico,
                "Toolchain PS2", "Toolchain PS2DEV/PS2SDK não encontrada ou incompleta.",
                ps2.GccEe, @"Verifique tools\ps2\ps2dev\ps2dev\ na raiz do PS2 Lite."));
        if (OperatingSystem.IsWindows() && !File.Exists(Path.Combine(ps2.Ps2Dev, "ee", "bin", "libgcc_s_dw2-1.dll")))
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.DepPs2MingwDll, SeveridadeDiagnostico.Critico,
                "DLLs MinGW 32 bits", "DLLs de execução 32 bits do compilador EE estão ausentes.",
                Path.Combine(ps2.Ps2Dev, "ee", "bin"), @"Garanta a cópia completa de ee\bin\ e iop\bin\."));
        if (Ps2Ferramentas.Make(ps2.LiteHome) == null)
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.DepMake, SeveridadeDiagnostico.Critico,
                "GNU make", "Utilitário GNU make / shell POSIX ausente.",
                Path.Combine(raiz, "tools", "make"), @"Reextraia tools\make\ completo."));
        if (!File.Exists(ps2.Play))
            evs.Add(CatalogoErrosEngine.EmuladorAusente(CatalogoErrosEngine.EmuPlayAusente, "Play!",
                ps2.Play, @"Verifique tools\ps2\play\Play.exe e o Visual C++ Redistributable x64."));
        if (Ps2Ferramentas.FindLuaPc(raiz) == null || Ps2Ferramentas.FindValidadorLua(raiz) == null)
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.DepLuaValidador, SeveridadeDiagnostico.Erro,
                "Validador Lua offline", "lua.exe ou validar.lua ausente; scripts Lua não serão validados antes do build.",
                Path.Combine(raiz, "tools", "ps2", "lua_pc"), @"Copie lua_pc\ e ps2_lua\ para tools\."));
        if (Ps2Ferramentas.FindPs2Servidor(raiz) == null)
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.RedeServidorAusente, SeveridadeDiagnostico.Erro,
                "ps2servidor.exe", "Servidor de rede ps2servidor.exe não encontrado.",
                Path.Combine(raiz, "bin", "ps2servidor.exe"), @"Copie ps2servidor.exe para bin\ no PS2 Lite."));
        if (Ffmpeg.Find(raiz) == null)
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.DepFfmpeg, SeveridadeDiagnostico.Erro,
                "FFmpeg", "FFmpeg não encontrado; conversão de vídeos PS2 indisponível.",
                Path.Combine(raiz, "tools", "ffmpeg", "bin", "ffmpeg.exe"),
                @"Copie ffmpeg.exe Win64 para tools\ffmpeg\bin\."));
        if (AcharSoundFont(raiz) == null)
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.DepSoundFont, SeveridadeDiagnostico.Erro,
                "FluidR3_GM.sf2", "SoundFont FluidR3_GM.sf2 não encontrado; prévia/conversão MIDI indisponível.",
                Path.Combine(raiz, "tools", "soundfonts", "FluidR3_GM.sf2"),
                @"Copie FluidR3_GM.sf2 para tools\soundfonts\."));
        if (!File.Exists(Ps2Console.Ps2Link(ps2)))
            evs.Add(CatalogoErrosEngine.Dependencia(CatalogoErrosEngine.ConPs2LinkAusente, SeveridadeDiagnostico.Erro,
                "PS2LINK.ELF", "PS2LINK.ELF não encontrado; boot em console real pela rede indisponível.",
                Ps2Console.Ps2Link(ps2), @"Copie tools\ps2\ps2link\ para a raiz do PS2 Lite."));
        if (OperatingSystem.IsWindows() && raiz.Contains(' '))
        {
            try { _ = Ps2Ferramentas.SemEspacos(raiz); }
            catch (InvalidOperationException) { evs.Add(CatalogoErrosEngine.CaminhoComEspacos(raiz)); }
        }
        return evs;
    }

    public static string? AcharSoundFont(string raiz)
    {
        string?[] candidatos =
        [
            AtualizarEngine.LiteHomePs1() is { } l1 ? Path.Combine(l1, "tools", "soundfonts", "FluidR3_GM.sf2") : null,
            AtualizarEngine.LiteHomePs2() is { } l2 ? Path.Combine(l2, "tools", "soundfonts", "FluidR3_GM.sf2") : null,
            Path.Combine(AppContext.BaseDirectory, "tools", "soundfonts", "FluidR3_GM.sf2"),
            Path.Combine(raiz, "tools", "soundfonts", "FluidR3_GM.sf2"),
        ];
        return candidatos.FirstOrDefault(p => p != null && File.Exists(p));
    }

    public static string? AcharOpenBios(string raiz)
    {
        string?[] candidatos =
        [
            AtualizarEngine.LiteHomePs1() is { } l1 ? Path.Combine(l1, "tools", "openbios", "openbios.bin") : null,
            Path.Combine(AppContext.BaseDirectory, "tools", "openbios", "openbios.bin"),
            Path.Combine(raiz, "tools", "openbios", "openbios.bin"),
        ];
        return candidatos.FirstOrDefault(p => p != null && File.Exists(p));
    }

    /// <summary>O aviso curto das que faltam (nulo quando está tudo no lugar).</summary>
    public static string? Aviso(IEnumerable<FerramentaConferida> lista)
    {
        var faltam = lista.Where(f => !f.Pronta).ToList();
        if (faltam.Count == 0) return null;
        return "✖ Faltam ferramentas: " + string.Join("; ", faltam.Select(f => $"{f.Nome} ({f.ParaQue}): {f.Detalhe}"));
    }
}
