using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// O editor de som do PS1 (22/10, o 4º item de "tudo dentro da engine"): gravar do microfone, abrir um WAV, escolher um
/// trecho na onda e cortar, apagar, silenciar, mudar o volume, normalizar, entrar ou sair suave, inverter e mudar o tom,
/// com desfazer; ouvir o som e ouvir como o PS1 toca (o VAG na taxa do espaço de som); salvar em <c>sons_ia/</c>, que a
/// aba 🔊 Sons oferece como <c>ia:&lt;nome&gt;.wav</c>. A regra é a do Core (<see cref="SomEditavel"/>); a janela é
/// Views/EditorSomWindow.axaml.
/// </summary>
public sealed partial class EditorSomViewModel : ObservableObject, IDisposable
{
    private readonly string _projectDir;
    private readonly GravadorMicrofone _gravador = new();
    private readonly Action<string>? _salvo;

    /// <summary>
    /// O editor aberto pela janela do PS2: os sons vão para os efeitos do projeto de PS2 (<see cref="Ps2Projeto.PastaSons"/>,
    /// que o build converte para a SPU2) e os textos falam do PS2. O construtor já leu a pasta do PS1 antes do init:
    /// ao ligar o modo PS2 a lista é lida de novo.
    /// </summary>
    public bool Ps2
    {
        get => _modoPs2;
        init
        {
            _modoPs2 = value;
            if (!value) return;
            Ler();
            Atualizar();
        }
    }
    private readonly bool _modoPs2;

    /// <summary>O console no texto da tela ("PS1" ou "PS2").</summary>
    public string Console => Ps2 ? "PS2" : "PS1";
    public string Titulo => $"Editor de som ({Console})";
    public string RotuloOuvirConsole => $"▶ Ouvir como no {Console}";

    /// <summary>
    /// Onde ficam os .wav editáveis. No PS2 o build só leva os .vag de <see cref="Ps2Projeto.PastaSons"/>: o .wav do
    /// editor fica numa pasta do Studio (para abrir e editar de novo) e o .vag do jogo é gravado ao salvar.
    /// </summary>
    private string Pasta => Ps2 ? PastaEditorPs2 : IaEfeitos.PastaPs1;
    public const string PastaEditorPs2 = "sons_editor";

    public SomEditavel Som { get; private set; } = new([], 22050);

    public int[] Taxas { get; } = SomEditavel.TaxasConsole;

    /// <summary>VZ3: a gravação bruta (o que abriu ou gravou) e a cadeia dos passos feitos nela (não destrutiva).</summary>
    private short[] _bruta = [];
    private int _taxaBruta = 22050;
    public CadeiaSom Cadeia { get; private set; } = new();
    private readonly Stack<PassoSom> _passosDesfeitos = new();

    /// <summary>VZ3: o laço do ADPCM (em amostras do som; fim = começo: sem laço) e o espectrograma no lugar da onda.</summary>
    [ObservableProperty] private int _loopIni;
    [ObservableProperty] private int _loopFim;
    [ObservableProperty] private bool _espectrograma;
    public ObservableCollection<string> Sons { get; } = [];

    [ObservableProperty] private string _nome = "som1";
    [ObservableProperty] private int _taxaGravacao = 22050;
    [ObservableProperty] private int _taxaPs1 = 22050;
    /// <summary>O trecho escolhido, em amostras (começo = fim: nenhum, as ferramentas usam o som inteiro).</summary>
    [ObservableProperty] private int _selIni;
    [ObservableProperty] private int _selFim;
    [ObservableProperty] private double _ganho = 1.5;
    [ObservableProperty] private double _semitons = 2;
    [ObservableProperty] private bool _juntarNoFim;
    [ObservableProperty] private bool _gravando;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _info = "";
    [ObservableProperty] private string? _escolhido;

