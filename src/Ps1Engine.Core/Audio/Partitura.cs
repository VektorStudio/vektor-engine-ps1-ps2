using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Core.Audio;

/// <summary>Uma nota da partitura: a altura (MIDI, 60 = dó central), o começo e a duração em passos (semicolcheias) e a força.</summary>
public sealed class PartituraNota
{
    public int Nota { get; set; } = 60;
    public int Inicio { get; set; }
    public int Duracao { get; set; } = 4;
    public int Vel { get; set; } = 100;

    public PartituraNota Clone() => new() { Nota = Nota, Inicio = Inicio, Duracao = Duracao, Vel = Vel };
}

/// <summary>Uma faixa da partitura: um instrumento do SoundFont (programa 0..127; 128 = a bateria), o volume e o pan (0..127).</summary>
public sealed class PartituraFaixa
{
    public string Nome { get; set; } = "Faixa";
    public int Programa { get; set; }
    public int Volume { get; set; } = 100;
    public int Pan { get; set; } = 64;
    public bool Mudo { get; set; }
    public List<PartituraNota> Notas { get; set; } = [];

    public bool Bateria => Programa == 128;
}

/// <summary>
/// A música composta no Studio do PS1 (22/10, o 3º item de "tudo dentro da engine"): até <see cref="MaxFaixas"/> faixas de
/// instrumentos do SoundFont, as notas numa grade de semicolcheias (4/4), o andamento e se repete. Fica em
/// <c>compositor/&lt;nome&gt;.ps1mus.json</c>; o <see cref="SintetizadorSf2"/> (a conta do musica.c do PS2) toca e grava o WAV,
/// que entra no <c>music.json</c> como uma faixa de CD do jogo (o build converte para CD-DA). Sai também em MIDI.
/// </summary>
public sealed class Partitura
{
    public const int MaxFaixas = 8, PassosPorCompasso = 16, BpmMin = 40, BpmMax = 220, CompassosMin = 1, CompassosMax = 128;
    public const string Pasta = "compositor", Extensao = ".ps1mus.json";

    public string Titulo { get; set; } = "Música nova";
    public int Bpm { get; set; } = 100;
    public int Compassos { get; set; } = 8;
    /// <summary>Repete no jogo: grava o laço emendado (o rabo do fim soa por cima do começo, como no jogo).</summary>
    public bool Laco { get; set; } = true;
    public List<PartituraFaixa> Faixas { get; set; } = [];

    public int Passos => Compassos * PassosPorCompasso;

    /// <summary>Quanto dura um passo (semicolcheia) no tempo de 48000 Hz dos eventos.</summary>
    public double AmostrasPorPasso => 48000.0 * 60.0 / (Bpm * 4.0);

    public double Segundos => Passos * 60.0 / (Bpm * 4.0);

    private static readonly JsonSerializerOptions Opcoes = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static bool NomeValido(string nome) =>
        nome.Length is > 0 and <= 24 && nome.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_');

    public static string Caminho(string projectDir, string nome) => Path.Combine(projectDir, Pasta, nome + Extensao);

    /// <summary>As partituras do projeto (os nomes).</summary>
    public static List<string> Lista(string projectDir)
    {
        string d = Path.Combine(projectDir, Pasta);
        return Directory.Exists(d)
            ? [.. Directory.GetFiles(d, "*" + Extensao).Select(f => Path.GetFileName(f)[..^Extensao.Length]).Order(StringComparer.Ordinal)]
            : [];
    }

    public static Partitura Abrir(string projectDir, string nome) =>
        Normalizar(JsonSerializer.Deserialize<Partitura>(File.ReadAllText(Caminho(projectDir, nome)), Opcoes) ?? new Partitura());

    public void Salvar(string projectDir, string nome)
    {
        if (!NomeValido(nome)) throw new ArgumentException("O nome da música vai de 1 a 24 letras minúsculas, números ou _.");
        Normalizar(this);
        string arq = Caminho(projectDir, nome);
        Directory.CreateDirectory(Path.GetDirectoryName(arq)!);
        File.WriteAllText(arq, JsonSerializer.Serialize(this, Opcoes));
    }

    /// <summary>Uma cópia funda (para gravar o som em outra linha de execução enquanto a tela mexe).</summary>
    public static Partitura DeCopia(Partitura p) => JsonSerializer.Deserialize<Partitura>(JsonSerializer.Serialize(p, Opcoes), Opcoes)!;

