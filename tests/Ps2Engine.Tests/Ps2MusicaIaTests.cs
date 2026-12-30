using System.Buffers.Binary;
using System.Text;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A música em áudio do PS2 (item 42a, a DT-111): o pedido ao ACE-Step (por um Python de mentira, que escreve o .wav)
/// vira assets/musica/&lt;nome&gt;.ogg, e as faixas em áudio entram junto das MIDI no musica_ia.c, convertidas pelo FFmpeg do
/// projeto para o Vorbis de 24000 Hz estéreo que o musica_audio.c toca. (A geração de verdade e o som no PS2 são das
/// rodadas do gate ps2: o MUSICAUDIO.)
/// </summary>
[Collection("Ps2")]
public sealed class Ps2MusicaIaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2musia_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2MusicaIaTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    /// <summary>1 s de lá 440 Hz em WAV de 48000 Hz estéreo (como o ACE-Step grava).</summary>
    private static byte[] Wav()
    {
        const int taxa = 48000, n = taxa;
        var d = new byte[44 + n * 4];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(d, 0);
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(4), d.Length - 8);
        Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(d, 8);
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(22), 2);
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(24), taxa);
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(28), taxa * 4);
        BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(32), 4);
        BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(34), 16);
        Encoding.ASCII.GetBytes("data").CopyTo(d, 36);
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(40), n * 4);
        for (int i = 0; i < n; i++)
        {
            short v = (short)(12000 * Math.Sin(2 * Math.PI * 440 * i / taxa));
            BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(44 + 4 * i), v);
            BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(46 + 4 * i), v);
        }
        return d;
    }

    /// <summary>O Python do ACE-Step de mentira: confere o pedido e escreve o .wav no 3º argumento.</summary>
    private sealed class AceFalso : IIaExecutor
    {
        public string Pedido { get; private set; } = "";

        public Task<IaExecucao> RodarAsync(string programa, IReadOnlyList<string> argumentos, IReadOnlyDictionary<string, string>? ambiente, TimeSpan limite,
            CancellationToken cancelar, Action<string>? linha = null)
        {
            Pedido = File.ReadAllText(argumentos[1]);
            File.WriteAllBytes(argumentos[2], Wav());
            linha?.Invoke("ACESTEP OK 1 s em 3 s");
            return Task.FromResult(new IaExecucao(0, "ACESTEP modelo carregado em 40 s\nACESTEP OK 1 s em 3 s\n", "", false));
        }
    }

    /// <summary>A taxa e os canais do cabeçalho de identificação do Vorbis ("\x01vorbis", a versão, os canais, a taxa).</summary>
    private static (int Canais, int Taxa) Vorbis(byte[] ogg)
    {
        byte[] marca = [1, (byte)'v', (byte)'o', (byte)'r', (byte)'b', (byte)'i', (byte)'s'];
        int i = ogg.AsSpan().IndexOf(marca);
        Assert.True(i >= 0, "o arquivo não tem o cabeçalho do Vorbis");
        return (ogg[i + 11], BinaryPrimitives.ReadInt32LittleEndian(ogg.AsSpan(i + 12)));
    }

    [Fact]
    public async Task AceStepRequestBecomesAnOggTrackOfTheProject()
    {
        // um repositório de mentira com o ACE-Step "instalado" (os arquivos que o Falta confere)
        string repo = Path.Combine(_dir, "repo");
        foreach (string f in new[] { "tools/ia/acestep/py/Scripts/python.exe", "tools/ia_workers/acestep_musica.py", "tools/ia/acestep/codigo/checkpoints/acestep-v15-turbo/model.safetensors" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(repo, f))!);
            File.WriteAllText(Path.Combine(repo, f), "");
        }
        Assert.NotEmpty(new Ps2MusicaIa(_dir, new AceFalso()).Falta()); // sem a instalação, diz o que falta
        var falso = new AceFalso();
        var ia = new Ps2MusicaIa(repo, falso);
        Assert.Empty(ia.Falta());
        string p = Ps2Projeto.Criar(_f, _dir, "JogoMusicaIa");
        Assert.False((await ia.GerarAsync(p, "Nome Ruim", new PedidoMusicaIa { Descricao = "x" })).Ok);
        Assert.False((await ia.GerarAsync(p, "trilha", new PedidoMusicaIa { Descricao = " " })).Ok);
        Assert.False((await ia.GerarAsync(p, "trilha", new PedidoMusicaIa { Descricao = "x", Segundos = 999 })).Ok);
        var linhas = new List<string>();
        Ps2MusicaIaGerada r = await ia.GerarAsync(p, "trilha", new PedidoMusicaIa { Descricao = Ps2MusicaIa.Climas[0].Descricao, Segundos = 30, Semente = 5 }, linhas.Add);
        Assert.True(r.Ok, r.Mensagem);
        Assert.Equal("trilha.ogg", Path.GetFileName(r.Arquivo));
        Assert.True(File.Exists(Path.Combine(p, "assets", "musica", "trilha.ogg")), r.Mensagem);
        Assert.Contains("ps2.musica(\"trilha\")", r.Mensagem, StringComparison.Ordinal);
        Assert.Contains("\"segundos\":30", falso.Pedido, StringComparison.Ordinal);
        Assert.Contains("\"semente\":5", falso.Pedido, StringComparison.Ordinal);
        Assert.Contains("horror", falso.Pedido, StringComparison.Ordinal);
        Assert.Contains("ACESTEP OK 1 s em 3 s", linhas);
        Assert.Equal(2, Vorbis(File.ReadAllBytes(r.Arquivo!)).Canais);
    }

    [Fact]
    public void AudioTracksGoNextToTheMidiOnesConvertedFor24000Hz()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoFaixasAudio");
        string pasta = Path.Combine(p, "assets", "musica");
        Directory.CreateDirectory(pasta);
        // a faixa em áudio "abertura" (um .wav de 48000 Hz) e a MIDI "batalha" (a de teste do modelo, com o SoundFont dele)
        File.WriteAllBytes(Path.Combine(pasta, "abertura.wav"), Wav());
        File.Copy(Path.Combine(_f.Modelos, "modelo3d", "teste", "musica_teste.mid"), Path.Combine(pasta, "batalha.mid"));
        File.Copy(Path.Combine(_f.Modelos, "modelo3d", "teste", "musica_teste.sf2"), Path.Combine(pasta, "teste.sf2"));
        var problemas = new List<string>();
        Ps2MusicaBanco b = Ps2Musica.Ler(p, problemas)!;
        Assert.True(problemas.Count == 0, string.Join(" | ", problemas));
        Assert.Equal(["abertura", "batalha"], b.Faixas!.Select(x => x.Nome));
        Ps2MusicaFaixa a = b.Faixas![0], m = b.Faixas[1];
        Assert.NotNull(a.Ogg);
        Assert.Null(m.Ogg);
        Assert.Equal((0, 0, 6), (a.N, m.Ini, m.N)); // a de áudio não tem eventos; a MIDI tem os 6 dela
        Assert.Equal((2, 24000), Vorbis(a.Ogg!)); // o que o musica_audio.c aceita
        Assert.Single(Directory.GetFiles(Path.Combine(p, "cache"), "ps2_musica_*.ogg")); // a conversão no cache
        Ps2Musica.Gerar(p, problemas);
        string c = File.ReadAllText(Path.Combine(p, "src", "musica_ia.c"));
        Assert.Contains($"static const unsigned char s_ogg0[{a.Ogg!.Length}] __attribute__((aligned(16))) = {{", c, StringComparison.Ordinal);
        Assert.Contains($"const MusicaFaixa g_MusicaFaixas[2] = {{{{\"abertura\",0,0,s_ogg0,{a.Ogg.Length},0u}},{{\"batalha\",0,6,0,0,{m.Compasso}u}}}};", c, StringComparison.Ordinal);
        // só áudio, sem MIDI: não precisa de SoundFont
        File.Delete(Path.Combine(pasta, "batalha.mid"));
        File.Delete(Path.Combine(pasta, "teste.sf2"));
        problemas.Clear();
        Ps2MusicaBanco s = Ps2Musica.Ler(p, problemas)!;
        Assert.Equal(("abertura", 0), (Assert.Single(s.Faixas!).Nome, s.Zonas.Count));
    }
}
