using System.Globalization;
using System.Numerics;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Captura;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.Filme3d;

/// <summary>Os 3 modos da exportação (item 54d).</summary>
public enum ModoExportacao
{
    /// <summary>Em tempo real no jogo (a cena do console toca o filme no personagem).</summary>
    TempoReal,

    /// <summary>Em vídeo do console: o STR do PS1 ou o MPEG-2 do PS2.</summary>
    VideoConsole,

    /// <summary>Em MP4 (H.264 + AAC).</summary>
    Mp4,
}

/// <summary>O que a exportação fez: deu certo, o resumo, os avisos e o arquivo gravado (se houver).</summary>
public sealed record ResultadoFilme3d(bool Ok, string Mensagem, List<string> Avisos, string? Arquivo = null);

/// <summary>
/// A aba 🎬 Filme 3D e o <c>ps1cli filme3d</c> fazem as mesmas coisas por aqui (item 54c/54d): importar a tomada, montar o
/// filme no personagem do projeto (o do PS2 pelo .glb, o do PS1 pelas peças) e exportar nos 3 modos.
/// </summary>
public static class Filme3dEstudio
{
    public static ConsoleFilme ConsoleDo(string projectDir) => Ps2Projeto.EhPs2(projectDir) ? ConsoleFilme.Ps2 : ConsoleFilme.Ps1;

    /// <summary>O filme montado para mostrar e exportar: o assado, as matrizes por quadro, a malha para o desenho e a tomada.</summary>
    public sealed record Montado(Filme3dAssado Assado, List<Matrix4x4[]> Matrizes, Ps2PersonagemDados Malha, Psmov3d Tomada, IReadOnlyList<string> Morphs, List<byte[]>? Pesos);

    /// <summary>Monta o filme no personagem do projeto (o do console do projeto); nulo com o motivo em problemas.</summary>
    public static Montado? Montar(string projectDir, Filme3dDef f, List<string> problemas)
    {
        if (ConsoleDo(projectDir) == ConsoleFilme.Ps2)
        {
            string? fonte = Ps2Personagem.Fonte(projectDir);
            if (fonte == null)
            {
                problemas.Add("o projeto usa o boneco da engine; ponha um personagem com esqueleto (assets/personagem/*.glb ou um pronto do Studio).");
                return null;
            }
            Ps2PersonagemDados? d = Ps2Personagem.Ler(fonte, problemas);
            if (d == null || Filme3dExportar.ParaPs2(projectDir, f, problemas) is not var (a, no, t)) return null;
            problemas.AddRange(no.Avisos.Select(x => "aviso: " + x));
            return new Montado(a, no.Matrizes, d, t, no.Morphs, no.Pesos);
        }
        if (Filme3dPs1.Personagem(projectDir, f.Personagem) is not var (root, objs))
        {
            problemas.Add(f.Personagem.Length == 0 ? "o projeto do PS1 não tem o personagem do jogador (characters/*.ps1char.json com o papel de jogador)."
                : $"o personagem \"{f.Personagem}\" não está em characters/ nem nas cenas das salas.");
            return null;
        }
        if (Filme3dPs1.Montar(projectDir, f, objs, root, problemas) is not var (a1, m1, pecas)) return null;
        return new Montado(a1, m1, MalhaDasPecas(pecas), Psmov3d.Ler(Filme3dArquivo.Tomada(projectDir, f)), [], null);
    }

    /// <summary>
    /// A malha das peças do PS1 para o desenho do vídeo: cada peça é um osso (o vértice inteiro nele), as posições no espaço
    /// da peça com a escala (como o CharacterBuilder grava) e a cor de cada triângulo.
    /// </summary>
    public static Ps2PersonagemDados MalhaDasPecas(IReadOnlyList<SceneObject> pecas)
    {
        var pos = new List<Vector3>();
        var cor = new List<Vector3>();
        var ossos = new List<byte[]>();
        var pesos = new List<byte[]>();
        for (int b = 0; b < pecas.Count && b < 256; b++)
        {
            SceneObject p = pecas[b];
            foreach (MeshTriangle t in p.Mesh.Triangles)
                foreach (int vi in (int[])[t.I0, t.I1, t.I2])
                {
                    pos.Add(p.Mesh.Positions[vi] * p.Scale);
                    cor.Add(new Vector3(t.R / 255f, t.G / 255f, t.B / 255f));
                    ossos.Add([(byte)b, 0, 0, 0]);
                    pesos.Add([255, 0, 0, 0]);
                }
        }
        return new Ps2PersonagemDados(pos, cor, null, ossos, pesos, pecas.Count, [], null, "peças do PS1");
    }

