using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>Um efeito de <c>assets/sons</c>: o nome (no Lua, "sons/&lt;nome&gt;"), a duração, a taxa e os bytes ADPCM na RAM de som.</summary>
public sealed record Ps2SomLinha(string Nome, double Segundos, int Taxa, int BytesAdpcm)
{
    public string Texto => string.Create(CultureInfo.InvariantCulture, $"{Nome}   {Segundos:0.00} s   {Taxa} Hz   {BytesAdpcm} bytes");
}

/// <summary>
/// A aba 🔈 Sons do jogo do PS2 (o par da aba Sons do PS1): os efeitos de <see cref="Ps2Projeto.PastaSons"/> que o build põe
/// no jogo (só os .vag: <see cref="Ps2Projeto.ListarSons"/> e <see cref="Ps2Projeto.ColetarSons"/>), com a mesma conta de bytes
/// do build (os blocos ADPCM de 16 bytes para 28 amostras, pelo <see cref="Ps2Projeto.VagParaApcm"/>) contra
/// <see cref="Ps2Projeto.SonsBytesMax"/>. Importa um .wav (vira o .vag, porque o build não converte .wav dessa pasta) ou um
/// .vag, toca, apaga e mostra a chamada do Lua (o <c>ps2.som</c> recebe o número do som, que o <c>ps2.som_id</c> acha pelo nome).
/// </summary>
public sealed partial class Ps2SonsViewModel : ObservableObject
{
    public string Pasta { get; }

    /// <summary>Tocar este WAV (null = parar); quem toca é a janela.</summary>
    public event Action<string?>? Tocar;

    public ObservableCollection<Ps2SomLinha> Sons { get; } = [];

    [ObservableProperty] private int _somIndex = -1;
    [ObservableProperty] private int _bytesTotal;
    [ObservableProperty] private string _barraTexto = "";
    [ObservableProperty] private bool _passou;
    [ObservableProperty] private string _exemploLua = "";
    [ObservableProperty] private string _caminhoImportar = "";
    [ObservableProperty] private string _status = "";

    // Estúdio de Dublagem & Voz DSP (EfeitosVoz -> assets/sons/<nome>.vag)
    public static IReadOnlyList<string> PresetsVoz { get; } = [.. EfeitosVoz.Presets.Select(p => p.Rotulo)];
    [ObservableProperty] private int _presetVozIndex = 1; // Máscara de Gás
    [ObservableProperty] private string _vozOrigemCaminho = "";
    [ObservableProperty] private string _vozSaidaNome = "fala_01";
    [ObservableProperty] private double _vozSemitons;
    [ObservableProperty] private double _vozFormante;
    [ObservableProperty] private double _vozMascara;
    [ObservableProperty] private double _vozReverb;

    partial void OnPresetVozIndexChanged(int value)
    {
        if (value < 0 || value >= EfeitosVoz.Presets.Count) return;
        ConfigVoz c = EfeitosVoz.Presets[value].Config;
        VozSemitons = c.Semitons;
        VozFormante = c.Formante;
        VozMascara = c.Mascara;
        VozReverb = c.Reverb;
    }

    /// <summary>O limite da barra (a RAM de som que os sons podem usar).</summary>
    public static int BytesMax => Ps2Projeto.SonsBytesMax;

    /// <summary>O mesmo limite como double (o Maximum da ProgressBar).</summary>
    public static double BarraMaximo => Ps2Projeto.SonsBytesMax;

    public Ps2SomLinha? Escolhido => SomIndex >= 0 && SomIndex < Sons.Count ? Sons[SomIndex] : null;

    public Ps2SonsViewModel(string pasta)
    {
        Pasta = Path.GetFullPath(pasta);
        Ler();
    }

    private string Dir => Path.Combine(Pasta, Ps2Projeto.PastaSons);

    /// <summary>Relê a pasta dos sons e refaz a barra.</summary>
    [RelayCommand]
    public void Ler() => Recarregar(null);

