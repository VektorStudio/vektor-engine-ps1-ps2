using System.Security.Cryptography;
using System.Text.Json;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Scene;
using SkiaSharp;

namespace Ps1Engine.Core.Textures;

/// <summary>
/// A imagem de textura que veio num modelo importado (glTF/GLB, OBJ) vira uma textura da biblioteca do projeto:
/// reduzida para no máximo <see cref="MaxSide"/> (lados em potência de 2, a regra de tamanho de um objeto), TIM de
/// 4 bits se a imagem reduzida couber em 16 cores, senão 8 bits (256). A mesma imagem (mesmos bytes) vira uma textura
/// só; o rótulo "Modelo: &lt;imagem&gt;" vai para <c>rotulos.json</c>.
/// </summary>
public static class ModelTextureImport
{
    public const int MaxSide = 128;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>
    /// Converte a imagem e devolve o nome da textura (null se a imagem não abre). <paramref name="maxSide"/> menor e
    /// <paramref name="fourBit"/> (16 cores sempre) para os objetos pequenos da biblioteca: a TIM de 64 px em 4 bits ocupa
    /// 2 KB da VRAM, a de 128 px em 8 bits, 16 KB.
    /// </summary>
    public static string? Import(string projectDir, ImportedImage image, Dictionary<string, string>? byHash = null, int maxSide = MaxSide, bool fourBit = false)
    {
        string hash = Convert.ToHexString(SHA256.HashData(image.Data));
        if (byHash != null && byHash.TryGetValue(hash, out string? done)) return done;
        using SKBitmap? bmp = SKBitmap.Decode(image.Data);
        if (bmp == null) return null;
        int Pow2(int v)
        {
            int p = 8;
            while (p * 2 <= Math.Min(v, Math.Min(maxSide, MaxSide))) p *= 2;
            return p;
        }
        int w = Pow2(bmp.Width), h = Pow2(bmp.Height);
        using SKBitmap img = bmp.Width != w || bmp.Height != h ? bmp.Resize(new SKImageInfo(w, h), SKFilterQuality.Medium) : bmp.Copy();
        var px = new RgbaColor[w * h];
        var colors = new HashSet<int>();
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                SKColor c = img.GetPixel(x, y);
                px[y * w + x] = new RgbaColor(c.Red, c.Green, c.Blue, c.Alpha);
                if (c.Alpha >= 128) colors.Add((c.Red >> 3) << 10 | (c.Green >> 3) << 5 | c.Blue >> 3);
            }
        }
        string baseName = new string(image.Name.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD)
            .Where(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9').ToArray());
        if (baseName.Length == 0) baseName = "mod";
        string name = baseName.Length > 4 ? baseName[..4] : baseName;
        for (int i = 1; File.Exists(TextureLibrary.PathFor(projectDir, name)); i++)
        {
            string suffix = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            name = baseName[..Math.Min(baseName.Length, 4 - suffix.Length)] + suffix;
        }
        TextureLibrary.Save(projectDir, name, w, h, px, eightBit: !fourBit && colors.Count > 16);
        Dictionary<string, string> labels = TexturePacks.Labels(projectDir);
        labels[name] = $"Modelo: {image.Name}";
        File.WriteAllText(Path.Combine(TextureLibrary.Folder(projectDir), TexturePacks.LabelsFile),
            JsonSerializer.Serialize(labels, Json));
        byHash?.Add(hash, name);
        return name;
    }
}
