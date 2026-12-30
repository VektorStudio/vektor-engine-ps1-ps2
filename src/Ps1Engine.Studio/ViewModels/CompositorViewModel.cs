using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>Uma faixa na lista (o texto muda sem trocar o item: a escolha da lista fica).</summary>
public sealed partial class FaixaItem : ObservableObject
{
    [ObservableProperty] private string _texto = "";
}

/// <summary>
/// A aba 🎼 Compositor do PS1 (22/10, o 3º item de "tudo dentro da engine"): compor a música do jogo sem programa de fora.
/// As faixas (até 8) com os instrumentos do SoundFont do projeto (FluidR3_GM), as notas no piano-roll (grade de
/// semicolcheias, 4/4), o andamento, os compassos e o laço; uma ideia pronta do compositor por estilo para começar;
/// ouvir (o <see cref="SintetizadorSf2"/>, a conta do musica.c do PS2); salvar em <c>compositor/</c>; o MIDI; e pôr no jogo
/// (o WAV de CD e a faixa do <c>music.json</c>). A regra é a do Core (<see cref="Partitura"/>); a tela é
/// Views/CompositorPanel.axaml e o piano-roll, Views/PianoRoll.cs.
/// </summary>
public sealed partial class CompositorViewModel : ObservableObject
{
    private readonly Func<string> _projectDir;
    private string? _sf2;
    private bool _lendo;

    public bool Ps2 { get; init; }

    public Partitura Musica { get; private set; } = Nova();

    public ObservableCollection<string> Musicas { get; } = [];
    public ObservableCollection<FaixaItem> Faixas { get; } = [];
    public ObservableCollection<string> Instrumentos { get; } = [];
    private readonly List<int> _programas = [];

    public IReadOnlyList<string> Estilos { get; } = Ps2Compositor.Estilos;
    public string[] Duracoes { get; } = ["1/16 (um passo)", "1/8", "1/4 (uma batida)", "1/2", "um compasso"];
    private static readonly int[] PassosDaDuracao = [1, 2, 4, 8, 16];

    [ObservableProperty] private string? _escolhida;
    [ObservableProperty] private string _nome = "musica1";
    [ObservableProperty] private string _titulo = "Música nova";
    [ObservableProperty] private double _bpm = 100;
    [ObservableProperty] private double _compassos = 8;
    [ObservableProperty] private bool _laco = true;
    [ObservableProperty] private int _faixaIndex = -1;
    [ObservableProperty] private int _instrumentoIndex = -1;
    [ObservableProperty] private double _volume = 100;
    [ObservableProperty] private double _pan = 64;
    [ObservableProperty] private bool _mudo;
    [ObservableProperty] private int _duracaoIndex = 2;
    [ObservableProperty] private double _forca = 100;
    [ObservableProperty] private string _estilo = "terror";
    [ObservableProperty] private double _semente = 1;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _info = "";
    [ObservableProperty] private bool _ocupado;

    /// <summary>As notas mudaram (redesenhar o piano-roll).</summary>
    public event Action? Mudou;

    /// <summary>Tocar este WAV (null = parar); quem toca é a janela.</summary>
    public event Action<string?>? Tocar;

    /// <summary>Uma faixa entrou no music.json (a aba 🎵 Músicas relê).</summary>
    public event Action<string>? NoJogo;

    /// <summary>O último WAV de prévia gravado (os testes olham).</summary>
    public string? UltimaPrevia { get; private set; }

    public CompositorViewModel(Func<string> projectDir)
    {
        _projectDir = projectDir;
        Carregar(Musica);
    }

    private static Partitura Nova() => new()
    {
        Titulo = "Música nova",
        Faixas =
        [
            new PartituraFaixa { Nome = "Melodia", Programa = 73 },
            new PartituraFaixa { Nome = "Baixo", Programa = 32, Volume = 90 },
            new PartituraFaixa { Nome = "Bateria", Programa = 128, Volume = 90 },
        ],
    };

    /// <summary>O SoundFont do projeto e os instrumentos dele (uma vez).</summary>
    [RelayCommand]
    public void Ler()
    {
        _sf2 ??= Ps2Musica.SoundFontPadrao(_projectDir());
        if (_sf2 != null && Instrumentos.Count == 0)
        {
            foreach (var (prog, nome) in Partitura.Instrumentos(_sf2))
            {
                _programas.Add(prog);
                Instrumentos.Add(prog == 128 ? "🥁 Bateria" : $"{prog + 1:000} {nome}");
            }
        }
        string? antes = Escolhida;
        Musicas.Clear();
        foreach (string m in Partitura.Lista(_projectDir())) Musicas.Add(m);
        if (antes != null && Musicas.Contains(antes)) Escolhida = antes;
        Status = _sf2 == null
            ? "✖ Falta o SoundFont livre FluidR3_GM em tools/soundfonts (rode: python tools/ps2_setup/soundfont.py). Sem ele dá para compor, mas não ouvir nem pôr no jogo."
            : $"SoundFont: {Path.GetFileName(_sf2)} ({Instrumentos.Count} instrumentos). {Musicas.Count} música(s) no projeto.";
        Carregar(Musica);
    }

