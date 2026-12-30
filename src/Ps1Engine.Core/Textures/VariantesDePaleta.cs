using System.Text.Json;
using Ps1Engine.Core.Assets.Textures;

namespace Ps1Engine.Core.Textures;

/// <summary>
/// B3 (26/10): as variantes de paleta. A mesma imagem com outras cores — a parede limpa, suja, mofada, com sangue,
/// molhada ou queimada — sem gastar outra imagem na VRAM: só mais uma linha de paleta (32 bytes em 4 bits, 512 em 8).
/// Como Silent Hill e Vagrant Story faziam. A TIM ganha as linhas (a 0 é a original), o objeto escolhe a variante e o
/// TMD grava a paleta daquela linha em cada face (o console não muda nada: ele já lê a paleta de cada face).
/// <para>As variantes de cada textura ficam em assets/textures/variantes.json ({"hcpa": ["sujo", "sangue"]}).</para>
/// </summary>
public static class VariantesDePaleta
{
    public const string Arquivo = "variantes.json";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>No máximo 7 variantes por textura (8 linhas de paleta com a original).</summary>
    public const int Maximo = 7;

    /// <summary>As regras (nome → o que faz com cada cor), na ordem em que o Studio mostra.</summary>
    public static readonly (string Nome, string Descricao)[] Regras =
    [
        ("escuro", "mais escura (a sombra, o canto sem luz)"),
        ("sujo", "encardida: menos cor, puxada para o marrom"),
        ("mofo", "mofada: puxada para o verde escuro"),
        ("sangue", "manchada de sangue: puxada para o vermelho escuro"),
        ("molhado", "molhada: mais escura e com mais contraste, um pouco azulada"),
        ("queimado", "queimada: quase sem cor e bem escura"),
        ("palido", "desbotada: menos cor e mais clara")
    ];

    public static bool Existe(string regra) => Regras.Any(r => r.Nome == regra);

    /// <summary>Uma cor BGR555 pela regra. A 0x0000 (transparente) fica; o preto que sair ganha o bit STP (não some).</summary>
    public static ushort Aplicar(ushort c, string regra)
    {
        if (c == 0) return 0;
        ushort stp = (ushort)(c & 0x8000);
        float r = (c & 31) / 31f, g = ((c >> 5) & 31) / 31f, b = ((c >> 10) & 31) / 31f;
        float l = 0.30f * r + 0.59f * g + 0.11f * b;
        static float Mix(float a, float x, float t) => a + (x - a) * t;
        switch (regra)
        {
            case "escuro":
                r *= 0.55f; g *= 0.55f; b *= 0.55f;
                break;
            case "sujo":
                r = Mix(r, l, 0.45f) * 0.85f; g = Mix(g, l, 0.45f) * 0.74f; b = Mix(b, l, 0.45f) * 0.58f;
                break;
            case "mofo":
                r = Mix(r, l * 0.55f, 0.55f); g = Mix(g, l * 0.80f, 0.55f); b = Mix(b, l * 0.45f, 0.55f);
                break;
            case "sangue":
                r = Mix(r, 0.30f + l * 0.45f, 0.65f); g = Mix(g, l * 0.10f, 0.65f); b = Mix(b, l * 0.10f, 0.65f);
                break;
            case "molhado":
                r = Math.Clamp((r - 0.5f) * 1.25f + 0.5f, 0, 1) * 0.62f;
                g = Math.Clamp((g - 0.5f) * 1.25f + 0.5f, 0, 1) * 0.64f;
                b = Math.Clamp((b - 0.5f) * 1.25f + 0.5f, 0, 1) * 0.70f;
                break;
            case "queimado":
                r = Mix(r, l, 0.75f) * 0.32f; g = Mix(g, l, 0.75f) * 0.30f; b = Mix(b, l, 0.75f) * 0.28f;
                break;
            case "palido":
                r = Mix(Mix(r, l, 0.5f), 1f, 0.15f); g = Mix(Mix(g, l, 0.5f), 1f, 0.15f); b = Mix(Mix(b, l, 0.5f), 1f, 0.15f);
                break;
            default:
                throw new ArgumentException($"A variante '{regra}' não existe (use: {string.Join(", ", Regras.Select(x => x.Nome))}).");
        }
        int ri = Math.Clamp((int)MathF.Round(r * 31), 0, 31), gi = Math.Clamp((int)MathF.Round(g * 31), 0, 31), bi = Math.Clamp((int)MathF.Round(b * 31), 0, 31);
        ushort o = (ushort)(stp | (bi << 10) | (gi << 5) | ri);
        return (o & 0x7FFF) == 0 ? (ushort)0x8000 : o;
    }