    /// <summary>Os valores fora da faixa voltam para dentro (o arquivo pode ter sido mexido à mão).</summary>
    public static Partitura Normalizar(Partitura p)
    {
        p.Bpm = Math.Clamp(p.Bpm, BpmMin, BpmMax);
        p.Compassos = Math.Clamp(p.Compassos, CompassosMin, CompassosMax);
        if (p.Faixas.Count > MaxFaixas) p.Faixas = p.Faixas.Take(MaxFaixas).ToList();
        foreach (PartituraFaixa f in p.Faixas)
        {
            f.Programa = Math.Clamp(f.Programa, 0, 128);
            f.Volume = Math.Clamp(f.Volume, 0, 127);
            f.Pan = Math.Clamp(f.Pan, 0, 127);
            f.Notas = [.. f.Notas.Where(n => n.Inicio >= 0 && n.Inicio < p.Passos && n.Duracao > 0)
                .Select(n => { n.Nota = Math.Clamp(n.Nota, 0, 127); n.Vel = Math.Clamp(n.Vel, 1, 127); n.Duracao = Math.Min(n.Duracao, p.Passos - n.Inicio); return n; })
                .OrderBy(n => n.Inicio).ThenBy(n => n.Nota)];
        }
        return p;
    }

    /// <summary>O canal MIDI de cada faixa: a bateria no 10 (o 9 contando do 0); as outras nos canais livres em ordem.</summary>
    public int[] Canais()
    {
        var c = new int[Faixas.Count];
        int livre = 0;
        for (int i = 0; i < Faixas.Count; i++)
        {
            if (Faixas[i].Bateria)
            {
                c[i] = 9;
                continue;
            }
            if (livre == 9) livre++;
            c[i] = livre++;
        }
        return c;
    }

    /// <summary>
    /// Os eventos para o sintetizador (o formato do <see cref="Ps2Musica.LerMidi"/>, no tempo de 48000 Hz), a partir de
    /// <paramref name="deslocamento"/> passos: em 0 o instrumento, o volume, o pan e o reverb de cada canal; depois as notas
    /// (o desliga antes do liga no mesmo instante, para a nota repetida não ser cortada).
    /// </summary>
    public List<Ps2MusicaEvento> Eventos(int deslocamento = 0, bool controles = true)
    {
        var ev = new List<(long T, int Ordem, Ps2MusicaEvento E)>();
        int[] canais = Canais();
        long T(int passo) => (long)Math.Round((passo + deslocamento) * AmostrasPorPasso);
        for (int i = 0; i < Faixas.Count; i++)
        {
            PartituraFaixa f = Faixas[i];
            if (f.Mudo) continue;
            byte ch = (byte)canais[i];
            if (controles)
            {
                long t0 = T(0);
                if (!f.Bateria) ev.Add((t0, 0, new((uint)t0, Ps2Musica.EvPrograma, ch, (byte)f.Programa, 0)));
                ev.Add((t0, 0, new((uint)t0, Ps2Musica.EvControle, ch, 7, (byte)f.Volume)));
                ev.Add((t0, 0, new((uint)t0, Ps2Musica.EvControle, ch, 10, (byte)f.Pan)));
                ev.Add((t0, 0, new((uint)t0, Ps2Musica.EvControle, ch, 91, (byte)(f.Bateria ? 30 : 50))));
            }
            foreach (PartituraNota n in f.Notas)
            {
                long a = T(n.Inicio), b = T(Math.Min(n.Inicio + n.Duracao, Passos));
                ev.Add((a, 2, new((uint)a, Ps2Musica.EvNotaLiga, ch, (byte)n.Nota, (byte)n.Vel)));
                ev.Add((b, 1, new((uint)b, Ps2Musica.EvNotaDesliga, ch, (byte)n.Nota, 0)));
            }
        }
        return [.. ev.OrderBy(x => x.T).ThenBy(x => x.Ordem).Select(x => x.E)];
    }

    // ------------------------------------------------------------------ o som

    private static readonly Dictionary<string, byte[]> CacheSf2 = new(StringComparer.OrdinalIgnoreCase);

    private static byte[] LerSf2(string sf2)
    {
        lock (CacheSf2)
        {
            if (!CacheSf2.TryGetValue(sf2, out byte[]? d)) CacheSf2[sf2] = d = File.ReadAllBytes(sf2);
            return d;
        }
    }

    /// <summary>Os instrumentos do SoundFont (o programa e o nome), para escolher.</summary>
    public static List<(int Programa, string Nome)> Instrumentos(string sf2) => Ps2Musica.Presets(LerSf2(sf2));

