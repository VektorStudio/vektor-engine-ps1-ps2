using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Core.Audio;

/// <summary>
/// O sintetizador de SoundFont no PC (22/10, o compositor do PS1): a mesma conta do <c>musica.c</c> do PS2
/// (engines/ps2/modelo3d/src/musica.c), passada para C#, para gravar a música composta no Studio como a faixa de CD do PS1
/// (e ouvir antes). As unidades são as do SoundFont 2 (especificação 2.04, 8.1): timecents, cents absolutos, centibels e
/// décimos de por cento. Os envelopes, os LFOs e o filtro andam a cada bloco de 32 amostras; o volume vai em rampa dentro
/// do bloco. Os eventos vêm no tempo de 48000 Hz (o do <see cref="Ps2Musica.LerMidi"/>); a saída é estéreo de 16 bits na
/// <see cref="Taxa"/> pedida. O que muda do PS2: a taxa (44100, a do CD), o número de vozes (64) e nada de fade, voz ou
/// faixa em Vorbis (o PS1 toca a faixa pronta).
/// </summary>
public sealed class SintetizadorSf2
{
    private const int Bloco = 32;
    private const float Mestre = 9000.0f; // o ganho de uma voz cheia (a 0 cB) na saída de 16 bits
    private const float AtenMax = 960.0f; // o envelope de volume vai de 0 a -96 dB

    private const int GFc = 8, GQ = 9, GModLfoTom = 5, GVibLfoTom = 6, GModEnvTom = 7, GModLfoFc = 10, GModEnvFc = 11, GModLfoVol = 13,
        GChorus = 15, GReverb = 16, GPan = 17, GModLfoAtraso = 21, GModLfoFreq = 22, GVibLfoAtraso = 23, GVibLfoFreq = 24,
        GModEnv = 25, GModEnvTeclaSegura = 31, GModEnvTeclaDecai = 32, GVolEnv = 33, GVolEnvTeclaSegura = 39,
        GVolEnvTeclaDecai = 40, GTecla = 46, GVel = 47, GAten = 48, GGrosso = 51, GFino = 52, GEscala = 56;

    private sealed class Env
    {
        public float Atraso, Ataque, Segura, Decai, Sustenta, Solta;
        public int Estagio; // 0 atraso, 1 ataque, 2 segura, 3 decai, 4 sustenta, 5 solta, 6 acabou
        public float T, Valor;
    }

    private sealed class Lfo
    {
        public float Atraso, Passo, Fase, Valor;
    }

    private sealed class Voz
    {
        public bool Ativa, SoltaPedida, Reavaliar;
        public int Canal, Nota, Vel, Tecla, N, TaxaAmostra;
        public Ps2MusicaZona Z = null!;
        public short[] Pcm = [];
        public float Pos;
        public float Cents, Aten, Pan, Fc, Q, EnvioRev, EnvioCho, VibTom, ModLfoTom, ModEnvTom, ModLfoFc, ModEnvFc, ModLfoVol;
        public readonly Env Ve = new(), Me = new();
        public readonly Lfo Vib = new(), Mod = new();
        public bool Filtro;
        public float B0, B1, B2, A1, A2, X1, X2, Y1, Y2, FcCoef, AmpAnt;
    }

    private sealed class Canal
    {
        public readonly byte[] Cc = new byte[128];
        public int Programa, Pressao, Bend, FaixaBend;
    }

    private readonly IReadOnlyList<Ps2MusicaZona> _zonas;
    private readonly IReadOnlyList<Ps2MusicaAmostra> _amostras;
    private readonly IReadOnlyList<Ps2MusicaMod> _mods;
    private readonly Voz[] _voz;
    private readonly Canal[] _canal = new Canal[16];

    /// <summary>A taxa de saída (amostras por segundo, estéreo).</summary>
    public int Taxa { get; }

    /// <summary>Quantas notas soaram e o máximo de vozes ao mesmo tempo (para mostrar).</summary>
    public int Notas { get; private set; }

    public int VozesMax { get; private set; }

