using System.Diagnostics;
using System.Net;
using System.Text;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// O jogo num PS2 de verdade pela rede, com o ps2link (AFL-2.0, compilado da fonte oficial por
/// <c>tools/ps2_setup/ps2link.sh</c>) e o ps2client (que vem no ps2dev):
/// <list type="number">
/// <item>o PS2LINK.ELF e o IPCONFIG.DAT (o IP do console) vão para o console: numa pasta (para um pendrive ou para copiar
/// com o uLaunchELF) ou direto numa imagem de cartão de memória (<see cref="InstalarNoCartao"/>, para quem usa um cartão
/// virtual como MemCard PRO/SD2PSX ou o PCSX2);</item>
/// <item>no console, abre-se o PS2LINK.ELF (FreeMcBoot/uLaunchELF); ele espera na rede;</item>
/// <item><see cref="Enviar"/> manda o <c>jogo.elf</c>: o ps2client roda <c>execee host:jogo.elf</c> na pasta build, serve
/// o <c>host:</c> do jogo (o registro e a tela voltam para o PC) e mostra o console do jogo.</item>
/// </list>
/// </summary>
public static class Ps2Console
{
    public static string Ps2Link(Ps2Ferramentas f)
    {
        string[] candidatos =
        [
            Path.Combine(AppContext.BaseDirectory, "tools", "ps2", "ps2link", "PS2LINK.ELF"),
            Path.Combine(f.LiteHome ?? AppContext.BaseDirectory, "tools", "ps2", "ps2link", "PS2LINK.ELF"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VektorEngineLite", "tools", "ps2", "ps2link", "PS2LINK.ELF"),
            Path.Combine(f.RepoRoot, "tools", "ps2", "ps2link", "PS2LINK.ELF"),
        ];
        return candidatos.FirstOrDefault(File.Exists) ?? candidatos[^1];
    }
    public static string Ps2Client(Ps2Ferramentas f) => Path.Combine(f.Ps2Dev, "bin", OperatingSystem.IsWindows() ? "ps2client.exe" : "ps2client");

    /// <summary>A pasta do ps2link no cartão de memória.</summary>
    public const string PastaNoCartao = "/PS2LINK";

    /// <summary>O IPCONFIG.DAT do ps2link: "IP MÁSCARA GATEWAY" separados por um espaço.</summary>
    public static string IpConfig(string ip, string mascara, string gateway)
    {
        foreach (var (nome, v) in new[] { ("IP do PS2", ip), ("máscara", mascara), ("gateway", gateway) })
            if (!IPAddress.TryParse(v, out IPAddress? a) || a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || v.Count(c => c == '.') != 3)
                throw new ArgumentException($"{nome} inválido: \"{v}\" (use a forma 192.168.0.10).");
        return $"{ip} {mascara} {gateway}\n";
    }

    private static void ConferirPs2Link(Ps2Ferramentas f)
    {
        if (!File.Exists(Ps2Link(f)))
            throw new FileNotFoundException("Falta o PS2LINK.ELF: rode sh tools/ps2_setup/ps2link.sh (compila o ps2link oficial com o ps2dev da engine).");
    }

    /// <summary>Copia o PS2LINK.ELF e grava o IPCONFIG.DAT numa pasta (para levar ao console). Devolve os arquivos.</summary>
    public static List<string> Preparar(Ps2Ferramentas f, string pasta, string ip, string mascara, string gateway)
    {
        ConferirPs2Link(f);
        string cfg = IpConfig(ip, mascara, gateway);
        Directory.CreateDirectory(pasta);
        string elf = Path.Combine(pasta, "PS2LINK.ELF"), dat = Path.Combine(pasta, "IPCONFIG.DAT");
        File.Copy(Ps2Link(f), elf, overwrite: true);
        File.WriteAllText(dat, cfg, Encoding.ASCII);
        return [elf, dat];
    }

    /// <summary>Instala o ps2link numa imagem de cartão (pasta /PS2LINK com o ELF e o IPCONFIG.DAT; o ícone, se o build o deixou).</summary>
    public static void InstalarNoCartao(Ps2Ferramentas f, Ps2Cartao c, string ip, string mascara, string gateway)
    {
        ConferirPs2Link(f);
        string cfg = IpConfig(ip, mascara, gateway);
        if (c.Existe(PastaNoCartao)) c.Apagar(PastaNoCartao);
        c.CriarPasta(PastaNoCartao);
        c.Gravar(PastaNoCartao + "/PS2LINK.ELF", File.ReadAllBytes(Ps2Link(f)));
        c.Gravar(PastaNoCartao + "/IPCONFIG.DAT", Encoding.ASCII.GetBytes(cfg));
        string dir = Path.GetDirectoryName(Ps2Link(f))!;
        foreach (string icone in new[] { "icon.sys", "PS2LINK.icn" })
            if (File.Exists(Path.Combine(dir, icone))) c.Gravar(PastaNoCartao + "/" + icone, File.ReadAllBytes(Path.Combine(dir, icone)));
    }

    /// <summary>
    /// Manda o ELF ao console (que já está no ps2link) e acompanha o console do jogo até a linha <paramref name="ate"/>
    /// ou o prazo. As linhas PS2ENGINE: vêm do console (UDPTTY) e do registro host:ps2engine.log, que o ps2client grava
    /// na pasta do ELF.
    /// </summary>
    public static Ps2Execucao Enviar(Ps2Ferramentas f, string ip, string elf, TimeSpan esperar, string ate = "PS2ENGINE:FRAME 300",
                                     bool manterAoResponder = false, CancellationToken cancelar = default)
    {
        // 07/11 (C8): o Studio pode cancelar a espera, e com manterAoResponder o ps2client segue vivo quando o jogo responde
        // (matar o ps2client tira o host: do jogo, que perde o registro e os arquivos do PC)
        string cli = Ps2Client(f);
        if (!File.Exists(cli)) return new Ps2Execucao(false, [], "Falta o ps2client (vem no ps2dev: sh tools/ps2_setup/instalar.sh).");
        if (!IPAddress.TryParse(ip, out _)) return new Ps2Execucao(false, [], $"IP inválido: {ip}");
        if (!File.Exists(elf)) return new Ps2Execucao(false, [], "O ELF não existe: compile antes.");
        string pasta = Path.GetDirectoryName(Path.GetFullPath(elf))!, log = Path.Combine(pasta, "ps2engine.log");
        if (File.Exists(log)) File.Delete(log);
        var psi = new ProcessStartInfo(cli)
        {
            UseShellExecute = false, WorkingDirectory = pasta, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (string a in (string[])["-h", ip, "-t", "10", "execee", "host:" + Path.GetFileName(elf)]) psi.ArgumentList.Add(a);
        var saida = new List<string>();
        using Process p = Process.Start(psi)!;
        void Ler(string? l)
        {
            if (l == null) return;
            lock (saida) saida.Add(l);
        }
        p.OutputDataReceived += (_, e) => Ler(e.Data);
        p.ErrorDataReceived += (_, e) => Ler(e.Data);
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        var sw = Stopwatch.StartNew();
        List<string> Linhas()
        {
            List<string> r;
            lock (saida) r = [.. saida.Select(l => l.IndexOf("PS2ENGINE:", StringComparison.Ordinal) is int i and >= 0 ? l[i..].TrimEnd() : null).OfType<string>()];
            if (r.Count == 0 && File.Exists(log))
            {
                try
                {
                    r = [.. File.ReadAllLines(log).Where(l => l.Length > 0)];
                }
                catch (IOException)
                {
                    // o ps2client está gravando
                }
            }
            return r;
        }
        bool respondeu = false;
        while (sw.Elapsed < esperar && !p.HasExited && !cancelar.IsCancellationRequested)
        {
            if (Linhas().Any(l => l.StartsWith(ate, StringComparison.Ordinal)))
            {
                respondeu = true;
                break;
            }
            Thread.Sleep(500);
        }
        bool saiu = p.HasExited;
        if (!saiu && !(respondeu && manterAoResponder))
        {
            try
            {
                p.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // já fechou
            }
        }
        List<string> linhas = Linhas();
        string? problema = null;
        if (linhas.Count == 0)
        {
            string ultimas;
            lock (saida) ultimas = string.Join(" | ", saida.TakeLast(4));
            problema = saiu
                ? $"O ps2client terminou sem o jogo responder (o PS2 em {ip} está no ps2link e na mesma rede?). {ultimas}"
                : $"O jogo não escreveu nada em {esperar.TotalSeconds:0} s (o PS2 em {ip} está no ps2link e na mesma rede?).";
        }
        return new Ps2Execucao(true, linhas, problema);
    }

    /// <summary>O GDB do EE (vem no ps2dev).</summary>
    public static string Gdb(Ps2Ferramentas f) => Path.Combine(f.Ps2Dev, "ee", "bin", OperatingSystem.IsWindows() ? "mips64r5900el-ps2-elf-gdb.exe" : "mips64r5900el-ps2-elf-gdb");

    /// <summary>O roteiro do GDB para o build de depuração: liga no stub do ps2gdb (porta 12) e lê os símbolos do ELF.</summary>
    public static string RoteiroGdb(string ip, string elf) =>
        $"target remote {ip}:12\nsymbol-file {Path.GetFileName(elf)}\necho Conectado ao PS2. O jogo esta parado logo depois do boot: ponha os pontos de parada (break arquivo.c:linha) e use continue.\\n\n";

    /// <summary>
    /// O jogo no build de depuração (<c>make DEPURAR=1</c>, com o ps2gdb) no PS2 de verdade: manda o ELF pelo ps2client,
    /// espera o jogo avisar que parou para o GDB (PS2ENGINE:GDB, no host:ps2engine.log) e abre o GDB do ps2dev neste
    /// terminal, já ligado ao console (o roteiro build/depurar.gdb). Ao sair do GDB, o ps2client fecha. Nulo = deu
    /// certo; senão, o motivo.
    /// </summary>
    public static string? Depurar(Ps2Ferramentas f, string ip, string elf, TimeSpan esperar)
    {
        string gdb = Gdb(f);
        if (!File.Exists(gdb)) return "Falta o GDB do EE (vem no ps2dev: sh tools/ps2_setup/instalar.sh).";
        string? erro = IniciarDepuracao(f, ip, elf, esperar, out Process? p);
        if (erro != null || p == null) return erro;
        try
        {
            string pasta = Path.GetDirectoryName(Path.GetFullPath(elf))!;
            File.WriteAllText(Path.Combine(pasta, "depurar.gdb"), RoteiroGdb(ip, elf));
            var g = new ProcessStartInfo(gdb) { UseShellExecute = false, WorkingDirectory = pasta };
            foreach (string a in (string[])["-x", "depurar.gdb"]) g.ArgumentList.Add(a);
            using Process pg = Process.Start(g)!;
            pg.WaitForExit();
            return null;
        }
        finally
        {
            Fechar(p);
        }
    }

    /// <summary>A porta do stub do ps2gdb no console (o roteiro do GDB liga em IP:12).</summary>
    public const int PortaGdb = 12;

    /// <summary>
    /// 18/11/2026 (item C da depuração pela rede, o GDB dentro do Studio): a primeira metade do <see cref="Depurar"/>.
    /// Manda o ELF do build de depuração pelo ps2client e espera o jogo avisar que parou para o GDB (PS2ENGINE:GDB no
    /// host:ps2engine.log). Deu certo: nulo, e <paramref name="cliente"/> é o ps2client, que tem de ficar aberto enquanto se
    /// depura (ele serve o host: do jogo); feche com <see cref="Fechar"/>. Senão, o motivo.
    /// </summary>
    public static string? IniciarDepuracao(Ps2Ferramentas f, string ip, string elf, TimeSpan esperar, out Process? cliente, CancellationToken cancelar = default)
    {
        cliente = null;
        string cli = Ps2Client(f);
        if (!File.Exists(cli)) return "Falta o ps2client (vem no ps2dev: sh tools/ps2_setup/instalar.sh).";
        if (!IPAddress.TryParse(ip, out _)) return $"IP inválido: {ip}";
        if (!File.Exists(elf)) return "O ELF não existe: compile antes (ps1cli ps2 build --depurar).";
        string pasta = Path.GetDirectoryName(Path.GetFullPath(elf))!, log = Path.Combine(pasta, "ps2engine.log");
        if (!File.Exists(Path.Combine(pasta, "ps2ips.irx"))) return "Este ELF não é o do build de depuração (falta o build/ps2ips.irx): ps1cli ps2 build --depurar.";
        if (File.Exists(log)) File.Delete(log);
        var psi = new ProcessStartInfo(cli) { UseShellExecute = false, WorkingDirectory = pasta, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string a in (string[])["-h", ip, "-t", "10", "execee", "host:" + Path.GetFileName(elf)]) psi.ArgumentList.Add(a);
        Process p = Process.Start(psi)!;
        p.OutputDataReceived += (_, _) => { };
        p.ErrorDataReceived += (_, _) => { };
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        var sw = Stopwatch.StartNew();
        bool parou = false;
        while (sw.Elapsed < esperar && !p.HasExited && !parou && !cancelar.IsCancellationRequested)
        {
            Thread.Sleep(500);
            try
            {
                parou = File.Exists(log) && File.ReadAllText(log).Contains("PS2ENGINE:GDB", StringComparison.Ordinal);
            }
            catch (IOException)
            {
                // o ps2client está gravando
            }
        }
        if (!parou)
        {
            Fechar(p);
            return cancelar.IsCancellationRequested ? "Parou de esperar (o pedido do botão)."
                : $"O jogo não chegou ao ponto do GDB em {esperar.TotalSeconds:0} s (o PS2 em {ip} está no ps2link e na mesma rede?).";
        }
        cliente = p;
        return null;
    }

    /// <summary>Fecha o ps2client da depuração (se ainda estiver aberto).</summary>
    public static void Fechar(Process? p)
    {
        if (p == null) return;
        try
        {
            if (!p.HasExited) p.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // já fechou
        }
        p.Dispose();
    }

    /// <summary>Reinicia o ps2link no console (para mandar outro ELF).</summary>
    public static (bool Ok, string Saida) Reiniciar(Ps2Ferramentas f, string ip)
    {
        string cli = Ps2Client(f);
        if (!File.Exists(cli)) return (false, "Falta o ps2client.");
        var psi = new ProcessStartInfo(cli) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string a in (string[])["-h", ip, "-t", "5", "reset"]) psi.ArgumentList.Add(a);
        using Process p = Process.Start(psi)!;
        string s = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        if (!p.WaitForExit(15000))
        {
            p.Kill(entireProcessTree: true);
            return (false, "o console não respondeu em 15 s");
        }
        return (p.ExitCode == 0, s.Trim());
    }
}
