using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.Ps2;

/// <summary>Um evento da música já no tempo do PS2 (em amostras de 48000 Hz desde o começo).</summary>
public sealed record Ps2MusicaEvento(uint Amostra, byte Tipo, byte Canal, byte D1, byte D2);

/// <summary>
/// Uma zona de instrumento pronta para o mixer do PS2 (musica.c): as notas e as velocidades que ela cobre, a amostra, a
/// nota-raiz, o laço (Modo: 0 sem, 1 laço, 3 laço até soltar), a classe exclusiva, os 61 geradores do SoundFont (os do
/// instrumento mais os do preset, nas unidades da especificação, com os padrões; a correção de afinação da amostra vai
/// somada na afinação fina) e os moduladores (ModIni/ModN em <see cref="Ps2MusicaBanco.Mods"/>).
/// </summary>
public sealed record Ps2MusicaZona(byte Programa, byte NotaMin, byte NotaMax, byte VelMin, byte VelMax, int Amostra, int Raiz,
    int LacoIni, int LacoFim, int Modo, int Classe, short[] G, int ModIni, int ModN)
{
    public bool Laco => Modo is 1 or 3;
}

/// <summary>Um modulador do SoundFont (8.2 da especificação), como o musica.c avalia.</summary>
public sealed record Ps2MusicaMod(ushort Fonte, ushort Destino, short Quantia, ushort FonteQuantia, ushort Transformacao);

/// <summary>Uma amostra (PCM 16 bits mono) do SoundFont, recortada.</summary>
public sealed record Ps2MusicaAmostra(string Nome, short[] Pcm, int Taxa);

/// <summary>Uma faixa (item 49i): um .mid de assets/musica com o nome do arquivo; os eventos dela em Eventos, de Ini, N deles.</summary>
public sealed record Ps2MusicaFaixa(string Nome, int Ini, int N, double Segundos, byte[]? Ogg = null, uint Compasso = 0);

/// <summary>
/// A música de um projeto (os .mid de assets/musica + o SoundFont), pronta para gerar o musica_ia.c. Cada .mid é uma faixa
/// (os eventos dela juntos, o tempo começando do 0 e o fim no último); Segundos é o da primeira faixa.
/// </summary>
public sealed record Ps2MusicaBanco(List<Ps2MusicaEvento> Eventos, List<Ps2MusicaZona> Zonas, List<Ps2MusicaAmostra> Amostras, double Segundos,
    List<Ps2MusicaMod> Mods, string SoundFont, List<Ps2MusicaFaixa>? Faixas = null);

/// <summary>
/// A música MIDI do jogo de PS2 com instrumentos de SoundFont, com código próprio (o FluidSynth não roda no PS2: precisa
/// do glib e sintetiza em double). Aqui, no PC:
/// <list type="bullet">
/// <item><b>MIDI</b> (Standard MIDI File 1.0, tipos 0 e 1): as trilhas juntas, o mapa de andamento (FF 51) aplicado, e os
/// eventos que o mixer usa (nota liga/desliga, programa, pitch bend, pressão do canal e os controles: modulação CC1,
/// volume CC7, pan CC10, expressão CC11, sustain CC64, reverb CC91, chorus CC93, o RPN 0 da faixa do pitch bend
/// CC100/101/6, e os de "tudo em silêncio" e "controles ao padrão") convertidos para amostras de 48000 Hz;</item>
/// <item><b>SoundFont 2</b> (RIFF "sfbk", especificação 2.04): os presets (banco 0, e o banco 128 para a bateria no canal
/// 10), as zonas dos instrumentos com as zonas globais como padrão, todos os geradores (os do preset somados aos do
/// instrumento), os moduladores (os padrão da especificação, trocados pelos idênticos do instrumento, mais os do preset)
/// e as amostras de 16 bits; só entram as zonas que cobrem as notas e as velocidades que a música toca.</item>
/// </list>
/// No PS2, o musica.c faz o sequenciador, avalia os moduladores e mistura as vozes (tom, envelopes, LFOs, filtro, volume,
/// pan, reverb e chorus) e manda o som ao SPU2 pelo audsrv.
/// </summary>
public static class Ps2Musica
{
    public const int TaxaSaida = 48000;
    /// <summary>O máximo de PCM das amostras (bytes) que vai para o jogo: o resto da RAM é do jogo.</summary>
    public const int MaxBytesAmostras = 6 * 1024 * 1024;

    public const byte EvNotaLiga = 1, EvNotaDesliga = 2, EvPrograma = 3, EvControle = 4, EvPitch = 5, EvFim = 6, EvPressao = 7;

    /// <summary>Os controles (CC) que vão para o jogo.</summary>
    private static readonly HashSet<int> Controles = [1, 6, 7, 10, 11, 64, 91, 93, 100, 101, 120, 121, 123];

    /// <summary>Os geradores do SoundFont 2 (0..60).</summary>
    public const int Gens = 61;

    // ------------------------------------------------------------------ MIDI

    private static int Vlq(byte[] d, ref int o)
    {
        int v = 0;
        for (int i = 0; i < 4; i++)
        {
            if (o >= d.Length) throw new InvalidDataException("O MIDI termina no meio de um número.");
            byte b = d[o++];
            v = (v << 7) | (b & 0x7F);
            if ((b & 0x80) == 0) return v;
        }
        throw new InvalidDataException("Número de tamanho variável longo demais no MIDI.");
    }