    public SintetizadorSf2(IReadOnlyList<Ps2MusicaZona> zonas, IReadOnlyList<Ps2MusicaAmostra> amostras, IReadOnlyList<Ps2MusicaMod> mods,
        int taxa = 44100, int vozes = 64)
    {
        _zonas = zonas;
        _amostras = amostras;
        _mods = mods;
        Taxa = taxa;
        _voz = new Voz[vozes];
        for (int i = 0; i < vozes; i++) _voz[i] = new Voz();
        for (int c = 0; c < 16; c++)
        {
            _canal[c] = new Canal();
            ZerarCanal(_canal[c], false);
        }
        _penteLinha = new float[2, PenteTam.Length, 760];
        _penteFiltro = new float[2, PenteTam.Length];
        _penteI = new int[2, PenteTam.Length];
        _passa = new float[2, 2, 320];
        _passaI = new int[2, 2];
    }

    // ------------------------------------------------------------------ conversões

    private static float Segundos(float tc) => tc <= -12000.0f ? 0.0f : MathF.Pow(2.0f, tc / 1200.0f);

    private static float Hz(float cents) => 8.176f * MathF.Pow(2.0f, cents / 1200.0f);

    private static float CbAmp(float cb) => cb <= 0.0f ? 1.0f : cb >= 1440.0f ? 0.0f : MathF.Pow(10.0f, -cb / 200.0f);

    // ------------------------------------------------------------------ os canais

    private static void ZerarCanal(Canal c, bool manterPrograma)
    {
        int prog = c.Programa;
        Array.Clear(c.Cc);
        c.Programa = c.Pressao = 0;
        c.Cc[7] = 100;
        c.Cc[10] = 64;
        c.Cc[11] = 127;
        c.Cc[100] = c.Cc[101] = 127; // nenhum RPN escolhido
        c.Bend = 8192;
        c.FaixaBend = 2;
        if (manterPrograma) c.Programa = prog;
    }

    // ------------------------------------------------------------------ os moduladores (8.2 e 8.4 da especificação)

    private static float FonteMod(ushort s, Canal c, int tecla, int vel, out bool usa)
    {
        int indice = s & 0x7F, curva = s >> 10;
        float x;
        usa = true;
        if ((s & 0x80) != 0)
        {
            x = c.Cc[indice] / 127.0f;
        }
        else
        {
            switch (indice)
            {
                case 0: return 1.0f;
                case 2: x = vel / 127.0f; break;
                case 3: x = tecla / 127.0f; break;
                case 13: x = c.Pressao / 127.0f; break;
                case 14: x = c.Bend / 16384.0f; break;
                case 16: x = c.FaixaBend / 127.0f; break;
                default: usa = false; return 0.0f; // pressão por nota e "link": não usados
            }
        }
        if ((s & 0x100) != 0) x = 1.0f - x; // direção: do máximo para o mínimo
        switch (curva)
        {
            case 1: x = x >= 0.999f ? 1.0f : -(20.0f / 96.0f) * MathF.Log10((1.0f - x) * (1.0f - x)); break; // côncava
            case 2: x = x <= 0.001f ? 0.0f : 1.0f + (20.0f / 96.0f) * MathF.Log10(x * x); break;          // convexa
            case 3: x = x >= 0.5f ? 1.0f : 0.0f; break;                                                     // chave
        }
        x = Math.Clamp(x, 0.0f, 1.0f);
        if ((s & 0x200) != 0) x = 2.0f * x - 1.0f; // bipolar
        return x;
    }

    private void Geradores(Voz v, float[] g)
    {
        Ps2MusicaZona z = v.Z;
        Canal c = _canal[v.Canal];
        for (int i = 0; i < Ps2Musica.Gens; i++) g[i] = z.G[i];
        for (int i = 0; i < z.ModN; i++)
        {
            Ps2MusicaMod m = _mods[z.ModIni + i];
            if (m.Fonte == 0 || m.Destino >= Ps2Musica.Gens) continue; // a fonte principal "sem controle" não modula
            float a = FonteMod(m.Fonte, c, v.Tecla, v.Vel, out bool usa1), b = FonteMod(m.FonteQuantia, c, v.Tecla, v.Vel, out bool usa2);
            if (!usa1 || !usa2) continue;
            float val = m.Quantia * a * b;
            if (m.Transformacao == 2 && val < 0.0f) val = -val;
            g[m.Destino] += val;
        }
    }

    private readonly float[] _g = new float[Ps2Musica.Gens];

