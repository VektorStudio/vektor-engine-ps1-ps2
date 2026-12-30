using System.Buffers.Binary;
using System.Text;
using Ps1Engine.Core.Assets.Audio;

namespace Ps1Engine.Core.Audio;

/// <summary>
/// Um som para editar no Studio (22/10, o 4º item de "tudo dentro da engine"): PCM mono de 16 bits numa taxa. As
/// ferramentas trabalham num trecho (do começo ao fim, em amostras; o trecho vazio vale o som inteiro) e cada uma guarda
/// o desfazer. "Ouvir como no PS1" passa pela mesma conversão do jogo (<see cref="GameSounds.Prepare"/>, o VAG e a volta),
/// na taxa do espaço de som. Grava o WAV em <c>sons_ia/&lt;nome&gt;.wav</c>, a pasta dos sons próprios que a aba 🔊 Sons
/// oferece como <c>ia:&lt;nome&gt;.wav</c> (o build faz o VAG).
/// </summary>
public sealed class SomEditavel
{
    public const int MaxDesfazer = 32;
    public const double MaxSegundos = 60;

    public short[] Pcm { get; private set; }
    public int Taxa { get; }

    private readonly Stack<short[]> _desfazer = new();
    private readonly Stack<short[]> _refazer = new();

    public SomEditavel(short[] pcm, int taxa)
    {
        if (taxa is < 4000 or > 96000) throw new ArgumentException($"Taxa de {taxa} Hz fora do que o editor aceita (4000 a 96000).", nameof(taxa));
        Pcm = pcm;
        Taxa = taxa;
    }

    public double Segundos => (double)Pcm.Length / Taxa;

    public bool PodeDesfazer => _desfazer.Count > 0;
    public bool PodeRefazer => _refazer.Count > 0;

    /// <summary>Um WAV de 16 bits (o estéreo vira mono pela média, como o leitor do projeto faz).</summary>
    public static SomEditavel Abrir(string wav)
    {
        var (pcm, taxa) = WavReader.Read(wav);
        if (pcm.Length > MaxSegundos * taxa) pcm = pcm[..(int)(MaxSegundos * taxa)];
        return new SomEditavel(pcm, (int)taxa);
    }

    /// <summary>O WAV mono de 16 bits.</summary>
    public byte[] Wav() => Wav(Pcm, Taxa);

