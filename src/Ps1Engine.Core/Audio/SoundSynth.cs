namespace Ps1Engine.Core.Audio;

/// <summary>
/// Sons sintetizados pelo próprio Studio (sem amostras de terceiros, sem licença): passo, passo de corrida, tiro, item,
/// porta, dano, os do menu, pulo, moeda, explosão, impacto e laser (o item 42b: o sintetizador próprio no estilo sfxr). Cada som é a soma de poucas partes simples (um "tum" de seno que desce, ruído filtrado com
/// envelope que cai) a 44100 Hz; depois passa pela mesma conversão dos outros sons (corte, taxa do espaço, VAG). O
/// ruído é sempre o mesmo (semente fixa): o mesmo som sai igual em qualquer computador.
/// </summary>
public static class SoundSynth
{
    public const string Prefix = "sintese:";
    public const int Rate = 44100;

    public sealed record Preset(string Id, string Name, float Seconds, string Description);

    public static readonly Preset[] Presets =
    [
        new("passo", "Passo (andar)", 0.16f, "tum grave curto + raspado do sapato no chão"),
        new("corrida", "Passo (correr)", 0.13f, "tum mais seco e raspado mais forte, com um segundo raspado"),
        new("tiro", "Tiro", 0.5f, "estalo forte + estrondo grave que desce + cauda de ruído abafado"),
        new("item", "Pegar item", 0.36f, "duas notas (lá e mi) que soam como um sininho"),
        new("porta", "Porta", 0.45f, "batida grave de madeira + ruído abafado"),
        new("dano", "Dano", 0.25f, "golpe abafado com ruído médio"),
        new("ataque", "Ataque de inimigo", 0.4f, "rosnado: ruído grave que treme + tom que desce"),
        new("blip", "Menu: mover", 0.06f, "bipe curto"),
        new("confirmar", "Menu: confirmar", 0.2f, "duas notas que sobem"),
        new("pulo", "Pulo", 0.28f, "tom que sobe rápido (o \"boing\" dos jogos) + um sopro curto"),
        new("moeda", "Moeda", 0.32f, "duas notas agudas em seguida (si e mi), brilhantes"),
        new("explosao", "Explosão", 1.1f, "estalo + estrondo bem grave + ruído que cai devagar e treme"),
        new("impacto", "Impacto", 0.3f, "soco/batida: tum grave forte + estalo seco no começo"),
        new("laser", "Laser", 0.35f, "tom que desce rápido com o volume vibrando"),
        new("trovao", "Trovão", 2.6f, "estalo seco do raio + o ronco grave que rola e vai sumindo (item 61c; o comando raio do script toca)"),
        new("coracao", "Coração", 0.75f, "o batimento abafado (tum-tum) de quem se esconde (G8, H1)"),
        new("cansaco", "Cansaço", 1.6f, "o ofego de quem correu até perder o fôlego: 3 respirações (puxa e solta) que vão ficando mais lentas"),
        new("armario", "Armário", 0.6f, "a porta de madeira do armário: um rangido curto e a batida oca de fechar (G8, H1)"),
        new("lanterna", "Lanterna", 0.12f, "o botão da lanterna: dois cliques metálicos secos, apertar e soltar (28/10)"),
        new("engatilhar", "Engatilhar", 0.3f, "o ferrolho da pistola: o deslizar metálico e o estalo de travar (29/10)"),
        new("espirro", "Espirro na água", 0.9f, "o corpo que cai na água: o tum fundo, o respingo largo que chia e as gotas voltando (AQ, 20/11; o PS2 toca \"sons/espirro\" sozinho)"),
        new("bolhas", "Bolhas", 1.0f, "debaixo d'água: bolhas subindo, cada uma um pio curto que sobe de tom (AQ, 20/11; o PS2 toca \"sons/bolhas\" sozinho)"),
        new("passo_madeira", "Passo em madeira", 0.2f, "andar em madeira"),
        new("corrida_madeira", "Corrida em madeira", 0.17f, "correr em madeira"),
        new("passo_pedra", "Passo em pedra/concreto", 0.2f, "andar em pedra/concreto"),
        new("corrida_pedra", "Corrida em pedra/concreto", 0.17f, "correr em pedra/concreto"),
        new("passo_terra", "Passo em terra/lama", 0.2f, "andar em terra/lama"),
        new("corrida_terra", "Corrida em terra/lama", 0.17f, "correr em terra/lama"),
        new("passo_molhado", "Passo em chão molhado", 0.2f, "andar em chão molhado"),
        new("corrida_molhado", "Corrida em chão molhado", 0.17f, "correr em chão molhado"),
        new("passo_grama", "Passo em grama", 0.2f, "andar em grama"),
        new("corrida_grama", "Corrida em grama", 0.17f, "correr em grama"),
        new("passo_metal", "Passo em metal", 0.2f, "andar em metal"),
        new("corrida_metal", "Corrida em metal", 0.17f, "correr em metal"),
        new("passo_carpete", "Passo em carpete", 0.2f, "andar em carpete"),
        new("corrida_carpete", "Corrida em carpete", 0.17f, "correr em carpete"),
        new("passo_agua", "Passo em água rasa", 0.3f, "andar em água rasa"),
        new("corrida_agua", "Corrida em água rasa", 0.28f, "correr em água rasa"),
    ];