    private void Avaliar(Voz v)
    {
        float[] g = _g;
        Geradores(v, g);
        v.Cents = (v.Tecla - v.Z.Raiz) * g[GEscala] + g[GGrosso] * 100.0f + g[GFino];
        v.Aten = g[GAten];
        v.Pan = Math.Clamp(g[GPan], -500.0f, 500.0f) / 500.0f;
        v.Fc = g[GFc];
        v.Q = g[GQ];
        v.EnvioRev = Math.Clamp(g[GReverb], 0.0f, 1000.0f) / 1000.0f;
        v.EnvioCho = Math.Clamp(g[GChorus], 0.0f, 1000.0f) / 1000.0f;
        v.VibTom = g[GVibLfoTom];
        v.ModLfoTom = g[GModLfoTom];
        v.ModEnvTom = g[GModEnvTom];
        v.ModLfoFc = g[GModLfoFc];
        v.ModEnvFc = g[GModEnvFc];
        v.ModLfoVol = g[GModLfoVol];
        // o filtro só trabalha se puder cortar alguma coisa (abaixo de ~10 kHz, ou com modulação no corte)
        v.Filtro = v.Fc < 13000.0f || v.ModLfoFc != 0.0f || v.ModEnvFc != 0.0f || v.Q > 0.0f;
        v.Reavaliar = false;
    }

    // ------------------------------------------------------------------ os envelopes e os LFOs

    private static void IniciarEnv(Env e, float[] g, int b, int teclaSegura, int teclaDecai, int tecla)
    {
        e.Atraso = Segundos(g[b]);
        e.Ataque = Segundos(g[b + 1]);
        e.Segura = Segundos(g[b + 2] + (60.0f - tecla) * g[teclaSegura]);
        e.Decai = Segundos(g[b + 3] + (60.0f - tecla) * g[teclaDecai]);
        // o sustain: de volume em cB de atenuação (1000 cB = o envelope em zero); de modulação em décimos de por cento
        e.Sustenta = Math.Clamp(1.0f - g[b + 4] / 1000.0f, 0.0f, 1.0f);
        e.Solta = Segundos(g[b + 5]);
        e.Estagio = 0;
        e.T = 0.0f;
        e.Valor = 0.0f;
    }

    private static void SoltarEnv(Env e)
    {
        if (e.Estagio >= 5) return;
        e.Estagio = 5;
        e.T = 0.0f;
    }

    private static void AndarEnv(Env e, float dt)
    {
        for (; ; )
        {
            switch (e.Estagio)
            {
                case 0:
                    if (e.T + dt < e.Atraso)
                    {
                        e.T += dt;
                        return;
                    }
                    dt -= e.Atraso - e.T;
                    e.T = 0.0f;
                    e.Estagio = 1;
                    break;
                case 1:
                    if (e.Ataque > 0.0f && e.Valor + dt / e.Ataque < 1.0f)
                    {
                        e.Valor += dt / e.Ataque;
                        return;
                    }
                    dt -= e.Ataque > 0.0f ? (1.0f - e.Valor) * e.Ataque : 0.0f;
                    e.Valor = 1.0f;
                    e.T = 0.0f;
                    e.Estagio = 2;
                    break;
                case 2:
                    if (e.T + dt < e.Segura)
                    {
                        e.T += dt;
                        return;
                    }
                    dt -= e.Segura - e.T;
                    e.Estagio = 3;
                    break;
                case 3:
                    // o decai: o valor anda 1 (o envelope inteiro) no tempo do decai, até o sustain
                    if (e.Decai > 0.0f && e.Valor - dt / e.Decai > e.Sustenta)
                    {
                        e.Valor -= dt / e.Decai;
                        return;
                    }
                    e.Valor = e.Sustenta;
                    e.Estagio = 4;
                    return;
                case 4: return;
                case 5:
                    if (e.Solta > 0.0f && e.Valor - dt / e.Solta > 0.0f)
                    {
                        e.Valor -= dt / e.Solta;
                        return;
                    }
                    e.Valor = 0.0f;
                    e.Estagio = 6;
                    return;
                default: return;
            }
            if (dt < 0.0f) dt = 0.0f;
        }
    }

    // a amplitude do envelope de volume: o ataque é linear na amplitude; o resto é linear em dB (0 a -96 dB)
    private static float AmpEnv(Env e) => e.Estagio == 0 ? 0.0f : e.Estagio == 1 ? e.Valor : CbAmp((1.0f - e.Valor) * AtenMax);

