namespace Ps1Engine.Core.Common;

public enum SeveridadeDiagnostico
{
    Aviso,
    Erro,
    Critico,
}

public sealed record EventoDiagnosticoEngine(
    string Codigo,
    string Setor,
    SeveridadeDiagnostico Severidade,
    string Titulo,
    string OQueFalhou,
    string? CaminhoOuAlvo,
    string CausaProvavel,
    string ComoResolver,
    string? DetalheTecnico,
    DateTimeOffset TimestampUtc);

/// <summary>
/// Catálogo tipado de códigos VEKTOR-* dos 14 setores operacionais da Engine/Studio.
/// Garante códigos únicos, mensagens humanas claras e instruções acionáveis de correção.
/// </summary>
public static class CatalogoErrosEngine
{
    // Setor 01 — Inicialização & Boot
    public const string BootFalhaFatal = "VEKTOR-BOOT-001";
    public const string BootFalhaGrafica = "VEKTOR-BOOT-002";
    public const string BootDllNativaAusente = "VEKTOR-BOOT-003";
    public const string BootCaminhoEspacos = "VEKTOR-BOOT-004";

    // Setor 02 — Crashes & Persistência
    public const string CrashUnhandled = "VEKTOR-CRASH-001";
    public const string CrashTaskNaoObservada = "VEKTOR-CRASH-002";
    public const string CrashUiDispatcher = "VEKTOR-CRASH-003";
    public const string CrashJsonCorrompido = "VEKTOR-CRASH-004";
    public const string CrashIoAcesso = "VEKTOR-CRASH-005";

    // Setor 03 — Dependências & Integridade da Raiz
    public const string DepPs1Gcc = "VEKTOR-DEP-001";
    public const string DepPs2Toolchain = "VEKTOR-DEP-002";
    public const string DepPs2MingwDll = "VEKTOR-DEP-003";
    public const string DepMake = "VEKTOR-DEP-004";
    public const string DepPython = "VEKTOR-DEP-005";
    public const string DepPs1Empacotador = "VEKTOR-DEP-006";
    public const string DepPs1Cli = "VEKTOR-DEP-007";
    public const string DepFfmpeg = "VEKTOR-DEP-008";
    public const string DepPsxavenc = "VEKTOR-DEP-009";
    public const string DepSoundFont = "VEKTOR-DEP-010";
    public const string DepLuaValidador = "VEKTOR-DEP-011";
    public const string DepOpenBios = "VEKTOR-DEP-012";
    public const string DepAssetsPadrao = "VEKTOR-DEP-013";
    public const string DepBloqueioWindows = "VEKTOR-DEP-014";

    // Setor 04 — Templates & Criação de Projeto
    public const string TplStarter3dAusente = "VEKTOR-TPL-001";
    public const string TplStarter2dAusente = "VEKTOR-TPL-002";
    public const string TplBuildInvalido = "VEKTOR-TPL-003";
    public const string TplMakefileDesatualizado = "VEKTOR-TPL-004";
    public const string TplFalhaCriarProjeto = "VEKTOR-TPL-005";

    // Setor 05 — Compilação & Empacotamento PS1
    public const string Ps1BuildLibAusente = "VEKTOR-PS1-BUILD-001";
    public const string Ps1BuildErroC = "VEKTOR-PS1-BUILD-002";
    public const string Ps1BuildErroLink = "VEKTOR-PS1-BUILD-003";
    public const string Ps1BuildEstouroRam = "VEKTOR-PS1-BUILD-004";
    public const string Ps1BuildElf2Exe = "VEKTOR-PS1-BUILD-005";
    public const string Ps1BuildCdromMaster = "VEKTOR-PS1-BUILD-006";
    public const string Ps1BuildPopstarter = "VEKTOR-PS1-BUILD-007";