    /// <summary>
    /// F45 (28/11/2026): um compasso do MIDI em amostras de 48000 Hz, pelo 1º andamento (FF 51; 120 BPM sem ele) e a 1ª
    /// fórmula de compasso (FF 58; 4/4 sem ela). 0 = o MIDI não abriu (a troca no compasso vira a troca na hora).
    /// </summary>
    public static uint Compasso(byte[] d)
    {
        if (d.Length < 14 || Encoding.ASCII.GetString(d, 0, 4) != "MThd") return 0;
        int tempo = -1, num = -1, den = 2;
        for (int p = 14; p + 6 < d.Length && (tempo < 0 || num < 0); p++)
        {
            if (d[p] != 0xFF) continue;
            if (d[p + 1] == 0x51 && d[p + 2] == 3 && tempo < 0) tempo = (d[p + 3] << 16) | (d[p + 4] << 8) | d[p + 5];
            else if (d[p + 1] == 0x58 && d[p + 2] == 4 && num < 0)
            {
                num = d[p + 3];
                den = d[p + 4];
            }
        }
        if (tempo <= 0) tempo = 500_000;
        if (num <= 0) num = 4;
        // as batidas do compasso em semínimas: num * 4 / 2^den
        double seg = num * 4.0 / (1 << Math.Clamp(den, 0, 6)) * tempo / 1_000_000.0;
        return (uint)Math.Round(seg * TaxaSaida);
    }

