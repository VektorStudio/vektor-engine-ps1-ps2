using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.Ps2;

/// <summary>Uma imagem do projeto convertida para o IPU: o nome, o quadro MPEG-2 e o tamanho.</summary>
public sealed record Ps2ImagemIpu(string Nome, byte[] M2v, int Largura, int Altura);

/// <summary>
/// As imagens do jogo de PS2 decodificadas pelo IPU (7.6 do documento mestre): cada imagem de <c>assets/telas</c> (.png,
/// .jpg ou .bmp) vira um quadro MPEG-2 intra (2 quadros iguais, porque o libmpeg não entrega o último) pelo FFmpeg do
/// projeto, com os lados múltiplos de 16 e até 640x448. Uma imagem com os lados potência de 2 (até 256) fica com o mesmo
/// tamanho e pode virar textura (Imagem_Textura). O arquivo fica ~100 vezes menor que a imagem crua de 32 bits. A
/// <c>carregando.png</c> aparece na tela enquanto o jogo monta o mundo. Gera <c>src/imagens_ia.c</c> (ver imagem.h).
/// </summary>
public static class Ps2Imagens
{
    public const string Pasta = "assets/telas";
    private static readonly string[] Ext = [".png", ".jpg", ".jpeg", ".bmp"];

    /// <summary>As imagens de assets/telas, em ordem de nome.</summary>
    public static List<string> Fontes(string projectDir)
    {
        string d = Path.Combine(projectDir, Pasta);
        return Directory.Exists(d)
            ? [.. Directory.EnumerateFiles(d).Where(f => Ext.Contains(Path.GetExtension(f).ToLowerInvariant())).Order(StringComparer.Ordinal)]
            : [];
    }

    /// <summary>O nome no jogo: o nome do arquivo sem a extensão, em minúsculas, só letras, números e _ (até 31).</summary>
    public static string Nome(string arquivo)
    {
        string n = new([.. Path.GetFileNameWithoutExtension(arquivo).ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_')]);
        return n.Length > 31 ? n[..31] : n;
    }

    /// <summary>
    /// O tamanho da imagem no jogo: com os dois lados potência de 2 até 256, fica como está (dá para usar como textura);
    /// senão, cabe em 640x448, com os lados múltiplos de 16.
    /// </summary>
    public static (int Largura, int Altura) Lados(int largura, int altura)
    {
        bool pot2 = largura is >= 16 and <= 256 && altura is >= 16 and <= 256 && (largura & (largura - 1)) == 0 && (altura & (altura - 1)) == 0;
        if (pot2) return (largura, altura);
        double s = Math.Min(1.0, Math.Min(640.0 / largura, 448.0 / altura));
        return (Math.Max(16, (int)(largura * s) / 16 * 16), Math.Max(16, (int)(altura * s) / 16 * 16));
    }

    /// <summary>Converte uma imagem (com cache por SHA-256 em cache/); null com o motivo em problemas.</summary>
    public static Ps2ImagemIpu? Converter(string projectDir, string fonte, List<string> problemas)
    {
        using SkiaSharp.SKBitmap? bmp = SkiaSharp.SKBitmap.Decode(fonte);
        if (bmp == null)
        {
            problemas.Add($"A imagem {Path.GetFileName(fonte)} não abre.");
            return null;
        }
        (int l, int a) = Lados(bmp.Width, bmp.Height);
        byte[] origem = File.ReadAllBytes(fonte);
        string chave = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(origem))[..16] + $"_{l}x{a}";
        string cache = Path.Combine(projectDir, "cache", $"ps2_tela_{chave}.m2v");
        if (!File.Exists(cache))
        {
            string? ffmpeg = Video.Editing.Ffmpeg.Find(projectDir);
            if (ffmpeg == null)
            {
                problemas.Add("Falta o FFmpeg (tools/ffmpeg) para converter as imagens de assets/telas.");
                return null;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
            string tmp = cache + ".tmp.m2v";
            string[] args = ["-y", "-v", "error", "-loop", "1", "-i", fonte, "-frames:v", "2", "-vf", $"scale={l}:{a}", "-pix_fmt", "yuv420p",
                "-c:v", "mpeg2video", "-q:v", "2", "-g", "1", "-bf", "0", "-f", "mpeg2video", tmp];
            string? erro = Video.Editing.Ffmpeg.Run(ffmpeg, args);
            if (erro != null || !File.Exists(tmp))
            {
                problemas.Add($"O FFmpeg não converteu {Path.GetFileName(fonte)}: {erro}");
                return null;
            }
            File.Move(tmp, cache, overwrite: true);
        }
        return new Ps2ImagemIpu(Nome(fonte), File.ReadAllBytes(cache), l, a);
    }

    /// <summary>O C das imagens (o imagens_ia.c).</summary>
    public static string Codigo(IReadOnlyList<Ps2ImagemIpu> imagens)
    {
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Imagens): as imagens de assets/telas em MPEG-2 para o IPU. Não edite. */\n");
        sb.Append("#include \"imagem.h\"\n\n");
        for (int i = 0; i < imagens.Count; i++)
        {
            sb.Append(CultureInfo.InvariantCulture, $"static const unsigned char s_img{i}[{imagens[i].M2v.Length}] __attribute__((aligned(64))) = {{");
            sb.Append(string.Join(",", imagens[i].M2v.Select(b => b.ToString(CultureInfo.InvariantCulture))));
            sb.Append("};\n");
        }
        sb.Append(CultureInfo.InvariantCulture, $"\nconst Ps2ImagemIa g_ImagensIa[{Math.Max(1, imagens.Count)}] = {{\n");
        if (imagens.Count == 0) sb.Append("    { 0, 0, 0, 0, 0 },\n");
        for (int i = 0; i < imagens.Count; i++)
            sb.Append(CultureInfo.InvariantCulture, $"    {{ \"{imagens[i].Nome}\", s_img{i}, {imagens[i].M2v.Length}, {imagens[i].Largura}, {imagens[i].Altura} }},\n");
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_ImagensIaCount = {imagens.Count};\n");
        return sb.ToString();
    }

    /// <summary>Gera o src/imagens_ia.c; devolve as imagens que entraram.</summary>
    public static int Gerar(string projectDir, List<string> problemas)
    {
        var lista = new List<Ps2ImagemIpu>();
        foreach (string f in Fontes(projectDir))
            if (Converter(projectDir, f, problemas) is { } im) lista.Add(im);
        File.WriteAllText(Path.Combine(projectDir, "src", "imagens_ia.c"), Codigo(lista));
        return lista.Count;
    }
}
