using Ps1Engine.Core.Assets.Audio;

namespace Ps1Engine.Core.Audio;

/// <summary>
/// Bloco 3 (29/10): a voz retrô por fonema dos diálogos dos NPCs. Um banco de 16 fonemas, cada um com 84 amostras (3
/// blocos de 28 do ADPCM, 48 bytes: o banco inteiro tem 768 bytes de Sound RAM), feito aqui e tocado letra a letra pelo
/// jogo (voz.c), com o tom e o ataque do timbre de quem fala e a entonação da pontuação.
/// <para>
/// As vogais, as nasais, o L e o R são um período só da onda (o laço repete: o tom vem do registrador de pitch da SPU,
/// 84 amostras por ciclo); as fricativas são um pedaço de ruído em laço; as plosivas, um estalo curto que termina mudo.
/// A ordem é a do <c>VOZ_FN_*</c> do voz.h.
/// </para>
/// </summary>
public static class PhonemeVoice
{
    public const int Count = 16;
    public const int SamplesEach = 84;
    public const int BytesEach = SamplesEach / 28 * 16;

    /// <summary>O prefixo do sounds.json para o banco de fonemas (o espaço FONEMA).</summary>
    public const string Prefix = "fonemas:";

    /// <summary>A ordem no banco (a mesma do voz.h).</summary>
    public static readonly string[] Names = ["A", "E", "I", "O", "U", "M", "N", "S", "F", "X", "P", "T", "K", "L", "R", "B"];

    /// <summary>Os formantes de cada som vozeado (Hz, como se o tom fosse <see cref="RefHz"/>) e a largura de cada um.</summary>
    private static readonly Dictionary<string, (double F, double Bw, double Amp)[]> Formantes = new()
    {
        ["A"] = [(750, 160, 1.0), (1200, 200, 0.7), (2500, 300, 0.25)],
        ["E"] = [(480, 120, 1.0), (1900, 220, 0.6), (2600, 300, 0.25)],
        ["I"] = [(300, 90, 1.0), (2300, 250, 0.55), (3000, 300, 0.3)],
        ["O"] = [(500, 130, 1.0), (850, 160, 0.7), (2500, 300, 0.15)],
        ["U"] = [(320, 100, 1.0), (750, 150, 0.5), (2400, 300, 0.1)],
        ["M"] = [(250, 120, 1.0), (1100, 300, 0.12)],
        ["N"] = [(280, 120, 1.0), (1700, 300, 0.18), (2400, 300, 0.1)],
        ["L"] = [(380, 110, 1.0), (1250, 200, 0.45), (2700, 300, 0.2)],
        ["R"] = [(480, 140, 1.0), (1300, 220, 0.5), (1650, 250, 0.4)],
    };

    /// <summary>O tom de referência da forma de onda (84 amostras a 11025 Hz: um ciclo de 131 Hz).</summary>
    public const double RefHz = 11025.0 / SamplesEach;

    public static bool IsLooped(int k) => Names[k] is not ("P" or "T" or "K" or "B");

