using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Ps2;

/// <summary>O que pedir ao compositor: o estilo, o tom (0 = dó ... 11 = si), o andamento, os compassos (4/4) e a semente.</summary>
public sealed class PedidoMusica
{
    public string Estilo { get; set; } = "calmo";
    public int Tom { get; set; }
    /// <summary>0 = o andamento do estilo.</summary>
    public int Bpm { get; set; }
    public int Compassos { get; set; } = 16;
    public int Semente { get; set; } = 1;
}

/// <summary>A música composta: o MIDI (tipo 1), as notas, a duração e o resumo para mostrar.</summary>
public sealed record MusicaComposta(byte[] Midi, int Notas, double Segundos, int Bpm, string Resumo);

/// <summary>
/// O compositor de músicas do jogo (item 49i), com código próprio (sem IA e sem pacote novo): uma música em laço no MIDI
/// geral (General MIDI), que o Ps2Musica leva para o PS2 com os instrumentos do SoundFont. Cada estilo tem a escala, as
/// progressões de acordes, os instrumentos, o andamento e o padrão da bateria dele; a melodia sai de um motivo de um
/// compasso repetido e variado pelas seções (A A' B A''), puxada para as notas do acorde nos tempos fortes; o baixo, a
/// harmonia (o acorde segurado, em arpejo ou em batidas) e a bateria com as viradas no fim das seções. A mesma semente
/// dá a mesma música; o fim cai exatamente no fim do último compasso (o laço emenda sem buraco).
/// </summary>
public static partial class Ps2Compositor
{
    public const int Divisao = 480, CompassosMin = 4, CompassosMax = 128, BpmMin = 40, BpmMax = 220;
    public static IReadOnlyList<string> Estilos { get; } = ["terror", "suspense", "acao", "calmo", "menu", "chefe", "vitoria"];
    public static IReadOnlyList<string> NomesTons { get; } = ["dó", "dó#", "ré", "ré#", "mi", "fá", "fá#", "sol", "sol#", "lá", "lá#", "si"];

    private static readonly int[] Maior = [0, 2, 4, 5, 7, 9, 11], Menor = [0, 2, 3, 5, 7, 8, 10], MenorH = [0, 2, 3, 5, 7, 8, 11],
                                  Dorico = [0, 2, 3, 5, 7, 9, 10], Frigio = [0, 1, 3, 5, 7, 8, 10];

    /// <summary>Como a harmonia toca: o acorde segurado, em arpejo (colcheias) ou em batidas (semínimas).</summary>
    private enum Harmonia { Segurada, Arpejo, Batidas }

    private sealed record Estilo(string Nome, string Descricao, int Bpm, int[] Escala, int[][] Progressoes, int Melodia, int Acordes, int Baixo,
        Harmonia Modo, int Bateria, double Densidade, int OitavaMelodia, string Clima);

    /// <summary>
    /// Os estilos (os programas do General MIDI começam do 0). Os instrumentos são os leves no FluidR3_GM (medidos: o coro
    /// 52, as cordas 48 e o piano 0 passam de 3 MB cada nas notas da música; o pad de coro 91, as cordas de sintetizador
    /// 50, a flauta 73 e a tuba 58 ficam em centenas de KB ou menos), para várias faixas caberem juntas nos 6 MB do PS2.
    /// </summary>
    private static readonly Dictionary<string, Estilo> Tabela = new(StringComparer.Ordinal)
    {
        ["terror"] = new("terror", "lenta, no modo frígio, a caixinha de música sobre o pad arqueado e o contrabaixo, um tambor surdo de vez em quando",
            62, Frigio, [[0, 1, 0, 5], [0, 0, 1, 4], [0, 5, 1, 0]], 10, 92, 43, Harmonia.Segurada, 1, 0.35, 5, "sombria"),
        ["suspense"] = new("suspense", "em menor, o vibrafone, as cordas em pizzicato repetindo e o bumbo como um coração",
            84, Menor, [[0, 5, 0, 4], [0, 3, 5, 4], [0, 0, 3, 4]], 11, 45, 32, Harmonia.Arpejo, 2, 0.45, 5, "tensa"),
        ["acao"] = new("acao", "rápida, em dórico, o lead de sintetizador, a guitarra distorcida, o baixo de sintetizador e a bateria de rock",
            142, Dorico, [[0, 5, 6, 4], [0, 6, 5, 6], [0, 3, 6, 4]], 81, 30, 38, Harmonia.Batidas, 3, 0.9, 5, "agitada"),
        ["calmo"] = new("calmo", "em maior, a flauta sobre o arpejo da harpa, o baixo acústico e uma bateria leve",
            92, Maior, [[0, 4, 5, 3], [0, 5, 3, 4], [0, 3, 0, 4]], 73, 46, 32, Harmonia.Arpejo, 4, 0.6, 5, "tranquila"),
        ["menu"] = new("menu", "em menor, um pad e um arpejo de sintetizador, sem bateria",
            100, Menor, [[0, 5, 3, 4], [0, 3, 5, 6], [0, 5, 6, 4]], 80, 89, 38, Harmonia.Arpejo, 0, 0.5, 5, "misteriosa"),
        ["chefe"] = new("chefe", "rápida, em menor harmônica, os trombones sobre o coro, a tuba e a bateria pesada",
            150, MenorH, [[0, 5, 1, 4], [0, 0, 5, 4], [0, 3, 1, 4]], 57, 91, 58, Harmonia.Batidas, 5, 0.8, 4, "épica"),
        ["vitoria"] = new("vitoria", "em maior, a fanfarra de trompetes sobre as cordas, a tuba e a caixa marcial",
            120, Maior, [[0, 3, 4, 0], [0, 4, 3, 4], [0, 5, 3, 4]], 56, 50, 58, Harmonia.Batidas, 6, 0.7, 5, "alegre"),
    };