    public static byte[] Wav(short[] mono, int taxa)
    {
        int dados = mono.Length * 2;
        var b = new byte[44 + dados];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(b, 0);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), 36 + dados);
        Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(b, 8);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(24), taxa);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(28), taxa * 2);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(32), 2);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(34), 16);
        Encoding.ASCII.GetBytes("data").CopyTo(b, 36);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(40), dados);
        for (int i = 0; i < mono.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(44 + 2 * i), mono[i]);
        return b;
    }

    public static bool NomeValido(string nome) =>
        nome.Length is > 0 and <= 24 && nome.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_');

    /// <summary>Grava em <c>sons_ia/&lt;nome&gt;.wav</c> e devolve a amostra para a aba 🔊 Sons (<c>ia:&lt;nome&gt;.wav</c>).</summary>
    public string Salvar(string projectDir, string nome)
    {
        if (!NomeValido(nome)) throw new ArgumentException("O nome do som vai de 1 a 24 letras minúsculas, números ou _.");
        string pasta = Path.Combine(projectDir, Producao.IaEfeitos.PastaPs1);
        Directory.CreateDirectory(pasta);
        File.WriteAllBytes(Path.Combine(pasta, nome + ".wav"), Wav());
        return Producao.IaEfeitos.Prefixo + nome + ".wav";
    }

    /// <summary>Como o PS1 toca este som num espaço de <paramref name="taxaPs1"/> Hz: o preparo do jogo, o VAG e a volta.</summary>
    public (short[] Pcm, int Taxa, int BytesVag) ComoNoPs1(int taxaPs1)
    {
        var c = new SoundChoice { Rate = taxaPs1, MaxSeconds = (float)Math.Max(MaxSegundos, Segundos + 1), Volume = 100 };
        byte[] vag = VagAdpcmEncoder.Encode(GameSounds.Prepare((short[])Pcm.Clone(), (uint)Taxa, c), (uint)taxaPs1, "PREVIA");
        var (back, rate) = VagDecoder.Decode(vag);
        return (back, (int)rate, vag.Length);
    }

    /// <summary>As taxas do som no console (as do PS2 a partir de 8 kHz, a do rádio; o PS1 usa as mesmas).</summary>
    public static readonly int[] TaxasConsole = [8000, 11025, 16000, 22050, 32000, 44100];

    /// <summary>
    /// VZ3: como o console toca este som a <paramref name="taxa"/> Hz, com o laço opcional (<paramref name="loopFim"/> &gt;
    /// <paramref name="loopIni"/>, em amostras do som). O PS1 passa pelo preparo do jogo (<see cref="ComoNoPs1"/>); o PS2
    /// só pela troca de taxa, como o salvar do editor. Com laço, os pontos vão para o bloco de 28 amostras do ADPCM e a
    /// prévia toca o laço três vezes. Devolve o PCM de volta do VAG, a taxa, os bytes do VAG e o laço usado.
    /// </summary>
    public (short[] Pcm, int Taxa, int BytesVag, int LoopIni, int LoopFim) ComoNoConsole(int taxa, bool ps2, int loopIni = 0, int loopFim = 0)
    {
        if (!ps2 && loopFim <= loopIni)
        {
            var (p, t, b) = ComoNoPs1(taxa);
            return (p, t, b, 0, 0);
        }
        short[] pcm = taxa == Taxa ? Pcm : GameSounds.Resample(Pcm, (uint)Taxa, taxa);
        if (loopFim <= loopIni)
        {
            byte[] vag = VagAdpcmEncoder.Encode(pcm, (uint)taxa, "PREVIA");
            var (back, rate) = VagDecoder.Decode(vag);
            return (back, (int)rate, vag.Length, 0, 0);
        }
        double k = (double)taxa / Taxa;
        var (vl, ini, fim) = VagAdpcmEncoder.EncodeLooped(pcm, (int)(loopIni * k), (int)(loopFim * k), (uint)taxa, "PREVIA");
        var (dec, r) = VagDecoder.Decode(vl);
        dec = dec[..Math.Min(fim, dec.Length)];
        short[] laco = dec[Math.Min(ini, dec.Length)..];
        return ([.. dec, .. laco, .. laco], (int)r, vl.Length, ini, fim);
    }

    /// <summary>
    /// VZ3: o espectrograma para desenhar: <paramref name="colunas"/> × <paramref name="faixas"/> intensidades (0 a 255, de
    /// −80 dB a 0 dB do pico), a faixa 0 a mais grave; a FFT de 512 pontos com a janela de Hann em cada coluna.
    /// </summary>
    public byte[] Espectrograma(int colunas, int faixas)
    {
        colunas = Math.Max(1, colunas);
        faixas = Math.Max(1, faixas);
        var r = new byte[colunas * faixas];
        const int n = 512;
        if (Pcm.Length < n) return r;
        var db = new double[colunas * faixas];
        double pico = -1e9;
        var re = new double[n];
        var im = new double[n];
        for (int c = 0; c < colunas; c++)
        {
            int ini = (int)((long)c * (Pcm.Length - n) / Math.Max(1, colunas - 1));
            Quadro(ini, re, im);
            for (int f = 0; f < faixas; f++)
            {
                int a = 1 + f * (n / 2 - 1) / faixas, b = Math.Max(a + 1, 1 + (f + 1) * (n / 2 - 1) / faixas);
                double e = 0;
                for (int i = a; i < b; i++) e += re[i] * re[i] + im[i] * im[i];
                double v = 10 * Math.Log10(e / (b - a) + 1e-12);
                db[c * faixas + f] = v;
                pico = Math.Max(pico, v);
            }
        }
        for (int i = 0; i < r.Length; i++) r[i] = (byte)Math.Clamp((db[i] - pico + 80) / 80 * 255, 0, 255);
        return r;
    }

    /// <summary>VZ3: a frequência abaixo da qual fica 99% da energia do som (pela média das FFT de 512 pontos).</summary>
    public double Frequencia99()
    {
        const int n = 512;
        if (Pcm.Length < n) return Taxa / 2.0;
        var soma = new double[n / 2 + 1];
        var re = new double[n];
        var im = new double[n];
        for (int ini = 0; ini + n <= Pcm.Length; ini += n)
        {
            Quadro(ini, re, im);
            for (int i = 1; i <= n / 2; i++) soma[i] += re[i] * re[i] + im[i] * im[i];
        }
        double total = soma.Sum(), acc = 0;
        if (total <= 0) return 0;
        for (int i = 1; i <= n / 2; i++)
        {
            acc += soma[i];
            if (acc >= 0.99 * total) return (double)i * Taxa / n;
        }
        return Taxa / 2.0;
    }

    /// <summary>VZ3: a menor taxa de <see cref="TaxasConsole"/> que guarda 99% da energia (o Nyquist acima dela), até a do som.</summary>
    public int TaxaSugerida()
    {
        double f = Frequencia99();
        int t = TaxasConsole.FirstOrDefault(x => x / 2.0 >= f, TaxasConsole[^1]);
        return Math.Min(t, Math.Max(TaxasConsole[0], Taxa));
    }

    // a FFT de 512 pontos (radix 2) de um quadro com a janela de Hann, em re/im
    private void Quadro(int ini, double[] re, double[] im)
    {
        int n = re.Length;
        for (int i = 0; i < n; i++)
        {
            re[i] = Pcm[ini + i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n));
            im[i] = 0;
        }
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2 * Math.PI / len;
            for (int i = 0; i < n; i += len)
                for (int k = 0; k < len / 2; k++)
                {
                    double wr = Math.Cos(ang * k), wi = Math.Sin(ang * k);
                    int a = i + k, b = a + len / 2;
                    double xr = re[b] * wr - im[b] * wi, xi = re[b] * wi + im[b] * wr;
                    re[b] = re[a] - xr;
                    im[b] = im[a] - xi;
                    re[a] += xr;
                    im[a] += xi;
                }
        }
    }

    /// <summary>Os picos para desenhar a onda: o mínimo e o máximo de cada uma das <paramref name="colunas"/>.</summary>
    public (short Min, short Max)[] Picos(int colunas)
    {
        var r = new (short, short)[Math.Max(1, colunas)];
        if (Pcm.Length == 0) return r;
        for (int c = 0; c < r.Length; c++)
        {
            int a = (int)((long)c * Pcm.Length / r.Length), b = Math.Max(a + 1, (int)((long)(c + 1) * Pcm.Length / r.Length));
            short mn = short.MaxValue, mx = short.MinValue;
            for (int i = a; i < b && i < Pcm.Length; i++)
            {
                mn = Math.Min(mn, Pcm[i]);
                mx = Math.Max(mx, Pcm[i]);
            }
            r[c] = (mn, mx);
        }
        return r;
    }

    // ---------------------------------------------------------------- desfazer

    private void Guardar()
    {
        _desfazer.Push(Pcm);
        if (_desfazer.Count > MaxDesfazer)
        {
            var manter = _desfazer.Reverse().Skip(1).ToList();
            _desfazer.Clear();
            foreach (short[] s in manter) _desfazer.Push(s);
        }
        _refazer.Clear();
    }

    public bool Desfazer()
    {
        if (_desfazer.Count == 0) return false;
        _refazer.Push(Pcm);
        Pcm = _desfazer.Pop();
        return true;
    }

    public bool Refazer()
    {
        if (_refazer.Count == 0) return false;
        _desfazer.Push(Pcm);
        Pcm = _refazer.Pop();
        return true;
    }

    // ---------------------------------------------------------------- as ferramentas (no trecho; o vazio = o som inteiro)

    private (int A, int B) Trecho(int ini, int fim)
    {
        int a = Math.Clamp(Math.Min(ini, fim), 0, Pcm.Length), b = Math.Clamp(Math.Max(ini, fim), 0, Pcm.Length);
        return a == b ? (0, Pcm.Length) : (a, b);
    }

    private static short Corta(double v) => (short)Math.Clamp(Math.Round(v), short.MinValue, short.MaxValue);

    /// <summary>Fica só com o trecho (o resto sai).</summary>
    public void Cortar(int ini, int fim)
    {
        var (a, b) = Trecho(ini, fim);
        Guardar();
        Pcm = Pcm[a..b];
    }

    /// <summary>Tira o trecho (o que vem depois encosta).</summary>
    public void Apagar(int ini, int fim)
    {
        var (a, b) = Trecho(ini, fim);
        Guardar();
        Pcm = [.. Pcm[..a], .. Pcm[b..]];
    }

    public void Silenciar(int ini, int fim)
    {
        var (a, b) = Trecho(ini, fim);
        Guardar();
        Pcm = (short[])Pcm.Clone();
        Array.Clear(Pcm, a, b - a);
    }

    /// <summary>Multiplica o volume do trecho (1 = igual; 2 = o dobro, cortando no máximo de 16 bits).</summary>
    public void Volume(int ini, int fim, double fator)
    {
        var (a, b) = Trecho(ini, fim);
        Guardar();
        Pcm = (short[])Pcm.Clone();
        for (int i = a; i < b; i++) Pcm[i] = Corta(Pcm[i] * fator);
    }

    /// <summary>Leva o pico do trecho a <paramref name="pico"/> do máximo (0,95 = quase no máximo, sem cortar).</summary>
    public void Normalizar(int ini, int fim, double pico = 0.95)
    {
        var (a, b) = Trecho(ini, fim);
        int max = 0;
        for (int i = a; i < b; i++) max = Math.Max(max, Math.Abs((int)Pcm[i]));
        if (max == 0) return;
        Volume(a, b, pico * 32767 / max);
    }

    /// <summary>O trecho entra do silêncio (fade in) ou sai para o silêncio (fade out), em linha reta.</summary>
    public void Suave(int ini, int fim, bool entrada)
    {
        var (a, b) = Trecho(ini, fim);
        Guardar();
        Pcm = (short[])Pcm.Clone();
        int n = Math.Max(1, b - a);
        for (int i = a; i < b; i++)
        {
            double k = (double)(i - a) / n;
            Pcm[i] = Corta(Pcm[i] * (entrada ? k : 1 - k));
        }
    }

    /// <summary>O trecho de trás para a frente.</summary>
    public void Inverter(int ini, int fim)
    {
        var (a, b) = Trecho(ini, fim);
        Guardar();
        Pcm = (short[])Pcm.Clone();
        Array.Reverse(Pcm, a, b - a);
    }

    /// <summary>
    /// Muda o tom em semitons (de −12 a +12) como uma fita mais rápida ou mais lenta: o som fica mais agudo e mais curto, ou
    /// mais grave e mais longo (a interpolação linear entre as amostras).
    /// </summary>
    public void Tom(int semitons)
    {
        semitons = Math.Clamp(semitons, -12, 12);
        if (semitons == 0 || Pcm.Length < 2) return;
        double passo = Math.Pow(2, semitons / 12.0);
        int n = Math.Max(1, (int)(Pcm.Length / passo));
        var o = new short[n];
        for (int i = 0; i < n; i++)
        {
            double p = i * passo;
            int k = (int)p;
            double f = p - k;
            short s0 = Pcm[Math.Min(k, Pcm.Length - 1)], s1 = Pcm[Math.Min(k + 1, Pcm.Length - 1)];
            o[i] = Corta(s0 + (s1 - s0) * f);
        }
        Guardar();
        Pcm = o;
    }

    /// <summary>Limpa sopro, ruído de fundo e silêncio extra nas pontas, comprime e normaliza.</summary>
    public void LimparVoz()
    {
        if (Pcm.Length < 4) return;
        short[] res = EfeitosVoz.LimparVoz(Pcm, Taxa);
        if (res.Length == 0) return;
        Guardar();
        Pcm = res;
    }

    /// <summary>Aplica um preset do estúdio de dublagem (<see cref="EfeitosVoz.Presets"/>).</summary>
    public void AplicarEfeitoVoz(string presetId)
    {
        if (Pcm.Length < 4) return;
        short[] res = EfeitosVoz.AplicarPreset(Pcm, Taxa, presetId);
        if (res.Length == 0) return;
        Guardar();
        Pcm = res;
    }

    /// <summary>Aplica parâmetros manuais do estúdio de dublagem.</summary>
    public void AplicarConfigVoz(ConfigVoz cfg)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        if (Pcm.Length < 4) return;
        short[] res = EfeitosVoz.Aplicar(Pcm, Taxa, cfg);
        if (res.Length == 0) return;
        Guardar();
        Pcm = res;
    }

    /// <summary>Junta um som gravado no fim (a taxa dele é levada à deste, pela conta do jogo).</summary>
    public void Juntar(short[] outro, int taxaOutro)
    {
        short[] r = taxaOutro == Taxa ? outro : GameSounds.Resample(outro, (uint)taxaOutro, Taxa);
        Guardar();
        Pcm = [.. Pcm, .. r];
    }
}
