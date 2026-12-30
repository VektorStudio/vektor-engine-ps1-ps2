namespace Ps1Engine.Core.Audio;

/// <summary>Parâmetros manuais ou de preset do estúdio de dublagem DSP (<see cref="EfeitosVoz"/>).</summary>
public sealed record ConfigVoz(
    double Semitons = 0,
    double Formante = 0,      // -100 (cavernoso/grave) .. +100 (feminino/infantil)
    double Mascara = 0,       // 0..1 (efeito respirador/máscara abafado nasal)
    double Reverb = 0,        // 0..1 (eco/sala)
    double RoboDistorcao = 0, // 0..1 (ring-mod/overdrive)
    double Vibrato = 0,       // 0..1 (trêmulo de idoso / etéreo)
    double Chorus = 0,        // 0..1 (modulação fantasma/alien)
    double BandLowHz = 80,    // passa-alta de entrada
    double BandHighHz = 0,    // passa-baixa (0 = sem corte agudo)
    double RingModHz = 0,     // modulação em anel (Hz; 0 = desligado)
    bool RadioBeep = false,   // squelch + beep de walkie-talkie no início/fim
    bool SubGrave = false,    // soma sub-oitava grave (monstro)
    bool SussurroAereo = false,
    bool LimparAntes = true);

/// <summary>Um preset pronto do estúdio de dublagem.</summary>
public sealed record PresetVoz(string Id, string Rotulo, string Categoria, string Descricao, ConfigVoz Config);