    /// <summary>
    /// Toca a partitura no sintetizador e devolve o estéreo de 16 bits na taxa pedida. Com <see cref="Laco"/>, toca duas
    /// vezes e fica com a segunda: o rabo do fim (o reverb, as notas que ainda soam) entra por cima do começo, como no
    /// jogo repetindo, e o laço emenda sem estalo. Sem laço, mais 3 s para o rabo.
    /// </summary>
    public (short[] Pcm, List<string> Avisos, int Notas) Renderizar(string sf2, int taxa = 44100)
    {
        var avisos = new List<string>();
        var programas = new HashSet<int>(Faixas.Where(f => !f.Mudo && f.Notas.Count > 0).Select(f => f.Programa));
        var (zonas, amostras, mods) = Ps2Musica.LerSf2(LerSf2(sf2), programas, avisos, limiteBytes: long.MaxValue);
        var sint = new SintetizadorSf2(zonas, amostras, mods, taxa);
        if (!Laco) return (sint.Tocar(Eventos(), Segundos + 3), avisos, sint.Notas);
        var ev = Eventos();
        ev.AddRange(Eventos(Passos, controles: false));
        short[] duas = sint.Tocar(ev, 2 * Segundos);
        long uma = (long)Math.Ceiling(Segundos * taxa);
        short[] pcm = new short[2 * uma];
        Array.Copy(duas, duas.Length - pcm.Length, pcm, 0, pcm.Length);
        return (pcm, avisos, sint.Notas / 2);
    }

