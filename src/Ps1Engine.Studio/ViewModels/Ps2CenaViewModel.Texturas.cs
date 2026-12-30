using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Textures;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// A textura dos objetos na vista da 🏠 Cena do PS2 (07/11, o V3 do porte): a <c>textura.png</c> da pasta de cada objeto,
/// com a mesma projeção em caixa de 1 m que o PS2 usa nos triângulos sem coordenadas (o <c>Ps2Projeto.MalhaDoObjeto</c>);
/// os triângulos com as coordenadas próprias (o modelo importado) usam as deles.
/// </summary>
public sealed partial class Ps2CenaViewModel
{
    public const string PrefixoTextura = "ps2:";
    private readonly Dictionary<string, TextureEntry?> _texturas = new(StringComparer.Ordinal);

    /// <summary>A textura pelo nome que a vista pede ("ps2:" + o modelo), ou null (sem textura ou o arquivo não abre).</summary>
    public TextureEntry? TexturaDe(string nome)
    {
        if (!nome.StartsWith(PrefixoTextura, StringComparison.Ordinal)) return null;
        if (_texturas.TryGetValue(nome, out TextureEntry? t)) return t;
        t = CarregarTextura(Pasta, nome[PrefixoTextura.Length..], nome);
        _texturas[nome] = t;
        return t;
    }

    /// <summary>A textura.png do objeto <paramref name="modelo"/> como textura da vista (no máximo 256 px de lado).</summary>
    public static TextureEntry? CarregarTextura(string pasta, string modelo, string nome)
    {
        string ia = IaOrquestrador.PastaIa(pasta);
        if (!Directory.Exists(ia)) return null;
        foreach (string dir in Directory.GetDirectories(ia).Order(StringComparer.Ordinal))
        {
            try
            {
                if (!File.Exists(Path.Combine(dir, IaObjeto.FileName)) || IaObjeto.Load(dir) is not { } o || o.Nome != modelo) continue;
                string arq = Path.Combine(dir, o.Textura);
                if (o.Textura.Length == 0 || !File.Exists(arq)) return null;
                using SkiaSharp.SKBitmap? bmp = SkiaSharp.SKBitmap.Decode(arq);
                if (bmp == null) return null;
                float k = Math.Min(1f, 256f / Math.Max(bmp.Width, bmp.Height));
                int w = Math.Max(1, (int)(bmp.Width * k)), h = Math.Max(1, (int)(bmp.Height * k));
                using SkiaSharp.SKBitmap? r = k < 1f ? bmp.Resize(new SkiaSharp.SKImageInfo(w, h), SkiaSharp.SKFilterQuality.Medium) : null;
                SkiaSharp.SKBitmap fonte = r ?? bmp;
                var argb = new int[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        SkiaSharp.SKColor c = fonte.GetPixel(x, y);
                        argb[y * w + x] = c.Alpha << 24 | c.Red << 16 | c.Green << 8 | c.Blue;
                    }
                return new TextureEntry(nome, arq, w, h, 16, argb);
            }
            catch (IOException)
            {
                return null; // o objeto.json ou a imagem que não abre: o objeto aparece com a cor dele
            }
            catch (System.Text.Json.JsonException)
            {
                return null; // o mesmo caso acima
            }
        }
        return null;
    }

    /// <summary>Põe a textura em cada objeto da sala que ainda não tem e cujo modelo tem uma.</summary>
    private void AplicarTexturas()
    {
        foreach (var so in Documento.Objects)
        {
            if (so.Texture != null || !_modeloDaMalha.TryGetValue(so.Mesh, out string? modelo)) continue;
            string nome = PrefixoTextura + modelo;
            if (TexturaDe(nome) != null) so.Texture = new ObjectTexture(nome);
        }
    }
}