    public static bool IsSynth(string sample) => sample.StartsWith(Prefix, StringComparison.Ordinal);

    public static Preset? Find(string sample) =>
        IsSynth(sample) ? Array.Find(Presets, p => p.Id == sample[Prefix.Length..]) : null;

    /// <summary>O som do preset (mono, 44100 Hz, pico em −1 dBFS).</summary>
    public static short[] Generate(string presetId)
    {
        Preset p = Array.Find(Presets, x => x.Id == presetId) ?? throw new ArgumentException($"Som sintetizado desconhecido: {presetId}", nameof(presetId));
        int n = (int)(p.Seconds * Rate);
        var buf = new double[n];
        var rng = new Noise(Seed(presetId)); // FNV-1a do nome: o mesmo ruído em qualquer computador
        switch (presetId)
        {
            case "passo":
                Thump(buf, 0, 110, 55, 0.025, 0.8);
                NoiseBurst(buf, rng, 0, 300, 3000, 0.002, 0.018, 0.5);
                break;
            case "corrida":
                Thump(buf, 0, 140, 70, 0.018, 0.7);
                NoiseBurst(buf, rng, 0, 400, 5000, 0.001, 0.025, 0.7);
                NoiseBurst(buf, rng, 0.04, 600, 5000, 0.002, 0.015, 0.25);
                break;
            case "tiro":
                NoiseBurst(buf, rng, 0, 800, 12000, 0.0005, 0.04, 1.0);
                Thump(buf, 0, 80, 40, 0.12, 0.9);
                NoiseBurst(buf, rng, 0.005, 60, 1500, 0.004, 0.18, 0.35);
                break;
            case "item":
                Tone(buf, 0, 0.16, 880, 0.08, 0.6);
                Tone(buf, 0.12, 0.24, 1318.5, 0.12, 0.6);
                break;
            case "porta":
                Thump(buf, 0, 90, 60, 0.15, 0.9);
                NoiseBurst(buf, rng, 0, 80, 800, 0.003, 0.08, 0.45);
                Thump(buf, 0.09, 70, 50, 0.08, 0.35);
                break;
            case "dano":
                Thump(buf, 0, 160, 60, 0.05, 0.8);
                NoiseBurst(buf, rng, 0, 500, 2500, 0.002, 0.06, 0.6);
                break;
            case "ataque":
                NoiseBurst(buf, rng, 0, 80, 900, 0.02, 0.15, 0.8);
                Thump(buf, 0, 180, 70, 0.12, 0.6);
                for (int i = 0; i < n; i++) buf[i] *= 0.65 + 0.35 * Math.Sin(2 * Math.PI * 28 * i / Rate); // tremido (rosnado)
                break;
            case "blip":
                Tone(buf, 0, 0.06, 1200, 0.02, 0.5);
                break;
            case "confirmar":
                Tone(buf, 0, 0.09, 660, 0.04, 0.5);
                Tone(buf, 0.08, 0.12, 990, 0.05, 0.5);
                break;
            case "pulo":
                Sweep(buf, 0, 0.22, 220, 880, 0.12, 0.6);
                NoiseBurst(buf, rng, 0, 400, 3000, 0.002, 0.02, 0.2);
                break;
            case "moeda":
                Tone(buf, 0, 0.08, 987.8, 0.05, 0.55);
                Tone(buf, 0.07, 0.25, 1318.5, 0.1, 0.6);
                break;
            case "explosao":
                NoiseBurst(buf, rng, 0, 600, 9000, 0.0005, 0.03, 0.9);
                Thump(buf, 0, 70, 30, 0.35, 1.0);
                NoiseBurst(buf, rng, 0.01, 30, 700, 0.01, 0.35, 0.9);
                for (int i = 0; i < n; i++) buf[i] *= 0.8 + 0.2 * Math.Sin(2 * Math.PI * 9 * i / Rate); // o ronco que treme
                break;
            case "impacto":
                NoiseBurst(buf, rng, 0, 1500, 10000, 0.0003, 0.008, 0.7);
                Thump(buf, 0, 150, 50, 0.07, 1.0);
                NoiseBurst(buf, rng, 0.002, 100, 1200, 0.002, 0.05, 0.4);
                break;
            case "trovao":
                // o estalo (o ar rasgando perto), depois o ronco grave que rola em ondas e cai devagar
                NoiseBurst(buf, rng, 0, 1200, 9000, 0.0008, 0.05, 0.55);
                NoiseBurst(buf, rng, 0.03, 25, 300, 0.08, 1.4, 1.0);
                NoiseBurst(buf, rng, 0.35, 40, 500, 0.05, 0.9, 0.6);
                Thump(buf, 0.02, 60, 28, 0.6, 0.7);
                for (int i = 0; i < n; i++) buf[i] *= 0.7 + 0.3 * Math.Sin(2 * Math.PI * 3.3 * i / Rate) * Math.Sin(2 * Math.PI * 1.1 * i / Rate); // o rolar
                break;
            case "cansaco":
                // 10/11/2026: o ofego (o ar que entra e sai pela boca): o puxar é mais curto e agudo, o soltar mais longo e
                // grave; 3 ciclos, cada um um pouco mais lento e mais fraco (quem para de correr vai recuperando)
                {
                    double t = 0, ciclo = 0.42, forca = 1.0;
                    for (int k = 0; k < 3; k++)
                    {
                        NoiseBurst(buf, rng, t, 900, 4200, 0.03, 0.09, 0.55 * forca);
                        NoiseBurst(buf, rng, t + ciclo * 0.38, 350, 2200, 0.04, 0.16, 0.75 * forca);
                        t += ciclo;
                        ciclo *= 1.18;
                        forca *= 0.82;
                    }
                }
                break;
            case "coracao":
                // o tum-tum: dois baques graves e abafados (o segundo mais fraco), sem estalo no começo
                Thump(buf, 0.0, 70, 42, 0.07, 1.0);
                Thump(buf, 0.24, 62, 38, 0.06, 0.65);
                NoiseBurst(buf, rng, 0.0, 30, 160, 0.01, 0.05, 0.25);
                NoiseBurst(buf, rng, 0.24, 30, 160, 0.01, 0.04, 0.15);
                break;
            case "armario":
                // o rangido (um tom que treme e sobe) e a batida oca da porta fechando
                Sweep(buf, 0.0, 0.32, 380, 520, 0.2, 0.25);
                for (int i = 0; i < (int)(0.32 * Rate) && i < n; i++) buf[i] *= 0.5 + 0.5 * Math.Sin(2 * Math.PI * 31 * i / Rate);
                Thump(buf, 0.36, 140, 80, 0.06, 0.9);
                NoiseBurst(buf, rng, 0.36, 200, 2200, 0.001, 0.04, 0.45);
                break;
            case "engatilhar":
                // o ferrolho: o deslizar (ruído agudo que cresce) e o estalo seco de travar
                NoiseBurst(buf, rng, 0.0, 1800, 5000, 0.04, 0.03, 0.35);
                NoiseBurst(buf, rng, 0.11, 3000, 9000, 0.0005, 0.012, 0.8);
                Tone(buf, 0.11, 0.04, 2600, 0.01, 0.3);
                Thump(buf, 0.12, 300, 180, 0.02, 0.25);
                break;
            case "lanterna":
                // o botão de metal: o estalo agudo de apertar e um mais fraco de soltar
                NoiseBurst(buf, rng, 0.0, 2500, 8000, 0.0005, 0.012, 0.7);
                Tone(buf, 0.0, 0.03, 3200, 0.008, 0.35);
                NoiseBurst(buf, rng, 0.055, 2000, 6000, 0.0005, 0.01, 0.35);
                break;
            case "laser":
                Sweep(buf, 0, 0.33, 2400, 300, 0.12, 0.55);
                for (int i = 0; i < n; i++) buf[i] *= 0.6 + 0.4 * Math.Sin(2 * Math.PI * 45 * i / Rate);
                break;
            case "espirro": // o tum fundo + o respingo largo + as gotas que voltam (pingos em tons diferentes)
                Thump(buf, 0, 70, 35, 0.06, 0.8);
                NoiseBurst(buf, rng, 0, 300, 6000, 0.006, 0.18, 1.0);
                NoiseBurst(buf, rng, 0.08, 1500, 9000, 0.01, 0.25, 0.35);
                Tone(buf, 0.30, 0.07, 1250, 0.02, 0.16);
                Tone(buf, 0.42, 0.07, 980, 0.02, 0.12);
                Tone(buf, 0.55, 0.07, 1420, 0.02, 0.10);
                Tone(buf, 0.70, 0.06, 1100, 0.02, 0.07);
                break;
            case "bolhas": // cada bolha é um seno curto cuja frequência sobe (a bolha que cresce subindo)
                for (int b = 0; b < 9; b++)
                {
                    double t0 = 0.04 + b * 0.1 + (rng.Next() * 0.03);
                    double f0 = 380 + 160 * (rng.Next() + 1);
                    int s0 = (int)(t0 * Rate), dur = (int)(0.05 * Rate);
                    double fase = 0;
                    for (int i = s0; i < Math.Min(n, s0 + dur); i++)
                    {
                        double t = (i - s0) / (double)Rate;
                        fase += 2 * Math.PI * f0 * (1 + 6 * t) / Rate;
                        buf[i] += 0.5 * (1 - b * 0.06) * Math.Exp(-t / 0.015) * Math.Sin(fase);
                    }
                }
                break;
            default:
                Terrain(buf, rng, presetId);
                break;
        }
        // satura de leve (tanh) e ajusta o pico para −1 dBFS; fim suave (5 ms) para não estalar
        double peak = 0;
        for (int i = 0; i < n; i++)
        {
            buf[i] = Math.Tanh(buf[i] * 1.3);
            peak = Math.Max(peak, Math.Abs(buf[i]));
        }
        int fade = Math.Min(n, Rate / 200);
        var pcm = new short[n];
        double gain = peak > 0 ? 29204.0 / peak : 0;
        for (int i = 0; i < n; i++)
        {
            double v = buf[i] * gain;
            if (i >= n - fade) v *= (double)(n - 1 - i) / fade; // o último vale 0: sem estalo
            pcm[i] = (short)Math.Clamp(Math.Round(v), short.MinValue, short.MaxValue);
        }
        return pcm;
    }