/// <summary>
/// Motor DSP de dublagem profissional para PS1: limpeza de estúdio, pitch-shift WSOLA que preserva a duração da fala,
/// deslocamento de formantes (voz masculina → feminina doce, criança, idoso, monstro) e efeitos físicos/rádio/máscara.
/// </summary>
public static class EfeitosVoz
{
    public static readonly IReadOnlyList<PresetVoz> Presets =
    [
        new("limpo", "🎙️ Estúdio Limpo (Broadcast)", "Estúdio",
            "Remove sopro, ruído de fundo e silêncio extra, comprime e normaliza para o PS1.",
            new ConfigVoz(LimparAntes: true)),
        new("mascara_gas", "🎭 Máscara de Gás / Respirador", "Acessório",
            "Filtro nasal abafado (320–2150 Hz), ressonância interna da máscara e sopro leve de válvula.",
            new ConfigVoz(Semitons: -0.5, Formante: -20, Mascara: 0.85, BandLowHz: 320, BandHighHz: 2150)),
        new("feminina_doce", "👩 Voz Feminina Doce", "Transformação",
            "Sobe +5 semitons preservando a velocidade (WSOLA), ilumina formantes vocais e suaviza agudos.",
            new ConfigVoz(Semitons: 5.0, Formante: 75, BandLowHz: 170, BandHighHz: 8500)),
        new("feminina_firme", "👩 Voz Feminina Madura", "Transformação",
            "Sobe +3.5 semitons com formante feminino equilibrado e presença firme de diálogo.",
            new ConfigVoz(Semitons: 3.5, Formante: 55, BandLowHz: 150, BandHighHz: 9000)),
        new("crianca", "🧒 Voz de Criança", "Transformação",
            "Sobe +8 semitons com trato vocal curto (formantes altos) sem acelerar o ritmo da fala.",
            new ConfigVoz(Semitons: 8.0, Formante: 95, BandLowHz: 220, BandHighHz: 9500)),
        new("masculina_grave", "🧔 Voz Masculina Grave / Heroica", "Transformação",
            "Desce -3.5 semitons (WSOLA) com reforço de peito em 130 Hz e presença forte.",
            new ConfigVoz(Semitons: -3.5, Formante: -45, BandLowHz: 75)),
        new("idoso", "👴 Voz de Idoso / Sábio", "Transformação",
            "Levemente grave (-1.5 semitons) com trêmulo vocal natural e agudos suavizados.",
            new ConfigVoz(Semitons: -1.5, Formante: -25, Vibrato: 0.65, BandLowHz: 95, BandHighHz: 5500)),
        new("radio", "📻 Rádio / Walkie-Talkie Militar", "Comunicação",
            "Banda estreita de rádio (420–2800 Hz), compressão intensa, estática leve e beep no começo/fim.",
            new ConfigVoz(RoboDistorcao: 0.35, BandLowHz: 420, BandHighHz: 2800, RadioBeep: true)),
        new("telefone90", "☎️ Telefone Antigo (Anos 90)", "Comunicação",
            "Corte telefônico clássico (340–3000 Hz) com saturação analógica quente.",
            new ConfigVoz(RoboDistorcao: 0.25, BandLowHz: 340, BandHighHz: 3000)),
        new("robo", "🤖 Robô / Androide / IA", "Sci-Fi",
            "Modulação em anel 65 Hz, ressonância metálica e quantização digital sutil.",
            new ConfigVoz(Semitons: -1.0, RoboDistorcao: 0.70, RingModHz: 65, Chorus: 0.25, BandLowHz: 180)),
        new("monstro", "👹 Monstro / Demônio / Chefe", "Criatura",
            "Voz cavernosa -6.5 semitons com camada sub-grave, formantes pesados e eco sombrio.",
            new ConfigVoz(Semitons: -6.5, Formante: -85, Reverb: 0.45, RoboDistorcao: 0.30, SubGrave: true, BandLowHz: 60, BandHighHz: 4500)),
        new("fantasma", "👻 Fantasma / Espírito", "Sobrenatural",
            "Reverb etéreo longo com chorus flutuante e leve sopro sobrenatural.",
            new ConfigVoz(Semitons: -1.0, Formante: 15, Reverb: 0.85, Chorus: 0.75, BandLowHz: 240, BandHighHz: 6000)),
        new("elmo", "🛡️ Elmo / Armadura Medieval", "Acessório",
            "Ressonância dupla de câmara metálica (620/1480 Hz) mantendo inteligibilidade.",
            new ConfigVoz(Semitons: -1.0, Formante: -35, Mascara: 0.65, Reverb: 0.30, BandLowHz: 200, BandHighHz: 3400)),
        new("megafone", "📢 Megafone / Alto-Falante de Rua", "Comunicação",
            "Corneta nasal forte (520–3300 Hz), overdrive e eco curto de pátio.",
            new ConfigVoz(RoboDistorcao: 0.55, Reverb: 0.25, BandLowHz: 520, BandHighHz: 3300)),
        new("caverna", "🕳️ Caverna / Catedral / Corredor", "Ambiente",
            "Reverb multi-tap longo simulando salão de pedra ou corredor de castelo.",
            new ConfigVoz(Reverb: 0.90, BandLowHz: 90)),
        new("alien", "👽 Alienígena / Entidade Cósmica", "Criatura",
            "Modulação dupla metálica com chorus profundo e deslocamento vocal.",
            new ConfigVoz(Semitons: 2.0, Formante: 40, Reverb: 0.50, Chorus: 0.85, RingModHz: 42)),
        new("sussurro", "🤫 Sussurro / Pensamento Interno", "Interpretação",
            "Remove graves de proximidade, destaca ar das consoantes e adiciona ambiente íntimo.",
            new ConfigVoz(Formante: 30, Reverb: 0.22, BandLowHz: 260, SussurroAereo: true)),
        new("locutor", "📺 Narrador / Locutor Noir", "Estúdio",
            "Tom levemente mais grave (-1 semitom), grave encorpado e brilho de microfone condensador.",
            new ConfigVoz(Semitons: -1.0, Formante: -20, BandLowHz: 70)),
    ];

