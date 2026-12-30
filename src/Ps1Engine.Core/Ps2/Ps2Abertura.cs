using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// Uma fase da abertura do PS2 (o "abertura" do ps2projeto.json): a cor de fundo (0..255), a imagem de <c>assets/telas</c>
/// (o nome do arquivo sem a extensão, ou vazio: só a cor), os quadros (60 por segundo) de aparecer, ficar e sumir, e a
/// curva ("suave" ou "linear"). A mesma ideia das splash_phases do PS1 (<see cref="World.SplashPhase"/>).
/// </summary>
public sealed record Ps2FaseAbertura
{
    public string Imagem { get; init; } = "";
    public int[] Cor { get; init; } = [0, 0, 0];
    public int Aparecer { get; init; } = 30;
    public int Ficar { get; init; } = 90;
    public int Sumir { get; init; } = 30;
    public string Curva { get; init; } = "suave";
}

/// <summary>
/// A abertura em fases do PS2 (M12 do porte do PS1): confere as fases do ps2projeto.json e gera <c>src/abertura_ia.c</c>
/// (ver abertura.h). Para o ABERTURATEST, cada fase leva a cor que o meio da tela tem de ter no meio do ficar: a média
/// 8x8 do meio da imagem, no tamanho em que ela vai para o jogo (<see cref="Ps2Imagens.Lados"/>), ou a cor do fundo.
/// </summary>
public static class Ps2Abertura
{
    public const int MaxFases = 6;
    public static readonly string[] Curvas = ["suave", "linear"];

    /// <summary>Os problemas das fases (vazio = certas). <paramref name="imagens"/>: os nomes de assets/telas.</summary>
    public static List<string> Conferir(IReadOnlyList<Ps2FaseAbertura> fases, IReadOnlyCollection<string> imagens)
    {
        var p = new List<string>();
        if (fases.Count > MaxFases) p.Add($"abertura: no máximo {MaxFases} fases (tem {fases.Count})");
        for (int i = 0; i < fases.Count; i++)
        {
            Ps2FaseAbertura f = fases[i];
            string n = $"abertura, fase {i + 1}";
            if (f.Cor is not { Length: 3 } || f.Cor.Any(c => c is < 0 or > 255)) p.Add($"{n}: a cor tem 3 números de 0 a 255");
            if (f.Aparecer is < 0 or > 240 || f.Sumir is < 0 or > 240) p.Add($"{n}: aparecer e sumir de 0 a 240 quadros (4 s)");
            if (f.Ficar is < 1 or > 1800) p.Add($"{n}: ficar de 1 a 1800 quadros (30 s)");
            if (!Curvas.Contains((f.Curva ?? "").Trim().ToLowerInvariant())) p.Add($"{n}: a curva é {string.Join(" ou ", Curvas)}");
            if (!string.IsNullOrWhiteSpace(f.Imagem) && !imagens.Contains(Ps2Imagens.Nome(f.Imagem.Trim())))
                p.Add($"{n}: a imagem '{f.Imagem}' não está em {Ps2Imagens.Pasta}");
        }
        return p;
    }

    /// <summary>A cor média 8x8 do meio da imagem no tamanho do jogo (bytes R, G, B); null se não abre.</summary>
    public static int[]? CorDoMeio(string arquivo)
    {
        using SkiaSharp.SKBitmap? bmp = SkiaSharp.SKBitmap.Decode(arquivo);
        if (bmp == null) return null;
        (int l, int a) = Ps2Imagens.Lados(bmp.Width, bmp.Height);
        using SkiaSharp.SKBitmap? r = bmp.Resize(new SkiaSharp.SKImageInfo(l, a, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Unpremul),
                                                 SkiaSharp.SKFilterQuality.Medium);
        if (r == null) return null;
        int sr = 0, sg = 0, sb = 0;
        for (int y = a / 2 - 4; y < a / 2 + 4; y++)
            for (int x = l / 2 - 4; x < l / 2 + 4; x++)
            {
                SkiaSharp.SKColor c = r.GetPixel(x, y);
                sr += c.Red;
                sg += c.Green;
                sb += c.Blue;
            }
        return [sr / 64, sg / 64, sb / 64];
    }

    private static string Texto(string s) => "\"" + s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    /// <summary>O C da tabela (o abertura_ia.c). <paramref name="centros"/>: a cor do meio de cada fase.</summary>
    public static string Codigo(IReadOnlyList<Ps2FaseAbertura> fases, IReadOnlyList<int[]> centros, bool pular)
    {
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Abertura): a abertura em fases do \"abertura\" do ps2projeto.json. Não edite. */\n");
        sb.Append("#include \"abertura.h\"\n\n");
        sb.Append(CultureInfo.InvariantCulture, $"const Ps2FaseAbertura g_Abertura[{Math.Max(1, fases.Count)}] = {{");
        if (fases.Count == 0) sb.Append(" { 0, 0, 0, 0, 0, 0, 0, 0, { 0, 0, 0 }, 0 } ");
        else sb.Append('\n');
        for (int i = 0; i < fases.Count; i++)
        {
            Ps2FaseAbertura f = fases[i];
            string img = string.IsNullOrWhiteSpace(f.Imagem) ? "0" : Texto(Ps2Imagens.Nome(f.Imagem.Trim()));
            int curva = string.Equals(f.Curva?.Trim(), "linear", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
            int[] c = centros[i];
            sb.Append(CultureInfo.InvariantCulture,
                $"    {{ {img}, {f.Cor[0]}, {f.Cor[1]}, {f.Cor[2]}, {curva}, {f.Aparecer}, {f.Ficar}, {f.Sumir}, {{ {c[0]}, {c[1]}, {c[2]} }}, 0 }},\n");
        }
        sb.Append(CultureInfo.InvariantCulture, $"}};\nconst int g_AberturaCount = {fases.Count};\nconst int g_AberturaPular = {(pular ? 1 : 0)};\n");
        return sb.ToString();
    }

    /// <summary>Gera o src/abertura_ia.c; false (com os motivos em problemas) se uma fase está errada.</summary>
    public static bool Gerar(string projectDir, Ps2ProjetoInfo? info, List<string> problemas)
    {
        List<Ps2FaseAbertura> fases = info?.Abertura ?? [];
        Dictionary<string, string> imagens = [];
        foreach (string f in Ps2Imagens.Fontes(projectDir)) imagens.TryAdd(Ps2Imagens.Nome(f), f);
        List<string> erros = Conferir(fases, imagens.Keys);
        var centros = new List<int[]>();
        foreach (Ps2FaseAbertura f in fases)
        {
            if (string.IsNullOrWhiteSpace(f.Imagem)) centros.Add(f.Cor is { Length: 3 } ? f.Cor : [0, 0, 0]);
            else if (imagens.TryGetValue(Ps2Imagens.Nome(f.Imagem.Trim()), out string? arq) && CorDoMeio(arq) is { } c) centros.Add(c);
            else
            {
                centros.Add([0, 0, 0]);
                if (imagens.ContainsKey(Ps2Imagens.Nome(f.Imagem.Trim()))) erros.Add($"abertura: a imagem '{f.Imagem}' não abre");
            }
        }
        if (erros.Count > 0)
        {
            problemas.AddRange(erros.Select(e => "ps2projeto.json: " + e));
            return false;
        }
        File.WriteAllText(Path.Combine(projectDir, "src", "abertura_ia.c"), Codigo(fases, centros, !(info?.AberturaSemPular ?? false)));
        return true;
    }
}
