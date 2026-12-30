using System.Numerics;
using Ps1Engine.Core.Assets.Textures;
using SkiaSharp;

namespace Ps1Engine.Core.Producao.Editor;

/// <summary>O rosto do PS1 pronto: os triângulos do rosto (índices no corpo), a UV de cada um na célula 0 (texels) e a TIM.</summary>
public sealed record RostoResultado(int[] Triangulos, Vector2[][] Uv, string[] Expressoes, int Celula, byte[] Tim, int Largura, int Altura);

/// <summary>
/// O rosto do PS1 com textura (DT-233). No PS1 o personagem é de cor por triângulo; as expressões além da boca pedem a
/// troca da UV do rosto, como os jogos da época faziam: a frente da cabeça ganha uma textura pequena de 4 bits (16
/// cores) com uma <b>célula</b> de <see cref="Celula"/>×<see cref="Celula"/> texels por expressão, lado a lado. A célula
/// 0 é o rosto neutro e as outras, as expressões do editor (os alvos de morph): cada célula é o rosto visto de frente
/// com a expressão aplicada (a boca que abre mostra o fundo escuro da boca). Os triângulos do rosto apontam para a
/// célula 0; trocar de expressão no PS1 é somar <c>célula × k</c> ao U, sem mexer nos vértices nem gastar outra peça.
/// <para>O custo no PS1: a TIM (até 8 células: 256×32 em 4 bits = 4 KB na VRAM e 32 bytes de paleta) e os triângulos do
/// rosto desenhados com textura (o POLY_FT3, 4 bytes a mais por triângulo no pacote do quadro).</para>
/// </summary>
public static class RostoPs1
{
    /// <summary>O lado de cada célula (texels).</summary>
    public const int Celula = 32;

    /// <summary>O máximo de células (a neutra e 7 expressões): 256 texels de largura, uma página de textura de 4 bits.</summary>
    public const int MaxCelulas = 8;

    /// <summary>A cor do fundo da célula: o de dentro da boca (aparece onde a expressão afasta os triângulos).</summary>
    public static readonly Vector3 Fundo = new(0.28f, 0.09f, 0.09f);

    /// <summary>
    /// Os triângulos da frente da cabeça: os de <paramref name="cabeca"/> (os triângulos que o PS1 põe na peça da cabeça)
    /// virados para a frente (a normal com Z acima de 0,35) e na metade da frente.
    /// </summary>
    public static int[] TriangulosDoRosto(PersonagemEditavel p, IReadOnlyList<int> cabeca)
    {
        if (cabeca.Count == 0) return [];
        Vector3 centro = Vector3.Zero;
        foreach (int t in cabeca)
        {
            var (a, b, c) = p.Tris[t];
            centro += (p.Pos[a] + p.Pos[b] + p.Pos[c]) / 3;
        }
        centro /= cabeca.Count;
        var r = new List<int>();
        foreach (int t in cabeca)
        {
            var (a, b, c) = p.Tris[t];
            Vector3 n = Vector3.Cross(p.Pos[b] - p.Pos[a], p.Pos[c] - p.Pos[a]);
            if (n.LengthSquared() < 1e-14f) continue;
            n = Vector3.Normalize(n);
            Vector3 m = (p.Pos[a] + p.Pos[b] + p.Pos[c]) / 3;
            if (n.Z > 0.35f && m.Z > centro.Z) r.Add(t);
        }
        return [.. r];
    }

    /// <summary>
    /// Monta o rosto: a caixa da frente (quadrada, dos triângulos do rosto na pose neutra), a UV de cada triângulo na
    /// célula 0 e a TIM de 4 bits com as células (a neutra e as expressões, até <see cref="MaxCelulas"/>). Null = não há
    /// rosto (nenhum triângulo da frente).
    /// </summary>
    public static RostoResultado? Montar(PersonagemEditavel p, IReadOnlyList<int> cabeca) => Montar(p, cabeca, null);

    /// <summary>A célula do retrato (27/10): 64 texels de 8 bits (256 cores; 4 KB de VRAM).</summary>
    public const int CelulaRetrato = 64;

