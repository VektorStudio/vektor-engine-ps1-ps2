using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.Textures;

public enum TextureRuleLevel
{
    Ok,
    Aviso,
    Erro,
}

/// <summary>Resultado de uma regra: nível, regra (curta) e o que fazer.</summary>
public sealed record TextureRuleResult(TextureRuleLevel Level, string Rule, string Message);

/// <summary>
/// Regras de textura do PS1 (o que o Studio confere antes de a textura ir para o jogo):
/// <list type="number">
/// <item>Formato: modelo e cenário em TIM de 4 bits (16 cores) ou 8 bits (256 cores) com paleta (CLUT); 16 bits só para
/// imagem de tela (fundo, abertura), que não usa paleta e ocupa 4× a VRAM.</item>
/// <item>Tamanho: lados em potência de 2 (8, 16, 32, 64, 128, 256), no máximo 256 (uma página de textura); acima de 128
/// num objeto é aviso (128 basta para quase tudo; 256 só para o personagem principal ou um atlas).</item>
/// <item>UV: dentro da página (0..1 = bytes 0..255), com meio texel de margem nas bordas da textura (o PS1 não filtra, mas
/// a UV no último texel "vaza" para o vizinho no atlas); triângulo com área zero na UV é aviso.</item>
/// <item>Qualidade: mais cores na imagem original do que a paleta comporta vira faixas (aviso com o número de cores).</item>
/// </list>
/// </summary>
public static class TextureRules
{
    public const int WarnSize = 128, MaxSize = 256;

    public static bool IsPowerOfTwo(int v) => v >= 8 && (v & (v - 1)) == 0;

    /// <summary>VRAM de uma textura (bytes): pixels + paleta (16 ou 256 cores de 2 bytes).</summary>
    public static int VramBytes(int w, int h, int bpp) => w * h * bpp / 8 + bpp switch { 4 => 32, 8 => 512, _ => 0 };

    /// <summary>Confere formato, tamanho e qualidade. sourceColors = cores distintas da imagem original (0 = não sabe).</summary>
    public static List<TextureRuleResult> CheckTexture(int w, int h, int bpp, bool screenImage = false, int sourceColors = 0)
    {
        var r = new List<TextureRuleResult>();
        if (bpp is 4 or 8) r.Add(new(TextureRuleLevel.Ok, "Formato", $"TIM de {bpp} bits com paleta de {(bpp == 4 ? 16 : 256)} cores."));
        else if (bpp == 16 && screenImage) r.Add(new(TextureRuleLevel.Ok, "Formato", "TIM de 16 bits (imagem de tela)."));
        else if (bpp == 16) r.Add(new(TextureRuleLevel.Erro, "Formato", "16 bits é só para imagem de tela: em modelo use 4 bits (16 cores) ou 8 bits (256)."));
        else r.Add(new(TextureRuleLevel.Erro, "Formato", $"{bpp} bits não existe no PS1: use 4 ou 8 bits com paleta."));

        int side = Math.Max(w, h);
        if (!screenImage && side > MaxSize) r.Add(new(TextureRuleLevel.Erro, "Tamanho", $"{w}×{h}: passa de {MaxSize} (uma página de textura). Reduza."));
        else if (!screenImage && side > WarnSize) r.Add(new(TextureRuleLevel.Aviso, "Tamanho", $"{w}×{h}: grande para um objeto ({TextureRules.VramBytes(w, h, bpp) / 1024} KB de VRAM). 128 basta para quase tudo."));
        else r.Add(new(TextureRuleLevel.Ok, "Tamanho", $"{w}×{h} ({VramBytes(w, h, bpp)} bytes de VRAM)."));
        if (!screenImage && (!IsPowerOfTwo(w) || !IsPowerOfTwo(h)))
        {
            r.Add(new(TextureRuleLevel.Aviso, "Tamanho", $"{w}×{h}: use lados em potência de 2 (8 a 256); a repetição da UV (janela de textura) só funciona assim."));
        }

        int max = bpp == 4 ? 16 : bpp == 8 ? 256 : 0;
        if (max > 0 && sourceColors > max)
        {
            r.Add(new(TextureRuleLevel.Aviso, "Qualidade", $"a imagem tem {sourceColors} cores e a paleta {max}: degradês viram faixas. " +
                (bpp == 4 ? "Use 8 bits ou simplifique as cores." : "Simplifique as cores.")));
        }
        return r;
    }

    /// <summary>Confere a UV própria da malha numa textura w×h.</summary>
    public static List<TextureRuleResult> CheckUv(SceneMesh m, int w, int h)
    {
        var r = new List<TextureRuleResult>();
        int withUv = 0, outside = 0, margin = 0, flat = 0;
        float mu = 0.5f / w, mv = 0.5f / h;
        foreach (MeshTriangle t in m.Triangles)
        {
            if (t.Uv is not { } uv) continue;
            withUv++;
            bool o = false, g = false;
            foreach (var p in new[] { uv.A, uv.B, uv.C })
            {
                if (p.X < 0 || p.Y < 0 || p.X > 1 || p.Y > 1) o = true;
                else if (p.X < mu - 1e-6f || p.Y < mv - 1e-6f || p.X > 1 - mu + 1e-6f || p.Y > 1 - mv + 1e-6f) g = true;
            }
            if (o) outside++;
            else if (g) margin++;
            float area = ((uv.B.X - uv.A.X) * (uv.C.Y - uv.A.Y) - (uv.C.X - uv.A.X) * (uv.B.Y - uv.A.Y)) * w * h;
            if (MathF.Abs(area) < 0.5f) flat++;
        }
        if (withUv == 0)
        {
            r.Add(new(TextureRuleLevel.Ok, "UV", "Sem UV própria: a textura é projetada pelo mundo (repetição em metros)."));
            return r;
        }
        if (withUv < m.Triangles.Count) r.Add(new(TextureRuleLevel.Aviso, "UV", $"{m.Triangles.Count - withUv} faces sem UV própria (ficam na projeção automática)."));
        if (outside > 0) r.Add(new(TextureRuleLevel.Erro, "UV", $"{outside} faces com UV fora da página (0..1 = bytes 0..255): o PS1 não repete além da página."));
        if (margin > 0) r.Add(new(TextureRuleLevel.Aviso, "UV", $"{margin} faces com UV na borda da textura: deixe meio texel de margem."));
        if (flat > 0) r.Add(new(TextureRuleLevel.Aviso, "UV", $"{flat} faces com UV sem área (a face toda pega um texel só)."));
        if (outside == 0 && margin == 0 && flat == 0) r.Add(new(TextureRuleLevel.Ok, "UV", $"{withUv} faces com UV dentro da página, com margem."));
        return r;
    }
}