    /// <summary>Passos por terreno: "passo_&lt;terreno&gt;" (andar) e "corrida_&lt;terreno&gt;" (correr: mais forte e seco).</summary>
    private static void Terrain(double[] buf, Noise rng, string id)
    {
        bool run = id.StartsWith("corrida_", StringComparison.Ordinal);
        string t = id[(id.IndexOf('_', StringComparison.Ordinal) + 1)..];
        double k = run ? 1.25 : 1.0; // corrida: mais forte
        switch (t)
        {
            case "madeira": // batida oca: tum + "toc" de tábua e um rangido curto
                Thump(buf, 0, 190 * k, 120, 0.03, 0.7);
                Thump(buf, 0, 420, 360, 0.012, 0.45 * k);
                NoiseBurst(buf, rng, 0.002, 900, 4000, 0.001, 0.012, 0.25 * k);
                break;
            case "pedra": // tum seco + raspado claro
                Thump(buf, 0, 120 * k, 60, 0.022, 0.75);
                NoiseBurst(buf, rng, 0, 600, 7000, 0.001, 0.016 / k, 0.55 * k);
                break;
            case "terra": // tum abafado + chiado grave e longo (lama)
                Thump(buf, 0, 85 * k, 45, 0.045, 0.85);
                NoiseBurst(buf, rng, 0.004, 90, 800, 0.006, 0.06, 0.55 * k);
                NoiseBurst(buf, rng, 0.05, 200, 1200, 0.004, 0.03, 0.2 * k); // a sola descolando da lama
                break;
            case "molhado": // batida fraca + respingo agudo + pingo
                Thump(buf, 0, 110, 60, 0.02, 0.45);
                NoiseBurst(buf, rng, 0, 1500, 9000, 0.002, 0.045 * k, 0.75 * k);
                Tone(buf, 0.06, 0.05, 1900, 0.015, 0.15);
                break;
            case "grama": // farfalhar: ruído agudo que treme
                Thump(buf, 0, 100, 55, 0.02, 0.35);
                NoiseBurst(buf, rng, 0, 2000, 9500, 0.006, 0.05 * k, 0.75 * k);
                for (int i = 0; i < buf.Length; i++) buf[i] *= 0.7 + 0.3 * Math.Sin(2 * Math.PI * 35 * i / Rate);
                break;
            case "metal": // clangue: parciais desafinadas que ressoam
                NoiseBurst(buf, rng, 0, 1200, 9000, 0.0005, 0.006, 0.5 * k);
                Tone(buf, 0, 0.2, 523, 0.06, 0.35 * k);
                Tone(buf, 0, 0.2, 1348, 0.04, 0.25 * k);
                Tone(buf, 0, 0.2, 2311, 0.025, 0.15 * k);
                break;
            case "carpete": // tum macio, quase sem raspado
                Thump(buf, 0, 95 * k, 60, 0.02, 0.6);
                NoiseBurst(buf, rng, 0, 200, 1200, 0.003, 0.012, 0.18 * k);
                break;
            case "agua": // respingo grande + bolhas
                Thump(buf, 0, 75, 40, 0.035, 0.5);
                NoiseBurst(buf, rng, 0, 500, 7000, 0.004, 0.09 * k, 0.9 * k);
                Tone(buf, 0.09, 0.06, 820, 0.02, 0.18);
                Tone(buf, 0.15, 0.06, 1040, 0.02, 0.12);
                break;
            default:
                throw new ArgumentException($"Terreno desconhecido: {t}", nameof(id));
        }
    }

