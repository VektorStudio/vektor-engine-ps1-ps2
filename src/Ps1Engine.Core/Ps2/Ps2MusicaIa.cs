using System.Globalization;
using System.Text.Json;
using Ps1Engine.Core.Producao;

namespace Ps1Engine.Core.Ps2;

/// <summary>O pedido de uma música à IA: a descrição (em inglês o modelo entende melhor), a duração, o andamento, o tom e a semente.</summary>
public sealed class PedidoMusicaIa
{
    public string Descricao { get; set; } = "";
    public int Segundos { get; set; } = 60;
    /// <summary>0 = o modelo escolhe.</summary>
    public int Bpm { get; set; }
    /// <summary>Ex.: "A minor"; vazio = o modelo escolhe.</summary>
    public string Tom { get; set; } = "";
    public int Semente { get; set; } = 1;
}

/// <summary>O que a geração deu: o arquivo da faixa no projeto e a mensagem.</summary>
public sealed record Ps2MusicaIaGerada(bool Ok, string? Arquivo, string Mensagem);

/// <summary>
/// A música por IA (item 42a, a DT-111): o ACE-Step 1.5 (MIT; a música gerada pode ser usada comercialmente) gera uma
/// faixa instrumental de áudio pela descrição, no Python de <c>tools/ia/acestep/py</c> (o instalador é o
/// <c>tools/ia_workers/instalar_acestep.sh</c>), pelo trabalhador <c>tools/ia_workers/acestep_musica.py</c>, na CPU
/// (uma faixa de 1 min leva uns 3 min). A faixa vai para <c>assets/musica/&lt;nome&gt;.ogg</c> e, no build, vira uma
/// faixa em áudio do jogo (Ps2Musica, musica_audio.c): no Lua, <c>ps2.musica("nome")</c>.
/// </summary>
public sealed class Ps2MusicaIa
{
    public const int SegundosMin = 10, SegundosMax = 240;

    /// <summary>As descrições prontas para cada clima de jogo (o ACE-Step entende melhor em inglês).</summary>
    public static IReadOnlyList<(string Nome, string Descricao)> Climas { get; } =
    [
        ("terror", "dark ambient horror soundtrack, slow eerie strings, distant music box, low drones, unsettling, instrumental"),
        ("suspense", "tense suspense game music, pizzicato strings, heartbeat drum, rising tension, instrumental"),
        ("ação", "fast action video game music, driving drums, electric guitar riffs, synth bass, energetic, instrumental"),
        ("calmo", "calm peaceful village theme, acoustic guitar, flute, soft strings, warm, instrumental"),
        ("menu", "mysterious main menu theme, ambient synth pads, slow arpeggio, atmospheric, instrumental"),
        ("chefe", "epic boss battle music, orchestral brass, choir, timpani, heavy drums, intense, instrumental"),
        ("vitória", "triumphant victory fanfare, brass, snare drum, uplifting, short, instrumental"),
    ];

    private readonly IaFerramentas _ia;
    private readonly IIaExecutor _x;

    public Ps2MusicaIa(string repoRoot, IIaExecutor executor)
        : this(IaFerramentas.DoAmbienteOuRepositorio(repoRoot), executor)
    {
    }

    public Ps2MusicaIa(IaFerramentas ia, IIaExecutor executor)
    {
        _ia = ia;
        _x = executor;
    }

    public string Python => Path.Combine(_ia.Root, "acestep", "py", "Scripts", "python.exe");
    public string Trabalhador => Path.Combine(_ia.Workers, "acestep_musica.py");
    public string Pesos => Path.Combine(_ia.Root, "acestep", "codigo", "checkpoints", "acestep-v15-turbo", "model.safetensors");

    /// <summary>O que falta para gerar; vazio = pronto.</summary>
    public List<string> Falta()
    {
        var r = new List<string>();
        if (!File.Exists(Python) || !File.Exists(Pesos)) r.Add("o ACE-Step (sh tools/ia_workers/instalar_acestep.sh: ~12 GB)");
        if (!File.Exists(Trabalhador)) r.Add("o trabalhador tools/ia_workers/acestep_musica.py");
        return r;
    }