    private void IniciarLfo(Lfo l, float atrasoTc, float freqCents)
    {
        l.Atraso = Segundos(atrasoTc);
        l.Passo = Hz(freqCents) / Taxa;
        l.Fase = 0.0f;
        l.Valor = 0.0f;
    }

    private void AndarLfo(Lfo l, int amostras)
    {
        float dt = (float)amostras / Taxa;
        if (l.Atraso > 0.0f)
        {
            l.Atraso -= dt;
            return;
        }
        l.Fase += l.Passo * amostras;
        l.Fase -= MathF.Floor(l.Fase);
        // triângulo: 0 -> 1 -> 0 -> -1 -> 0
        float f = l.Fase * 4.0f;
        l.Valor = f < 1.0f ? f : f < 3.0f ? 2.0f - f : f - 4.0f;
    }

    // ------------------------------------------------------------------ as notas

    private static void Soltar(Voz v)
    {
        if (v.Ve.Estagio >= 5) return;
        // o envelope de volume solta do ponto em que está: no ataque, o valor linear vira o valor em dB
        if (v.Ve.Estagio <= 1)
        {
            float amp = AmpEnv(v.Ve);
            v.Ve.Valor = amp <= 0.0f ? 0.0f : Math.Max(0.0f, 1.0f - (-200.0f * MathF.Log10(amp)) / AtenMax);
        }
        SoltarEnv(v.Ve);
        SoltarEnv(v.Me);
    }

    private void Ligar(int canal, int nota, int vel)
    {
        int prog = canal == 9 ? 128 : _canal[canal].Programa;
        var g = new float[Ps2Musica.Gens];
        foreach (Ps2MusicaZona z in _zonas)
        {
            if (z.Programa != prog || nota < z.NotaMin || nota > z.NotaMax || vel < z.VelMin || vel > z.VelMax) continue;
            // a classe exclusiva: a nota nova corta as outras da mesma classe no canal (o chimbal fechado corta o aberto)
            if (z.Classe != 0)
            {
                foreach (Voz o in _voz)
                {
                    if (!o.Ativa || o.Canal != canal || o.Z.Classe != z.Classe) continue;
                    Soltar(o);
                    o.Ve.Solta = 0.005f;
                }
            }
            // uma voz livre (ou a mais antiga em "solta", ou a primeira)
            Voz v = _voz.FirstOrDefault(x => !x.Ativa) ?? _voz.FirstOrDefault(x => x.Ve.Estagio >= 5) ?? _voz[0];
            Ps2MusicaAmostra a = _amostras[z.Amostra];
            v.Ativa = true;
            v.SoltaPedida = v.Reavaliar = false;
            v.Canal = canal;
            v.Nota = nota;
            v.Z = z;
            v.Pcm = a.Pcm;
            v.N = a.Pcm.Length;
            v.TaxaAmostra = a.Taxa;
            v.Pos = 0;
            v.B0 = v.B1 = v.B2 = v.A1 = v.A2 = v.X1 = v.X2 = v.Y1 = v.Y2 = v.AmpAnt = 0;
            v.Tecla = z.G[GTecla] >= 0 ? z.G[GTecla] : nota;
            v.Vel = z.G[GVel] >= 0 ? z.G[GVel] : vel;
            Geradores(v, g);
            IniciarEnv(v.Ve, g, GVolEnv, GVolEnvTeclaSegura, GVolEnvTeclaDecai, v.Tecla);
            IniciarEnv(v.Me, g, GModEnv, GModEnvTeclaSegura, GModEnvTeclaDecai, v.Tecla);
            IniciarLfo(v.Mod, g[GModLfoAtraso], g[GModLfoFreq]);
            IniciarLfo(v.Vib, g[GVibLfoAtraso], g[GVibLfoFreq]);
            Avaliar(v);
            v.FcCoef = -1.0f;
            Notas++;
        }
        VozesMax = Math.Max(VozesMax, _voz.Count(x => x.Ativa));
    }

    private void Desligar(int canal, int nota)
    {
        foreach (Voz v in _voz)
        {
            if (!v.Ativa || v.Canal != canal || v.Nota != nota || v.Ve.Estagio >= 5) continue;
            if (_canal[canal].Cc[64] >= 64) v.SoltaPedida = true;
            else Soltar(v);
        }
    }