    // 🎭 Estúdio de Dublagem & Voz (18 presets + ajuste fino WSOLA/formante)
    public IReadOnlyList<PresetVoz> PresetsVoz { get; } = EfeitosVoz.Presets;
    [ObservableProperty] private PresetVoz _presetVozSelecionado = EfeitosVoz.Presets[1];
    [ObservableProperty] private string _presetVozDescricao = EfeitosVoz.Presets[1].Descricao;
    [ObservableProperty] private double _vozSemitons = EfeitosVoz.Presets[1].Config.Semitons;
    [ObservableProperty] private double _vozFormante = EfeitosVoz.Presets[1].Config.Formante;
    [ObservableProperty] private double _vozMascara = EfeitosVoz.Presets[1].Config.Mascara * 100.0;
    [ObservableProperty] private double _vozReverb = EfeitosVoz.Presets[1].Config.Reverb * 100.0;
    [ObservableProperty] private double _vozRobo = EfeitosVoz.Presets[1].Config.RoboDistorcao * 100.0;
    [ObservableProperty] private bool _vozLimparAntes = true;

    /// <summary>A onda mudou (redesenhar).</summary>
    public event Action? Mudou;

    /// <summary>Tocar este WAV (null = parar); quem toca é a janela.</summary>
    public event Action<string?>? Tocar;

    /// <summary>O último WAV mandado tocar (os testes olham).</summary>
    public string? UltimoTocado { get; private set; }

    public EditorSomViewModel(string projectDir, Action<string>? salvo = null)
    {
        _projectDir = projectDir;
        _salvo = salvo;
        Ler();
        Status = GravadorMicrofone.Microfones() > 0
            ? "Grave do microfone (🎙) ou abra um WAV. Arraste na onda para escolher um trecho; sem trecho, as ferramentas valem para o som inteiro."
            : "Nenhum microfone no Windows: abra um WAV para editar.";
        Atualizar();
    }

    /// <summary>Os sons próprios do projeto (sons_ia/*.wav ou assets/sons/*.wav).</summary>
    [RelayCommand]
    public void Ler()
    {
        Sons.Clear();
        string d = Path.Combine(_projectDir, Pasta);
        if (Directory.Exists(d)) foreach (string f in Directory.GetFiles(d, "*.wav").Order(StringComparer.Ordinal)) Sons.Add(Path.GetFileNameWithoutExtension(f));
    }

    partial void OnEscolhidoChanged(string? value)
    {
        if (value == null) return;
        Abrir(Path.Combine(_projectDir, Pasta, value + ".wav"));
        Nome = value;
    }