    /// <summary>As 84 amostras do fonema k.</summary>
    public static short[] Generate(int k)
    {
        string n = Names[k];
        var pcm = new double[SamplesEach];
        if (Formantes.TryGetValue(n, out var fs))
        {
            // a soma dos harmônicos (até 4 kHz), cada um com o peso do envelope dos formantes; fase fixa (o laço emenda)
            for (int h = 1; h * RefHz < 4000 && h < SamplesEach / 2; h++)
            {
                double f = h * RefHz, a = 0.08 / h;
                foreach (var (F, Bw, Amp) in fs) a += Amp * Math.Exp(-0.5 * Math.Pow((f - F) / Bw, 2));
                double fase = (h * 0.7) % (2 * Math.PI);
                for (int i = 0; i < SamplesEach; i++) pcm[i] += a * Math.Sin(2 * Math.PI * h * i / SamplesEach + fase);
            }
            if (n == "R")
            {
                // o R batido: o ciclo com um pequeno buraco no meio (a língua toca e solta)
                for (int i = SamplesEach / 2 - 6; i < SamplesEach / 2 + 6; i++) pcm[i] *= 0.35;
            }
        }
        else
        {
            var rnd = new Random(1000 + k);
            double[] ruido = new double[SamplesEach];
            for (int i = 0; i < SamplesEach; i++) ruido[i] = rnd.NextDouble() * 2 - 1;
            switch (n)
            {
                case "S": // chiado agudo: a diferença tira o grave
                    for (int i = 0; i < SamplesEach; i++) pcm[i] = ruido[i] - ruido[(i + SamplesEach - 1) % SamplesEach];
                    break;
                case "F": // sopro largo e fraco
                    for (int i = 0; i < SamplesEach; i++) pcm[i] = 0.5 * ruido[i];
                    break;
                case "X": // o "ch": o ruído no meio do espectro (média de 2, depois a diferença)
                    for (int i = 0; i < SamplesEach; i++)
                    {
                        double m0 = (ruido[i] + ruido[(i + 1) % SamplesEach]) * 0.5;
                        double m1 = (ruido[(i + SamplesEach - 1) % SamplesEach] + ruido[i]) * 0.5;
                        pcm[i] = (m0 - m1) * 1.4 + 0.3 * m0;
                    }
                    break;
                default: // as plosivas: o estalo que cai rápido; o B com o zumbido grave antes
                    double queda = n switch { "P" => 9.0, "T" => 12.0, "K" => 6.0, _ => 8.0 };
                    for (int i = 0; i < SamplesEach; i++)
                    {
                        double t = (double)i / SamplesEach;
                        double estalo = ruido[i] * Math.Exp(-queda * t);
                        if (n == "K") estalo = (ruido[i] + ruido[(i + 1) % SamplesEach]) * 0.6 * Math.Exp(-queda * t);
                        if (n == "B") estalo = 0.6 * Math.Sin(2 * Math.PI * i / SamplesEach) * (1 - t) + 0.5 * estalo;
                        pcm[i] = estalo;
                    }
                    // o fim em zero (sem o clique de cortar)
                    for (int i = 0; i < 8; i++) pcm[SamplesEach - 1 - i] *= i / 8.0;
                    break;
            }
        }
        double pico = pcm.Max(Math.Abs);
        double alvo = n is "F" ? 9000 : n is "S" or "X" ? 11000 : 16000;
        var r = new short[SamplesEach];
        for (int i = 0; i < SamplesEach; i++) r[i] = (short)Math.Round(pico > 0 ? pcm[i] / pico * alvo : 0);
        return r;
    }

    /// <summary>O tom de cada timbre (Hz), o tremor (unidades de pitch) e o volume (%) — os mesmos do voz.c.</summary>
    public static readonly (int Hz, int Treme, int Vol)[] Timbres = [(105, 0, 100), (205, 0, 95), (135, 40, 85), (62, 60, 110), (150, 0, 70)];

    private static readonly int[] DesvioVogal = [0, 16, 40, -16, -32];
    public const int PerguntaSobe = 320, PerguntaLetras = 6, PausaVirgulaMs = 160, PausaPontoMs = 320;

    /// <summary>
    /// O fonema da letra (o mesmo Voz_Fonema do voz.c): o índice no banco, -1 (silêncio) ou -2 (pausa da pontuação).
    /// </summary>
    public static int Fonema(char c, char prox)
    {
        c = char.ToLowerInvariant(c);
        prox = char.ToLowerInvariant(prox);
        bool frente = prox is 'e' or 'i' or 'é' or 'ê' or 'í';
        return c switch
        {
            'a' or 'á' or 'à' or 'â' or 'ã' or 'ä' => 0,
            'e' or 'é' or 'ê' or 'è' or 'ë' => 1,
            'i' or 'í' or 'ì' or 'î' or 'ï' or 'y' => 2,
            'o' or 'ó' or 'ô' or 'õ' or 'ò' or 'ö' => 3,
            'u' or 'ú' or 'ù' or 'û' or 'ü' or 'w' => 4,
            'm' => 5,
            'n' => prox == 'h' ? 2 : 6,
            's' or 'z' or 'ç' => 7,
            'c' => prox == 'h' ? 9 : frente ? 7 : 12,
            'f' or 'v' => 8,
            'x' or 'j' => 9,
            'g' => frente ? 9 : 12,
            'k' or 'q' => 12,
            'p' => 10,
            't' or 'd' => 11,
            'b' => 15,
            'l' => prox == 'h' ? 2 : 13,
            'r' => 14,
            ',' or '.' or ';' or ':' or '!' or '?' => -2,
            _ => -1,
        };
    }

