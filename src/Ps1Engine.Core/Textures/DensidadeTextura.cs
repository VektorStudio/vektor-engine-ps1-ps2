using System.Globalization;
using System.Numerics;

namespace Ps1Engine.Core.Textures;

/// <summary>
/// P1 (30/10): a densidade da textura no cenário. A textura do objeto é projetada no mundo em quadrados de
/// <c>tileMeters</c> (<see cref="TextureMapping"/>): num objeto fino (o poste de 22 cm do Hollow Creek, com a textura de 16
/// texels em 2 m) ela vira uma risca de 1 ou 2 texels, e cada linha da repetição que cruza o objeto corta a face em mais
/// triângulos (o poste e os postes da cerca somaram 220 triângulos na estrada, sem aparecer na tela). O build avisa os dois
/// casos, objeto por objeto; não é erro (o autor decide), mas o aviso diz o que fazer.
/// </summary>
public static class DensidadeTextura
{
    /// <summary>Abaixo de tantos texels no lado estreito da face, a textura vira uma risca.</summary>
    public const float TexelsMin = 3f;

    /// <summary>
    /// A repetição que deixa pelo menos estas lascas (os pedaços com menos de <see cref="TexelsMin"/> texels no lado
    /// estreito: triângulos a mais que não mostram a textura). Cortar uma parede grande em quadrados da repetição é o
    /// normal e não conta.
    /// </summary>
    public const int LascasMin = 12;

    /// <summary>O que se mediu num objeto: as faces com textura, a área delas, a área que vira risca, o lado estreito
    /// médio (texels) dela, os triângulos antes e depois do corte pela repetição e quantos pedaços são lascas.</summary>
    public readonly record struct Medida(int Faces, float Area, float AreaRisca, float TexelsRisca, int TriangulosAntes, int TriangulosDepois, int Lascas);

    /// <summary>A medida da malha com a textura de <paramref name="w"/> x <paramref name="h"/> texels em quadrados de
    /// <paramref name="tileMeters"/>; a malha com a UV própria (ilhas feitas à mão ou do modelo) não conta.</summary>
    public static Medida Medir(Scene.SceneMesh m, float tileMeters, int w, int h, (int Y0, int Y1)? faixa = null)
    {
        int faces = 0, antes = 0, depois = 0, lascas = 0;
        float area = 0, areaRisca = 0, texRisca = 0;
        if (m.Triangles.Any(t => t.Uv != null)) return default; // a UV feita à mão (ou do modelo): o autor escolheu
        foreach (List<int> poly in TexturePlan.Faces(m))
        {
            var pts = poly.Select(i => m.Positions[i]).ToList();
            float a = 0;
            for (int k = 1; k + 1 < pts.Count; k++) a += Vector3.Cross(pts[k] - pts[0], pts[k + 1] - pts[0]).Length() / 2;
            if (a <= 1e-6f) continue;
            List<TexturedTriangle> pecas = TextureMapping.MapPolygon(pts, tileMeters, w, h, faixa);
            faces++;
            area += a;
            antes += poly.Count - 2;
            depois += pecas.Count;
            // o lado estreito: o maior pedaço da face (os cortes nas bordas da repetição são lascas de propósito)
            float estreito = 0;
            foreach (TexturedTriangle p in pecas)
            {
                float du = MathF.Max(p.Uv0.X, MathF.Max(p.Uv1.X, p.Uv2.X)) - MathF.Min(p.Uv0.X, MathF.Min(p.Uv1.X, p.Uv2.X));
                float dv = MathF.Max(p.Uv0.Y, MathF.Max(p.Uv1.Y, p.Uv2.Y)) - MathF.Min(p.Uv0.Y, MathF.Min(p.Uv1.Y, p.Uv2.Y));
                estreito = MathF.Max(estreito, MathF.Min(du, dv));
                if (MathF.Min(du, dv) < TexelsMin) lascas++;
            }
            if (estreito < TexelsMin)
            {
                areaRisca += a;
                texRisca += estreito * a;
            }
        }
        return new Medida(faces, area, areaRisca, areaRisca > 0 ? texRisca / areaRisca : 0, antes, depois, lascas);
    }

    /// <summary>
    /// Os avisos de um objeto do cenário: a textura que vira risca (mais da metade da área com menos de
    /// <see cref="TexelsMin"/> texels no lado estreito) e o corte em lascas pela repetição (pelo menos <see cref="LascasMin"/>).
    /// Vazio quando está bom.
    /// </summary>
    public static List<string> Avisos(string objeto, string textura, float tileMeters, Medida d)
    {
        var r = new List<string>();
        var ci = CultureInfo.InvariantCulture;
        if (d.Faces == 0) return r;
        if (d.AreaRisca > d.Area / 2)
            r.Add(string.Create(ci, $"'{objeto}': a textura '{textura}' (a cada {tileMeters:0.##} m) aparece com ~{d.TexelsRisca:0.#} texel(s) de largura em {100 * d.AreaRisca / d.Area:0}% da área: vira uma risca. Deixe o objeto liso (a cor média) ou diminua a repetição."));
        if (d.Lascas >= LascasMin)
            r.Add(string.Create(ci, $"'{objeto}': a repetição da textura '{textura}' a cada {tileMeters:0.##} m corta o objeto em {d.Lascas} lascas finas ({d.TriangulosAntes} triângulos viram {d.TriangulosDepois}). Alinhe o objeto aos múltiplos de {tileMeters:0.##} m, aumente a repetição ou deixe-o liso."));
        return r;
    }
}