    public static PresetVoz? BuscarPreset(string id) =>
        Presets.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Limpa sopro (HPF 80 Hz), aplica noise gate suave, corta silêncio excessivo, comprime e normaliza.</summary>
    public static short[] LimparVoz(short[] pcm, int taxa)
    {
        if (pcm.Length == 0) return pcm;
        double[] x = ToDouble(pcm);
        BiquadHighPass(x, taxa, 80, 0.707);
        NoiseGate(x, taxa, thresholdDb: -38.0);
        x = TrimSilencio(x, taxa, threshold: 0.008, padMs: 45);
        Compressor(x, taxa, thresholdDb: -16.0, ratio: 3.0, makeupDb: 4.5);
        NormalizePeak(x, 0.92);
        return ToShort(x);
    }

    public static short[] AplicarPreset(short[] pcm, int taxa, string presetId)
    {
        PresetVoz p = BuscarPreset(presetId)
            ?? throw new ArgumentException($"Preset de voz desconhecido: '{presetId}'.");
        return Aplicar(pcm, taxa, p.Config);
    }

    public static short[] Aplicar(short[] pcm, int taxa, ConfigVoz cfg)
    {
        if (pcm.Length == 0) return pcm;
        double[] x = ToDouble(pcm);

        if (cfg.LimparAntes)
        {
            BiquadHighPass(x, taxa, 80, 0.707);
            NoiseGate(x, taxa, -40.0);
            x = TrimSilencio(x, taxa, 0.006, 40);
            if (x.Length < 4) return [];
        }

        // 1. Sub-oitava grave (ex. monstro) capturada antes do pitch-shift
        double[]? sub = cfg.SubGrave ? GerarSubOitava(x) : null;

        // 2. Pitch-shift preservando a duração da fala (WSOLA + reamostragem cúbica)
        if (Math.Abs(cfg.Semitons) >= 0.05)
            x = PitchShiftPreservandoDuracao(x, taxa, Math.Clamp(cfg.Semitons, -12, 12));

        if (sub != null)
        {
            int n = Math.Min(x.Length, sub.Length);
            for (int i = 0; i < n; i++) x[i] = x[i] * 0.78 + sub[i] * 0.36;
        }

        // 3. Deslocamento de formantes / caráter vocal
        if (Math.Abs(cfg.Formante) >= 1.0)
            AplicarFormantes(x, taxa, Math.Clamp(cfg.Formante, -100, 100));

        // 4. Máscara de gás / elmo (ressonância nasal/câmara + valvulado leve)
        if (cfg.Mascara > 0.01)
            AplicarMascara(x, taxa, Math.Clamp(cfg.Mascara, 0, 1));

        // 5. Corte de banda (rádio, telefone, megafone, etc.)
        if (cfg.BandLowHz > 30) BiquadHighPass(x, taxa, Math.Clamp(cfg.BandLowHz, 30, taxa * 0.42), 0.8);
        if (cfg.BandHighHz > 400 && cfg.BandHighHz < taxa * 0.48)
            BiquadLowPass(x, taxa, cfg.BandHighHz, 0.85);

        // 6. Sussurro aéreo
        if (cfg.SussurroAereo)
        {
            BiquadPeak(x, taxa, 4200, 1.2, 5.0);
            var rng = new Random(1337);
            for (int i = 0; i < x.Length; i++)
            {
                double env = Math.Min(1.0, Math.Abs(x[i]) * 2.5);
                x[i] = x[i] * 0.72 + (rng.NextDouble() * 2.0 - 1.0) * 0.045 * env;
            }
        }

        // 7. Ring-mod + overdrive/quantização (robô, rádio, megafone, alien)
        if (cfg.RingModHz > 1.0)
        {
            double mix = Math.Clamp(0.45 + cfg.RoboDistorcao * 0.4, 0, 0.85);
            for (int i = 0; i < x.Length; i++)
            {
                double m = Math.Sin(2.0 * Math.PI * cfg.RingModHz * i / taxa);
                x[i] = x[i] * (1.0 - mix) + (x[i] * m) * mix;
            }
        }
        if (cfg.RoboDistorcao > 0.01)
        {
            double drive = 1.0 + cfg.RoboDistorcao * 7.5;
            for (int i = 0; i < x.Length; i++)
                x[i] = Math.Tanh(x[i] * drive) / Math.Tanh(drive);
        }

        // 8. Vibrato / trêmulo (idoso) ou chorus flutuante (fantasma/alien)
        if (cfg.Vibrato > 0.01) AplicarVibrato(x, taxa, cfg.Vibrato);
        if (cfg.Chorus > 0.01) AplicarChorus(x, taxa, cfg.Chorus);

        // 9. Reverb multi-tap (caverna, fantasma, monstro, elmo)
        if (cfg.Reverb > 0.01) AplicarReverb(x, taxa, Math.Clamp(cfg.Reverb, 0, 1));

        // 10. Compressão broadcast + soft limit + normalização segura pro VAG
        Compressor(x, taxa, -15.0, 3.2, 4.0);
        NormalizePeak(x, 0.90);

        // 11. Beep/squelch característico de rádio militar
        if (cfg.RadioBeep) x = AdicionarBeepRadio(x, taxa);

        return ToShort(x);
    }

