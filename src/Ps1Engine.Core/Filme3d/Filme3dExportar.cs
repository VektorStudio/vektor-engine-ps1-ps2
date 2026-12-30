using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Captura;

namespace Ps1Engine.Core.Filme3d;

/// <summary>Para qual console é a exportação.</summary>
public enum ConsoleFilme
{
    Ps1,
    Ps2,
}

/// <summary>
/// A exportação do Filme 3D (item 54d), em 3 modos, sobre o que já existe:
/// <list type="number">
/// <item><b>Em tempo real no jogo:</b> no PS2, o corpo vira o clipe <c>f3d_nome</c> do jogador (as matrizes de cada osso
/// por quadro, como os clipes do .glb), o rosto e a câmera vão no <c>src/filme3d_ia.c</c> (a engine toca com o
/// <c>filme3d.c</c>), o áudio vira o <c>VOZ/F3Dnn.VAG</c> do disco (o fluxo de voz, <c>voz.c</c>) e a cena entra no
/// <c>cinematicas.json</c> com a marca "filme"; no PS1, o clipe <c>f3d_nome</c> no personagem do jogador (as peças), a
/// câmera em pontos-chave e o som na cena do <c>cutscenes.json</c>;</item>
/// <item><b>Em vídeo do console:</b> o STR do PS1 (o <c>videos.json</c> e o psxavenc, tocado pela cena) e o MPEG-2 do
/// PS2 (o .m2v e o .ogg, no formato da intro);</item>
/// <item><b>Em MP4</b> (H.264 + AAC pelo FFmpeg do projeto).</item>
/// </list>
/// Os passos (o foley) e a fala (o ducking) saem da tomada: os toques dos pés e os trechos com voz.
/// </summary>
public static class Filme3dExportar
{
    public const string PrefixoClipe = "f3d_";

    /// <summary>A taxa do áudio do filme no PS2: a da mistura do fluxo de voz (o voz.c leva qualquer taxa para 24000 Hz).</summary>
    public const int TaxaVozPs2 = 24000;

    /// <summary>A taxa do som do filme no banco do PS1 (a menor das <see cref="GameSounds.Rates"/>: a fala longa cabe na Sound RAM).</summary>
    public const int TaxaSomPs1 = 11025;

    public static string Clipe(Filme3dDef f) => PrefixoClipe + f.Nome;

    /// <summary>
    /// O caminho do áudio no disco do PS2: <c>VOZ/F3Dnn.VAG</c>, com nn o número do filme no <c>filme3d.json</c> (o disco é
    /// ISO9660 nível 1: até 8 letras no nome, então o nome do filme não cabe).
    /// </summary>
    public static string VozPs2(Filme3dArquivo arq, Filme3dDef f) =>
        string.Create(CultureInfo.InvariantCulture, $"VOZ/F3D{arq.Filmes.FindIndex(x => x.Nome == f.Nome) + 1:00}.VAG");

    /// <summary>A pasta das saídas dos vídeos (o MP4, o STR de origem e o MPEG).</summary>
    public static string PastaSaida(string projectDir) => Path.Combine(projectDir, "filme3d", "saida");

    // ------------------------------------------------------------------ o personagem e o assado

    /// <summary>O filme assado e posto no personagem do PS2 (o .glb do projeto ou o pronto do Studio); nulo com o motivo.</summary>
    public static (Filme3dAssado Assado, Filme3dNoPersonagem No, Psmov3d Tomada)? ParaPs2(string projectDir, Filme3dDef f, List<string> problemas)
    {
        string? fonte = Ps2Personagem.Fonte(projectDir);
        if (fonte == null)
        {
            problemas.Add($"Filme 3D \"{f.Nome}\": o projeto usa o boneco da engine; ponha um personagem com esqueleto (assets/personagem/*.glb ou um pronto do Studio).");
            return null;
        }
        Ps2PersonagemDados? d = Ps2Personagem.Ler(fonte, problemas);
        Ps2PoseAoVivo? pose = Ps2PoseAoVivo.DoPersonagem(fonte, problemas);
        if (d == null || pose == null) return null;
        return Montar(projectDir, f, ModoVideo.Ntsc, pose, d.Morphs?.Select(m => m.Nome).ToList() ?? [], problemas);
    }