    private void Reavaliar(int canal)
    {
        foreach (Voz v in _voz) if (v.Ativa && v.Canal == canal) v.Reavaliar = true;
    }

    private void Evento(Ps2MusicaEvento e)
    {
        int ch = e.Canal & 15;
        Canal c = _canal[ch];
        switch (e.Tipo)
        {
            case Ps2Musica.EvNotaLiga: Ligar(ch, e.D1, e.D2); break;
            case Ps2Musica.EvNotaDesliga: Desligar(ch, e.D1); break;
            case Ps2Musica.EvPrograma: c.Programa = e.D1; break;
            case Ps2Musica.EvPitch:
                c.Bend = e.D1 | (e.D2 << 7);
                Reavaliar(ch);
                break;
            case Ps2Musica.EvPressao:
                c.Pressao = e.D1;
                Reavaliar(ch);
                break;
            case Ps2Musica.EvControle:
            {
                int n = e.D1 & 0x7F, val = e.D2 & 0x7F;
                if (n == 120)
                {
                    foreach (Voz v in _voz) if (v.Ativa && v.Canal == ch) v.Ativa = false; // tudo em silêncio já
                    break;
                }
                if (n == 123)
                {
                    foreach (Voz v in _voz) if (v.Ativa && v.Canal == ch) Soltar(v); // todas as notas soltas
                    break;
                }
                if (n == 121)
                {
                    ZerarCanal(c, true); // os controles voltam ao padrão
                    Reavaliar(ch);
                    break;
                }
                c.Cc[n] = (byte)val;
                if (n == 6 && c.Cc[101] == 0 && c.Cc[100] == 0) c.FaixaBend = val; // RPN 0: a faixa do pitch bend
                if (n == 64 && val < 64)
                {
                    foreach (Voz v in _voz) if (v.Ativa && v.Canal == ch && v.SoltaPedida) Soltar(v);
                }
                Reavaliar(ch);
                break;
            }
        }
    }

    // ------------------------------------------------------------------ o mixer

    // o filtro passa-baixa de 2 polos (o biquad do "RBJ Audio EQ Cookbook"), com o Q em cB acima do ganho de corrente
    // contínua como no SoundFont, e o ganho compensado pela ressonância
    private void Coeficientes(Voz v, float fcCents)
    {
        float f = Math.Clamp(Hz(fcCents), 20.0f, 0.45f * Taxa);
        float q = Math.Clamp(v.Q, 0.0f, 960.0f);
        float qlin = MathF.Pow(10.0f, q / 200.0f) * 0.70710678f; // 0 cB = Q de Butterworth
        float w = 6.2831853f * f / Taxa, cw = MathF.Cos(w), alfa = MathF.Sin(w) / (2.0f * qlin), a0 = 1.0f + alfa;
        float ganho = 1.0f / MathF.Sqrt(qlin / 0.70710678f);
        v.B1 = (1.0f - cw) / a0 * ganho;
        v.B0 = v.B2 = v.B1 * 0.5f;
        v.A1 = -2.0f * cw / a0;
        v.A2 = (1.0f - alfa) / a0;
        v.FcCoef = fcCents;
    }

    // o reverb: o Freeverb (domínio público, de Jezar) em versão pequena: 4 pentes e 2 passa-tudo por lado. Os tamanhos são
    // os do musica.c (feitos para 24000 Hz); aqui crescem com a taxa, para a sala soar do mesmo tamanho
    private static readonly int[] PenteTam = [607, 647, 695, 738];
    private static readonly int[] PassaTam = [303, 240];
    private const int RevEspalha = 12;
    private float[,,] _penteLinha;
    private readonly float[,] _penteFiltro;
    private readonly int[,] _penteI;
    private float[,,] _passa;
    private readonly int[,] _passaI;
    private int _efeitosRestam;
    private float _escalaRev = -1;

    private int Tam(int baseTam) => (int)MathF.Round(baseTam * _escalaRev);