    /// <summary>
    /// O rosto com um retrato (27/10): a imagem do rosto (quadrada, do alto da testa ao queixo, de frente) enche a célula
    /// única (o rosto fica parado, sem expressões), em 8 bits; a UV é a mesma projeção de frente da caixa do rosto. Null
    /// <paramref name="retrato"/> = o rosto pintado pelas cores dos triângulos (o de sempre).
    /// </summary>
    public static RostoResultado? Montar(PersonagemEditavel p, IReadOnlyList<int> cabeca, byte[]? retrato)
    {
        int[] rosto = TriangulosDoRosto(p, cabeca);
        if (rosto.Length == 0) return null;
        // a caixa da frente (X e Y; quem olha o rosto de frente vê o -X à direita)
        float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
        foreach (int t in rosto)
            foreach (int v in Cantos(p, t))
            {
                x0 = MathF.Min(x0, p.Pos[v].X);
                x1 = MathF.Max(x1, p.Pos[v].X);
                y0 = MathF.Min(y0, p.Pos[v].Y);
                y1 = MathF.Max(y1, p.Pos[v].Y);
            }
        float lado = MathF.Max(x1 - x0, y1 - y0) * 1.02f, cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;
        if (retrato != null)
        {
            using SKBitmap? img = SKBitmap.Decode(retrato);
            if (img == null) throw new IaException("O retrato do rosto não abre.");
            const int cr = CelulaRetrato;
            using SKBitmap peq = img.Resize(new SKImageInfo(cr, cr), SKFilterQuality.High);
            var px8 = new RgbaColor[cr * cr];
            for (int y = 0; y < cr; y++)
                for (int x = 0; x < cr; x++)
                {
                    SKColor c = peq.GetPixel(x, y);
                    px8[y * cr + x] = new RgbaColor(Math.Max(c.Red, (byte)8), Math.Max(c.Green, (byte)8), Math.Max(c.Blue, (byte)8));
                }
            Vector2 TexelR(Vector3 q) => new(((cx - q.X) / lado + 0.5f) * (cr - 1) + 0.5f, ((cy - q.Y) / lado + 0.5f) * (cr - 1) + 0.5f);
            var uvR = rosto.Select(t => Cantos(p, t).Select(v => TexelR(p.Pos[v])).ToArray()).ToArray();
            return new RostoResultado(rosto, uvR, ["neutro"], cr, TimTextureCompiler.Compile(cr, cr, px8, TimBppMode.Bpp8), cr, cr);
        }
        Vector2 Texel(Vector3 q) => new(((cx - q.X) / lado + 0.5f) * (Celula - 1) + 0.5f, ((cy - q.Y) / lado + 0.5f) * (Celula - 1) + 0.5f);
        var exprs = new List<(string Nome, Vector3[]? Delta)> { ("neutro", null) };
        foreach (IaGlbMorph m in p.Expressoes)
            if (exprs.Count < MaxCelulas && m.Delta.Length == p.Pos.Count) exprs.Add((m.Nome, m.Delta));
        int w = Celula * exprs.Count;
        var px = new Vector3[w * Celula];
        for (int k = 0; k < exprs.Count; k++)
        {
            for (int y = 0; y < Celula; y++)
                for (int x = 0; x < Celula; x++) px[y * w + k * Celula + x] = Fundo;
            Vector3 P(int v) => exprs[k].Delta is { } d ? p.Pos[v] + d[v] : p.Pos[v];
            // de trás para a frente (o Z maior fica por cima)
            foreach (int t in rosto.OrderBy(t => Cantos(p, t).Sum(v => P(v).Z)))
            {
                int[] c = Cantos(p, t);
                Vector3 n = Vector3.Cross(P(c[1]) - P(c[0]), P(c[2]) - P(c[0]));
                float luz = n.LengthSquared() > 1e-14f ? 0.7f + 0.3f * MathF.Max(0, Vector3.Normalize(n).Z) : 0.7f;
                Vector3 cor = Vector3.Clamp(p.CorDoTri(t) * luz, Vector3.Zero, Vector3.One);
                Vector2 a = Texel(P(c[0])), b = Texel(P(c[1])), e = Texel(P(c[2]));
                PaletaFaixas.Rasterizar(a, b, e, Celula, (x, y) => px[y * w + k * Celula + x] = cor);
            }
        }
        var uv = rosto.Select(t => Cantos(p, t).Select(v => Texel(p.Pos[v])).ToArray()).ToArray();
        // a TIM de 4 bits (16 cores; o preto puro é o transparente do PS1, a cor mais escura fica acima dele)
        var rgba = px.Select(c =>
        {
            Vector3 q = Vector3.Clamp(c, new Vector3(8 / 255f), Vector3.One) * 255;
            return new RgbaColor((byte)q.X, (byte)q.Y, (byte)q.Z);
        }).ToArray();
        byte[] tim = TimTextureCompiler.Compile(w, Celula, rgba, TimBppMode.Bpp4);
        return new RostoResultado(rosto, uv, [.. exprs.Select(e => e.Nome)], Celula, tim, w, Celula);
    }

    private static int[] Cantos(PersonagemEditavel p, int t) => [p.Tris[t].A, p.Tris[t].B, p.Tris[t].C];

    /// <summary>O nome curto da textura do rosto na biblioteca (<c>tex_ro??.tim</c>: o nome do CD, de 8 letras, fica único).</summary>
    public static string NomeTextura(string personagem)
    {
        uint h = 2166136261;
        foreach (char ch in personagem) h = (h ^ ch) * 16777619;
        return $"ro{h & 0xFF:x2}";
    }

    /// <summary>A soma das palavras de 16 bits dos pixels da TIM (o ROSTOTEST do PS1 lê a VRAM e confere).</summary>
    public static uint SomaPixels(byte[] tim)
    {
        if (tim.Length < 8 || BitConverter.ToUInt32(tim, 0) != TimTextureCompiler.TimMagic) return 0;
        uint flag = BitConverter.ToUInt32(tim, 4);
        int pos = 8;
        if ((flag & 8) != 0) pos += (int)BitConverter.ToUInt32(tim, pos);
        uint len = BitConverter.ToUInt32(tim, pos);
        uint soma = 0;
        for (int i = pos + 12; i + 1 < pos + len && i + 1 < tim.Length; i += 2) soma += BitConverter.ToUInt16(tim, i);
        return soma;
    }
}