    [GeneratedRegex("^[a-z0-9_]{1,24}$")]
    private static partial Regex NomeValido();

    /// <summary>O texto do estilo para a tela.</summary>
    public static string Descrever(string estilo) => Tabela.TryGetValue(estilo, out Estilo? e) ? $"{e.Clima}: {e.Descricao} ({e.Bpm} BPM)" : "";

    /// <summary>O nome da faixa (o do arquivo .mid, o que o ps2.musica usa): letras minúsculas, números e _, até 24.</summary>
    public static bool NomeDeFaixaValido(string nome) => NomeValido().IsMatch(nome);

    /// <summary>Compõe a música. ArgumentException se o pedido está fora dos limites.</summary>
    public static MusicaComposta Compor(PedidoMusica p)
    {
        if (!Tabela.TryGetValue(p.Estilo, out Estilo? e)) throw new ArgumentException($"O estilo \"{p.Estilo}\" não existe (vale {string.Join(", ", Estilos)}).");
        if (p.Compassos is < CompassosMin or > CompassosMax) throw new ArgumentException($"Os compassos vão de {CompassosMin} a {CompassosMax}.");
        int bpm = p.Bpm == 0 ? e.Bpm : p.Bpm;
        if (bpm is < BpmMin or > BpmMax) throw new ArgumentException($"O andamento vai de {BpmMin} a {BpmMax} BPM.");
        int tom = ((p.Tom % 12) + 12) % 12;
        var r = new Random(p.Semente);
        int[] prog = e.Progressoes[r.Next(e.Progressoes.Length)];
        int compasso = 4 * Divisao;
        // os acordes de cada compasso: a progressão de 4 repetida; nas seções B (a 3ª de cada 4 seções), a progressão
        // começa no 4º grau, para variar
        var graus = new int[p.Compassos];
        for (int c = 0; c < p.Compassos; c++)
        {
            int secao = c / 4 % 4;
            graus[c] = secao == 2 ? prog[(c + 2) % 4] : prog[c % 4];
        }
        var melodia = new List<Nota>();
        var acordes = new List<Nota>();
        var baixo = new List<Nota>();
        var bateria = new List<Nota>();
        int raiz = 12 * e.OitavaMelodia + tom; // a nota do tom na oitava da melodia (60 = dó central)
        // o motivo: o ritmo (em semicolcheias) e os passos de um compasso
        List<(int Ini, int Dur, int Passo)> motivo = Motivo(r, e.Densidade);
        int ultima = Grau(e.Escala, raiz, 0);
        for (int c = 0; c < p.Compassos; c++)
        {
            int ini = c * compasso, secao = c / 4 % 4;
            int[] acorde = Acorde(e.Escala, tom + 12 * (e.OitavaMelodia - 1), graus[c]);
            // a melodia: o motivo (na seção B, o motivo de trás para frente nos passos); o tempo forte vai para a nota do
            // acorde mais perto; o último compasso termina na tônica (o laço volta ao começo)
            bool b = secao == 2, final = c == p.Compassos - 1;
            int transposicao = secao == 1 ? 1 : secao == 3 ? -1 : 0;
            for (int k = 0; k < motivo.Count; k++)
            {
                var (mi, md, passo) = motivo[k];
                if (secao == 3 && c % 4 == 3 && mi >= 8) break; // o fim da frase respira
                int alvo = Andar(e.Escala, raiz, ultima, (b ? -passo : passo) + transposicao);
                if (mi % 4 == 0) alvo = Perto(acorde, alvo);
                if (final && k == motivo.Count - 1) alvo = Perto([raiz, raiz + 12, raiz - 12], alvo);
                alvo = Math.Clamp(alvo, raiz - 7, raiz + 19);
                int vel = 88 + (mi % 4 == 0 ? 12 : 0) + r.Next(-6, 7);
                melodia.Add(new Nota(ini + mi * Divisao / 4, md * Divisao / 4, alvo, vel));
                ultima = alvo;
            }
            // a harmonia
            switch (e.Modo)
            {
                case Harmonia.Segurada:
                    foreach (int n in acorde) acordes.Add(new Nota(ini, compasso, n, 62));
                    break;
                case Harmonia.Arpejo:
                    for (int k = 0; k < 8; k++) acordes.Add(new Nota(ini + k * Divisao / 2, Divisao / 2, acorde[k % 4 == 3 ? 1 : k % 4] + (k >= 4 ? 12 : 0), 64 + r.Next(-5, 6)));
                    break;
                case Harmonia.Batidas:
                    for (int k = 0; k < 4; k++)
                        foreach (int n in acorde) acordes.Add(new Nota(ini + k * Divisao, Divisao * 3 / 4, n, k % 2 == 0 ? 78 : 66));
                    break;
            }
            // o baixo: a raiz do acorde duas oitavas abaixo; mais notas nos estilos rápidos
            int nb = acorde[0] - 12;
            if (e.Bpm >= 130)
                for (int k = 0; k < 8; k++) baixo.Add(new Nota(ini + k * Divisao / 2, Divisao / 2 - 20, k == 7 ? acorde[2] - 12 : nb, k % 2 == 0 ? 100 : 86));
            else if (e.Modo == Harmonia.Segurada) baixo.Add(new Nota(ini, compasso, nb, 80));
            else
            {
                baixo.Add(new Nota(ini, Divisao * 2, nb, 92));
                baixo.Add(new Nota(ini + 2 * Divisao, Divisao * 2, r.Next(2) == 0 ? nb : acorde[2] - 12, 84));
            }
            Bateria(bateria, e.Bateria, ini, c, p.Compassos, r);
        }
        int fim = p.Compassos * compasso;
        int notas = melodia.Count + acordes.Count + baixo.Count + bateria.Count;
        byte[] midi = Escrever(bpm, fim, e, [
            ("melodia", 0, e.Melodia, 100, 64, melodia),
            ("harmonia", 1, e.Acordes, 78, 44, acordes),
            ("baixo", 2, e.Baixo, 96, 76, baixo),
            ("bateria", 9, 0, 90, 64, bateria),
        ]);
        double seg = p.Compassos * 4 * 60.0 / bpm;
        string resumo = $"{e.Nome} em {NomesTons[tom]} {(e.Escala == Maior ? "maior" : "menor")}, {bpm} BPM, {p.Compassos} compassos ({seg:0.#} s em laço), {notas} notas: {e.Descricao}.";
        return new MusicaComposta(midi, notas, seg, bpm, resumo);
    }