    /// <summary>O áudio do filme (o corte e o foley) na taxa da tomada; nulo sem áudio.</summary>
    public static short[]? Audio(string projectDir, Montado m, Filme3dDef f, List<string> avisos) =>
        Filme3dExportar.Audio(m.Tomada, m.Assado, f, Filme3dExportar.SomDePasso(projectDir), avisos);

    /// <summary>Exporta o filme <paramref name="nome"/> no modo pedido. O FFmpeg só é preciso nos vídeos.</summary>
    public static ResultadoFilme3d Exportar(string projectDir, string nome, ModoExportacao modo, string? ffmpeg = null, string? saida = null, Action<string>? log = null)
    {
        var avisos = new List<string>();
        Filme3dArquivo arq = Filme3dArquivo.Ler(projectDir);
        Filme3dDef? f = arq.Filmes.FirstOrDefault(x => x.Nome == nome);
        if (f == null) return new ResultadoFilme3d(false, $"o filme \"{nome}\" não existe no {Filme3dArquivo.Arquivo}", avisos);
        var (erros, av) = arq.Validar(projectDir);
        avisos.AddRange(av.Where(x => x.Contains($"\"{nome}\"", StringComparison.Ordinal)));
        List<string> deste = [.. erros.Where(x => x.Contains($"\"{nome}\"", StringComparison.Ordinal))];
        if (deste.Count > 0) return new ResultadoFilme3d(false, string.Join(" ", deste), avisos);
        var problemas = new List<string>();
        Montado? m = Montar(projectDir, f, problemas);
        avisos.AddRange(problemas.Where(x => x.StartsWith("aviso: ", StringComparison.Ordinal)).Select(x => x[7..]));
        problemas.RemoveAll(x => x.StartsWith("aviso: ", StringComparison.Ordinal));
        if (m == null || problemas.Count > 0) return new ResultadoFilme3d(false, string.Join(" ", problemas), avisos);
        avisos.AddRange(m.Assado.Avisos);
        ConsoleFilme console = ConsoleDo(projectDir);
        var ci = CultureInfo.InvariantCulture;
        string resumo = string.Create(ci, $"{m.Assado.Quadros.Count} quadros a {m.Assado.QuadrosPorSegundo:0.###} por segundo ({m.Assado.Segundos:0.##} s)");
        short[]? pcm = Audio(projectDir, m, f, avisos);
        if (modo == ModoExportacao.TempoReal)
        {
            if (console == ConsoleFilme.Ps2)
            {
                string cena = Filme3dExportar.TempoRealPs2(projectDir, f, m.Assado, pcm, m.Tomada.TaxaAudio);
                return new ResultadoFilme3d(true, $"a cena \"{cena}\" no {Ps2Cinematicas.Arquivo} (toque com cinematica_tocar(\"{cena}\")); {resumo}; o clipe {Filme3dExportar.Clipe(f)}, a câmera, o rosto ({m.Morphs.Count} alvos) e o áudio ({Filme3dExportar.VozPs2(arq, f)}) entram no próximo build", avisos);
            }
            if (f.SoClipe)
                return new ResultadoFilme3d(true, $"o filme é o clipe \"{(f.ClipeNome.Length > 0 ? f.ClipeNome : Filme3dExportar.Clipe(f))}\" de {(f.Personagem.Length > 0 ? f.Personagem : "o jogador")} ({resumo}): entra no personagem no próximo build, sem cena", avisos);
            var c = Filme3dPs1.Cena(projectDir, f, m.Assado, null);
            return new ResultadoFilme3d(true, $"a cena {c.Id} no cutscenes.json ({c.Camera.Count} pontos-chave de câmera, {c.Sounds.Count} sons); {resumo}; o clipe {Filme3dExportar.Clipe(f)} entra no jogador no próximo build (ajuste a sala e a área na aba Cenas)", avisos);
        }
        ffmpeg ??= Video.Editing.Ffmpeg.Find(projectDir) ?? Video.Editing.Ffmpeg.Find();
        if (ffmpeg == null) return new ResultadoFilme3d(false, "falta o FFmpeg (tools/ffmpeg) para os vídeos", avisos);
        string pasta = Filme3dExportar.PastaSaida(projectDir);
        Directory.CreateDirectory(pasta);
        if (modo == ModoExportacao.Mp4)
        {
            string arqMp4 = saida ?? Path.Combine(pasta, f.Nome + ".mp4");
            string? e = Filme3dExportar.Mp4(ffmpeg, m.Assado, new Filme3dNoPersonagem(m.Matrizes, m.Morphs, m.Pesos ?? [], 0, -1, []), m.Malha, f, pcm, m.Tomada.TaxaAudio,
                OlharVideo.Mp4, arqMp4, 1280, 720, log, projectDir);
            return e == null ? new ResultadoFilme3d(true, $"o MP4 {arqMp4} ({resumo})", avisos, arqMp4) : new ResultadoFilme3d(false, "o MP4 não saiu: " + e, avisos);
        }
        var no = new Filme3dNoPersonagem(m.Matrizes, m.Morphs, m.Pesos ?? [], 0, -1, []);
        if (console == ConsoleFilme.Ps1)
        {
            string fonte = Path.Combine(pasta, f.Nome + "_ps1.mp4");
            string? e = Filme3dExportar.Mp4(ffmpeg, m.Assado, no, m.Malha, f, pcm, m.Tomada.TaxaAudio, OlharVideo.Ps1, fonte, log: log, projectDir: projectDir);
            if (e != null) return new ResultadoFilme3d(false, "o vídeo de origem do STR não saiu: " + e, avisos);
            string id = Filme3dPs1.RegistrarVideo(projectDir, f, Path.GetRelativePath(projectDir, fonte));
            var c = Filme3dPs1.Cena(projectDir, f, m.Assado, id);
            return new ResultadoFilme3d(true, $"o vídeo {id} no videos.json (320x240, o build converte em STR pelo psxavenc) e a cena {c.Id} tocando ele; {resumo}", avisos, fonte);
        }
        string mp4 = Path.Combine(pasta, f.Nome + "_ps2.mp4"), m2v = saida ?? Path.Combine(pasta, f.Nome + ".m2v");
        string? e2 = Filme3dExportar.Mp4(ffmpeg, m.Assado, no, m.Malha, f, pcm, m.Tomada.TaxaAudio, OlharVideo.Ps2, mp4, log: log, projectDir: projectDir)
                     ?? Filme3dExportar.Mpeg(ffmpeg, mp4, m2v, pcm != null);
        return e2 == null
            ? new ResultadoFilme3d(true, $"o MPEG-2 {m2v}{(pcm != null ? " e o som " + Path.ChangeExtension(m2v, ".ogg") : "")} no formato da intro (640x448; para ser a intro, copie para assets/video/intro.m2v e intro.ogg); {resumo}", avisos, m2v)
            : new ResultadoFilme3d(false, "o MPEG não saiu: " + e2, avisos);
    }

    /// <summary>Uma imagem do filme no quadro k (a prévia da aba, sem o FFmpeg): ARGB de largura x altura.</summary>
    public static int[] Previa(Montado m, Filme3dDef f, int k, int largura, int altura, string? projectDir = null)
    {
        var r = new Filme3dRender(m.Malha, OlharVideo.Mp4, largura, altura, m.Assado.CampoDaLente);
        r.Ambiente(f, projectDir); // (05/11/2026) o fundo do filme também na prévia
        k = Math.Clamp(k, 0, m.Matrizes.Count - 1);
        QuadroAssado q = m.Assado.Quadros[k];
        Vector3 cp = q.CamPos, ca = q.CamAlvo;
        if (f.Camera == CameraFilme.Jogo)
        {
            cp = new Vector3(f.CameraFixa[0], f.CameraFixa[1], f.CameraFixa[2]);
            ca = new Vector3(f.CameraFixa[3], f.CameraFixa[4], f.CameraFixa[5]);
        }
        return Filme3dFlash.Aplicar((int[])r.Quadro(m.Matrizes[k], cp, ca).Clone(), Filme3dFlash.Alfa(f.Flashes, m.Assado.TempoDoQuadro(k)));
    }
}
