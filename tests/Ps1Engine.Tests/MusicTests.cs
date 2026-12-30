using System.Globalization;
using System.Text;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Video;
using Ps1Engine.Core.Video.Editing;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Músicas: catálogo da biblioteca (título, ordem, gênero, estilo, tipo, modo, onde aplicar).</summary>
public class MusicTests
{
    [Fact]
    public void ClassifiesByPackNameAndDuration()
    {
        MusicEntry a = MusicLibrary.Classify("Analog terror/14 - Menu Downtempo (drifting & saturated).mp3", 133);
        Assert.Equal(14, a.Order);
        Assert.Equal("Menu Downtempo (drifting & saturated)", a.Title);
        Assert.Equal(("Terror", MusicKind.Musica, MusicMode.Menu), (a.Genre, a.Kind, a.Mode));
        Assert.Equal(MusicMode.Abertura, MusicLibrary.Classify("Analog terror/22 - Vanity VHS Intro.mp3", 32).Mode);
        Assert.Equal(MusicMode.Perseguicao, MusicLibrary.Classify("Analog terror/16 - No More Running.mp3", 197).Mode);
        Assert.Equal(MusicMode.Perseguicao, MusicLibrary.Classify("Fear_Vol1_01_Bad_Omens_Loop.wav", 96).Mode);
        MusicEntry rain = MusicLibrary.Classify("99Sounds Rain And Thunder/Rain/rain-window-03.wav", 60);
        Assert.Equal((MusicKind.Ambiente, true, "Chuva na janela 03"), (rain.Kind, rain.Loop, rain.Title));
        MusicEntry thunder = MusicLibrary.Classify("99Sounds Rain And Thunder/Heavy Thunder/heavy-thunder-03.wav", 9);
        Assert.Equal((MusicKind.Efeito, MusicMode.Susto, "Trovão forte 03"), (thunder.Kind, thunder.Mode, thunder.Title));
        MusicEntry box = MusicLibrary.Classify("Soundscapes Vol. 2/Haunted music box.wav", 31);
        Assert.Equal("Sobrenatural", box.Style);
        Assert.Equal(MusicKind.Efeito, MusicLibrary.Classify("Soundscapes Vol. 1/Wet step.wav", 1).Kind);
        MusicEntry riff = MusicLibrary.Classify("VBR MP3/04 Example Riffs - Industrial.mp3", 20);
        Assert.Equal(("Industrial", MusicKind.Musica), (riff.Genre, riff.Kind));
        MusicEntry bass = MusicLibrary.Classify("VBR MP3/24 Instrument Samples - Bass - Phatter.mp3", 3);
        Assert.Equal(("Bass", "Phatter", MusicKind.Instrumento), (bass.Style, bass.Title, bass.Kind));
        Assert.Equal(MusicKind.Batida, MusicLibrary.Classify("Retro Drum Machines Vol. 1/TR-505/505_kick.wav", 0.4).Kind);
    }

