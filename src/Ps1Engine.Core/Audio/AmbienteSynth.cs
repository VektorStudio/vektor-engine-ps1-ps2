namespace Ps1Engine.Core.Audio;

/// <summary>
/// Os laços de ambiente do sintetizador próprio do Studio (item 49j): o vento, a chuva, o zumbido elétrico, a goteira, o
/// fogo, a água corrente, os grilos da noite e o ronco da caverna, sem amostras de terceiros. Cada um é feito com ruído
/// filtrado e senos (as mesmas peças do <see cref="SoundSynth"/>) e emenda sem estalo: o fim é misturado no começo (o
/// último trecho sobe enquanto o primeiro desce), então o laço do PS2 (ambiente.c) não tem buraco. O ruído é sempre o
/// mesmo (semente fixa).
/// </summary>
public static class AmbienteSynth
{
    public const int Rate = 44100;
    /// <summary>O trecho do fim misturado no começo, em segundos.</summary>
    public const double Emenda = 0.4;

    public sealed record Laco(string Id, string Name, float Seconds, string Description);

    public static readonly Laco[] Lacos =
    [
        new("vento", "Vento", 6f, "o sopro grave que sobe e desce devagar, com um assobio fino de vez em quando"),
        new("chuva", "Chuva", 4f, "o chiado da chuva e as gotas mais fortes caindo aqui e ali"),
        new("zumbido", "Zumbido elétrico", 3f, "a lâmpada ou a máquina: 60 Hz com as harmônicas e um chiado fraco"),
        new("goteira", "Goteira", 4f, "as gotas pingando numa poça, em tempos diferentes"),
        new("fogo", "Fogo", 4f, "o rumor grave da chama com os estalos da madeira"),
        new("agua", "Água corrente", 4f, "o riacho ou o cano: o chiado médio que borbulha"),
        new("noite", "Noite (grilos)", 4f, "os grilos cricrilando em dois tons, longe"),
        new("caverna", "Caverna", 6f, "o ronco bem grave do lugar fechado, com o ar passando"),
        new("tensao", "Tensão (música)", 4f, "um acorde grave e dissonante que pulsa como uma respiração: a camada de tensão (D1)"),
    ];