    private void Reverb(float[] entrada, float[] mix, int n)
    {
        if (_escalaRev < 0)
        {
            _escalaRev = Taxa / 24000.0f;
            _penteLinha = new float[2, PenteTam.Length, Tam(PenteTam.Max() + RevEspalha) + 1];
            _passa = new float[2, 2, Tam(PassaTam.Max() + RevEspalha) + 1];
        }
        const float sala = 0.84f, amortece = 0.2f, molhado = 1.0f;
        for (int i = 0; i < n; i++)
        {
            float x = entrada[i] * 0.045f;
            for (int lado = 0; lado < 2; lado++)
            {
                float saida = 0.0f;
                for (int k = 0; k < PenteTam.Length; k++)
                {
                    int tam = Tam(PenteTam[k] + lado * RevEspalha);
                    int p = _penteI[lado, k];
                    float y = _penteLinha[lado, k, p];
                    _penteFiltro[lado, k] = y * (1.0f - amortece) + _penteFiltro[lado, k] * amortece;
                    _penteLinha[lado, k, p] = x + _penteFiltro[lado, k] * sala;
                    _penteI[lado, k] = p + 1 >= tam ? 0 : p + 1;
                    saida += y;
                }
                for (int k = 0; k < 2; k++)
                {
                    int tam = Tam(PassaTam[k] + lado * RevEspalha);
                    int p = _passaI[lado, k];
                    float b = _passa[lado, k, p];
                    _passa[lado, k, p] = saida + b * 0.5f;
                    saida = b - saida;
                    _passaI[lado, k] = p + 1 >= tam ? 0 : p + 1;
                }
                mix[2 * i + lado] += saida * molhado;
            }
        }
    }

    // o chorus: uma linha de atraso de ~12 ms com o atraso variando 3 ms por um seno de 0,6 Hz (o lado direito na outra fase)
    private float[]? _choLinha;
    private float _choFase;
    private int _choI;

    private void Chorus(float[] entrada, float[] mix, int n)
    {
        int tamLinha = 1;
        while (tamLinha < (int)(0.04f * Taxa)) tamLinha <<= 1; // ~1024 a 24000 Hz
        _choLinha ??= new float[tamLinha];
        float centro = 0.012f * Taxa, varia = 0.003f * Taxa;
        for (int i = 0; i < n; i++)
        {
            _choLinha[_choI] = entrada[i];
            _choFase += 0.6f / Taxa;
            if (_choFase >= 1.0f) _choFase -= 1.0f;
            float sn = MathF.Sin(6.2831853f * _choFase);
            for (int lado = 0; lado < 2; lado++)
            {
                float atraso = centro + varia * (lado != 0 ? -sn : sn);
                float pos = _choI - atraso;
                if (pos < 0.0f) pos += _choLinha.Length;
                int a = (int)pos, b = (a + 1) & (_choLinha.Length - 1);
                float fr = pos - a;
                mix[2 * i + lado] += (_choLinha[a] + (_choLinha[b] - _choLinha[a]) * fr) * 0.5f;
            }
            _choI = (_choI + 1) & (_choLinha.Length - 1);
        }
    }

