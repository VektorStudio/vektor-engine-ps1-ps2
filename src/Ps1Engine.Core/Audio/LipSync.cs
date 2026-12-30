using System.Globalization;
using System.Text;
using Ps1Engine.Core.Assets.Audio;

namespace Ps1Engine.Core.Audio;

/// <summary>O formato da boca num passo da tabela do lip-sync (item 52b).</summary>
public enum Visema : byte
{
    /// <summary>Silêncio ou consoante fechada (m, b, p): a boca fechada.</summary>
    Fechada = 0,
    /// <summary>Vogal aberta (o "a").</summary>
    Aberta = 1,
    /// <summary>Vogal estreita ("e", "i") e os chiados (s, x, f): a boca meio aberta, larga.</summary>
    Estreita = 2,
    /// <summary>Vogal redonda ("o", "u"): a boca arredondada.</summary>
    Redonda = 3,
}

/// <summary>
/// O lip-sync das falas (item 52b do Anexo C), calculado no PC, no build, para as duas engines. Cada fala vira uma tabela
/// de <see cref="Hz"/> passos por segundo; cada passo é um byte: <c>(visema &lt;&lt; 6) | abertura</c>, com a abertura de
/// 0 a 63. O console só lê a tabela no passo do tempo da fala (nenhuma conta de áudio roda no PS1 nem no PS2).
/// <para>
/// <b>O método</b> (simples, de propósito; não reconhece fonemas):
/// </para>
/// <list type="number">
/// <item>A fala é cortada em janelas de 1/15 s (a janela k vai da amostra <c>k·taxa/15</c> até <c>(k+1)·taxa/15</c>).</item>
/// <item>O envelope: a raiz da média dos quadrados (RMS) das amostras da janela.</item>
/// <item>A abertura: o RMS da janela dividido pelo maior RMS da fala, vezes 63, arredondado. Abaixo de
///   <see cref="LimiarFechada"/> do maior RMS, a janela é "fechada" (abertura 0): o silêncio entre as palavras.</item>
/// <item>O visema das janelas abertas pela taxa de cruzamentos por zero (quantas vezes o sinal troca de sinal por segundo;
///   a metade disso é a frequência que domina a janela): abaixo de <see cref="FreqRedonda"/> Hz, "redonda" (o e u têm o 1º
///   formante baixo); de <see cref="FreqRedonda"/> até <see cref="FreqEstreita"/> Hz, "aberta" (o a tem o 1º formante
///   alto); acima, "estreita" (e e i têm o 2º formante alto; os chiados também caem aqui).</item>
/// </list>
/// Os limiares são parâmetros desta análise (ajustáveis aqui), não valores de hardware. A abertura também vira o giro da
/// mandíbula nas engines: <see cref="MandibulaGraus"/> graus com a abertura 63.
/// </summary>
public static class LipSync
{
    /// <summary>Passos por segundo da tabela.</summary>
    public const int Hz = 15;

    /// <summary>Abaixo desta fração do maior RMS da fala, a janela é fechada (silêncio).</summary>
    public const double LimiarFechada = 0.12;

    /// <summary>A frequência (metade dos cruzamentos por zero por segundo) abaixo da qual a vogal é redonda (o, u).</summary>
    public const double FreqRedonda = 450;

    /// <summary>A frequência acima da qual a janela é estreita (e, i, chiados).</summary>
    public const double FreqEstreita = 1100;

    /// <summary>O giro da mandíbula com a boca toda aberta (abertura 63), em graus. É escolha de animação, não de hardware.</summary>
    public const int MandibulaGraus = 18;

    /// <summary>A abertura máxima de um passo.</summary>
    public const int AberturaMax = 63;

    /// <summary>O passo empacotado num byte.</summary>
    public static byte Passo(Visema v, int abertura) => (byte)(((int)v << 6) | Math.Clamp(abertura, 0, AberturaMax));

    public static Visema VisemaDe(byte passo) => (Visema)(passo >> 6);

    public static int AberturaDe(byte passo) => passo & AberturaMax;