    /// <summary>
    /// O laço (mono, 44100 Hz, pico em −3 dBFS), já com a emenda. <paramref name="seconds"/>: um laço mais curto (de 1 s
    /// até o do laço; a Sound RAM do PS1 é pouca, item 61c), com a emenda no tamanho novo; null = o tamanho do laço.
    /// </summary>
    public static short[] Generate(string id, float? seconds = null)
    {
        Laco l = Array.Find(Lacos, x => x.Id == id) ?? throw new ArgumentException($"Laço de ambiente desconhecido: {id}", nameof(id));
        float s = seconds is { } sx ? Math.Clamp(sx, 1f, l.Seconds) : l.Seconds;
        int n = (int)(s * Rate), e = (int)(Emenda * Rate);
        // gera o laço e mais a emenda (o que vem "depois do fim" é o que entra misturado no começo)
        var buf = new double[n + e];
        var rng = new Ruido(Semente(id));
        switch (id)
        {
            case "vento":
                Banda(buf, rng, 80, 600, i => 0.55 + 0.35 * Math.Sin(2 * Math.PI * i / (Rate * 3.0)) * Math.Sin(2 * Math.PI * i / (Rate * 1.7)));
                Banda(buf, new Ruido(Semente(id) ^ 77), 1800, 2600, i => 0.08 * Math.Max(0, Math.Sin(2 * Math.PI * i / (Rate * 2.0))));
                break;
            case "chuva":
                Banda(buf, rng, 1500, 9000, _ => 0.35);
                Banda(buf, new Ruido(Semente(id) ^ 5), 300, 1500, _ => 0.15);
                Gotas(buf, new Ruido(Semente(id) ^ 9), 22, 2500, 0.004, 0.5);
                break;
            case "zumbido":
                for (int i = 0; i < buf.Length; i++)
                {
                    double t = i / (double)Rate;
                    buf[i] = 0.4 * Math.Sin(2 * Math.PI * 60 * t) + 0.25 * Math.Sin(2 * Math.PI * 120 * t) + 0.12 * Math.Sin(2 * Math.PI * 180 * t) + 0.06 * Math.Sin(2 * Math.PI * 300 * t);
                }
                Banda(buf, rng, 3000, 8000, _ => 0.03);
                break;
            case "goteira":
                Gotas(buf, rng, 1.6, 1200, 0.03, 0.9);
                Banda(buf, new Ruido(Semente(id) ^ 3), 100, 500, _ => 0.03);
                break;
            case "fogo":
                Banda(buf, rng, 40, 400, i => 0.4 + 0.15 * Math.Sin(2 * Math.PI * i / (Rate * 0.8)));
                Estalos(buf, new Ruido(Semente(id) ^ 11), 9, 0.7);
                break;
            case "agua":
                Banda(buf, rng, 400, 3000, i => 0.3 + 0.12 * Math.Sin(2 * Math.PI * i / (Rate * 0.23)) * Math.Sin(2 * Math.PI * i / (Rate * 0.61)));
                Gotas(buf, new Ruido(Semente(id) ^ 21), 8, 900, 0.012, 0.25);
                break;
            case "noite":
                Grilos(buf, 4400, 0.0, 0.35);
                Grilos(buf, 3900, 0.37, 0.22);
                Banda(buf, rng, 200, 1200, _ => 0.03);
                break;
            case "caverna":
                Banda(buf, rng, 20, 160, i => 0.7 + 0.2 * Math.Sin(2 * Math.PI * i / (Rate * 4.0)));
                Banda(buf, new Ruido(Semente(id) ^ 2), 400, 1200, i => 0.05 + 0.04 * Math.Sin(2 * Math.PI * i / (Rate * 2.3)));
                break;
            case "tensao":
                // D1: o lá grave (55 Hz) com a segunda menor e o trítono em cima (o batimento das notas vizinhas é o que
                // incomoda), pulsando a cada 2 s como uma respiração (2 pulsos no laço de 4 s: emenda sem tranco), e o ar
                for (int i = 0; i < buf.Length; i++)
                {
                    double t = i / (double)Rate;
                    double pulso = 0.6 + 0.4 * Math.Sin(2 * Math.PI * t / 2.0);
                    buf[i] = pulso * (0.35 * Math.Sin(2 * Math.PI * 55 * t) + 0.25 * Math.Sin(2 * Math.PI * 58.27 * t)
                                      + 0.18 * Math.Sin(2 * Math.PI * 77.78 * t) + 0.08 * Math.Sin(2 * Math.PI * 110.0 * t));
                }
                Banda(buf, rng, 30, 220, i => 0.12 + 0.05 * Math.Sin(2 * Math.PI * i / (Rate * 2.0)));
                break;
        }
        // a emenda: no começo, o trecho gerado depois do fim vale tudo e o começo de verdade vale zero; os dois se trocam
        // até o fim da emenda (na mesma potência). Assim a última amostra seguida da primeira continua o mesmo som
        var r = new double[n];
        for (int i = 0; i < n; i++) r[i] = buf[i];
        for (int i = 0; i < e && i < n; i++)
        {
            double u = (i + 0.5) / e;
            r[i] = buf[i] * Math.Sqrt(u) + buf[n + i] * Math.Sqrt(1 - u);
        }
        double pico = r.Max(Math.Abs);
        double g = pico > 0 ? 0.708 * 32767 / pico : 0;
        return [.. r.Select(x => (short)Math.Clamp(Math.Round(x * g), short.MinValue, short.MaxValue))];
    }

    private static uint Semente(string s)
    {
        uint h = 2166136261;
        foreach (char c in s) h = (h ^ c) * 16777619;
        return h | 1;
    }