    public void Abrir(string wav)
    {
        try
        {
            // VZ3: com a cadeia e a bruta ao lado, o som é refeito pela bruta (os passos continuam editáveis)
            string pasta = Path.GetDirectoryName(wav) ?? "", nome = Path.GetFileNameWithoutExtension(wav);
            string cad = CadeiaSom.ArquivoCadeia(pasta, nome), bruto = CadeiaSom.ArquivoBruto(pasta, nome);
            bool comCadeia = File.Exists(cad) && File.Exists(bruto);
            SomEditavel b = SomEditavel.Abrir(comCadeia ? bruto : wav);
            Cadeia = comCadeia ? CadeiaSom.Ler(File.ReadAllText(cad)) : new CadeiaSom();
            NovaBruta(b.Pcm, b.Taxa, Cadeia);
            Status = $"✔ {Path.GetFileName(wav)}: {Som.Segundos:0.00} s a {Som.Taxa} Hz (mono)" +
                     (comCadeia ? $", refeito da bruta com {Cadeia.Passos.Count} passo(s) da cadeia." : ".");
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
        {
            Status = $"✖ {Path.GetFileName(wav)} não abre: {e.Message}";
        }
        Atualizar();
    }

    // ---------------------------------------------------------------- gravar

    [RelayCommand]
    public void Gravar()
    {
        if (Gravando)
        {
            short[] pcm = _gravador.Parar();
            Gravando = false;
            if (JuntarNoFim && Som.Pcm.Length > 0)
            {
                // o som de agora com a gravação no fim vira a bruta nova (a cadeia recomeça)
                Som.Juntar(pcm, _gravador.Taxa);
                NovaBruta(Som.Pcm, Som.Taxa, new CadeiaSom());
                Status = $"✔ {pcm.Length / (double)_gravador.Taxa:0.00} s gravados no fim do som (a cadeia recomeça daqui).";
            }
            else
            {
                NovaBruta(pcm, _gravador.Taxa, new CadeiaSom());
                Status = $"✔ {Som.Segundos:0.00} s gravados a {Som.Taxa} Hz. Corte o começo e o fim (escolha o trecho e ✂ Ficar só com o trecho).";
            }
            Atualizar();
            return;
        }
        if (_gravador.Iniciar(TaxaGravacao) is { } erro)
        {
            Status = "✖ " + erro;
            return;
        }
        Gravando = true;
        Status = "🔴 Gravando... clique em ⏹ para parar.";
    }

    /// <summary>Os segundos já gravados (a janela mostra enquanto grava).</summary>
    public double SegundosGravando => _gravador.Segundos;

    // ---------------------------------------------------------------- as ferramentas

    /// <summary>VZ3: a bruta nova e a cadeia dela; o som da tela é a cadeia aplicada na bruta.</summary>
    private void NovaBruta(short[] pcm, int taxa, CadeiaSom cadeia)
    {
        _bruta = pcm;
        _taxaBruta = taxa;
        Cadeia = cadeia;
        _passosDesfeitos.Clear();
        Som = cadeia.AplicarEm(pcm, taxa);
        SelIni = SelFim = LoopIni = LoopFim = 0;
    }

    /// <summary>Um passo da cadeia no trecho escolhido (o vazio = o som inteiro): aplicado no som e guardado na cadeia.</summary>
    private void Usar(string op, string feito, double valor = 0, bool somInteiro = false, string? extra = null)
    {
        if (Som.Pcm.Length == 0)
        {
            Status = "Ainda não há som: grave ou abra um WAV.";
            return;
        }
        var p = new PassoSom(op, somInteiro ? 0 : Math.Min(SelIni, SelFim), somInteiro ? 0 : Math.Max(SelIni, SelFim), valor, extra);
        short[] antes = Som.Pcm;
        CadeiaSom.Aplicar(Som, p);
        if (ReferenceEquals(antes, Som.Pcm))
        {
            Status = "Nada mudou (o trecho já estava assim).";
            return;
        }
        Cadeia.Passos.Add(p);
        _passosDesfeitos.Clear();
        SelIni = Math.Clamp(SelIni, 0, Som.Pcm.Length);
        SelFim = Math.Clamp(SelFim, 0, Som.Pcm.Length);
        Status = $"✔ {feito} (a cadeia tem {Cadeia.Passos.Count} passo(s); a bruta continua igual)";
        Atualizar();
    }

    [RelayCommand]
    public void Cortar()
    {
        Usar("cortar", "Ficou só o trecho.");
        SelIni = SelFim = 0;
        Atualizar();
    }

    [RelayCommand]
    public void Apagar()
    {
        Usar("apagar", "O trecho saiu.");
        SelFim = SelIni;
        Atualizar();
    }

    [RelayCommand]
    public void Silenciar() => Usar("silenciar", "Trecho em silêncio.");

    [RelayCommand]
    public void MudarVolume() => Usar("volume", string.Create(CultureInfo.InvariantCulture, $"Volume × {Ganho:0.##}."), Ganho);

    [RelayCommand]
    public void Normalizar() => Usar("normalizar", "O pico foi a 95% do máximo.");

    [RelayCommand]
    public void Entrada() => Usar("entrada", "O trecho entra do silêncio.");

    [RelayCommand]
    public void Saida() => Usar("saida", "O trecho sai para o silêncio.");

    [RelayCommand]
    public void Inverter() => Usar("inverter", "O trecho ao contrário.");

    [RelayCommand]
    public void MudarTom()
    {
        Usar("tom", $"Tom {(Semitons >= 0 ? "+" : "")}{(int)Semitons} semitom(ns) (o som inteiro, como uma fita mais rápida ou mais lenta).", (int)Semitons, somInteiro: true);
        SelIni = SelFim = 0;
        Atualizar();
    }

    partial void OnPresetVozSelecionadoChanged(PresetVoz value)
    {
        if (value == null) return;
        PresetVozDescricao = value.Descricao;
        VozSemitons = value.Config.Semitons;
        VozFormante = value.Config.Formante;
        VozMascara = Math.Round(value.Config.Mascara * 100.0);
        VozReverb = Math.Round(value.Config.Reverb * 100.0);
        VozRobo = Math.Round(value.Config.RoboDistorcao * 100.0);
        VozLimparAntes = value.Config.LimparAntes;
    }

    [RelayCommand]
    public void LimparRuidoVoz()
    {
        Usar("voz_limpar", "Voz limpa (sopro removido, gate, compressor e silêncio aparado).", somInteiro: true);
        SelIni = SelFim = 0;
        Atualizar();
    }

    [RelayCommand]
    public void AplicarPresetVoz()
    {
        PresetVoz p = PresetVozSelecionado;
        Usar("voz_preset", $"Efeito de dublagem '{p.Rotulo}' aplicado (WSOLA + formantes).", somInteiro: true, extra: p.Id);
        SelIni = SelFim = 0;
        Atualizar();
    }

    [RelayCommand]
    public void AplicarVozManual()
    {
        if (Som.Pcm.Length == 0)
        {
            Status = "Ainda não há som: grave ou abra um WAV.";
            return;
        }
        ConfigVoz baseCfg = PresetVozSelecionado?.Config ?? new ConfigVoz();
        ConfigVoz custom = baseCfg with
        {
            Semitons = VozSemitons,
            Formante = VozFormante,
            Mascara = Math.Clamp(VozMascara / 100.0, 0, 1),
            Reverb = Math.Clamp(VozReverb / 100.0, 0, 1),
            RoboDistorcao = Math.Clamp(VozRobo / 100.0, 0, 1),
            LimparAntes = VozLimparAntes,
        };
        Som.AplicarConfigVoz(custom);
        SelIni = SelFim = 0;
        Status = $"✔ Ajuste manual de dublagem aplicado (tom {VozSemitons:+0.#;-0.#;0} st, formante {VozFormante:+0;-0;0}%). Use Ctrl+Z para desfazer.";
        Atualizar();
    }

    [RelayCommand]
    public void Desfazer()
    {
        if (!Som.Desfazer()) return;
        if (Cadeia.Passos.Count > 0)
        {
            _passosDesfeitos.Push(Cadeia.Passos[^1]);
            Cadeia.Passos.RemoveAt(Cadeia.Passos.Count - 1);
        }
        SelIni = Math.Min(SelIni, Som.Pcm.Length);
        SelFim = Math.Min(SelFim, Som.Pcm.Length);
        Atualizar();
    }

    [RelayCommand]
    public void Refazer()
    {
        if (!Som.Refazer()) return;
        if (_passosDesfeitos.Count > 0) Cadeia.Passos.Add(_passosDesfeitos.Pop());
        Atualizar();
    }

    /// <summary>VZ3: o laço do ADPCM no trecho escolhido (sem trecho: tira o laço).</summary>
    [RelayCommand]
    public void LoopNoTrecho()
    {
        (LoopIni, LoopFim) = SelIni != SelFim ? (Math.Min(SelIni, SelFim), Math.Max(SelIni, SelFim)) : (0, 0);
        Status = LoopFim > LoopIni
            ? string.Create(CultureInfo.InvariantCulture, $"↻ Laço de {LoopIni / (double)Som.Taxa:0.000} a {LoopFim / (double)Som.Taxa:0.000} s: no console ele vai para o bloco de 28 amostras do ADPCM (ouça como no {Console}).")
            : "Sem laço.";
        Atualizar();
    }

    /// <summary>VZ3: a taxa do console pela energia do som (a menor que guarda 99% dela).</summary>
    [RelayCommand]
    public void UsarTaxaSugerida()
    {
        if (Som.Pcm.Length == 0) return;
        TaxaPs1 = Som.TaxaSugerida();
        Status = string.Create(CultureInfo.InvariantCulture, $"✔ A taxa sugerida: {TaxaPs1} Hz (99% da energia abaixo de {Som.Frequencia99():0} Hz).");
    }

    /// <summary>
    /// VZ3: a cadeia de agora em todos os WAV da <paramref name="pasta"/>, gravados em <c>&lt;pasta&gt;/com_cadeia/</c> (os
    /// originais não mudam). Só com passos do som inteiro.
    /// </summary>
    public bool AplicarEmLote(string pasta)
    {
        if (Cadeia.Passos.Count == 0 || !Cadeia.SoSomInteiro)
        {
            Status = Cadeia.Passos.Count == 0 ? "A cadeia está vazia: use as ferramentas no som inteiro primeiro."
                : "✖ A cadeia tem passos num trecho: no lote só valem os do som inteiro (sem trecho escolhido).";
            return false;
        }
        string saida = Path.Combine(pasta, "com_cadeia");
        var (feitos, erros) = Cadeia.Lote(Directory.GetFiles(pasta, "*.wav").Order(StringComparer.Ordinal), saida);
        Status = $"✔ A cadeia ({Cadeia.Passos.Count} passo(s)) em {feitos} som(ns), gravados em {saida}" + (erros.Count > 0 ? $"; não abriram: {string.Join("; ", erros)}" : ".");
        return erros.Count == 0;
    }

    [RelayCommand]
    public void TudoOuNada() => (SelIni, SelFim) = SelIni == 0 && SelFim == Som.Pcm.Length ? (0, 0) : (0, Som.Pcm.Length);

    // ---------------------------------------------------------------- ouvir e salvar

    [RelayCommand]
    public void Ouvir() => TocarPcm(Som.Pcm, Som.Taxa, "o som");

    [RelayCommand]
    public void OuvirPs1()
    {
        if (Som.Pcm.Length == 0) return;
        var (pcm, taxa, bytes, li, lf) = Som.ComoNoConsole(TaxaPs1, Ps2, LoopIni, LoopFim);
        string laco = lf > li ? $", o laço de {li} a {lf} (blocos de 28) tocado 3 vezes" : "";
        TocarPcm(pcm, taxa, $"como no {Console} ({TaxaPs1} Hz, VAG de {bytes / 1024.0:0.#} KB na Sound RAM{laco})");
    }

    [RelayCommand]
    public void Parar() => Tocar?.Invoke(null);

    private void TocarPcm(short[] pcm, int taxa, string oque)
    {
        if (pcm.Length == 0) return;
        string wav = Path.Combine(Path.GetTempPath(), $"ps1_editor_som_{Environment.ProcessId}.wav");
        File.WriteAllBytes(wav, SomEditavel.Wav(pcm, taxa));
        UltimoTocado = wav;
        Tocar?.Invoke(wav);
        Status = "▶ " + oque;
    }

    [RelayCommand]
    private void SalvarSom() => Salvar();

    public bool Salvar()
    {
        if (Som.Pcm.Length == 0)
        {
            Status = "Ainda não há som para salvar.";
            return false;
        }
        string nome = Nome.Trim();
        if (!SomEditavel.NomeValido(nome))
        {
            Status = "✖ O nome do som vai de 1 a 24 letras minúsculas, números ou _.";
            return false;
        }
        if (Ps2) return SalvarNoPs2(nome);
        string amostra = Som.Salvar(_projectDir, nome);
        Cadeia.Gravar(Path.Combine(_projectDir, Pasta), nome, _bruta, _taxaBruta, Som);
        Ler();
        _salvo?.Invoke(amostra);
        Status = $"✔ Salvo em {Ps1Engine.Core.Producao.IaEfeitos.PastaPs1}/{nome}.wav. Na aba 🔊 Sons, escolha a amostra {amostra} para um espaço de som (o build faz o VAG).";
        return true;
    }

    /// <summary>
    /// No PS2: o .wav editável vai para <see cref="PastaEditorPs2"/> e o efeito do jogo, em VAG (mono, no máximo
    /// <see cref="Ps2Projeto.TaxaEfeitos"/> Hz, como a aba de sons importa), para <see cref="Ps2Projeto.PastaSons"/>.
    /// </summary>
    private bool SalvarNoPs2(string nome)
    {
        try
        {
            string pasta = Path.Combine(_projectDir, Pasta);
            Cadeia.Gravar(pasta, nome, _bruta, _taxaBruta, Som);
            short[] pcm = Som.Pcm;
            int taxa = Som.Taxa;
            if (taxa > Ps2Projeto.TaxaEfeitos)
            {
                pcm = GameSounds.Resample(pcm, (uint)taxa, Ps2Projeto.TaxaEfeitos);
                taxa = Ps2Projeto.TaxaEfeitos;
            }
            string sons = Path.Combine(_projectDir, Ps2Projeto.PastaSons);
            Directory.CreateDirectory(sons);
            // VZ3: com o laço escolhido, o VAG leva as marcas do laço (o SPU2 repete do bloco do começo ao do fim)
            double k = (double)taxa / Som.Taxa;
            byte[] vag = LoopFim > LoopIni
                ? Ps1Engine.Core.Assets.Audio.VagAdpcmEncoder.EncodeLooped(pcm, (int)(LoopIni * k), (int)(LoopFim * k), (uint)taxa, nome.ToUpperInvariant()).Vag
                : Ps1Engine.Core.Assets.Audio.VagAdpcmEncoder.Encode(pcm, (uint)taxa, nome.ToUpperInvariant());
            File.WriteAllBytes(Path.Combine(sons, nome + ".vag"), vag);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Status = "✖ O som não foi gravado: " + e.Message;
            return false;
        }
        Ler();
        _salvo?.Invoke(nome + ".vag");
        Status = $"✔ Salvo: o efeito do jogo em {Ps2Projeto.PastaSons}/{nome}.vag e a cópia editável em {Pasta}/{nome}.wav. No script: ps2.som(ps2.som_id(\"sons/{nome}\")). Vale no próximo 🔨 Compilar.";
        return true;
    }

    private void Atualizar()
    {
        string sel = SelIni != SelFim
            ? string.Create(CultureInfo.InvariantCulture, $" · trecho de {Math.Min(SelIni, SelFim) / (double)Som.Taxa:0.00} a {Math.Max(SelIni, SelFim) / (double)Som.Taxa:0.00} s")
            : " · sem trecho (as ferramentas usam o som inteiro)";
        string laco = LoopFim > LoopIni ? string.Create(CultureInfo.InvariantCulture, $" · laço de {LoopIni / (double)Som.Taxa:0.000} a {LoopFim / (double)Som.Taxa:0.000} s") : "";
        string sugerida = Som.Pcm.Length >= 512 ? $" · a taxa sugerida: {Som.TaxaSugerida()} Hz" : "";
        Info = string.Create(CultureInfo.InvariantCulture, $"{Som.Segundos:0.00} s a {Som.Taxa} Hz{sel}{laco} · no {Console} a {TaxaPs1} Hz: ~{Som.Segundos * TaxaPs1 * 16 / 28 / 1024:0.#} KB de Sound RAM{sugerida} · a cadeia: {Cadeia.Passos.Count} passo(s)");
        Mudou?.Invoke();
    }

    partial void OnSelIniChanged(int value) => Atualizar();
    partial void OnSelFimChanged(int value) => Atualizar();
    partial void OnTaxaPs1Changed(int value) => Atualizar();
    partial void OnEspectrogramaChanged(bool value) => Atualizar();

    public void Dispose() => _gravador.Dispose();
}