    /// <summary>Assa a tomada do filme e põe no esqueleto da pose; nulo com o motivo.</summary>
    public static (Filme3dAssado Assado, Filme3dNoPersonagem No, Psmov3d Tomada)? Montar(string projectDir, Filme3dDef f, ModoVideo modo, Ps2PoseAoVivo pose,
        IReadOnlyList<string> morphs, List<string> problemas)
    {
        string arq = Filme3dArquivo.Tomada(projectDir, f);
        try
        {
            Psmov3d t = Psmov3d.Ler(arq);
            Filme3dAssado a = Filme3dAssar.Assar(t, f, modo);
            Filme3dNoPersonagem no = Filme3dPersonagem.Aplicar(a, f, pose, morphs);
            // 31/10 (DT-334): o ator anda (o quadril medido pela imagem), como no PS1; o clipe de personagem fica no lugar
            if (a.TemTranslacao && !f.SoClipe)
                for (int k = 0; k < a.Quadros.Count && k < no.Matrizes.Count; k++)
                {
                    Matrix4x4 anda = Matrix4x4.CreateTranslation(a.Quadros[k].Desloca);
                    for (int b = 0; b < no.Matrizes[k].Length; b++) no.Matrizes[k][b] *= anda;
                }
            return (a, no, t);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {
            problemas.Add($"Filme 3D \"{f.Nome}\": {ex.Message}.");
            return null;
        }
    }

    /// <summary>
    /// Os clipes dos filmes para o jogador do PS2 (chamado pelo <see cref="Ps2Personagem.LerJogador"/>): um clipe sem laço
    /// por filme válido, com as matrizes de cada quadro do filme (29,97 por segundo, a metade da grade NTSC). Os filmes com
    /// erro ficam de fora (o erro vai para problemas).
    /// </summary>
    public static List<Ps2PersClipe> ClipesPs2(string projectDir, string fontePersonagem, IReadOnlyList<string> morphs, List<string> problemas)
    {
        var r = new List<Ps2PersClipe>();
        if (!File.Exists(Filme3dArquivo.Caminho(projectDir))) return r;
        Filme3dArquivo arq = Filme3dArquivo.Ler(projectDir);
        if (arq.Filmes.Count == 0) return r;
        var (erros, _) = arq.Validar(projectDir);
        Ps2PoseAoVivo? pose = Ps2PoseAoVivo.DoPersonagem(fontePersonagem, problemas);
        if (pose == null) return r;
        foreach (Filme3dDef f in arq.Filmes)
        {
            if (erros.Any(e => e.StartsWith($"o filme \"{f.Nome}\"", StringComparison.Ordinal)))
            {
                problemas.AddRange(erros.Where(e => e.StartsWith($"o filme \"{f.Nome}\"", StringComparison.Ordinal)).Select(e => "Filme 3D: " + e));
                continue;
            }
            if (Montar(projectDir, f, ModoVideo.Ntsc, pose, morphs, problemas) is not var (_, no, _)) continue;
            r.Add(new Ps2PersClipe(Clipe(f), false, no.Matrizes));
        }
        return r;
    }

    // ------------------------------------------------------------------ o áudio, os passos e as falas

    /// <summary>
    /// Os toques dos pés (o foley): o pé mais baixo (a ponta ou o tornozelo, no espaço da cena) troca de um para o outro
    /// por mais de 1 cm, como o <c>CharacterBuilder.ContactFrames</c> dos clipes do PS1. Devolve os tempos (s).
    /// </summary>
    public static List<double> Passos(Filme3dAssado a)
    {
        var r = new List<double>();
        int apoio = -1;
        for (int k = 0; k < a.Quadros.Count; k++)
        {
            Vector3[]? c = a.Quadros[k].Corpo;
            if (c == null) continue;
            float e = MathF.Min(c[20].Y, c[21].Y), d = MathF.Min(c[24].Y, c[25].Y);
            int agora = MathF.Abs(e - d) <= 0.01f ? apoio : e < d ? 0 : 1;
            if (agora != apoio && apoio >= 0) r.Add(a.Quadros[k].T);
            apoio = agora;
        }
        return r;
    }

    /// <summary>
    /// Os trechos com fala (o ducking): o envelope do lip-sync (<see cref="LipSync.Envelope"/>, 15 janelas por segundo)
    /// acima do mesmo limiar da boca fechada (<see cref="LipSync.LimiarFechada"/> do maior); os buracos menores que meio
    /// segundo são juntados (a música não sobe entre duas palavras).
    /// </summary>
    public static List<(double Ini, double Fim)> Falas(short[] pcm, int taxa)
    {
        var r = new List<(double, double)>();
        if (pcm.Length == 0) return r;
        double[] env = LipSync.Envelope(pcm, taxa);
        double max = env.Length == 0 ? 0 : env.Max();
        if (max <= 0) return r;
        double passo = 1.0 / LipSync.Hz;
        int ini = -1;
        for (int k = 0; k <= env.Length; k++)
        {
            bool fala = k < env.Length && env[k] >= LipSync.LimiarFechada * max;
            if (fala && ini < 0) ini = k;
            if (!fala && ini >= 0)
            {
                double i0 = ini * passo, f0 = k * passo;
                if (r.Count > 0 && i0 - r[^1].Item2 < 0.5) r[^1] = (r[^1].Item1, f0);
                else r.Add((i0, f0));
                ini = -1;
            }
        }
        return r;
    }

    /// <summary>
    /// O áudio do filme em mono na taxa da tomada: o trecho do corte (pelo relógio do áudio: as amostras do primeiro quadro
    /// em diante) e, com o foley, o som de passo em cada toque. Nulo se a tomada não tem áudio (ou a pista está desligada e
    /// não há passos).
    /// </summary>
    public static short[]? Audio(Psmov3d t, Filme3dAssado a, Filme3dDef f, (short[] Pcm, int Taxa)? passo, List<string> avisos)
    {
        short[] saida = new short[Math.Max(0, (int)a.Amostras)];
        bool tem = false;
        if (f.Audio && t.AudioBytes > 0)
        {
            using var ms = new MemoryStream();
            t.CopiarAudio(ms);
            var (pcm, taxa) = WavReader.Decode(ms.ToArray());
            if (taxa != t.TaxaAudio) avisos.Add($"o .wav da tomada está a {taxa} Hz e o relógio dos quadros a {t.TaxaAudio} Hz: o áudio foi levado para {t.TaxaAudio} Hz.");
            short[] p = taxa == t.TaxaAudio ? pcm : GameSounds.Resample(pcm, taxa, t.TaxaAudio);
            // a amostra 0 do .wav é a amostra 0 do relógio (o AudioRecord começa com a tomada)
            long ini = t.Quadros[0].Amostra + a.AmostraInicio;
            for (long i = 0; i < saida.Length; i++)
            {
                long j = ini + i;
                if (j >= 0 && j < p.Length) saida[i] = p[j];
            }
            tem = true;
        }
        if (f.Foley && passo is var (sp, staxa) && sp.Length > 0)
        {
            short[] s = staxa == t.TaxaAudio ? sp : GameSounds.Resample(sp, (uint)staxa, t.TaxaAudio);
            foreach (double tp in Passos(a))
            {
                long o = (long)Math.Round(tp * t.TaxaAudio);
                for (int i = 0; i < s.Length && o + i < saida.Length; i++) saida[o + i] = (short)Math.Clamp(saida[o + i] + s[i], short.MinValue, short.MaxValue);
                tem = true;
            }
        }
        else if (f.Foley && passo == null && Passos(a).Count > 0) avisos.Add("o foley: o projeto não tem o som de passo (filme3d/passo.wav); os passos ficam mudos no áudio do filme.");
        return tem ? saida : null;
    }

    /// <summary>O som de passo do foley: <c>filme3d/passo.wav</c> do projeto (mono, qualquer taxa); nulo se não tem.</summary>
    public static (short[] Pcm, int Taxa)? SomDePasso(string projectDir)
    {
        string p = Path.Combine(projectDir, "filme3d", "passo.wav");
        if (!File.Exists(p)) return null;
        var (pcm, taxa) = WavReader.Decode(File.ReadAllBytes(p));
        return (pcm, (int)taxa);
    }

    /// <summary>Um .wav PCM de 16 bits mono.</summary>
    public static byte[] Wav(short[] pcm, int taxa)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8.ToArray());
        w.Write(36 + pcm.Length * 2);
        w.Write("WAVEfmt "u8.ToArray());
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(taxa);
        w.Write(taxa * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8.ToArray());
        w.Write(pcm.Length * 2);
        foreach (short s in pcm) w.Write(s);
        w.Flush();
        return ms.ToArray();
    }

    // ------------------------------------------------------------------ modo 1 no PS2: o filme3d_ia.c, o VAG e a cinemática

    /// <summary>Um float no C: sempre com o ponto ("1.0f", nunca "1f" nem "-0f", que o GCC recusa).</summary>
    private static string F(float v) => (v == 0 ? 0f : v).ToString("0.0###", CultureInfo.InvariantCulture) + "f";

    /// <summary>
    /// Gera <c>src/filme3d_ia.c</c> (ver filme3d.h da engine) com cada filme válido: o nome, o clipe do jogador, os
    /// quadros, o passo, a câmera (posição e alvo por quadro, no espaço da âncora) e os pesos dos alvos de morph por
    /// quadro (0 a 255, na ordem dos alvos do personagem); e grava o áudio de cada um em <c>disco/VOZ/F3Dnn.VAG</c>
    /// (o disco do jogo leva a pasta disco/). Sem filmes, a tabela fica vazia. Devolve quantos filmes.
    /// </summary>
    public static int GerarPs2(string projectDir, List<string> problemas)
    {
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Filme3dExportar.GerarPs2): os filmes da aba Filme 3D (item 54d). Não edite. */\n");
        sb.Append("#include \"filme3d.h\"\n\n");
        var entradas = new List<string>();
        string conf = "const Filme3dConf g_Filme3dConf = { 0, 0, { 0 }, { 0 } };\n";
        Filme3dArquivo arq = File.Exists(Filme3dArquivo.Caminho(projectDir)) ? Filme3dArquivo.Ler(projectDir) : new Filme3dArquivo();
        var (erros, _) = arq.Validar(projectDir);
        foreach (Filme3dDef f in arq.Filmes)
        {
            if (erros.Any(e => e.StartsWith($"o filme \"{f.Nome}\"", StringComparison.Ordinal))) continue; // o erro já foi dito pelos clipes
            if (ParaPs2(projectDir, f, problemas) is not var (a, no, t)) continue;
            int i = entradas.Count, nq = a.Quadros.Count, nm = no.Morphs.Count;
            string cam = "0";
            if (f.Camera != CameraFilme.Jogo)
            {
                sb.Append(CultureInfo.InvariantCulture, $"static const float s_f{i}_cam[{nq * 6}] = {{\n");
                foreach (QuadroAssado q in a.Quadros)
                    sb.Append("    ").Append(string.Join(", ", new[] { q.CamPos.X, q.CamPos.Y, q.CamPos.Z, q.CamAlvo.X, q.CamAlvo.Y, q.CamAlvo.Z }.Select(F))).Append(",\n");
                sb.Append("};\n");
                cam = $"s_f{i}_cam";
            }
            string pesos = "0";
            if (nm > 0 && f.Rosto)
            {
                sb.Append(CultureInfo.InvariantCulture, $"static const unsigned char s_f{i}_pesos[{nq * nm}] = {{\n");
                foreach (byte[] p in no.Pesos) sb.Append("    ").Append(string.Join(", ", p.Select(x => x.ToString(CultureInfo.InvariantCulture)))).Append(",\n");
                sb.Append("};\n");
                pesos = $"s_f{i}_pesos";
            }
            string voz = "";
            var avisos = new List<string>();
            if (Audio(t, a, f, SomDePasso(projectDir), avisos) is { } pcm)
            {
                short[] baixo = GameSounds.Resample(pcm, (uint)t.TaxaAudio, TaxaVozPs2);
                string vag = Path.Combine(projectDir, "disco", VozPs2(arq, f).Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(vag)!);
                File.WriteAllBytes(vag, VagAdpcmEncoder.Encode(baixo, TaxaVozPs2, ("F3D_" + f.Nome).ToUpperInvariant()));
                voz = VozPs2(arq, f);
            }
            entradas.Add(string.Create(CultureInfo.InvariantCulture,
                $"    {{ \"{f.Nome}\", \"{Clipe(f)}\", {nq}, {a.Passo}, {nm}, {cam}, {pesos}, \"{voz}\" }},"));
            // a conferência do FILMEJOGO (o 1º filme): o quadro do meio, o osso que mais anda até ele, a matriz e a câmera
            if (i == 0)
            {
                int qm = nq / 2, osso = 0;
                float maior = -1;
                for (int b = 0; b < no.Matrizes[qm].Length; b++)
                {
                    Matrix4x4 d = no.Matrizes[qm][b] - no.Matrizes[0][b];
                    float x = MathF.Abs(d.M11) + MathF.Abs(d.M12) + MathF.Abs(d.M13) + MathF.Abs(d.M21) + MathF.Abs(d.M22) + MathF.Abs(d.M23) +
                              MathF.Abs(d.M31) + MathF.Abs(d.M32) + MathF.Abs(d.M33) + MathF.Abs(d.M41) + MathF.Abs(d.M42) + MathF.Abs(d.M43);
                    if (x > maior)
                    {
                        maior = x;
                        osso = b;
                    }
                }
                Matrix4x4 m = no.Matrizes[qm][osso];
                QuadroAssado q = a.Quadros[qm];
                float[] c6 = f.Camera != CameraFilme.Jogo ? [q.CamPos.X, q.CamPos.Y, q.CamPos.Z, q.CamAlvo.X, q.CamAlvo.Y, q.CamAlvo.Z] : [0, 0, 0, 0, 0, 0];
                conf = string.Create(CultureInfo.InvariantCulture,
                    $"const Filme3dConf g_Filme3dConf = {{ {qm}, {osso}, {{ {string.Join(", ", new[] { m.M11, m.M21, m.M31, m.M41, m.M12, m.M22, m.M32, m.M42, m.M13, m.M23, m.M33, m.M43 }.Select(Ps2Personagem.FloatC))} }}, {{ {string.Join(", ", c6.Select(F))} }} }};\n");
            }
        }
        sb.Append(CultureInfo.InvariantCulture, $"\nconst Filme3dIa g_Filmes3d[{Math.Max(1, entradas.Count)}] = {{\n");
        sb.Append(entradas.Count == 0 ? "    { \"\", \"\", 0, 2, 0, 0, 0, \"\" },\n" : string.Join("\n", entradas) + "\n");
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_Filmes3dCount = {entradas.Count};\n");
        sb.Append(conf);
        Directory.CreateDirectory(Path.Combine(projectDir, "src"));
        File.WriteAllText(Path.Combine(projectDir, "src", "filme3d_ia.c"), sb.ToString());
        return entradas.Count;
    }

    /// <summary>
    /// O modo 1 no PS2: grava (ou troca) a cena <c>filme_nome</c> do <c>cinematicas.json</c>: a marca "filme" no tempo 0
    /// (a âncora), o escuro que abre, a música abaixada nas falas (o ducking) e o fim na duração do filme. O clipe, a câmera,
    /// o rosto e o áudio vão no build (<see cref="GerarPs2"/> e os clipes do jogador). Devolve o nome da cena.
    /// </summary>
    public static string TempoRealPs2(string projectDir, Filme3dDef f, Filme3dAssado a, short[]? pcm, int taxa)
    {
        string nome = "filme_" + f.Nome;
        var cenas = Ps2Cinematicas.Ler(projectDir);
        cenas.RemoveAll(c => c.Nome == nome);
        float dur = (float)a.Segundos;
        var marcas = new List<MarcaCinematica>
        {
            new() { T = 0, Tipo = "filme", Texto = f.Nome, X = f.AncoraX, Z = f.AncoraZ, Graus = f.AncoraYaw },
            new() { T = 0, Tipo = "escuro", Alfa = 0, Segundos = 0.5f },
        };
        if (f.Ducking && pcm != null)
            foreach (var (ini, fim) in Falas(pcm, taxa))
            {
                if (marcas.Count + 3 > Ps2Cinematicas.MarcasMax) break;
                marcas.Add(new MarcaCinematica { T = (float)ini, Tipo = "musica", Volume = f.VolumeNaFala });
                marcas.Add(new MarcaCinematica { T = (float)Math.Min(fim, dur), Tipo = "musica", Volume = 100 });
            }
        // a pista do flash (item 57): a marca "flash" da cinemática (o branco que some, cinematica.c), no mesmo relógio do filme
        foreach (FlashFilme fl in f.Flashes.OrderBy(x => x.T))
        {
            if (marcas.Count + 2 > Ps2Cinematicas.MarcasMax) break;
            marcas.Add(new MarcaCinematica { T = (float)fl.T, Tipo = "flash", Alfa = MathF.Round(Math.Clamp(fl.Forca, 0, 1) * 128), Segundos = (float)fl.Segundos });
        }
        marcas.Add(new MarcaCinematica { T = dur, Tipo = "fim" });
        cenas.Add(new Cinematica { Nome = nome, Marcas = marcas });
        Ps2Cinematicas.Salvar(projectDir, cenas);
        return nome;
    }

    // ------------------------------------------------------------------ modos 2 e 3: os vídeos

    /// <summary>
    /// Desenha os quadros do filme (<see cref="Filme3dRender"/>) e passa para o FFmpeg com o áudio: o MP4 (H.264 + AAC) ou,
    /// para o console, um MP4 de origem no tamanho do console (o PS1 converte para STR pelo psxavenc; o PS2 para MPEG-2).
    /// Devolve null se deu certo, senão o motivo.
    /// </summary>
    public static string? Mp4(string ffmpeg, Filme3dAssado a, Filme3dNoPersonagem no, Ps2PersonagemDados personagem, Filme3dDef f, short[]? pcm, int taxa,
        OlharVideo olhar, string saida, int largura = 0, int altura = 0, Action<string>? log = null, string? projectDir = null)
    {
        // o MP4 tem o enquadramento do celular (a lente da tomada); o vídeo do console, o campo de visão do jogo
        var r = new Filme3dRender(personagem, olhar, largura, altura, olhar == OlharVideo.Mp4 ? a.CampoDaLente : null);
        // (05/11/2026) o fundo e a atmosfera do filme
        if (r.Ambiente(f, projectDir) is { } avisoFundo) log?.Invoke("aviso: " + avisoFundo);
        string pasta = Path.GetDirectoryName(Path.GetFullPath(saida))!;
        Directory.CreateDirectory(pasta);
        string? wav = null;
        try
        {
            if (pcm != null)
            {
                wav = Path.Combine(pasta, Path.GetFileNameWithoutExtension(saida) + ".tmp.wav");
                File.WriteAllBytes(wav, Wav(pcm, taxa));
            }
            var (nomeCod, cod) = Video.Vitrine.Codificador(ffmpeg);
            var ci = CultureInfo.InvariantCulture;
            // a taxa exata da grade: 30000/1001 no NTSC (o passo 2 de 60000/1001)
            string fps = $"{a.Grade.Numerador}/{a.Grade.Denominador * a.Passo}";
            var args = new List<string> { "-y", "-hide_banner", "-v", "error", "-f", "rawvideo", "-pix_fmt", "bgra", "-s", $"{r.Largura}x{r.Altura}", "-framerate", fps, "-i", "-" };
            if (wav != null) args.AddRange(["-i", wav]);
            // a imagem do console é vista em 4:3 (o PS2 tem 640x448: os pixels não são quadrados)
            string vf = olhar == OlharVideo.Mp4 ? "format=yuv420p" : "setsar=" + (olhar == OlharVideo.Ps2 ? "448*4/(640*3)" : "1") + ",format=yuv420p";
            args.AddRange(["-vf", vf, .. cod, "-pix_fmt", "yuv420p"]);
            if (wav != null) args.AddRange(["-c:a", "aac", "-b:a", "160k", "-shortest"]);
            else args.Add("-an");
            args.AddRange(["-movflags", "+faststart", Path.GetFullPath(saida)]);
            log?.Invoke($"desenhando {a.Quadros.Count} quadros {r.Largura}x{r.Altura} a {a.QuadrosPorSegundo.ToString("0.###", ci)} por segundo com {nomeCod}");
            var psi = new ProcessStartInfo(ffmpeg) { RedirectStandardInput = true, RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (string x in args) psi.ArgumentList.Add(x);
            using Process p = Process.Start(psi) ?? throw new InvalidOperationException("não abriu o FFmpeg");
            Task<string> err = p.StandardError.ReadToEndAsync();
            Task<string> outp = p.StandardOutput.ReadToEndAsync();
            Stream ent = p.StandardInput.BaseStream;
            var buf = new byte[r.Largura * r.Altura * 4];
            try
            {
                for (int k = 0; k < a.Quadros.Count; k++)
                {
                    QuadroAssado q = a.Quadros[k];
                    Vector3 cp = q.CamPos, ca = q.CamAlvo;
                    if (f.Camera == CameraFilme.Jogo)
                    {
                        cp = new Vector3(f.CameraFixa[0], f.CameraFixa[1], f.CameraFixa[2]);
                        ca = new Vector3(f.CameraFixa[3], f.CameraFixa[4], f.CameraFixa[5]);
                    }
                    // a pista do flash (item 57) pintada no quadro: o vídeo do console (STR, MPEG) e o MP4 saem daqui
                    int[] px = Filme3dFlash.Aplicar(r.Quadro(no.Matrizes[k], cp, ca), Filme3dFlash.Alfa(f.Flashes, a.TempoDoQuadro(k)));
                    Buffer.BlockCopy(px, 0, buf, 0, buf.Length);
                    ent.Write(buf, 0, buf.Length);
                }
                ent.Close();
            }
            catch (IOException)
            {
                // o FFmpeg fechou a entrada (o erro vem na saída dele)
            }
            if (!p.WaitForExit(1_800_000))
            {
                p.Kill(true);
                return "o FFmpeg demorou demais";
            }
            _ = outp.Result;
            if (p.ExitCode != 0) return err.Result.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? $"saída {p.ExitCode}";
            return File.Exists(saida) ? null : "o FFmpeg não gravou o vídeo";
        }
        finally
        {
            if (wav != null && File.Exists(wav)) File.Delete(wav);
        }
    }

    /// <summary>
    /// O vídeo do PS2 (modo 2): o MP4 de origem em 640x448 vira o MPEG-2 elementar (.m2v) e o som Ogg Vorbis de 24000 Hz
    /// (.ogg), com os mesmos argumentos da intro (<see cref="Ps2Projeto.IntroVideo"/>: o IPU decodifica o .m2v, o som vai à
    /// parte). Devolve null se deu certo.
    /// </summary>
    public static string? Mpeg(string ffmpeg, string mp4, string m2v, bool temSom)
    {
        string? e = Video.Editing.Ffmpeg.Run(ffmpeg, ["-y", "-v", "error", "-i", mp4, "-an",
            "-vf", "scale=w=640:h=448:force_original_aspect_ratio=decrease,scale=trunc(iw/16)*16:trunc(ih/16)*16,fps=30,tpad=stop_mode=clone:stop=1",
            "-c:v", "mpeg2video", "-q:v", "3", "-g", "15", "-bf", "0", "-f", "mpeg2video", m2v]);
        if (e != null) return e;
        if (!temSom) return null;
        return Video.Editing.Ffmpeg.Run(ffmpeg, ["-y", "-v", "error", "-i", mp4, "-vn", "-c:a", "libvorbis", "-ar", "24000", "-ac", "2", "-q:a", "3", Path.ChangeExtension(m2v, ".ogg")]);
    }
}
