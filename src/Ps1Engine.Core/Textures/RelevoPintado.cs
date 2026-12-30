using Ps1Engine.Core.Assets.Textures;

namespace Ps1Engine.Core.Textures;

/// <summary>
/// B6 (26/10): o relevo pintado. Os jogos de PS1 (Vagrant Story, Silent Hill) pintavam a luz e a sombra do relevo dentro
/// da própria textura: a pedra tem o lado de cima claro e o de baixo escuro, a junta do tijolo é funda. A foto da IA vem
/// "chapada"; aqui o claro do desenho vira alto (a altura pelo brilho, suavizada), a inclinação dá a normal e a luz de
/// cima à esquerda (a mesma de quem olha a parede) clareia um lado e escurece o outro. Repete sem emenda (a vizinhança
/// dá a volta na borda), como a textura que repete na parede.
/// </summary>
public static class RelevoPintado
{
    /// <summary>
    /// A imagem com o relevo pintado. <paramref name="forca"/> de 0 (nada) a 1 (forte; 0,3 a 0,5 é o comum);
    /// <paramref name="profundidade"/> = quantas vezes a inclinação do brilho vira inclinação da superfície. O transparente fica.
    /// </summary>
    public static RgbaColor[] Aplicar(RgbaColor[] px, int w, int h, float forca, float profundidade = 4f)
    {
        if (forca <= 0) return px;
        // a altura: o brilho, suavizado 3x3 (o ruído do pixel não vira relevo)
        var lum = new float[w * h];
        for (int i = 0; i < lum.Length; i++) lum[i] = (0.30f * px[i].R + 0.59f * px[i].G + 0.11f * px[i].B) / 255f;
        float At(float[] a, int x, int y) => a[((y % h + h) % h) * w + (x % w + w) % w];
        var alt = new float[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float s = 0;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++) s += At(lum, x + dx, y + dy);
                alt[y * w + x] = s / 9f;
            }
        // a luz de cima à esquerda, um pouco de frente
        float lx = -0.45f, ly = -0.55f, lz = 0.70f, ll = MathF.Sqrt(lx * lx + ly * ly + lz * lz);
        lx /= ll; ly /= ll; lz /= ll;
        var r = new RgbaColor[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                RgbaColor c = px[y * w + x];
                if (c.A < 128) { r[y * w + x] = c; continue; }
                float gx = (At(alt, x + 1, y) - At(alt, x - 1, y)) * 0.5f * profundidade;
                float gy = (At(alt, x, y + 1) - At(alt, x, y - 1)) * 0.5f * profundidade;
                float nx = -gx, ny = -gy, nz = 1f, nl = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
                float d = (nx * lx + ny * ly + nz * lz) / nl;  // 1 de frente para a luz, menos no lado contrário
                float k = 1f + forca * (d - lz) * 2.2f;         // a superfície plana não muda (d = lz)
                k = Math.Clamp(k, 0.35f, 1.65f);
                static byte B(float v) => (byte)Math.Clamp((int)MathF.Round(v), 0, 255);
                r[y * w + x] = new RgbaColor(B(c.R * k), B(c.G * k), B(c.B * k), c.A);
            }
        return r;
    }

    /// <summary>
    /// Aplica numa textura da biblioteca a partir do original (guardado em originais/ na primeira vez: aplicar de novo
    /// não acumula) e regrava com os mesmos bits por pixel e as variantes de paleta dela. Devolve a linha do relatório.
    /// </summary>
    public static string AplicarNaTextura(string projectDir, string nome, float forca)
    {
        string atual = TextureLibrary.PathFor(projectDir, nome);
        if (!File.Exists(atual)) throw new ArgumentException($"A textura {nome} não existe ({atual}).");
        string orig = Path.Combine(PaletaDaSala.PastaOriginais(projectDir), Path.GetFileName(atual));
        Directory.CreateDirectory(Path.GetDirectoryName(orig)!);
        if (!File.Exists(orig)) File.Copy(atual, orig);
        var (w, h, bpp, argb) = TextureLibrary.Decode(File.ReadAllBytes(orig));
        RgbaColor[] px = argb.Select(c => c == 0 ? new RgbaColor(0, 0, 0, 0) : new RgbaColor((byte)(c >> 16), (byte)(c >> 8), (byte)c)).ToArray();
        TextureLibrary.Save(projectDir, nome, w, h, Aplicar(px, w, h, forca), eightBit: bpp == 8);
        if (VariantesDePaleta.Ler(projectDir).TryGetValue(nome, out var vs) && vs.Count > 0) VariantesDePaleta.AplicarNaTextura(projectDir, nome, vs);
        return $"  {nome}: relevo pintado (força {forca:0.##})";
    }
}
