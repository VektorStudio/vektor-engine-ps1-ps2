using System.Numerics;
using Ps1Engine.Core.Cutscenes;
using System.Globalization;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Filme3d;
using Ps1Engine.Core.MathFix;
using Ps1Engine.Core.Ps2.Captura;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O Filme 3D (itens 54c e 54d) na parte comum e no PS1: o assado da tomada (o corte, a grade de 59,94 Hz, o espaço da
/// cena com a câmera do celular), os passos e as falas, o clipe <c>f3d_nome</c> nas peças do jogador do PS1 e a cena do
/// <c>cutscenes.json</c>. A tomada é a sintética do <see cref="Filme3dExemplo"/> (o ator parado no mundo, a câmera dando
/// a volta): cada teste também confere que a conta errada reprovaria.
/// </summary>
public sealed partial class Filme3dTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "f3d_" + Guid.NewGuid().ToString("N"));
    private readonly string _tomada;

    public Filme3dTests()
    {
        Directory.CreateDirectory(_dir);
        _tomada = Path.Combine(_dir, "exemplo.psmov3d");
        Filme3dExemplo.Gravar(_tomada, 4.0);
    }

    public void Dispose() => Directory.Delete(_dir, true);

    private static Filme3dDef Def(double ini = 0, double fim = 0) => new()
    {
        Nome = "exemplo", Tomada = "exemplo.psmov3d", Inicio = ini, Fim = fim, Camera = CameraFilme.Celular,
        DistanciaM = Vector3.Distance(Filme3dExemplo.Camera(0, 4).Pos, new Vector3(0, Filme3dExemplo.AlturaQuadril, 0)),
    };

    [Fact]
    public void ATomadaGravadaPeloStudioELidaComoADoApp()
    {
        Psmov3d t = Psmov3d.Ler(_tomada);
        Assert.Equal(Filme3dExemplo.Taxa, t.TaxaAudio);
        Assert.Equal(Filme3dExemplo.Fps, t.Fps);
        Assert.Equal(121, t.Quadros.Count);
        Assert.Equal(Filme3dAssar.Feicoes52, t.Nomes);
        Assert.Equal(Filme3dExemplo.Taxa, t.TaxaDoWav());
        Assert.InRange(t.Segundos, 4.0 - 1e-9, 4.0 + 1e-9);
        // a boca pelo nome da feição (no meio da 1ª fala ela mexe; fora das falas, fechada)
        Assert.Equal(0f, t.Feicao(t.Quadros[0], "jawOpen"));
        Assert.True(t.Quadros.Where(q => Filme3dExemplo.Fala(q.T)).Max(q => t.Feicao(q, "jawOpen")) > 0.9f);
        Assert.All(t.Quadros, q => Assert.NotNull(q.Camera));
        Assert.Equal(8 + 4 + 4 + 32 * 16 + 52 * 4 + 16 + 2 * 21 * 12 + 28, Psmov3d.BytesPorQuadro(52));
    }

    [Fact]
    public void OFilmeCaiNaGradeDe2997PorSegundoPeloRelogioDoAudio()
    {
        Psmov3d t = Psmov3d.Ler(_tomada);
        Filme3dAssado a = Filme3dAssar.Assar(t, Def(), ModoVideo.Ntsc);
        // 4 s na grade de 30000/1001 (o passo 2 da de 60000/1001): ⌊4 · 30000/1001⌋ + 1 = 120 quadros
        Assert.Equal(120, a.Quadros.Count);
        Assert.Equal(2, a.Passo);
        Assert.Equal(119 * 2002 / 60000.0, a.Quadros[^1].T, 12);
        // com 30 fixos (o erro da grade de 60 Hz) seriam 121, e o último cairia em 4,000 s em vez de 3,971 s
        Assert.NotEqual((int)Math.Floor(4.0 * 30) + 1, a.Quadros.Count);
        Filme3dAssado pal = Filme3dAssar.Assar(t, Def(), ModoVideo.Pal);
        Assert.Equal(101, pal.Quadros.Count);
        // o corte: de 1 a 2 s, o áudio começa na amostra 48.000
        Filme3dAssado c = Filme3dAssar.Assar(t, Def(1, 2), ModoVideo.Ntsc);
        Assert.Equal(30, c.Quadros.Count);
        Assert.Equal(48000, c.AmostraInicio);
        Assert.Equal(new GradeDeTempo(ModoVideo.Ntsc).AmostraDoQuadro(60, 48000), c.Amostras);
    }

    [Fact]
    public void ACameraDoCelularVaiParaOEspacoDaCenaEOAtorFicaParado()
    {
        Psmov3d t = Psmov3d.Ler(_tomada);
        Filme3dAssado a = Filme3dAssar.Assar(t, Def(), ModoVideo.Ntsc);
        Assert.Equal(1f, a.Escala, 4); // o ator e o personagem têm 1,70 m
        // no 1º quadro o celular fica no eixo +Z, a 2,5 m na horizontal e a 1,4 m do chão
        QuadroAssado q0 = a.Quadros[0];
        Assert.InRange(Vector3.Distance(q0.CamPos, new Vector3(0, Filme3dExemplo.AlturaCamera, Filme3dExemplo.DistanciaCamera)), 0, 0.01f);
        // e olha para o quadril (0, 0,9, 0)
        Vector3 olha = Vector3.Normalize(q0.CamAlvo - q0.CamPos), quer = Vector3.Normalize(new Vector3(0, Filme3dExemplo.AlturaQuadril, 0) - q0.CamPos);
        Assert.True(Vector3.Dot(olha, quer) > 0.9999f);
        // no fim o celular deu 40° de volta em torno do ator (de −20° a +20° no mundo do ARCore)
        QuadroAssado qf = a.Quadros[^1];
        double ang = 40.0 * qf.T / 4.0 * Math.PI / 180;
        var esperado = new Vector3((float)(Filme3dExemplo.DistanciaCamera * Math.Sin(ang)), Filme3dExemplo.AlturaCamera, (float)(Filme3dExemplo.DistanciaCamera * Math.Cos(ang)));
        Assert.InRange(Vector3.Distance(qf.CamPos, esperado), 0, 0.01f);
        // o ator não gira com a câmera: ele olha para o +Z do mundo, que na cena fica 20° para o lado (o celular começou a
        // −20° e a cena põe o celular do começo no eixo +Z); o nariz aponta para lá em todos os quadros
        Vector3 frente = Vector3.Normalize(Vector3.Transform(new Vector3(0, 0.02f, 0.10f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 20 * MathF.PI / 180)));
        foreach (QuadroAssado q in a.Quadros)
        {
            Vector3 nariz = Vector3.Normalize(q.Corpo![27] - q.Corpo[26]);
            Assert.True(Vector3.Dot(nariz, frente) > 0.999f, $"o nariz virou no quadro {q.T:0.00} s: {nariz}");
        }
        // a conta errada (os pontos do app direto, sem a pose do celular e o giro da imagem): o ator gira 90° e mais a volta
        QuadroFilme3d bruto = t.Quadros[^1];
        Vector3 errado = Vector3.Normalize(bruto.Corpo![27].P - bruto.Corpo[26].P);
        Assert.True(Vector3.Dot(errado, frente) < 0.95f);
    }

    [Fact]
    public void SemADistanciaACameraDoCelularNaoSai()
    {
        Psmov3d t = Psmov3d.Ler(_tomada);
        Filme3dDef f = Def();
        f.DistanciaM = null;
        Assert.Throws<ArgumentException>(() => Filme3dAssar.Assar(t, f, ModoVideo.Ntsc));
        var arq = new Filme3dArquivo { Filmes = [f] };
        var (erros, _) = arq.Validar(_dir);
        Assert.Contains(erros, e => e.Contains("distância", StringComparison.Ordinal));
        f.Camera = CameraFilme.Fixa;
        Filme3dAssado a = Filme3dAssar.Assar(t, f, ModoVideo.Ntsc);
        Assert.Equal(new Vector3(0, 1.5f, 3), a.Quadros[0].CamPos);
    }

    [Fact]
    public void OsPassosDaMarchaEAsFalasSaemDaTomada()
    {
        Psmov3d t = Psmov3d.Ler(_tomada);
        Filme3dAssado a = Filme3dAssar.Assar(t, Def(), ModoVideo.Ntsc);
        // a marcha: um ciclo a cada 1,2 s, o pé de apoio troca a cada 0,6 s
        List<double> passos = Filme3dExportar.Passos(a);
        Assert.InRange(passos.Count, 5, 7);
        foreach (double p in passos)
        {
            double resto = p % 0.6;
            Assert.True(Math.Min(resto, 0.6 - resto) < 0.07, $"o passo em {p:0.000} s não cai na troca do pé");
        }
        // as falas: os 2 trechos com voz (0,5 a 1,5 s e 2,5 a 3,5 s), na resolução do lip-sync (1/15 s)
        short[]? pcm = Filme3dExportar.Audio(t, a, Def(), null, []);
        Assert.NotNull(pcm);
        var falas = Filme3dExportar.Falas(pcm, t.TaxaAudio);
        Assert.Equal(2, falas.Count);
        for (int i = 0; i < 2; i++)
        {
            Assert.InRange(falas[i].Ini, Filme3dExemplo.Falas[i].Ini - 0.07, Filme3dExemplo.Falas[i].Ini + 0.14);
            Assert.InRange(falas[i].Fim, Filme3dExemplo.Falas[i].Fim - 0.14, Filme3dExemplo.Falas[i].Fim + 0.07);
        }
    }

    [Fact]
    public void OFoleyPoeOPassoNaHoraDoToque()
    {
        Psmov3d t = Psmov3d.Ler(_tomada);
        Filme3dDef f = Def();
        f.Audio = false;
        Filme3dAssado a = Filme3dAssar.Assar(t, f, ModoVideo.Ntsc);
        short[] passo = [.. Enumerable.Range(0, 480).Select(i => (short)(i < 240 ? 8000 : -8000))];
        short[]? pcm = Filme3dExportar.Audio(t, a, f, (passo, 48000), []);
        Assert.NotNull(pcm);
        foreach (double p in Filme3dExportar.Passos(a))
        {
            int i = (int)Math.Round(p * 48000);
            Assert.Equal(8000, pcm[i]);
            Assert.Equal(-8000, pcm[i + 300]);
        }
        // sem o som de passo: nada (o aviso vai para a aba)
        var avisos = new List<string>();
        Assert.Null(Filme3dExportar.Audio(t, a, f, null, avisos));
        Assert.Single(avisos);
    }

    // ------------------------------------------------------------------ o PS1

    private string ProjetoPs1()
    {
        List<SceneObject> objs = CharacterPresets.Create("Humano", Vector3.Zero);
        SceneObject root = objs[0];
        root.Name = "Jogador";
        root.Profile = new CharacterProfile { Role = CharacterRole.Jogador };
        CharacterBuilder.Save(_dir, objs, root);

        var arq = new Filme3dArquivo { Filmes = [Def()] };
        arq.Salvar(_dir);
        return _dir;
    }

    [Fact]
    public void OFilmeViraOClipeF3dNasPecasDoJogadorDoPs1()
    {
        string dir = ProjetoPs1();
        var (root, objs, _) = Filme3dPs1.Jogador(dir)!.Value;
        var problemas = new List<string>();
        var clipes = Filme3dPs1.Clipes(dir, objs, root, problemas);
        Assert.Empty(problemas);
        var (nome, quadros) = Assert.Single(clipes);
        Assert.Equal("f3d_exemplo", nome);
        Assert.Equal(120, quadros.Count);
        // o antebraço direito acena (a pose muda de um quadro para o outro), o esquerdo quase não mexe (sem espelho: o PS1
        // tem o Y para baixo, e virar só o Y trocaria os lados); o quadril fica no lugar
        SceneObject ante = objs.First(o => o.Name == "AntebraçoD"), outro = objs.First(o => o.Name == "AntebraçoE"), quadril = objs.First(o => o.Name == "Quadril");
        float parado = Quaternios.Angulo(Quaternion.CreateFromRotationMatrix(quadros[0][outro.Id]), Quaternion.CreateFromRotationMatrix(quadros[6][outro.Id]));
        Assert.True(parado < 0.1f, $"o antebraço esquerdo girou {parado:0.000} rad (o lado trocado?)");
        float giro = Quaternios.Angulo(Quaternion.CreateFromRotationMatrix(quadros[0][ante.Id]), Quaternion.CreateFromRotationMatrix(quadros[6][ante.Id]));
        // sem o filtro o antebraço gira 0,597 rad entre os quadros 0 e 6; o filtro 1€ sem atraso deixa passar mais da metade
        Assert.True(giro > 0.3f, $"o antebraço quase não girou ({giro:0.000} rad)");
        Assert.InRange(Vector3.Distance(quadros[0][quadril.Id].Translation, quadros[60][quadril.Id].Translation), 0, 0.05f);
        // o build do PS1 leva o clipe no jogador, sem laço e sem os quadros dos passos
        CharacterBuildResult r = CharacterBuilder.Build(dir);
        Assert.True(r.Ok, string.Join("\n", r.Problems));
        BakedClip clip = Assert.Single(r.Characters[0].Clips, c => c.Name == "f3d_exemplo");
        Assert.False(clip.Loop);
        Assert.Empty(clip.Steps);
        Assert.Equal(120, clip.Frames);
    }

    [Fact]
    public void ACameraDaCenaDoPs1OlhaParaOAlvo()
    {
        var f = new Filme3dDef { AncoraX = 2, AncoraZ = -3, AncoraYaw = 30 };
        Vector3 pos = new(0.5f, 1.4f, 2.5f), alvo = new(0, 0.9f, 0);
        CameraKey k = Filme3dPs1.Chave(1, pos, alvo, f);
        // a mesma conta do jogo (CutsceneMath.CameraWorld): a câmera olha para o +Z dela
        Matrix4x4 m = CutsceneMath.CameraWorld(new Vector3(k.Position[0], k.Position[1], k.Position[2]), k.Yaw, k.Pitch);
        Vector3 frente = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, m));
        Matrix4x4 giro = Matrix4x4.CreateRotationY(30 * MathF.PI / 180);
        Vector3 Ps1(Vector3 v) => Vector3.Transform(new Vector3(-v.X, -v.Y, v.Z), giro) + new Vector3(2, 0, -3);
        Vector3 quer = Vector3.Normalize(Ps1(alvo) - Ps1(pos));
        Assert.True(Vector3.Dot(frente, quer) > 0.9999f, $"{frente} x {quer}");
        Assert.InRange(Vector3.Distance(new Vector3(k.Position[0], k.Position[1], k.Position[2]), Ps1(pos)), 0, 1e-4f);
    }

    [Fact]
    public void OFlashDoFilmeViraOFadeDoBrancoNaCenaDoPs1()
    {
        // item 57: a pista do flash no tempo real do PS1 é o fade "do branco" da cena (o cutscene.c soma o branco); no
        // vídeo (o STR) o flash já vem pintado nos quadros, e a cena só toca o vídeo
        string dir = ProjetoPs1();
        Filme3dArquivo arq = Filme3dArquivo.Ler(dir);
        Filme3dDef f = arq.Filmes[0];
        f.Flashes = [new FlashFilme { T = 1.0, Segundos = 0.5 }, new FlashFilme { T = 3.8, Segundos = 1.0, Forca = 0.5f }];
        arq.Salvar(dir);
        Filme3dAssado a = Filme3dAssar.Assar(Psmov3d.Ler(Filme3dArquivo.Tomada(dir, f)), f, ModoVideo.Ntsc);
        CutsceneDef c = Filme3dPs1.Cena(dir, f, a, null);
        Assert.Equal(3, c.Fades.Count); // a entrada do preto e os 2 flashes
        FadeClip f1 = c.Fades[1];
        Assert.Equal((1f, 1.5f, FadeKind.DoBranco), (f1.Start, f1.End, f1.Kind));
        Assert.Equal(c.Duration, c.Fades[2].End); // o 2º flash é cortado no fim da cena
        Assert.Equal((1f, true), CutsceneMath.FadeAt(c, 1.0f));
        Assert.Equal(0.5f, CutsceneMath.FadeAt(c, 1.25f).Amount, 3);
        Assert.Empty(c.Validate(null));
        Assert.Single(Filme3dPs1.Cena(dir, f, a, "F3DV01").Fades); // o vídeo: só a entrada
    }

    [Fact]
    public void AMusicaNasFalasAutomaticaOuAMao()
    {
        // DT-333: com "Música baixa na fala" ligado, a trilha 🔉 Música da cena sai das falas da tomada de exemplo (que tem
        // fala); desligado, fica a trilha posta à mão na cena (regravar o filme não apaga)
        string dir = ProjetoPs1();
        Filme3dArquivo arq = Filme3dArquivo.Ler(dir);
        Filme3dDef f = arq.Filmes[0];
        f.VolumeNaFala = 35;
        arq.Salvar(dir);
        Filme3dAssado a = Filme3dAssar.Assar(Psmov3d.Ler(Filme3dArquivo.Tomada(dir, f)), f, ModoVideo.Ntsc);
        CutsceneDef c = Filme3dPs1.Cena(dir, f, a, null);
        Assert.NotEmpty(c.Music);
        Assert.Equal(0, c.Music.Count % 2);
        for (int i = 0; i < c.Music.Count; i += 2)
        {
            Assert.Equal(35, c.Music[i].Volume);        // o começo da fala
            Assert.Equal(100, c.Music[i + 1].Volume);   // o fim da fala
            Assert.True(c.Music[i + 1].Time > c.Music[i].Time);
        }
        Assert.Empty(c.Validate(null));
        // à mão: o usuário troca a trilha na aba Cenas e desliga o automático; regravar mantém a dele
        CutscenesFile cenas = CutscenesFile.Load(dir);
        cenas.Cutscenes.Single(x => x.Id == c.Id).Music = [new MusicCue { Time = 0.5f, Volume = 20 }];
        cenas.Save(dir);
        f.Ducking = false;
        CutsceneDef mao = Filme3dPs1.Cena(dir, f, a, null);
        Assert.Equal((0.5f, 20), (mao.Music.Single().Time, mao.Music.Single().Volume));
        // e ligado de novo, volta às falas
        f.Ducking = true;
        Assert.Equal(c.Music.Count, Filme3dPs1.Cena(dir, f, a, null).Music.Count);
    }

    [Fact]
    public void ACenaDoFilmeNoPs1TemOClipeOSomEOsPassos()
    {
        string dir = ProjetoPs1();
        Filme3dDef f = Filme3dArquivo.Ler(dir).Filmes[0];
        Filme3dAssado a = Filme3dAssar.Assar(Psmov3d.Ler(Filme3dArquivo.Tomada(dir, f)), f, ModoVideo.Ntsc);
        CutsceneDef c = Filme3dPs1.Cena(dir, f, a, null);
        Assert.Equal("F3D_EXEMPLO", c.Id);
        Assert.InRange(c.Camera.Count, 2, CutsceneDef.MaxKeys);
        Assert.All(c.Actor, k => Assert.Equal("f3d_exemplo", k.Clip));
        Assert.Equal("F3D01", c.Sounds[0].Sound);
        Assert.Contains(c.Sounds, s => s.Sound == "PASSO");
        Assert.Empty(c.Validate(null));
        // o C: a marca do clipe é CUT_CLIP_FILME + 0 e a tabela tem o nome do clipe
        string src = CutsceneCodegen.Source(CutscenesFile.Load(dir));
        Assert.Contains("const char *const g_CutsceneFilms[1] = { \"f3d_exemplo\" };", src, StringComparison.Ordinal);
        Assert.Contains($", {Filme3dPs1.ClipeFilmeBase} }},", src, StringComparison.Ordinal);
        Assert.Contains("#define CUT_CLIP_FILME 100", CutsceneCodegen.Header, StringComparison.Ordinal);
        // os pontos-chave lineares seguem a câmera do filme de perto (a simplificação não estraga a trajetória)
        foreach (QuadroAssado q in a.Quadros)
        {
            CameraKey quer = Filme3dPs1.Chave((float)q.T, q.CamPos, q.CamAlvo, f);
            var (p, _, _) = CutsceneMath.CameraAt(c, (float)q.T);
            Assert.InRange(Vector3.Distance(p, new Vector3(quer.Position[0], quer.Position[1], quer.Position[2])), 0, 0.05f);
        }
        // o som do filme: 4 s a 11025 Hz no banco
        var sons = Filme3dPs1.Sons(dir, []);
        var (id, pcm) = Assert.Single(sons);
        Assert.Equal("F3D01", id);
        Assert.InRange(pcm.Length, (int)(3.9 * 11025), (int)(4.1 * 11025));
    }

    [GeneratedRegex(@"\{ \{ (-?\d+), (-?\d+), (-?\d+), (-?\d+) \}, \{ (-?\d+), (-?\d+), (-?\d+), (-?\d+) \}, (\d+), \{ (-?\d+), (-?\d+), (-?\d+), (-?\d+) \} \}")]
    private static partial Regex CasoQ12();

    [Fact]
    public void ATabelaDoQ12DoConsoleEADoStudio()
    {
        // DT-229: o FILMEQ12 do PS1 compara com uma tabela; ela tem de ser a conta do Ps1QuatQ12 do Studio
        string c = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "engines", "ps1", "src", "filme_q12.c"));
        var casos = CasoQ12().Matches(c);
        Assert.Equal(5, casos.Count);
        Ps1QuatQ12? primeiro = null;
        foreach (Match m in casos)
        {
            int[] v = [.. Enumerable.Range(1, 13).Select(i => int.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture))];
            Ps1QuatQ12 r = Ps1QuatQ12.Nlerp(new Ps1QuatQ12(v[0], v[1], v[2], v[3]), new Ps1QuatQ12(v[4], v[5], v[6], v[7]), v[8]);
            Assert.Equal((v[9], v[10], v[11], v[12]), (r.W, r.X, r.Y, r.Z));
            primeiro ??= r;
        }
        var mat = new int[3, 3];
        primeiro!.Value.ToGteMatrix3x3(mat);
        Assert.Contains($"s_mat[9] = {{ {string.Join(", ", mat.Cast<int>())} }}", c, StringComparison.Ordinal);
        // P07: o filme_q12.c é da engine única (engines/ps1), na lista ENGINE_C do Makefile do jogo
        Assert.Contains(" filme_q12 ", File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "projects", "MeuJogoPS1", "Makefile")), StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\{ ((?:-?\d+, ){12}-?\d+) \}")]
    private static partial Regex LinhaSlerp();

    [GeneratedRegex(@"\{ (\d+|1 << \d+), (\d+) \}")]
    private static partial Regex LinhaRaiz();

    [Fact]
    public void ASlerpEARaizDoQ12DoConsoleEADoStudio()
    {
        // P03: as tabelas do FILMEQ12 (a raiz e o Slerp) têm de ser a conta do Ps1QuatQ12 do Studio
        string c = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "engines", "ps1", "src", "filme_q12.c"));
        string slerp = c[c.IndexOf("s_slerp[18][13]", StringComparison.Ordinal)..];
        slerp = slerp[..slerp.IndexOf("};", StringComparison.Ordinal)];
        var linhas = LinhaSlerp().Matches(slerp);
        Assert.Equal(18, linhas.Count);
        int arco = 0;
        foreach (Match m in linhas)
        {
            int[] v = [.. m.Groups[1].Value.Split(", ").Select(s => int.Parse(s, CultureInfo.InvariantCulture))];
            var a = new Ps1QuatQ12(v[0], v[1], v[2], v[3]);
            var b = new Ps1QuatQ12(v[4], v[5], v[6], v[7]);
            Ps1QuatQ12 r = Ps1QuatQ12.Slerp(a, b, v[8]);
            Assert.Equal((v[9], v[10], v[11], v[12]), (r.W, r.X, r.Y, r.Z));
            if (r != Ps1QuatQ12.Nlerp(a, b, v[8])) arco++;
            // o Slerp em inteiros fica a menos de 2/4096 do Slerp em double em cada componente
            double dot = ((double)a.W * b.W + (double)a.X * b.X + (double)a.Y * b.Y + (double)a.Z * b.Z) / (4096.0 * 4096.0);
            double s = dot < 0 ? -1 : 1, om = Math.Acos(Math.Min(1, Math.Abs(dot))), t = v[8] / 4096.0;
            double wa = om < 1e-9 ? 1 - t : Math.Sin((1 - t) * om) / Math.Sin(om), wb = om < 1e-9 ? t : Math.Sin(t * om) / Math.Sin(om);
            double[] ideal = [wa * a.W + s * wb * b.W, wa * a.X + s * wb * b.X, wa * a.Y + s * wb * b.Y, wa * a.Z + s * wb * b.Z];
            double n = Math.Sqrt(ideal.Sum(d => d * d));
            int[] obtido = [r.W, r.X, r.Y, r.Z];
            for (int i = 0; i < 4; i++) Assert.InRange(Math.Abs(obtido[i] - (ideal[i] / n * 4096)), 0, 3);
        }
        Assert.True(arco >= 4, $"o arco tem de ser usado (e dar outro resultado que o Nlerp) nos casos de 90 e 179 graus: {arco}");
        string raiz = c[c.IndexOf("s_raiz[6][2]", StringComparison.Ordinal)..];
        raiz = raiz[..raiz.IndexOf("};", StringComparison.Ordinal)];
        var rs = LinhaRaiz().Matches(raiz);
        Assert.Equal(6, rs.Count);
        foreach (Match m in rs)
        {
            string e = m.Groups[1].Value;
            int val = e.StartsWith("1 << ", StringComparison.Ordinal) ? 1 << int.Parse(e[5..], CultureInfo.InvariantCulture) : int.Parse(e, CultureInfo.InvariantCulture);
            int esperado = (int)Math.Floor(Math.Sqrt((double)val * 4096));
            while ((long)(esperado + 1) * (esperado + 1) <= (long)val * 4096) esperado++;
            while ((long)esperado * esperado > (long)val * 4096) esperado--;
            Assert.Equal(esperado, int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
            Assert.Equal(esperado, Ps1QuatQ12.IntegerSqrt(val));
        }
        // a raiz em toda a faixa do int32 positivo, contra o isqrt exato
        for (long val = 1; val <= int.MaxValue; val = val * 3 / 2 + 1)
        {
            long v = val * 4096, r = (long)Math.Sqrt(v);
            while ((r + 1) * (r + 1) <= v) r++;
            while (r * r > v) r--;
            Assert.Equal(r, Ps1QuatQ12.IntegerSqrt((int)val));
        }
    }
}