    /// <summary>Os eventos do MIDI (todas as trilhas), em amostras de 48000 Hz, e a duração em segundos.</summary>
    public static (List<Ps2MusicaEvento> Eventos, double Segundos) LerMidi(byte[] d)
    {
        if (d.Length < 14 || Encoding.ASCII.GetString(d, 0, 4) != "MThd")
            throw new InvalidDataException("Não é um arquivo MIDI (falta o \"MThd\").");
        int formato = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(8)), trilhas = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(10));
        int divisao = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(12));
        if (formato > 1) throw new InvalidDataException($"MIDI do tipo {formato}: só os tipos 0 e 1 são lidos.");
        if ((divisao & 0x8000) != 0) throw new InvalidDataException("MIDI com tempo SMPTE: só a divisão em batidas é lida.");
        // (tick, ordem, canal/tipo, dados) de todas as trilhas
        var brutos = new List<(long Tick, int Ordem, int Status, int D1, int D2, int Tempo)>();
        int o = 8 + BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(4)), ordem = 0;
        for (int t = 0; t < trilhas && o + 8 <= d.Length; t++)
        {
            if (Encoding.ASCII.GetString(d, o, 4) != "MTrk") throw new InvalidDataException($"A trilha {t} do MIDI não começa com \"MTrk\".");
            int tam = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(o + 4)), p = o + 8, fim = p + tam;
            if (tam < 0 || fim > d.Length) throw new InvalidDataException($"A trilha {t} do MIDI passa do fim do arquivo.");
            long tick = 0;
            int corrente = 0;
            while (p < fim)
            {
                tick += Vlq(d, ref p);
                int st = d[p];
                if (st == 0xFF)
                {
                    int tipo = d[p + 1];
                    p += 2;
                    int n = Vlq(d, ref p);
                    if (tipo == 0x51 && n == 3) brutos.Add((tick, ordem++, 0xFF, 0, 0, (d[p] << 16) | (d[p + 1] << 8) | d[p + 2]));
                    p += n;
                    if (tipo == 0x2F) break;
                    continue;
                }
                if (st == 0xF0 || st == 0xF7)
                {
                    p++;
                    p += Vlq(d, ref p);
                    continue;
                }
                if ((st & 0x80) != 0)
                {
                    corrente = st;
                    p++;
                }
                else if (corrente == 0) throw new InvalidDataException($"A trilha {t} do MIDI usa o \"running status\" sem um status antes.");
                int tipoMsg = corrente & 0xF0, d1 = d[p], d2 = tipoMsg is 0xC0 or 0xD0 ? 0 : d[p + 1];
                p += tipoMsg is 0xC0 or 0xD0 ? 1 : 2;
                brutos.Add((tick, ordem++, corrente, d1, d2, 0));
            }
            o = fim;
        }
        // o mapa de andamento: tick -> segundos (o andamento muda em qualquer trilha; o padrão é 120 BPM)
        brutos.Sort((a, b) => a.Tick != b.Tick ? a.Tick.CompareTo(b.Tick) : a.Ordem.CompareTo(b.Ordem));
        var eventos = new List<Ps2MusicaEvento>();
        double seg = 0, porTick = 0.5 / divisao;
        long ultimo = 0;
        foreach (var e in brutos)
        {
            seg += (e.Tick - ultimo) * porTick;
            ultimo = e.Tick;
            if (e.Status == 0xFF)
            {
                porTick = e.Tempo / 1_000_000.0 / divisao;
                continue;
            }
            uint am = (uint)Math.Round(seg * TaxaSaida);
            byte canal = (byte)(e.Status & 0x0F);
            switch (e.Status & 0xF0)
            {
                case 0x90:
                    eventos.Add(new(am, e.D2 == 0 ? EvNotaDesliga : EvNotaLiga, canal, (byte)e.D1, (byte)e.D2));
                    break;
                case 0x80:
                    eventos.Add(new(am, EvNotaDesliga, canal, (byte)e.D1, 0));
                    break;
                case 0xC0:
                    eventos.Add(new(am, EvPrograma, canal, (byte)e.D1, 0));
                    break;
                case 0xB0 when Controles.Contains(e.D1):
                    eventos.Add(new(am, EvControle, canal, (byte)e.D1, (byte)e.D2));
                    break;
                case 0xD0:
                    eventos.Add(new(am, EvPressao, canal, (byte)e.D1, 0));
                    break;
                case 0xE0:
                    eventos.Add(new(am, EvPitch, canal, (byte)e.D1, (byte)e.D2));
                    break;
            }
        }
        eventos.Add(new((uint)Math.Round(seg * TaxaSaida), EvFim, 0, 0, 0));
        return (eventos, seg);
    }

    // ------------------------------------------------------------------ SoundFont 2

    private sealed class Gen
    {
        public readonly Dictionary<int, short> V = [];
        public readonly List<Ps2MusicaMod> Mods = [];
        public int? Sample, Instrument;
    }

    private static string Nome20(byte[] d, int o) => Encoding.ASCII.GetString(d, o, 20).Split('\0')[0].Trim();

    /// <summary>Os pedaços (chunks) de uma lista RIFF.</summary>
    private static Dictionary<string, (int Ini, int Tam)> Pedacos(byte[] d, int ini, int fim)
    {
        var r = new Dictionary<string, (int, int)>();
        for (int o = ini; o + 8 <= fim;)
        {
            string id = Encoding.ASCII.GetString(d, o, 4);
            int tam = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(o + 4));
            if (tam < 0 || o + 8 + tam > fim) throw new InvalidDataException($"O pedaço \"{id}\" do SoundFont passa do fim.");
            if (id == "LIST") r["LIST-" + Encoding.ASCII.GetString(d, o + 8, 4)] = (o + 12, tam - 4);
            else r[id] = (o + 8, tam);
            o += 8 + tam + (tam & 1);
        }
        return r;
    }

    private static (int A, int B) Faixa(Gen g, Gen? global, int oper, int padraoA, int padraoB)
    {
        short v = g.V.TryGetValue(oper, out short x) ? x : global != null && global.V.TryGetValue(oper, out short y) ? y : (short)(padraoA | (padraoB << 8));
        return (v & 0xFF, (v >> 8) & 0xFF);
    }

    /// <summary>
    /// Os moduladores padrão da especificação 2.04 (8.4), na forma do FluidSynth (o mesmo s_mods_padrao do musica.c):
    /// a velocidade na atenuação (côncava) e no corte do filtro, a pressão do canal e o CC1 no vibrato, o CC7 e o CC11 na
    /// atenuação, o CC10 no pan, o CC91 e o CC93 nos envios ao reverb e ao chorus, e o pitch bend na afinação vezes a
    /// faixa do RPN 0.
    /// </summary>
    public static readonly Ps2MusicaMod[] ModsPadrao =
    [
        new(0x0502, 48, 960, 0x0000, 0),
        new(0x0102, 8, -2400, 0x0C02, 0),
        new(0x000D, 6, 50, 0x0000, 0),
        new(0x0081, 6, 50, 0x0000, 0),
        new(0x0587, 48, 960, 0x0000, 0),
        new(0x028A, 17, 1000, 0x0000, 0),
        new(0x058B, 48, 960, 0x0000, 0),
        new(0x00DB, 16, 200, 0x0000, 0),
        new(0x00DD, 15, 200, 0x0000, 0),
        new(0x020E, 52, 12700, 0x0010, 0),
    ];

    /// <summary>Os valores padrão dos geradores (especificação 2.04, 8.1.3); o resto é 0.</summary>
    public static short[] GeradoresPadrao()
    {
        var g = new short[Gens];
        g[8] = 13500;
        foreach (int i in new[] { 21, 23, 25, 26, 27, 28, 30, 33, 34, 35, 36, 38 }) g[i] = -12000;
        g[46] = g[47] = g[58] = -1;
        g[56] = 100;
        return g;
    }

    /// <summary>Os geradores que não somam no nível do preset (endereços da amostra, faixas, amostra, modos e os que só
    /// valem no instrumento).</summary>
    private static readonly HashSet<int> NaoSomam = [0, 1, 2, 3, 4, 12, 41, 43, 44, 45, 46, 47, 50, 53, 54, 57, 58];

    /// <summary>Junta uma lista de moduladores numa outra: o idêntico (mesma fonte, destino e fonte da quantia) é trocado;
    /// o novo vai para o fim. Os "link" (destino com o bit 15) ficam de fora.</summary>
    private static void JuntarMods(List<Ps2MusicaMod> lista, IEnumerable<Ps2MusicaMod> novos)
    {
        foreach (Ps2MusicaMod m in novos)
        {
            if ((m.Destino & 0x8000) != 0) continue;
            int i = lista.FindIndex(x => x.Fonte == m.Fonte && x.Destino == m.Destino && x.FonteQuantia == m.FonteQuantia);
            if (i >= 0) lista[i] = m;
            else lista.Add(m);
        }
    }

    /// <summary>
    /// Lê o SoundFont e devolve as zonas dos programas pedidos (programa 0..127 do banco 0; 128 = a bateria, o banco 128),
    /// os moduladores e as amostras. As zonas dos instrumentos usam a zona global do instrumento como padrão e somam os
    /// geradores aditivos da zona do preset. <paramref name="tocadas"/>: as (nota, velocidade) que a música toca em cada
    /// programa; só entram as zonas que cobrem alguma (nulo = todas). <paramref name="limiteBytes"/>: o máximo de PCM (o padrão
    /// é o da RAM do PS2; o sintetizador do PC, que grava a faixa de CD do PS1, passa sem limite).
    /// </summary>
    public static (List<Ps2MusicaZona> Zonas, List<Ps2MusicaAmostra> Amostras, List<Ps2MusicaMod> Mods) LerSf2(byte[] d, ISet<int> programas,
        List<string> avisos, IReadOnlyDictionary<int, HashSet<(int Nota, int Vel)>>? tocadas = null, bool reduzir = false, long limiteBytes = MaxBytesAmostras)
    {
        if (d.Length < 12 || Encoding.ASCII.GetString(d, 0, 4) != "RIFF" || Encoding.ASCII.GetString(d, 8, 4) != "sfbk")
            throw new InvalidDataException("Não é um SoundFont 2 (falta o \"RIFF sfbk\").");
        var top = Pedacos(d, 12, Math.Min(d.Length, 8 + BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(4))));
        if (!top.TryGetValue("LIST-sdta", out var sdta) || !top.TryGetValue("LIST-pdta", out var pdta))
            throw new InvalidDataException("O SoundFont não tem as listas sdta e pdta.");
        var amostrasPcm = Pedacos(d, sdta.Ini, sdta.Ini + sdta.Tam);
        if (!amostrasPcm.TryGetValue("smpl", out var smpl)) throw new InvalidDataException("O SoundFont não tem as amostras (smpl).");
        var p = Pedacos(d, pdta.Ini, pdta.Ini + pdta.Tam);
        foreach (string k in new[] { "phdr", "pbag", "pgen", "inst", "ibag", "igen", "shdr" })
            if (!p.ContainsKey(k)) throw new InvalidDataException($"O SoundFont não tem o pedaço {k}.");
        List<Gen> Zonas(string bag, string gen, string mod, int ini, int fim)
        {
            var r = new List<Gen>();
            for (int z = ini; z < fim; z++)
            {
                int g0 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p[bag].Ini + 4 * z));
                int g1 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p[bag].Ini + 4 * (z + 1)));
                int m0 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p[bag].Ini + 4 * z + 2));
                int m1 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p[bag].Ini + 4 * (z + 1) + 2));
                var g = new Gen();
                for (int k = g0; k < g1; k++)
                {
                    int o = p[gen].Ini + 4 * k;
                    int oper = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(o));
                    short v = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(o + 2));
                    if (oper == 53) g.Sample = (ushort)v;
                    else if (oper == 41) g.Instrument = (ushort)v;
                    else g.V[oper] = v;
                }
                if (p.TryGetValue(mod, out var pm))
                    for (int k = m0; k < m1 && 10 * (k + 1) <= pm.Tam; k++)
                    {
                        ReadOnlySpan<byte> s = d.AsSpan(pm.Ini + 10 * k, 10);
                        g.Mods.Add(new Ps2MusicaMod(BinaryPrimitives.ReadUInt16LittleEndian(s), BinaryPrimitives.ReadUInt16LittleEndian(s[2..]),
                            BinaryPrimitives.ReadInt16LittleEndian(s[4..]), BinaryPrimitives.ReadUInt16LittleEndian(s[6..]), BinaryPrimitives.ReadUInt16LittleEndian(s[8..])));
                    }
                r.Add(g);
            }
            return r;
        }
        int nPresets = p["phdr"].Tam / 38 - 1, nInst = p["inst"].Tam / 22 - 1, nSmp = p["shdr"].Tam / 46 - 1;
        var zonas = new List<Ps2MusicaZona>();
        var amostras = new List<Ps2MusicaAmostra>();
        var mods = new List<Ps2MusicaMod>();
        var listas = new Dictionary<string, int>(StringComparer.Ordinal); // as listas de moduladores iguais vão uma vez só
        var mapaAmostra = new Dictionary<int, int>();
        var escalaAmostra = new Dictionary<int, double>(); // reduzir: o fator do tamanho de cada amostra (os laços vão junto)
        long bytes = 0;
        bool cheio = false;
        foreach (int programa in programas.Order())
        {
            int banco = programa == 128 ? 128 : 0, preset = programa == 128 ? 0 : programa;
            int ph = -1;
            for (int i = 0; i < nPresets; i++)
            {
                int o = p["phdr"].Ini + 38 * i;
                if (BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(o + 20)) == preset && BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(o + 22)) == banco) ph = i;
            }
            if (ph < 0)
            {
                avisos.Add(programa == 128 ? "O SoundFont não tem bateria (banco 128): o canal 10 fica mudo." : $"O SoundFont não tem o programa {programa}: as notas dele ficam mudas.");
                continue;
            }
            HashSet<(int Nota, int Vel)>? usadas = tocadas != null && tocadas.TryGetValue(programa, out var u) ? u : null;
            int b0 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p["phdr"].Ini + 38 * ph + 24));
            int b1 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p["phdr"].Ini + 38 * (ph + 1) + 24));
            List<Gen> pz = Zonas("pbag", "pgen", "pmod", b0, b1);
            Gen? pglobal = pz.Count > 0 && pz[0].Instrument == null ? pz[0] : null;
            foreach (Gen pzona in pz.Where(z => z.Instrument != null))
            {
                int inst = pzona.Instrument!.Value;
                if (inst >= nInst) continue;
                int i0 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p["inst"].Ini + 22 * inst + 20));
                int i1 = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p["inst"].Ini + 22 * (inst + 1) + 20));
                List<Gen> iz = Zonas("ibag", "igen", "imod", i0, i1);
                Gen? iglobal = iz.Count > 0 && iz[0].Sample == null ? iz[0] : null;
                var (pkA, pkB) = Faixa(pzona, pglobal, 43, 0, 127);
                var (pvA, pvB) = Faixa(pzona, pglobal, 44, 0, 127);
                foreach (Gen z in iz.Where(z => z.Sample != null))
                {
                    int s = z.Sample!.Value;
                    if (s >= nSmp) continue;
                    var (kA, kB) = Faixa(z, iglobal, 43, 0, 127);
                    var (vA, vB) = Faixa(z, iglobal, 44, 0, 127);
                    kA = Math.Max(kA, pkA);
                    kB = Math.Min(kB, pkB);
                    vA = Math.Max(vA, pvA);
                    vB = Math.Min(vB, pvB);
                    if (kA > kB || vA > vB) continue;
                    if (usadas != null && !usadas.Any(x => x.Nota >= kA && x.Nota <= kB && x.Vel >= vA && x.Vel <= vB)) continue;
                    // os geradores: o padrão, a zona global do instrumento, a zona; e os do preset somados
                    short[] g = GeradoresPadrao();
                    if (iglobal != null) foreach (var (k, v) in iglobal.V) if (k < Gens) g[k] = v;
                    foreach (var (k, v) in z.V) if (k < Gens) g[k] = v;
                    var soma = new Dictionary<int, short>();
                    if (pglobal != null) foreach (var (k, v) in pglobal.V) soma[k] = v;
                    foreach (var (k, v) in pzona.V) soma[k] = v;
                    foreach (var (k, v) in soma)
                        if (k < Gens && !NaoSomam.Contains(k)) g[k] = (short)Math.Clamp(g[k] + v, short.MinValue, short.MaxValue);
                    int sh = p["shdr"].Ini + 46 * s;
                    uint ini = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(sh + 20)), fim = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(sh + 24));
                    uint li = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(sh + 28)), lf = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(sh + 32));
                    int taxa = (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(sh + 36));
                    int raizAmostra = d[sh + 40];
                    int correcao = (sbyte)d[sh + 41];
                    // os deslocamentos dos endereços (finos + grossos de 32768 amostras)
                    long ini2 = ini + g[0] + 32768L * g[4], fim2 = fim + g[1] + 32768L * g[12];
                    long li2 = li + g[2] + 32768L * g[45], lf2 = lf + g[3] + 32768L * g[50];
                    long total = smpl.Tam / 2;
                    if (ini2 < 0 || fim2 > total || fim2 <= ini2 || taxa <= 0) continue;
                    if (!mapaAmostra.TryGetValue(s, out int ai))
                    {
                        int n = (int)(fim2 - ini2);
                        double q = 1;
                        int liR = (int)Math.Max(0, li2 - ini2), lfR = (int)Math.Max(0, lf2 - ini2);
                        bool comLaco = (g[54] & 1) != 0 && lfR > liR && lfR <= n;
                        if (reduzir && taxa > TaxaReduzida)
                        {
                            // o fator: a taxa de 24000 Hz; com laço, o comprimento novo do laço inteiro (o tom não muda)
                            q = (double)TaxaReduzida / taxa;
                            if (comLaco) q = Math.Max(1, Math.Round((lfR - liR) * q)) / (lfR - liR);
                            n = Math.Max(1, (int)Math.Round(n * q));
                        }
                        // reduzir: a cauda longa sai (o prato e o piano soam segundos; numa música de jogo 1,2 s bastam, com
                        // um fade no fim); com laço, o que vem depois do fim do laço (ele repete até a nota soltar)
                        int corte = n;
                        if (reduzir)
                            corte = comLaco ? Math.Min(n, (int)Math.Round(lfR * q) + 1) : Math.Min(n, (int)(CaudaMax * taxa * q));
                        if (bytes + 2L * corte > limiteBytes)
                        {
                            if (!cheio) avisos.Add($"As amostras passaram de {limiteBytes / 1024 / 1024} MB: o resto dos instrumentos fica mudo.");
                            cheio = true;
                            continue;
                        }
                        short[] pcm;
                        if (q == 1)
                        {
                            pcm = new short[n];
                            for (int k = 0; k < n; k++) pcm[k] = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(smpl.Ini + 2 * (int)(ini2 + k)));
                        }
                        else
                        {
                            int n0 = (int)(fim2 - ini2);
                            var orig = new short[n0];
                            for (int k = 0; k < n0; k++) orig[k] = BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(smpl.Ini + 2 * (int)(ini2 + k)));
                            pcm = Reamostrar(orig, q, comLaco ? liR : -1, lfR, n);
                        }
                        if (corte < pcm.Length)
                        {
                            Array.Resize(ref pcm, corte);
                            if (!comLaco)
                            {
                                int fade = Math.Min(corte, (int)(0.04 * taxa * q));
                                for (int k = 0; k < fade; k++) pcm[corte - 1 - k] = (short)(pcm[corte - 1 - k] * (double)k / fade);
                            }
                        }
                        ai = amostras.Count;
                        amostras.Add(new Ps2MusicaAmostra(Nome20(d, sh), pcm, q == 1 ? taxa : (int)Math.Round(taxa * q)));
                        mapaAmostra[s] = ai;
                        escalaAmostra[s] = q;
                        bytes += 2L * pcm.Length;
                    }
                    int raiz = g[58] >= 0 ? g[58] : raizAmostra;
                    g[52] = (short)(g[52] + correcao); // a correção da amostra vai na afinação fina
                    int modo = g[54] & 3, classe = Math.Clamp((int)g[57], 0, 127);
                    foreach (int k in new[] { 0, 1, 2, 3, 4, 12, 45, 50, 54, 57, 58 }) g[k] = 0; // já usados aqui
                    // os moduladores: os padrão, trocados pelos idênticos do instrumento (a zona global e depois a zona);
                    // os do preset (a global e a zona) vão somados no fim
                    var lista = new List<Ps2MusicaMod>(ModsPadrao);
                    if (iglobal != null) JuntarMods(lista, iglobal.Mods);
                    JuntarMods(lista, z.Mods);
                    var dop = new List<Ps2MusicaMod>();
                    if (pglobal != null) JuntarMods(dop, pglobal.Mods);
                    JuntarMods(dop, pzona.Mods);
                    lista.AddRange(dop);
                    string chave = string.Join(";", lista);
                    if (!listas.TryGetValue(chave, out int modIni))
                    {
                        modIni = mods.Count;
                        mods.AddRange(lista);
                        listas[chave] = modIni;
                    }
                    double esc = escalaAmostra.GetValueOrDefault(s, 1);
                    int laIni = (int)Math.Round(Math.Max(0, li2 - ini2) * esc), laFim = (int)Math.Round(Math.Max(0, lf2 - ini2) * esc);
                    if (esc != 1) laFim = Math.Min(amostras[ai].Pcm.Length, laIni + (int)Math.Round((Math.Max(0, lf2 - ini2) - Math.Max(0, li2 - ini2)) * esc));
                    zonas.Add(new Ps2MusicaZona((byte)programa, (byte)kA, (byte)kB, (byte)vA, (byte)vB, ai, raiz,
                        laIni, laFim, modo == 2 ? 0 : modo, classe, g, modIni, lista.Count));
                }
            }
        }
        return (zonas, amostras, mods);
    }

    /// <summary>A taxa para onde as amostras descem quando não cabem (a saída do PS2 é de 24000 Hz: acima disso ele não toca).</summary>
    public const int TaxaReduzida = 24000;
    /// <summary>Quando não cabe: o máximo de cada amostra sem laço, em segundos.</summary>
    public const double CaudaMax = 1.2;

    /// <summary>
    /// A amostra no tamanho novo (o fator q &lt; 1), com o filtro passa-baixa (o sinc com a janela de Hann, o corte na metade
    /// da taxa nova) para não sobrar o que daria chiado. Com laço (de li a lf), o que passa do fim volta pelo começo do laço.
    /// </summary>
    private static short[] Reamostrar(short[] x, double q, int li, int lf, int n)
    {
        const int Meio = 8; // os pontos do filtro de cada lado, na taxa nova
        int lenLaco = lf - li;
        double Ler(long i)
        {
            if (li >= 0 && i >= lf) i = li + (i - lf) % lenLaco;
            return x[Math.Clamp(i, 0, x.Length - 1)];
        }
        var y = new short[n];
        double raio = Meio / q; // em amostras da original
        for (int j = 0; j < n; j++)
        {
            double c = j / q, soma = 0, peso = 0;
            long a = (long)Math.Ceiling(c - raio), b = (long)Math.Floor(c + raio);
            for (long i = a; i <= b; i++)
            {
                double t = (i - c) * q; // na taxa nova
                double sinc = t == 0 ? 1 : Math.Sin(Math.PI * t) / (Math.PI * t);
                double w = 0.5 + 0.5 * Math.Cos(Math.PI * t / Meio);
                double k = sinc * w;
                soma += k * Ler(i);
                peso += k;
            }
            y[j] = (short)Math.Clamp(Math.Round(peso != 0 ? soma / peso : 0), short.MinValue, short.MaxValue);
        }
        return y;
    }

    /// <summary>
    /// Os presets do SoundFont (o cabeçalho phdr, 38 bytes cada: o nome de 20, o preset e o banco): o programa (0..127 do banco
    /// 0; 128 = a bateria, o preset 0 do banco 128) e o nome, para escolher o instrumento.
    /// </summary>
    public static List<(int Programa, string Nome)> Presets(byte[] d)
    {
        if (d.Length < 12 || Encoding.ASCII.GetString(d, 0, 4) != "RIFF" || Encoding.ASCII.GetString(d, 8, 4) != "sfbk")
            throw new InvalidDataException("Não é um SoundFont 2 (falta o \"RIFF sfbk\").");
        var top = Pedacos(d, 12, Math.Min(d.Length, 8 + BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(4))));
        if (!top.TryGetValue("LIST-pdta", out var pdta)) throw new InvalidDataException("O SoundFont não tem a lista pdta.");
        var p = Pedacos(d, pdta.Ini, pdta.Ini + pdta.Tam);
        if (!p.TryGetValue("phdr", out var phdr)) throw new InvalidDataException("O SoundFont não tem o pedaço phdr.");
        var r = new List<(int, string)>();
        for (int i = 0; i < phdr.Tam / 38 - 1; i++)
        {
            int o = phdr.Ini + 38 * i;
            int preset = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(o + 20)), banco = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(o + 22));
            int prog = banco == 0 && preset < 128 ? preset : banco == 128 && preset == 0 ? 128 : -1;
            if (prog < 0) continue;
            string nome = Encoding.ASCII.GetString(d, o, 20).Split(' ')[0].Trim();
            if (!r.Any(x => x.Item1 == prog)) r.Add((prog, nome));
        }
        return [.. r.OrderBy(x => x.Item1)];
    }

    // ------------------------------------------------------------------ o projeto

    public const string PastaMusica = "assets/musica";

    /// <summary>O SoundFont livre padrão (tools/soundfonts/FluidR3_GM.sf2, MIT; baixado por tools/ps2_setup/soundfont.py),
    /// procurado a partir da pasta dada e da pasta do programa. Nulo se não foi baixado.</summary>
    public static string? SoundFontPadrao(string? startDir = null)
    {
        foreach (string? start in new[] { startDir, AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
            for (DirectoryInfo? d = start != null ? new DirectoryInfo(start) : null; d != null; d = d.Parent)
            {
                string f = Path.Combine(d.FullName, "tools", "soundfonts", "FluidR3_GM.sf2");
                if (File.Exists(f)) return f;
            }
        return null;
    }

    /// <summary>As extensões das faixas em áudio (item 42a): o Studio converte para Vorbis de 24000 Hz.</summary>
    public static readonly string[] ExtensoesAudio = [".ogg", ".wav", ".mp3", ".flac"];
    /// <summary>O máximo de todas as faixas em áudio juntas no ELF (o Vorbis já convertido).</summary>
    public const int MaxBytesAudio = 8 * 1024 * 1024;

    private static bool EhMidi(string f) => f.EndsWith(".mid", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".midi", StringComparison.OrdinalIgnoreCase);
    private static bool EhAudio(string f) => ExtensoesAudio.Any(e => f.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    /// <summary>Todas as faixas do projeto (os .mid e os áudios de assets/musica), na ordem do nome: a primeira toca ao ligar.</summary>
    public static List<string> Faixas(string projectDir)
    {
        string pasta = Path.Combine(projectDir, PastaMusica);
        if (!Directory.Exists(pasta)) return [];
        return Directory.EnumerateFiles(pasta).Where(f => EhMidi(f) || EhAudio(f)).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// A faixa em áudio no formato da engine (musica_audio.c): Vorbis, 24000 Hz, estéreo, pelo FFmpeg do projeto; o
    /// resultado fica no cache do projeto (pelo SHA-256 do arquivo). Null com o motivo em problemas.
    /// </summary>
    public static byte[]? AudioParaPs2(string projectDir, string arquivo, List<string> problemas)
    {
        byte[] origem = File.ReadAllBytes(arquivo);
        string chave = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(origem))[..16];
        string cache = Path.Combine(projectDir, "cache", $"ps2_musica_{chave}.ogg");
        if (File.Exists(cache)) return File.ReadAllBytes(cache);
        string? ffmpeg = Video.Editing.Ffmpeg.Find(projectDir);
        if (ffmpeg == null)
        {
            problemas.Add($"Música: falta o FFmpeg (tools/ffmpeg) para converter {Path.GetFileName(arquivo)} (a faixa ficou de fora).");
            return null;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
        string tmp = cache + ".tmp.ogg";
        string? erro = Video.Editing.Ffmpeg.Run(ffmpeg, ["-y", "-v", "error", "-i", arquivo, "-vn", "-c:a", "libvorbis", "-ar", "24000", "-ac", "2", "-q:a", "3", tmp]);
        if (erro != null || !File.Exists(tmp) || new FileInfo(tmp).Length < 64)
        {
            problemas.Add($"Música: o FFmpeg não converteu {Path.GetFileName(arquivo)}: {erro} (a faixa ficou de fora).");
            if (File.Exists(tmp)) File.Delete(tmp);
            return null;
        }
        File.Move(tmp, cache, overwrite: true);
        return File.ReadAllBytes(cache);
    }

    /// <summary>Os .mid do projeto (assets/musica), na ordem do nome: cada um é uma faixa (a primeira toca ao ligar).</summary>
    public static List<string> Midis(string projectDir)
    {
        string pasta = Path.Combine(projectDir, PastaMusica);
        if (!Directory.Exists(pasta)) return [];
        return Directory.EnumerateFiles(pasta).Where(f => f.EndsWith(".mid", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".midi", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>O MIDI (o primeiro) e o SoundFont do projeto (assets/musica/*.mid e *.sf2); sem .sf2 no projeto, o SoundFont livre
    /// padrão (<see cref="SoundFontPadrao"/>). Nulo se falta um dos dois.</summary>
    public static (string Midi, string Sf2)? Fontes(string projectDir)
    {
        string pasta = Path.Combine(projectDir, PastaMusica);
        if (!Directory.Exists(pasta)) return null;
        string? mid = Directory.EnumerateFiles(pasta).Where(f => f.EndsWith(".mid", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".midi", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).FirstOrDefault();
        string? sf2 = Directory.EnumerateFiles(pasta, "*.sf2").Order(StringComparer.Ordinal).FirstOrDefault() ?? (mid != null ? SoundFontPadrao(projectDir) : null);
        return mid != null && sf2 != null ? (mid, sf2) : null;
    }

    /// <summary>Lê a música do projeto. Nulo se não tem (ou deu erro, em problemas).</summary>
    public static Ps2MusicaBanco? Ler(string projectDir, List<string> problemas)
    {
        var f = Fontes(projectDir);
        List<string> todas = Faixas(projectDir);
        if (todas.Count == 0) return null;
        if (f == null && todas.Any(EhMidi))
        {
            problemas.Add("Música: os .mid precisam de um SoundFont (um .sf2 em assets/musica ou o FluidR3_GM livre: python tools/ps2_setup/soundfont.py); as faixas MIDI ficaram de fora.");
            todas = todas.Where(EhAudio).ToList();
            if (todas.Count == 0) return null;
        }
        try
        {
            // as faixas (item 49i): cada .mid (os eventos juntos) e cada áudio (item 42a), na ordem do nome do arquivo
            var eventos = new List<Ps2MusicaEvento>();
            var faixas = new List<Ps2MusicaFaixa>();
            double seg = 0;
            long bytesAudio = 0;
            foreach (string mid in todas)
            {
                string nome = Path.GetFileNameWithoutExtension(mid);
                if (EhAudio(mid))
                {
                    if (faixas.Any(x => x.Nome == nome))
                    {
                        problemas.Add($"Música: duas faixas com o nome \"{nome}\" ({Path.GetFileName(mid)} ficou de fora).");
                        continue;
                    }
                    byte[]? ogg = AudioParaPs2(projectDir, mid, problemas);
                    if (ogg == null) continue;
                    if (bytesAudio + ogg.Length > MaxBytesAudio)
                    {
                        problemas.Add($"Música: as faixas em áudio passariam de {MaxBytesAudio / 1024 / 1024} MB no jogo ({Path.GetFileName(mid)} ficou de fora).");
                        continue;
                    }
                    bytesAudio += ogg.Length;
                    if (!Ps2Compositor.NomeDeFaixaValido(nome)) problemas.Add($"Música: o nome da faixa \"{nome}\" tem letras que o ps2.musica(nome) não aceita bem (use minúsculas, números e _); pelo número ainda toca.");
                    faixas.Add(new Ps2MusicaFaixa(nome, eventos.Count, 0, 0, ogg));
                    continue;
                }
                List<Ps2MusicaEvento> ev;
                double s;
                try
                {
                    (ev, s) = LerMidi(File.ReadAllBytes(mid));
                }
                catch (InvalidDataException e) when (faixas.Count > 0 || mid != f!.Value.Midi)
                {
                    problemas.Add($"Música: {Path.GetFileName(mid)}: {e.Message} (a faixa ficou de fora)");
                    continue;
                }
                catch (IndexOutOfRangeException)
                {
                    throw new InvalidDataException($"{Path.GetFileName(mid)}: o MIDI acaba no meio de um evento.");
                }
                if (!Ps2Compositor.NomeDeFaixaValido(nome)) problemas.Add($"Música: o nome da faixa \"{nome}\" tem letras que o ps2.musica(nome) não aceita bem (use minúsculas, números e _); pelo número ainda toca.");
                if (faixas.Count == 0) seg = s;
                faixas.Add(new Ps2MusicaFaixa(nome, eventos.Count, ev.Count, s, null, Compasso(File.ReadAllBytes(mid))));
                eventos.AddRange(ev);
            }
            // os programas usados (o programa atual de cada canal quando uma nota liga; o canal 10, índice 9, é a bateria) e
            // as notas e velocidades tocadas em cada um
            var prog = new int[16];
            var tocadas = new Dictionary<int, HashSet<(int, int)>>();
            foreach (Ps2MusicaEvento e in eventos)
            {
                if (e.Tipo == EvPrograma) prog[e.Canal] = e.D1;
                else if (e.Tipo == EvNotaLiga)
                {
                    int pr = e.Canal == 9 ? 128 : prog[e.Canal];
                    if (!tocadas.TryGetValue(pr, out var hs)) tocadas[pr] = hs = [];
                    hs.Add((e.D1, e.D2));
                }
            }
            if (faixas.Count == 0) return null;
            if (f == null || eventos.Count == 0) return new Ps2MusicaBanco(eventos, [], [], seg, [], "", faixas); // só áudio: sem SoundFont
            byte[] sf2 = File.ReadAllBytes(f.Value.Sf2);
            var avisos = new List<string>();
            var (zonas, amostras, mods) = LerSf2(sf2, tocadas.Keys.ToHashSet(), avisos, tocadas);
            if (avisos.Any(a => a.Contains("passaram de", StringComparison.Ordinal)))
            {
                // não coube: de novo com as amostras em 24000 Hz (a taxa da saída do PS2; o que passa dela ele não toca)
                avisos.Clear();
                (zonas, amostras, mods) = LerSf2(sf2, tocadas.Keys.ToHashSet(), avisos, tocadas, reduzir: true);
            }
            problemas.AddRange(avisos);
            return new Ps2MusicaBanco(eventos, zonas, amostras, seg, mods, f.Value.Sf2, faixas);
        }
        catch (InvalidDataException e)
        {
            problemas.Add($"Música: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// Gera <c>src/musica_ia.c</c> (ver musica.h): os eventos, as zonas e as amostras (PCM de 16 bits). Sem música, as
    /// tabelas vazias. Devolve o número de eventos.
    /// </summary>
    public static int Gerar(string projectDir, List<string> problemas)
    {
        Ps2MusicaBanco? b = Ler(projectDir, problemas);
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Musica.Gerar): a música do projeto (assets/musica: MIDI + SoundFont). Não edite. */\n");
        sb.Append("#include \"musica.h\"\n\n");
        var ev = b?.Eventos ?? [];
        var zs = b?.Zonas ?? [];
        var am = b?.Amostras ?? [];
        sb.Append(CultureInfo.InvariantCulture, $"const MusicaEvento g_MusicaEventos[{Math.Max(1, ev.Count)}] = {{");
        sb.Append(ev.Count == 0 ? "{ 0, 0, 0, 0, 0 }" : string.Join(",", ev.Select(e => string.Create(CultureInfo.InvariantCulture, $"{{{e.Amostra},{e.Tipo},{e.Canal},{e.D1},{e.D2}}}"))));
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_MusicaEventosCount = {ev.Count};\n");
        int pos = 0;
        var offs = new List<int>();
        foreach (Ps2MusicaAmostra a in am)
        {
            offs.Add(pos);
            pos += a.Pcm.Length;
        }
        sb.Append(CultureInfo.InvariantCulture, $"const short g_MusicaPcm[{Math.Max(1, pos)}] = {{");
        sb.Append(pos == 0 ? "0" : string.Join(",", am.SelectMany(a => a.Pcm).Select(v => v.ToString(CultureInfo.InvariantCulture))));
        sb.Append("};\n");
        sb.Append(CultureInfo.InvariantCulture, $"const MusicaAmostra g_MusicaAmostras[{Math.Max(1, am.Count)}] = {{");
        sb.Append(am.Count == 0 ? "{ 0, 0, 0 }" : string.Join(",", am.Select((a, i) => string.Create(CultureInfo.InvariantCulture, $"{{{offs[i]},{a.Pcm.Length},{a.Taxa}}}"))));
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_MusicaAmostrasCount = {am.Count};\n");
        sb.Append(CultureInfo.InvariantCulture, $"const MusicaZona g_MusicaZonas[{Math.Max(1, zs.Count)}] = {{");
        sb.Append(zs.Count == 0 ? "{ 0 }" : string.Join(",\n", zs.Select(z => string.Create(CultureInfo.InvariantCulture,
            $"{{{z.Programa},{z.NotaMin},{z.NotaMax},{z.VelMin},{z.VelMax},{z.Modo},{z.Classe},0,{z.Amostra},{z.Raiz},{z.LacoIni},{z.LacoFim},{z.ModIni},{z.ModN},{{{string.Join(",", z.G)}}}}}"))));
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_MusicaZonasCount = {zs.Count};\n");
        var ms = b?.Mods ?? [];
        sb.Append(CultureInfo.InvariantCulture, $"const MusicaMod g_MusicaMods[{Math.Max(1, ms.Count)}] = {{");
        sb.Append(ms.Count == 0 ? "{ 0 }" : string.Join(",", ms.Select(m => string.Create(CultureInfo.InvariantCulture,
            $"{{{m.Fonte},{m.Destino},{m.Quantia},{m.FonteQuantia},{m.Transformacao}}}"))));
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_MusicaModsCount = {ms.Count};\n");
        // as faixas (item 49i): o nome e os eventos de cada uma; as em áudio (item 42a) com o Vorbis delas
        var fx = b?.Faixas ?? [];
        for (int k = 0; k < fx.Count; k++)
        {
            if (fx[k].Ogg is not { } o) continue;
            sb.Append(CultureInfo.InvariantCulture, $"static const unsigned char s_ogg{k}[{o.Length}] __attribute__((aligned(16))) = {{");
            sb.Append(string.Join(",", o.Select(x => x.ToString(CultureInfo.InvariantCulture))));
            sb.Append("};\n");
        }
        sb.Append(CultureInfo.InvariantCulture, $"const MusicaFaixa g_MusicaFaixas[{Math.Max(1, fx.Count)}] = {{");
        // a lista vazia como { 0 }: vale com qualquer número de campos (o MusicaFaixa da cópia da engine num projeto mais
        // velho, sem o compasso do F45, recusava os 6 zeros: o Mesh Depth no gate da junção, 29/11)
        sb.Append(fx.Count == 0 ? "{ 0 }" :string.Join(",", fx.Select(x => string.Create(CultureInfo.InvariantCulture,
            $"{{\"{x.Nome.Replace("\\", "", StringComparison.Ordinal).Replace("\"", "", StringComparison.Ordinal)}\",{x.Ini},{x.N},{(x.Ogg != null ? $"s_ogg{fx.IndexOf(x)},{x.Ogg.Length}" : "0,0")},{x.Compasso}u}}"))));
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_MusicaFaixasCount = {fx.Count};\n");
        Directory.CreateDirectory(Path.Combine(projectDir, "src"));
        File.WriteAllText(Path.Combine(projectDir, "src", "musica_ia.c"), sb.ToString());
        return ev.Count;
    }
}