    private static uint Seed(string s)
    {
        uint h = 2166136261;
        foreach (char c in s) h = (h ^ c) * 16777619;
        return h | 1;
    }

    /// <summary>Ruído branco repetível (xorshift32).</summary>
    private sealed class Noise(uint state)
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

    /// <summary>"Tum": seno cuja frequência desce de f0 a f1 enquanto o volume cai (constante de tempo tau).</summary>
    private static void Thump(double[] buf, double start, double f0, double f1, double tau, double amp)
    {
        int s0 = (int)(start * Rate);
        double phase = 0;
        for (int i = s0; i < buf.Length; i++)
        {
            double t = (i - s0) / (double)Rate;
            double f = f1 + (f0 - f1) * Math.Exp(-t / (tau * 1.5));
            phase += 2 * Math.PI * f / Rate;
            buf[i] += amp * Math.Exp(-t / tau) * Math.Sin(phase);
        }
    }

    /// <summary>Ruído passado por passa-altas e passa-baixas de um polo (banda lo..hi Hz), com ataque e queda.</summary>
    private static void NoiseBurst(double[] buf, Noise rng, double start, double lo, double hi, double attack, double tau, double amp)
    {
        int s0 = (int)(start * Rate);
        double aHp = Math.Exp(-2 * Math.PI * lo / Rate), aLp = Math.Exp(-2 * Math.PI * hi / Rate);
        double hpPrevIn = 0, hpPrevOut = 0, lp = 0;
        for (int i = s0; i < buf.Length; i++)
        {
            double t = (i - s0) / (double)Rate;
            double x = rng.Next();
            double hp = aHp * (hpPrevOut + x - hpPrevIn);
            hpPrevIn = x;
            hpPrevOut = hp;
            lp = (1 - aLp) * hp + aLp * lp;
            double env = (t < attack ? t / attack : 1) * Math.Exp(-Math.Max(0, t - attack) / tau);
            buf[i] += amp * env * lp * 2.5;
        }
    }