    /// <summary>A janela k de uma fala com <paramref name="n"/> amostras na <paramref name="taxa"/>: [ini, fim).</summary>
    public static (int Ini, int Fim) Janela(int k, int n, int taxa) =>
        ((int)Math.Min(n, (long)k * taxa / Hz), (int)Math.Min(n, (long)(k + 1) * taxa / Hz));

    /// <summary>Quantos passos tem uma fala de <paramref name="n"/> amostras (a última janela pode ser mais curta).</summary>
    public static int Passos(int n, int taxa) => n <= 0 || taxa <= 0 ? 0 : (int)(((long)n * Hz + taxa - 1) / taxa);

    /// <summary>O RMS de cada janela (o envelope).</summary>
    public static double[] Envelope(ReadOnlySpan<short> pcm, int taxa)
    {
        int passos = Passos(pcm.Length, taxa);
        var r = new double[passos];
        for (int k = 0; k < passos; k++)
        {
            var (ini, fim) = Janela(k, pcm.Length, taxa);
            double soma = 0;
            for (int i = ini; i < fim; i++) soma += (double)pcm[i] * pcm[i];
            r[k] = fim > ini ? Math.Sqrt(soma / (fim - ini)) : 0;
        }
        return r;
    }

    /// <summary>A frequência que domina cada janela: a metade dos cruzamentos por zero por segundo.</summary>
    public static double[] Frequencias(ReadOnlySpan<short> pcm, int taxa)
    {
        int passos = Passos(pcm.Length, taxa);
        var r = new double[passos];
        for (int k = 0; k < passos; k++)
        {
            var (ini, fim) = Janela(k, pcm.Length, taxa);
            int cruza = 0;
            for (int i = ini + 1; i < fim; i++)
            {
                if ((pcm[i - 1] < 0) != (pcm[i] < 0)) cruza++;
            }
            r[k] = fim - ini > 1 ? cruza * (double)taxa / (fim - ini) / 2 : 0;
        }
        return r;
    }

    /// <summary>A tabela de uma fala (PCM mono de 16 bits na taxa dada).</summary>
    public static byte[] Tabela(ReadOnlySpan<short> pcm, int taxa)
    {
        double[] env = Envelope(pcm, taxa);
        double[] freq = Frequencias(pcm, taxa);
        double pico = env.Length == 0 ? 0 : env.Max();
        var t = new byte[env.Length];
        if (pico <= 0) return t; // fala muda: tudo fechado
        for (int k = 0; k < env.Length; k++)
        {
            double f = env[k] / pico;
            if (f < LimiarFechada)
            {
                t[k] = Passo(Visema.Fechada, 0);
                continue;
            }
            int ab = Math.Max(1, (int)Math.Round(f * AberturaMax, MidpointRounding.AwayFromZero));
            Visema v = freq[k] < FreqRedonda ? Visema.Redonda : freq[k] < FreqEstreita ? Visema.Aberta : Visema.Estreita;
            t[k] = Passo(v, ab);
        }
        return t;
    }

    /// <summary>A tabela de um arquivo de fala: o .wav (o do Kokoro, pelo <see cref="WavReader"/>) ou o .vag (decodificado
    /// como o SPU toca).</summary>
    public static byte[] TabelaDoArquivo(string arquivo)
    {
        byte[] b = File.ReadAllBytes(arquivo);
        var (pcm, taxa) = arquivo.EndsWith(".vag", StringComparison.OrdinalIgnoreCase) ? VagDecoder.Decode(b) : WavReader.Decode(b);
        return Tabela(pcm, (int)taxa);
    }

    /// <summary>O giro da mandíbula de um passo, em unidades de ângulo do PS1 (4096 = uma volta, Q12).</summary>
    public static int GiroQ12(byte passo) => AberturaDe(passo) * MandibulaGraus * 4096 / (360 * AberturaMax);

    /// <summary>A tabela como texto C (<c>{ 0x41, ... }</c>, 16 por linha).</summary>
    public static string ComoC(IReadOnlyList<byte> t)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < t.Count; i++)
        {
            sb.Append(i % 16 == 0 ? (i == 0 ? "" : "\n    ") : " ");
            sb.Append(CultureInfo.InvariantCulture, $"0x{t[i]:X2},");
        }
        return sb.ToString();
    }
}
