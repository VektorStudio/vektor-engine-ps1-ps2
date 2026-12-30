using System.Collections.ObjectModel;
using System.Globalization;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Rede;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>Uma sala do servidor na lista da aba.</summary>
public sealed record Ps2RedeSalaLinha(string Texto);

/// <summary>
/// A aba 🌐 Rede &amp; Jogo Online da janela do PS2 (item 50e): ligar o online no projeto (o "online" do ps2projeto.json),
/// o servidor do jogo no PC (o mesmo do <c>ps1cli ps2 servidor</c>: a porta, o UPnP, ligar e parar, os endereços do PC,
/// os jogadores, as salas e o registro), o REDE.CFG para o cartão do PCSX2, se a rede do PCSX2 está ligada (o DEV9) e as
/// falas gravadas da roda de frases da sala de espera (DT-163: as 8 frases pela voz da IA local em disco/VOZ).
/// </summary>
public sealed partial class Ps2RedeViewModel : ObservableObject, IDisposable
{
    private readonly Ps2Ferramentas _f;
    private readonly Action<Action> _ui;
    private Ps2RedeServidorUdp? _srv;
    private CancellationTokenSource? _cts;
    private Task? _rodando;
    private Timer? _timer;

    public Ps2RedeViewModel(Ps2ProjetoViewModel projeto, Ps2Ferramentas f, Action<Action> ui)
    {
        Projeto = projeto;
        _f = f;
        _ui = ui;
        Enderecos = string.Join(", ", Ps2RedeServidorUdp.EnderecosLocais());
        NomeCartao = "JOGADOR";
        AtualizarFalas();
        AtualizarPcsx2();
        LerDaMaquina();
        // as faixas do projeto para a música do lobby, e o orçamento da rede no IOP (os módulos do ps2sdk instalado)
        Faixas.Add(Ps2ProjetoViewModel.MusicaLobbyPadrao);
        string musica = Path.Combine(projeto.Pasta, Ps2Musica.PastaMusica);
        if (Directory.Exists(musica))
            foreach (string a in Directory.EnumerateFiles(musica).Where(a => a.EndsWith(".mid", StringComparison.OrdinalIgnoreCase) || a.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) || a.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)).Order())
                Faixas.Add(Path.GetFileNameWithoutExtension(a));
        string irx = Path.Combine(f.RepoRoot, "tools", "ps2", "ps2dev", "ps2dev", "ps2sdk", "iop", "irx");
        try
        {
            OrcamentoIop = Ps2RedeOrcamento.Resumo(Ps2RedeOrcamento.LerPasta(irx));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            OrcamentoIop = "O orçamento do IOP sai dos módulos do ps2sdk (instale o ps2dev): " + e.Message;
        }
    }

    /// <summary>As faixas de assets/musica (para a música do lobby).</summary>
    public ObservableCollection<string> Faixas { get; } = [];

    /// <summary>Quanto a rede ocupa no IOP (fixo, dos módulos) contra o limite de 384 KB.</summary>
    public string OrcamentoIop { get; } = "";

    /// <summary>A aba ⚙ Projeto (o "online" fica no ps2projeto.json dela; o 💾 Salvar de lá grava).</summary>
    public Ps2ProjetoViewModel Projeto { get; }

    [ObservableProperty] private decimal? _porta = Ps2RedeServidor.PortaPadrao;
    [ObservableProperty] private bool _upnp;


    /// <summary>A porta e o UPnP são desta máquina (o roteador dela), não do jogo: ficam no studio_local.json do projeto.</summary>
    private bool _lendoDaMaquina;

    private void LerDaMaquina()
    {
        Ps2StudioLocal l = Ps2StudioLocal.Ler(Projeto.Pasta);
        _lendoDaMaquina = true;
        Porta = l.Porta ?? Porta;
        Upnp = l.Upnp ?? Upnp;
        _lendoDaMaquina = false;
    }

    partial void OnPortaChanged(decimal? value)
    {
        if (!_lendoDaMaquina && value is { } p) Ps2StudioLocal.Gravar(Projeto.Pasta, porta: p);
    }

    partial void OnUpnpChanged(bool value)
    {
        if (!_lendoDaMaquina) Ps2StudioLocal.Gravar(Projeto.Pasta, upnp: value);
    }

    [ObservableProperty] private bool _ligado;
    [ObservableProperty] private string _enderecos = "";
    [ObservableProperty] private string _status = "O servidor está parado.";
    [ObservableProperty] private string _jogadores = "0 jogadores";
    [ObservableProperty] private string _registro = "";
    [ObservableProperty] private string _redePcsx2 = "";
    [ObservableProperty] private string _servidorCartao = "";
    [ObservableProperty] private string _nomeCartao = "";
    public ObservableCollection<Ps2RedeSalaLinha> Salas { get; } = [];

    // ------------------------------------------------------------------ as falas gravadas da roda (DT-163)

    /// <summary>As vozes da IA (o Kokoro, as mesmas da Produção IA) para as falas da roda.</summary>
    public IReadOnlyList<string> VozesFalas { get; } = [.. IaOrquestrador.Vozes.Select(v => v.Rotulo)];
    [ObservableProperty] private int _vozFalasIndex;
    [ObservableProperty] private string _falasStatus = "";
    [ObservableProperty] private bool _gravandoFalas;

    private void AtualizarFalas()
    {
        int n = Ps2RedeFalas.Quantas(Projeto.Pasta);
        FalasStatus = n == Ps2RedeFalas.Frases.Length
            ? $"✔ As {n} falas da roda estão em disco/VOZ (RODA1.VAG a RODA{n}.VAG): quando outro jogador manda uma frase, a voz dela toca."
            : n == 0 ? "As frases da roda aparecem só escritas: grave as falas para a voz tocar junto."
            : $"⚠ Só {n} das {Ps2RedeFalas.Frases.Length} falas estão em disco/VOZ: grave de novo.";
    }

    /// <summary>Grava as 8 frases da roda pela voz da IA (o Kokoro local) em disco/VOZ/RODA1..8.VAG do projeto.</summary>
    [RelayCommand]
    private async Task GravarFalas()
    {
        if (GravandoFalas) return;
        IaFerramentas f = MainWindow.IaTools();
        IaModuloDisponibilidade mod = IaModulosStatus.Obter(f, IaModuloRecurso.VozKokoro);
        if (!mod.Pronto)
        {
            FalasStatus = "⚠ Módulo de voz IA incompleto: " + string.Join("; ", mod.Faltando) + ". Abra Ferramentas → Módulos e modelos de IA...";
            return;
        }
        GravandoFalas = true;
        FalasStatus = "Gravando as 8 falas pela voz da IA...";
        try
        {
            var ia = new IaOrquestrador(Projeto.Pasta, f, Projeto.Executor);
            string voz = IaOrquestrador.Vozes[Math.Clamp(VozFalasIndex, 0, IaOrquestrador.Vozes.Length - 1)].Id;
            await Ps2RedeFalas.GerarAsync(ia, voz).ConfigureAwait(true);
            AtualizarFalas();
        }
        catch (Exception e) when (e is IaException or IOException or InvalidDataException)
        {
            FalasStatus = "✖ As falas não foram gravadas: " + e.Message;
        }
        finally
        {
            GravandoFalas = false;
        }
    }

    /// <summary>Abre o servidor (o teste pede a porta 0: o sistema escolhe uma livre).</summary>
    [RelayCommand]
    private async Task Ligar()
    {
        if (_srv != null) return;
        int porta = (int)(Porta ?? Ps2RedeServidor.PortaPadrao);
        try
        {
            _srv = new Ps2RedeServidorUdp(porta);
        }
        catch (System.Net.Sockets.SocketException e)
        {
            Status = $"✖ A porta UDP {porta} não abriu ({e.Message}). Outro servidor já está rodando?";
            return;
        }
        var ips = Ps2RedeServidorUdp.EnderecosLocais();
        Enderecos = string.Join(", ", ips);
        if (string.IsNullOrEmpty(ServidorCartao) && ips.Count > 0) ServidorCartao = ips[0];
        _cts = new CancellationTokenSource();
        var srv = _srv;
        var cts = _cts;
        _rodando = Task.Run(() => srv.Rodar(cts.Token, l => _ui(() => AnotarRegistro(l))));
        Ligado = true;
        Status = $"✔ O servidor escuta a porta UDP {_srv.Porta}. No jogo (Rede > Servidor), digite um destes: {Enderecos}.";
        _timer = new Timer(_ => _ui(Atualizar), null, 500, 1000);
        if (Upnp)
        {
            var (ok, msg) = await Ps2RedeUpnp.AbrirAsync(_srv.Porta, ips.FirstOrDefault() ?? "").ConfigureAwait(true);
            Status += ok ? $" UPnP: a porta abriu no roteador ({msg})." : $" UPnP: não abriu ({msg}); o jogo segue na rede de casa.";
        }
    }

    [RelayCommand]
    private async Task Parar()
    {
        if (_srv == null) return;
        _timer?.Dispose();
        _timer = null;
        _cts?.Cancel();
        if (_rodando != null) await _rodando.ConfigureAwait(true);
        int porta = _srv.Porta;
        _srv.Dispose();
        _srv = null;
        Ligado = false;
        Status = "O servidor está parado.";
        if (Upnp)
        {
            var (ok, msg) = await Ps2RedeUpnp.FecharAsync(porta).ConfigureAwait(true);
            Status += ok ? " UPnP: a porta fechou no roteador." : $" UPnP: não fechou ({msg}).";
        }
    }

    /// <summary>Uma linha no registro da aba (fica com as últimas 6000 letras).</summary>
    private void AnotarRegistro(string linha)
    {
        string r = Registro + linha + Environment.NewLine;
        Registro = r.Length > 6000 ? r[^6000..] : r;
    }

    /// <summary>Lê os jogadores e as salas do servidor (o relógio da aba chama a cada segundo; o teste chama na hora).</summary>
    public void Atualizar()
    {
        if (_srv == null) return;
        var (n, salas) = _srv.Ler(s => (s.Jogadores.Count, s.Salas.Select(x =>
            $"Sala {x.Id + 1:00}: {x.Jogadores.Count}/{x.Vagas} {Situacao(x.Situacao)}{(x.TemSenha ? " (senha)" : "")}, líder {x.Lider?.Nome ?? "?"}: " +
            string.Join(", ", x.Jogadores.Select(j => j.Nome + (j.Pronto ? " ✔" : "")))).ToList()));
        Jogadores = n == 1 ? "1 jogador" : $"{n} jogadores";
        Salas.Clear();
        foreach (string s in salas) Salas.Add(new Ps2RedeSalaLinha(s));
    }

    private static string Situacao(Ps2SalaSituacao s) => s switch
    {
        Ps2SalaSituacao.Sozinho => "só o líder",
        Ps2SalaSituacao.ComVaga => "com vaga",
        Ps2SalaSituacao.Cheia => "cheia",
        Ps2SalaSituacao.EsperandoStart => "esperando o Start",
        _ => "em jogo",
    };

    /// <summary>A rede do PCSX2 do usuário (o DEV9): ligada (a rodada com rede do gate roda) ou como ligar.</summary>
    [RelayCommand]
    private void AtualizarPcsx2() =>
        RedePcsx2 = Ps2Pcsx2.RedeDoUsuario() != null
            ? "✔ A rede do seu PCSX2 está ligada: ▶ Jogar no PCSX2 com o online liga a rede de verdade, e o gate ps2 roda a rodada com rede."
            : "✖ A rede do seu PCSX2 está desligada. Para testar o online no PCSX2: " + Ps2Pcsx2.ComoLigarRede + ".";

    /// <summary>Grava o REDE.CFG (o servidor, a porta e o nome) no cartão 1 do PCSX2 da engine: o jogo já abre no CONECTAR.</summary>
    [RelayCommand]
    private void GravarCartao()
    {
        if (!IPAddress.TryParse(ServidorCartao.Trim(), out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            Status = "✖ O servidor é um IP como 192.168.0.10 (um dos endereços do PC acima).";
            return;
        }
        string cartao = Ps2Pcsx2.Cartao1(_f);
        if (!File.Exists(cartao))
        {
            Status = "✖ O cartão do PCSX2 da engine ainda não existe: jogue uma vez no PCSX2 (▶ Jogar) para ele ser criado.";
            return;
        }
        var cfg = new Ps2RedeCfg { Servidor = ip, Porta = (int)(Porta ?? Ps2RedeServidor.PortaPadrao), Nome = Ps2RedeCfg.NomeValido(NomeCartao) };
        try
        {
            cfg.GravarNoCartao(cartao);
            Status = $"✔ REDE.CFG gravado no cartão do PCSX2 ({Ps2RedeCfg.Pasta}/{Ps2RedeCfg.Arquivo}): servidor {ip}:{cfg.Porta}, nome {cfg.Nome}.";
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            Status = "✖ Não gravou no cartão: " + e.Message;
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _cts?.Cancel();
        try
        {
            _rodando?.Wait(2000);
        }
        catch (AggregateException)
        {
            // o laço do servidor parou pelo cancelamento
        }
        _srv?.Dispose();
        _cts?.Dispose();
    }

    /// <summary>A porta em que o servidor escuta agora (0 = parado).</summary>
    public int PortaAberta => _srv?.Porta ?? 0;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"Rede: {(Ligado ? "ligado" : "parado")}");
}