    // Setor 06 — Compilação & Empacotamento PS2
    public const string Ps2BuildVariantesInvalido = "VEKTOR-PS2-BUILD-001";
    public const string Ps2BuildCombinacaoAusente = "VEKTOR-PS2-BUILD-002";
    public const string Ps2BuildComponenteAusente = "VEKTOR-PS2-BUILD-003";
    public const string Ps2BuildErroEe = "VEKTOR-PS2-BUILD-004";
    public const string Ps2BuildErroLink = "VEKTOR-PS2-BUILD-005";
    public const string Ps2BuildEstouroOrcamento = "VEKTOR-PS2-BUILD-006";
    public const string Ps2BuildLuaInvalido = "VEKTOR-PS2-BUILD-007";
    public const string Ps2BuildIsoOpl = "VEKTOR-PS2-BUILD-008";

    // Setor 07 — Emuladores & Execução de Teste
    public const string EmuPlayAusente = "VEKTOR-EMU-001";
    public const string EmuDuckStationAusente = "VEKTOR-EMU-002";
    public const string EmuPcsx2SemBios = "VEKTOR-EMU-003";
    public const string EmuSaiuComErro = "VEKTOR-EMU-004";
    public const string EmuFalhaEmbutir = "VEKTOR-EMU-005";
    public const string EmuTimeoutLog = "VEKTOR-EMU-006";

    // Setor 08 — Áudio, Dublagem & Síntese
    public const string AudioSoundFontAusente = "VEKTOR-AUDIO-001";
    public const string AudioConversaoFalhou = "VEKTOR-AUDIO-002";
    public const string AudioMicrofoneIndisponivel = "VEKTOR-AUDIO-003";
    public const string AudioSaidaIndisponivel = "VEKTOR-AUDIO-004";
    public const string AudioEstouroSpu = "VEKTOR-AUDIO-005";

    // Setor 09 — Vídeo, FMV & Vitrine
    public const string VideoFfmpegFalhou = "VEKTOR-VIDEO-001";
    public const string VideoPsxavencFalhou = "VEKTOR-VIDEO-002";
    public const string VideoPs2ConversaoFalhou = "VEKTOR-VIDEO-003";
    public const string VideoVitrineFalhou = "VEKTOR-VIDEO-004";

    // Setor 10 — Módulos de IA Opcionais & Hardware
    public const string IaWorkerDivergente = "VEKTOR-IA-001";
    public const string IaModuloAusente = "VEKTOR-IA-002";
    public const string IaGpuIndisponivel = "VEKTOR-IA-003";
    public const string IaSemEspaco = "VEKTOR-IA-004";
    public const string IaDownloadFalhou = "VEKTOR-IA-005";

    // Setor 11 — Captura 3D, Webcam, Android & Blender
    public const string CapScriptsAusentes = "VEKTOR-CAP-001";
    public const string CapWebcamIndisponivel = "VEKTOR-CAP-002";
    public const string CapApkAusente = "VEKTOR-CAP-003";
    public const string CapTransferenciaFalhou = "VEKTOR-CAP-004";
    public const string CapBlenderAusente = "VEKTOR-CAP-005";

    // Setor 12 — Rede / Multiplayer Online PS2
    public const string RedeServidorAusente = "VEKTOR-REDE-001";
    public const string RedePortaOcupada = "VEKTOR-REDE-002";
    public const string RedeUpnpRecusado = "VEKTOR-REDE-003";
    public const string RedeVarianteAusente = "VEKTOR-REDE-004";

    // Setor 13 — Console Real, PS2Link & Memory Card
    public const string ConPs2LinkAusente = "VEKTOR-CON-001";
    public const string ConPs2ClientAusente = "VEKTOR-CON-002";
    public const string ConPs2SemResposta = "VEKTOR-CON-003";
    public const string ConMemoryCardInvalido = "VEKTOR-CON-004";

    // Setor 14 — Interface, Viewport 3D, RenderWare & WebView
    public const string UiRecursoViewport = "VEKTOR-UI-001";
    public const string UiWebView2Ausente = "VEKTOR-UI-002";
    public const string UiManualAusente = "VEKTOR-UI-003";
    public const string UiRenderWareInvalido = "VEKTOR-UI-004";