    /// <summary>Compõe e grava em assets/musica/&lt;nome&gt;.mid (a faixa &lt;nome&gt; do jogo). Devolve o caminho.</summary>
    public static (string Caminho, MusicaComposta Musica) Salvar(string projectDir, string nome, PedidoMusica p)
    {
        if (!NomeDeFaixaValido(nome)) throw new ArgumentException("O nome da faixa vai de 1 a 24 letras minúsculas, números ou _ (é o que o ps2.musica usa).");
        MusicaComposta m = Compor(p);
        string pasta = Path.Combine(projectDir, Ps2Musica.PastaMusica);
        Directory.CreateDirectory(pasta);
        string arq = Path.Combine(pasta, nome + ".mid");
        File.WriteAllBytes(arq, m.Midi);
        return (arq, m);
    }

    private readonly record struct Nota(int Ini, int Dur, int Altura, int Vel);

    /// <summary>O ritmo do motivo em semicolcheias (início, duração) e o passo na escala de cada nota.</summary>
    private static List<(int Ini, int Dur, int Passo)> Motivo(Random r, double densidade)
    {
        var m = new List<(int, int, int)>();
        int t = 0;
        while (t < 16)
        {
            // mais densidade = mais colcheias e semicolcheias; menos = mínimas e semínimas
            int[] durs = densidade >= 0.8 ? [2, 2, 1, 1, 4] : densidade >= 0.5 ? [2, 4, 2, 4, 8] : [4, 8, 4, 8, 16];
            int d = Math.Min(durs[r.Next(durs.Length)], 16 - t);
            int passo = r.Next(10) switch { < 3 => 0, < 6 => 1, < 8 => -1, 8 => 2, _ => -2 };
            // a pausa às vezes (não na primeira nota)
            if (t > 0 && r.Next(6) == 0) t += d;
            else
            {
                m.Add((t, d, passo));
                t += d;
            }
        }
        return m;
    }