    /// <summary>O WAV (PCM de 16 bits estéreo) do som.</summary>
    public static byte[] Wav(short[] estereo, int taxa)
    {
        int dados = estereo.Length * 2;
        var b = new byte[44 + dados];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(b, 0);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), 36 + dados);
        Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(b, 8);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(22), 2);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(24), taxa);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(28), taxa * 4);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(32), 4);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(34), 16);
        Encoding.ASCII.GetBytes("data").CopyTo(b, 36);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(40), dados);
        for (int i = 0; i < estereo.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(44 + 2 * i), estereo[i]);
        return b;
    }

    /// <summary>
    /// Grava o WAV em <c>audio/musicas/&lt;nome&gt;.wav</c> e põe (ou atualiza) a faixa no <c>music.json</c>, com o id em
    /// maiúsculas (até 8). O build converte para a faixa de CD como as outras. Devolve o id da faixa.
    /// </summary>
    public string PorNoJogo(string projectDir, string nome, string sf2, List<string> avisos)
    {
        if (!NomeValido(nome)) throw new ArgumentException("O nome da música vai de 1 a 24 letras minúsculas, números ou _.");
        var (pcm, av, _) = Renderizar(sf2);
        avisos.AddRange(av);
        string rel = $"audio/musicas/{nome}.wav";
        string arq = Path.Combine(projectDir, rel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(arq)!);
        File.WriteAllBytes(arq, Wav(pcm, 44100));
        MusicFile mf = MusicFile.Load(projectDir);
        string id = new string(nome.ToUpperInvariant().Where(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_').ToArray());
        id = id.Length > 8 ? id[..8] : id;
        MusicTrackDef? t = mf.Tracks.Find(x => x.Id == id);
        if (t == null)
        {
            if (mf.Tracks.Count >= MusicFile.MaxTracks) throw new InvalidOperationException($"O music.json já tem {MusicFile.MaxTracks} músicas.");
            t = new MusicTrackDef { Id = id, Order = mf.Tracks.Count == 0 ? 0 : mf.Tracks.Max(x => x.Order) + 1 };
            mf.Tracks.Add(t);
        }
        t.Title = Titulo;
        t.Source = rel;
        t.Loop = Laco;
        t.Genre = "Compositor";
        t.Style = "Composta no Studio";
        t.Start = 0;
        t.Length = 0;
        t.FadeIn = 0;
        t.FadeOut = Laco ? 0 : 2;
        mf.Save(projectDir);
        return id;
    }

    // ------------------------------------------------------------------ MIDI

    /// <summary>A partitura em MIDI (tipo 1, 480 por batida): uma trilha de andamento e uma por faixa.</summary>
    public byte[] Midi()
    {
        const int div = 480, porPasso = div / 4;
        int fim = Passos * porPasso;
        var saida = new List<byte>(Encoding.ASCII.GetBytes("MThd"));
        int n = Faixas.Count + 1;
        saida.AddRange(new byte[] { 0, 0, 0, 6, 0, 1, (byte)(n >> 8), (byte)n, div >> 8, div & 0xFF });
        int us = 60_000_000 / Bpm;
        byte[] titulo = Encoding.UTF8.GetBytes(Titulo.Length > 100 ? Titulo[..100] : Titulo);
        saida.AddRange(Trilha([
            (0, 0, [0xFF, 0x03, (byte)titulo.Length, .. titulo]),
            (0, 1, [0xFF, 0x51, 0x03, (byte)(us >> 16), (byte)(us >> 8), (byte)us]),
            (0, 2, [0xFF, 0x58, 0x04, 4, 2, 24, 8]),
        ], fim));
        int[] canais = Canais();
        for (int i = 0; i < Faixas.Count; i++)
        {
            PartituraFaixa f = Faixas[i];
            byte ch = (byte)canais[i];
            var ev = new List<(int, int, byte[])>();
            byte[] nm = Encoding.UTF8.GetBytes(f.Nome.Length > 100 ? f.Nome[..100] : f.Nome);
            ev.Add((0, 0, [0xFF, 0x03, (byte)nm.Length, .. nm]));
            if (!f.Bateria) ev.Add((0, 1, [(byte)(0xC0 | ch), (byte)f.Programa]));
            ev.Add((0, 2, [(byte)(0xB0 | ch), 7, (byte)f.Volume]));
            ev.Add((0, 3, [(byte)(0xB0 | ch), 10, (byte)f.Pan]));
            int ordem = 10;
            foreach (PartituraNota nota in f.Notas)
            {
                int a = nota.Inicio * porPasso, b = Math.Min(nota.Inicio + nota.Duracao, Passos) * porPasso;
                ev.Add((a, 1_000_000 + ordem, [(byte)(0x90 | ch), (byte)nota.Nota, (byte)nota.Vel]));
                ev.Add((b, ordem, [(byte)(0x80 | ch), (byte)nota.Nota, 0]));
                ordem++;
            }
            // o fim exato da música: o volume de novo no último tick (o leitor da engine termina no último evento)
            ev.Add((fim, int.MaxValue, [(byte)(0xB0 | ch), 7, (byte)f.Volume]));
            saida.AddRange(Trilha(ev, fim));
        }
        return [.. saida];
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

    private static void Vlq(List<byte> o, int v)
    {
        Span<byte> t = stackalloc byte[5];
        int n = 0;
        t[n++] = (byte)(v & 0x7F);
        while ((v >>= 7) > 0) t[n++] = (byte)(0x80 | (v & 0x7F));
        for (int i = n - 1; i >= 0; i--) o.Add(t[i]);
    }

    /// <summary>
    /// Uma partitura a partir de um MIDI (o do compositor de ideias ou um arquivo): as notas de cada canal viram uma faixa,
    /// alinhadas na grade de semicolcheias no andamento dado; o instrumento, o volume e o pan vêm dos eventos do canal.
    /// </summary>
    public static Partitura DeMidi(byte[] midi, int bpm, string titulo)
    {
        var (eventos, segundos) = Ps2Musica.LerMidi(midi);
        var p = new Partitura { Titulo = titulo, Bpm = Math.Clamp(bpm, BpmMin, BpmMax) };
        double porPasso = p.AmostrasPorPasso;
        p.Compassos = Math.Clamp((int)Math.Ceiling(segundos * 48000.0 / porPasso / PassosPorCompasso - 1e-6), CompassosMin, CompassosMax);
        var porCanal = new SortedDictionary<int, PartituraFaixa>();
        var abertas = new Dictionary<(int, int), (int Inicio, int Vel)>();
        PartituraFaixa Faixa(int ch) => porCanal.TryGetValue(ch, out var f) ? f
            : porCanal[ch] = new PartituraFaixa { Nome = ch == 9 ? "Bateria" : $"Canal {ch + 1}", Programa = ch == 9 ? 128 : 0 };
        foreach (Ps2MusicaEvento e in eventos)
        {
            int ch = e.Canal & 15, passo = (int)Math.Round(e.Amostra / porPasso);
            switch (e.Tipo)
            {
                case Ps2Musica.EvPrograma when ch != 9: Faixa(ch).Programa = e.D1; break;
                case Ps2Musica.EvControle when e.D1 == 7: Faixa(ch).Volume = e.D2; break;
                case Ps2Musica.EvControle when e.D1 == 10: Faixa(ch).Pan = e.D2; break;
                case Ps2Musica.EvNotaLiga:
                    abertas[(ch, e.D1)] = (passo, e.D2);
                    Faixa(ch);
                    break;
                case Ps2Musica.EvNotaDesliga:
                    if (abertas.Remove((ch, e.D1), out var ab))
                        Faixa(ch).Notas.Add(new PartituraNota { Nota = e.D1, Inicio = ab.Inicio, Duracao = Math.Max(1, passo - ab.Inicio), Vel = ab.Vel });
                    break;
            }
        }
        p.Faixas = [.. porCanal.Values.Where(f => f.Notas.Count > 0).Take(MaxFaixas)];
        return Normalizar(p);
    }
}