    public static IReadOnlyList<string> TodosCodigos { get; } =
    [
        BootFalhaFatal, BootFalhaGrafica, BootDllNativaAusente, BootCaminhoEspacos,
        CrashUnhandled, CrashTaskNaoObservada, CrashUiDispatcher, CrashJsonCorrompido, CrashIoAcesso,
        DepPs1Gcc, DepPs2Toolchain, DepPs2MingwDll, DepMake, DepPython, DepPs1Empacotador, DepPs1Cli,
        DepFfmpeg, DepPsxavenc, DepSoundFont, DepLuaValidador, DepOpenBios, DepAssetsPadrao, DepBloqueioWindows,
        TplStarter3dAusente, TplStarter2dAusente, TplBuildInvalido, TplMakefileDesatualizado, TplFalhaCriarProjeto,
        Ps1BuildLibAusente, Ps1BuildErroC, Ps1BuildErroLink, Ps1BuildEstouroRam, Ps1BuildElf2Exe, Ps1BuildCdromMaster, Ps1BuildPopstarter,
        Ps2BuildVariantesInvalido, Ps2BuildCombinacaoAusente, Ps2BuildComponenteAusente, Ps2BuildErroEe, Ps2BuildErroLink, Ps2BuildEstouroOrcamento, Ps2BuildLuaInvalido, Ps2BuildIsoOpl,
        EmuPlayAusente, EmuDuckStationAusente, EmuPcsx2SemBios, EmuSaiuComErro, EmuFalhaEmbutir, EmuTimeoutLog,
        AudioSoundFontAusente, AudioConversaoFalhou, AudioMicrofoneIndisponivel, AudioSaidaIndisponivel, AudioEstouroSpu,
        VideoFfmpegFalhou, VideoPsxavencFalhou, VideoPs2ConversaoFalhou, VideoVitrineFalhou,
        IaWorkerDivergente, IaModuloAusente, IaGpuIndisponivel, IaSemEspaco, IaDownloadFalhou,
        CapScriptsAusentes, CapWebcamIndisponivel, CapApkAusente, CapTransferenciaFalhou, CapBlenderAusente,
        RedeServidorAusente, RedePortaOcupada, RedeUpnpRecusado, RedeVarianteAusente,
        ConPs2LinkAusente, ConPs2ClientAusente, ConPs2SemResposta, ConMemoryCardInvalido,
        UiRecursoViewport, UiWebView2Ausente, UiManualAusente, UiRenderWareInvalido,
    ];

    public static EventoDiagnosticoEngine Criar(
        string codigo,
        string setor,
        SeveridadeDiagnostico severidade,
        string titulo,
        string oQueFalhou,
        string? caminhoOuAlvo,
        string causaProvavel,
        string comoResolver,
        string? detalheTecnico = null) =>
        new(codigo, setor, severidade, titulo, oQueFalhou, caminhoOuAlvo, causaProvavel, comoResolver, detalheTecnico, DateTimeOffset.UtcNow);