    /// <summary>Gera a faixa e grava em assets/musica/&lt;nome&gt;.ogg (ou .wav sem o FFmpeg).</summary>
    public async Task<Ps2MusicaIaGerada> GerarAsync(string projectDir, string nome, PedidoMusicaIa p, Action<string>? linha = null, CancellationToken ct = default)
    {
        if (!Ps2Compositor.NomeDeFaixaValido(nome)) return new(false, null, "O nome da faixa vai de 1 a 24 letras minúsculas, números ou _ (é o que o ps2.musica usa).");
        if (string.IsNullOrWhiteSpace(p.Descricao)) return new(false, null, "Descreva a música (o clima, os instrumentos, o ritmo).");
        if (p.Segundos is < SegundosMin or > SegundosMax) return new(false, null, $"A duração vai de {SegundosMin} a {SegundosMax} s.");
        if (p.Bpm != 0 && p.Bpm is < 30 or > 300) return new(false, null, "O andamento vai de 30 a 300 BPM (0 = o modelo escolhe).");
        List<string> falta = Falta();
        if (falta.Count > 0) return new(false, null, "Falta: " + string.Join("; ", falta) + ".");
        string tmp = Path.Combine(Path.GetTempPath(), "ps2musicaia_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmp);
        try
        {
            string pedido = Path.Combine(tmp, "pedido.json"), wav = Path.Combine(tmp, "musica.wav");
            File.WriteAllText(pedido, JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["descricao"] = p.Descricao.Trim(), ["segundos"] = p.Segundos, ["bpm"] = p.Bpm, ["tom"] = p.Tom.Trim(), ["semente"] = p.Semente, ["dispositivo"] = "auto",
            }));
            // a duração na CPU: ~3 s de trabalho por segundo de música, mais o modelo carregando
            TimeSpan limite = TimeSpan.FromMinutes(10 + p.Segundos / 6.0);
            var amb = new Dictionary<string, string> { ["PS1_IA_DIR"] = _ia.Root, ["PYTHONIOENCODING"] = "utf-8" };
            IaExecucao r = await _x.RodarAsync(Python, [Trabalhador, pedido, wav], amb, limite, ct, linha).ConfigureAwait(false);
            if (r.Estourou) return new(false, null, $"O ACE-Step passou de {limite.TotalMinutes:0} min e foi parado.");
            if (r.Saida != 0 || !File.Exists(wav))
            {
                string erro = (r.Erros + "\n" + r.Texto).Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("ACESTEP", StringComparison.Ordinal) || l.Contains("Error", StringComparison.Ordinal)) ?? $"saiu com {r.Saida}";
                return new(false, null, "O ACE-Step não gerou a música: " + erro);
            }
            string pasta = Path.Combine(projectDir, Ps2Musica.PastaMusica);
            Directory.CreateDirectory(pasta);
            foreach (string velho in Ps2Musica.ExtensoesAudio.Select(e => Path.Combine(pasta, nome + e)).Where(File.Exists)) File.Delete(velho);
            string destino = Path.Combine(pasta, nome + ".ogg");
            string? ffmpeg = Video.Editing.Ffmpeg.Find(projectDir);
            string? erroConv = ffmpeg == null ? "sem o FFmpeg" : Video.Editing.Ffmpeg.Run(ffmpeg, ["-y", "-v", "error", "-i", wav, "-c:a", "libvorbis", "-q:a", "5", destino]);
            if (erroConv != null || !File.Exists(destino))
            {
                destino = Path.Combine(pasta, nome + ".wav"); // sem o FFmpeg, o .wav (o build converte quando tiver o FFmpeg)
                File.Copy(wav, destino, overwrite: true);
            }
            string aviso = erroConv != null ? $" Ficou em .wav (não converteu para .ogg: {erroConv})." : "";
            return new(true, destino, string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(destino)}: {p.Segundos} s de música (no Lua: ps2.musica(\"{nome}\")).{aviso}"));
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch (IOException) { }
        }
    }
}