    partial void OnEscolhidaChanged(string? value)
    {
        if (value == null) return;
        try
        {
            Carregar(Partitura.Abrir(_projectDir(), value));
            Nome = value;
            Status = $"✔ Aberta '{value}'.";
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
        {
            Status = $"✖ '{value}' não abre: {e.Message}";
        }
    }

    [RelayCommand]
    public void NovaMusica()
    {
        Carregar(Nova());
        for (int i = 1; i < 1000; i++)
        {
            string n = "musica" + i.ToString(CultureInfo.InvariantCulture);
            if (Musicas.Contains(n)) continue;
            Nome = n;
            break;
        }
        Status = "Música nova: 3 faixas vazias (melodia, baixo e bateria). Clique no piano-roll para pôr notas.";
    }

    /// <summary>A ideia pronta do compositor do estilo escolhido (a mesma do PS2), para começar e mexer.</summary>
    [RelayCommand]
    public void Ideia()
    {
        MusicaComposta m = Ps2Compositor.Compor(new PedidoMusica { Estilo = Estilo, Compassos = (int)Compassos, Semente = (int)Semente });
        Carregar(Nomear(Partitura.DeMidi(m.Midi, m.Bpm, $"Ideia {Estilo} {(int)Semente}")));
        Status = $"✔ Ideia pronta ({m.Resumo}): {m.Notas} notas. Mexa à vontade; troque a semente para outra ideia.";
    }

    [RelayCommand]
    private void SalvarMusica() => Salvar();

    public bool Salvar()
    {
        string nome = Nome.Trim();
        if (!Partitura.NomeValido(nome))
        {
            Status = "✖ O nome da música vai de 1 a 24 letras minúsculas, números ou _.";
            return false;
        }
        Musica.Salvar(_projectDir(), nome);
        File.WriteAllBytes(Path.Combine(_projectDir(), Partitura.Pasta, nome + ".mid"), Musica.Midi());
        if (!Musicas.Contains(nome)) Musicas.Add(nome);
        Status = $"✔ Salva em {Partitura.Pasta}/{nome}{Partitura.Extensao} (e o MIDI ao lado, {nome}.mid).";
        return true;
    }

    /// <summary>Um MIDI de fora vira a partitura (no andamento escolhido).</summary>
    public void ImportarMidi(string arquivo)
    {
        try
        {
            Carregar(Nomear(Partitura.DeMidi(File.ReadAllBytes(arquivo), (int)Bpm, Path.GetFileNameWithoutExtension(arquivo))));
            Status = $"✔ {Path.GetFileName(arquivo)}: {Musica.Faixas.Count} faixa(s), {Musica.Faixas.Sum(f => f.Notas.Count)} notas na grade de semicolcheias.";
        }
        catch (InvalidDataException e)
        {
            Status = "✖ " + e.Message;
        }
    }

    // ---------------------------------------------------------------- ouvir e pôr no jogo

    [RelayCommand]
    public async Task Ouvir()
    {
        if (_sf2 == null)
        {
            Ler();
            if (_sf2 == null) return;
        }
        Ocupado = true;
        Status = "Tocando as notas no sintetizador...";
        try
        {
            Partitura p = Copia();
            string sf2 = _sf2;
            var (pcm, avisos, notas) = await Task.Run(() => p.Renderizar(sf2));
            string wav = Path.Combine(Path.GetTempPath(), $"ps1_compositor_{Environment.ProcessId}.wav");
            File.WriteAllBytes(wav, Partitura.Wav(pcm, 44100));
            UltimaPrevia = wav;
            Tocar?.Invoke(wav);
            Status = $"▶ {p.Segundos:0.#} s, {notas} nota(s)" + (avisos.Count > 0 ? " · ⚠ " + string.Join(" ", avisos) : "") + (p.Laco ? " (o laço emendado, como no jogo)" : "");
        }
        finally
        {
            Ocupado = false;
        }
    }

    [RelayCommand]
    public void Parar() => Tocar?.Invoke(null);

    [RelayCommand]
    public async Task PorNoJogo()
    {
        if (Ps2)
        {
            await PorNoJogoPs2();
            return;
        }

        if (_sf2 == null)
        {
            Ler();
            if (_sf2 == null) return;
        }
        if (!Salvar()) return;
        Ocupado = true;
        try
        {
            Partitura p = Copia();
            string nome = Nome.Trim(), sf2 = _sf2, dir = _projectDir();
            var avisos = new List<string>();
            string id = await Task.Run(() => p.PorNoJogo(dir, nome, sf2, avisos));
            NoJogo?.Invoke(id);
            Status = $"✔ A música entrou no jogo: a faixa {id} do music.json (audio/musicas/{nome}.wav). Escolha onde ela toca na aba 🎵 Músicas; o próximo build (F5) grava a faixa de CD."
                + (avisos.Count > 0 ? " ⚠ " + string.Join(" ", avisos) : "");
        }
        catch (InvalidOperationException e)
        {
            Status = "✖ " + e.Message;
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>
    /// No PS2 cada .mid de assets/musica é uma faixa do jogo, com o nome do arquivo (o que o ps2.musica pede), e o build
    /// toca o SoundFont do projeto nela. A música vira a faixa com o nome dela, sem tocar nas outras; o nome da faixa
    /// segue a regra do <see cref="Ps2Compositor.NomeDeFaixaValido"/> (minúsculas, números e _).
    /// </summary>
    private async Task PorNoJogoPs2()
    {
        string faixa = Nome.Trim();
        if (!Ps2Compositor.NomeDeFaixaValido(faixa))
        {
            Status = $"✖ \"{Nome.Trim()}\" não serve de nome de faixa: no PS2 o nome vai de 1 a 24 letras minúsculas, números ou _ (é o que o ps2.musica usa).";
            return;
        }
        if (!Salvar()) return;
        Ocupado = true;
        try
        {
            byte[] midi = Copia().Midi();
            string pasta = Path.Combine(_projectDir(), Ps2Musica.PastaMusica);
            await Task.Run(() =>
            {
                Directory.CreateDirectory(pasta);
                File.WriteAllBytes(Path.Combine(pasta, faixa + ".mid"), midi);
            });
            NoJogo?.Invoke(faixa);
            Status = $"✔ A música entrou no jogo como a faixa \"{faixa}\" ({Ps2Musica.PastaMusica}/{faixa}.mid): o script toca com ps2.musica(\"{faixa}\"). Vale no próximo 🔨 Compilar ou ▶ Jogar.";
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Status = "✖ A música não foi gravada: " + e.Message;
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>As faixas que vieram de um MIDI ganham o nome do instrumento (no lugar de "Canal 2").</summary>
    private Partitura Nomear(Partitura p)
    {
        foreach (PartituraFaixa f in p.Faixas)
        {
            int i = _programas.IndexOf(f.Programa);
            if (f.Bateria) f.Nome = "Bateria";
            else if (i >= 0 && Instrumentos[i].Length > 4) f.Nome = Instrumentos[i][4..];
        }
        return p;
    }

    private Partitura Copia() => Partitura.DeCopia(Musica);

    // ---------------------------------------------------------------- as faixas

    [RelayCommand]
    public void AdicionarFaixa()
    {
        if (Musica.Faixas.Count >= Partitura.MaxFaixas)
        {
            Status = $"✖ No máximo {Partitura.MaxFaixas} faixas.";
            return;
        }
        Musica.Faixas.Add(new PartituraFaixa { Nome = $"Faixa {Musica.Faixas.Count + 1}", Programa = 0 });
        CarregarFaixas(Musica.Faixas.Count - 1);
    }

    [RelayCommand]
    public void RemoverFaixa()
    {
        if (FaixaIndex < 0 || FaixaIndex >= Musica.Faixas.Count || Musica.Faixas.Count <= 1) return;
        Musica.Faixas.RemoveAt(FaixaIndex);
        CarregarFaixas(Math.Min(FaixaIndex, Musica.Faixas.Count - 1));
    }

    [RelayCommand]
    public void LimparFaixa()
    {
        if (Faixa is not { } f) return;
        f.Notas.Clear();
        Atualizar();
    }

    public PartituraFaixa? Faixa => FaixaIndex >= 0 && FaixaIndex < Musica.Faixas.Count ? Musica.Faixas[FaixaIndex] : null;

    partial void OnFaixaIndexChanged(int value)
    {
        if (Faixa is not { } f) return;
        _lendo = true;
        InstrumentoIndex = _programas.IndexOf(f.Programa);
        Volume = f.Volume;
        Pan = f.Pan;
        Mudo = f.Mudo;
        _lendo = false;
        Mudou?.Invoke();
    }

    partial void OnInstrumentoIndexChanged(int value)
    {
        if (_lendo || Faixa is not { } f || value < 0 || value >= _programas.Count) return;
        f.Programa = _programas[value];
        f.Nome = Instrumentos[value].Length > 4 && f.Programa != 128 ? Instrumentos[value][4..] : "Bateria";
        CarregarFaixas(FaixaIndex);
    }

    partial void OnVolumeChanged(double value)
    {
        if (!_lendo && Faixa is { } f) f.Volume = (int)value;
    }

    partial void OnPanChanged(double value)
    {
        if (!_lendo && Faixa is { } f) f.Pan = (int)value;
    }

    partial void OnMudoChanged(bool value)
    {
        if (_lendo || Faixa is not { } f) return;
        f.Mudo = value;
        CarregarFaixas(FaixaIndex);
    }

    partial void OnTituloChanged(string value)
    {
        if (!_lendo) Musica.Titulo = value;
    }

    partial void OnBpmChanged(double value)
    {
        if (_lendo) return;
        Musica.Bpm = Math.Clamp((int)value, Partitura.BpmMin, Partitura.BpmMax);
        Atualizar();
    }

    partial void OnCompassosChanged(double value)
    {
        if (_lendo) return;
        Musica.Compassos = Math.Clamp((int)value, Partitura.CompassosMin, Partitura.CompassosMax);
        Partitura.Normalizar(Musica); // as notas que passam do fim saem
        Atualizar();
    }

    partial void OnLacoChanged(bool value)
    {
        if (!_lendo) Musica.Laco = value;
    }

    // ---------------------------------------------------------------- o piano-roll

    /// <summary>
    /// Um clique no piano-roll (o passo e a nota MIDI): na nota da faixa escolhida, tira; no vazio, põe uma nota da duração
    /// e da força escolhidas (sem passar do fim). O botão direito só tira.
    /// </summary>
    public void Clicar(int passo, int nota, bool direito)
    {
        if (Faixa is not { } f || passo < 0 || passo >= Musica.Passos || nota is < 0 or > 127) return;
        PartituraNota? em = f.Notas.FirstOrDefault(n => n.Nota == nota && passo >= n.Inicio && passo < n.Inicio + n.Duracao);
        if (em != null) f.Notas.Remove(em);
        else if (!direito)
        {
            int dur = Math.Min(PassosDaDuracao[Math.Clamp(DuracaoIndex, 0, PassosDaDuracao.Length - 1)], Musica.Passos - passo);
            // a nota nova corta a da mesma altura que começa depois dela
            PartituraNota? seguinte = f.Notas.Where(n => n.Nota == nota && n.Inicio > passo).OrderBy(n => n.Inicio).FirstOrDefault();
            if (seguinte != null) dur = Math.Min(dur, seguinte.Inicio - passo);
            f.Notas.Add(new PartituraNota { Nota = nota, Inicio = passo, Duracao = dur, Vel = (int)Forca });
            f.Notas.Sort((a, b) => a.Inicio != b.Inicio ? a.Inicio.CompareTo(b.Inicio) : a.Nota.CompareTo(b.Nota));
        }
        Atualizar();
    }

    // ----------------------------------------------------------------

    private void Carregar(Partitura p)
    {
        Musica = p;
        _lendo = true;
        Titulo = p.Titulo;
        Bpm = p.Bpm;
        Compassos = p.Compassos;
        Laco = p.Laco;
        _lendo = false;
        CarregarFaixas(p.Faixas.Count > 0 ? 0 : -1);
    }

    private void CarregarFaixas(int escolhida)
    {
        Faixas.Clear();
        int[] canais = Musica.Canais();
        for (int i = 0; i < Musica.Faixas.Count; i++)
        {
            PartituraFaixa f = Musica.Faixas[i];
            Faixas.Add(new FaixaItem { Texto = TextoFaixa(f, canais[i]) });
        }
        FaixaIndex = -1;
        FaixaIndex = escolhida;
        Atualizar();
    }

    private static string TextoFaixa(PartituraFaixa f, int canal) =>
        $"{(f.Mudo ? "🔇" : f.Bateria ? "🥁" : "🎹")} {f.Nome} · {f.Notas.Count} nota(s) · canal {canal + 1}";

    private void Atualizar()
    {
        if (FaixaIndex >= 0 && FaixaIndex < Faixas.Count)
        {
            PartituraFaixa f = Musica.Faixas[FaixaIndex];
            int[] canais = Musica.Canais();
            Faixas[FaixaIndex].Texto = TextoFaixa(f, canais[FaixaIndex]);
        }
        int notas = Musica.Faixas.Sum(f => f.Notas.Count);
        Info = string.Create(CultureInfo.InvariantCulture,
            $"{Musica.Compassos} compasso(s) de 4/4 a {Musica.Bpm} BPM = {Musica.Segundos:0.#} s · {Musica.Faixas.Count} faixa(s), {notas} nota(s) · no CD: ~{Musica.Segundos * 176400 / 1024 / 1024:0.0} MB de CD-DA");
        Mudou?.Invoke();
    }
}