    public static Dictionary<string, List<string>> Ler(string projectDir)
    {
        string f = Path.Combine(TextureLibrary.Folder(projectDir), Arquivo);
        if (!File.Exists(f)) return new(StringComparer.Ordinal);
        return JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(f)) ?? new(StringComparer.Ordinal);
    }

    public static void Gravar(string projectDir, Dictionary<string, List<string>> v)
    {
        Directory.CreateDirectory(TextureLibrary.Folder(projectDir));
        File.WriteAllText(Path.Combine(TextureLibrary.Folder(projectDir), Arquivo),
            JsonSerializer.Serialize(new SortedDictionary<string, List<string>>(v, StringComparer.Ordinal), Json));
    }

    /// <summary>
    /// Regrava a TIM da textura com a linha 0 (a paleta de agora, a 1ª linha) e uma linha por variante. Pode ser chamada
    /// de novo (depois da paleta da sala, por exemplo): parte sempre da 1ª linha.
    /// </summary>
    public static string AplicarNaTextura(string projectDir, string nome, IReadOnlyList<string> variantes)
    {
        if (variantes.Count > Maximo) throw new ArgumentException($"A textura {nome}: no máximo {Maximo} variantes (tem {variantes.Count}).");
        foreach (string v in variantes)
            if (!Existe(v)) throw new ArgumentException($"A textura {nome}: a variante '{v}' não existe (use: {string.Join(", ", Regras.Select(x => x.Nome))}).");
        string path = TextureLibrary.PathFor(projectDir, nome);
        if (!File.Exists(path)) throw new ArgumentException($"A textura {nome} não existe ({path}).");
        byte[] tim = File.ReadAllBytes(path);
        var (_, _, cw, _) = Geometria(tim);
        ushort[] base0 = new ushort[cw];
        for (int i = 0; i < cw; i++) base0[i] = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(tim.AsSpan(20 + i * 2));
        var linhas = new List<ushort[]> { base0 };
        foreach (string v in variantes) linhas.Add(base0.Select(c => Aplicar(c, v)).ToArray());
        File.WriteAllBytes(path, TimTextureCompiler.WithPaletteRows(tim, linhas));
        return $"  {nome}: {variantes.Count} variante(s) ({string.Join(", ", variantes.Select((v, i) => $"{i + 1} = {v}"))}), +{variantes.Count * cw * 2} bytes de VRAM";
    }

    /// <summary>Aplica as variantes de todas as texturas do variantes.json; devolve as linhas do relatório.</summary>
    public static List<string> AplicarTodas(string projectDir)
    {
        var r = new List<string>();
        foreach (var (nome, vs) in Ler(projectDir).OrderBy(k => k.Key, StringComparer.Ordinal))
            r.Add(AplicarNaTextura(projectDir, nome, vs));
        return r;
    }

    /// <summary>Quantas linhas de paleta a TIM tem (1 = sem variantes).</summary>
    public static int Linhas(ReadOnlySpan<byte> tim) => Geometria(tim).Linhas;

    private static (int Bpp, int Largura, int Cores, int Linhas) Geometria(ReadOnlySpan<byte> tim)
    {
        var (bpp, w, _, cw, ch) = VramAllocator.ReadTimGeometry(tim);
        if (cw == 0) throw new ArgumentException("A textura não tem paleta.");
        return (bpp, w, cw, ch);
    }
}
