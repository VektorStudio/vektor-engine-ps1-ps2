using System.Text.Json;
using System.Text.Json.Serialization;
using Ps1Engine.Core.Assets.Textures;

namespace Ps1Engine.Core.Textures;

/// <summary>Uma faixa de acabamento: o nome e as linhas da textura (Y0 até Y1, sem incluir Y1).</summary>
public sealed record Faixa([property: JsonPropertyName("nome")] string Nome, [property: JsonPropertyName("y0")] int Y0, [property: JsonPropertyName("y1")] int Y1);

/// <summary>
/// B4 (26/10): as faixas de acabamento (trim sheets). Uma textura só com tiras horizontais — o rodapé, o batente, a
/// moldura, o cano, a faixa de azulejo — que o cenário inteiro reaproveita: o objeto escolhe a faixa
/// (<see cref="ObjectTexture.Faixa"/>), a tira repete ao longo dele e estica na altura dele. É o que os estúdios usam
/// para dar acabamento sem gastar uma textura por peça (e já é um "atlas" de tiras com uma paleta só).
/// <para>As faixas ficam em assets/textures/faixas.json ({"acab": [{"nome": "rodape", "y0": 0, "y1": 16}, ...]}).</para>
/// </summary>
public static class FaixasDeAcabamento
{
    public const string Arquivo = "faixas.json";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Dictionary<string, List<Faixa>> Ler(string projectDir)
    {
        string f = Path.Combine(TextureLibrary.Folder(projectDir), Arquivo);
        if (!File.Exists(f)) return new(StringComparer.Ordinal);
        return JsonSerializer.Deserialize<Dictionary<string, List<Faixa>>>(File.ReadAllText(f)) ?? new(StringComparer.Ordinal);
    }

    public static void Gravar(string projectDir, Dictionary<string, List<Faixa>> f)
    {
        Directory.CreateDirectory(TextureLibrary.Folder(projectDir));
        File.WriteAllText(Path.Combine(TextureLibrary.Folder(projectDir), Arquivo),
            JsonSerializer.Serialize(new SortedDictionary<string, List<Faixa>>(f, StringComparer.Ordinal), Json));
    }

    /// <summary>As faixas da textura em linhas, na ordem (a faixa 1 é a primeira); vazio se a textura não tem.</summary>
    public static List<(int Y0, int Y1)> DaTextura(string projectDir, string nome) =>
        Ler(projectDir).TryGetValue(nome, out var l) ? [.. l.Select(x => (x.Y0, x.Y1))] : [];

    /// <summary>
    /// Monta a folha de faixas de imagens (B6: os pedaços gerados pela IA ou desenhados): cada imagem vira uma tira da
    /// largura dada e da altura pedida (a imagem é reduzida para caber), uma embaixo da outra, numa textura de 8 bits
    /// com dithering. Grava tex_&lt;nome&gt;.tim e as faixas no faixas.json. Devolve as faixas.
    /// </summary>
    public static List<Faixa> Montar(string projectDir, string nome, int largura, IReadOnlyList<(string Nome, RgbaColor[] Px, int W, int H, int Altura)> tiras)
    {
        if (!TextureLibrary.ValidName(nome)) throw new ArgumentException("Nome da textura: até 4 letras minúsculas, números ou _.");
        if (tiras.Count == 0) throw new ArgumentException("Dê pelo menos uma tira.");
        int alto = tiras.Sum(t => t.Altura);
        if (TextureLibrary.CheckSize(largura, alto) is { } p) throw new ArgumentException(p);
        var px = new RgbaColor[largura * alto];
        var faixas = new List<Faixa>();
        int y0 = 0;
        foreach (var (fn, src, w, h, a) in tiras)
        {
            // reduzida (o vizinho mais perto em média de caixa) para largura x altura da tira
            for (int y = 0; y < a; y++)
                for (int x = 0; x < largura; x++)
                {
                    int sx0 = x * w / largura, sx1 = Math.Max(sx0 + 1, (x + 1) * w / largura);
                    int sy0 = y * h / a, sy1 = Math.Max(sy0 + 1, (y + 1) * h / a);
                    int r = 0, g = 0, b = 0, n = 0;
                    for (int sy = sy0; sy < sy1; sy++)
                        for (int sx = sx0; sx < sx1; sx++)
                        {
                            RgbaColor c = src[sy * w + sx];
                            r += c.R; g += c.G; b += c.B; n++;
                        }
                    px[(y0 + y) * largura + x] = new RgbaColor((byte)(r / n), (byte)(g / n), (byte)(b / n));
                }
            faixas.Add(new Faixa(fn, y0, y0 + a));
            y0 += a;
        }
        TextureLibrary.Save(projectDir, nome, largura, alto, px, eightBit: true);
        var todas = Ler(projectDir);
        todas[nome] = faixas;
        Gravar(projectDir, todas);
        return faixas;
    }
}