    private void Recarregar(string? escolher)
    {
        string? antes = escolher ?? Escolhido?.Nome;
        Sons.Clear();
        var ruins = new List<string>();
        foreach (string nome in Ps2Projeto.ListarSons(Pasta))
        {
            byte[] vag;
            try
            {
                vag = File.ReadAllBytes(Path.Combine(Dir, nome + ".vag"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ruins.Add($"{nome} ({e.Message})");
                continue;
            }
            if (Ps2Projeto.VagParaApcm(vag) is not { } s)
            {
                ruins.Add(nome + " (não é um VAG válido; o build deixa de fora)");
                continue;
            }
            // os bytes que o build conta: os blocos ADPCM (o APCM sem o cabeçalho de 16 bytes)
            Sons.Add(new Ps2SomLinha(nome, s.Amostras / (double)s.Taxa, s.Taxa, s.Apcm.Length - 16));
        }
        BytesTotal = Sons.Sum(s => s.BytesAdpcm);
        Passou = BytesTotal > BytesMax;
        string barra = string.Create(CultureInfo.InvariantCulture,
            $"{BytesTotal} de {BytesMax} bytes da RAM de som ({100.0 * BytesTotal / BytesMax:0.0}%), {Sons.Count} de {Ps2Projeto.MaxSons} sons");
        if (Passou) barra = "⚠ " + barra + ": passou do limite; o build deixa de fora os que não couberem";
        else if (Sons.Count > Ps2Projeto.MaxSons) barra = "⚠ " + barra + ": mais sons do que o jogo aceita";
        BarraTexto = barra + ". (As falas da Produção IA também usam essa RAM.)";
        int i = antes == null ? -1 : Sons.ToList().FindIndex(s => s.Nome == antes);
        SomIndex = i >= 0 ? i : (Sons.Count > 0 ? 0 : -1);
        AtualizarExemplo();

        var st = new StringBuilder(Sons.Count == 0 ? $"Nenhum som em {Ps2Projeto.PastaSons}." : $"{Sons.Count} som(ns) em {Ps2Projeto.PastaSons}.");
        if (ruins.Count > 0) st.Append(" ⚠ Fora do jogo: ").Append(string.Join("; ", ruins)).Append('.');
        int wavs = Directory.Exists(Dir) ? Directory.GetFiles(Dir, "*.wav").Length : 0;
        if (wavs > 0) st.Append(CultureInfo.InvariantCulture, $" ⚠ {wavs} .wav na pasta não entram no jogo (só o .vag): use 📥 Importar para converter.");
        if (Passou) st.Append(CultureInfo.InvariantCulture, $" ⚠ Os sons passam de {BytesMax} bytes da RAM de som.");
        Status = st.ToString();
    }

    partial void OnSomIndexChanged(int value) => AtualizarExemplo();

    private void AtualizarExemplo() =>
        ExemploLua = Escolhido is { } s
            ? $"local {Variavel(s.Nome)} = ps2.som_id(\"sons/{s.Nome}\")\nps2.som({Variavel(s.Nome)}, 100) -- volume 0 a 100; devolve o canal (-1 se não tocou)"
            : "Escolha um som na lista primeiro.";

    /// <summary>Um nome de variável do Lua a partir do nome do som (letras, números e _; não começa com número).</summary>
    private static string Variavel(string nome)
    {
        var sb = new StringBuilder("som_");
        foreach (char c in nome) sb.Append(char.IsAsciiLetterOrDigit(c) ? char.ToLowerInvariant(c) : '_');
        return sb.ToString();
    }

    /// <summary>Importa o arquivo de <see cref="CaminhoImportar"/>.</summary>
    [RelayCommand]
    public void ImportarCaminho() => Importar(CaminhoImportar);

    /// <summary>
    /// Põe um som no jogo: um .wav (PCM de 16 bits) vira <c>assets/sons/&lt;nome&gt;.vag</c> (acima de
    /// <see cref="Ps2Projeto.TaxaEfeitos"/> Hz desce para ela, como os efeitos do Studio; mono); um .vag válido é copiado.
    /// </summary>
    public void Importar(string caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho))
        {
            Status = "Escreva o caminho de um .wav ou .vag para importar.";
            return;
        }
        caminho = caminho.Trim().Trim('"');
        if (!File.Exists(caminho))
        {
            Status = $"✖ O arquivo não existe: {caminho}";
            return;
        }
        string nome = NomeDoSom(Path.GetFileNameWithoutExtension(caminho));
        string ext = Path.GetExtension(caminho).ToLowerInvariant();
        byte[] vag;
        try
        {
            if (ext == ".wav")
            {
                var (pcm, taxa) = WavReader.Read(caminho);
                if (pcm.Length == 0)
                {
                    Status = "✖ O .wav não tem nenhuma amostra.";
                    return;
                }
                if (taxa > Ps2Projeto.TaxaEfeitos)
                {
                    pcm = GameSounds.Resample(pcm, taxa, Ps2Projeto.TaxaEfeitos);
                    taxa = Ps2Projeto.TaxaEfeitos;
                }
                vag = VagAdpcmEncoder.Encode(pcm, taxa, nome.ToUpperInvariant());
            }
            else if (ext == ".vag")
            {
                vag = File.ReadAllBytes(caminho);
                if (Ps2Projeto.VagParaApcm(vag) == null)
                {
                    Status = "✖ Esse .vag não é válido para o PS2 (cabeçalho VAGp, dados em blocos de 16 bytes, taxa de 1000 a 48000 Hz).";
                    return;
                }
            }
            else
            {
                Status = "✖ Só .wav (PCM de 16 bits) ou .vag.";
                return;
            }
            Directory.CreateDirectory(Dir);
            string destino = Path.Combine(Dir, nome + ".vag");
            bool trocou = File.Exists(destino);
            File.WriteAllBytes(destino, vag);
            Recarregar(nome);
            Ps2SomLinha? s = Sons.FirstOrDefault(x => x.Nome == nome);
            string conta = s == null ? "" : string.Create(CultureInfo.InvariantCulture, $": {s.Segundos:0.00} s, {s.Taxa} Hz, {s.BytesAdpcm} bytes ADPCM");
            string aviso = Passou ? $" ⚠ Os sons passam de {BytesMax} bytes da RAM de som: o build deixa de fora os que não couberem." : "";
            Status = $"✔ {nome}{conta} → {Ps2Projeto.PastaSons}/{nome}.vag{(trocou ? " (substituiu o que havia)" : "")}. No Lua: ps2.som(ps2.som_id(\"sons/{nome}\")).{aviso}";
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            Status = $"✖ Não deu para importar {Path.GetFileName(caminho)}: {e.Message}";
        }
    }