    /// <summary>A nota do grau g (pode passar de 7: as oitavas de cima) da escala a partir da raiz.</summary>
    private static int Grau(int[] escala, int raiz, int g)
    {
        int o = (int)Math.Floor(g / 7.0);
        return raiz + 12 * o + escala[g - 7 * o];
    }

    /// <summary>O grau da escala mais perto de uma nota (a nota já está na escala, ou cai para a de baixo).</summary>
    private static int GrauDe(int[] escala, int raiz, int nota)
    {
        int rel = nota - raiz, o = (int)Math.Floor(rel / 12.0), s = rel - 12 * o, g = 0;
        for (int i = 0; i < 7; i++)
            if (escala[i] <= s) g = i;
        return 7 * o + g;
    }

    private static int Andar(int[] escala, int raiz, int de, int passos) => Grau(escala, raiz, GrauDe(escala, raiz, de) + passos);

    /// <summary>O acorde (a tríade e a 7ª) do grau, com a raiz na oitava dada.</summary>
    private static int[] Acorde(int[] escala, int raiz, int grau) =>
        [Grau(escala, raiz, grau), Grau(escala, raiz, grau + 2), Grau(escala, raiz, grau + 4), Grau(escala, raiz, grau + 6)];

    private static int Perto(int[] notas, int alvo)
    {
        int melhor = notas[0], dist = int.MaxValue;
        foreach (int n0 in notas)
            for (int o = -24; o <= 24; o += 12)
            {
                int n = n0 + o, d = Math.Abs(n - alvo);
                if (d < dist)
                {
                    dist = d;
                    melhor = n;
                }
            }
        return melhor;
    }

    /// <summary>A bateria (o canal 10 do General MIDI: 35/36 bumbo, 38 caixa, 42 chimbal fechado, 46 aberto, 49 prato,
    /// 41/45/47 tons) do compasso c pelo padrão do estilo; a virada no último compasso de cada seção de 4.</summary>
    private static void Bateria(List<Nota> b, int padrao, int ini, int c, int total, Random r)
    {
        int s = Divisao / 4; // a semicolcheia
        void N(int passo, int nota, int vel) => b.Add(new Nota(ini + passo * s, s, nota, Math.Clamp(vel + r.Next(-6, 7), 1, 127)));
        bool virada = c % 4 == 3 && padrao is not (0 or 1 or 2 or 4), inicioSecao = c % 4 == 0;
        switch (padrao)
        {
            case 1: // terror: o tambor surdo no começo de cada 2 compassos
                if (c % 2 == 0) N(0, 41, 70);
                break;
            case 2: // suspense: o coração
                N(0, 36, 84);
                N(3, 36, 64);
                N(8, 36, 84);
                N(11, 36, 64);
                break;
            case 3: // rock
                foreach (int k in new[] { 0, 8, 10 }) N(k, 36, 108);
                foreach (int k in new[] { 4, 12 }) N(k, 38, 104);
                for (int k = 0; k < 16; k += 2) N(k, 42, 72);
                break;
            case 4: // leve
                for (int k = 0; k < 16; k += 4) N(k, 42, 56);
                N(0, 36, 70);
                N(8, 36, 64);
                N(12, 37, 58);
                break;
            case 5: // pesada
                foreach (int k in new[] { 0, 3, 6, 8, 11, 14 }) N(k, 36, 112);
                foreach (int k in new[] { 4, 12 }) N(k, 38, 110);
                for (int k = 0; k < 16; k += 2) N(k, 42, 76);
                break;
            case 6: // marcial
                N(0, 36, 96);
                N(8, 36, 90);
                foreach (int k in new[] { 4, 12, 14, 15 }) N(k, 38, 92);
                break;
        }
        if (padrao is 3 or 5 or 6 && inicioSecao && c > 0) N(0, 49, 100);
        if (virada && c < total - 1)
        {
            // a virada: os tons descendo no último tempo (as notas da bateria normal dali saem)
            b.RemoveAll(n => n.Ini >= ini + 12 * s && n.Ini < ini + 16 * s);
            int[] tons = [50, 47, 45, 41];
            for (int k = 0; k < 4; k++) N(12 + k, tons[k], 96 + 4 * k);
        }
    }

