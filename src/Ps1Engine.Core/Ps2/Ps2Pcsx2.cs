using System.Diagnostics;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// O PCSX2 (GPL-3.0) como segundo emulador de testes da engine de PS2. Roda com uma pasta de dados própria da engine
/// (<c>tools/ps2/pcsx2_dados</c>, fora do git), sem mexer na configuração do PCSX2 do usuário:
/// <list type="bullet">
/// <item>a BIOS vem da pasta de BIOS do PCSX2 do usuário (a tirada do próprio console; a engine não baixa BIOS);</item>
/// <item>o registro do console (o <c>printf</c> do jogo passa pelo IOP) vai para um arquivo, e as linhas <c>PS2ENGINE:</c> são os
/// autotestes (vale para o ELF e para o disco);</item>
/// <item>o <c>host:</c> (HostFs) fica ligado: é a pasta do ELF, e o jogo grava lá a tela (<c>ps2tela.ppm</c>);</item>
/// <item>o cartão da porta 1 é formatado pela engine (<see cref="Ps2Cartao"/>) quando ainda não está: o PCSX2 cria o
/// cartão vazio, sem formato, e o jogo não consegue salvar nele;</item>
/// <item>um teclado e um mouse USB ligados (as duas portas USB), para o USBTEST;</item>
/// <item>sem pausar quando perde o foco, sem assistente da primeira vez e sem perguntar ao fechar.</item>
/// </list>
/// </summary>
public static class Ps2Pcsx2
{
    /// <summary>A pasta de dados da engine para o PCSX2 (a "-datapath"; o PCSX2 guarda tudo em <c>PCSX2/</c> dentro dela).</summary>
    /// <remarks>
    /// 22/11 (o beta do HL2): a variável <c>PS1ENGINE_PCSX2_DADOS</c> troca a pasta por outra dentro de <c>tools/ps2</c> (só o
    /// nome, ex. <c>pcsx2_dados_hl2</c>): o gate rápido do HL2 roda com a dele, ao mesmo tempo que o gate ps2 com a de sempre,
    /// sem um disputar o cartão, o cache e o registro do outro (cada gate fecha só o PCSX2 que abriu).
    /// </remarks>
    public static string PastaDados(Ps2Ferramentas f) => Path.Combine(f.RepoRoot, "tools", "ps2", NomePastaDados(Environment.GetEnvironmentVariable(VariavelPastaDados)));

    public const string VariavelPastaDados = "PS1ENGINE_PCSX2_DADOS";

    /// <summary>O nome da pasta de dados: o da variável, se for um nome simples (letras, números e _), senão <c>pcsx2_dados</c>.</summary>
    public static string NomePastaDados(string? variavel) =>
        variavel is { Length: > 0 and <= 40 } v && v.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? v : "pcsx2_dados";

    /// <summary>
    /// A pasta de dados do botão Jogar do Studio (e do <c>ps1cli ps2 run --emulador pcsx2 --abrir</c>): separada da dos
    /// gates, para o PCSX2 aberto pela pessoa não disputar o cartão, o cache e o registro com um teste rodando ao mesmo tempo.
    /// </summary>
    public static string PastaJogar(Ps2Ferramentas f) => Path.Combine(f.RepoRoot, "tools", "ps2", "pcsx2_jogar");

    public static string Cartao1(Ps2Ferramentas f) => Cartao1Em(PastaDados(f));

    /// <summary>O cartão da porta 1 dentro de uma pasta de dados do PCSX2.</summary>
    public static string Cartao1Em(string pastaDados) => Path.Combine(pastaDados, "PCSX2", "memcards", "Mcd001.ps2");