    /// <summary>O nome do som no jogo: o do arquivo, com espaço e símbolos trocados por _.</summary>
    public static string NomeDoSom(string arquivo)
    {
        var sb = new StringBuilder();
        foreach (char c in arquivo.Trim()) sb.Append(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? c : '_');
        return sb.Length == 0 ? "som" : sb.ToString();
    }

    /// <summary>Toca o som escolhido (o VAG decodificado como o SPU2 decodifica, num WAV temporário).</summary>
    [RelayCommand]
    public void Ouvir()
    {
        if (Escolhido is not { } s)
        {
            Status = "Escolha um som na lista primeiro.";
            return;
        }
        try
        {
            var (pcm, taxa) = VagDecoder.Decode(File.ReadAllBytes(Path.Combine(Dir, s.Nome + ".vag")));
            string wav = Path.Combine(Path.GetTempPath(), $"ps2_sons_{Environment.ProcessId}.wav");
            File.WriteAllBytes(wav, SomEditavel.Wav(pcm, (int)taxa));
            Tocar?.Invoke(wav);
            Status = $"▶ {s.Nome} ({s.Segundos:0.00} s, como o VAG soa no console).";
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Status = $"✖ {s.Nome} não toca: {e.Message}";
        }
    }

    [RelayCommand]
    public void Parar()
    {
        Tocar?.Invoke(null);
        Status = "■ Parado.";
    }

