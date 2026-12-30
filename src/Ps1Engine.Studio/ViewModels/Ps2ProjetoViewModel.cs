using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// O projeto de PS2 no Studio (DT-93), no padrão MVVM: a engine de PS2 é outra (engines/ps2), então a tela também é
/// outra (Views/Ps2Window.axaml), sem nada do PS1. As abas:
/// <list type="bullet">
/// <item>Projeto: o desenho (VU1, EE ou ps2gl), o formato da intro (MPEG ou Theora) e o personagem (o boneco, um
/// personagem pronto do Studio ou o .glb de assets/personagem), gravados no ps2projeto.json;</item>
/// <item>Conteúdo: o que vai para o jogo (os objetos e os sons da Produção IA, a intro, a música, o personagem) e a
/// importação de .dff/.glb/vídeo/MIDI para as pastas certas;</item>
/// <item>Script: o scripts/jogo.lua;</item>
/// <item>Jogar: compilar, rodar no Play! ou no PCSX2 e gerar a ISO (o mesmo caminho do ps1cli ps2);</item>
/// <item>Console: o PS2 de verdade pelo ps2link (preparar o cartão e mandar o jogo).</item>
/// </list>
/// O trabalho demorado roda fora da linha da interface (Task.Run) e o resultado volta por <c>ui</c>.
/// </summary>
public sealed partial class Ps2ProjetoViewModel : ObservableObject, IDisposable
{
    private readonly Ps2Ferramentas _f;
    private readonly Action<Action> _ui;

    public string Pasta { get; }
    public string Nome { get; }

    public static IReadOnlyList<string> Desenhos { get; } = ["VU1 (microprograma próprio, o padrão)", "EE (tudo pelo processador)", "ps2gl (biblioteca estilo OpenGL, LGPL)"];
    public static IReadOnlyList<string> Videos { get; } = ["MPEG-2 no IPU (o padrão, até 640x448)", "Theora no EE (até 320x240)"];
    public static IReadOnlyList<string> Personagens { get; } = ["Boneco da engine", .. CharacterPresets.Names];
    public static IReadOnlyList<string> Regioes { get; } = ["NTSC (60 Hz: América, Japão, Ásia)", "PAL (50 Hz: Europa, Austrália, Rússia)"];
    public static IReadOnlyList<string> Telas { get; } = ["32 bits (o padrão)", "16 bits com pontilhado (mais VRAM para as texturas; não vale no ps2gl)"];
    /// <summary>Na ordem do <see cref="Ps2Projeto.ModosVideo"/> e do <see cref="Ps2Projeto.TelasLargas"/>.</summary>
    public static IReadOnlyList<string> ModosVideo { get; } =
        ["480i (o padrão; triângulo + X no começo liga o 480p)", "480p desde o começo (só pelo cabo componente)", "480i sempre (sem o 480p)"];
    public static IReadOnlyList<string> TelasLargas { get; } = ["Automático (a opção 16:9 da BIOS do console)", "16:9 sempre", "4:3 sempre"];
    /// <summary>Na ordem do <see cref="Ps2Projeto.TexturasModos"/>.</summary>
    public static IReadOnlyList<string> Texturas { get; } =
        ["Automático (4 bits quando a imagem tem até 16 cores, senão 8)", "4 bits em todas (16 cores com pontilhado, metade da VRAM)", "8 bits em todas (256 cores)"];

    /// <summary>"ee" e "vu1" (o ps2projeto.json "recorte", item 24).</summary>
    public static IReadOnlyList<string> Recortes { get; } =
        ["EE (o padrão: o processador corta o que cruza a borda da tela)", "VU1 (o objeto que cruza a borda vai inteiro para a VU1; só no desenho VU1)"];

    /// <summary>"ee" e "vu1" (o ps2projeto.json "skinNaBorda", DT-130).</summary>
    public static IReadOnlyList<string> SkinsNaBorda { get; } =
        ["EE (o padrão: o processador faz o skin e o recorte exato do personagem que cruza a borda)", "VU1 (o skin pela VU1 assim mesmo; somem os triângulos colados na câmera; só no desenho VU1)",
         "VU1 com recorte (o triângulo colado na câmera é cortado na VU1, sem sumir; exato, mas a VU1 trabalha mais; só no desenho VU1)"];

    /// <summary>As fontes que a aba oferece: as do pacote (tools/fonts) e a do ps2projeto.json, se for outra.</summary>
    public ObservableCollection<string> Fontes { get; } = [];
    private readonly List<string> _fontesFonte = [];

    /// <summary>
    /// Os clipes da mistura do jogador (DT-193, a aba 🧱 Modelos 3D): as escolhas de cada papel (o correr e os lados).
    /// O item 0 é "pelo nome do clipe", o 1 é "nenhum" e depois os clipes do personagem.
    /// </summary>
    public ObservableCollection<string> ClipesMistura { get; } = [];
    public const string MisturaPeloNome = "(pelo nome do clipe)", MisturaNenhum = "(nenhum: o andar fica com tudo)";
    [ObservableProperty] private int _misturaCorrerIndex;
    [ObservableProperty] private int _misturaEsquerdoIndex;
    [ObservableProperty] private int _misturaDireitoIndex;
    [ObservableProperty] private string _misturaInfo = "";
    private (string Fonte, DateTime Quando, List<string> Nomes)? _clipesCache;

    /// <summary>"rgb" e "lab" (o ps2projeto.json "paleta", item 36a).</summary>
    public static IReadOnlyList<string> Paletas { get; } =
        ["RGB (o padrão: corte na mediana; Bayer em 4 bits)", "CIELAB + Floyd–Steinberg (perto do que o olho vê, sem faixas no degradê)"];
    [ObservableProperty] private int _paletaIndex;

