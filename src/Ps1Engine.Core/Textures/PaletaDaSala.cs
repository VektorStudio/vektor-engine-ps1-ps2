using System.Text.Json;
using System.Text.Json.Serialization;
using Ps1Engine.Core.Assets.Textures;

namespace Ps1Engine.Core.Textures;

/// <summary>Um grupo de texturas que dividem uma paleta (assets/textures/paletas.json).</summary>
public sealed class PaletaGrupo
{
    [JsonPropertyName("nome")] public string Nome { get; set; } = "";
    /// <summary>Os nomes das texturas da biblioteca (sem o "tex_").</summary>
    [JsonPropertyName("texturas")] public List<string> Texturas { get; set; } = [];
    /// <summary>16 (4 bits por pixel) ou 256 (8 bits).</summary>
    [JsonPropertyName("cores")] public int Cores { get; set; } = 256;
    /// <summary>fs, ordenado ou nenhum.</summary>
    [JsonPropertyName("dither")] public string Dither { get; set; } = "fs";
    /// <summary>B6: o relevo pintado nas texturas do grupo (0 = nada; 0,3 a 0,5 é o comum), antes da paleta.</summary>
    [JsonPropertyName("relevo")] public float Relevo { get; set; }
}

/// <summary>
/// B1 (26/10): a paleta da sala. As texturas de um grupo (as paredes, o chão e os móveis de uma casa) passam a dividir uma
/// paleta só: as cores "conversam" (a direção de arte de um jogo de PS1) e a VRAM guarda uma CLUT em vez de uma por
/// textura (só cabem 32 de 8 bits na faixa abaixo da tela). O original de cada textura fica guardado em
/// assets/textures/originais/ na primeira vez, e o grupo é refeito sempre a partir dele (não perde cor a cada vez).
/// </summary>
public static class PaletaDaSala
{
    public const string Arquivo = "paletas.json";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string PastaOriginais(string projectDir) => Path.Combine(TextureLibrary.Folder(projectDir), "originais");

    public static List<PaletaGrupo> Ler(string projectDir)
    {
        string f = Path.Combine(TextureLibrary.Folder(projectDir), Arquivo);
        if (!File.Exists(f)) return [];
        var doc = JsonSerializer.Deserialize<Dictionary<string, List<PaletaGrupo>>>(File.ReadAllText(f));
        return doc != null && doc.TryGetValue("grupos", out var g) ? g : [];
    }

    public static void Gravar(string projectDir, List<PaletaGrupo> grupos)
    {
        Directory.CreateDirectory(TextureLibrary.Folder(projectDir));
        File.WriteAllText(Path.Combine(TextureLibrary.Folder(projectDir), Arquivo),
            JsonSerializer.Serialize(new Dictionary<string, List<PaletaGrupo>> { ["grupos"] = grupos }, Json));
    }

    public static TimDither Dither(string nome) => nome switch
    {
        "ordenado" => TimDither.Ordenado,
        "nenhum" => TimDither.Nenhum,
        _ => TimDither.FloydSteinberg
    };

    /// <summary>
    /// Aplica o grupo: lê os originais (guarda-os na primeira vez), monta a paleta de todos e regrava cada TIM com ela.
    /// Devolve as linhas do relatório. Erro (ArgumentException) se faltar textura ou se o grupo for inválido.
    /// </summary>
    public static List<string> Aplicar(string projectDir, PaletaGrupo g)
    {
        if (g.Cores != 16 && g.Cores != 256) throw new ArgumentException($"O grupo {g.Nome}: cores deve ser 16 ou 256 (é {g.Cores}).");
        if (g.Texturas.Count == 0) throw new ArgumentException($"O grupo {g.Nome} não tem texturas.");
        string orig = PastaOriginais(projectDir);
        Directory.CreateDirectory(orig);
        var imagens = new List<(string Nome, int W, int H, RgbaColor[] Px)>();
        foreach (string nome in g.Texturas)
        {
            string atual = TextureLibrary.PathFor(projectDir, nome), guardado = Path.Combine(orig, Path.GetFileName(atual));
            if (!File.Exists(guardado))
            {
                if (!File.Exists(atual)) throw new ArgumentException($"O grupo {g.Nome}: a textura {nome} não existe ({atual}).");
                File.Copy(atual, guardado);
            }
            var (w, h, _, argb) = TextureLibrary.Decode(File.ReadAllBytes(guardado));
            imagens.Add((nome, w, h, argb.Select(c => c == 0
                ? new RgbaColor(0, 0, 0, 0)
                : new RgbaColor((byte)(c >> 16), (byte)(c >> 8), (byte)c)).ToArray()));
        }
        if (g.Relevo > 0)
            imagens = [.. imagens.Select(i => (i.Nome, i.W, i.H, RelevoPintado.Aplicar(i.Px, i.W, i.H, Math.Clamp(g.Relevo, 0f, 1f))))];
        List<ushort> paleta = TimTextureCompiler.BuildSharedPalette(imagens.Select(i => i.Px), g.Cores);
        TimBppMode bpp = g.Cores == 16 ? TimBppMode.Bpp4 : TimBppMode.Bpp8;
        var linhas = new List<string>();
        var variantes = VariantesDePaleta.Ler(projectDir);
        foreach (var (nome, w, h, px) in imagens)
        {
            byte[] tim = TimTextureCompiler.CompileWithPalette(w, h, px, paleta, bpp, Dither(g.Dither));
            File.WriteAllBytes(TextureLibrary.PathFor(projectDir, nome), tim);
            linhas.Add($"  {nome}: {w}x{h}, {g.Cores} cores da paleta {g.Nome}");
            // B3: as variantes da textura feitas de novo a partir da paleta nova
            if (variantes.TryGetValue(nome, out var vs) && vs.Count > 0) linhas.Add(VariantesDePaleta.AplicarNaTextura(projectDir, nome, vs));
        }
        int usadas = paleta.Count(c => c != 0);
        linhas.Insert(0, $"[PALETA] {g.Nome}: {imagens.Count} texturas com uma paleta de {usadas} cores ({g.Dither}); " +
                         $"VRAM das paletas: {(g.Cores * 2):N0} bytes em vez de {(g.Cores * 2 * imagens.Count):N0}");
        return linhas;
    }

    /// <summary>Tira uma textura do grupo e devolve o original dela (o que estava antes da paleta comum).</summary>
    public static bool Restaurar(string projectDir, string nome)
    {
        string guardado = Path.Combine(PastaOriginais(projectDir), TextureLibrary.Prefix + nome + ".tim");
        if (!File.Exists(guardado)) return false;
        File.Copy(guardado, TextureLibrary.PathFor(projectDir, nome), overwrite: true);
        return true;
    }
}