    /// <summary>Se já há um PCSX2 aberto nesta máquina (o do gate ou outro jogo): dois ao mesmo tempo brigam pelo cache e pelo cartão.</summary>
    public static bool JaAberto() => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Ps2Ferramentas.Pcsx2)).Length > 0;

    /// <summary>
    /// A BIOS a usar: a da variável PS1ENGINE_PCSX2_BIOS (nome do arquivo na pasta de BIOS), senão a americana
    /// (scph39001), senão a primeira de 4 MB da pasta. Nulo se não houver nenhuma.
    /// </summary>
    public static string? Bios()
    {
        string pasta = Ps2Ferramentas.Pcsx2Bios;
        if (!Directory.Exists(pasta)) return null;
        string? env = Environment.GetEnvironmentVariable("PS1ENGINE_PCSX2_BIOS");
        if (env is { Length: > 0 } && File.Exists(Path.Combine(pasta, env))) return env;
        var bins = Directory.EnumerateFiles(pasta).Where(a => new FileInfo(a).Length == 4 * 1024 * 1024).Select(Path.GetFileName).OfType<string>().Order().ToList();
        return bins.FirstOrDefault(b => b.Contains("39001", StringComparison.OrdinalIgnoreCase)) ?? bins.FirstOrDefault();
    }

    /// <summary>O PCSX2.ini do PCSX2 do usuário (o dele, fora da pasta da engine).</summary>
    public static string IniDoUsuario => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PCSX2", "inis", "PCSX2.ini");

    /// <summary>Como ligar a rede no PCSX2 (o DEV9), para a mensagem do SKIP e a aba 🌐 Rede &amp; Jogo Online.</summary>
    public const string ComoLigarRede =
        "abra o PCSX2, Configurações > Rede e HDD > Ethernet: marque Ativar, Tipo de Ethernet = Sockets, Dispositivo = Auto e " +
        "Interceptar DHCP; feche o PCSX2 (o Studio copia essa parte para a pasta de testes dele, sem mexer no resto)";

    /// <summary>
    /// A seção [DEV9/Eth] (e a [DEV9/Eth/Hosts]) do PCSX2 do usuário, se a rede estiver ligada lá (EthEnable = true e o
    /// tipo escolhido); null se não. A engine não liga a rede sozinha: é escolha do usuário (17/10, o item 50c).
    /// </summary>
    public static string? RedeDoUsuario(string? ini = null)
    {
        ini ??= IniDoUsuario;
        if (!File.Exists(ini)) return null;
        var sb = new System.Text.StringBuilder();
        string? secao = null;
        bool ligada = false, api = false;
        foreach (string bruta in File.ReadAllLines(ini))
        {
            string l = bruta.Trim();
            if (l.StartsWith('[') && l.EndsWith(']'))
            {
                secao = l[1..^1];
                if (secao.StartsWith("DEV9/Eth", StringComparison.Ordinal)) sb.Append('\n').Append(l).Append('\n');
                continue;
            }
            if (secao is null || !secao.StartsWith("DEV9/Eth", StringComparison.Ordinal) || l.Length == 0) continue;
            sb.Append(l).Append('\n');
            int i = l.IndexOf('=', StringComparison.Ordinal);
            if (secao != "DEV9/Eth" || i < 0) continue;
            string k = l[..i].Trim(), v = l[(i + 1)..].Trim();
            if (k == "EthEnable") ligada = v.Equals("true", StringComparison.OrdinalIgnoreCase);
            if (k == "EthApi") api = v.Length > 0 && !v.Equals("Unset", StringComparison.OrdinalIgnoreCase);
        }
        return ligada && api ? sb.ToString() : null;
    }

    /// <summary>
    /// ES2 (19/11/2026): a rede própria da rodada de rede do gate, só na pasta de dados da engine (o PCSX2 do usuário fica
    /// como está). O tipo Sockets com o dispositivo "Auto" (o guid "Auto" do GetAdapters do sockets.cpp do PCSX2): o PCSX2
    /// monta a rede interna dele, o DHCP é sempre interceptado (DHCP_ForcedOn | DHCP_OverrideIP) e o endereço do PS2 sai do
    /// endereço interno dele (o .100 da rede interna), sem nenhum IP escrito aqui. A do usuário (18/10) estava presa a uma
    /// placa (o EthDevice com o guid de uma placa), e não no "Auto".
    /// </summary>
    public const string RedeDoGate = """

        [DEV9/Eth]
        EthEnable = true
        EthApi = Sockets
        EthDevice = Auto
        InterceptDHCP = true
        AutoMask = true
        AutoGateway = true
        ModeDNS1 = Auto
        ModeDNS2 = Auto

        [DEV9/Eth/Hosts]
        Count = 0

        """;

    /// <summary>
    /// ED4b (28/11/2026): o controle 1 pelo teclado no PCSX2 da engine (antes o .ini saía sem o [Pad1] e o teclado não
    /// mexia no controle): o W, A, S, D no direcional (a câmera livre do build de teste anda por ele) e as setas no
    /// analógico esquerdo; o resto como o padrão do próprio PCSX2. O teclado USB emulado ([USB1]) segue ligado.
    /// </summary>
    public const string TecladoPad1 = """
        [Pad1]
        Type = DualShock2
        Up = Keyboard/W
        Left = Keyboard/A
        Down = Keyboard/S
        Right = Keyboard/D
        LUp = Keyboard/Up
        LLeft = Keyboard/Left
        LDown = Keyboard/Down
        LRight = Keyboard/Right
        Triangle = Keyboard/I
        Circle = Keyboard/L
        Cross = Keyboard/K
        Square = Keyboard/J
        Select = Keyboard/Backspace
        Start = Keyboard/Return
        L1 = Keyboard/Q
        L2 = Keyboard/1
        R1 = Keyboard/E
        R2 = Keyboard/3
        L3 = Keyboard/2
        R3 = Keyboard/4

        """;

    /// <summary>Escreve a configuração da pasta de dados da engine e formata o cartão 1 se preciso. rede: a seção DEV9
    /// do usuário (<see cref="RedeDoUsuario"/>) para a rodada com rede, ou null (sem rede).</summary>
    /// <param name="multitap">true = o multitap na porta 1 com 4 DualShock 2 (as entradas A a D: Pad1, Pad3, Pad4 e Pad5 do
    /// PCSX2; item 55, E3), para o autoteste MULTITAP</param>
    /// <param name="pasta">a pasta de dados (<see cref="PastaDados"/> nos gates, <see cref="PastaJogar"/> no Jogar)</param>
    /// <param name="patches">true = os patches de compatibilidade do PCSX2 ligados (o Jogar: sem o aviso "[Unsafe Settings]"
    /// na tela; o jogo da engine não tem patch no banco do PCSX2, então nada muda nele); os gates ficam com false</param>
    public static void Preparar(Ps2Ferramentas f, string bios, bool hostFs = true, string? rede = null, bool multitap = false, string? pasta = null, bool patches = false, int pine = 0)
    {
        pasta ??= PastaDados(f);
        string raiz = Path.Combine(pasta, "PCSX2");
        Directory.CreateDirectory(Path.Combine(raiz, "inis"));
        File.WriteAllText(Path.Combine(raiz, "inis", "PCSX2.ini"), $"""
            [UI]
            SettingsVersion = 1
            SetupWizardIncomplete = false
            ConfirmShutdown = false
            PauseOnFocusLoss = false
            StartPaused = false
            StartFullscreen = false

            [Folders]
            Bios = {Ps2Ferramentas.Pcsx2Bios}

            [Filenames]
            BIOS = {bios}

            [EmuCore]
            EnableFastBoot = true
            HostFs = {(hostFs ? "true" : "false")}
            EnableDiscordPresence = false
            EnableCheats = false
            EnablePatches = {(patches ? "true" : "false")}
            EnablePINE = {(pine > 0 ? "true" : "false")}
            PINESlot = {(pine > 0 ? pine : Ps2Pine.SlotPadrao)}

            [Logging]
            EnableSystemConsole = false
            EnableFileLogging = true
            EnableTimestamps = false
            EnableEEConsole = true
            EnableIOPConsole = true

            [USB1]
            Type = hidkbd

            [USB2]
            Type = hidmouse

            [AutoUpdater]
            CheckAtStartup = false

            """ + TecladoPad1 + (multitap ? """
            [Pad]
            MultitapPort1 = true

            [Pad3]
            Type = DualShock2

            [Pad4]
            Type = DualShock2

            [Pad5]
            Type = DualShock2

            """ : "") + (rede ?? ""));
        string mc = Cartao1Em(pasta);
        bool formatado = false;
        if (File.Exists(mc))
        {
            try
            {
                Ps2Cartao.Abrir(mc);
                formatado = true;
            }
            catch (InvalidDataException)
            {
                // o cartão vazio que o PCSX2 cria (sem formato): a engine formata
            }
        }
        if (!formatado) Ps2Cartao.Formatar().Salvar(mc);
    }

    /// <summary>
    /// Roda o ELF (ou dá boot pela ISO) no PCSX2 e espera pela linha <paramref name="ate"/> no console do EE. Devolve as
    /// linhas <c>PS2ENGINE:</c>. Fecha o PCSX2 no fim se <paramref name="fechar"/>.
    /// </summary>
    /// <param name="hostFs">false = sem o host: (como um console rodando pelo disco, sem o PC): o jogo não acha o PC e
    /// grava o registro no cartão; as linhas ainda chegam pelo console do EE do emulador.</param>
    /// <param name="rede">true = com a rede do PCSX2 do usuário (o DEV9); sem ela ligada lá, não roda e diz como ligar.</param>
    /// <param name="jogar">true = a pessoa vai jogar (o botão Jogar do Studio): a pasta <see cref="PastaJogar"/>, os patches
    /// ligados e a recusa, com o motivo, se já houver um PCSX2 aberto</param>
    /// <param name="redeGate">true = com a rede própria do gate (<see cref="RedeDoGate"/>), sem depender da do usuário (ES2)</param>
    public static Ps2Execucao Rodar(Ps2Ferramentas f, string elf, TimeSpan esperar, string ate = "PS2ENGINE:FRAME 300", bool fechar = true, bool hostFs = true, bool rede = false,
                                    bool multitap = false, bool jogar = false, bool redeGate = false)
    {
        // DBG1 (27/11/2026): o PINE ligado também no ps1cli e nos gates, para o ps2-depurador ler o jogo (com dois PCSX2
        // abertos, os dois pedem a mesma porta: o que o segundo faz não foi medido)
        (Process? aberto, string log, string? erro) = Iniciar(f, elf, hostFs, rede, multitap, jogar, pine: Ps2Pine.SlotPadrao, redeGate: redeGate);
        if (aberto == null) return new Ps2Execucao(false, [], erro);
        using Process p = aberto;
        var sw = Stopwatch.StartNew();
        List<string> linhas = [];
        while (sw.Elapsed < esperar && !p.HasExited)
        {
            Thread.Sleep(500);
            linhas = LerConsole(log);
            if (linhas.Any(l => l.StartsWith(ate, StringComparison.Ordinal))) break;
        }
        if (fechar && !p.HasExited)
        {
            try
            {
                p.Kill(entireProcessTree: true);
                p.WaitForExit(5000);
            }
            catch (InvalidOperationException)
            {
                // já fechou
            }
        }
        linhas = LerConsole(log);
        string? problema = linhas.Count > 0 ? null
            : p.HasExited && !fechar ? "O PCSX2 fechou sem o jogo escrever nada no console." : "O jogo não escreveu nada no console do EE (veja " + log + ").";
        return new Ps2Execucao(true, linhas, problema);
    }

    /// <summary>
    /// Abre o PCSX2 com o ELF (ou a ISO) e volta na hora, sem esperar (o "▶ Jogar aqui" do Studio encaixa a tela dele e lê o
    /// console ao vivo). Devolve o processo (null com o motivo em <c>Erro</c>) e o registro onde o console do EE é escrito.
    /// </summary>
    public static (Process? Processo, string Log, string? Erro) Iniciar(Ps2Ferramentas f, string elf, bool hostFs = true, bool rede = false, bool multitap = false, bool jogar = false, int pine = 0, bool redeGate = false)
    {
        string? dev9 = redeGate ? RedeDoGate : rede ? RedeDoUsuario() : null;
        if (rede && dev9 is null) return (null, "", "A rede do PCSX2 está desligada: " + ComoLigarRede + ".");
        Ps2Ferramenta st = Ps2Ferramentas.Pcsx2Status();
        if (!File.Exists(Ps2Ferramentas.Pcsx2)) return (null, "", "O PCSX2 não está instalado (" + Ps2Ferramentas.Pcsx2 + ").");
        string? bios = Bios();
        if (bios == null) return (null, "", st.Detalhe);
        if (!File.Exists(elf)) return (null, "", "O ELF não existe: compile antes.");
        if (jogar && JaAberto())
            return (null, "", "O PCSX2 já está aberto (outro jogo ou um teste da engine rodando): feche-o, ou espere o teste acabar, e clique de novo.");
        string pasta = jogar ? PastaJogar(f) : PastaDados(f);
        Preparar(f, bios, hostFs, dev9, multitap, pasta, patches: jogar, pine: pine);
        string log = Path.Combine(pasta, "PCSX2", "logs", "ps2engine_console.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(log)!);
        if (File.Exists(log)) File.Delete(log);
        var psi = new ProcessStartInfo(Ps2Ferramentas.Pcsx2) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Ps2Ferramentas.Pcsx2)! };
        foreach (string a in (string[])["-datapath", pasta, "-batch", "-nogui", "-fastboot", "-logfile", log]) psi.ArgumentList.Add(a);
        if (elf.EndsWith(".iso", StringComparison.OrdinalIgnoreCase))
        {
            psi.ArgumentList.Add("--");
            psi.ArgumentList.Add(Path.GetFullPath(elf));
        }
        else
        {
            psi.ArgumentList.Add("-elf");
            psi.ArgumentList.Add(Path.GetFullPath(elf));
        }
        return Process.Start(psi) is { } aberto ? (aberto, log, null) : (null, log, "O PCSX2 não abriu.");
    }

    /// <summary>As linhas PS2ENGINE: do registro do PCSX2 (o console do EE vai junto com as mensagens do emulador).</summary>
    public static List<string> LerConsole(string log)
    {
        try
        {
            if (!File.Exists(log)) return [];
            using var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var r = new StreamReader(fs);
            var linhas = new List<string>();
            while (r.ReadLine() is { } l)
            {
                int i = l.IndexOf("PS2ENGINE:", StringComparison.Ordinal);
                if (i >= 0) linhas.Add(l[i..].TrimEnd());
            }
            return linhas;
        }
        catch (IOException)
        {
            return [];
        }
    }
}