    private sealed class Ruido(uint state)
    {
        private uint _s = state == 0 ? 1u : state;

        public double Next()
        {
            _s ^= _s << 13;
            _s ^= _s >> 17;
            _s ^= _s << 5;
            return _s / (double)uint.MaxValue * 2 - 1;
        }
    }

    /// <summary>Ruído na banda lo..hi Hz (passa-altas e passa-baixas de um polo), no volume dado por amostra.</summary>
    private static void Banda(double[] buf, Ruido rng, double lo, double hi, Func<int, double> vol)
    {
        double aHp = Math.Exp(-2 * Math.PI * lo / Rate), aLp = Math.Exp(-2 * Math.PI * hi / Rate);
        double hpIn = 0, hpOut = 0, lp = 0, lp2 = 0;
        for (int i = 0; i < buf.Length; i++)
        {
            double x = rng.Next();
            double hp = aHp * (hpOut + x - hpIn);
            hpIn = x;
            hpOut = hp;
            lp = (1 - aLp) * hp + aLp * lp;
            lp2 = (1 - aLp) * lp + aLp * lp2; // dois polos: o chiado mais macio
            buf[i] += vol(i) * lp2 * 3.0;
        }
    }

    /// <summary>Gotas: por segundo, a quantidade dada; cada uma um "plic" de seno que desce de f, com a queda tau.</summary>
    private static void Gotas(double[] buf, Ruido rng, double porSegundo, double f, double tau, double amp)
    {
        int total = (int)(buf.Length / (double)Rate * porSegundo);
        for (int k = 0; k < total; k++)
        {
            int s0 = (int)((rng.Next() * 0.5 + 0.5) * (buf.Length - 1));
            double ff = f * (0.8 + 0.4 * (rng.Next() * 0.5 + 0.5)), a = amp * (0.5 + 0.5 * (rng.Next() * 0.5 + 0.5)), ph = 0;
            int fim = Math.Min(buf.Length, s0 + (int)(tau * 8 * Rate));
            for (int i = s0; i < fim; i++)
            {
                double t = (i - s0) / (double)Rate;
                ph += 2 * Math.PI * ff * (1 + 0.6 * Math.Exp(-t / (tau * 0.5))) / Rate;
                buf[i] += a * Math.Exp(-t / tau) * Math.Sin(ph);
            }
        }
    }

    /// <summary>Os estalos da madeira: por segundo, a quantidade dada; cada um um clique de ruído bem curto.</summary>
    private static void Estalos(double[] buf, Ruido rng, double porSegundo, double amp)
    {
        int total = (int)(buf.Length / (double)Rate * porSegundo);
        for (int k = 0; k < total; k++)
        {
            int s0 = (int)((rng.Next() * 0.5 + 0.5) * (buf.Length - 1));
            double a = amp * (0.3 + 0.7 * Math.Abs(rng.Next()));
            int fim = Math.Min(buf.Length, s0 + Rate / 100);
            for (int i = s0; i < fim; i++) buf[i] += a * Math.Exp(-(i - s0) / (Rate * 0.0015)) * rng.Next();
        }
    }

    /// <summary>Os grilos: o tom f em pulsos (3 cricris rápidos, uma pausa), a partir do atraso dado em segundos.</summary>
    private static void Grilos(double[] buf, double f, double atraso, double amp)
    {
        for (int i = 0; i < buf.Length; i++)
        {
            double t = i / (double)Rate - atraso;
            if (t < 0) continue;
            double ciclo = t % 0.9; // 3 pulsos de 0,05 s em 0,25 s e a pausa
            double env = ciclo < 0.25 && (ciclo % 0.083) < 0.05 ? Math.Sin(Math.PI * (ciclo % 0.083) / 0.05) : 0;
            buf[i] += amp * env * Math.Sin(2 * Math.PI * f * t);
        }
    }
}