    private void Misturar(float[] mix, float[] revIn, float[] choIn, int n)
    {
        Array.Clear(mix, 0, 2 * n);
        Array.Clear(revIn, 0, n);
        Array.Clear(choIn, 0, n);
        bool rev = false, cho = false;
        foreach (Voz v in _voz)
        {
            if (!v.Ativa) continue;
            if (v.Reavaliar) Avaliar(v);
            Ps2MusicaZona z = v.Z;
            bool lacoOk = (z.Modo & 1) != 0 && z.LacoFim > z.LacoIni && z.LacoFim <= v.N;
            for (int k = 0; k < n && v.Ativa; k += Bloco)
            {
                int m = Math.Min(Bloco, n - k);
                float dt = (float)m / Taxa;
                AndarEnv(v.Ve, dt);
                AndarEnv(v.Me, dt);
                AndarLfo(v.Mod, m);
                AndarLfo(v.Vib, m);
                if (v.Ve.Estagio == 6)
                {
                    v.Ativa = false;
                    break;
                }
                float me = v.Me.Valor, ml = v.Mod.Valor;
                float cents = v.Cents + v.Vib.Valor * v.VibTom + ml * v.ModLfoTom + me * v.ModEnvTom;
                float passo = MathF.Pow(2.0f, cents / 1200.0f) * v.TaxaAmostra / Taxa;
                float amp = AmpEnv(v.Ve) * CbAmp(v.Aten + ml * v.ModLfoVol) * Mestre * (1.0f / 32768.0f);
                if (v.Filtro)
                {
                    float fc = v.Fc + ml * v.ModLfoFc + me * v.ModEnvFc;
                    if (MathF.Abs(fc - v.FcCoef) > 5.0f) Coeficientes(v, fc);
                }
                float ang = (v.Pan + 1.0f) * 0.78539816f, gl = MathF.Cos(ang), gr = MathF.Sin(ang);
                float a0 = v.AmpAnt, da = (amp - a0) / m;
                v.AmpAnt = amp;
                // no "laço até soltar" (modo 3) o laço para quando a nota é solta
                bool laco = lacoOk && !(z.Modo == 3 && v.Ve.Estagio >= 5);
                float er = v.EnvioRev, ec = v.EnvioCho;
                rev |= er > 0.0f;
                cho |= ec > 0.0f;
                for (int j = 0; j < m; j++)
                {
                    int ip = (int)v.Pos, prox = ip + 1;
                    if (laco && prox >= z.LacoFim) prox = z.LacoIni; // a amostra seguinte, no laço, é a do começo
                    if (ip >= v.N || (!laco && prox >= v.N))
                    {
                        v.Ativa = false;
                        break;
                    }
                    float fr = v.Pos - ip;
                    float s = v.Pcm[ip] + (v.Pcm[prox] - v.Pcm[ip]) * fr;
                    if (v.Filtro)
                    {
                        float y = v.B0 * s + v.B1 * v.X1 + v.B2 * v.X2 - v.A1 * v.Y1 - v.A2 * v.Y2;
                        v.X2 = v.X1;
                        v.X1 = s;
                        v.Y2 = v.Y1;
                        v.Y1 = y;
                        s = y;
                    }
                    s *= a0 + da * j;
                    int o = k + j;
                    mix[2 * o] += s * gl;
                    mix[2 * o + 1] += s * gr;
                    if (er > 0.0f) revIn[o] += s * er;
                    if (ec > 0.0f) choIn[o] += s * ec;
                    v.Pos += passo;
                    if (laco && v.Pos >= z.LacoFim) v.Pos -= z.LacoFim - z.LacoIni;
                }
            }
        }
        // o reverb ainda soa ~2 s depois do último envio (o rabo); o chorus só enquanto há envio
        if (rev) _efeitosRestam = 2 * Taxa / n + 1;
        if (rev || _efeitosRestam > 0)
        {
            Reverb(revIn, mix, n);
            if (!rev) _efeitosRestam--;
        }
        if (cho) Chorus(choIn, mix, n);
    }

    /// <summary>
    /// Toca os eventos (em ordem, no tempo de 48000 Hz) e devolve a música em estéreo de 16 bits (esquerdo, direito, ...)
    /// com <paramref name="segundos"/> de duração (o rabo das notas e do reverb que passar disso fica de fora). A conta é a do
    /// <c>Gerar</c> do musica.c, em blocos de 1024 amostras: os eventos que caem dentro do bloco tocam no começo dele.
    /// </summary>
    public short[] Tocar(IReadOnlyList<Ps2MusicaEvento> eventos, double segundos)
    {
        const int n = 1024;
        long total = (long)Math.Ceiling(segundos * Taxa);
        var saida = new short[2 * total];
        var mix = new float[2 * n];
        var revIn = new float[n];
        var choIn = new float[n];
        int prox = 0;
        long feitas = 0;
        while (feitas < total)
        {
            int m = (int)Math.Min(n, total - feitas);
            // o tempo dos eventos é de 48000/s: os que caem antes do fim deste bloco
            long fim48 = (long)Math.Round((feitas + m) * 48000.0 / Taxa);
            while (prox < eventos.Count && eventos[prox].Amostra < fim48) Evento(eventos[prox++]);
            Misturar(mix, revIn, choIn, m);
            // a mistura já está na escala de 16 bits (a voz cheia vale MESTRE); o corte é o do musica.c
            for (int i = 0; i < 2 * m; i++) saida[2 * feitas + i] = (short)(mix[i] > 32767.0f ? 32767 : mix[i] < -32768.0f ? -32768 : (int)mix[i]);
            feitas += m;
        }
        return saida;
    }
}