    // ------------------------------------------------------------------ o arquivo MIDI (Standard MIDI File 1.0, tipo 1)

    private static void Vlq(List<byte> o, int v)
    {
        Span<byte> t = stackalloc byte[5];
        int n = 0;
        t[n++] = (byte)(v & 0x7F);
        while ((v >>= 7) > 0) t[n++] = (byte)(0x80 | (v & 0x7F));
        for (int i = n - 1; i >= 0; i--) o.Add(t[i]);
    }

    private static byte[] Trilha(List<(int Tick, int Ordem, byte[] Dados)> ev, int fim)
    {
        ev.Sort((a, b) => a.Tick != b.Tick ? a.Tick.CompareTo(b.Tick) : a.Ordem.CompareTo(b.Ordem));
        var o = new List<byte>();
        int ant = 0;
        foreach (var (t, _, d) in ev)
        {
            Vlq(o, t - ant);
            o.AddRange(d);
            ant = t;
        }
        Vlq(o, Math.Max(0, fim - ant));
        o.AddRange(new byte[] { 0xFF, 0x2F, 0x00 });
        var r = new List<byte>(Encoding.ASCII.GetBytes("MTrk"));
        var tam = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(tam, o.Count);
        r.AddRange(tam);
        r.AddRange(o);
        return [.. r];
    }

    private static byte[] Escrever(int bpm, int fim, Estilo e, (string Nome, int Canal, int Programa, int Volume, int Pan, List<Nota> Notas)[] partes)
    {
        var saida = new List<byte>(Encoding.ASCII.GetBytes("MThd"));
        saida.AddRange(new byte[] { 0, 0, 0, 6, 0, 1, 0, (byte)(partes.Length + 1), Divisao >> 8, Divisao & 0xFF });
        // a trilha 0: o andamento, o compasso 4/4 e o nome
        int us = 60_000_000 / bpm;
        byte[] nome = Encoding.UTF8.GetBytes("Vektor Engine: " + e.Nome);
        var t0 = new List<(int, int, byte[])>
        {
            (0, 0, [0xFF, 0x03, (byte)nome.Length, .. nome]),
            (0, 1, [0xFF, 0x51, 0x03, (byte)(us >> 16), (byte)(us >> 8), (byte)us]),
            (0, 2, [0xFF, 0x58, 0x04, 4, 2, 24, 8]),
        };
        saida.AddRange(Trilha(t0, fim));
        foreach (var (pn, canal, prog, vol, pan, notas) in partes)
        {
            byte ch = (byte)canal;
            var ev = new List<(int, int, byte[])>();
            int ordem = 0;
            byte[] np = Encoding.UTF8.GetBytes(pn);
            ev.Add((0, ordem++, [0xFF, 0x03, (byte)np.Length, .. np]));
            if (canal != 9) ev.Add((0, ordem++, [(byte)(0xC0 | ch), (byte)prog]));
            ev.Add((0, ordem++, [(byte)(0xB0 | ch), 7, (byte)vol]));
            ev.Add((0, ordem++, [(byte)(0xB0 | ch), 10, (byte)pan]));
            ev.Add((0, ordem++, [(byte)(0xB0 | ch), 91, (byte)(canal == 9 ? 30 : 50)]));
            foreach (Nota n in notas)
            {
                int alt = Math.Clamp(n.Altura, 0, 127), ini = Math.Min(n.Ini, fim), dur = Math.Max(1, Math.Min(n.Ini + n.Dur, fim) - ini);
                if (ini >= fim) continue;
                // o desliga antes do liga no mesmo tick (a ordem negativa), para a nota repetida não ser cortada
                ev.Add((ini, 1_000_000 + ordem, [(byte)(0x90 | ch), (byte)alt, (byte)Math.Clamp(n.Vel, 1, 127)]));
                ev.Add((ini + dur, ordem, [(byte)(0x80 | ch), (byte)alt, 0]));
                ordem++;
            }
            // o fim exato do laço: o volume de novo no último tick (o leitor da engine termina no último evento)
            ev.Add((fim, int.MaxValue, [(byte)(0xB0 | ch), 7, (byte)vol]));
            saida.AddRange(Trilha(ev, fim));
        }
        return [.. saida];
    }
}
