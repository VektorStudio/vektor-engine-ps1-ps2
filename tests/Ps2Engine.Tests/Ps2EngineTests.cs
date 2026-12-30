using EngineTests.Comum;
using System.Numerics;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Textures;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A engine de PS2 (separada da do PS1): o projeto de PS2 (criar, a marca, os modelos da Produção IA em C), o perfil de
/// PS2 da esteira de IA (mais faces, textura de 256 cores, voz a 24000 Hz) e, se as ferramentas estiverem instaladas,
/// compilar com o ps2dev e rodar no Play! lendo os autotestes.
/// O teste que roda no Play! precisa do processador e da placa de vídeo livres (com as IAs reais e os builds do PS1
/// em paralelo, o emulador fica lento e não chega ao quadro 300): por isso a classe roda no grupo sem paralelismo.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2EngineTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2teste_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2EngineTests()
    {
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    private static IaOrquestrador Orq(string projeto, IaExecutorFalso x) => new(projeto, IaFerramentas.DoRepositorio(Raiz.Repo()), x);

    [Fact]
    public void NewProjectIsMarkedPs2AndKeepsTheTemplate()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoTeste");
        Assert.True(Ps2Projeto.EhPs2(p));
        Assert.Equal("PS2", Ps2Projeto.Info(p)!.Plataforma);
        Assert.Equal("modelo3d", Ps2Projeto.Info(p)!.Modelo);
        foreach (string f in new[] { "Makefile", "src/main.c", "src/mundo.c", "src/mundo.h", "src/modelos_ia.h", "src/modelos_ia.c" })
        {
            Assert.True(File.Exists(Path.Combine(p, f)), f);
        }
        Assert.False(Directory.Exists(Path.Combine(p, "build"))); // nada compilado vem junto
        Assert.Throws<IOException>(() => Ps2Projeto.Criar(_f, _dir, "JogoTeste")); // nunca sobrescreve
        Assert.Throws<ArgumentException>(() => Ps2Projeto.Criar(_f, _dir, "a/b"));
        // um projeto de PS1 não é de PS2, e a esteira escolhe o perfil pela marca
        Assert.False(Ps2Projeto.EhPs2(_dir));
        Assert.Same(IaPerfil.Ps1, IaPerfil.Do(_dir));
        Assert.Same(IaPerfil.Ps2, IaPerfil.Do(p));
    }

    [Fact]
    public void TemplateGeneratedFilesAreExactlyWhatTheGeneratorsWrite()
    {
        // o modelo traz os arquivos gerados prontos (o gate ps2 compila sem o C#): têm de ser os mesmos do gerador
        string p = Ps2Projeto.Criar(_f, _dir, "JogoGerado");
        // E1 (28/11): o Criar põe o scripts/jogo.lua com o PERCURSO (o GddInicial); o modelo não tem script, e o
        // script_jogo.c dele é o de um projeto sem jogo.lua
        File.Delete(Path.Combine(p, "scripts", "jogo.lua"));
        string src = Path.Combine(_f.Modelos, "modelo3d", "src");
        var problemas = new List<string>();
        Assert.Equal(0, Ps2Projeto.GerarModelos(p, problemas));
        Assert.Equal(0, Ps2Projeto.GerarSons(p, problemas));
        int letras = Ps2Projeto.GerarFonte(p, problemas);
        Assert.Equal(0, Ps2Projeto.GerarScript(p, problemas));
        Assert.Equal(0, Ps2Projeto.GerarVideos(p, false, problemas));
        Assert.Equal(0, Ps2Musica.Gerar(p, problemas));
        Assert.Equal(0, Ps2Personagem.Gerar(p, problemas));
        Assert.Equal(0, Ps2Sprites.Gerar(p, problemas));
        Assert.Equal(0, Ps2Avisos.GerarC(p));
        Assert.Empty(problemas);
        Assert.True(letras > 100, $"{letras} letras");
        foreach (string f in new[] { "modelos_ia.c", "sons_ia.c", "fonte_ps2.c", "script_jogo.c", "video_intro.c", "musica_ia.c", "personagem_ia.c", "sprites_ia.c", "avisos_ia.c" })
        {
            Assert.Equal(File.ReadAllText(Path.Combine(src, f)), File.ReadAllText(Path.Combine(p, "src", f)));
        }
        // a fonte: o texto de teste com acento vai em UTF-8 (octal) e acende os pixels de cor cheia contados no atlas
        string fonte = File.ReadAllText(Path.Combine(p, "src", "fonte_ps2.c"));
        Assert.Contains(@"const char g_TextoTeste[] = ""Teste PS2 123 a\303\247\303\243o"";", fonte, StringComparison.Ordinal);
        Assert.Matches(@"const int g_TextoTestePixels = [1-9]\d+;", fonte);
        Assert.Equal(@"a\077b\042\134", Ps2Projeto.CUtf8("a?b\"\\"));
    }

    [Fact]
    public void IntroVideoIsEmbeddedOrLeftForTheDisc()
    {
        // a intro .ogv (o clipe de teste do modelo) vai dentro do ELF no build normal e fica vazia no build do disco
        string p = Ps2Projeto.Criar(_f, _dir, "JogoVideo");
        byte[] ogv = File.ReadAllBytes(Path.Combine(_f.Modelos, "modelo3d", "teste", "video_teste.ogv"));
        Assert.True(Ps2Projeto.EhOgvTheora(ogv));
        Directory.CreateDirectory(Path.Combine(p, "assets", "video"));
        File.WriteAllBytes(Path.Combine(p, "assets", "video", "intro.ogv"), ogv);
        var problemas = new List<string>();
        Assert.Equal(ogv.Length, Ps2Projeto.GerarVideos(p, false, problemas));
        string c = File.ReadAllText(Path.Combine(p, "src", "video_intro.c"));
        Assert.Contains($"const int g_VideoIntroTamanho = {ogv.Length};\nconst int g_VideoIntroFormato = 0;", c, StringComparison.Ordinal);
        Assert.Contains($"g_VideoIntro[{ogv.Length}]", c, StringComparison.Ordinal);
        Assert.Equal(ogv.Length, Ps2Projeto.GerarVideos(p, true, problemas));
        Assert.Contains("const int g_VideoIntroTamanho = 0;", File.ReadAllText(Path.Combine(p, "src", "video_intro.c")), StringComparison.Ordinal);
        Assert.Empty(problemas);
        // um .m2v (o clipe do MPEGTEST) vai como está, com o formato MPEG
        File.Delete(Path.Combine(p, "assets", "video", "intro.ogv"));
        byte[] m2v = File.ReadAllBytes(Path.Combine(_f.Modelos, "modelo3d", "teste", "video_teste.m2v"));
        Assert.True(Ps2Projeto.EhM2v(m2v));
        File.WriteAllBytes(Path.Combine(p, "assets", "video", "intro.m2v"), m2v);
        Assert.Equal(m2v.Length, Ps2Projeto.GerarVideos(p, false, problemas));
        Assert.Contains("const int g_VideoIntroFormato = 1;", File.ReadAllText(Path.Combine(p, "src", "video_intro.c")), StringComparison.Ordinal);
        Assert.Contains("const int g_VideoIntroSomTamanho = 0;", File.ReadAllText(Path.Combine(p, "src", "video_intro.c")), StringComparison.Ordinal);
        // com o intro.ogg (Vorbis) ao lado, o som vai junto (o .m2v não tem som)
        byte[] ogg = File.ReadAllBytes(Path.Combine(_f.Modelos, "modelo3d", "teste", "som_teste.ogg"));
        Assert.True(Ps2Projeto.EhOggVorbis(ogg));
        Assert.False(Ps2Projeto.EhOggVorbis(ogv[..64]));
        File.WriteAllBytes(Path.Combine(p, "assets", "video", "intro.ogg"), ogg);
        Assert.Equal(m2v.Length, Ps2Projeto.GerarVideos(p, false, problemas));
        Assert.Contains($"const int g_VideoIntroSomTamanho = {ogg.Length};", File.ReadAllText(Path.Combine(p, "src", "video_intro.c")), StringComparison.Ordinal);
        Assert.Equal(ogg, Ps2Projeto.IntroVideo(p, problemas)!.Som);
        File.Delete(Path.Combine(p, "assets", "video", "intro.m2v"));
        File.Delete(Path.Combine(p, "assets", "video", "intro.ogg"));
        Assert.Empty(problemas);
        // um .ogv que não é Theora vira um problema claro, e o jogo vai sem intro
        File.WriteAllBytes(Path.Combine(p, "assets", "video", "intro.ogv"), new byte[100]);
        Assert.Equal(0, Ps2Projeto.GerarVideos(p, false, problemas));
        Assert.Contains(problemas, x => x.Contains("não é um vídeo Theora", StringComparison.Ordinal));
    }

    [Fact]
    public void MidiAndSoundFontBecomeTheMusicTables()
    {
        // a música de teste do modelo (tools/ps2_musica/gera_teste.py): 120 BPM, dó 60 e dó 72 por 0,5 s cada
        string p = Ps2Projeto.Criar(_f, _dir, "JogoMusica");
        string pasta = Path.Combine(p, "assets", "musica");
        Directory.CreateDirectory(pasta);
        foreach (string f in new[] { "musica_teste.mid", "musica_teste.sf2" })
            File.Copy(Path.Combine(_f.Modelos, "modelo3d", "teste", f), Path.Combine(pasta, f));
        var problemas = new List<string>();
        Ps2MusicaBanco? b = Ps2Musica.Ler(p, problemas);
        Assert.NotNull(b);
        Assert.Empty(problemas);
        var notas = b!.Eventos.Where(e => e.Tipo is Ps2Musica.EvNotaLiga or Ps2Musica.EvNotaDesliga).Select(e => (e.Amostra, e.Tipo, e.D1)).ToList();
        Assert.Equal([(0u, Ps2Musica.EvNotaLiga, (byte)60), (24000u, Ps2Musica.EvNotaDesliga, (byte)60), (24000u, Ps2Musica.EvNotaLiga, (byte)72),
                      (48000u, Ps2Musica.EvNotaDesliga, (byte)72)], notas);
        Assert.Equal(1.0, b.Segundos, 6);
        Ps2MusicaZona z = Assert.Single(b.Zonas);
        Assert.Equal((0, 127, 69, true, 0, 64), (z.NotaMin, z.NotaMax, z.Raiz, z.Laco, z.LacoIni, z.LacoFim));
        Ps2MusicaAmostra a = Assert.Single(b.Amostras);
        Assert.Equal((64, 28160), (a.Pcm.Length, a.Taxa));
        Assert.Equal(6, Ps2Musica.Gerar(p, problemas)); // o programa, as 4 notas e o fim
        string c = File.ReadAllText(Path.Combine(p, "src", "musica_ia.c"));
        Assert.Contains("const int g_MusicaZonasCount = 1;", c, StringComparison.Ordinal);
        Assert.Contains("const int g_MusicaEventosCount = 6;", c, StringComparison.Ordinal);
        // MIDI estragado: problema claro
        File.WriteAllBytes(Directory.EnumerateFiles(pasta, "*.mid").First(), [1, 2, 3]);
        problemas.Clear();
        Assert.Null(Ps2Musica.Ler(p, problemas));
        Assert.Contains(problemas, x => x.Contains("MIDI", StringComparison.Ordinal));
    }

    [Fact]
    public void IntroConversionKeepsTheSoundInBothFormats()
    {
        // um vídeo com som (o clipe de teste com o lá 440 Hz, como .mkv) convertido pelo FFmpeg do projeto: no Theora o
        // som vai dentro do .ogv; no MPEG (até 640x448) vai num .ogg à parte; os dois em Vorbis de 24000 Hz
        string p = Ps2Projeto.Criar(_f, _dir, "JogoSom");
        if (Ps1Engine.Core.Video.Editing.Ffmpeg.Find(p) == null) return; // sem o FFmpeg do projeto: o gate ps2 cobre o resto
        Directory.CreateDirectory(Path.Combine(p, "assets", "video"));
        File.Copy(Path.Combine(_f.Modelos, "modelo3d", "teste", "video_teste.ogv"), Path.Combine(p, "assets", "video", "intro.mkv"));
        var problemas = new List<string>();
        Ps2Projeto.Ps2Intro mpeg = Ps2Projeto.IntroVideo(p, problemas)!;
        Assert.Empty(problemas);
        Assert.Equal(Ps2Projeto.Ps2FormatoVideo.Mpeg, mpeg.Formato);
        Assert.True(Ps2Projeto.EhM2v(mpeg.Dados));
        Assert.NotNull(mpeg.Som);
        Assert.True(Ps2Projeto.EhOggVorbis(mpeg.Som!));
        File.WriteAllText(Path.Combine(p, "ps2projeto.json"), File.ReadAllText(Path.Combine(p, "ps2projeto.json")).Replace("\"video\": \"mpeg\"", "\"video\": \"theora\"", StringComparison.Ordinal));
        Ps2Projeto.Ps2Intro theora = Ps2Projeto.IntroVideo(p, problemas)!;
        Assert.Empty(problemas);
        Assert.Equal(Ps2Projeto.Ps2FormatoVideo.Theora, theora.Formato);
        Assert.True(Ps2Projeto.EhOgvTheora(theora.Dados));
        Assert.True(Ps2Projeto.EhOggVorbis(theora.Dados), "o som tem de ir dentro do .ogv");
        Assert.Null(theora.Som);
    }

    [Fact]
    public void DefaultModulatorsAreTheSameInCSharpAndInTheGame()
    {
        // o musica.c usa a mesma lista no MUSICATEST: as duas têm de ser iguais (a ordem também)
        string c = File.ReadAllText(Path.Combine(_f.Modelos, "modelo3d", "src", "musica.c"));
        var nomes = new Dictionary<string, int> { ["G_ATEN"] = 48, ["G_FC"] = 8, ["G_VIBLFO_TOM"] = 6, ["G_PAN"] = 17, ["G_REVERB"] = 16, ["G_CHORUS"] = 15, ["G_FINO"] = 52 };
        string bloco = c[c.IndexOf("s_mods_padrao[] = {", StringComparison.Ordinal)..];
        bloco = bloco[..bloco.IndexOf("};", StringComparison.Ordinal)];
        var lidos = Regex.Matches(bloco, @"\{ (0x[0-9A-F]{4}), (\w+), (-?\d+), (0x[0-9A-F]{4}), (\d+) \}")
            .Select(m => new Ps2MusicaMod(Convert.ToUInt16(m.Groups[1].Value, 16), (ushort)nomes[m.Groups[2].Value], short.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture),
                Convert.ToUInt16(m.Groups[4].Value, 16), ushort.Parse(m.Groups[5].Value, System.Globalization.CultureInfo.InvariantCulture))).ToList();
        Assert.Equal(Ps2Musica.ModsPadrao, lidos);
        Assert.Contains($"#define MUSICA_GENS {Ps2Musica.Gens}", File.ReadAllText(Path.Combine(_f.Modelos, "modelo3d", "src", "musica.h")), StringComparison.Ordinal);
    }

    [Fact]
    public void FreeSoundFontGivesPianoAndDrumsWithTheirModulatorsAndClasses()
    {
        // o FluidR3_GM (MIT), se foi baixado (python tools/ps2_setup/soundfont.py): o piano e a bateria de uma música curta
        string? sf2 = Ps2Musica.SoundFontPadrao(_f.Modelos);
        if (sf2 == null) return;
        var tocadas = new Dictionary<int, HashSet<(int Nota, int Vel)>>
        {
            [0] = [(60, 100), (64, 100), (67, 80)],
            [128] = [(36, 110), (38, 100), (42, 90), (46, 90)],
        };
        var avisos = new List<string>();
        var (zonas, amostras, mods) = Ps2Musica.LerSf2(File.ReadAllBytes(sf2), new HashSet<int> { 0, 128 }, avisos, tocadas);
        Assert.Empty(avisos);
        Assert.Contains(zonas, z => z.Programa == 0 && z.NotaMin <= 60 && z.NotaMax >= 60);
        Assert.Contains(zonas, z => z.Programa == 128 && z.NotaMin <= 36 && z.NotaMax >= 36);
        // só as zonas que cobrem as notas tocadas: o piano inteiro do FluidR3 passaria do limite
        Assert.All(zonas, z => Assert.Contains(tocadas[z.Programa], x => x.Nota >= z.NotaMin && x.Nota <= z.NotaMax && x.Vel >= z.VelMin && x.Vel <= z.VelMax));
        Assert.True(amostras.Sum(a => 2L * a.Pcm.Length) <= Ps2Musica.MaxBytesAmostras);
        // o chimbal fechado (42) e o aberto (46) estão na mesma classe exclusiva
        int Classe(int nota) => zonas.First(z => z.Programa == 128 && z.NotaMin <= nota && z.NotaMax >= nota).Classe;
        Assert.NotEqual(0, Classe(42));
        Assert.Equal(Classe(42), Classe(46));
        // toda zona começa com os 10 moduladores padrão, e as listas apontam para dentro da tabela
        Assert.All(zonas, z =>
        {
            Assert.InRange(z.ModIni + z.ModN, 1, mods.Count);
            Assert.True(z.ModN >= Ps2Musica.ModsPadrao.Length);
            Assert.Equal(Ps2Musica.Gens, z.G.Length);
        });
        Assert.All(zonas, z => Assert.InRange(z.Amostra, 0, amostras.Count - 1));
    }

    [Fact]
    public void SkinnedGlbBecomesTheCharacterWithItsClipsAndTexture()
    {
        // o GLB de teste (tools/ps2_personagem/gera_teste.py): 2 ossos, uma coluna de 0,5 x 2 x 0,5 m, os vértices de cima
        // com 0,75 no braço e 0,25 na raiz; no "andar" o braço gira 90 graus em Z na metade (quadro 15)
        string p = Ps2Projeto.Criar(_f, _dir, "JogoPersonagem");
        Directory.CreateDirectory(Path.Combine(p, Ps2Personagem.PastaPersonagem));
        File.Copy(Path.Combine(_f.Modelos, "modelo3d", "teste", "personagem_teste.glb"), Path.Combine(p, Ps2Personagem.PastaPersonagem, "heroi.glb"));
        string fonte = Ps2Personagem.Fonte(p)!;
        var problemas = new List<string>();
        Ps2PersonagemDados d = Ps2Personagem.Ler(fonte, problemas)!;
        Assert.Empty(problemas);
        Assert.Equal((36, 2, 3), (d.Pos.Count, d.NOssos, d.Clipes.Count));
        Assert.Equal(["parado", "andar", "pular"], d.Clipes.Select(c => c.Nome));
        Assert.False(d.Clipes[2].Laco); // o pulo não repete
        Assert.Equal(31, d.Clipes[1].Quadros.Count); // 1 s a 30 quadros por segundo, com as duas pontas
        Assert.NotNull(d.Textura);
        Assert.Equal(8, d.Textura!.Lado);
        // os pesos: no máximo 2 ossos por vértice, somando 255
        Assert.All(d.Pesos, w => Assert.Equal(255, w.Sum(x => x)));
        Assert.All(d.Pesos, w => Assert.Equal(0, w[2] + w[3]));
        // a altura: 2 m levados para 1,70 m (escala 0,85), os pés em 0
        int alto = Enumerable.Range(0, 36).First(i => d.Pos[i].Y > 1.5f && d.Pos[i].X < 0 && d.Pos[i].Z > 0);
        Vector3 parado = Ps2Personagem.PosicaoNoJogo(d, 0, 0, alto);
        Assert.Equal(1.7f, parado.Y, 2);
        // no meio do "andar": o braço (0,75) leva (-0,25, 2, 0,25) para (-1,25... a conta feita aqui: (x, y - 1) girado 90
        // graus em Z e de volta para cima; a raiz (0,25) deixa onde está; tudo vezes 0,85
        Vector3 v = d.Pos[alto], braco = new(-(v.Y - 1), v.X + 1, v.Z);
        float w1 = d.Pesos[alto][0] / 255f, w0 = d.Pesos[alto][1] / 255f;
        Vector3 esperado = (braco * w1 + v * w0) * 0.85f;
        Vector3 andar = Ps2Personagem.PosicaoNoJogo(d, 1, 15, alto);
        Assert.Equal(esperado.X, andar.X, 3);
        Assert.Equal(esperado.Y, andar.Y, 3);
        Assert.Equal(esperado.Z, andar.Z, 3);
        // o C: os números, o clipe de cada estado e o teste do PS2
        Assert.Equal(36, Ps2Personagem.Gerar(p, problemas));
        string c = File.ReadAllText(Path.Combine(p, "src", "personagem_ia.c"));
        Assert.Contains("const int g_PersIaVerts = 36;", c, StringComparison.Ordinal);
        Assert.Contains("const int g_PersIaParado = 0;\nconst int g_PersIaAndar = 1;\nconst int g_PersIaPular = 2;", c, StringComparison.Ordinal);
        Assert.Contains("const int g_PersIaTexLado = 8;", c, StringComparison.Ordinal);
        Assert.Matches(@"const int g_PersIaTeste\[3\] = \{1, 15, \d+\};", c);
        // um GLB estragado: problema claro, e o jogo fica com o boneco
        File.WriteAllBytes(Path.Combine(p, Ps2Personagem.PastaPersonagem, "heroi.glb"), [1, 2, 3]);
        problemas.Clear();
        Assert.Equal(0, Ps2Personagem.Gerar(p, problemas));
        Assert.Contains(problemas, x => x.Contains("não abre", StringComparison.Ordinal));
    }

    [Fact]
    public void GlbMorphTargetsGoToTheGameCodeAndThePack()
    {
        // DT-102: o GLB de teste tem 2 alvos de morph ("esticar": os vértices de cima sobem 0,5 m; "alargar": 0,1 m para
        // fora em X), com os nomes em extras.targetNames; o Studio leva os deltas (no espaço de ligação) para o C e o bloco
        string p = Ps2Projeto.Criar(_f, _dir, "JogoMorph");
        Directory.CreateDirectory(Path.Combine(p, Ps2Personagem.PastaPersonagem));
        File.Copy(Path.Combine(_f.Modelos, "modelo3d", "teste", "personagem_teste.glb"), Path.Combine(p, Ps2Personagem.PastaPersonagem, "heroi.glb"));
        var problemas = new List<string>();
        Ps2PersonagemDados d = Ps2Personagem.Ler(Ps2Personagem.Fonte(p)!, problemas)!;
        Assert.Empty(problemas);
        Assert.NotNull(d.Morphs);
        Assert.Equal(["esticar", "alargar"], d.Morphs!.Select(m => m.Nome));
        Assert.All(d.Morphs, m => Assert.Equal(d.Pos.Count, m.Delta.Length));
        for (int i = 0; i < d.Pos.Count; i++)
        {
            Assert.Equal(d.Pos[i].Y > 0.5f ? new Vector3(0, 0.5f, 0) : Vector3.Zero, d.Morphs[0].Delta[i]);
            Assert.Equal(new Vector3(d.Pos[i].X > 0 ? 0.1f : -0.1f, 0, 0), d.Morphs[1].Delta[i]);
        }
        // o C do jogo
        Assert.Equal(36, Ps2Personagem.Gerar(p, problemas));
        string c = File.ReadAllText(Path.Combine(p, "src", "personagem_ia.c"));
        Assert.Contains("const int g_PersIaMorphsN = 2;", c, StringComparison.Ordinal);
        Assert.Contains("const char g_PersIaMorphNomes[2][32] = {\"esticar\", \"alargar\"};", c, StringComparison.Ordinal);
        Assert.Contains($"const float g_PersIaMorphDelta[{2 * 36 * 3}] = {{", c, StringComparison.Ordinal);
        // (item 53f: depois dos alvos, as paletas por faixa: nenhuma neste GLB; DT-180: e a mandíbula, que ele não tem)
        Assert.Contains(", 2, g_PersIaMorphNomes, g_PersIaMorphDelta, 0, g_PersIaPaletas, 0 };", c, StringComparison.Ordinal);
        // o bloco do pacote: o número de alvos em 148 e, no fim, os 2 nomes (32 bytes) e os deltas (alvo após alvo)
        byte[] b = Ps2Personagem.Bloco(d);
        Assert.Equal(2, BitConverter.ToInt32(b, 148));
        int fim = b.Length - 2 * 36 * 12; // os deltas fecham o bloco (2 x 36 x 12 = 864 bytes, já múltiplo de 16)
        Assert.Equal("esticar", System.Text.Encoding.ASCII.GetString(b, fim - 64, 32).TrimEnd('\0'));
        Assert.Equal("alargar", System.Text.Encoding.ASCII.GetString(b, fim - 32, 32).TrimEnd('\0'));
        int alto = Enumerable.Range(0, 36).First(i => d.Pos[i].Y > 0.5f);
        Assert.Equal(0.5f, BitConverter.ToSingle(b, fim + alto * 12 + 4));
        Assert.Equal(d.Pos[0].X > 0 ? 0.1f : -0.1f, BitConverter.ToSingle(b, fim + 36 * 12));
        // sem morph (o personagem pronto do Studio): o C diz 0 alvos e o bloco 0 em 148
        Ps2PersonagemDados s = Ps2Personagem.Ler("preset:" + Ps1Engine.Core.Scene.CharacterPresets.Names[0], problemas)!;
        Assert.Null(s.Morphs);
        Assert.Equal(0, BitConverter.ToInt32(Ps2Personagem.Bloco(s), 148));
        Assert.Contains("const int g_PersIaMorphsN = 0;", Ps2Personagem.Codigo(s), StringComparison.Ordinal);
    }

    [Fact]
    public void StudioPresetBecomesTheCharacterWithWalkAndJump()
    {
        // um personagem pronto do Studio ("personagem": "Soldado"): cada peça um osso com peso 1, Y virado para cima
        string p = Ps2Projeto.Criar(_f, _dir, "JogoPreset");
        string json = Path.Combine(p, "ps2projeto.json");
        File.WriteAllText(json, File.ReadAllText(json).TrimEnd().TrimEnd('}') + ",\n  \"personagem\": \"Soldado\"\n}\n");
        Assert.Equal("preset:Soldado", Ps2Personagem.Fonte(p));
        var problemas = new List<string>();
        Ps2PersonagemDados d = Ps2Personagem.Ler("preset:Soldado", problemas)!;
        Assert.Empty(problemas);
        Assert.InRange(d.Pos.Count, 36, Ps2Personagem.MaxVerts);
        var nomes = d.Clipes.Select(c => c.Nome).ToList();
        Assert.True(Ps2Personagem.Escolher(nomes, "andar") >= 0);
        Assert.True(Ps2Personagem.Escolher(nomes, "pular") >= 0);
        // parado: 1,70 m com os pés no chão (a cabeça para cima: o Y do Studio é para baixo)
        float min = float.MaxValue, max = float.MinValue;
        int ip = Math.Max(0, Ps2Personagem.Escolher(nomes, "parado"));
        for (int i = 0; i < d.Pos.Count; i++)
        {
            float y = Ps2Personagem.PosicaoNoJogo(d, ip, 0, i).Y;
            min = Math.Min(min, y);
            max = Math.Max(max, y);
        }
        Assert.Equal(0f, min, 2);
        Assert.Equal(1.7f, max, 2);
        Assert.Null(Ps2Personagem.Ler("preset:Ninguem", problemas));
        Assert.Contains(problemas, x => x.Contains("não é um personagem pronto", StringComparison.Ordinal));
    }

    [Fact]
    public void DebugBuildWithPs2GdbNeverGoesToTheDisc()
    {
        // o ps2gdb tem licença só não comercial: o build de depuração não pode virar ISO
        string p = Ps2Projeto.Criar(_f, _dir, "JogoDepurar");
        Ps2Build b = Ps2Projeto.Compilar(_f, p, disco: true, depurar: true);
        Assert.False(b.Ok);
        Assert.Contains(b.Problemas, x => x.Contains("não vai para o disco", StringComparison.Ordinal));
        // o roteiro do GDB: a porta 12 do stub e os símbolos do ELF
        string r = Ps2Console.RoteiroGdb("192.168.0.10", Path.Combine(p, "build", "jogo.elf"));
        Assert.StartsWith("target remote 192.168.0.10:12\nsymbol-file jogo.elf\n", r, StringComparison.Ordinal);
        // o Makefile do modelo também recusa (para quem compila sem o ps1cli)
        string mk = File.ReadAllText(Path.Combine(_f.Modelos, "modelo3d", "Makefile"));
        Assert.Contains("DEPURAR=1 não vai para o disco", mk, StringComparison.Ordinal);
    }

    [Fact]
    public void ModelVertexLimitMatchesTheCHeader()
    {
        string h = File.ReadAllText(Path.Combine(_f.Modelos, "modelo3d", "src", "modelos_ia.h"));
        Match m = Regex.Match(h, @"#define MODELOS_MAX_VERTS (\d+)");
        Assert.True(m.Success);
        Assert.Equal(Ps2Projeto.MaxVertsModelos, int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Ps2ProfileGivesMoreFacesBiggerTexturesAnd24kVoice()
    {
        foreach (IaTipo t in Enum.GetValues<IaTipo>())
        {
            IaTipoRegra p1 = IaPerfil.Ps1.Regra(t), p2 = IaPerfil.Ps2.Regra(t);
            Assert.Equal(IaTipos.Regra(t), p1); // o PS1 é a tabela como está
            Assert.True(p2.MaxFaces >= p1.MaxFaces, t.ToString());
            Assert.True(p2.TexturaLado >= p1.TexturaLado && p2.TexturaLado is 128 or 256, t.ToString());
            Assert.Equal(p1.Medida, p2.Medida); // o tamanho no mundo é o mesmo
        }
        Assert.Equal((16, 11025, 96), (IaPerfil.Ps1.Cores, IaPerfil.Ps1.TaxaAudio, IaPerfil.Ps1.ResolucaoModelagem));
        Assert.Equal((256, 24000, 128), (IaPerfil.Ps2.Cores, IaPerfil.Ps2.TaxaAudio, IaPerfil.Ps2.ResolucaoModelagem));
    }

    [Fact]
    public async Task PipelineInPs2ProjectUsesThePs2LimitsAndCodegensTheModel()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoIa");
        var x = new IaExecutorFalso();
        IaOrquestrador orq = Orq(p, x);
        Assert.True(orq.Perfil.EhPs2);
        IaObjeto o = await orq.IdearAsync("um frasco", 3, IaTipo.Item);
        await orq.ImagensAsync(o);
        await orq.ModelarAsync(o);
        await orq.AudioAsync(o);
        string dir = orq.PastaDo(o);
        // a malha: reduzida para o limite do PS2 (600), bem acima do do PS1 (80)
        Assert.InRange(o.Faces, IaTipos.Regra(IaTipo.Item).MaxFaces + 1, IaPerfil.Ps2.Regra(IaTipo.Item).MaxFaces);
        Assert.Contains(x.Chamadas, c => c.Args.Count > 3 && c.Args.SkipWhile(a => a != "--resolucao").Skip(1).FirstOrDefault() == "128");
        // a textura: 128 x 128 e mais de 16 cores (até 256)
        PixelImage t = IaPosProcesso.Pixelate(File.ReadAllBytes(Path.Combine(dir, o.Textura)), 128, 256);
        Assert.Equal((128, 128), (t.Width, t.Height));
        Assert.InRange(t.Colors, 17, 256);
        // a voz: WAV mono a 24000 Hz
        byte[] wav = File.ReadAllBytes(Path.Combine(dir, o.Falas[0].Wav));
        Assert.Equal(24000, BitConverter.ToInt32(wav, 24));
        Assert.Equal(1, BitConverter.ToInt16(wav, 22));
        Assert.InRange(o.Falas[0].Segundos, 0.9, 1.1);
        // a montagem no PS2 só lê a malha (a prévia da aba 🤖 Produção IA): nada vai para a biblioteca de TIM do PS1
        Ps1Engine.Core.Scene.SceneObject m = Assert.Single(orq.Montar(o));
        Assert.Equal((o.Nome, o.Faces), (m.Name, m.Mesh.Triangles.Count));
        Assert.Null(m.Texture);
        Assert.False(Directory.Exists(Ps1Engine.Core.Textures.TextureLibrary.Folder(p)) && Directory.EnumerateFiles(Ps1Engine.Core.Textures.TextureLibrary.Folder(p), "*.tim").Any());
        // o C dos modelos: o objeto com 3 vértices por face, números C válidos (1.0f, nunca 1f)
        var problemas = new List<string>();
        Assert.Equal(1, Ps2Projeto.GerarModelos(p, problemas));
        Assert.Empty(problemas);
        string c = File.ReadAllText(Path.Combine(p, "src", "modelos_ia.c"));
        Assert.Contains($"{{ \"{o.Nome}\", {o.Faces * 3}, s_pos0, s_cor0, s_st0, 128, s_tex0, s_clut0, 8 }}", c, StringComparison.Ordinal);
        Assert.Contains("s_tex0[] __attribute__((aligned(16)))", c, StringComparison.Ordinal);
        // a textura de 8 bits: cada pixel, pelo índice e pela paleta na ordem CSM1, é o pixel do PNG
        Ps2Projeto.Ps2Textura tex = Ps2Projeto.TexturaDoObjeto(dir, o, problemas)!;
        Assert.Equal((128, 128 * 128), (tex.Lado, tex.Indices.Length));
        using (SkiaSharp.SKBitmap png = SkiaSharp.SKBitmap.Decode(Path.Combine(dir, o.Textura)))
        {
            for (int i = 0; i < tex.Indices.Length; i += 37)
            {
                uint cor = tex.Clut[Ps2Projeto.PosicaoClut(tex.Indices[i])];
                SkiaSharp.SKColor px = png.GetPixel(i % 128, i / 128);
                Assert.Equal(((uint)px.Red, (uint)px.Green, (uint)px.Blue, 0x80u), (cor & 0xFF, (cor >> 8) & 0xFF, (cor >> 16) & 0xFF, cor >> 24));
            }
        }
        // a ordem CSM1 troca as entradas 8-15 com 16-23 em cada grupo de 32 (e é a própria inversa)
        Assert.Equal((0, 7, 16, 23, 8, 15, 24, 55, 40, 255), (Ps2Projeto.PosicaoClut(0), Ps2Projeto.PosicaoClut(7), Ps2Projeto.PosicaoClut(8), Ps2Projeto.PosicaoClut(15),
            Ps2Projeto.PosicaoClut(16), Ps2Projeto.PosicaoClut(23), Ps2Projeto.PosicaoClut(24), Ps2Projeto.PosicaoClut(47), Ps2Projeto.PosicaoClut(48), Ps2Projeto.PosicaoClut(255)));
        Assert.All(Enumerable.Range(0, 256), k => Assert.Equal(k, Ps2Projeto.PosicaoClut(Ps2Projeto.PosicaoClut(k))));
        // S,T: um por vértice, da projeção em caixa de 1 m (a mesma do PS1)
        Ps2Projeto.Ps2Malha mt = Ps2Projeto.MalhaDoObjeto(dir, o, comTextura: true)!;
        Assert.Equal(mt.Pos.Count, mt.St!.Count);
        Assert.All(mt.Cor, k => Assert.Equal(System.Numerics.Vector3.One, k));
        // os sons: cada fala (VAG a 24000 Hz) vira o formato do audsrv, com os mesmos blocos ADPCM
        Assert.Equal(o.Falas.Count, Ps2Projeto.GerarSons(p, problemas));
        byte[] vag = File.ReadAllBytes(Path.Combine(dir, o.Falas[0].Vag));
        var (apcm, taxa, amostras) = Ps2Projeto.VagParaApcm(vag)!.Value;
        Assert.Equal("APCM", System.Text.Encoding.ASCII.GetString(apcm, 0, 4));
        Assert.Equal((1, 1, 0), (apcm[4], apcm[5], apcm[6])); // versão, canais, sem laço
        Assert.Equal(24000 * 4096 / 48000, BitConverter.ToInt32(apcm, 8)); // o pitch do SPU2 (4096 = 48000 Hz)
        Assert.Equal((24000, (apcm.Length - 16) / 16 * 28), (taxa, amostras));
        Assert.Equal(vag.AsSpan(48, apcm.Length - 16).ToArray(), apcm.AsSpan(16).ToArray());
        string sons = File.ReadAllText(Path.Combine(p, "src", "sons_ia.c"));
        Assert.Contains($"{{ \"{o.Nome}/{o.Falas[0].Id}\", s_som0, {apcm.Length}, 24000, {amostras} }}", sons, StringComparison.Ordinal);
        Assert.Contains("__attribute__((aligned(64)))", sons, StringComparison.Ordinal);
        Assert.Null(Ps2Projeto.VagParaApcm(new byte[100])); // não é VAG
        Assert.Contains("const int g_ModelosIaCount = 1;", c, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"[^.\d]\d+f[,}]", c);
    }

    [Fact]
    public async Task DiscPackHasTheSameModelsAndSoundsAlignedAndChecksummed()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoPacote");
        var x = new IaExecutorFalso();
        IaOrquestrador orq = Orq(p, x);
        IaObjeto o = await orq.IdearAsync("um frasco", 3, IaTipo.Item);
        await orq.ImagensAsync(o);
        await orq.ModelarAsync(o);
        await orq.AudioAsync(o);
        var problemas = new List<string>();
        var (nm, ns, bytes) = Ps2Projeto.GerarPacote(p, problemas);
        Assert.Empty(problemas);
        Assert.Equal((1, o.Falas.Count), (nm, ns));
        byte[] d = File.ReadAllBytes(Path.Combine(p, "build", Ps2Projeto.ArquivoPacote));
        Assert.Equal(bytes, d.Length);
        // o cabeçalho da versão 2 (lido aqui, sem o código do gravador)
        Assert.Equal("PS2P", System.Text.Encoding.ASCII.GetString(d, 0, 4));
        int n = BitConverter.ToInt32(d, 8);
        Assert.Equal((2, nm + ns, d.Length, nm, ns), (BitConverter.ToInt32(d, 4), n, BitConverter.ToInt32(d, 12), BitConverter.ToInt32(d, 20), BitConverter.ToInt32(d, 24)));
        static uint Fnv(ReadOnlySpan<byte> s)
        {
            uint h = 2166136261u;
            foreach (byte x in s) h = (h ^ x) * 16777619u;
            return h;
        }
        Assert.Equal(Fnv(d.AsSpan(64, 32 * n)), BitConverter.ToUInt32(d, 16));
        // o diretório: em ordem de chave, cada entrada num setor, a chave pelo nome, os bytes descomprimidos conferidos
        var entradas = new Dictionary<(int Tipo, int Ordem), byte[]>();
        uint antes = 0;
        for (int k = 0; k < n; k++)
        {
            int e = 64 + 32 * k;
            uint chave = BitConverter.ToUInt32(d, e);
            int tipo = BitConverter.ToInt32(d, e + 4), ini = BitConverter.ToInt32(d, e + 8), td = BitConverter.ToInt32(d, e + 12), tr = BitConverter.ToInt32(d, e + 16);
            int comp = BitConverter.ToInt32(d, e + 20), ordem = BitConverter.ToInt32(d, e + 28);
            Assert.True(chave >= antes);
            antes = chave;
            Assert.Equal(0, ini % 2048);
            byte[] bruto = d.AsSpan(ini, td).ToArray();
            byte[] dados = comp == 1 ? Ps2Lz4.Descomprimir(bruto, tr) : bruto;
            Assert.Equal(BitConverter.ToUInt32(d, e + 24), Fnv(dados));
            string nome = System.Text.Encoding.ASCII.GetString(dados, 0, 32).TrimEnd('\0');
            Assert.Equal(Fnv(System.Text.Encoding.ASCII.GetBytes(Ps2Projeto.ChavePacote(tipo, nome))), chave);
            entradas[(tipo, ordem)] = dados;
        }
        // o objeto: as posições iguais às da malha, a textura (de lado 128: vai arrumada para o GS, marca 1) e a paleta
        // iguais às do C embutido
        Ps2Projeto.Ps2ModeloColetado c = Assert.Single(Ps2Projeto.ColetarModelos(p, problemas));
        byte[] m = entradas[(1, 0)];
        int verts = BitConverter.ToInt32(m, 32), lado = BitConverter.ToInt32(m, 36);
        bool arrumada = Ps2GsArranjo.Cabe(c.Textura!.Lado, c.Textura.Bits);
        Assert.Equal((c.Malha.Pos.Count, c.Textura.Lado, c.Textura.Bits, arrumada ? 1 : 0), (verts, lado, BitConverter.ToInt32(m, 40), BitConverter.ToInt32(m, 44)));
        Assert.Equal(c.Malha.Pos[1].Y, BitConverter.ToSingle(m, 48 + 4 * 4));
        int tb = c.Textura.Indices.Length;
        int st = (48 + verts * 24 + 15) & ~15, tex = (st + verts * 8 + 15) & ~15, clut = (tex + tb + 15) & ~15;
        byte[] esperado = c.Textura.Indices;
        if (arrumada)
        {
            var idx = new byte[lado * lado];
            for (int yy = 0; yy < lado; yy++)
                for (int xx = 0; xx < lado; xx++)
                    idx[yy * lado + xx] = (byte)c.Textura.Indice(xx, yy);
            esperado = c.Textura.Bits == 4 ? Ps2GsArranjo.Arrumar4(idx, lado, lado) : Ps2GsArranjo.Arrumar8(idx, lado, lado);
        }
        Assert.Equal(esperado, m.AsSpan(tex, tb).ToArray());
        Assert.Equal(c.Textura.Clut[5], BitConverter.ToUInt32(m, clut + 5 * 4));
        // o som: os mesmos bytes do audsrv, depois do cabeçalho de 64
        Ps2Projeto.Ps2SomColetado som = Ps2Projeto.ColetarSons(p, problemas)[0];
        byte[] s0 = entradas[(2, 0)];
        Assert.Equal(som.Apcm.Length, BitConverter.ToInt32(s0, 32));
        Assert.Equal(som.Apcm, s0.AsSpan(64, som.Apcm.Length).ToArray());
        Assert.Equal(0, d.Length % 2048);
    }

    [Fact]
    public void Lz4RoundTripsAndCompressesRepeatedData()
    {
        var rnd = new Random(7);
        var aleatorio = new byte[5000];
        rnd.NextBytes(aleatorio);
        var bloco = new byte[100];
        rnd.NextBytes(bloco);
        var repetido = new byte[20000];
        for (int i = 0; i < repetido.Length; i++) repetido[i] = bloco[i % 100]; // um bloco de 100 bytes 200 vezes
        foreach (byte[] dados in new[] { Array.Empty<byte>(), new byte[] { 1, 2, 3 }, aleatorio, repetido, new byte[70000] })
        {
            byte[] z = Ps2Lz4.Comprimir(dados);
            Assert.Equal(dados, Ps2Lz4.Descomprimir(z, dados.Length));
        }
        Assert.True(Ps2Lz4.Comprimir(repetido).Length < repetido.Length / 10);
        Assert.True(Ps2Lz4.Comprimir(new byte[70000]).Length < 400);
        // um bloco quebrado é recusado
        Assert.Throws<InvalidDataException>(() => Ps2Lz4.Descomprimir(new byte[] { 0x1F, 1, 9, 0 }, 30));
    }

    [Fact]
    public void GsArrangementIsTheInverseOfTheTxdUnswizzle()
    {
        // a conta do RwTxdPs2 (lida aqui à parte): de PSMCT32 de volta para os índices, pelas tabelas medidas no GS
        static byte[] Desfazer(byte[] t, int w, int h, int bits)
        {
            int rrw = w / 2, ppl = w / 128;
            var o = new byte[w * h];
            for (int v = 0; v < h; v++)
            {
                for (int u = 0; u < w; u++)
                {
                    if (bits == 8)
                    {
                        int p8 = (v / 64) * ppl + u / 128, pos = Ps2GsTabelas.T8[(v % 64) * 128 + u % 128];
                        int px = (p8 % ppl) * 64 + (pos >> 2) % 64, py = (p8 / ppl) * 32 + (pos >> 2) / 64;
                        o[v * w + u] = t[(py * rrw + px) * 4 + (pos & 3)];
                    }
                    else
                    {
                        int p4 = (v / 128) * ppl + u / 128, pos = Ps2GsTabelas.T4[(v % 128) * 128 + u % 128];
                        int b = pos >> 1, px = (p4 % ppl) * 64 + (b >> 2) % 64, py = (p4 / ppl) * 32 + (b >> 2) / 64;
                        o[v * w + u] = (byte)((t[(py * rrw + px) * 4 + (b & 3)] >> (4 * (pos & 1))) & 0xF);
                    }
                }
            }
            return o;
        }
        var rnd = new Random(11);
        foreach (int lado in new[] { 128, 256 })
        {
            var i8 = new byte[lado * lado];
            rnd.NextBytes(i8);
            var i4 = i8.Select(x => (byte)(x & 15)).ToArray();
            byte[] a8 = Ps2GsArranjo.Arrumar8(i8, lado, lado), a4 = Ps2GsArranjo.Arrumar4(i4, lado, lado);
            Assert.Equal((lado * lado, lado * lado / 2), (a8.Length, a4.Length));
            Assert.Equal(i8, Desfazer(a8, lado, lado, 8));
            Assert.Equal(i4, Desfazer(a4, lado, lado, 4));
        }
        Assert.True(Ps2GsArranjo.Cabe(128, 4) && Ps2GsArranjo.Cabe(256, 8) && !Ps2GsArranjo.Cabe(64, 8) && !Ps2GsArranjo.Cabe(16, 4));
    }

    [Fact]
    public async Task CharacterBecomesOneMeshAndTooManyVertsAreLeftOutWithAReason()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoPersonagem");
        IaOrquestrador orq = Orq(p, new IaExecutorFalso());
        IaObjeto o = await orq.IdearAsync("um policial", 5, IaTipo.Personagem);
        await orq.ImagensAsync(o);
        await orq.ModelarAsync(o);
        Ps2Projeto.Ps2Malha malha = Ps2Projeto.MalhaDoObjeto(orq.PastaDo(o), o)!;
        List<System.Numerics.Vector3> pos = malha.Pos, cor = malha.Cor;
        Assert.Null(malha.St);
        Assert.Null(Ps2Projeto.MalhaDoObjeto(orq.PastaDo(o), o, comTextura: true)); // personagem: só as cores das peças
        Assert.Equal(pos.Count, cor.Count);
        Assert.Equal(0, pos.Count % 3);
        float altura = pos.Max(v => v.Y) - pos.Min(v => v.Y);
        Assert.Equal(o.AlturaMetros, altura, 1); // Y para cima, na altura pedida
        // muitos objetos: os que passariam do limite ficam de fora, com o motivo
        var problemas = new List<string>();
        int cabem = Ps2Projeto.MaxVertsModelos / pos.Count;
        for (int i = 1; i <= cabem; i++)
        {
            string copia = Path.Combine(IaOrquestrador.PastaIa(p), o.Pasta + "_" + i);
            Directory.CreateDirectory(copia);
            foreach (string f in Directory.GetFiles(orq.PastaDo(o))) File.Copy(f, Path.Combine(copia, Path.GetFileName(f)));
        }
        int n = Ps2Projeto.GerarModelos(p, problemas);
        Assert.Equal(cabem, n);
        Assert.Single(problemas);
        Assert.Contains("ficou de fora", problemas[0], StringComparison.Ordinal);
    }

    [Fact]
    public void ShortPathHasNoSpacesAndPointsToTheSameFolder()
    {
        string comEspaco = Path.Combine(_dir, "pasta com espaco");
        Directory.CreateDirectory(comEspaco);
        File.WriteAllText(Path.Combine(comEspaco, "marca.txt"), "ok");
        string curto;
        try
        {
            curto = Ps2Ferramentas.SemEspacos(comEspaco);
        }
        catch (InvalidOperationException ex)
        {
            Assert.Contains("nome curto", ex.Message, StringComparison.Ordinal); // volume sem nomes 8.3: o erro é claro
            return;
        }
        Assert.DoesNotContain(" ", curto, StringComparison.Ordinal);
        Assert.Equal("ok", File.ReadAllText(Path.Combine(curto, "marca.txt")));
    }

    /// <summary>Com o ps2dev e o Play! instalados: o projeto novo compila e roda, com todos os autotestes.</summary>
    [FactEmulador]
    [Trait("Category", "Integration")]
    public void NewProjectBuildsAndRunsInPlay()
    {
        if (!_f.Pronto)
        {
            Assert.False(_f.Pronto); // ferramentas do PS2 não instaladas aqui: não há o que provar
            return;
        }
        string p = Ps2Projeto.Criar(_f, _dir, "JogoRoda");
        Ps2Build b = Ps2Projeto.Compilar(_f, p);
        Assert.True(b.Ok, string.Join("\n", b.Problemas.Concat(b.Log.TakeLast(10))));
        using TravaEmulador trava = TravaEmulador.Pegar("ps2", nameof(NewProjectBuildsAndRunsInPlay)); // DT-498: o Play! de um gate só
        Ps2Execucao r = Ps2Projeto.Rodar(_f, b.Elf!, TimeSpan.FromSeconds(120));
        foreach (string m in new[] { "BOOT_OK", "INIT_GS_OK", "VRAMTEST OK", "MATHTEST OK", "MODELTEST SKIP", "PADTEST OK", "DRAWTEST OK", "TELATEST OK", "FRAME 300" })
        {
            Assert.True(r.Linhas.Any(l => l.StartsWith("PS2ENGINE:" + m, StringComparison.Ordinal)), m + "\n" + string.Join("\n", r.Linhas));
        }
        Assert.DoesNotContain(r.Linhas, l => l.Contains(" FAIL", StringComparison.Ordinal));
    }
}