    /// <summary>Apaga o .vag do som escolhido de assets/sons.</summary>
    [RelayCommand]
    public void Apagar()
    {
        if (Escolhido is not { } s)
        {
            Status = "Escolha um som na lista primeiro.";
            return;
        }
        try
        {
            File.Delete(Path.Combine(Dir, s.Nome + ".vag"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"✖ Não deu para apagar {s.Nome}: {e.Message}";
            return;
        }
        Ler();
        Status = $"🗑 {s.Nome} apagado de {Ps2Projeto.PastaSons} (sai do jogo no próximo 🔨 Compilar). " + BarraTexto;
    }

    [RelayCommand]
    public void GerarVozDsp() => AplicarVozDsp(VozOrigemCaminho, VozSaidaNome, PresetVozIndex, VozSemitons, VozFormante, VozMascara, VozReverb);

    /// <summary>
    /// Aplica DSP profissional (<see cref="EfeitosVoz"/>) sobre um .wav (ou o .vag selecionado) e grava <c>assets/sons/&lt;nome&gt;.vag</c>.
    /// </summary>
    public bool AplicarVozDsp(string? caminhoWav, string? nomeSaida, int presetIdx, double semitons, double formante, double mascara, double reverb)
    {
        try
        {
            short[] pcm;
            uint taxa;
            string fonte = (caminhoWav ?? "").Trim().Trim('"');
            if (fonte.Length > 0 && File.Exists(fonte))
            {
                if (fonte.EndsWith(".vag", StringComparison.OrdinalIgnoreCase))
                {
                    var (p, tx) = VagDecoder.Decode(File.ReadAllBytes(fonte));
                    pcm = p; taxa = tx;
                }
                else
                {
                    (pcm, taxa) = WavReader.Read(fonte);
                }
            }
            else if (Escolhido is { } sel)
            {
                var (p, tx) = VagDecoder.Decode(File.ReadAllBytes(Path.Combine(Dir, sel.Nome + ".vag")));
                pcm = p; taxa = tx;
            }
            else
            {
                Status = "Informe o caminho de um .wav de fala ou selecione um .vag da lista para aplicar o efeito de voz.";
                return false;
            }

            if (pcm.Length == 0)
            {
                Status = "✖ Áudio vazio para processar no Estúdio de Dublagem.";
                return false;
            }
            PresetVoz preset = EfeitosVoz.Presets[Math.Clamp(presetIdx, 0, EfeitosVoz.Presets.Count - 1)];
            ConfigVoz cfg = preset.Config with
            {
                Semitons = semitons,
                Formante = formante,
                Mascara = Math.Clamp(mascara, 0, 1),
                Reverb = Math.Clamp(reverb, 0, 1),
            };
            short[] proc = EfeitosVoz.Aplicar(pcm, (int)taxa, cfg);
            if (proc.Length == 0) proc = pcm;
            if (taxa > Ps2Projeto.TaxaEfeitos)
            {
                proc = GameSounds.Resample(proc, taxa, Ps2Projeto.TaxaEfeitos);
                taxa = Ps2Projeto.TaxaEfeitos;
            }
            string nome = NomeDoSom(string.IsNullOrWhiteSpace(nomeSaida) ? (Escolhido?.Nome ?? "fala") + "_dsp" : nomeSaida);
            byte[] vag = VagAdpcmEncoder.Encode(proc, taxa, nome.ToUpperInvariant());
            Directory.CreateDirectory(Dir);
            File.WriteAllBytes(Path.Combine(Dir, nome + ".vag"), vag);
            Recarregar(nome);
            Status = $"✔ Dublagem \"{preset.Rotulo}\" gravada em {Ps2Projeto.PastaSons}/{nome}.vag. No Lua: ps2.voz(\"sons/{nome}\").";
            return true;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {
            Status = "✖ Erro ao processar voz DSP: " + e.Message;
            return false;
        }
    }
}