    [ObservableProperty] private int _desenhoIndex;
    [ObservableProperty] private int _modoVideoIndex;
    [ObservableProperty] private int _telaLargaIndex;
    [ObservableProperty] private int _videoIndex;
    [ObservableProperty] private int _personagemIndex;
    [ObservableProperty] private int _texturasIndex;
    [ObservableProperty] private int _telaIndex;
    [ObservableProperty] private int _regiaoIndex;
    [ObservableProperty] private int _recorteIndex;
    [ObservableProperty] private int _skinNaBordaIndex;
    /// <summary>O "pacoteKb" (DT-143): o tamanho de cada pacote do quadro; 0 = o pior caso da engine.</summary>
    [ObservableProperty] private decimal? _pacoteKb = 0;
    /// <summary>O "personagensNaTela" (DT-143): as cópias de cada tipo de ator juntas; 0 = 1.</summary>
    [ObservableProperty] private decimal? _personagensNaTela = 0;
    /// <summary>DT-493: o "pacoteVu1Kb" (HE12), o "modelosMax" (HE2) e o modo sala ("pacoteSalaKb", "vramSalaKb"); 0 = o padrão.</summary>
    [ObservableProperty] private decimal? _pacoteVu1Kb = 0;
    [ObservableProperty] private decimal? _modelosMax = 0;
    [ObservableProperty] private decimal? _pacoteSalaKb = 0;
    [ObservableProperty] private decimal? _vramSalaKb = 0;
    [ObservableProperty] private int _fonteIndex;
    [ObservableProperty] private decimal? _fonteTamanho = 16;
    /// <summary>Os comandos do manual (item 48b), um por linha: "Ação = botões".</summary>
    [ObservableProperty] private string _comandos = "";
    [ObservableProperty] private bool _menu;
    /// <summary>O jogo online (item 50, o "online" do ps2projeto.json): a placa de rede no ELF e o "Jogar online" no menu.</summary>
    [ObservableProperty] private bool _online;
    /// <summary>O HTTPS (RM2, o "https" do ps2projeto.json): o curl e o wolfSSL no jogo e o ps2.https_pedir no Lua.</summary>
    [ObservableProperty] private bool _https;
    /// <summary>A queda segura para 30 fps fixos (item 55, E5; o "queda30" do ps2projeto.json).</summary>
    [ObservableProperty] private bool _queda30;
    /// <summary>O multitap (item 55, E3; o "multitap" do ps2projeto.json).</summary>
    [ObservableProperty] private bool _multitap;
    /// <summary>O disco sem o vídeo da Vektor Studios no fim da abertura (o "semMarcaEngine" do ps2projeto.json, 18/11).</summary>
    [ObservableProperty] private bool _semMarcaEngine;
    /// <summary>
    /// A música do lobby: o nome de uma faixa de assets/musica, ou o primeiro item da lista, que grava vazio no
    /// ps2projeto.json (no lobby continua a música do jogo).
    /// </summary>
    public const string MusicaLobbyPadrao = "(a do jogo)";
    public static string LobbyNaTela(string? noArquivo) => string.IsNullOrWhiteSpace(noArquivo) ? MusicaLobbyPadrao : noArquivo.Trim();
    public static string LobbyNoArquivo(string naTela) => naTela.Trim() is var t && (t.Length == 0 || t == MusicaLobbyPadrao) ? "" : t;
    [ObservableProperty] private string _musicaLobby = MusicaLobbyPadrao;
    [ObservableProperty] private string _avisoOpcoes = "";
    /// <summary>Como o item do cartão aparece na sala de espera (DT-350): o índice em <see cref="Ps2Projeto.ModosItemSalaEspera"/>.</summary>
    [ObservableProperty] private int _itemSalaEsperaIndex;
    public IReadOnlyList<string> ModosItemSalaEspera { get; } = [.. Ps2Projeto.ModosItemSalaEspera.Select(m => m.Rotulo)];
    [ObservableProperty] private string _versaoJogo = "1.00";
    /// <summary>O ID do jogo no disco (GID3): o campo id do ps2projeto.json; vazio, a primeira ISO sorteia e grava.</summary>
    [ObservableProperty] private string _idDoDisco = "";
    [ObservableProperty] private string _idInfo = "";
    /// <summary>FR5 (21/11/2026): a ordem dos arquivos na ISO (o ordemDisco do ps2projeto.json), um caminho por linha; vazio = a de sempre.</summary>
    [ObservableProperty] private string _ordemDisco = "";
    [ObservableProperty] private string _script = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(LogVisivel))] private string _log = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(LogVisivel))] private int _logFiltro;

    /// <summary>As opções do filtro do registro.</summary>
    public static IReadOnlyList<string> LogFiltros { get; } = ["Tudo", "Só erros e avisos", "Só o que o jogo escreve (PS2ENGINE)"];

    /// <summary>O registro como a tela mostra, pelo filtro escolhido.</summary>
    public string LogVisivel => LogFiltrado(Log, LogFiltro);

    /// <summary>Filtra o registro: 1 = erros e avisos (inclui os de falta de memória do jogo), 2 = só as linhas do jogo.</summary>
    /// <summary>07/11 (S3, os logs do PS1): a primeira linha de erro do registro (FAIL, ✖, "erro") com as 3 seguintes; vazio = nenhuma.</summary>
    public static string PrimeiroErro(string log)
    {
        string[] l = log.Split('\n');
        int i = Array.FindIndex(l, x => x.Contains(" FAIL", StringComparison.Ordinal) || x.Contains('✖') || x.Contains("erro", StringComparison.OrdinalIgnoreCase));
        return i < 0 ? "" : string.Join("\n", l.Skip(i).Take(4)).Trim();
    }

    public static string LogFiltrado(string log, int filtro)
    {
        if (filtro <= 0) return log;
        static bool Erro(string l) =>
            l.StartsWith('!') || l.StartsWith('✖') || l.Contains("ERR_", StringComparison.Ordinal) || l.Contains("PACOTECHEIO", StringComparison.Ordinal)
            || l.Contains("error", StringComparison.OrdinalIgnoreCase) || l.Contains("warning", StringComparison.OrdinalIgnoreCase) || l.Contains("falhou", StringComparison.OrdinalIgnoreCase);
        IEnumerable<string> linhas = log.Split('\n').Where(l => l.Length > 0);
        linhas = filtro == 1 ? linhas.Where(Erro) : linhas.Where(l => l.Contains("PS2ENGINE", StringComparison.Ordinal));
        return string.Join("\n", linhas);
    }
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _ocupado;
    [ObservableProperty] private string _consoleIp = "192.168.0.10";

    /// <summary>
    /// 18/11/2026 (itens B e D da depuração pela rede): mandar ao console a versão de teste (RELATORIO=sim), que grava o
    /// FPS por sala e as fotos da tela no host: (a pasta build do PC), para o 📡 Console mostrar ao vivo.
    /// </summary>
    [ObservableProperty] private bool _consoleRelatorio = true;

    /// <summary>ES12 (28/11/2026): o que mudou desde o último teste no console (os commits que ainda não rodaram nele).</summary>
    [ObservableProperty] private string _mudouDesdeOConsole = "";

    /// <summary>ES12: o que foi testado no aparelho, gravado junto da marca.</summary>
    [ObservableProperty] private string _testeNoConsoleOQue = "";

    [RelayCommand]
    public void AtualizarMudouDesdeOConsole() => MudouDesdeOConsole = TesteNoConsole.Texto(_f.RepoRoot);

    /// <summary>ES12: o commit atual rodou no console agora (o usuário confirma depois do teste no SCPH-90006).</summary>
    [RelayCommand]
    public void MarcarTesteNoConsole()
    {
        TesteNoConsoleMarca? m = TesteNoConsole.Marcar(_f.RepoRoot, TesteNoConsoleOQue);
        Status = m == null ? "✖ Sem o git: não deu para marcar o teste no console." : $"✔ O commit {m.Commit} marcado como testado no console ({m.Data}).";
        AtualizarMudouDesdeOConsole();
    }

    /// <summary>
    /// DS11 d (20/11/2026): o PCSX2 com o multitap (4 controles) e com a rede, que o Ps2Pcsx2 já sabia ligar e o Studio
    /// nunca pedia. Começam como o projeto (o "multitap" e o "online" do ps2projeto.json); valem para o ▶ Jogar no PCSX2 e
    /// para o 🕹 Jogar aqui. Não vão para o arquivo: são da sessão de teste.
    /// </summary>
    [ObservableProperty] private bool _pcsx2Multitap;

    /// <inheritdoc cref="Pcsx2Multitap"/>
    [ObservableProperty] private bool _pcsx2Rede;
    [ObservableProperty] private string _personagemInfo = "";
    [ObservableProperty] private string _introInfo = "";
    [ObservableProperty] private string _musicaInfo = "";
    [ObservableProperty] private string _terrenoInfo = "";
    [ObservableProperty] private string _spritesInfo = "";
    [ObservableProperty] private bool _relevoInverter;
    [ObservableProperty] private string _ferramentasInfo = "";
    [ObservableProperty] private string _pedidoScript = "";

    /// <summary>O modelo do gerador de script: 0 = Qwen2.5-Coder-14B (o padrão, mais rápido), 1 = Qwen3-Coder-30B.</summary>
    [ObservableProperty] private int _modeloScriptIndex;

    public static IReadOnlyList<string> ModelosScript { get; } = ["Qwen2.5-Coder-14B (padrão)", "Qwen3-Coder-30B (mais lento)"];
    [ObservableProperty] private string _conferenciaScript = "";

    /// <summary>Quem roda as IAs e o Lua do PC (os testes trocam por um falso).</summary>
    public Ps1Engine.Core.Producao.IIaExecutor Executor { get; set; } = new Ps1Engine.Core.Producao.IaExecutorProcesso();

    public ObservableCollection<string> Objetos { get; } = [];

    /// <summary>Os efeitos do sintetizador próprio (item 42b): o nome de cada um, na ordem do <see cref="Ps1Engine.Core.Audio.SoundSynth.Presets"/>.</summary>
    public static IReadOnlyList<string> EfeitosSintese { get; } = [.. Ps1Engine.Core.Audio.SoundSynth.Presets.Select(p => $"{p.Name} ({p.Description})")];
    [ObservableProperty] private int _efeitoIndex;

    /// <summary>Os efeitos que já estão no jogo (assets/sons), com o nome que o Lua usa no ps2.som_id.</summary>
    public ObservableCollection<string> Sons { get; } = [];

    /// <summary>O som escolhido na lista dos sons do jogo ("sons/nome").</summary>
    [ObservableProperty] private string? _somEscolhido;

    /// <summary>O som escolhido tem a cópia abafada atrás da parede (DT-181: "sonsAbafados" no ps2projeto.json).</summary>
    [ObservableProperty] private bool _somAbafado;

    private bool _lendoSomAbafado;

    partial void OnSomEscolhidoChanged(string? value)
    {
        _lendoSomAbafado = true;
        string nome = value is { } v && v.StartsWith("sons/", StringComparison.Ordinal) ? v[5..] : "";
        SomAbafado = nome.Length > 0 && (Ps2Projeto.Info(Pasta)?.SonsAbafados?.Contains(nome) ?? false);
        _lendoSomAbafado = false;
    }

    partial void OnSomAbafadoChanged(bool value)
    {
        if (_lendoSomAbafado || SomEscolhido is not { } v || !v.StartsWith("sons/", StringComparison.Ordinal)) return;
        string nome = v[5..];
        Ps2ProjetoInfo info = Ps2Projeto.Info(Pasta) ?? new Ps2ProjetoInfo();
        var lista = info.SonsAbafados ?? [];
        lista.Remove(nome);
        if (value) lista.Add(nome);
        info.SonsAbafados = lista.Count > 0 ? [.. lista.Order(StringComparer.Ordinal)] : null;
        Ps2Projeto.Salvar(Pasta, info);
    }

    /// <summary>Os atores animados do atores.json (item 49f): "nome: fonte".</summary>
    public ObservableCollection<string> Atores { get; } = [];

    /// <summary>Os inimigos prontos do Studio (com os clipes andar, correr, atacar, ser atingido e morrer) e o humano.</summary>
    public static IReadOnlyList<string> AtoresProntos { get; } = [.. Ps1Engine.Core.Scene.CharacterPresets.EnemyNames, "Humano"];

    [ObservableProperty] private int _atorProntoIndex;

    /// <summary>O compositor de músicas (item 49i): os estilos, os tons e o pedido.</summary>
    public static IReadOnlyList<string> EstilosMusica => Ps2Compositor.Estilos;
    public static IReadOnlyList<string> TonsMusica => Ps2Compositor.NomesTons;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstiloMusicaInfo))]
    private string _estiloMusica = "calmo";
    [ObservableProperty] private int _tomMusica;
    [ObservableProperty] private decimal? _bpmMusica = 0;
    [ObservableProperty] private decimal? _compassosMusica = 16;
    [ObservableProperty] private decimal? _sementeMusica = 1;
    [ObservableProperty] private string _nomeMusica = "tema";
    public string EstiloMusicaInfo => Ps2Compositor.Descrever(EstiloMusica);

    /// <summary>Compõe a música pedida e grava em assets/musica/&lt;nome&gt;.mid (a faixa do jogo).</summary>
    [RelayCommand]
    public void ComporMusica()
    {
        try
        {
            var pedido = new PedidoMusica
            {
                Estilo = EstiloMusica, Tom = TomMusica, Bpm = (int)(BpmMusica ?? 0), Compassos = (int)(CompassosMusica ?? 16), Semente = (int)(SementeMusica ?? 1),
            };
            var (arq, m) = Ps2Compositor.Salvar(Pasta, NomeMusica.Trim(), pedido);
            AtualizarConteudo();
            Status = $"✔ {Path.GetFileName(arq)}: {m.Resumo} No Lua: ps2.musica(\"{NomeMusica.Trim()}\").";
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Status = "✖ " + e.Message;
        }
    }

    /// <summary>A música por IA (item 42a, o ACE-Step): os climas prontos e o pedido.</summary>
    public static IReadOnlyList<string> ClimasMusicaIa { get; } = [.. Ps2MusicaIa.Climas.Select(c => c.Nome)];
    [ObservableProperty] private int _climaMusicaIaIndex;
    [ObservableProperty] private string _descricaoMusicaIa = Ps2MusicaIa.Climas[0].Descricao;
    [ObservableProperty] private string _nomeMusicaIa = "trilha";
    [ObservableProperty] private decimal? _segundosMusicaIa = 60;
    [ObservableProperty] private decimal? _sementeMusicaIa = 1;

    partial void OnClimaMusicaIaIndexChanged(int value)
    {
        if (value >= 0 && value < Ps2MusicaIa.Climas.Count) DescricaoMusicaIa = Ps2MusicaIa.Climas[value].Descricao;
    }

    /// <summary>Gera a faixa com o ACE-Step (na CPU: uns 3 min por minuto de música) e põe em assets/musica.</summary>
    [RelayCommand]
    private async Task GerarMusicaIa()
    {
        if (Aguarde()) return;
        IaFerramentas iaTools = IaFerramentas.DoAmbienteOuRepositorio(_f.RepoRoot);
        IaModuloDisponibilidade mod = IaModulosStatus.Obter(iaTools, IaModuloRecurso.MusicaAceStep);
        if (!mod.Pronto)
        {
            Status = "⚠ Módulo de música IA incompleto: " + string.Join("; ", mod.Faltando) + ". Abra Módulos e modelos de IA.";
            return;
        }
        var ia = new Ps2MusicaIa(iaTools, Executor);
        var pedido = new PedidoMusicaIa
        {
            Descricao = DescricaoMusicaIa, Segundos = (int)(SegundosMusicaIa ?? 60), Semente = (int)(SementeMusicaIa ?? 1),
        };
        string nome = NomeMusicaIa.Trim();
        Ocupado = true;
        Status = $"⏳ O ACE-Step está compondo {pedido.Segundos} s de música (na CPU, uns {Math.Max(1, pedido.Segundos * 3 / 60 + 1)} min)...";
        Ps2MusicaIaGerada r;
        try
        {
            r = await Task.Run(() => ia.GerarAsync(Pasta, nome, pedido, l => { if (l.StartsWith("ACESTEP", StringComparison.Ordinal)) Escrever(l); }));
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception
                                       or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            r = new Ps2MusicaIaGerada(false, null, e.Message); // 07/11 (C5): os outros erros também soltam o Ocupado
        }
        _ui(() =>
        {
            Ocupado = false;
            AtualizarConteudo();
            Status = (r.Ok ? "✔ " : "✖ ") + r.Mensagem;
        });
    }

    [ObservableProperty] private string _nomeEfeitoIa = "porta";
    [ObservableProperty] private string _descricaoEfeitoIa = "heavy wooden door creaking open slowly";
    [ObservableProperty] private decimal? _segundosEfeitoIa = 2;
    [ObservableProperty] private decimal? _sementeEfeitoIa = 1;

    /// <summary>Gera um efeito sonoro com o Stable Audio Open (na placa AMD) e grava o VAG em assets/sons.</summary>
    [RelayCommand]
    private async Task GerarEfeitoIa()
    {
        if (Aguarde()) return;
        IaFerramentas iaTools = IaFerramentas.DoAmbienteOuRepositorio(_f.RepoRoot);
        IaModuloDisponibilidade mod = IaModulosStatus.Obter(iaTools, IaModuloRecurso.EfeitosStableAudio);
        if (!mod.Pronto)
        {
            Status = "⚠ Módulo de efeitos IA incompleto: " + string.Join("; ", mod.Faltando) + ". Abra Módulos e modelos de IA.";
            return;
        }
        var ia = new IaEfeitos(iaTools, Executor);
        var pedido = new PedidoEfeito(DescricaoEfeitoIa, (double)(SegundosEfeitoIa ?? 2), (int)(SementeEfeitoIa ?? 1));
        string nome = NomeEfeitoIa.Trim().ToLowerInvariant();
        Ocupado = true;
        Status = $"⏳ O Stable Audio Open está gerando {pedido.Segundos:0.#} s de som na placa de vídeo...";
        EfeitoGerado r;
        try
        {
            r = await Task.Run(() => ia.GerarAsync(Pasta, nome, pedido, l => { if (l.StartsWith("STABLEAUDIO", StringComparison.Ordinal)) Escrever(l); }));
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or InvalidDataException
                                       or UnauthorizedAccessException or ArgumentException)
        {
            r = new EfeitoGerado(false, e.Message); // 07/11 (C5)
        }
        _ui(() =>
        {
            Ocupado = false;
            AtualizarConteudo();
            Status = (r.Ok ? "" : "✖ ") + r.Mensagem;
        });
    }

    /// <summary>Outra semente (outra música do mesmo estilo).</summary>
    [RelayCommand]
    public void OutraSemente() => SementeMusica = (SementeMusica ?? 0) + 1;
    [ObservableProperty] private string _atorNome = "inimigo";
    [ObservableProperty] private int _atorIndex = -1;

    /// <summary>Um ator novo no atores.json (o personagem pronto escolhido, com o nome que o Lua e os spawns usam).</summary>
    [RelayCommand]
    public void AdicionarAtor()
    {
        string nome = AtorNome.Trim();
        if (nome.Length == 0 || AtorProntoIndex < 0 || AtorProntoIndex >= AtoresProntos.Count)
        {
            Status = "✖ Escolha um personagem pronto e dê um nome.";
            return;
        }
        try
        {
            List<AtorDef> atores = Ps2Atores.Ler(Pasta);
            if (atores.Any(a => a.Nome == nome))
            {
                Status = $"✖ Já existe o ator \"{nome}\".";
                return;
            }
            if (atores.Count >= Ps2Atores.Max)
            {
                Status = $"✖ O jogo aceita até {Ps2Atores.Max} tipos de ator.";
                return;
            }
            atores.Add(new AtorDef { Nome = nome, Fonte = "preset:" + AtoresProntos[AtorProntoIndex] });
            Ps2Atores.Salvar(Pasta, atores);
            AtualizarConteudo();
            Status = $"✔ Ator \"{nome}\" no jogo: ps2.entidade_ator(n, \"{nome}\") no Lua ou o campo Ator nos 👾 Spawns.";
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            Status = "✖ " + e.Message;
        }
    }

    [RelayCommand]
    public void RemoverAtor()
    {
        try
        {
            List<AtorDef> atores = Ps2Atores.Ler(Pasta);
            if (AtorIndex < 0 || AtorIndex >= atores.Count) return;
            atores.RemoveAt(AtorIndex);
            Ps2Atores.Salvar(Pasta, atores);
            AtualizarConteudo();
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            Status = "✖ " + e.Message;
        }
    }

    /// <summary>Sintetiza o efeito escolhido e o põe no jogo (assets/sons/&lt;id&gt;.vag).</summary>
    [RelayCommand]
    public void AdicionarEfeito()
    {
        var presets = Ps1Engine.Core.Audio.SoundSynth.Presets;
        if (EfeitoIndex < 0 || EfeitoIndex >= presets.Length)
        {
            Status = "✖ Escolha um efeito.";
            return;
        }
        string id = presets[EfeitoIndex].Id;
        try
        {
            Ps2Projeto.AdicionarSomSintetizado(Pasta, id);
            AtualizarConteudo();
            Status = $"✔ Efeito \"{presets[EfeitoIndex].Name}\" no jogo: no Lua, ps2.som(ps2.som_id(\"sons/{id}\")).";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"✖ O efeito não foi gravado: {e.Message}";
        }
    }

    /// <summary>Os laços de ambiente do sintetizador próprio (item 49j).</summary>
    public static IReadOnlyList<string> AmbientesSintese { get; } = [.. Ps1Engine.Core.Audio.AmbienteSynth.Lacos.Select(p => $"{p.Name} ({p.Description})")];
    [ObservableProperty] private int _ambienteIndex;

    [RelayCommand]
    public void AdicionarAmbiente()
    {
        var lacos = Ps1Engine.Core.Audio.AmbienteSynth.Lacos;
        if (AmbienteIndex < 0 || AmbienteIndex >= lacos.Length)
        {
            Status = "✖ Escolha um laço de ambiente.";
            return;
        }
        string id = lacos[AmbienteIndex].Id;
        try
        {
            Ps2Projeto.AdicionarAmbiente(Pasta, id);
            AtualizarConteudo();
            Status = $"✔ Laço \"{lacos[AmbienteIndex].Name}\" no jogo como \"sons/amb_{id}\": ponha numa sala pela aba 🏠 Cena (sons de ambiente) ou no Lua com ps2.ambiente.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"✖ O laço não foi gravado: {e.Message}";
        }
    }

    /// <summary>Os manuais em PDF da engine (docs/ps2/manuais): o caminho de cada um; a aba mostra o título.</summary>
    public ObservableCollection<string> Manuais { get; } = [];
    [ObservableProperty] private int _manualIndex = -1;

    /// <summary>Quem abre o PDF (os testes trocam por um que só guarda o pedido).</summary>
    public Action<System.Diagnostics.ProcessStartInfo> AbrirArquivo { get; set; } = psi => System.Diagnostics.Process.Start(psi);

    /// <summary>Os títulos para a lista da aba.</summary>
    public ObservableCollection<string> ManuaisTitulos { get; } = [];

    [RelayCommand]
    public void AtualizarManuais()
    {
        Manuais.Clear();
        ManuaisTitulos.Clear();
        foreach (string m in Ps2Manuais.Listar(_f.RepoRoot))
        {
            Manuais.Add(m);
            ManuaisTitulos.Add(Ps2Manuais.Titulo(m));
        }
        if (Manuais.Count > 0 && ManualIndex < 0) ManualIndex = 0;
    }

    /// <summary>Gera de novo o manual principal (item 51f) a partir dos documentos do projeto e atualiza a lista.</summary>
    [RelayCommand]
    public async Task GerarManualPrincipal()
    {
        // 07/11 (A17): o PDF é montado fora da thread da interface (a janela não trava enquanto ele sai)
        if (Aguarde()) return;
        Ocupado = true;
        Status = "⏳ Gerando o manual principal...";
        try
        {
            int paginas = await Task.Run(() => Ps1Engine.Core.Common.ManualPdf.Gerar(_f.RepoRoot, Path.Combine(_f.RepoRoot, Ps1Engine.Core.Common.ManualPdf.Saida)));
            AtualizarManuais();
            Status = $"✔ O manual principal foi gerado ({paginas} páginas): {Ps1Engine.Core.Common.ManualPdf.Saida}.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Status = $"✖ Não gerou o manual: {e.Message}";
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>Abre o manual escolhido no leitor de PDF do sistema.</summary>
    [RelayCommand]
    public void AbrirManual()
    {
        if (ManualIndex < 0 || ManualIndex >= Manuais.Count)
        {
            Status = "✖ Escolha um manual na lista.";
            return;
        }
        try
        {
            AbrirArquivo(Ps2Manuais.ComoAbrir(Manuais[ManualIndex]));
            Status = $"✔ Abrindo {Path.GetFileName(Manuais[ManualIndex])} no leitor de PDF.";
        }
        catch (Exception e) when (e is ArgumentException or FileNotFoundException or System.ComponentModel.Win32Exception)
        {
            Status = $"✖ Não abriu o manual: {e.Message}";
        }
    }

    public Ps2ProjetoViewModel(string pasta, Ps2Ferramentas f, Action<Action>? ui = null)
    {
        Pasta = Path.GetFullPath(pasta);
        Nome = Path.GetFileName(Pasta.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        _f = f;
        _ui = ui ?? (a => a());
        Carregar();
    }

    private string ArquivoScript => Path.Combine(Pasta, "scripts", "jogo.lua");

    /// <summary>Lê o ps2projeto.json, o script e o que está nas pastas de assets.</summary>
    public void Carregar()
    {
        Ps2ProjetoInfo info = Ps2Projeto.Info(Pasta) ?? new Ps2ProjetoInfo();
        DesenhoIndex = Math.Max(0, Array.IndexOf(Ps2Projeto.Desenhos, info.Desenho.ToLowerInvariant()));
        VideoIndex = string.Equals(info.Video, "theora", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        TexturasIndex = Math.Max(0, Array.IndexOf(Ps2Projeto.TexturasModos, info.Texturas.ToLowerInvariant()));
        PaletaIndex = string.Equals(info.Paleta, "lab", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        TelaIndex = info.Tela.Trim() == "16" ? 1 : 0;
        ModoVideoIndex = Math.Max(0, Array.IndexOf(Ps2Projeto.ModosVideo, info.ModoVideo.Trim().ToLowerInvariant()));
        TelaLargaIndex = Math.Max(0, Array.IndexOf(Ps2Projeto.TelasLargas, info.TelaLarga.Trim().ToLowerInvariant()));
        RegiaoIndex = string.Equals(info.Regiao, "PAL", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        RecorteIndex = string.Equals(info.Recorte.Trim(), "vu1", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        SkinNaBordaIndex = (info.SkinNaBorda?.Trim().ToLowerInvariant()) switch { "vu1" => 1, "vu1recorte" => 2, _ => 0 };
        PacoteKb = Math.Max(0, info.PacoteKb);
        PersonagensNaTela = Math.Clamp(info.PersonagensNaTela, 0, Ps2ProjetoInfo.PersonagensNaTelaMax);
        PacoteVu1Kb = Math.Max(0, info.PacoteVu1Kb);
        ModelosMax = Math.Max(0, info.ModelosMax);
        PacoteSalaKb = Math.Max(0, info.PacoteSalaKb);
        VramSalaKb = Math.Max(0, info.VramSalaKb);
        Pcsx2Multitap = info.Multitap;
        Pcsx2Rede = info.Online;
        Fontes.Clear();
        _fontesFonte.Clear();
        foreach (var (fonte, nome) in Ps1Engine.Core.Fonts.FontAtlas.Bundled(Pasta))
        {
            _fontesFonte.Add(fonte);
            Fontes.Add(nome);
        }
        if (!_fontesFonte.Contains(info.Fonte))
        {
            _fontesFonte.Add(info.Fonte); // um TTF/OTF do projeto
            Fontes.Add(info.Fonte);
        }
        FonteIndex = _fontesFonte.IndexOf(info.Fonte);
        FonteTamanho = Math.Clamp(info.FonteTamanho, 6, 40);
        Comandos = string.Join("\n", info.Comandos.Select(c => $"{c.Key} = {c.Value}"));
        Menu = info.Menu;
        Online = info.Online;
        Https = info.Https;
        Queda30 = info.Queda30;
        Multitap = info.Multitap;
        SemMarcaEngine = info.SemMarcaEngine;
        MusicaLobby = LobbyNaTela(info.MusicaLobby);
        ItemSalaEsperaIndex = Math.Max(0, Array.FindIndex(Ps2Projeto.ModosItemSalaEspera, m => m.Json == info.ItemSalaEspera));
        VersaoJogo = info.Versao;
        IdDoDisco = info.Id ?? "";
        OrdemDisco = string.Join("\n", info.OrdemDisco ?? []);
        int p = Array.IndexOf(CharacterPresets.Names, info.Personagem);
        PersonagemIndex = p >= 0 ? p + 1 : 0;
        Script = File.Exists(ArquivoScript) ? File.ReadAllText(ArquivoScript) : "";
        var local = Ps2StudioLocal.Ler(Pasta);
        if (!string.IsNullOrWhiteSpace(local.ConsoleIp)) ConsoleIp = local.ConsoleIp;
        if (local.CelularIp != null) CelularIp = local.CelularIp;
        ClipesMistura.Clear();
        AtualizarConteudo();
        AtualizarManuais();
        AtualizarCapturas();
        AtualizarAvisoOpcoes();
        var st = _f.Status().Concat(_f.Opcionais()).Select(s => $"{(s.Pronta ? "✔" : "✖")} {s.Nome}: {s.Detalhe}");
        FerramentasInfo = string.Join("\n", st);
    }

    /// <summary>"Ação = botões" por linha (as linhas sem "=" ficam de fora; a última com o mesmo nome vale).</summary>
    public static Dictionary<string, string> LerComandos(string texto)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string linha in texto.Split('\n'))
        {
            int i = linha.IndexOf('=', StringComparison.Ordinal);
            if (i <= 0) continue;
            string acao = linha[..i].Trim(), botoes = linha[(i + 1)..].Trim();
            if (acao.Length > 0 && botoes.Length > 0) d[acao] = botoes;
        }
        return d;
    }

    /// <summary>Na lista dos objetos, os que foram tirados do jogo (assets/ia_fora, item 49d).</summary>
    public const string PrefixoFora = "⛔ ";

    /// <summary>O que vai para o jogo, lido das pastas.</summary>
    [RelayCommand]
    public void AtualizarConteudo()
    {
        Objetos.Clear();
        Sons.Clear();
        foreach (string s in Ps2Projeto.ListarSons(Pasta)) Sons.Add("sons/" + s);
        string ia = Path.Combine(Pasta, "assets", "ia");
        if (Directory.Exists(ia))
            foreach (string d in Directory.EnumerateDirectories(ia).Order(StringComparer.Ordinal)) Objetos.Add(Path.GetFileName(d));
        foreach (string d in Ps2Previa.ObjetosFora(Pasta)) Objetos.Add(PrefixoFora + d); // os tirados do jogo (item 49d)
        Atores.Clear();
        try
        {
            foreach (AtorDef a in Ps2Atores.Ler(Pasta)) Atores.Add($"{a.Nome}: {a.Fonte}");
        }
        catch (System.Text.Json.JsonException)
        {
            Atores.Add("✖ o atores.json está quebrado");
        }
        string? fonte = Ps2Personagem.Fonte(Pasta);
        PersonagemInfo = fonte == null ? "O boneco da engine (6 partes)." : fonte.StartsWith("preset:", StringComparison.Ordinal)
            ? $"O personagem pronto \"{fonte[7..]}\" do Studio."
            : $"{Path.GetFileName(fonte)} (com esqueleto, de assets/personagem): ele vale mais que a escolha de ⚙ Projeto → 🧍 Jogador e comandos.";
        // a mistura: ao abrir (a lista ainda vazia), a do arquivo; depois, a que está na tela, mesmo sem salvar (reler o
        // conteúdo, quando outra aba muda um arquivo, não pode desfazer a escolha do usuário)
        CarregarMistura(fonte, ClipesMistura.Count > 0 ? MisturaEscolhida() : Ps2Projeto.Info(Pasta)?.Mistura);
        AtualizarIntroInfo();
        string? alt = Ps2Terreno.Fonte(Pasta);
        Ps2ProjetoInfo pi = Ps2Projeto.Info(Pasta) ?? new Ps2ProjetoInfo();
        TerrenoInfo = alt == null ? "Sem terreno (assets/terreno/altura.png): o chão de xadrez da engine."
            : $"{Path.GetFileName(alt)}: grade de {Math.Clamp(pi.TerrenoLado, 2, Ps2Terreno.LadoMax)} vértices por lado, {pi.TerrenoTamanho:0.#} m de lado, de 0 a {pi.TerrenoAltura:0.#} m de altura"
              + (File.Exists(Path.Combine(Path.GetDirectoryName(alt)!, Ps2Terreno.ArquivoCor)) ? ", com a cor de cor.png." : ", a cor pela altura.");
        CarregarReceitaTerreno(); // GP1: os controles do terreno por regra e a prévia da imagem
        var spr = Ps2Sprites.Pastas(Pasta);
        SpritesInfo = spr.Count == 0
            ? "Sem sprites (uma pasta por sprite em assets/sprites, com os quadros em PNG e o sprite.json opcional)."
            : string.Join("\n", spr.Select(d => $"{Path.GetFileName(d)}: {Directory.GetFiles(d, "*.png").Length} quadro(s); no Lua, ps2.sprite(\"{Path.GetFileName(d)}\", x, y, z)"))
              + (spr.Count > Ps2Sprites.MaxAtlas ? $"\n⚠ O jogo aceita até {Ps2Sprites.MaxAtlas}: os outros ficam de fora." : "");
        var mus = Ps2Musica.Fontes(Pasta);
        List<string> faixas = Ps2Musica.Faixas(Pasta).Select(f => Path.GetFileNameWithoutExtension(f) + (f.EndsWith(".mid", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".midi", StringComparison.OrdinalIgnoreCase) ? "" : " (áudio)")).ToList();
        MusicaInfo = faixas.Count == 0 ? "Sem música (um .mid, um .ogg ou um .wav em assets/musica; o MIDI usa o .sf2 de lá ou o FluidR3_GM livre)."
            : $"{faixas.Count} faixa(s){(mus != null ? $" com o SoundFont {Path.GetFileName(mus.Value.Sf2)}" : "")}: {string.Join(", ", faixas)} (a primeira toca ao ligar; no Lua, ps2.musica(\"nome\")).";
        Ps2Conteudo.Avisar(Pasta, Ps2Conteudo.Modelos); // 07/11 (A18): a Cena e os outros painéis veem o que mudou
    }

    /// <summary>Os clipes do personagem do jogador (lidos uma vez por arquivo; vazio = o boneco da engine ou não abriu).</summary>
    private List<string> ClipesDoJogador(string? fonte)
    {
        if (fonte == null) return [];
        DateTime quando = File.Exists(fonte) ? File.GetLastWriteTimeUtc(fonte) : DateTime.MinValue;
        if (_clipesCache is { } c && c.Fonte == fonte && c.Quando == quando) return c.Nomes;
        List<string> nomes;
        try
        {
            nomes = Ps2Personagem.Ler(fonte, [])?.Clipes.Select(x => x.Nome).ToList() ?? [];
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or FormatException or ArgumentException)
        {
            nomes = [];
        }
        _clipesCache = (fonte, quando, nomes);
        return nomes;
    }

    /// <summary>A lista dos clipes da mistura e as escolhas do projeto (um nome que o personagem não tem aparece com ⚠).</summary>
    private void CarregarMistura(string? fonte, Ps2MisturaClipes? m)
    {
        List<string> nomes = ClipesDoJogador(fonte);
        ClipesMistura.Clear();
        ClipesMistura.Add(MisturaPeloNome);
        ClipesMistura.Add(MisturaNenhum);
        foreach (string n in nomes) ClipesMistura.Add(n);
        int Indice(string escolha)
        {
            if (escolha.Length == 0) return 0;
            if (escolha == Ps2MisturaClipes.Nenhum) return 1;
            int i = ClipesMistura.IndexOf(escolha);
            if (i >= 2) return i;
            ClipesMistura.Add(escolha); // o que está gravado e o personagem não tem (o build avisa e vai pelo nome)
            return ClipesMistura.Count - 1;
        }
        string[] e = m?.EmOrdem() ?? ["", "", ""];
        MisturaCorrerIndex = Indice(e[0]);
        MisturaEsquerdoIndex = Indice(e[1]);
        MisturaDireitoIndex = Indice(e[2]);
        AtualizarMisturaInfo();
    }

    partial void OnMisturaCorrerIndexChanged(int value) => AtualizarMisturaInfo();
    partial void OnMisturaEsquerdoIndexChanged(int value) => AtualizarMisturaInfo();
    partial void OnMisturaDireitoIndexChanged(int value) => AtualizarMisturaInfo();

    /// <summary>Atualiza o texto da intro quando o arquivo ou o formato de vídeo (MPEG/Theora) muda.</summary>
    public void AtualizarIntroInfo()
    {
        string? intro = Ps2Projeto.FonteIntro(Pasta);
        IntroInfo = intro == null ? "Sem intro (assets/video/intro.*)." : $"{Path.GetFileName(intro)}: vai como {(VideoIndex == 1 ? "Theora" : "MPEG")}, com o som em Vorbis.";
    }

    partial void OnVideoIndexChanged(int value) => AtualizarIntroInfo();

    // o ID do disco (GID3): a conferência do formato e o aviso do prefixo da Sony enquanto o desenvolvedor digita
    partial void OnIdDoDiscoChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            IdInfo = "Sem ID: a primeira ISO sorteia um (H + 3 letras do nome + 5 números) e grava no projeto; as seguintes usam o mesmo.";
            return;
        }
        var avisos = new List<string>();
        IdInfo = Ps2Iso.ConferirId(value, avisos, out string erro) is { } id
            ? $"✔ {id}: BOOT2 = cdrom0:\\{id};1 no SYSTEM.CNF e {id}.<Nome>.iso na pasta DVD/ do OPL." + (avisos.Count > 0 ? " ⚠ " + string.Join(" ", avisos) : "")
            : "✖ " + erro + " (ao salvar, fica o ID que já estava gravado).";
    }

    /// <summary>O botão "Sortear" do ID do disco: H + as 3 letras do nome + 5 números (grava com o resto ao salvar).</summary>
    [RelayCommand]
    private void SortearIdDoDisco() =>
        IdDoDisco = Ps2Iso.SortearId(Ps2Projeto.Info(Pasta)?.Nome is { Length: > 0 } n ? n : Path.GetFileName(Path.TrimEndingDirectorySeparator(Pasta)));

    /// <summary>O desenho escolhido como no ps2projeto.json ("vu1", "ee" ou "ps2gl").</summary>
    private string DesenhoEscolhido => DesenhoIndex >= 0 && DesenhoIndex < Ps2Projeto.Desenhos.Length ? Ps2Projeto.Desenhos[DesenhoIndex] : "vu1";

    /// <summary>O desenho escolhido é o da VU1 (o recorte e o skin na borda só valem nele: as escolhas ficam desligadas).</summary>
    public bool DesenhoVu1 => DesenhoEscolhido == "vu1";

    /// <summary>
    /// As opções escolhidas na tela, ainda sem salvar, passadas pelas regras do build (<see cref="Ps2Opcoes"/>): o que o
    /// 🔨 Compilar recusaria (os erros) e o que ficaria sem efeito (os avisos), uma linha por problema. Vazio = tudo certo.
    /// </summary>
    public static string AvisoDasOpcoes(string desenho, string tela, string recorte, string skinNaBorda, int pacoteKb, string modoVideo) =>
        string.Join("\n", Ps2Opcoes.Erros(desenho, tela, recorte, skinNaBorda, pacoteKb).Concat(Ps2Opcoes.Avisos(desenho, modoVideo, lembrarDisco: true)));

    private void AtualizarAvisoOpcoes()
    {
        OnPropertyChanged(nameof(DesenhoVu1));
        string modo = Ps2Projeto.ModosVideo[Math.Clamp(ModoVideoIndex, 0, Ps2Projeto.ModosVideo.Length - 1)];
        string skin = SkinNaBordaIndex switch { 1 => "vu1", 2 => "vu1recorte", _ => "ee" };
        AvisoOpcoes = AvisoDasOpcoes(DesenhoEscolhido, TelaIndex == 1 ? "16" : "32", RecorteIndex == 1 ? "vu1" : "ee", skin, (int)(PacoteKb ?? 0), modo);
        if (AvisoOpcoes.Length > 0) Status = "⚠ " + AvisoOpcoes.Split('\n')[0];
    }

    partial void OnDesenhoIndexChanged(int value) => AtualizarAvisoOpcoes();
    partial void OnTelaIndexChanged(int value) => AtualizarAvisoOpcoes();
    partial void OnRecorteIndexChanged(int value) => AtualizarAvisoOpcoes();
    partial void OnSkinNaBordaIndexChanged(int value) => AtualizarAvisoOpcoes();
    partial void OnPacoteKbChanged(decimal? value) => AtualizarAvisoOpcoes();
    partial void OnModoVideoIndexChanged(int value) => AtualizarAvisoOpcoes();
    partial void OnConsoleIpChanged(string value) => Ps2StudioLocal.Gravar(Pasta, consoleIp: value);
    partial void OnCelularIpChanged(string value) => Ps2StudioLocal.Gravar(Pasta, celularIp: value);

    /// <summary>A escolha da tela como o projeto grava ("" = pelo nome, "-" = nenhum, senão o nome do clipe).</summary>
    public Ps2MisturaClipes? MisturaEscolhida()
    {
        string E(int i) => i <= 0 || i >= ClipesMistura.Count ? "" : i == 1 ? Ps2MisturaClipes.Nenhum : ClipesMistura[i];
        var m = new Ps2MisturaClipes { Correr = E(MisturaCorrerIndex), LadoEsquerdo = E(MisturaEsquerdoIndex), LadoDireito = E(MisturaDireitoIndex) };
        return m.Vazia ? null : m;
    }

    /// <summary>O que o jogo vai usar em cada papel (a mesma regra do personagem.c).</summary>
    private void AtualizarMisturaInfo()
    {
        List<string> nomes = _clipesCache?.Nomes ?? [];
        if (nomes.Count == 0)
        {
            MisturaInfo = "Sem clipes (o boneco da engine): a mistura fica no parado e no andar.";
            return;
        }
        int[] cl = Ps2Personagem.ClipesDaMistura(nomes, (MisturaEscolhida() ?? new Ps2MisturaClipes()).EmOrdem());
        string N(int i) => i >= 0 && i < nomes.Count ? $"\"{nomes[i]}\"" : "nenhum";
        MisturaInfo = $"No jogo: correr {N(cl[0])}, lado esquerdo {N(cl[1])}, lado direito {N(cl[2])}. O correr entra acima de 3 m/s (ps2.velocidade) e os lados com a mira (ps2.mirar).";
    }

    /// <summary>Grava o ps2projeto.json e o script.</summary>
    [RelayCommand]
    public void Salvar()
    {
        try
        {
            // o que está nas abas Cena, Spawns e Cinemáticas também vai: o build lê do disco (auditoria A1, 07/11)
            AntesDeGravar?.Invoke();
            Ps2Projeto.Salvar(Pasta, MontarInfo());
            Directory.CreateDirectory(Path.GetDirectoryName(ArquivoScript)!);
            string? avisoScript = GravarScript();
            AtualizarConteudo();
            _fotoGravada = FotoDaTela();
            Status = $"✔ {Ps2ProjetoInfo.FileName} e scripts/jogo.lua gravados às {DateTime.Now:HH:mm:ss}. As opções valem no jogo depois de 🔨 Compilar ou ▶ Jogar." + avisoScript;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            // pasta só de leitura, arquivo aberto noutro programa, um .json da pasta quebrado: o projeto fica como estava
            Status = "✖ O projeto não foi salvo: " + e.Message;
        }
    }

    /// <summary>Chamado antes de gravar e de compilar: a janela grava aqui os painéis que têm mudança.</summary>
    public Action? AntesDeGravar { get; set; }

    private string _fotoGravada = "";
    private string _scriptGravado = "";

    /// <summary>A tela do jeito que iria para o disco agora.</summary>
    private string FotoDaTela() => System.Text.Json.JsonSerializer.Serialize(MontarInfo()) + "\n" + Script;

    /// <summary>Tem opção ou script na tela que ainda não foi gravado.</summary>
    public bool TemMudanca => FotoDaTela() != _fotoGravada;

    /// <summary>Guarda o estado de agora como "o que está no disco" (depois de abrir o projeto).</summary>
    public void MarcarComoGravado()
    {
        _fotoGravada = FotoDaTela();
        _scriptGravado = File.Exists(ArquivoScript) ? File.ReadAllText(ArquivoScript) : "";
    }

    /// <summary>
    /// Grava o script sem apagar edição feita fora do Studio (auditoria A8): se o arquivo mudou e o editor não, o editor
    /// recebe o arquivo; se os dois mudaram, o arquivo vira .bak antes. Devolve o aviso para o status.
    /// </summary>
    private string? GravarScript()
    {
        string noDisco = File.Exists(ArquivoScript) ? File.ReadAllText(ArquivoScript) : "";
        string? aviso = null;
        if (noDisco != _scriptGravado && noDisco.Length > 0 && noDisco != Script)
        {
            if (Script == _scriptGravado)
            {
                Script = noDisco;
                aviso = " O jogo.lua mudou fora do Studio: o editor pegou a versão nova.";
            }
            else
            {
                File.Copy(ArquivoScript, ArquivoScript + ".bak", overwrite: true);
                aviso = " ⚠ O jogo.lua também mudou fora do Studio: a versão de fora ficou em jogo.lua.bak.";
            }
        }
        File.WriteAllText(ArquivoScript, Script);
        _scriptGravado = Script;
        return aviso;
    }

    private Ps2ProjetoInfo MontarInfo()
    {
        Ps2ProjetoInfo info = Ps2Projeto.Info(Pasta) ?? new Ps2ProjetoInfo();
        info.Desenho = Ps2Projeto.Desenhos[Math.Clamp(DesenhoIndex, 0, Ps2Projeto.Desenhos.Length - 1)];
        info.Video = VideoIndex == 1 ? "theora" : "mpeg";
        info.Texturas = Ps2Projeto.TexturasModos[Math.Clamp(TexturasIndex, 0, Ps2Projeto.TexturasModos.Length - 1)];
        info.Paleta = PaletaIndex == 1 ? "lab" : "rgb";
        info.Tela = TelaIndex == 1 ? "16" : "32";
        info.ModoVideo = Ps2Projeto.ModosVideo[Math.Clamp(ModoVideoIndex, 0, Ps2Projeto.ModosVideo.Length - 1)];
        info.TelaLarga = Ps2Projeto.TelasLargas[Math.Clamp(TelaLargaIndex, 0, Ps2Projeto.TelasLargas.Length - 1)];
        info.Regiao = RegiaoIndex == 1 ? "PAL" : "NTSC";
        info.Recorte = RecorteIndex == 1 ? "vu1" : "ee";
        info.SkinNaBorda = SkinNaBordaIndex switch { 1 => "vu1", 2 => "vu1recorte", _ => info.SkinNaBorda == null ? null : "ee" };
        int kb = (int)Math.Max(0, PacoteKb ?? 0);
        info.PacoteKb = kb == 0 ? 0 : Math.Max(kb, Ps2ProjetoInfo.PacoteKbMinimo); // abaixo do mínimo o build recusa
        info.PersonagensNaTela = (int)Math.Clamp(PersonagensNaTela ?? 0, 0, Ps2ProjetoInfo.PersonagensNaTelaMax);
        // DT-493: fora dos limites o build recusa com a mensagem certa (Ps2Projeto.Build); aqui só não grava negativo
        info.PacoteVu1Kb = (int)Math.Max(0, PacoteVu1Kb ?? 0);
        info.ModelosMax = (int)Math.Max(0, ModelosMax ?? 0);
        info.PacoteSalaKb = (int)Math.Max(0, PacoteSalaKb ?? 0);
        info.VramSalaKb = (int)Math.Max(0, VramSalaKb ?? 0);
        if (FonteIndex >= 0 && FonteIndex < _fontesFonte.Count) info.Fonte = _fontesFonte[FonteIndex];
        info.FonteTamanho = (int)Math.Clamp(FonteTamanho ?? 16, 6, 40);
        info.Comandos = LerComandos(Comandos);
        info.Menu = Menu;
        info.Online = Online;
        info.Https = Https;
        info.Queda30 = Queda30;
        info.Multitap = Multitap;
        info.SemMarcaEngine = SemMarcaEngine;
        info.MusicaLobby = LobbyNoArquivo(MusicaLobby);
        info.ItemSalaEspera = Ps2Projeto.ModosItemSalaEspera[Math.Clamp(ItemSalaEsperaIndex, 0, Ps2Projeto.ModosItemSalaEspera.Length - 1)].Json;
        info.Versao = System.Text.RegularExpressions.Regex.IsMatch(VersaoJogo.Trim(), @"^\d{1,2}\.\d{2}$") ? VersaoJogo.Trim() : "1.00";
        // o ID (GID3): vazio apaga (a próxima ISO sorteia); fora do formato, fica o que estava gravado (o aviso no IdInfo)
        if (string.IsNullOrWhiteSpace(IdDoDisco)) info.Id = null;
        else if (Ps2Iso.ConferirId(IdDoDisco, new List<string>(), out _) is { } idOk) info.Id = idOk;
        // FR5: a ordem dos arquivos na ISO, um caminho por linha (as linhas vazias saem; nenhuma = a ordem de sempre)
        List<string> ordem = [.. (OrdemDisco ?? "").Split('\n').Select(l => l.Trim().Replace('\\', '/')).Where(l => l.Length > 0)];
        info.OrdemDisco = ordem.Count > 0 ? ordem : null;
        info.Personagem = PersonagemIndex > 0 ? CharacterPresets.Names[PersonagemIndex - 1] : "";
        info.Mistura = MisturaEscolhida(); // os clipes da mistura (DT-193, a aba 🧱 Modelos 3D)
        return info;
    }

    /// <summary>
    /// Copia um arquivo para a pasta de assets certa pelo tipo: um modelo 3D (.dff, .obj, .gltf, .glb, .fbx, .ply) vira
    /// objeto, ou o jogador, ou um ator (<paramref name="destino"/>); vídeo, a intro; .mid/.sf2, a música. Um modelo com
    /// esqueleto e o destino <see cref="DestinoModelo.Perguntar"/> não é importado: a mensagem começa com "❓" e a tela
    /// pergunta (nada troca o jogador sem a pessoa escolher). Devolve a mensagem.
    /// </summary>
    /// <summary>
    /// S3 (11/11/2026): o modelo da biblioteca da engine (o arquivo .prefab.json de biblioteca/pacotes) como objeto do jogo de
    /// PS2 (<see cref="Ps2Importar.DaBiblioteca"/>: as texturas originais, o tamanho do modelo, a licença conferida).
    /// </summary>
    public string ImportarDaBiblioteca(string prefab, bool permitirSemLicenca = false)
    {
        string msg;
        try
        {
            string? raiz = BibliotecaModelos.Raiz(Pasta);
            ModeloBiblioteca? m = raiz == null ? null : BibliotecaModelos.Listar(raiz)
                .FirstOrDefault(x => string.Equals(Path.GetFullPath(x.Arquivo), Path.GetFullPath(prefab), StringComparison.OrdinalIgnoreCase));
            if (m == null)
            {
                msg = $"✖ {Path.GetFileName(prefab)} não é um modelo da biblioteca (biblioteca/pacotes).";
            }
            else
            {
                Ps2Importacao r = Ps2Importar.DaBiblioteca(Pasta, m, permitirSemLicenca);
                msg = $"✔ {m.Id}: {r.Triangulos} triângulos, {r.Texturas} textura(s) em assets/ia/{Path.GetFileName(r.Pasta)} (aba 🧱 Modelos 3D)."
                      + (r.Avisos.Count > 0 ? " " + string.Join(" ", r.Avisos) : "");
                AtualizarConteudo();
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or System.Text.Json.JsonException)
        {
            msg = "✖ Biblioteca: " + ex.Message;
        }
        Status = msg;
        return msg;
    }

    public string Importar(string arquivo, DestinoModelo destino = DestinoModelo.Perguntar)
    {
        string ext = Path.GetExtension(arquivo).ToLowerInvariant();
        try
        {
            string msg;
            switch (ext)
            {
                case ".glb" or ".gltf" or ".fbx" or ".dff" when destino == DestinoModelo.Jogador:
                    Ps2Importar.Jogador(Pasta, arquivo);
                    msg = ext == ".dff"
                        ? $"✔ {Path.GetFileName(arquivo)} e os .anm dele → {Ps2Personagem.PastaPersonagem}/ (o jogador RenderWare)"
                        : $"✔ {Path.GetFileName(arquivo)} → {Ps2Personagem.PastaPersonagem}/personagem.glb (o jogador)";
                    if (Ps2Importar.AvisoHumano(arquivo) is { Length: > 0 } humano) msg += " ! " + humano; // MJ4
                    break;
                case ".glb" or ".gltf" or ".fbx" or ".dff" when destino == DestinoModelo.Ator:
                {
                    string nome = Ps2Importar.Ator(Pasta, arquivo);
                    msg = $"✔ {Path.GetFileName(arquivo)} é o ator \"{nome}\" (assets/atores/{nome}{(ext == ".dff" ? "/" : ".glb")}): ps2.entidade_ator(n, \"{nome}\") no Lua ou o campo Ator nos 👾 Spawns.";
                    if (Ps2Importar.AvisoHumano(arquivo) is { Length: > 0 } humanoAtor) msg += " ! " + humanoAtor; // MJ4
                    break;
                }
                case ".glb" or ".gltf" or ".fbx" or ".dff" when destino == DestinoModelo.Perguntar && Ps2Importar.TemEsqueleto(arquivo):
                    msg = $"❓ {Path.GetFileName(arquivo)} tem esqueleto: escolha se é o jogador, um ator (inimigo ou NPC) ou um objeto parado.";
                    break;
                case ".dff" or ".obj" or ".gltf" or ".glb" or ".fbx" or ".ply":
                {
                    if (destino is DestinoModelo.Jogador or DestinoModelo.Ator)
                        throw new ArgumentException("o jogador e os atores animados vêm de um .glb, .gltf, .fbx ou .dff com esqueleto.");
                    // MJ7: em um passo, com a prévia do PS2, a colisão e o orçamento no registro
                    Ps2ImportacaoUmPasso u = Ps2ImportarUmPasso.Importar(Pasta, arquivo);
                    Ps2Importacao r = u.Importacao;
                    msg = $"✔ {Path.GetFileName(arquivo)}: {r.Triangulos} triângulos, {r.Texturas} textura(s) em assets/ia/{Path.GetFileName(r.Pasta)} (aba 🧱 Modelos 3D)." + (r.Avisos.Count > 0 ? " " + string.Join(" ", r.Avisos) : "");
                    foreach (string l in u.Linhas()) Escrever(l);
                    break;
                }
                case ".mid" or ".midi":
                    msg = Copiar(arquivo, Ps2Musica.PastaMusica, "musica" + ext, "*.mid*");
                    break;
                case ".sf2":
                    msg = Copiar(arquivo, Ps2Musica.PastaMusica, "instrumentos.sf2", "*.sf2");
                    break;
                case ".ogg":
                    msg = Copiar(arquivo, "assets/video", "intro.ogg", "intro.ogg");
                    break;
                case ".mp4" or ".mkv" or ".mov" or ".avi" or ".webm" or ".mpg" or ".mpeg" or ".m4v" or ".ogv" or ".m2v":
                    msg = Copiar(arquivo, "assets/video", "intro" + ext, "intro.*", manter: "intro.ogg");
                    break;
                default:
                    msg = $"✖ {Path.GetFileName(arquivo)}: o PS2 importa modelos 3D (.dff, .obj, .gltf, .glb, .fbx, .ply), vídeo (intro), .mid/.sf2 (música) ou .ogg (o som da intro MPEG).";
                    break;
            }
            AtualizarConteudo();
            Status = msg;
            return msg;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or FormatException or System.Text.Json.JsonException)
        {
            Status = $"✖ {Path.GetFileName(arquivo)}: {e.Message}";
            return Status;
        }
    }

    /// <summary>Põe o arquivo na pasta (troca o que estava lá do mesmo tipo: o jogo usa um só).</summary>
    private string Copiar(string arquivo, string pasta, string destino, string padrao, string? manter = null)
    {
        string dir = Path.Combine(Pasta, pasta);
        Directory.CreateDirectory(dir);
        foreach (string velho in Directory.EnumerateFiles(dir, padrao))
            if (!string.Equals(Path.GetFileName(velho), manter, StringComparison.OrdinalIgnoreCase)) File.Delete(velho);
        File.Copy(arquivo, Path.Combine(dir, destino), overwrite: true);
        return $"✔ {Path.GetFileName(arquivo)} → {pasta}/{destino}";
    }

    private void Escrever(string linha) => _ui(() => Log += linha + "\n");

    /// <summary>Roda o trabalho fora da interface, com o botão travado enquanto isso.</summary>
    private async Task Trabalho(string titulo, Func<bool> acao)
    {
        if (Aguarde()) return;
        Ocupado = true;
        _trabalhoAtual = titulo;
        Status = "⏳ " + titulo + "...";
        Log = "";
        bool ok = false;
        string? erro = null;
        try
        {
            ok = await Task.Run(acao);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // qualquer erro (um cena.json quebrado, por exemplo) vira mensagem: não derruba o Studio nem deixa os botões presos
            erro = e.Message;
            Escrever("✖ " + e.Message);
        }
        _ui(() =>
        {
            Ocupado = false;
            _trabalhoAtual = "";
            Status = ok ? $"✔ {titulo}: pronto." : $"✖ {titulo}: {erro ?? "não deu certo"}. O registro completo está em ▶ Testar e lançar › ▶ Jogar.";
            // DT-489: a rodada mediu o pico do pacote do quadro: propõe o pacoteKb (o 0 tira 10,6 MB do heap)
            if (Ps2ProjetoInfo.PacoteKbProposto(Log, (int)(PacoteKb ?? 0)) is int kb)
                Status += $" O pico do pacote do quadro pede \"pacoteKb\": {kb} (hoje {((PacoteKb ?? 0) > 0 ? PacoteKb + " KB" : "0, o pior caso")}).";
            if (!ok) TrabalhoFalhou?.Invoke();
        });
    }

    private string _trabalhoAtual = "";

    /// <summary>Um trabalho falhou: a janela abre a aba onde está o registro.</summary>
    public event Action? TrabalhoFalhou;

    /// <summary>Se já há um trabalho rodando, diz qual em vez de ignorar o clique (auditoria A6).</summary>
    private bool Aguarde()
    {
        if (!Ocupado) return false;
        Status = _trabalhoAtual.Length > 0 ? $"⏳ Aguarde: {_trabalhoAtual} ainda está em andamento." : "⏳ Aguarde: outra ação ainda está em andamento.";
        return true;
    }

    private bool CompilarAqui(bool disco)
    {
        Ps2Build b = Ps2Projeto.Compilar(_f, Pasta, disco: disco, aoVivo: l => Escrever("  " + l));
        foreach (string p in b.Problemas) Escrever("! " + p);
        Escrever(b.Ok ? $"Build OK: {b.Elf} ({b.ModelosIa} objeto(s), {b.SonsIa} som(ns))" : "Build falhou.");
        return b.Ok;
    }

    /// <summary>Gera o scripts/jogo.lua pela descrição com o Qwen2.5-Coder (conferido no Lua do PC) e põe no editor;
    /// gravar continua sendo pelo "Salvar".</summary>
    [RelayCommand]
    private async Task GerarScript()
    {
        if (Aguarde()) return;
        IaFerramentas iaTools = IaFerramentas.DoAmbienteOuRepositorio(_f.RepoRoot);
        IaModuloDisponibilidade mod = IaModulosStatus.Obter(iaTools, IaModuloRecurso.Codigo);
        if (!mod.Pronto)
        {
            Status = "⚠ Módulo de código IA incompleto: " + string.Join("; ", mod.Faltando) + ". Abra Módulos e modelos de IA.";
            return;
        }
        var ia = new Ps2ScriptIa(_f.RepoRoot, iaTools, Executor) { ModeloForcado = ModeloScriptIndex == 1 ? "qwen3" : "qwen25" };
        string pedido = PedidoScript;
        Ocupado = true;
        Status = $"⏳ O {ia.NomeModelo} está escrevendo o script (a 1ª vez carrega o modelo)...";
        ConferenciaScript = "";
        Ps2ScriptGerado r;
        try
        {
            r = await Task.Run(() => ia.Gerar(pedido, s => _ui(() => ConferenciaScript += s + "\n")));
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            r = new Ps2ScriptGerado(false, "", "ERRO " + e.Message, 0, []);
        }
        _ui(() =>
        {
            Ocupado = false;
            if (r.Script.Length > 0) Script = r.Script;
            Status = r.Ok
                ? $"✔ Script gerado e conferido no Lua do PC ({r.Tentativas} tentativa(s)): {r.Conferencia}. Confira, salve e jogue (o jogo confere de novo: LUAJOGO)."
                : $"✖ O script não passou na conferência: {r.Conferencia}" + (r.Script.Length > 0 ? " (o último ficou no editor para você corrigir)." : "");
        });
    }

    /// <summary>Usa uma imagem como o mapa de altura do terreno (copia para assets/terreno/altura.png; claro = alto).</summary>
    public void UsarMapaAltura(string imagem)
    {
        try
        {
            string dest = Path.Combine(Pasta, "assets", Ps2Terreno.Pasta, Ps2Terreno.ArquivoAltura);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(imagem, dest, overwrite: true);
            AtualizarConteudo();
            Status = $"✔ {Path.GetFileName(imagem)} é o mapa de altura do terreno (o próximo build leva).";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // a imagem sumiu, o caminho não serve ou a pasta não aceita escrita: o terreno continua o que era
            Status = $"✖ {Path.GetFileName(imagem)} não virou o mapa de altura: {e.Message}";
        }
    }

    /// <summary>Importa um TIM2 (.tm2) como sprite (item 51b): cada imagem vira um quadro em assets/sprites.</summary>
    public void ImportarTim2(string tm2)
    {
        try
        {
            string pasta = Ps2Tim2.ImportarComoSprite(Pasta, tm2);
            AtualizarConteudo();
            Status = $"✔ {Path.GetFileName(tm2)} virou o sprite {Path.GetFileName(pasta)} (assets/sprites).";
        }
        catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException)
        {
            Status = "✖ TIM2: " + e.Message;
        }
    }

    /// <summary>DS11 i (20/11/2026): o que tem dentro de um TIM2 (o ps1cli ps2 tm2 info), no registro e no rodapé.</summary>
    public string VerTim2(string tm2)
    {
        try
        {
            List<string> linhas = Ps2Tim2.Descrever(tm2);
            Escrever($"{Path.GetFileName(tm2)}: {linhas.Count} imagem(ns)");
            foreach (string l in linhas) Escrever("  " + l);
            Status = $"✔ {Path.GetFileName(tm2)}: " + string.Join(" | ", linhas);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException)
        {
            Status = "✖ TIM2: " + e.Message;
        }
        return Status;
    }

    /// <summary>DS11 i: cada imagem de um TIM2 vira PNG (o ps1cli ps2 tm2 png).</summary>
    public string Tim2ParaPng(string tm2, string png)
    {
        try
        {
            List<string> feitos = Ps2Tim2.Tim2ParaPng(tm2, png);
            Status = $"✔ {feitos.Count} PNG gravado(s): {string.Join(", ", feitos.Select(Path.GetFileName))}";
        }
        catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException)
        {
            Status = "✖ TIM2: " + e.Message;
        }
        return Status;
    }

    /// <summary>Grava uma imagem como TIM2 (.tm2) de 8 bits com a paleta na ordem do GS (item 51b).</summary>
    public void ExportarTim2(string imagem, string saida, int bits = 8)
    {
        try
        {
            Ps2Tim2.PngParaTim2(imagem, saida, bits);
            Status = $"✔ {Path.GetFileName(saida)} gravado ({bits} bits).";
        }
        catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException)
        {
            Status = "✖ TIM2: " + e.Message;
        }
    }

    /// <summary>Gera o mapa de altura de uma foto ou desenho com o Depth-Anything V2 Small (no processador, ~1 s).</summary>
    public async Task GerarRelevo(string foto)
    {
        if (Aguarde()) return;
        IaFerramentas iaTools = IaFerramentas.DoAmbienteOuRepositorio(_f.RepoRoot);
        var ia = new Ps2Relevo(iaTools, Executor);
        List<string> faltaRelevo = ia.Falta();
        if (faltaRelevo.Count > 0)
        {
            Status = "⚠ Módulo de relevo IA incompleto: " + string.Join("; ", faltaRelevo) + ". Abra Módulos e modelos de IA.";
            return;
        }
        bool inverter = RelevoInverter;
        Ocupado = true;
        Status = "⏳ O Depth-Anything V2 Small está lendo o relevo da imagem...";
        Ps2RelevoGerado r;
        try
        {
            r = await Task.Run(() => ia.GerarAsync(foto, Pasta, inverter));
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            r = new Ps2RelevoGerado(false, null, e.Message);
        }
        _ui(() =>
        {
            Ocupado = false;
            AtualizarConteudo();
            Status = r.Ok ? $"✔ {r.Mensagem} O mapa ficou em assets/terreno/altura.png (o próximo build leva)." : $"✖ {r.Mensagem}";
        });
    }

    /// <summary>Confere o script do editor no Lua do PC (o mesmo validador da IA).</summary>
    [RelayCommand]
    private async Task ConferirScript()
    {
        var ia = new Ps2ScriptIa(_f.RepoRoot, Executor);
        if (!File.Exists(ia.LuaPc))
        {
            Status = "✖ Falta o Lua do PC: sh tools/ps2_setup/lua_pc.sh";
            return;
        }
        (bool ok, string linha) = await ia.Conferir(Script);
        Status = (ok ? "✔ " : "✖ ") + linha;
    }

    [RelayCommand]
    private Task Compilar()
    {
        Salvar();
        return Trabalho("Compilar", () => CompilarAqui(false));
    }

    /// <summary>Grava, compila e devolve o ELF do jogo (null = não compilou; o motivo vai para o registro): o ▶ Jogar aqui usa.</summary>
    public async Task<string?> CompilarParaJogarAqui()
    {
        Salvar();
        bool ok = false;
        await Trabalho("Compilar para jogar aqui", () => ok = CompilarAqui(false));
        string elf = Path.Combine(Pasta, "build", "jogo.elf");
        return ok && File.Exists(elf) ? elf : null;
    }

    /// <summary>Compila e abre o jogo no emulador (o Play!, ou o PCSX2 com a BIOS do console do usuário).</summary>
    [RelayCommand]
    private Task Jogar(string? emulador)
    {
        Salvar();
        bool pcsx2 = string.Equals(emulador, "pcsx2", StringComparison.OrdinalIgnoreCase);
        bool rede = Pcsx2Rede, multitap = Pcsx2Multitap;
        return Trabalho(pcsx2 ? "Jogar no PCSX2" : "Jogar no Play!", () =>
        {
            if (!CompilarAqui(false)) return false;
            string elf = Path.Combine(Pasta, "build", "jogo.elf");
            if (pcsx2 && (rede || multitap)) Escrever($"PCSX2 com {(multitap ? "o multitap (4 controles)" : "")}{(multitap && rede ? " e " : "")}{(rede ? "a rede" : "")}.");
            Ps2Execucao r = pcsx2 ? Ps2Pcsx2.Rodar(_f, elf, TimeSpan.FromSeconds(30), fechar: false, rede: rede, multitap: multitap, jogar: true) : Ps2Projeto.Rodar(_f, elf, TimeSpan.FromSeconds(30), fechar: false);
            foreach (string l in r.Linhas) Escrever(l);
            if (r.Problema != null) Escrever("! " + r.Problema);
            return r.Abriu;
        });
    }

    /// <summary>
    /// MJ7: a prévia de um modelo no PCSX2 num clique: um projeto novo em <TEMP_DIR>/ps2_previa só com o objeto (na fila
    /// de teste, na frente do jogador), compilado e aberto; o relatório da importação vai para o registro.
    /// </summary>
    public Task PreviaNoPcsx2(string arquivo) => Trabalho("Ver no PCSX2", () =>
    {
        string temp = Path.Combine(Path.GetTempPath(), "ps2_previa");
        var (prev, rel) = Ps2ImportarUmPasso.ProjetoDePrevia(_f, arquivo, 1f, temp);
        foreach (string l in rel.Linhas()) Escrever(l);
        Ps2Build b = Ps2Projeto.Compilar(_f, prev);
        foreach (string p in b.Problemas) Escrever("! " + p);
        if (!b.Ok || b.Elf == null) return false;
        Ps2Execucao r = Ps2Pcsx2.Rodar(_f, b.Elf, TimeSpan.FromSeconds(30), fechar: false, jogar: true);
        if (r.Problema != null) Escrever("! " + r.Problema);
        Escrever($"A prévia está em {prev} (apague a pasta quando não precisar mais).");
        return r.Abriu;
    });

    /// <summary>A fita (item 49k): compila o build de gravação e abre o Play!; a pessoa joga e segura Select + Start por
    /// 2 s para parar; a fita vai para fitas/ do projeto.</summary>
    [RelayCommand]
    private Task GravarFita()
    {
        Salvar();
        return Trabalho("Gravar uma partida", () =>
        {
            Escrever("Jogue no Play!; para parar e gravar, segure Select + Start por 2 s (até 15 min).");
            var (fita, linhas, problema) = Ps2Fita.Gravar(_f, Pasta, TimeSpan.FromMinutes(15));
            foreach (string l in linhas.Where(l => l.StartsWith("PS2ENGINE:FITA", StringComparison.Ordinal))) Escrever(l);
            if (fita is null)
            {
                Escrever("! " + problema);
                return false;
            }
            Ps2FitaInfo i = Ps2Fita.Ler(File.ReadAllBytes(fita))!;
            Escrever($"✔ {Path.GetFileName(fita)}: {i.Quadros} quadros ({i.Segundos:0.#} s) em {i.Entradas} entradas.");
            return true;
        });
    }

    /// <summary>Repete a fita mais nova no Play! (sem ninguém) e confere o estado no fim.</summary>
    [RelayCommand]
    private Task RepetirFita()
    {
        Salvar();
        return Trabalho("Repetir a última fita", () =>
        {
            string? fita = Ps2Fita.Listar(Pasta).FirstOrDefault();
            if (fita is null)
            {
                Escrever("! O projeto não tem fitas: grave uma partida antes (⏺ Gravar partida).");
                return false;
            }
            Escrever($"Repetindo {Path.GetFileName(fita)}...");
            Ps2FitaRepeticao r = Ps2Fita.Repetir(_f, Pasta, fita);
            Escrever((r.Ok ? "✔ " : "✖ ") + r.Detalhe);
            return r.Ok;
        });
    }

    [RelayCommand]
    private Task GerarIso()
    {
        Salvar();
        // DS11 (20/11/2026): a ISO de entrega da regra 27, a mesma do ps1cli ps2 entrega (Core/Ps2/Ps2Entrega): o build
        // ENTREGA=sim (sem os autotestes que travavam a VRAM no SCPH-90006), o ID do jogo e a pasta do OPL. Antes o botão
        // compilava o disco com os autotestes.
        return Trabalho("Gerar a ISO", () =>
        {
            Ps2Build b = Ps2Entrega.Compilar(_f, Pasta, aoVivo: l => Escrever("  " + l));
            foreach (string p in b.Problemas) Escrever("! " + p);
            Escrever(b.Ok ? $"Build de entrega OK (ENTREGA=sim): {b.Elf}" : "Build falhou.");
            if (!b.Ok) return false;
            Ps2EntregaPronta e = Ps2Entrega.Montar(Pasta);
            foreach (string a in e.Disco!.Avisos.Concat(e.Apps.Avisos)) Escrever("! " + a);
            Escrever($"ISO: {e.Disco.Iso} ({e.Disco.Setores} setores, {e.Disco.Arquivos} arquivos; o ID {e.Id}) e a aba Apps em {e.Apps.Pasta}.");
            // ES9 (29/11): o disco pronto conferido (o ID, o BOOT2 de dentro da ISO, o tamanho e o ELF da aba Apps)
            List<string> conf = Ps2Entrega.Conferir(e);
            foreach (string c in conf) Escrever("✖ " + c);
            if (conf.Count > 0) return false;
            Escrever("✔ Conferido: o ID no padrão do OPL, o BOOT2 da ISO com o ID, o tamanho dentro do DVD-5 e o ELF da aba Apps.");
            Escrever($"Para o console: copie o conteúdo de {e.RaizOpl} para a raiz do pendrive (FAT32), ou grave a ISO num DVD-R.");
            return true;
        });
    }

    /// <summary>
    /// DS11 e (20/11/2026): reinicia o ps2link do console pela rede (o <c>ps1cli ps2 console reiniciar</c>): o jogo que
    /// estava rodando para e o console volta a esperar o próximo.
    /// </summary>
    [RelayCommand]
    private Task ReiniciarConsole()
    {
        string ip = ConsoleIp.Trim();
        return Trabalho($"Reiniciar o console {ip}", () =>
        {
            if (!System.Net.IPAddress.TryParse(ip, out _))
            {
                Escrever("✖ Escreva o IP do PS2 (o mesmo do 📡 Mandar o jogo ao PS2).");
                return false;
            }
            var (ok, saida) = Ps2Console.Reiniciar(_f, ip);
            if (saida.Length > 0) Escrever(saida);
            Escrever(ok ? $"✔ O console em {ip} recebeu o reiniciar." : $"✖ O console em {ip} não respondeu: está ligado no ps2link e na mesma rede?");
            return ok;
        });
    }

    /// <summary>Manda o jogo ao PS2 de verdade (que já está no ps2link, ver docs/ps2/TESTE_NO_CONSOLE.md).</summary>
    [RelayCommand]
    private Task EnviarConsole()
    {
        Salvar();
        string ip = ConsoleIp.Trim();
        // 07/11 (C8): ✋ Parar de esperar solta os botões; quando o jogo responde, o ps2client fica vivo (o host: do jogo segue)
        _consoleCancelar?.Dispose();
        _consoleCancelar = new CancellationTokenSource();
        CancellationToken ct = _consoleCancelar.Token;
        bool relatorio = ConsoleRelatorio;
        return Trabalho($"Mandar ao PS2 {ip}", () =>
        {
            if (relatorio)
            {
                // a versão de teste: o RELATORIO/ e as fotos vão para a pasta build do PC pelo host: (o 📡 Console mostra)
                Ps2Build b = Ps2Projeto.Compilar(_f, Pasta, relatorio: true, aoVivo: l => Escrever("  " + l));
                foreach (string p in b.Problemas) Escrever("! " + p);
                Escrever(b.Ok ? $"Build OK (com o relatório): {b.Elf}" : "Build falhou.");
                if (!b.Ok) return false;
            }
            else if (!CompilarAqui(false)) return false;
            Ps2Execucao r = Ps2Console.Enviar(_f, ip, Path.Combine(Pasta, "build", "jogo.elf"), TimeSpan.FromSeconds(60), cancelar: ct,
                                              manterAoResponder: true);
            foreach (string l in r.Linhas) Escrever(l);
            if (r.Problema != null) Escrever("! " + r.Problema);
            if (ct.IsCancellationRequested) Escrever("✋ Parou de esperar (o pedido do botão).");
            bool respondeu = r.Linhas.Any(l => l.StartsWith("PS2ENGINE:FRAME 300", StringComparison.Ordinal)) && !r.Linhas.Any(l => l.Contains(" FAIL", StringComparison.Ordinal));
            if (respondeu) Escrever("✔ O jogo respondeu; o ps2client segue aberto para o host: do jogo.");
            return respondeu;
        });
    }

    private CancellationTokenSource? _consoleCancelar;

    /// <summary>
    /// 07/11 (S3, o "Ao vivo" do PS1): grava as texturas dos objetos e o microprograma da VU1 na pasta build (o host: do
    /// jogo no ps2link); no console, L3 + R3 troca tudo, com o script, sem reiniciar o jogo (o <c>Ps2Recarga</c>).
    /// </summary>
    [RelayCommand]
    private Task AtualizarAoVivo() => Trabalho("Atualizar ao vivo", () =>
    {
        var problemas = new List<string>();
        int texturas = 0;
        foreach (string nome in Ps2Projeto.NomesModelos(Pasta))
            if (Ps2Recarga.GravarTextura(Pasta, nome, problemas) is { } arq)
            {
                texturas++;
                Escrever($"🖼 {nome} → {Path.GetFileName(arq)}");
            }
        string? vu1 = Ps2Recarga.GravarMicroprograma(_f, Pasta, problemas);
        if (vu1 != null) Escrever($"⚙ o microprograma da VU1 → {Path.GetFileName(vu1)}");
        foreach (string p in problemas) Escrever("! " + p);
        Escrever(texturas + (vu1 != null ? 1 : 0) > 0
            ? $"✔ {texturas} textura(s){(vu1 != null ? " e o microprograma" : "")} prontos: no console, aperte L3 + R3 (o jogo troca sem reiniciar)."
            : "Nada gravado (veja os avisos acima).");
        return texturas > 0 || vu1 != null;
    });

    private System.Diagnostics.Process? _depuracaoCliente;

    /// <summary>
    /// 18/11/2026 (item C da depuração pela rede): o 🐞 do 📡 Console dentro do Studio. Compila o build de depuração (o
    /// ps2gdb), manda ao console pelo ps2client, espera o jogo parar para o GDB e liga no stub (IP:12); devolve a conexão e
    /// os símbolos do ELF. O ps2client fica aberto enquanto se depura (ele serve o host: do jogo).
    /// </summary>
    public Task<(GdbRemoto? Gdb, ElfSimbolos? Simbolos, string? Erro)> LigarDepuracaoNoConsole(CancellationToken cancelar)
    {
        string ip = ConsoleIp.Trim();
        return Task.Run<(GdbRemoto?, ElfSimbolos?, string?)>(() =>
        {
            if (!System.Net.IPAddress.TryParse(ip, out _)) return (null, null, "Escreva o IP do PS2 (o mesmo do 📡 Mandar o jogo ao PS2).");
            Ps2Build b = Ps2Projeto.Compilar(_f, Pasta, depurar: true);
            if (!b.Ok) return (null, null, "O build de depuração falhou: " + string.Join("; ", b.Problemas.Take(3)));
            string elf = Path.Combine(Pasta, "build", "jogo.elf");
            FecharDepuracao();
            string? erro = Ps2Console.IniciarDepuracao(_f, ip, elf, TimeSpan.FromSeconds(60), out System.Diagnostics.Process? cli, cancelar);
            if (erro != null) return (null, null, erro);
            _depuracaoCliente = cli;
            try
            {
                GdbRemoto g = GdbRemoto.Conectar(ip, Ps2Console.PortaGdb, 5000);
                ElfSimbolos? s = null;
                try
                {
                    s = ElfSimbolos.Ler(elf);
                }
                catch (Exception e) when (e is IOException or InvalidDataException)
                {
                    // sem os nomes: lê e para por endereço
                    System.Diagnostics.Trace.TraceWarning($"[Ps2ProjetoViewModel] Símbolos ELF indisponíveis: {e.Message}");
                }
                return (g, s, null);
            }
            catch (IOException e)
            {
                FecharDepuracao();
                return (null, null, $"O jogo parou para o GDB, mas o stub do ps2gdb em {ip}:{Ps2Console.PortaGdb} não respondeu ({e.Message}).");
            }
        });
    }

    /// <summary>Fecha o ps2client da depuração (o ✖ Desligar do 🐞).</summary>
    public void FecharDepuracao()
    {
        Ps2Console.Fechar(_depuracaoCliente);
        _depuracaoCliente = null;
    }

    /// <summary>
    /// 07/11 (D1): o depurador com ponto de parada e registradores no PS2 de verdade (o ps2gdb pela rede): abre um
    /// terminal com o <c>ps1cli ps2 console depurar</c> (o GDB do ps2dev, para quem quer os comandos dele). Desde 18/11 o
    /// 📡 Console também depura dentro do Studio (o painel 🐞 Depurar no console). No PCSX2 não há como (a interface PINE
    /// só lê e escreve a memória, e o PCSX2 2.8 não tem servidor GDB): lá vale o 🐞 Depurador do EE pelo PINE.
    /// </summary>
    [RelayCommand]
    private void DepurarConsole()
    {
        string ip = ConsoleIp.Trim();
        if (!System.Net.IPAddress.TryParse(ip, out _))
        {
            Status = "✖ Escreva o IP do PS2 (o mesmo do 📡 Mandar o jogo ao PS2).";
            return;
        }
        string cli = Path.Combine(_f.RepoRoot, "src", "Ps1Engine.Cli", "bin", "Debug", "net8.0", "ps1cli.dll");
        if (!File.Exists(cli))
        {
            Status = "✖ Falta o ps1cli compilado (verify.py dotnet).";
            return;
        }
        try
        {
            System.Diagnostics.ProcessStartInfo psi;
            if (OperatingSystem.IsWindows())
            {
                psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/k dotnet \"{cli}\" ps2 console depurar {ip} \"{Pasta}\"") { UseShellExecute = true };
            }
            else
            {
                string[] term = Ps1Engine.Core.Common.SistemaOperacional.ArgumentosTerminalLinux($"dotnet '{cli}' ps2 console depurar {ip} '{Pasta}'; echo; echo Fim do depurador. Pressione Enter...; read _");
                if (term.Length == 0)
                {
                    Status = "✖ Nenhum terminal encontrado. No Debian/Ubuntu: sudo apt install xterm";
                    return;
                }
                psi = new System.Diagnostics.ProcessStartInfo(term[0]) { UseShellExecute = false };
                foreach (string a in term.Skip(1)) psi.ArgumentList.Add(a);
            }
            System.Diagnostics.Process.Start(psi);
            Status = $"🐞 O terminal do GDB abriu: o jogo vai em build de depuração ao PS2 {ip} (ps2gdb, licença só não comercial: não distribua esse build).";
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Status = "✖ Não abriu o terminal: " + e.Message;
        }
    }

    /// <summary>Para de esperar o console (o botão ✋).</summary>
    [RelayCommand]
    private void CancelarConsole()
    {
        if (_consoleCancelar is { } c && !c.IsCancellationRequested) c.Cancel();
        else Status = "Nada sendo mandado ao PS2 agora.";
    }

    /// <summary>O IP e o código de 6 dígitos que a tela do app de captura mostra (item 34).</summary>
    [ObservableProperty] private string _celularIp = "";
    [ObservableProperty] private string _celularCodigo = "";

    /// <summary>As sessões já recebidas (assets/captura).</summary>
    public ObservableCollection<string> Capturas { get; } = [];

    /// <summary>Recebe a sessão do celular pela rede local (o app tem de estar na tela de envio), confere cada arquivo pelo
    /// SHA-256, grava em assets/captura/&lt;data&gt; e limpa o esqueleto (o filtro 1€ e o pé travado).</summary>
    [RelayCommand]
    private Task ReceberCelular()
    {
        string ip = CelularIp, codigo = CelularCodigo;
        return Trabalho("Receber a captura do celular", () =>
        {
            Uri celular;
            try
            {
                celular = Ps1Engine.Core.Ps2.Captura.Recebimento.Endereco(ip);
            }
            catch (Exception e) when (e is ArgumentException or UriFormatException)
            {
                Escrever("✖ " + e.Message);
                return false;
            }
            string destino = Path.Combine(Pasta, "assets", "captura", DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture));
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            var r = Ps1Engine.Core.Ps2.Captura.Recebimento.BaixarAsync(http, celular, codigo, destino, new Progress<string>(Escrever)).GetAwaiter().GetResult();
            foreach (string l in Ps1Engine.Core.Ps2.Captura.Recebimento.Relatorio(r)) Escrever(l);
            if (r.Manifesto == null) return false;
            Escrever($"Recebidos {r.Arquivos} de {r.Manifesto.Arquivos.Count} arquivos ({r.Bytes / 1024} KB) do {r.Manifesto.Aparelho}, modo {r.Manifesto.Modo}{(r.Manifesto.IgnorarAcessorios ? ", sem o fone e o microfone" : "")}, em {destino}.");
            bool rotaOk = Rotear(destino, r.Manifesto);
            if (r.Manifesto.Esqueleto.Length > 0 && File.Exists(Path.Combine(destino, r.Manifesto.Esqueleto)))
            {
                try
                {
                    var (q, seg, trav) = Ps1Engine.Core.Ps2.Captura.Recebimento.Limpar(destino, r.Manifesto.Esqueleto);
                    Escrever($"Esqueleto: {q} quadros ({seg:0.0} s), limpo pelo filtro 1€ e com o pé travado em {trav} quadros.");
                }
                catch (InvalidDataException e)
                {
                    Escrever("! O esqueleto não abriu: " + e.Message);
                }
            }
            _ui(() =>
            {
                AtualizarCapturas();
                CapturaIndex = 0;
            });
            return r.Ok && rotaOk;
        });
    }

    /// <summary>O pacote vai para onde o tipo do manifesto diz (item 57): o Filme 3D para a aba 🎬 Filme 3D; o Modelo 3D
    /// fica na lista para o 📐 Modelo 3D exato ou o 🧍 Gerar personagem.</summary>
    private bool Rotear(string pastaSessao, Ps1Engine.Core.Ps2.Captura.ManifestoCaptura m)
    {
        Ps1Engine.Core.Ps2.Captura.RotaResultado rota = Ps1Engine.Core.Ps2.Captura.RotaCaptura.Rotear(Pasta, pastaSessao, m);
        foreach (string l in rota.Mensagens) Escrever(l);
        foreach (string p in rota.Problemas) Escrever("! " + p);
        return rota.Problemas.Count == 0;
    }

    /// <summary>O nome do ator que a malha exata vira (o botão 🧑 Exato → ator).</summary>
    [ObservableProperty] private string _exatoAtorNome = "ator";

    /// <summary>Como a fotogrametria acha o centro da pessoa (0 auto, 1 o do app, 2 o da malha; DT-392).</summary>
    [ObservableProperty] private int _exatoCentroIndex;

    /// <summary>(05/11/2026) O recorte da pessoa em cada foto (o fundo fora do COLMAP).</summary>
    [ObservableProperty] private bool _exatoRecorte = true;

    /// <summary>(05/11/2026) O rosto riscado com a caneta: os riscos saem da textura.</summary>
    [ObservableProperty] private bool _exatoRostoRiscado;

    /// <summary>(05/11/2026) O espelho da forma da cabeça: 0 sem, 1 do lado esquerdo riscado, 2 do direito.</summary>
    [ObservableProperty] private int _exatoEspelharIndex;

    /// <summary>(05/11/2026) Quantos segundos a webcam grava a pessoa girando.</summary>
    [ObservableProperty] private int _exatoWebcamSegundos = 25;

    /// <summary>(05/11/2026) A altura da pessoa em metros (a escala da sessão da webcam, que não tem o ARCore).</summary>
    [ObservableProperty] private double _exatoWebcamAltura = 1.75;

    /// <summary>(05/11/2026) O temporizador da webcam (o índice em WebcamOpcoes.Temporizadores: 3, 5, 10, 12 s).</summary>
    [ObservableProperty] private int _exatoWebcamTemporizadorIndex;

    /// <summary>(05/11/2026) A parede atrás da pessoa (o índice em WebcamOpcoes.Fundos: nenhuma, branca, verde).</summary>
    [ObservableProperty] private int _exatoWebcamFundoIndex;

    /// <summary>(05/11/2026) O que a webcam grava (o índice em WebcamOpcoes.Alvos): o corpo inteiro ou o rosto e busto.</summary>
    [ObservableProperty] private int _exatoWebcamAlvoIndex;

    /// <summary>(05/11/2026) A distância entre as pupilas em cm (a escala do rosto e busto).</summary>
    [ObservableProperty] private double _exatoWebcamPupilas = 6.3;

    /// <summary>Os nomes da escolha do que gravar.</summary>
    public IReadOnlyList<string> ExatoWebcamAlvos { get; } = Ps1Engine.Core.Ps2.Captura.WebcamOpcoes.Alvos.Select(a => a.NaTela).ToList();

    /// <summary>Trocar o que gravar põe os segundos de cada um (25 o corpo, 40 a volta do busto, 20 a meia volta).</summary>
    partial void OnExatoWebcamAlvoIndexChanged(int value) =>
        ExatoWebcamSegundos = Ps1Engine.Core.Ps2.Captura.WebcamOpcoes.Alvos[Math.Clamp(value, 0, Ps1Engine.Core.Ps2.Captura.WebcamOpcoes.Alvos.Length - 1)].Segundos;

    /// <summary>(05/11/2026) A abertura horizontal da webcam em graus.</summary>
    [ObservableProperty] private double _exatoWebcamAbertura = 60;

    /// <summary>(05/11/2026) A webcam como fonte do modelo: a pessoa gira na frente da webcam e sai uma sessão nova na lista
    /// (assets/captura/&lt;data&gt;_webcam), pronta para o 📐 Modelo 3D exato.</summary>
    [RelayCommand]
    private Task GravarWebcam()
    {
        int segundos = Math.Clamp(ExatoWebcamSegundos, 8, 120);
        double altura = ExatoWebcamAltura is > 0.5 and < 2.5 ? ExatoWebcamAltura : 1.75;
        int temporizador = Ps1Engine.Core.Ps2.Captura.WebcamOpcoes.Temporizadores[Math.Clamp(ExatoWebcamTemporizadorIndex, 0, 3)];
        string fundo = Ps1Engine.Core.Ps2.Captura.WebcamOpcoes.Fundos[Math.Clamp(ExatoWebcamFundoIndex, 0, 2)];
        double abertura = ExatoWebcamAbertura is >= 30 and <= 120 ? ExatoWebcamAbertura : 60;
        int alvo = Math.Clamp(ExatoWebcamAlvoIndex, 0, Ps1Engine.Core.Ps2.Captura.WebcamOpcoes.Alvos.Length - 1);
        double pupilas = ExatoWebcamPupilas is >= 4.5 and <= 8.5 ? ExatoWebcamPupilas : 6.3;
        bool busto = alvo > 0;
        return Trabalho("Gravar pela webcam", () =>
        {
            string destino = Path.Combine(Pasta, "assets", "captura", DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture) + "_webcam");
            Escrever(busto
                ? $"📷 A prévia da webcam abre agora: sente na cadeira giratória a uns 70 cm; depois da contagem de {temporizador} s, gire a cadeira devagar por {segundos} s, {(alvo == 2 ? "meia volta, começando de lado" : "uma volta inteira")} (Esc cancela)."
                : $"📷 A prévia da webcam abre agora: fique de corpo inteiro; depois da contagem de {temporizador} s, gire devagar por {segundos} s, uma volta inteira, com os braços um pouco abertos (Esc cancela).");
            var m = new Ps1Engine.Core.Ps2.Captura.ModeloExato(_f.RepoRoot, Executor)
            {
                WebcamTemporizador = temporizador, WebcamFundo = fundo, WebcamAbertura = abertura, WebcamAlvo = alvo, WebcamPupilasCm = pupilas,
            };
            var (ok, msg) = m.GravarWebcamAsync(destino, segundos, altura).GetAwaiter().GetResult();
            Escrever(ok ? "✔ " + msg : "✖ " + msg);
            if (ok)
            {
                Escrever("Agora: 📐 Modelo 3D exato com esta sessão (ela já está escolhida na lista).");
                _ui(() =>
                {
                    AtualizarCapturas();
                    CapturaIndex = _pastasCaptura.IndexOf(destino);
                });
            }
            return ok;
        });
    }

    /// <summary>A fotogrametria da sessão escolhida (item 57): a malha exata em assets/modelo_exato/&lt;sessão&gt;.</summary>
    [RelayCommand]
    private Task GerarModeloExato()
    {
        string? sessao = CapturaEscolhida;
        return Trabalho("Gerar o Modelo 3D exato", () =>
        {
            if (sessao == null)
            {
                Escrever("✖ Escolha uma sessão recebida na lista.");
                return false;
            }
            var m = new Ps1Engine.Core.Ps2.Captura.ModeloExato(_f.RepoRoot, Executor)
            {
                Centro = Ps1Engine.Core.Ps2.Captura.ModeloExato.Centros[Math.Clamp(ExatoCentroIndex, 0, Ps1Engine.Core.Ps2.Captura.ModeloExato.Centros.Length - 1)],
                Recorte = ExatoRecorte,
                RostoRiscado = ExatoRostoRiscado,
                EspelharRosto = ExatoEspelharIndex is 1 or 2 ? Ps1Engine.Core.Ps2.Captura.ModeloExato.LadosRosto[ExatoEspelharIndex - 1] : null,
            };
            Ps1Engine.Core.Ps2.Captura.ExatoGerado g = m.GerarAsync(Pasta, sessao, l => { if (l.StartsWith("EXATO", StringComparison.Ordinal)) Escrever(l); }).GetAwaiter().GetResult();
            Escrever(g.Ok ? g.Mensagem : "✖ " + g.Mensagem);
            if (g.Ok) Escrever("Agora: 🧍 Exato → jogador ou 🧑 Exato → ator (a versão reduzida para o PS2).");
            return g.Ok;
        });
    }

    [RelayCommand]
    private Task ExatoParaJogador() => ExatoParaPs2(false);

    [RelayCommand]
    private Task ExatoParaAtor() => ExatoParaPs2(true);

    private Task ExatoParaPs2(bool ator)
    {
        string? sessao = CapturaEscolhida;
        string nome = string.IsNullOrWhiteSpace(ExatoAtorNome) ? "ator" : ExatoAtorNome.Trim();
        return Trabalho(ator ? "A malha exata vira um ator" : "A malha exata vira o jogador", () =>
        {
            if (sessao == null)
            {
                Escrever("✖ Escolha uma sessão recebida na lista.");
                return false;
            }
            string pasta = Ps1Engine.Core.Ps2.Captura.ModeloExato.Pasta(Pasta, sessao);
            if (!File.Exists(Path.Combine(pasta, Ps1Engine.Core.Ps2.Captura.ModeloExato.ArquivoExato)))
            {
                Escrever("✖ Esta sessão ainda não tem a malha exata: clique em 📐 Modelo 3D exato antes.");
                return false;
            }
            try
            {
                Escrever(Ps1Engine.Core.Ps2.Captura.ModeloExato.ParaPs2(Pasta, pasta, ator, ator ? nome : "jogador"));
                return true;
            }
            catch (Exception e) when (e is Ps1Engine.Core.Producao.IaException or InvalidDataException or IOException)
            {
                Escrever("✖ " + e.Message);
                return false;
            }
        });
    }

    private readonly List<string> _pastasCaptura = [];

    /// <summary>A sessão escolhida na lista (a mais nova fica em cima).</summary>
    [ObservableProperty] private int _capturaIndex = -1;

    public void AtualizarCapturas()
    {
        Capturas.Clear();
        _pastasCaptura.Clear();
        string dir = Path.Combine(Pasta, "assets", "captura");
        if (!Directory.Exists(dir)) return;
        foreach (string d in Directory.GetDirectories(dir).OrderDescending(StringComparer.Ordinal))
        {
            int pedidos = Ps1Engine.Core.Ps2.Captura.DiretorIa.Ler(d).Count;
            Capturas.Add($"{Path.GetFileName(d)}: {Directory.GetFiles(d, "*", SearchOption.AllDirectories).Length} arquivos" + (pedidos > 0 ? $", {pedidos} pedido(s) da voz" : ""));
            _pastasCaptura.Add(d);
        }
    }

    private string? CapturaEscolhida => CapturaIndex >= 0 && CapturaIndex < _pastasCaptura.Count ? _pastasCaptura[CapturaIndex] : null;

    /// <summary>A fase D (item 34): a sessão escolhida vira o personagem do jogo pelo pipeline do PC (tools/captura_pc), no
    /// Python da AMD; o resultado é conferido pelo leitor do jogo e vai para assets/personagem/personagem.glb.</summary>
    [RelayCommand]
    private Task GerarPersonagemCaptura()
    {
        if (Program.ModoLite) { Status = "Geração de personagem por IA indisponível na Lite. Importe um modelo externo."; return Task.CompletedTask; }
        string? sessao = CapturaEscolhida;
        return Trabalho("Gerar o personagem da captura", () =>
        {
            if (sessao == null)
            {
                Escrever("✖ Escolha uma sessão recebida na lista.");
                return false;
            }
            var c = new Ps1Engine.Core.Ps2.Captura.CapturaPersonagem(_f.RepoRoot, Executor);
            Ps1Engine.Core.Ps2.Captura.CapturaGerada g = c.GerarAsync(Pasta, sessao, l => { if (l.StartsWith("CAPTURA", StringComparison.Ordinal)) Escrever(l); }).GetAwaiter().GetResult();
            Escrever(g.Ok ? g.Mensagem : "✖ " + g.Mensagem);
            return g.Ok;
        });
    }

    /// <summary>Os pedidos do diretor por voz da sessão escolhida (36m): cada um vai para a esteira dele (o objeto 3D, a
    /// textura, o som, a música); o que falta instalar aparece no registro.</summary>
    [RelayCommand]
    private Task GerarPedidosVoz()
    {
        if (Program.ModoLite) { Status = "Geração de conteúdo por IA indisponível na Lite."; return Task.CompletedTask; }
        string? sessao = CapturaEscolhida;
        return Trabalho("Gerar os pedidos da voz", () =>
        {
            if (sessao == null)
            {
                Escrever("✖ Escolha uma sessão recebida na lista.");
                return false;
            }
            List<Ps1Engine.Core.Ps2.Captura.PedidoDiretor> pedidos = Ps1Engine.Core.Ps2.Captura.DiretorIa.Ler(sessao);
            if (pedidos.Count == 0)
            {
                Escrever("A sessão não tem pedidos da voz (o ai_manifest.json está vazio ou não veio).");
                return false;
            }
            var d = new Ps1Engine.Core.Ps2.Captura.DiretorIa(_f.RepoRoot, Executor);
            bool tudo = true;
            for (int i = 0; i < pedidos.Count; i++)
            {
                Escrever($"• {pedidos[i].Tipo}: \"{pedidos[i].Descricao}\"");
                string r;
                try
                {
                    r = d.GerarAsync(Pasta, pedidos[i], i, l => { if (l.Length < 160) Escrever("  " + l); }).GetAwaiter().GetResult();
                }
                catch (Ps1Engine.Core.Producao.IaException e)
                {
                    r = "✖ " + e.Message;
                }
                Escrever("  " + r);
                tudo &= r.StartsWith('✔');
            }
            _ui(AtualizarConteudo);
            return tudo;
        });
    }

    /// <summary>Acha o celular pelo mDNS (o app se anuncia como _ps2scan3d._tcp) e põe o IP no campo.</summary>
    [RelayCommand]
    private Task AcharCelular() => Trabalho("Achar o celular na rede", () =>
    {
        List<Ps1Engine.Core.Ps2.Captura.CelularAchado> a = Ps1Engine.Core.Ps2.Captura.DescobertaCelular.ProcurarAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
        if (a.Count == 0)
        {
            Escrever("Nenhum celular respondeu. O app tem de estar na tela do Wi-Fi (botão 7), na mesma rede do PC.");
            return false;
        }
        foreach (var c in a) Escrever($"Achado: {c.Nome} em {c.Ip}:{c.Porta}");
        _ui(() => CelularIp = a[0].Ip);
        return true;
    });

    /// <summary>O nome do clipe que vem do FreeMoCap (o jogo reconhece "parado", "andar", "pular" e os dos atores).</summary>
    [ObservableProperty] private string _clipeFreeMoCap = "andar";

    /// <summary>A pasta das gravações do FreeMoCap (os testes trocam pela deles).</summary>
    public string? PastaFreeMoCap { get; set; }

    /// <summary>Manda os vídeos da sessão escolhida para o FreeMoCap aberto no PC (sincroniza, importa e processa, sem o Blender).</summary>
    [RelayCommand]
    private Task MandarFreeMoCap()
    {
        string? sessao = CapturaEscolhida;
        return Trabalho("Mandar a sessão para o FreeMoCap", () =>
        {
            if (sessao == null)
            {
                Escrever("✖ Escolha uma sessão recebida na lista.");
                return false;
            }
            var p = new Ps1Engine.Core.Ps2.Captura.FreeMoCapPonte(_f.RepoRoot, Executor);
            var (ok, linhas) = p.MandarAsync(sessao).GetAwaiter().GetResult();
            foreach (string l in linhas) Escrever(l);
            return ok;
        });
    }

    /// <summary>Traz o esqueleto da gravação mais nova do FreeMoCap como um clipe da sessão escolhida.</summary>
    [RelayCommand]
    private Task TrazerFreeMoCap()
    {
        string? sessao = CapturaEscolhida;
        string clipe = string.IsNullOrWhiteSpace(ClipeFreeMoCap) ? "andar" : ClipeFreeMoCap.Trim();
        return Trabalho("Trazer o clipe do FreeMoCap", () =>
        {
            if (sessao == null)
            {
                Escrever("✖ Escolha uma sessão recebida na lista.");
                return false;
            }
            List<string> g = Ps1Engine.Core.Ps2.Captura.FreeMoCapPonte.Gravacoes(PastaFreeMoCap);
            if (g.Count == 0)
            {
                Escrever("✖ Nenhuma gravação processada do FreeMoCap em " + (PastaFreeMoCap ?? Ps1Engine.Core.Ps2.Captura.FreeMoCapPonte.PastaGravacoes()) + ".");
                return false;
            }
            Escrever($"Gravação do FreeMoCap: {Path.GetFileName(g[0])}");
            var p = new Ps1Engine.Core.Ps2.Captura.FreeMoCapPonte(_f.RepoRoot, Executor);
            var (ok, linhas) = p.TrazerAsync(g[0], sessao, clipe).GetAwaiter().GetResult();
            foreach (string l in linhas) Escrever(l);
            if (ok) Escrever("O clipe entra no personagem no próximo 🧍 Gerar personagem.");
            return ok;
        });
    }

    private Ps1Engine.Core.Ps2.Captura.VigiaRecepcao? _vigia;

    /// <summary>Vigiar as pastas do Quick Share (a Downloads) e do Bluetooth: o .zip da sessão que chegar entra sozinho em
    /// assets/captura, conferido pelo SHA-256 e pelas medidas de cada foto e vídeo.</summary>
    [ObservableProperty] private bool _vigiarRecepcao;
    [ObservableProperty] private string _vigiaInfo = "";

    /// <summary>As pastas vigiadas (os testes trocam pela pasta deles).</summary>
    public List<string>? PastasVigiadas { get; set; }

    partial void OnVigiarRecepcaoChanged(bool value)
    {
        _vigia?.Dispose();
        _vigia = null;
        if (!value)
        {
            VigiaInfo = "";
            return;
        }
        var v = new Ps1Engine.Core.Ps2.Captura.VigiaRecepcao(PastasVigiadas ?? Ps1Engine.Core.Ps2.Captura.VigiaRecepcao.PastasPadrao());
        VigiaInfo = v.Pastas.Count == 0 ? "Nenhuma pasta para vigiar (a Downloads não existe?)." : "Vigiando: " + string.Join("; ", v.Pastas);
        v.Chegou += zip => ImportarZip(zip);
        _vigia = v;
    }

    /// <summary>Importa uma sessão recebida em arquivo .zip para assets/captura.</summary>
    public void ImportarZip(string zip)
    {
        try
        {
            string destino = Path.Combine(Pasta, "assets", "captura", Path.GetFileNameWithoutExtension(zip));
            var r = Ps1Engine.Core.Ps2.Captura.Recebimento.ImportarZip(zip, destino);
            Escrever($"📥 Chegou pelo Quick Share ou pelo Bluetooth: {Path.GetFileName(zip)}");
            foreach (string l in Ps1Engine.Core.Ps2.Captura.Recebimento.Relatorio(r)) Escrever(l);
            if (r.Manifesto != null && r.Ok) Rotear(destino, r.Manifesto);
            _ui(() =>
            {
                AtualizarCapturas();
                Status = r.Ok ? "✔ Sessão recebida pelo .zip: " + Path.GetFileName(zip) : "✖ A sessão do .zip veio com problemas: veja o registro.";
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException
                                   or ArgumentException or NotSupportedException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // 07/11 (C6): roda no evento do vigia, fora da thread da interface: um erro sem tratamento derrubava o Studio
            _ui(() => Status = $"✖ Não importou {Path.GetFileName(zip)}: {e.Message}");
        }
    }

    private Ps1Engine.Core.Ps2.Captura.ReceptorPrevia? _previa;
    private Ps1Engine.Core.Ps2.Captura.ReceptorMultiCamera? _multiCam;
    private Ps1Engine.Core.Ps2.Captura.GravadorAoVivoPsmov3d? _gravadorAoVivo;

    /// <summary>A prévia ao vivo (36l): os 32 pontos (e opcionalmente mãos, rosto, olhar e câmera) pela rede enquanto grava.</summary>
    [ObservableProperty] private bool _previaLigada;
    [ObservableProperty] private bool _gravandoAoVivo;
    [ObservableProperty] private Ps1Engine.Core.Ps2.Captura.QuadroPrevia? _quadroPrevia;
    [ObservableProperty] private string _previaInfo = "Prévia desligada.";

    partial void OnGravandoAoVivoChanged(bool value)
    {
        if (value)
        {
            _gravadorAoVivo = new Ps1Engine.Core.Ps2.Captura.GravadorAoVivoPsmov3d();
            if (!PreviaLigada) PreviaLigada = true;
            PreviaInfo = "⏺ Gravando ao vivo em .psmov3d (aguardando quadros UDP)...";
            Escrever("Gravação ao vivo iniciada: desligue o botão para salvar em assets/captura/.");
            return;
        }
        var g = _gravadorAoVivo;
        _gravadorAoVivo = null;
        if (g == null || g.Quantidade == 0)
        {
            PreviaInfo = "Gravação ao vivo parada (nenhum quadro recebido).";
            return;
        }
        string dir = Path.Combine(Pasta, "assets", "captura");
        string arq = Path.Combine(dir, $"ao_vivo_{DateTime.Now:yyyyMMdd_HHmmss}.psmov3d");
        int n = g.Salvar(arq);
        PreviaInfo = $"✔ Tomada ao vivo salva: {Path.GetFileName(arq)} ({n} quadros).";
        Escrever($"Tomada ao vivo salva em {arq} ({n} quadros).");
    }

    partial void OnPreviaLigadaChanged(bool value)
    {
        _previa?.Dispose();
        _previa = null;
        _multiCam = null;
        if (!value)
        {
            if (GravandoAoVivo) GravandoAoVivo = false;
            PreviaInfo = "Prévia desligada.";
            return;
        }
        try
        {
            _previa = new Ps1Engine.Core.Ps2.Captura.ReceptorPrevia();
        }
        catch (System.Net.Sockets.SocketException e)
        {
            PreviaInfo = "A porta da prévia está ocupada: " + e.Message;
            return;
        }
        PreviaInfo = $"Escutando a porta {Ps1Engine.Core.Ps2.Captura.ReceptorPrevia.Porta}: no app, toque em AO VIVO (Estúdio Completo) ou PRÉVIA NO PC.";
        var p = _previa;
        var mc = new Ps1Engine.Core.Ps2.Captura.ReceptorMultiCamera();
        _multiCam = mc;
        p.QuadroVCam += vq =>
        {
            _ui(() =>
            {
                PreviaInfo = $"🎥 VCam ao vivo: {p.RecebidosVCam} q · X={vq.Posicao.X:0.00} Y={vq.Posicao.Y:0.00} Z={vq.Posicao.Z:0.00} · FOV {vq.FovGraus:0}°";
            });
        };
        p.Quadro += q =>
        {
            var fundido = mc.Processar(q);
            var qFinal = fundido.CamerasUsadas > 1 ? q with { Pontos = fundido.Pontos, Vis = fundido.Vis } : q;
            _gravadorAoVivo?.Adicionar(qFinal);
            PoseDoQuadro(qFinal);
            int nRec = _gravadorAoVivo?.Quantidade ?? 0;
            int nMaos = (qFinal.MaoEsquerda != null ? 1 : 0) + (qFinal.MaoDireita != null ? 1 : 0);
            string cams = fundido.CamerasUsadas > 1 ? $" · 🎥 {fundido.CamerasUsadas} cams" : "";
            string extra = cams + (nMaos > 0 ? $" · mãos {nMaos}" : "") + (qFinal.Feicoes != null ? " · rosto ✓" : "") + (qFinal.CameraPos != null ? " · AR ✓" : "") + (nRec > 0 ? $" · ⏺ {nRec}q" : "");
            _ui(() =>
            {
                QuadroPrevia = qFinal;
                PreviaInfo = $"Ao vivo: {p.Recebidos} quadros, t = {qFinal.T:0.0} s{extra}.";
            });
        };
    }

    private Ps1Engine.Core.Ps2.Captura.Ps2PoseAoVivo? _poseJogo;
    private readonly System.Diagnostics.Stopwatch _poseRelogio = System.Diagnostics.Stopwatch.StartNew();
    private long _poseUltima = -1000;
    private int _poseGravadas;

    /// <summary>A pose ao vivo no jogo do PS2 (aval de 17/10, a opção 1): cada quadro da prévia vira as matrizes dos ossos
    /// do personagem e vai para o host:pose_ao_vivo.bin; o build de teste do jogo põe a pose no personagem. Desligar apaga
    /// o arquivo (o jogo volta aos clipes).</summary>
    [ObservableProperty] private bool _poseNoJogo;
    [ObservableProperty] private string _poseNoJogoInfo = "";

    /// <summary>As pastas do host: do jogo (os testes trocam pela pasta deles).</summary>
    public IReadOnlyList<string>? PastasPose { get; set; }

    private IReadOnlyList<string> PastasDaPose() => PastasPose ?? Ps1Engine.Core.Ps2.Captura.Ps2PoseAoVivo.Pastas(Pasta);

    partial void OnPoseNoJogoChanged(bool value)
    {
        _poseJogo = null;
        if (!value)
        {
            Ps1Engine.Core.Ps2.Captura.Ps2PoseAoVivo.Apagar(PastasDaPose());
            PoseNoJogoInfo = _poseGravadas > 0 ? $"Pose no jogo desligada ({_poseGravadas} poses mandadas): o jogo voltou aos clipes." : "";
            return;
        }
        var problemas = new List<string>();
        var pj = Ps1Engine.Core.Ps2.Captura.Ps2PoseAoVivo.Abrir(Pasta, problemas);
        if (pj == null)
        {
            PoseNoJogoInfo = string.Join(" ", problemas);
            Escrever("! " + PoseNoJogoInfo);
            PoseNoJogo = false;
            return;
        }
        _poseGravadas = 0;
        _poseJogo = pj;
        Escrever($"Pose no jogo: {pj.Ossos} ossos, {pj.Ligados} dos 25 da captura ({string.Join(", ", pj.Mapa)}).");
        PoseNoJogoInfo = $"Pose no jogo: {pj.Ligados} dos 25 ossos da captura. Rode o build de teste (com o FPS na tela) no Play!, no PCSX2 ou no console pelo ps2link.";
        if (!PreviaLigada) PreviaLigada = true;
    }

    /// <summary>Um quadro da prévia: a pose no host: do jogo (no máximo 20 por segundo; o celular manda ~15).</summary>
    private void PoseDoQuadro(Ps1Engine.Core.Ps2.Captura.QuadroPrevia q)
    {
        var pj = _poseJogo;
        if (pj == null) return;
        long agora = _poseRelogio.ElapsedMilliseconds;
        if (agora - _poseUltima < 50) return;
        _poseUltima = agora;
        int ok = pj.Gravar(PastasDaPose(), q.T, q.Pontos, q.Vis, q.MaoEsquerda, q.MaoDireita);
        int n = Interlocked.Increment(ref _poseGravadas);
        if (n == 1 || n % 30 == 0)
            _ui(() => PoseNoJogoInfo = ok > 0 ? $"Pose no jogo: {n} poses mandadas (a sequência {pj.Sequencia}) para {ok} pasta(s) do host:."
                                                : "Pose no jogo: nenhuma pasta do host: (compile o jogo: falta a pasta build).");
    }

    /// <summary>A ISO de teste do console (Ps2TesteConsole): um projeto limpo com tudo o que a engine tem, gravada em
    /// ISO_TESTE_PS2/TESTE_PS2_ENGINE.iso (ver docs/ps2/TESTE_NO_CONSOLE.md).</summary>
    [RelayCommand]
    private Task GerarIsoTeste()
    {
        // DS11 i (20/11/2026): a ISO de teste pode levar o jogador e os atores de um projeto (o --personagens do ps1cli)
        string? personagens = IsoTestePersonagensIndex > 0 && IsoTestePersonagensIndex < ProjetosComPersonagens.Count
            ? Path.Combine(_f.RepoRoot, "projects_ps2", ProjetosComPersonagens[IsoTestePersonagensIndex]) : null;
        return GerarIsoTesteCom(personagens);
    }

    /// <summary>O primeiro item da lista: a ISO de teste sem os personagens de um projeto.</summary>
    public const string SemPersonagens = "(sem os personagens de um projeto)";

    /// <summary>Os projetos de PS2 da pasta projects_ps2 que podem dar os personagens da ISO de teste.</summary>
    public List<string> ProjetosComPersonagens
    {
        get
        {
            string raiz = Path.Combine(_f.RepoRoot, "projects_ps2");
            var r = new List<string> { SemPersonagens };
            if (Directory.Exists(raiz))
                r.AddRange(Directory.EnumerateDirectories(raiz).Where(d => File.Exists(Path.Combine(d, Ps2ProjetoInfo.FileName)))
                    .Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal));
            return r;
        }
    }

    /// <summary>O escolhido na lista (0 = sem).</summary>
    [ObservableProperty] private int _isoTestePersonagensIndex;

    private Task GerarIsoTesteCom(string? personagens) => Trabalho("Gerar a ISO de teste do console", () =>
    {
        if (personagens != null) Escrever($"Com os personagens de {Path.GetFileName(personagens)}.");
        Ps2TesteConsoleIso r = Ps2TesteConsole.Gerar(_f, Path.Combine(_f.RepoRoot, "projects_ps2"), Path.Combine(_f.RepoRoot, "ISO_TESTE_PS2"), personagens);
        foreach (string p in r.Problemas) Escrever("! " + p);
        if (r.Ok) Escrever($"ISO de teste: {r.Iso}. Copie para a pasta DVD de um pendrive e abra pelo Open PS2 Loader (docs/ps2/TESTE_NO_CONSOLE.md).");
        return r.Ok;
    });

    /// <summary>Grava o ps2link e o IPCONFIG.DAT numa pasta (um pendrive), para abrir no console pelo uLaunchELF.</summary>
    public string PrepararConsole(string pasta)
    {
        try
        {
            string ip = ConsoleIp.Trim();
            string gateway = ip.Count(c => c == '.') == 3 ? ip[..ip.LastIndexOf('.')] + ".1" : "";
            List<string> arquivos = Ps2Console.Preparar(_f, pasta, ip, "255.255.255.0", gateway);
            Status = $"✔ ps2link em {pasta}: {string.Join(", ", arquivos.Select(Path.GetFileName))}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or FileNotFoundException)
        {
            Status = "✖ " + e.Message;
        }
        return Status;
    }

    /// <summary>Desliga a vigia de recepção e a prévia UDP ao fechar a janela.</summary>
    public void Dispose()
    {
        // desligar pelas propriedades para a tela e o registro saberem; depois soltar o que sobrou (a porta UDP e a pasta vigiada)
        VigiarRecepcao = false;
        PreviaLigada = false;
        _vigia?.Dispose();
        _vigia = null;
        _previa?.Dispose();
        _previa = null;
        _multiCam = null;
    }
}

/// <summary>Para onde vai um modelo 3D importado no PS2.</summary>
public enum DestinoModelo
{
    /// <summary>Objeto, a não ser que tenha esqueleto: aí a tela pergunta.</summary>
    Perguntar,
    /// <summary>Objeto parado (assets/ia), mesmo com esqueleto.</summary>
    Objeto,
    /// <summary>O personagem do jogador (assets/personagem/personagem.glb).</summary>
    Jogador,
    /// <summary>Um ator animado (assets/atores, atores.json).</summary>
    Ator,
}
