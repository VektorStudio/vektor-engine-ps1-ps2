using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Ps1Engine.Core.Video.Editing;

namespace Ps1Engine.Core.Video;

/// <summary>Um trecho da vitrine: o vídeo, o corte (segundos) e o título que aparece no começo dele (opcional).</summary>
public sealed class VitrineTrecho
{
    public string Arquivo { get; set; } = "";
    public double Inicio { get; set; }
    public double Fim { get; set; }
    public string? Titulo { get; set; }
}

/// <summary>
/// O roteiro do vídeo vitrine do jogo (item 56e, o <c>vitrine.json</c>): os trechos gravados do emulador, a transição entre
/// eles, a música, os créditos no fim e a marca no canto. Os caminhos são relativos à pasta do roteiro.
/// </summary>
public sealed class VitrineRoteiro
{
    public List<VitrineTrecho> Trechos { get; set; } = [];
    public string? Musica { get; set; }
    public double VolumeMusica { get; set; } = 0.8;
    /// <summary>A fusão entre dois trechos, em segundos (0 = corte seco).</summary>
    public double Transicao { get; set; } = 0.5;
    /// <summary>O texto dos 3 últimos segundos (o nome do jogo, quem fez, o aviso de IA).</summary>
    public string? Creditos { get; set; }
    /// <summary>O texto pequeno no canto de baixo, o vídeo todo.</summary>
    public string? Marca { get; set; }
    public int Largura { get; set; } = 1280;
    public int Altura { get; set; } = 720;
    public int Fps { get; set; } = 30;
    /// <summary>A fonte TTF dos textos (padrão: tools/fonts/pressstart2p).</summary>
    public string? Fonte { get; set; }

    private static readonly JsonSerializerOptions Opcoes = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public static VitrineRoteiro Ler(string arquivo) =>
        JsonSerializer.Deserialize<VitrineRoteiro>(File.ReadAllText(arquivo), Opcoes) ?? throw new InvalidDataException("o roteiro está vazio");

    public void Gravar(string arquivo) => File.WriteAllText(arquivo, JsonSerializer.Serialize(this, Opcoes));
}

/// <summary>
/// O vídeo vitrine do jogo (item 56e): grava a janela do emulador (no Windows, pelo gdigrab do FFmpeg do projeto) e monta os
/// trechos num MP4 para postar, com títulos, fusões, música, créditos e marca, pelo mesmo FFmpeg (tools/ffmpeg, LGPL).
/// Ideia do <c>showcase-video</c> do universal-modder (MIT). O som do jogo não é gravado (o gdigrab só pega a imagem): o som
/// do vídeo é a música do roteiro.
/// </summary>
public static class Vitrine
{
    /// <summary>O codificador H.264 que este FFmpeg tem (libx264 no Linux, OpenH264 no build LGPL do Windows) ou o MPEG-4.</summary>
    public static (string Nome, string[] Args) Codificador(string ffmpeg)
    {
        var psi = new ProcessStartInfo(ffmpeg, ["-hide_banner", "-encoders"]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        using Process p = Process.Start(psi) ?? throw new InvalidOperationException("não abriu o FFmpeg");
        Task<string> err = p.StandardError.ReadToEndAsync();
        string lista = p.StandardOutput.ReadToEnd();
        p.WaitForExit(30_000);
        _ = err.Result;
        bool Tem(string n) => lista.Split('\n').Any(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1) == n);
        if (Tem("libx264")) return ("libx264", ["-c:v", "libx264", "-preset", "medium", "-crf", "20"]);
        if (Tem("libopenh264")) return ("libopenh264", ["-c:v", "libopenh264", "-b:v", "6M"]);
        return ("mpeg4", ["-c:v", "mpeg4", "-q:v", "3"]);
    }

    /// <summary>A fonte TTF padrão do repositório (tools/fonts/pressstart2p), procurada a partir da pasta dada para cima.</summary>
    public static string? FontePadrao(string inicio)
    {
        for (DirectoryInfo? d = new(inicio); d != null; d = d.Parent)
        {
            string f = Path.Combine(d.FullName, "tools", "fonts", "pressstart2p", "PressStart2P-Regular.ttf");
            if (File.Exists(f)) return f;
        }
        return null;
    }