    /// <summary>O pitch da SPU (4096 = 44100 amostras por segundo) do fonema no timbre — o mesmo Voz_Pitch do voz.c.</summary>
    public static int Pitch(int timbre, int f, int ateFim, int letra)
    {
        if (timbre < 0 || timbre >= Timbres.Length) timbre = 0;
        int p = Timbres[timbre].Hz * 84 * 4096 / 44100;
        if (f is >= 7 and <= 9) return 0x1000;
        if (f is >= 10 and <= 12) return 0x0C00;
        if (f is >= 0 and <= 4) p += DesvioVogal[f];
        p -= Math.Min(letra * 2, 48);
        if (ateFim >= 0 && ateFim < PerguntaLetras) p += PerguntaSobe * (PerguntaLetras - ateFim) / PerguntaLetras;
        return Math.Clamp(p, 0x100, 0x3FFF);
    }

    /// <summary>
    /// O testador de voz do Studio (Bloco 5): a fala como o PS1 toca (as letras a <paramref name="letrasPorSegundo"/>, a
    /// vírgula e o ponto segurando o texto, o fonema de cada letra no tom do timbre, a pergunta subindo, a exclamação
    /// mais alta) em PCM de 16 bits a 22050 Hz. É uma prévia: a SPU do console interpola e tem o envelope dela.
    /// </summary>
    public static short[] Falar(IReadOnlyList<string> linhas, int timbre, int letrasPorSegundo = 30)
    {
        const int rate = 22050;
        string texto = string.Concat(linhas ?? []);
        short[][] fon = [.. Enumerable.Range(0, Count).Select(Generate)];
        var saida = new List<short>();
        int passo = rate / Math.Max(1, letrasPorSegundo), letra = 0, quadro = 0;
        var (_, treme, vol) = Timbres[Math.Clamp(timbre, 0, Timbres.Length - 1)];
        for (int i = 0; i < texto.Length; i++)
        {
            char c = texto[i], prox = i + 1 < texto.Length ? texto[i + 1] : '\0';
            int f = Fonema(c, prox);
            int dur = passo + (c is ',' or ';' or ':' ? rate * PausaVirgulaMs / 1000 : c is '.' or '!' or '?' ? rate * PausaPontoMs / 1000 : 0);
            if (f < 0)
            {
                if (f == -2) letra = 0;
                saida.AddRange(new short[dur]);
                continue;
            }
            letra++;
            int ate = -1;
            bool exclama = false;
            for (int k = i; k < texto.Length; k++)
            {
                if (texto[k] == '?') ate = k - i;
                if (texto[k] == '!') exclama = true;
                if (texto[k] is '.' or '!' or '?') break;
            }
            int pitch = Pitch(timbre, f, ate, letra);
            double ganho = Math.Min(1.0, vol / 100.0 * 0.8 * (exclama ? 1.25 : 1.0));
            double pos = 0;
            for (int n = 0; n < dur; n++)
            {
                // o tremor do idoso (um triângulo de 12 quadros) e o do monstro (sorteado por quadro de 1/60 s)
                int q = (quadro * 60 + n * 60 / rate) / 60;
                int d = treme == 0 ? 0 : timbre == 3 ? (int)((uint)((q + n / 368) * 1103515245u + 12345u) >> 16) % (2 * treme + 1) - treme
                    : ((q % 12) < 6 ? q % 12 : 12 - q % 12) * 2 * treme / 6 - treme;
                double incr = Math.Max(0x100, pitch + (f is >= 7 and <= 12 ? 0 : d)) * 44100.0 / 4096 / rate;
                int idx = (int)pos;
                double amostra;
                if (IsLooped(f)) amostra = fon[f][idx % SamplesEach];
                else amostra = idx < SamplesEach ? fon[f][idx] : 0;
                // o ataque e a soltura curtos (sem estalo)
                double env = Math.Min(1.0, Math.Min(n / (rate * 0.004), (dur - n) / (rate * 0.006)));
                saida.Add((short)Math.Clamp(amostra * ganho * env, short.MinValue, short.MaxValue));
                pos += incr;
            }
            quadro += dur * 60 / rate;
        }
        return [.. saida];
    }

    /// <summary>O VAG do banco: os 16 fonemas em seguida (o fonema k começa no byte 48·k depois do cabeçalho).</summary>
    public static byte[] BuildVag(uint rate = 11025)
    {
        var segs = new List<(short[], bool)>();
        for (int k = 0; k < Count; k++) segs.Add((Generate(k), IsLooped(k)));
        return VagAdpcmEncoder.EncodeSegments(segs, rate, "M_FONEMA");
    }
}