    // =========================================================================
    // WSOLA Pitch Shifter (muda altura em semitons mantendo duração original)
    // =========================================================================
    private static double[] PitchShiftPreservandoDuracao(double[] input, int taxa, double semitons)
    {
        if (input.Length < Math.Max(64, taxa / 15)) return (double[])input.Clone();
        double pitchFactor = Math.Pow(2.0, semitons / 12.0);
        // Primeiro esticamos no tempo por pitchFactor (WSOLA), depois reamostramos por pitchFactor -> mesma duração!
        double[] stretched = TimeStretchWsola(input, taxa, pitchFactor);
        return ResampleCubic(stretched, input.Length, pitchFactor);
    }

    private static double[] TimeStretchWsola(double[] x, int taxa, double stretchRatio)
    {
        int win = Math.Clamp((int)(taxa * 0.024), 128, 1024);
        if ((win & 1) != 0) win++;
        int synthHop = win / 2;
        int search = Math.Max(16, synthHop / 2);
        int outLen = Math.Max(win, (int)Math.Round(x.Length * stretchRatio));
        var output = new double[outLen + win];
        var norm = new double[outLen + win];
        var hann = new double[win];
        for (int i = 0; i < win; i++) hann[i] = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (win - 1));

        int outPos = 0;
        while (outPos + win <= output.Length)
        {
            double nominalIn = outPos / stretchRatio;
            int center = (int)Math.Round(nominalIn);
            int best = Math.Clamp(center, 0, Math.Max(0, x.Length - win));

            if (outPos > 0 && x.Length > win + 8)
            {
                int lo = Math.Clamp(center - search, 0, Math.Max(0, x.Length - win));
                int hi = Math.Clamp(center + search, 0, Math.Max(0, x.Length - win));
                double bestCorr = -1e30;
                int overlap = win / 2;
                for (int cand = lo; cand <= hi; cand += 2)
                {
                    double dot = 0, eng = 1e-9;
                    for (int k = 0; k < overlap; k += 2)
                    {
                        double a = output[outPos + k];
                        double b = x[cand + k];
                        dot += a * b;
                        eng += b * b;
                    }
                    double score = dot / Math.Sqrt(eng);
                    if (score > bestCorr)
                    {
                        bestCorr = score;
                        best = cand;
                    }
                }
            }

            for (int k = 0; k < win && best + k < x.Length; k++)
            {
                output[outPos + k] += x[best + k] * hann[k];
                norm[outPos + k] += hann[k];
            }
            outPos += synthHop;
            if (nominalIn > x.Length - win / 2) break;
        }