    /// <summary>
    /// Grava <paramref name="segundos"/> s da janela cujo título é <paramref name="janela"/> (ou a tela toda com "tela") em
    /// MP4. Só no Windows. Devolve null se deu certo, senão o erro.
    /// </summary>
    public static string? Gravar(string ffmpeg, string janela, double segundos, string saida, int fps = 30)
    {
        if (!OperatingSystem.IsWindows()) return "a gravação da janela é só no Windows (o gdigrab); no Linux, grave no PC e monte aqui";
        if (segundos is <= 0 or > 600) return $"{segundos} s não vale (de 0 a 600)";
        var (_, cod) = Codificador(ffmpeg);
        string fonte = janela.Equals("tela", StringComparison.OrdinalIgnoreCase) ? "desktop" : "title=" + janela;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(saida))!);
        return Ffmpeg.Run(ffmpeg, ["-y", "-hide_banner", "-f", "gdigrab", "-framerate", fps.ToString(CultureInfo.InvariantCulture), "-draw_mouse", "0",
            "-i", fonte, "-t", segundos.ToString("0.###", CultureInfo.InvariantCulture),
            "-vf", "scale=trunc(iw/2)*2:trunc(ih/2)*2", .. cod, "-pix_fmt", "yuv420p", saida], (int)(segundos * 1000) + 60_000);
    }

    /// <summary>Confere o roteiro (os arquivos existem, os cortes valem, a fusão cabe). Devolve os problemas (vazio = ok).</summary>
    public static List<string> Conferir(VitrineRoteiro r, string pastaRoteiro, string? ffmpeg = null)
    {
        var p = new List<string>();
        if (r.Trechos.Count == 0) p.Add("o roteiro não tem trechos");
        if (r.Largura is < 64 or > 3840 || r.Altura is < 64 or > 2160 || r.Largura % 2 != 0 || r.Altura % 2 != 0)
            p.Add($"o tamanho {r.Largura}x{r.Altura} não vale (par, de 64x64 a 3840x2160)");
        if (r.Fps is < 1 or > 60) p.Add($"{r.Fps} quadros por segundo não vale (de 1 a 60)");
        if (r.Transicao < 0) p.Add("a transição não pode ser negativa");
        if (r.VolumeMusica is < 0 or > 4) p.Add($"o volume da música {r.VolumeMusica} não vale (de 0 a 4)");
        for (int i = 0; i < r.Trechos.Count; i++)
        {
            VitrineTrecho t = r.Trechos[i];
            string arq = Path.GetFullPath(Path.Combine(pastaRoteiro, t.Arquivo));
            if (!File.Exists(arq))
            {
                p.Add($"trecho {i + 1}: o arquivo {t.Arquivo} não existe");
                continue;
            }
            if (t.Inicio < 0 || t.Fim <= t.Inicio) p.Add($"trecho {i + 1}: o corte {t.Inicio}–{t.Fim} s não vale");
            else if (r.Trechos.Count > 1 && t.Fim - t.Inicio <= r.Transicao) p.Add($"trecho {i + 1}: {t.Fim - t.Inicio:0.##} s é menor que a transição de {r.Transicao} s");
            if (ffmpeg != null && Ffmpeg.Duration(ffmpeg, arq) is double d && t.Fim > d + 0.05)
                p.Add(string.Create(CultureInfo.InvariantCulture, $"trecho {i + 1}: o fim {t.Fim} s passa do vídeo ({d:0.##} s)"));
        }
        if (r.Musica != null && !File.Exists(Path.Combine(pastaRoteiro, r.Musica))) p.Add($"a música {r.Musica} não existe");
        return p;
    }

    /// <summary>A duração final: a soma dos trechos menos as fusões.</summary>
    public static double Duracao(VitrineRoteiro r) =>
        r.Trechos.Sum(t => t.Fim - t.Inicio) - Math.Max(0, r.Trechos.Count - 1) * r.Transicao;

    /// <summary>
    /// O grafo de filtros do FFmpeg (as entradas 0..N-1 são os trechos já cortados; a N é a música). Os textos vêm de
    /// arquivos (<c>titulo_N.txt</c>, <c>creditos.txt</c>, <c>marca.txt</c>) e a fonte é <c>fonte.ttf</c>, na pasta de trabalho
    /// do FFmpeg: nada de caminho do Windows dentro do grafo.
    /// </summary>
    public static string Grafo(VitrineRoteiro r)
    {
        var ci = CultureInfo.InvariantCulture;
        var g = new StringBuilder();
        int n = r.Trechos.Count;
        int tam = Math.Max(12, r.Altura / 18);
        for (int i = 0; i < n; i++)
        {
            double d = r.Trechos[i].Fim - r.Trechos[i].Inicio;
            g.Append(ci, $"[{i}:v]fps={r.Fps},scale={r.Largura}:{r.Altura}:force_original_aspect_ratio=decrease:flags=neighbor,");
            g.Append(ci, $"pad={r.Largura}:{r.Altura}:(ow-iw)/2:(oh-ih)/2:color=black,setsar=1,format=yuv420p,trim=duration={d:0.###},setpts=PTS-STARTPTS");
            if (!string.IsNullOrWhiteSpace(r.Trechos[i].Titulo))
                g.Append(ci, $",drawtext=fontfile=fonte.ttf:textfile=titulo_{i}.txt:fontsize={tam}:fontcolor=white:borderw=3:bordercolor=black:x=(w-text_w)/2:y=h*0.08:alpha='if(lt(t,0.3),t/0.3,if(lt(t,2.5),1,if(lt(t,3),(3-t)/0.5,0)))'");
            g.Append(ci, $"[v{i}];");
        }
        string ultimo = "v0";
        double acumulado = r.Trechos[0].Fim - r.Trechos[0].Inicio;
        for (int i = 1; i < n; i++)
        {
            double offset = acumulado - r.Transicao;
            string saida = $"x{i}";
            if (r.Transicao > 0)
                g.Append(ci, $"[{ultimo}][v{i}]xfade=transition=fade:duration={r.Transicao:0.###}:offset={offset:0.###}[{saida}];");
            else
                g.Append(ci, $"[{ultimo}][v{i}]concat=n=2:v=1:a=0[{saida}];");
            ultimo = saida;
            acumulado = offset + (r.Trechos[i].Fim - r.Trechos[i].Inicio);
        }
        double total = Duracao(r);
        g.Append(ci, $"[{ultimo}]null");
        if (!string.IsNullOrWhiteSpace(r.Marca))
            g.Append(ci, $",drawtext=fontfile=fonte.ttf:textfile=marca.txt:fontsize={Math.Max(10, tam / 2)}:fontcolor=white@0.7:borderw=2:bordercolor=black@0.7:x=w-text_w-20:y=h-text_h-20");
        if (!string.IsNullOrWhiteSpace(r.Creditos))
        {
            double ini = Math.Max(0, total - 3);
            g.Append(ci, $",drawbox=x=0:y=0:w=iw:h=ih:color=black@0.6:t=fill:enable='gte(t,{ini:0.###})'");
            g.Append(ci, $",drawtext=fontfile=fonte.ttf:textfile=creditos.txt:fontsize={tam}:fontcolor=white:line_spacing={tam / 2}:x=(w-text_w)/2:y=(h-text_h)/2:enable='gte(t,{ini:0.###})'");
        }
        g.Append("[vout]");
        if (r.Musica != null)
        {
            double fade = Math.Min(1.5, total / 2);
            g.Append(ci, $";[{n}:a]atrim=0:{total:0.###},asetpts=PTS-STARTPTS,volume={r.VolumeMusica:0.###},afade=t=in:d=0.5,afade=t=out:st={total - fade:0.###}:d={fade:0.###}[aout]");
        }
        return g.ToString();
    }

    /// <summary>Monta o MP4. Devolve null se deu certo, senão o erro (os problemas do roteiro ou a última linha do FFmpeg).</summary>
    public static string? Montar(string ffmpeg, string arquivoRoteiro, string saida, Action<string>? log = null)
    {
        string pasta = Path.GetDirectoryName(Path.GetFullPath(arquivoRoteiro))!;
        VitrineRoteiro r = VitrineRoteiro.Ler(arquivoRoteiro);
        List<string> probs = Conferir(r, pasta, ffmpeg);
        if (probs.Count > 0) return string.Join("; ", probs);
        string? fonte = r.Fonte != null ? Path.GetFullPath(Path.Combine(pasta, r.Fonte)) : FontePadrao(pasta) ?? FontePadrao(AppContext.BaseDirectory);
        bool temTexto = r.Trechos.Any(t => !string.IsNullOrWhiteSpace(t.Titulo)) || !string.IsNullOrWhiteSpace(r.Creditos) || !string.IsNullOrWhiteSpace(r.Marca);
        if (temTexto && (fonte == null || !File.Exists(fonte))) return "falta a fonte dos textos (tools/fonts/pressstart2p ou o \"fonte\" do roteiro)";
        string trabalho = Path.Combine(Path.GetTempPath(), "vitrine_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(trabalho);
        try
        {
            if (temTexto) File.Copy(fonte!, Path.Combine(trabalho, "fonte.ttf"));
            var utf8 = new UTF8Encoding(false);
            for (int i = 0; i < r.Trechos.Count; i++)
                if (!string.IsNullOrWhiteSpace(r.Trechos[i].Titulo)) File.WriteAllText(Path.Combine(trabalho, $"titulo_{i}.txt"), r.Trechos[i].Titulo, utf8);
            if (!string.IsNullOrWhiteSpace(r.Creditos)) File.WriteAllText(Path.Combine(trabalho, "creditos.txt"), r.Creditos, utf8);
            if (!string.IsNullOrWhiteSpace(r.Marca)) File.WriteAllText(Path.Combine(trabalho, "marca.txt"), r.Marca, utf8);
            var ci = CultureInfo.InvariantCulture;
            var args = new List<string> { "-y", "-hide_banner" };
            foreach (VitrineTrecho t in r.Trechos)
                args.AddRange(["-ss", t.Inicio.ToString("0.###", ci), "-t", (t.Fim - t.Inicio).ToString("0.###", ci), "-i", Path.GetFullPath(Path.Combine(pasta, t.Arquivo))]);
            if (r.Musica != null) args.AddRange(["-i", Path.GetFullPath(Path.Combine(pasta, r.Musica))]);
            var (nome, cod) = Codificador(ffmpeg);
            args.AddRange(["-filter_complex", Grafo(r), "-map", "[vout]"]);
            if (r.Musica != null) args.AddRange(["-map", "[aout]", "-c:a", "aac", "-b:a", "192k"]);
            else args.Add("-an");
            args.AddRange([.. cod, "-pix_fmt", "yuv420p", "-r", r.Fps.ToString(ci), "-movflags", "+faststart", Path.GetFullPath(saida)]);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(saida))!);
            log?.Invoke($"montando {r.Trechos.Count} trecho(s), {Duracao(r).ToString("0.##", ci)} s, {r.Largura}x{r.Altura} com {nome}");
            var psi = new ProcessStartInfo(ffmpeg) { WorkingDirectory = trabalho, RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (string a in args) psi.ArgumentList.Add(a);
            using Process p = Process.Start(psi) ?? throw new InvalidOperationException("não abriu o FFmpeg");
            Task<string> err = p.StandardError.ReadToEndAsync();
            Task<string> outp = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(1_800_000))
            {
                p.Kill(true);
                return "o FFmpeg demorou demais";
            }
            _ = outp.Result;
            if (p.ExitCode == 0) return null;
            return err.Result.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? $"saída {p.ExitCode}";
        }
        finally
        {
            Directory.Delete(trabalho, true);
        }
    }
}