    /// <summary>Tom de f0 a f1 Hz (a frequência anda em escala exponencial) de start a start+len, com queda tau.</summary>
    private static void Sweep(double[] buf, double start, double len, double f0, double f1, double tau, double amp)
    {
        int s0 = (int)(start * Rate), s1 = Math.Min(buf.Length, (int)((start + len) * Rate));
        double phase = 0;
        for (int i = s0; i < s1; i++)
        {
            double t = (i - s0) / (double)Rate, u = t / len;
            double f = f0 * Math.Pow(f1 / f0, u);
            phase += 2 * Math.PI * f / Rate;
            double env = Math.Min(1, t / 0.003) * Math.Exp(-t / tau) * Math.Min(1, (s1 - i) / (Rate * 0.004));
            buf[i] += amp * env * (Math.Sin(phase) + 0.3 * Math.Sign(Math.Sin(phase)) * 0.5);
        }
    }

    /// <summary>Nota (seno + 2ª harmônica fraca) de start a start+len segundos, com queda tau.</summary>
    private static void Tone(double[] buf, double start, double len, double f, double tau, double amp)
    {
        int s0 = (int)(start * Rate), s1 = Math.Min(buf.Length, (int)((start + len) * Rate));
        for (int i = s0; i < s1; i++)
        {
            double t = (i - s0) / (double)Rate;
            double env = Math.Min(1, t / 0.003) * Math.Exp(-t / tau) * Math.Min(1, (s1 - i) / (Rate * 0.004));
            buf[i] += amp * env * (Math.Sin(2 * Math.PI * f * t) + 0.25 * Math.Sin(4 * Math.PI * f * t));
        }
    }
}