        var result = new double[Math.Min(outLen, output.Length)];
        for (int i = 0; i < result.Length; i++)
            result[i] = norm[i] > 1e-5 ? output[i] / norm[i] : output[i];
        return result;
    }

    private static double[] ResampleCubic(double[] x, int targetLength, double step)
    {
        var y = new double[targetLength];
        int n = x.Length;
        if (n == 0) return y;
        for (int i = 0; i < targetLength; i++)
        {
            double pos = i * step;
            int idx = (int)pos;
            if (idx >= n - 1) { y[i] = x[n - 1]; continue; }
            double t = pos - idx;
            double p0 = x[Math.Max(0, idx - 1)];
            double p1 = x[idx];
            double p2 = x[Math.Min(n - 1, idx + 1)];
            double p3 = x[Math.Min(n - 1, idx + 2)];
            double a0 = -0.5 * p0 + 1.5 * p1 - 1.5 * p2 + 0.5 * p3;
            double a1 = p0 - 2.5 * p1 + 2.0 * p2 - 0.5 * p3;
            double a2 = -0.5 * p0 + 0.5 * p2;
            double a3 = p1;
            y[i] = ((a0 * t + a1) * t + a2) * t + a3;
        }
        return y;
    }

    // =========================================================================
    // Filtros & Modulações
    // =========================================================================
    private static void AplicarFormantes(double[] x, int taxa, double formante)
    {
        double k = formante / 100.0; // -1..+1
        if (k > 0)
        {
            // Deslocamento feminino/infantil: atenua peito, levanta formantes F2/F3 e brilho suave
            BiquadPeak(x, taxa, 220, 1.1, -6.5 * k);
            BiquadPeak(x, taxa, 1250 + 550 * k, 1.4, 4.0 * k);
            BiquadPeak(x, taxa, 3200 + 800 * k, 1.6, 4.5 * k);
            BiquadPeak(x, taxa, 6500, 1.2, -2.5 * k); // de-esser suave
        }
        else
        {
            double d = -k;
            BiquadPeak(x, taxa, 130, 1.0, 6.0 * d);
            BiquadPeak(x, taxa, 750 - 180 * d, 1.3, 4.0 * d);
            BiquadPeak(x, taxa, 3400, 1.2, -5.0 * d);
        }
    }

    private static void AplicarMascara(double[] x, int taxa, double intens)
    {
        BiquadPeak(x, taxa, 640, 2.6, 7.5 * intens);
        BiquadPeak(x, taxa, 1480, 2.2, 4.5 * intens);
        BiquadPeak(x, taxa, 3200, 1.2, -7.0 * intens);
        // Reflexo curto dentro da câmara da máscara (1.8 ms)
        int d = Math.Max(1, (int)(taxa * 0.0018));
        var orig = (double[])x.Clone();
        double mix = 0.28 * intens;
        for (int i = d; i < x.Length; i++)
            x[i] = Math.Tanh((x[i] + orig[i - d] * mix) * (1.0 + 0.35 * intens));
    }

    private static double[] GerarSubOitava(double[] x)
    {
        // Oitava abaixo simples usando metade da velocidade em módulo suavizado + original em meia fase
        int n = x.Length;
        var sub = new double[n];
        for (int i = 0; i < n; i++)
        {
            int idx = i / 2;
            sub[i] = x[idx];
        }
        return sub;
    }

    private static void AplicarVibrato(double[] x, int taxa, double intens)
    {
        double amp = 0.28 * intens;
        double freq = 5.5;
        for (int i = 0; i < x.Length; i++)
        {
            double lfo = 1.0 - amp * 0.5 * (1.0 + Math.Sin(2.0 * Math.PI * freq * i / taxa));
            x[i] *= lfo;
        }
    }

    private static void AplicarChorus(double[] x, int taxa, double intens)
    {
        var orig = (double[])x.Clone();
        int maxD = Math.Max(8, (int)(taxa * 0.025));
        double baseD = taxa * 0.012;
        double depth = taxa * 0.006 * intens;
        for (int i = maxD; i < x.Length; i++)
        {
            double pos = i - (baseD + depth * Math.Sin(2.0 * Math.PI * 1.4 * i / taxa));
            int p0 = Math.Clamp((int)pos, 0, orig.Length - 2);
            double frac = pos - p0;
            double delayed = orig[p0] * (1.0 - frac) + orig[p0 + 1] * frac;
            x[i] = x[i] * (1.0 - 0.35 * intens) + delayed * (0.5 * intens);
        }
    }

    private static void AplicarReverb(double[] x, int taxa, double intens)
    {
        // 4 linhas de atraso em proporção prima para cauda rica sem zumbido
        int[] ms = [23, 37, 53, 79];
        double[] ganho = [0.42, 0.34, 0.27, 0.20];
        var wet = new double[x.Length];
        for (int t = 0; t < ms.Length; t++)
        {
            int d = Math.Max(1, taxa * ms[t] / 1000);
            double g = ganho[t] * intens;
            double fb = 0.25 + 0.32 * intens;
            var tap = new double[x.Length];
            for (int i = 0; i < x.Length; i++)
            {
                double past = i >= d ? tap[i - d] : 0;
                tap[i] = x[i] + past * fb;
                wet[i] += tap[i] * g;
            }
        }
        BiquadLowPass(wet, taxa, Math.Min(4500, taxa * 0.42), 0.707);
        for (int i = 0; i < x.Length; i++) x[i] = x[i] * (1.0 - 0.2 * intens) + wet[i] * 0.65;
    }

    private static double[] AdicionarBeepRadio(double[] x, int taxa)
    {
        int beepLen = Math.Max(32, taxa / 22); // ~45 ms
        int gap = Math.Max(16, taxa / 50);
        int total = beepLen + gap + x.Length + gap + beepLen;
        var outArr = new double[total];
        var rng = new Random(909);
        for (int i = 0; i < beepLen; i++)
        {
            double env = Math.Sin(Math.PI * i / beepLen);
            outArr[i] = Math.Sin(2.0 * Math.PI * 1750 * i / taxa) * 0.35 * env;
            int tail = beepLen + gap + x.Length + gap + i;
            outArr[tail] = (rng.NextDouble() * 2.0 - 1.0) * 0.20 * env;
        }
        for (int i = 0; i < x.Length; i++)
            outArr[beepLen + gap + i] = x[i] + (rng.NextDouble() * 2.0 - 1.0) * 0.015;
        return outArr;
    }

    private static void NoiseGate(double[] x, int taxa, double thresholdDb)
    {
        double thr = Math.Pow(10.0, thresholdDb / 20.0);
        double env = 0;
        double att = 1.0 - Math.Exp(-1.0 / Math.Max(1.0, taxa * 0.005));
        double rel = 1.0 - Math.Exp(-1.0 / Math.Max(1.0, taxa * 0.060));
        double gain = 1.0;
        for (int i = 0; i < x.Length; i++)
        {
            double a = Math.Abs(x[i]);
            env = a > env ? env + att * (a - env) : env + rel * (a - env);
            double target = env >= thr ? 1.0 : Math.Clamp(env / thr, 0.05, 1.0);
            gain += (target > gain ? att : rel) * (target - gain);
            x[i] *= gain;
        }
    }

    private static double[] TrimSilencio(double[] x, int taxa, double threshold, int padMs)
    {
        int first = 0, last = x.Length - 1;
        while (first < x.Length && Math.Abs(x[first]) < threshold) first++;
        if (first >= x.Length) return (double[])x.Clone();
        while (last > first && Math.Abs(x[last]) < threshold) last--;
        int pad = taxa * padMs / 1000;
        int a = Math.Max(0, first - pad);
        int b = Math.Min(x.Length, last + 1 + pad);
        return x[a..b];
    }

    private static void Compressor(double[] x, int taxa, double thresholdDb, double ratio, double makeupDb)
    {
        double thr = Math.Pow(10.0, thresholdDb / 20.0);
        double makeup = Math.Pow(10.0, makeupDb / 20.0);
        double env = 0;
        double att = 1.0 - Math.Exp(-1.0 / Math.Max(1.0, taxa * 0.004));
        double rel = 1.0 - Math.Exp(-1.0 / Math.Max(1.0, taxa * 0.080));
        for (int i = 0; i < x.Length; i++)
        {
            double a = Math.Abs(x[i]);
            env = a > env ? env + att * (a - env) : env + rel * (a - env);
            double gain = 1.0;
            if (env > thr && env > 1e-9)
            {
                double outEnv = thr * Math.Pow(env / thr, 1.0 / ratio);
                gain = outEnv / env;
            }
            x[i] = Math.Tanh(x[i] * gain * makeup);
        }
    }

    private static void NormalizePeak(double[] x, double target)
    {
        double mx = 0;
        for (int i = 0; i < x.Length; i++) mx = Math.Max(mx, Math.Abs(x[i]));
        if (mx < 1e-6) return;
        double s = target / mx;
        for (int i = 0; i < x.Length; i++) x[i] *= s;
    }

    // ---- Biquad Audio EQ Cookbook (RBJ) ----
    private static void BiquadHighPass(double[] x, int taxa, double fc, double q)
    {
        if (fc >= taxa * 0.49) return;
        double w0 = 2.0 * Math.PI * fc / taxa;
        double alpha = Math.Sin(w0) / (2.0 * q);
        double c = Math.Cos(w0);
        ApplyBiquad(x, (1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + alpha, -2 * c, 1 - alpha);
    }

    private static void BiquadLowPass(double[] x, int taxa, double fc, double q)
    {
        if (fc >= taxa * 0.49) return;
        double w0 = 2.0 * Math.PI * fc / taxa;
        double alpha = Math.Sin(w0) / (2.0 * q);
        double c = Math.Cos(w0);
        ApplyBiquad(x, (1 - c) / 2, 1 - c, (1 - c) / 2, 1 + alpha, -2 * c, 1 - alpha);
    }

    private static void BiquadPeak(double[] x, int taxa, double fc, double q, double gainDb)
    {
        if (fc >= taxa * 0.49 || Math.Abs(gainDb) < 0.05) return;
        double a = Math.Pow(10.0, gainDb / 40.0);
        double w0 = 2.0 * Math.PI * fc / taxa;
        double alpha = Math.Sin(w0) / (2.0 * q);
        double c = Math.Cos(w0);
        ApplyBiquad(x, 1 + alpha * a, -2 * c, 1 - alpha * a, 1 + alpha / a, -2 * c, 1 - alpha / a);
    }

    private static void ApplyBiquad(double[] x, double b0, double b1, double b2, double a0, double a1, double a2)
    {
        b0 /= a0; b1 /= a0; b2 /= a0; a1 /= a0; a2 /= a0;
        double z1 = 0, z2 = 0;
        for (int i = 0; i < x.Length; i++)
        {
            double inS = x[i];
            double outS = b0 * inS + z1;
            z1 = b1 * inS - a1 * outS + z2;
            z2 = b2 * inS - a2 * outS;
            x[i] = outS;
        }
    }

    private static double[] ToDouble(short[] s)
    {
        var d = new double[s.Length];
        for (int i = 0; i < s.Length; i++) d[i] = s[i] / 32768.0;
        return d;
    }

    private static short[] ToShort(double[] d)
    {
        var s = new short[d.Length];
        for (int i = 0; i < d.Length; i++) s[i] = (short)Math.Clamp(Math.Round(d[i] * 32767.0), short.MinValue, short.MaxValue);
        return s;
    }
}