    [Fact]
    public void RealLibraryReport()
    {
        // a pasta do usuário (DocumentaçãoExterna fica fora do git): sem ela, nada a conferir neste computador
        if (MusicLibrary.FindDefault() is not { } root) return;
        string? ff = Ffmpeg.Find();
        List<MusicEntry> all = MusicLibrary.Scan(root, ff == null ? null : f => Ffmpeg.Duration(ff, f));
        Assert.Equal(618, all.Count); // 30/10: +174 dos pacotes Post-Dream Ambient, Lost, Crow Shade, Short Loopable e Breezy
        Assert.Equal(23, all.Count(e => e.Kind == MusicKind.Musica && e.Genre == "Terror"));
        Assert.All(all, e => Assert.True(e.Seconds > 0, e.RelPath));
        var sb = new StringBuilder("pacote;ordem;titulo;genero;estilo;tipo;modo;onde;segundos\n");
        foreach (MusicEntry e in all)
        {
            sb.Append(CultureInfo.InvariantCulture, $"{e.Pack};{e.Order};{e.Title};{e.Genre};{e.Style};{MusicLibrary.KindNames[(int)e.Kind]};{MusicLibrary.ModeNames[(int)e.Mode]};{e.Where};{e.Seconds:0.0}\n");
        }
        File.WriteAllText(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "musicas_catalogo.csv"), sb.ToString(), Encoding.UTF8);
    }

    private static MusicFile Sample() => new()
    {
        Tracks =
        [
            new MusicTrackDef { Id = "TEMA", Title = "Tema", Source = "audio/musicas/tema.wav" },
            new MusicTrackDef { Id = "SALA", Title = "Sala", Source = "audio/musicas/sala.wav" },
            new MusicTrackDef { Id = "EXTRA", Title = "Só na sala de som", Source = "audio/musicas/extra.wav", Order = 9 },
            new MusicTrackDef { Id = "FORA", Title = "Fora da sala de som", Source = "audio/musicas/fora.wav", SoundTest = false },
        ],
        Uses = new() { [MusicUse.Inicio] = "TEMA", [MusicUse.Menu] = "TEMA", [MusicUse.Perseguicao] = "SALA" },
        Rooms = new()
        {
            [1] = new RoomMusicDef { Music = "SALA", Ambience = "audio/ambientes/chuva.wav", AmbienceVolume = 50 },
            [2] = new RoomMusicDef { Music = "SALA", Ambience = "audio/ambientes/chuva.wav", AmbienceVolume = 50 },
            [3] = new RoomMusicDef { Ambience = "audio/ambientes/chuva.wav" },
        },
    };

    [Fact]
    public void PlanNumbersCdTracksWithoutDuplicates()
    {
        MusicFile f = Sample();
        List<CdMusicItem> plan = MusicBuilder.Plan(f);
        // usos (TEMA, SALA pura pela perseguição), salas 1 e 2 juntas, sala 3 só ambiente, EXTRA (sala de som); FORA não vai
        Assert.Equal(["TEMA", "SALA", "SALA_S1", "AMB_S3", "EXTRA"], plan.Select(p => p.Key));
        Assert.Equal(2, MusicBuilder.CdTrackOf(plan, "TEMA"));
        Assert.Equal(4, MusicBuilder.CdTrackOfRoom(f, plan, f.Rooms[1]));
        Assert.Equal(4, MusicBuilder.CdTrackOfRoom(f, plan, f.Rooms[2]));
        Assert.Equal(5, MusicBuilder.CdTrackOfRoom(f, plan, f.Rooms[3]));
        Assert.Equal("03_SALA_S1.wav", plan[2].FileName(2));
        // a música de sala que já está no CD (misturada) não entra de novo pela sala de som
        f.Uses.Remove(MusicUse.Perseguicao);
        Assert.DoesNotContain(MusicBuilder.Plan(f), p => p.Key == "SALA");
    }

    /// <summary>12/11/2026: a mesma música e o mesmo ambiente com 5% de diferença no volume do ambiente ocupam o disco
    /// duas vezes; o build avisa, e com o volume igual viram uma faixa só.</summary>
    [Fact]
    public void AlmostEqualRoomTracksAreReported()
    {
        MusicFile f = Sample();
        Assert.Empty(MusicBuilder.Repetidas(MusicBuilder.Plan(f)));
        f.Rooms[2].AmbienceVolume = 45;
        List<CdMusicItem> plan = MusicBuilder.Plan(f);
        Assert.Equal(["TEMA", "SALA", "SALA_S1", "SALA_S2", "AMB_S3", "EXTRA"], plan.Select(p => p.Key));
        Assert.Single(MusicBuilder.Repetidas(plan), a => a.Contains("SALA_S1 e SALA_S2", StringComparison.Ordinal));
        f.Rooms[2].AmbienceVolume = 20; // a diferença grande é escolha (outra mistura): não avisa
        Assert.Empty(MusicBuilder.Repetidas(MusicBuilder.Plan(f)));
    }

    [Fact]
    public void TenseVariantFollowsTheRoomTrackWithTheSameAmbience()
    {
        // G1: a variante tensa entra logo depois da faixa da sala (no XA, no mesmo grupo) e leva o mesmo ambiente
        MusicFile f = Sample();
        f.Rooms[1].TenseMusic = "EXTRA";
        List<CdMusicItem> plan = MusicBuilder.Plan(f);
        // a EXTRA já está no CD (misturada como variante): a sala de som não a põe de novo
        Assert.Equal(["TEMA", "SALA", "SALA_S1", "EXTRA_T1", "AMB_S3"], plan.Select(p => p.Key));
        Assert.Equal(5, MusicBuilder.CdTrackOfRoomTense(f, plan, f.Rooms[1]));
        Assert.Equal("audio/ambientes/chuva.wav", plan[3].Ambience);
        Assert.Equal(0, MusicBuilder.CdTrackOfRoomTense(f, plan, f.Rooms[2]));
        f.Rooms[1].TenseMusic = "NAOEXISTE";
        Assert.Equal(0, MusicBuilder.CdTrackOfRoomTense(f, MusicBuilder.Plan(f), f.Rooms[1]));
    }

    [Fact]
    public void ValidationCatchesBrokenReferencesAndBigScares()
    {
        MusicFile f = Sample();
        Assert.Empty(f.Validate());
        f.Uses[MusicUse.Final] = "NADA";
        f.Rooms[1].Music = "NADA2";
        f.Scares.Add(new ScareDef { Id = "S1", Source = "a.wav", Clip = 8, Rate = 44100 }); // 8 s a 44,1 kHz não cabe em 64 KB
        f.Scares.Add(new ScareDef { Id = "S2", Source = "b.wav", Kind = ScareKind.Area, Room = 0 });
        f.Scares.Add(new ScareDef { Id = "S3", Source = "c.wav", MinSeconds = 10, MaxSeconds = 5 });
        List<string> p = f.Validate();
        Assert.Contains(p, x => x.Contains("NADA", StringComparison.Ordinal));
        Assert.Contains(p, x => x.Contains("NADA2", StringComparison.Ordinal));
        Assert.Contains(p, x => x.Contains("64 KB", StringComparison.Ordinal));
        Assert.Contains(p, x => x.Contains("precisa de uma sala", StringComparison.Ordinal));
        Assert.Contains(p, x => x.Contains("mínimo ≤ máximo", StringComparison.Ordinal));
    }

    [Fact]
    public void ScareSimFollowsKindsChanceAndOnce()
    {
        // área: toca ao entrar (não enquanto fica dentro); uma vez só: só a 1ª
        var area = new ScareDef { Id = "A", Source = "a", Room = 2, Kind = ScareKind.Area, Min = [-1, -3, -1], Max = [1, 0, 1], Chance = 100 };
        var once = new ScareDef { Id = "O", Source = "o", Room = 2, Kind = ScareKind.Area, Min = [-1, -3, -1], Max = [1, 0, 1], Chance = 100, Once = true };
        var sim = new ScareSim([area, once], 1);
        sim.EnterRoom(2);
        for (int k = 0; k < 3; k++)
        {
            sim.Update(2, 0, -100, 0, 100);   // entra
            sim.Update(2, 0, -100, 0, 100);   // continua dentro
            sim.Update(2, 5000, -100, 0, 100); // sai
        }
        Assert.Equal(new uint[] { 3, 1 }, sim.Played);
        // aleatório de 1 a 2 s, chance 100%: em 60 s toca entre 29 e 60 vezes; noutra sala, nada
        var rnd = new ScareDef { Id = "R", Source = "r", Room = 1, Kind = ScareKind.Aleatorio, MinSeconds = 1, MaxSeconds = 2, Chance = 100 };
        var s2 = new ScareSim([rnd], 5);
        s2.EnterRoom(1);
        for (int i = 0; i < 600; i++) s2.Update(1, 0, 0, 0, 100);
        Assert.InRange(s2.Played[0], 29u, 60u);
        var s3 = new ScareSim([rnd], 5);
        s3.EnterRoom(7);
        for (int i = 0; i < 600; i++) s3.Update(7, 0, 0, 0, 100);
        Assert.Equal(0u, s3.Played[0]);
        // ao entrar: uma vez por entrada
        var enter = new ScareDef { Id = "E", Source = "e", Room = 1, Kind = ScareKind.AoEntrar, MinSeconds = 2, MaxSeconds = 2, Chance = 100 };
        var s4 = new ScareSim([enter], 3);
        s4.EnterRoom(1);
        for (int i = 0; i < 100; i++) s4.Update(1, 0, 0, 0, 100);
        s4.EnterRoom(1);
        for (int i = 0; i < 100; i++) s4.Update(1, 0, 0, 0, 100);
        Assert.Equal(2u, s4.Played[0]);
    }

    [Fact]
    public void ExamineScaresNeedTheButtonInsideTheArea()
    {
        var bau = new ScareDef { Id = "BAU", Source = "b", Room = 1, Kind = ScareKind.AoExaminar, Min = [-1, -3, -1], Max = [1, 0, 1], Chance = 100 };
        var sim = new ScareSim([bau], 9);
        sim.EnterRoom(1);
        sim.Update(1, 0, -100, 0, 100);                    // dentro, sem apertar: nada
        Assert.Equal(0u, sim.Played[0]);
        sim.Update(1, 0, -100, 0, 100, interact: true);    // apertou dentro: toca
        sim.Update(1, 0, -100, 0, 100, interact: true);    // apertou de novo: toca de novo (não é "uma vez só")
        sim.Update(1, 5000, -100, 0, 100, interact: true); // apertou fora: nada
        Assert.Equal(2u, sim.Played[0]);
        // validação: ao examinar precisa de uma sala; volume da sala de 0 a 200
        var f = new MusicFile { Scares = [new ScareDef { Id = "X", Source = "x", Kind = ScareKind.AoExaminar, Room = 0 }] };
        f.Rooms[1] = new RoomMusicDef { Volume = 250 };
        Assert.Contains(f.Validate(), p => p.Contains("ao examinar precisa", StringComparison.Ordinal));
        Assert.Contains(f.Validate(), p => p.Contains("volume da música", StringComparison.Ordinal));
    }

    [Fact]
    public void CoversAreGeneratedOrCutFromAnImage()
    {
        string proj = Path.Combine(Path.GetTempPath(), "ps1mus_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(proj);
        try
        {
            // gerada: cor do modo (perseguição = vermelho em cima), 96x96
            Ps1Engine.Core.Video.RgbFrame g = MusicCovers.Generate(proj, 6, "Shifting Creatures", MusicMode.Perseguicao, "Terror");
            Assert.Equal((96, 96), (g.Width, g.Height));
            int i = (10 * 96 + 2) * 3; // perto da borda, fora dos textos
            Assert.True(g.Pixels[i] > 150 && g.Pixels[i + 1] < 60, "vermelho no alto");
            // imagem: um retângulo largo azul|verde cortado no quadrado do meio (o verde do meio fica)
            string img = Path.Combine(proj, "capa.png");
            using (var bmp = new SkiaSharp.SKBitmap(300, 100))
            {
                bmp.Erase(SkiaSharp.SKColors.Blue);
                using (var c = new SkiaSharp.SKCanvas(bmp)) c.DrawRect(100, 0, 100, 100, new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Lime });
                using var data = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(img, data.ToArray());
            }
            Ps1Engine.Core.Video.RgbFrame cut = MusicCovers.FromImage(img);
            int mid = (48 * 96 + 48) * 3;
            Assert.Equal(new byte[] { 0, 255, 0 }, cut.Pixels[mid..(mid + 3)]);
            // build: uma capa por faixa (a com imagem e a gerada), as que sobram saem; o C confere o centro da 1ª
            Directory.CreateDirectory(Path.Combine(proj, "audio"));
            File.Copy(img, Path.Combine(proj, "audio", "capa.png"));
            var f = new MusicFile
            {
                Tracks = [new MusicTrackDef { Id = "A", Title = "A", Source = "a.wav", Cover = "audio/capa.png" }, new MusicTrackDef { Id = "B", Title = "B", Source = "b.wav" }],
            };
            List<CdMusicItem> plan = MusicBuilder.Plan(f);
            Directory.CreateDirectory(Path.Combine(proj, MusicCovers.Folder));
            File.WriteAllBytes(Path.Combine(proj, MusicCovers.Folder, "capa09.tim"), [1]);
            var problems = new List<string>();
            var covers = MusicCovers.Build(proj, f, plan.Select((it, k) => (it, k + 2)), problems);
            Assert.Empty(problems);
            Assert.Equal([2, 3], covers.Select(c => c.CdTrack));
            Assert.False(File.Exists(Path.Combine(proj, MusicCovers.Folder, "capa09.tim")));
            var done = plan.Select((it, k) => (it, k + 2, 300, 4.0)).ToList();
            MusicCodegen.Write(proj, f, plan, done, covers);
            string code = File.ReadAllText(Path.Combine(proj, "src", "music_data.c"));
            Assert.Contains("\\\\ASSETS\\\\COVERS\\\\CAPA02.TIM;1", code, StringComparison.Ordinal); // no C: barras dobradas
            var (r, gg, b) = Ps1Engine.Core.World.SplashImage.CenterColor(covers[0].Tim)!.Value;
            Assert.Contains($"const CoverCheck g_CoverCheck = {{ 0, {{ {r}, {gg}, {b} }}, 0 }};", code, StringComparison.Ordinal);
            Assert.Equal((0, 255, 0), ((int)r, (int)gg, (int)b));
        }
        finally
        {
            Directory.Delete(proj, recursive: true);
        }
    }

    private static byte[] FakeXa(int channel, int sectors, byte fill)
    {
        var x = new byte[sectors * XaMusic.Sector];
        for (int j = 0; j < sectors; j++)
        {
            int at = j * XaMusic.Sector;
            byte[] sub = [1, (byte)channel, (byte)(j == sectors - 1 ? 0xE4 : 0x64), 1];
            sub.CopyTo(x, at);
            sub.CopyTo(x, at + 4);
            x[at + 8] = fill;
            x[at + 9] = (byte)j;
        }
        return x;
    }

    [Fact]
    public void XaInterleavesEightChannelsLoopsAndPadsWithSilence()
    {
        // canal 0: 3 setores com loop; canal 1: 1 setor sem loop; canais 2..7: vazios (silêncio)
        byte[] xa = XaMusic.Interleave([(FakeXa(0, 3, 0xA0), true), (FakeXa(1, 1, 0xB0), false)]);
        Assert.Equal(3 * 8 * XaMusic.Sector, xa.Length);
        byte At(int sector, int offset) => xa[sector * XaMusic.Sector + offset];
        for (int j = 0; j < 3; j++)
        {
            for (int k = 0; k < 8; k++)
            {
                int s = j * 8 + k;
                Assert.Equal(1, At(s, 0));          // arquivo 1
                Assert.Equal(k, At(s, 1));          // o canal certo em cada posição
                Assert.Equal(0, At(s, 2) & 0x80);   // sem fim de arquivo (o jogo recomeça pelo tempo)
                Assert.Equal(At(s, 0), At(s, 4));   // subcabeçalho repetido
            }
            Assert.Equal(0xA0, At(j * 8, 8));       // canal 0: a música, setor j
            Assert.Equal(j, At(j * 8, 9));
        }
        Assert.Equal(0xB0, At(1, 8));               // canal 1, 1º grupo: a música
        Assert.Equal(0, At(9, 8));                  // canal 1 sem loop: silêncio depois do fim
        Assert.Equal(0, At(2, 8));                  // canal 2 vazio: silêncio
        // loop: canal 0 com 2 setores num arquivo de 3 repete o 1º
        byte[] rep = XaMusic.Interleave([(FakeXa(0, 2, 0xC0), true), (FakeXa(1, 3, 0xD0), true)]);
        Assert.Equal(0, rep[(2 * 8) * XaMusic.Sector + 9]); // o setor 0 de novo no grupo 2
        Assert.Throws<ArgumentException>(() => XaMusic.Interleave([.. Enumerable.Range(0, 9).Select(k => (FakeXa(k, 1, 0), true))]));
    }

    [Fact]
    public void XaBuildMakesOneFileForUpToEightSongs()
    {
        if (Ffmpeg.Find() is not { } ff || VideoEncoder.FindTool() is null) return; // precisa do FFmpeg e do psxavenc
        string proj = Path.Combine(Path.GetTempPath(), "ps1mus_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(proj, "audio"));
        try
        {
            Assert.Null(Ffmpeg.Run(ff, ["-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=440:duration=4", Path.Combine(proj, "audio", "a.wav")]));
            Assert.Null(Ffmpeg.Run(ff, ["-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=660:duration=2", Path.Combine(proj, "audio", "b.wav")]));
            new MusicFile
            {
                Format = MusicFormat.Xa,
                Tracks = [new MusicTrackDef { Id = "A", Title = "A", Source = "audio/a.wav" }, new MusicTrackDef { Id = "B", Title = "B", Source = "audio/b.wav" }],
                Uses = new() { [MusicUse.Inicio] = "A", [MusicUse.Perseguicao] = "B" },
            }.Save(proj);
            MusicBuildResult r = MusicBuilder.Build(proj);
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            string xa = Path.Combine(proj, "assets", "xa", "mus1.xa");
            Assert.True(File.Exists(xa));
            Assert.False(Directory.Exists(Path.Combine(proj, "music")) && Directory.GetFiles(Path.Combine(proj, "music"), "*.wav").Length > 0); // nada de CD-DA
            byte[] d = File.ReadAllBytes(xa);
            int sectors = d.Length / XaMusic.Sector;
            // 4 s a 18,75 setores por segundo = 75 setores de música; x 8 canais
            Assert.Equal(75 * 8, sectors);
            Assert.All(Enumerable.Range(0, sectors), s => Assert.Equal(s % 8, d[s * XaMusic.Sector + 1]));
            Assert.All(r.Tracks, t => Assert.Equal(sectors, t.Sectors));
            string c = File.ReadAllText(Path.Combine(proj, "src", "music_data.c"));
            Assert.Contains("const uint8_t g_MusicXa = 1;", c, StringComparison.Ordinal);
            Assert.Contains("\\\\ASSETS\\\\XA\\\\MUS1.XA;1\", 3, 1, 1, 0,", c, StringComparison.Ordinal); // B no canal 1
            // de volta para CD-DA: o XA sai e as faixas voltam para music/
            MusicFile f = MusicFile.Load(proj);
            f.Format = MusicFormat.CdDa;
            f.Save(proj);
            Assert.True(MusicBuilder.Build(proj).Ok);
            Assert.False(File.Exists(xa));
            Assert.Equal(2, Directory.GetFiles(Path.Combine(proj, "music"), "*.wav").Length);
        }
        finally
        {
            Directory.Delete(proj, recursive: true);
        }
    }

    [Fact]
    public void CodegenHasTracksUsesRoomsScaresAndTheCheck()
    {
        string proj = Path.Combine(Path.GetTempPath(), "ps1mus_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(proj);
        try
        {
            MusicFile f = Sample();
            f.Scares.Add(new ScareDef { Id = "TROVAO", Name = "Trovão", Source = "audio/sustos/t.wav", Room = 1, MinSeconds = 5, MaxSeconds = 9, Flash = true });
            f.Scares.Add(new ScareDef { Id = "SINO", Name = "Sino", Source = "audio/sustos/s.wav", Room = 2, Vibrato = true });
            List<CdMusicItem> plan = MusicBuilder.Plan(f);
            var done = plan.Select((it, i) => (it, i + 2, 300 + i, 4.0)).ToList();
            MusicCodegen.Write(proj, f, plan, done);
            string c = File.ReadAllText(Path.Combine(proj, "src", "music_data.c"));
            Assert.Contains("const uint32_t g_MusicTrackCount = 5;", c, StringComparison.Ordinal);
            Assert.Contains("const uint8_t g_MusicUse[MUSIC_USE_COUNT] = { 2, 2, 0, 0, 0, 0, 3 };", c, StringComparison.Ordinal);
            Assert.Contains("{ 1, 4, 100, 0, 0 },", c, StringComparison.Ordinal); // sala 1: faixa 4, volume 100%
            Assert.Contains("{ \"TROVAO\", 1, 0, 100, 0, 1, 90, 0,", c, StringComparison.Ordinal);
            Assert.Contains("{ \"SINO\", 2, 0, 100, 0, 0, 90, 1,", c, StringComparison.Ordinal); // vibrato (PMON) ligado
            Assert.Contains("volume, vibrato;", File.ReadAllText(Path.Combine(proj, "include", "music_data.h")), StringComparison.Ordinal);
            Assert.Contains($"const uint16_t g_ScareCheck[2] = {{ {ScareSim.TestRun(f.Scares)[0]}, {ScareSim.TestRun(f.Scares)[1]} }};", c, StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(proj, "include", "music_data.h")));
        }
        finally
        {
            Directory.Delete(proj, recursive: true);
        }
    }

    [Fact]
    public void BuildConvertsToCdAudioAndCleansOnlyItsOwnFiles()
    {
        if (Ffmpeg.Find() is not { } ff) return; // sem o FFmpeg este computador não converte
        string proj = Path.Combine(Path.GetTempPath(), "ps1mus_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(proj, "audio"));
        try
        {
            // 3 s de tom e 1 s de chiado (o ambiente repete até o fim da música)
            Assert.Null(Ffmpeg.Run(ff, ["-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=440:duration=3", Path.Combine(proj, "audio", "tema.mp3")]));
            Assert.Null(Ffmpeg.Run(ff, ["-v", "error", "-y", "-f", "lavfi", "-i", "anoisesrc=d=1:a=0.2", Path.Combine(proj, "audio", "chuva.wav")]));
            new MusicFile
            {
                Tracks = [new MusicTrackDef { Id = "TEMA", Title = "Tema", Source = "audio/tema.mp3", FadeOut = 1, Loop = false }],
                Uses = new() { [MusicUse.Inicio] = "TEMA" },
                Rooms = new() { [1] = new RoomMusicDef { Music = "TEMA", Ambience = "audio/chuva.wav" } },
            }.Save(proj);
            Directory.CreateDirectory(Path.Combine(proj, "music"));
            File.WriteAllBytes(Path.Combine(proj, "music", "01_MEU.wav"), [1, 2, 3]); // posto à mão: nunca é apagado
            MusicBuildResult r = MusicBuilder.Build(proj);
            Assert.True(r.Ok, string.Join("; ", r.Problems));
            Assert.Equal(2, r.Tracks.Count);
            foreach (var (it, track, sectors, secs) in r.Tracks)
            {
                using var w = new BinaryReader(File.OpenRead(Path.Combine(proj, "music", it.FileName(track - 2))));
                w.ReadBytes(22);
                Assert.Equal(2, w.ReadInt16());      // estéreo
                Assert.Equal(44100, w.ReadInt32());  // 44,1 kHz
                Assert.InRange(secs, 2.9, 3.1);
                Assert.Equal(300, sectors);          // menos de 4 s: o mínimo do CD
            }
            Assert.True(File.Exists(Path.Combine(proj, "music", "01_MEU.wav")));
            // de novo sem mudar: não converte (a impressão digital bate)
            DateTime t = File.GetLastWriteTimeUtc(Path.Combine(proj, "music", "01_TEMA.wav"));
            Assert.True(MusicBuilder.Build(proj).Ok);
            Assert.Equal(t, File.GetLastWriteTimeUtc(Path.Combine(proj, "music", "01_TEMA.wav")));
            // tirar a sala: a faixa misturada (feita pelo build) sai; a posta à mão fica
            MusicFile f = MusicFile.Load(proj);
            f.Rooms.Clear();
            f.Save(proj);
            Assert.True(MusicBuilder.Build(proj).Ok);
            Assert.False(File.Exists(Path.Combine(proj, "music", "02_TEMA_S1.wav")));
            Assert.True(File.Exists(Path.Combine(proj, "music", "01_MEU.wav")));
        }
        finally
        {
            Directory.Delete(proj, recursive: true);
        }
    }

    [Fact]
    public void AssetsGetSafeNamesAndScaresAreClipped()
    {
        Assert.Equal("menu_downtempo_drifting_saturated", MusicAssets.SafeName("Menu Downtempo (drifting & saturated)"));
        Assert.Equal("cancao_da_noite", MusicAssets.SafeName("Canção da Noite"));
        Assert.Equal("NOMORER", MusicAssets.FreeId([], "No More Running", 7));
        Assert.Equal("TEMA2", MusicAssets.FreeId(["TEMA"], "tema", 8));
        if (Ffmpeg.Find() is not { } ff) return;
        string proj = Path.Combine(Path.GetTempPath(), "ps1mus_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(proj);
        try
        {
            string src = Path.Combine(proj, "Trovão Forte 03.wav");
            Assert.Null(Ffmpeg.Run(ff, ["-v", "error", "-y", "-f", "lavfi", "-i", "anoisesrc=d=20", "-ac", "2", src]));
            string rel = MusicAssets.Import(proj, src, MusicAssets.ScareDir, 4);
            Assert.Equal("audio/sustos/trovao_forte_03.wav", rel);
            Assert.InRange(MusicLibrary.WavSeconds(Path.Combine(proj, rel)) ?? 0, 4.9, 5.1); // corte + 1 s
        }
        finally
        {
            Directory.Delete(proj, recursive: true);
        }
    }
}

/// <summary>Aba Músicas pela interface: biblioteca, acrescentar música/ambiente/susto, onde toca e a foto.</summary>
[Collection("Studio")]
public sealed class MusicUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public MusicUiTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        try
        {
            CliContractsTests.DeleteTempProject(_project);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    private static T Field<T>(Avalonia.Controls.Panel form, int index) where T : Avalonia.Controls.Control =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(form).OfType<T>().ElementAt(index);

    [AvaloniaFact]
    public void TabShowsTheLibraryAndAddsMusicAmbienceAndScares()
    {
        var w = new MainWindow { Width = 1700, Height = 1100 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(8, w.MusicData.Tracks.Count); // o music.json do exemplo
        string before = File.ReadAllText(MusicFile.PathIn(_project));
        MainWindow.AbrirAba(w.FindControl<TabItem>("MusicTab"));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(before, File.ReadAllText(MusicFile.PathIn(_project))); // abrir a aba não regrava nada
        if (MusicLibrary.FindDefault() != null)
        {
            Assert.Equal(618, w.LoadLibraryNow());
            Assert.NotEmpty(w.MusicLibraryShown);
            MusicEntry song = w.MusicLibraryShown.First(e => e.Title.StartsWith("Cosmic Horror", StringComparison.Ordinal));
            Assert.True(w.AddFromLibrary(song));
            Assert.Equal("COSMICHO", MusicFile.Load(_project).Tracks[^1].Id);
            Assert.True(File.Exists(Path.Combine(_project, "audio", "musicas", "05_cosmic_horror.mp3")));
            MusicEntry rain = w.MusicLibraryShown.First(e => e.Title == "Chuva na janela 01");
            Assert.True(w.AddLibraryAmbience(rain, 2));
            Assert.Equal("audio/ambientes/rain-window-01.wav", MusicFile.Load(_project).Rooms[2].Ambience);
            if (Ffmpeg.Find() != null)
            {
                MusicEntry bell = w.MusicLibraryShown.First(e => e.Title == "Ghost in a bell");
                Assert.True(w.AddLibraryScare(bell, 1));
                Assert.Equal(1, MusicFile.Load(_project).Scares[^1].Room);
            }
        }
        // onde toca: o final passa a ser a 1ª música
        Field<ComboBox>(w.MusicUsesPanel!, 2).SelectedIndex = 1;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(MusicFile.Load(_project).Tracks[0].Id, MusicFile.Load(_project).Uses[MusicUse.Final]);
        // capa: uma imagem escolhida vai para audio/capas
        string png = Path.Combine(Path.GetTempPath(), $"capa_{Guid.NewGuid():N}.png");
        using (var bmp = new SkiaSharp.SKBitmap(64, 64))
        {
            bmp.Erase(SkiaSharp.SKColors.Orange);
            using var data = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(png, data.ToArray());
        }
        try
        {
            w.MusicTrackList!.SelectedIndex = 0;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.True(w.SetTrackCover(png));
            Assert.StartsWith("audio/capas/capa_", MusicFile.Load(_project).Tracks[0].Cover, StringComparison.Ordinal);
            Assert.True(w.SetTrackCover(string.Empty));
            Assert.Equal(string.Empty, MusicFile.Load(_project).Tracks[0].Cover);
        }
        finally
        {
            File.Delete(png);
        }
        // tirar uma música: os usos dela saem
        w.MusicTrackList!.SelectedIndex = 0;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(w.RemoveTrack());
        Assert.DoesNotContain(MusicUse.Final, MusicFile.Load(_project).Uses.Keys);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "musicas_aba.png"));
        w.Close();
    }
}
