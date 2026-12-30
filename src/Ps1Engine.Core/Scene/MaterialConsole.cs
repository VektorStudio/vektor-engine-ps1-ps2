using System.Globalization;
using Ps1Engine.Core.Textures;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// O painel "Material do console" (item 7 das ferramentas estilo Blender, 04/11/2026): o equivalente à aba Shading do
/// Blender, mas só com o que o console faz. O PS1 não tem shader: o material de um objeto é a textura (4 ou 8 bits com
/// paleta), a cor por face, a mistura da GPU, o decalque assado e a 2ª passada do reflexo. O PS2 desta engine desenha
/// o modelo com a textura do objeto convertida para o GS (8 ou 4 bits com paleta), sem recorte pelo alfa. Esta classe faz a conta do
/// custo de cada escolha, para o painel mostrar o preço antes de pôr no jogo.
/// </summary>
public static class MaterialConsole
{
    /// <summary>
    /// Os bytes de VRAM de uma textura do PS1: os pixels (4 bits = meio byte, 8 bits = 1 byte) mais a paleta (CLUT) de
    /// 16 ou 256 cores de 16 bits.
    /// </summary>
    public static int VramPs1(int largura, int altura, int bpp) => bpp switch
    {
        4 => largura * altura / 2 + 16 * 2,
        8 => largura * altura + 256 * 2,
        _ => largura * altura * 2,
    };

    /// <summary>Quantas vezes a GPU desenha os triângulos do objeto: 1, ou 2 com o reflexo (só nas entidades).</summary>
    public static int PassadasPs1(SceneObject o) => o.Kind == ObjectKind.Entity && o.Reflexo > 0 ? 2 : 1;

    /// <summary>As linhas do resumo do material de um objeto do PS1 (a textura é a da biblioteca, ou null).</summary>
    public static List<string> ResumoPs1(SceneObject o, TextureEntry? textura)
    {
        CultureInfo ci = CultureInfo.InvariantCulture;
        var l = new List<string>();
        int tris = o.Mesh.Triangles.Count;
        if (o.Texture == null)
        {
            l.Add("Textura: nenhuma (a cor de cada face, sem VRAM de textura).");
        }
        else if (textura == null || textura.Width == 0)
        {
            l.Add($"Textura: '{o.Texture.Name}' não está na biblioteca: o build vai acusar.");
        }
        else
        {
            int vram = VramPs1(textura.Width, textura.Height, textura.Bpp);
            l.Add(string.Create(ci, $"Textura: {textura.Name} {textura.Width}×{textura.Height}, {textura.Bpp} bits ({(textura.Bpp == 4 ? 16 : 256)} cores): {vram} bytes de VRAM com a paleta."));
            l.Add(string.Create(ci, $"Repete a cada {o.Texture.TileMeters:0.##} m; cada repetição vira 2 triângulos no PS1."));
            if (textura.Argb.Any(c => (c >>> 24) == 0)) l.Add("A paleta tem a cor transparente: o recorte (a cor 0 não pinta).");
            if (o.Texture.Variante > 0) l.Add($"Variante de paleta {o.Texture.Variante}: só mais uma linha de paleta na VRAM.");
            if (o.Texture.Faixa > 0) l.Add($"Faixa de acabamento {o.Texture.Faixa} da textura.");
        }
        int m = Math.Clamp((int)o.Mistura, 0, SceneObject.MisturaNomes.Length - 1);
        l.Add(m == 0 ? "Mistura: opaco." : $"Mistura: {SceneObject.MisturaNomes[m]}. A GPU lê o fundo de cada pixel: custa mais tempo de desenho.");
        if (o.Decalque > 0)
        {
            int d = Math.Clamp((int)o.Decalque, 0, SceneObject.DecalqueNomes.Length - 1);
            l.Add($"Decalque: {SceneObject.DecalqueNomes[d]}. Não vira geometria: o build assa a mancha na parede.");
        }
        int passadas = PassadasPs1(o);
        if (o.Reflexo > 0 && o.Kind != ObjectKind.Entity) l.Add("Reflexo: só vale nas entidades (este objeto não é entidade).");
        else if (passadas == 2) l.Add(string.Create(ci, $"Reflexo de metal {o.Reflexo * 100:0}%: uma 2ª passada com os mesmos triângulos."));
        l.Add(o.Decalque > 0 ? "Triângulos: a placa do decalque não vai para o jogo." : $"Triângulos desenhados: {tris * passadas} ({tris} da malha × {passadas} passada{(passadas > 1 ? "s" : "")}).");
        return l;
    }

    /// <summary>
    /// As linhas do resumo do material de um modelo do PS2, pela conversão que o build faz
    /// (<see cref="Ps2.Ps2Projeto.TexturaDoObjeto"/>): o lado e os bits da textura no GS, as cores da paleta, os bytes de
    /// VRAM (<see cref="Ps2.Ps2Projeto.Ps2Textura.BytesVram"/>) e os triângulos. <paramref name="transparentes"/> = os
    /// pixels do PNG com alfa abaixo de 64: a conversão da textura de objeto põe o alfa de todos no 1,0 do GS, então
    /// eles não recortam: saem com a cor que têm.
    /// </summary>
    public static List<string> ResumoPs2(Ps2.Ps2Projeto.Ps2Textura? textura, int transparentes, int faces)
    {
        var l = new List<string>();
        if (textura == null)
        {
            l.Add("Textura: nenhuma (o modelo sai com a cor dos vértices).");
        }
        else
        {
            int cores = textura.Argb().Distinct().Count();
            bool temRecorte = textura.Clut.Any(c => (c >> 24) < 0x40);
            bool temMistura = !temRecorte && textura.Clut.Any(c => (c >> 24) < 0x80);
            l.Add($"Textura no GS: {textura.Lado}×{textura.Lado}, {textura.Bits} bits, {cores} cores usadas: {textura.BytesVram} bytes de VRAM.");
            l.Add(transparentes == 0
                ? "Sem pixels transparentes no PNG."
                : temRecorte
                    ? $"✓ Recorte por alfa ativo no GS (ATST=GREATER, AREF=0x40): {transparentes} pixels transparentes viram recorte limpo."
                    : temMistura
                        ? $"✓ Mistura alfa ativa no GS: {transparentes} pixels translúcidos."
                        : $"⚠ {transparentes} pixels transparentes no PNG, mas o objeto está marcado como opaco.");
        }
        l.Add($"Triângulos: {faces}.");
        return l;
    }
}