    public static EventoDiagnosticoEngine BootFatal(Exception ex, string? caminhoCrash = null)
    {
        bool dll = ex is DllNotFoundException or BadImageFormatException;
        bool graf = ex.GetType().Name.Contains("Render", StringComparison.OrdinalIgnoreCase)
            || ex.Message.Contains("OpenGL", StringComparison.OrdinalIgnoreCase)
            || ex.Message.Contains("Skia", StringComparison.OrdinalIgnoreCase)
            || ex.Message.Contains("Vulkan", StringComparison.OrdinalIgnoreCase)
            || ex.Message.Contains("DirectX", StringComparison.OrdinalIgnoreCase);

        if (dll)
            return Criar(BootDllNativaAusente, "Inicialização & Boot", SeveridadeDiagnostico.Critico,
                "Biblioteca nativa ausente",
                "Falta uma biblioteca nativa do sistema (Visual C++ Redistributable x64 ou DLL da interface).",
                caminhoCrash ?? ex.TargetSite?.Name,
                ex.Message,
                "Instale o Visual C++ Redistributable 2015–2022 x64 ou reextraia o pacote completo.",
                ex.ToString());

        if (graf)
            return Criar(BootFalhaGrafica, "Inicialização & Boot", SeveridadeDiagnostico.Critico,
                "Falha gráfica ao iniciar o Studio",
                "Falha ao inicializar aceleração gráfica da interface (GPU/Driver).",
                caminhoCrash,
                ex.Message,
                "Atualize o driver de vídeo (OpenGL 3.3+ / Direct3D 11) ou execute em modo de software.",
                ex.ToString());

        return Criar(BootFalhaFatal, "Inicialização & Boot", SeveridadeDiagnostico.Critico,
            "Falha ao abrir o Studio",
            $"O Studio falhou ao iniciar antes de abrir a janela principal.{(caminhoCrash != null ? $" Relatório salvo em {caminhoCrash}." : "")}",
            caminhoCrash,
            ex.Message,
            "Abra o relatório de crash salvo na pasta de logs para diagnosticar o erro.",
            ex.ToString());
    }

    public static EventoDiagnosticoEngine Crash(string codigo, string titulo, string oQueFalhou, object? erro, string? caminhoCrash = null)
    {
        var sev = codigo == CrashTaskNaoObservada ? SeveridadeDiagnostico.Erro : SeveridadeDiagnostico.Critico;
        string? msg = erro is Exception ex ? ex.Message : erro?.ToString();
        string? det = erro?.ToString();
        return Criar(codigo, "Crashes & Persistência", sev, titulo, oQueFalhou, caminhoCrash,
            msg ?? "Exceção não tratada.",
            "Copie o relatório técnico e reinicie a operação; se persistir, consulte os logs em %LOCALAPPDATA%\\VektorEngineLite\\logs.",
            det);
    }

    public static EventoDiagnosticoEngine Dependencia(string codigo, SeveridadeDiagnostico sev, string nome, string oQueFalhou, string? caminho, string comoResolver, string? detalhe = null) =>
        Criar(codigo, "Dependências & Integridade", sev, nome, oQueFalhou, caminho,
            "Ferramenta ou recurso não encontrado no pacote ou no sistema.", comoResolver, detalhe);

    public static EventoDiagnosticoEngine CaminhoComEspacos(string caminho) =>
        Criar(BootCaminhoEspacos, "Inicialização & Boot", SeveridadeDiagnostico.Aviso,
            "Caminho com espaços sem suporte 8.3",
            $"A pasta '{caminho}' contém espaços e o volume NTFS não retornou nome curto 8.3.",
            caminho,
            "O GNU make no Windows pode falhar com caminhos que contêm espaços.",
            @"Mova ou extraia a engine para uma pasta sem espaços, como C:\VektorEngineLite\PS1.");

    public static EventoDiagnosticoEngine EmuladorAusente(string codigo, string nome, string? caminho, string comoResolver) =>
        Criar(codigo, "Emuladores", SeveridadeDiagnostico.Erro, $"{nome} não localizado",
            $"Emulador {nome} não encontrado.", caminho,
            "Binário do emulador ausente na pasta portátil e nos locais padrão do sistema.", comoResolver);

    public static EventoDiagnosticoEngine Ps1Build(string codigo, SeveridadeDiagnostico sev, string titulo, string oQueFalhou, string? alvo, string comoResolver, string? detalhe = null) =>
        Criar(codigo, "Compilação PS1", sev, titulo, oQueFalhou, alvo,
            "Falha durante a geração, compilação ou empacotamento do projeto PS1.", comoResolver, detalhe);

    public static EventoDiagnosticoEngine Captura(string codigo, SeveridadeDiagnostico sev, string titulo, string oQueFalhou, string? alvo, string comoResolver, string? detalhe = null) =>
        Criar(codigo, "Captura & Webcam", sev, titulo, oQueFalhou, alvo,
            "Dependência opcional de captura ausente ou dispositivo indisponível.", comoResolver, detalhe);
}
