using System.Numerics;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Core.Sprites;

/// <summary>
/// O sprite de um modelo 3D sem o Blender (22/10, "tudo dentro da engine"): o mesmo resultado do
/// <c>tools/sprites/render3d_blender.py</c>, desenhado aqui. O .glb com esqueleto é lido pelo <see cref="Ps2Personagem"/> (as
/// animações já amostradas em quadros, os ossos com o skin de até 4 por vértice), e cada quadro é desenhado com câmera
/// ortográfica, como o script: a caixa de todas as poses de todas as animações dá o centro e o tamanho (a mesma escala em
/// todos os quadros), a câmera fica na elevação pedida e gira em volta do personagem (0 = de frente, 90 = à esquerda dele),
/// a luz é a de estúdio (uma luz suave pela normal) e o fundo é transparente. Os PNG saem com os nomes que o
/// <see cref="SpriteRender3d.Montar"/> lê (<c>&lt;anim&gt;__&lt;k&gt;__&lt;quadro&gt;.png</c>), que monta os sprites do projeto.
/// </summary>
public static class SpriteDesenho3d
{
    /// <summary>Gera os sprites do modelo no projeto (o mesmo que o <see cref="SpriteRender3d.Gerar"/>, sem o Blender).</summary>
    public static List<Render3dSprite> Gerar(string glb, string projectDir, string nome, Render3dOpcoes o, Action<string>? log = null)
    {
        if (!File.Exists(glb)) throw new ArgumentException($"o modelo não existe: {glb}");
        if (!Directory.Exists(projectDir)) throw new ArgumentException($"a pasta do projeto não existe: {projectDir}");
        if (o.Quadros is < 1 or > 32) throw new ArgumentException($"{o.Quadros} quadros não vale (de 1 a 32)");
        if (o.Largura is < 4 or > 256 || o.Altura is < 4 or > 256) throw new ArgumentException($"o quadro {o.Largura}x{o.Altura} não vale (de 4 a 256)");
        string tmp = Path.Combine(Path.GetTempPath(), "ps1_desenho3d_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmp);
        try
        {
            double escala = DesenharPngs(glb, tmp, o, log);
            return SpriteRender3d.Montar(tmp, projectDir, nome, o, escala);
        }
        finally
        {
            try
            {
                Directory.Delete(tmp, true);
            }
            catch (IOException)
            {
                // pasta temporária
            }
            catch (UnauthorizedAccessException)
            {
                // pasta temporária
            }
        }
    }

    /// <summary>
    /// Desenha os PNG de todas as animações e direções em <paramref name="pasta"/> (no tamanho do quadro ×
    /// <see cref="SpriteRender3d.Super"/>) e devolve o lado maior do quadro em metros (a altura do sprite no jogo).
    /// </summary>
    public static double DesenharPngs(string glb, string pasta, Render3dOpcoes o, Action<string>? log = null)
    {
        var problemas = new List<string>();
        Ps2PersonagemDados p = Ps2Personagem.Ler(glb, problemas) ?? throw new InvalidDataException("o modelo não abre: " + string.Join("; ", problemas));
        // as animações pedidas (ou todas); sem nenhuma, a pose de ligação
        var clipes = p.Clipes.Where(c => o.Anims == null || o.Anims.Count == 0 || o.Anims.Contains(c.Nome)).ToList();
        if (o.Anims is { Count: > 0 } && clipes.Count == 0)
            throw new ArgumentException($"o modelo não tem as animações {string.Join(", ", o.Anims)} (tem: {string.Join(", ", p.Clipes.Select(c => c.Nome))})");
        var poses = new List<(string Anim, int Quadro, Vector3[] Pos)>();
        Matrix4x4 virar = Matrix4x4.CreateRotationY(o.Virar * MathF.PI / 180f);
        if (clipes.Count == 0)
        {
            var id = Enumerable.Repeat(Matrix4x4.Identity, Math.Max(1, p.NOssos)).ToArray();
            poses.Add(("parado", 0, Skin(p, id, virar)));
        }
        foreach (Ps2PersClipe c in clipes)
        {
            int n = Math.Max(1, c.Quadros.Count);
            for (int i = 0; i < o.Quadros; i++)
            {
                Matrix4x4[] ossos = c.Quadros.Count == 0 ? [.. Enumerable.Repeat(Matrix4x4.Identity, Math.Max(1, p.NOssos))]
                    : c.Quadros[Math.Min(n - 1, i * n / o.Quadros)];
                poses.Add((NomeArquivo(c.Nome), i, Skin(p, ossos, virar)));
            }
        }
        // a caixa de todas as poses (a mesma escala e o mesmo eixo em todos os quadros), como o script do Blender
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        foreach (var (_, _, pos) in poses)
        {
            foreach (Vector3 v in pos)
            {
                lo = Vector3.Min(lo, v);
                hi = Vector3.Max(hi, v);
            }
        }
        Vector3 centro = (lo + hi) / 2;
        float r = 1e-4f;
        foreach (var (_, _, pos) in poses)
            foreach (Vector3 v in pos) r = MathF.Max(r, MathF.Sqrt((v.X - centro.X) * (v.X - centro.X) + (v.Z - centro.Z) * (v.Z - centro.Z)));
        float alt = hi.Y - lo.Y, e = o.Elevacao * MathF.PI / 180f;
        int w = o.Largura * SpriteRender3d.Super, h = o.Altura * SpriteRender3d.Super;
        float meiaL = r, meiaA = (alt * MathF.Cos(e) + 2 * r * MathF.Sin(e)) / 2;
        float escala = w >= h ? MathF.Max(2 * meiaL, 2 * meiaA * w / h) : MathF.Max(2 * meiaA, 2 * meiaL * h / w);
        escala *= 1.04f;
        log?.Invoke($"DESENHO3D ESCALA {escala:0.000} m, {poses.Count} pose(s), {p.Pos.Count / 3} triângulos");
        int[]? tex = p.Textura != null && p.St != null ? p.Textura.Argb() : null;
        int texLado = p.Textura?.Lado ?? 0;
        List<(string Nome, float Angulo)> dirs = SpriteRender3d.Direcoes(o.Direcoes);
        Directory.CreateDirectory(pasta);
        var px = new int[w * h];
        var z = new float[w * h];
        for (int k = 0; k < dirs.Count; k++)
        {
            float a = dirs[k].Angulo * MathF.PI / 180f;
            // a câmera: de frente (+Z do glTF) em 0 graus, à esquerda do personagem (+X) em 90, na elevação e
            Vector3 olho = new(MathF.Cos(e) * MathF.Sin(a), MathF.Sin(e), MathF.Cos(e) * MathF.Cos(a));
            Vector3 frente = -olho; // para onde a câmera olha
            Vector3 direita = Vector3.Normalize(Vector3.Cross(frente, Vector3.UnitY));
            Vector3 cima = Vector3.Cross(direita, frente);
            float pxPorM = Math.Max(w, h) / escala;
            foreach (var (anim, q, pos) in poses)
            {
                Array.Clear(px);
                Array.Fill(z, float.MaxValue);
                Desenhar(p, pos, tex, texLado, centro, direita, cima, frente, pxPorM, w, h, px, z);
                var im = new ImagemRgba(w, h, [.. px.Select(c => new RgbaColor((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)((uint)c >> 24)))]);
                im.GravarPng(Path.Combine(pasta, $"{anim}__{k}__{q:000}.png"));
            }
        }
        return escala;
    }

    /// <summary>O nome da animação no nome do arquivo (o "__" separa os campos que o Montar lê).</summary>
    private static string NomeArquivo(string anim)
    {
        string s = new([.. anim.Select(c => char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '_')]);
        while (s.Contains("__", StringComparison.Ordinal)) s = s.Replace("__", "_", StringComparison.Ordinal);
        s = s.Trim('_');
        return s.Length == 0 ? "anim" : s;
    }

    /// <summary>As posições dos vértices na pose (o skin de até 4 ossos, os pesos em 255 avos) e o giro "virar".</summary>
    private static Vector3[] Skin(Ps2PersonagemDados p, Matrix4x4[] ossos, Matrix4x4 virar)
    {
        var r = new Vector3[p.Pos.Count];
        for (int v = 0; v < r.Length; v++)
        {
            Vector3 s = Vector3.Zero;
            int soma = 0;
            for (int i = 0; i < 4; i++)
            {
                int peso = p.Pesos[v][i];
                if (peso == 0) continue;
                int o = p.Ossos[v][i];
                if (o >= ossos.Length) continue;
                s += Vector3.Transform(p.Pos[v], ossos[o]) * (peso / 255f);
                soma += peso;
            }
            r[v] = Vector3.Transform(soma == 0 ? p.Pos[v] : s, virar);
        }
        return r;
    }

    /// <summary>Os triângulos (vértices soltos, de 3 em 3) com z-buffer, a cor do vértice e a textura (o GS modula).</summary>
    private static void Desenhar(Ps2PersonagemDados p, Vector3[] pos, int[]? tex, int texLado, Vector3 centro, Vector3 direita, Vector3 cima,
        Vector3 frente, float pxPorM, int w, int h, int[] px, float[] z)
    {
        Vector3 luz = Vector3.Normalize(new Vector3(0.35f, 0.8f, 0.5f));
        Span<Vector3> tela = stackalloc Vector3[3];
        for (int t = 0; t + 2 < pos.Length; t += 3)
        {
            for (int j = 0; j < 3; j++)
            {
                Vector3 d = pos[t + j] - centro;
                tela[j] = new Vector3(w / 2f + Vector3.Dot(d, direita) * pxPorM, h / 2f - Vector3.Dot(d, cima) * pxPorM, Vector3.Dot(d, frente));
            }
            Vector3 n = Vector3.Cross(pos[t + 1] - pos[t], pos[t + 2] - pos[t]);
            float l = n.LengthSquared() > 1e-14f ? 0.62f + 0.38f * MathF.Abs(Vector3.Dot(Vector3.Normalize(n), luz)) : 1f;
            float area = (tela[1].X - tela[0].X) * (tela[2].Y - tela[0].Y) - (tela[1].Y - tela[0].Y) * (tela[2].X - tela[0].X);
            if (MathF.Abs(area) < 1e-6f) continue;
            int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(tela[0].X, MathF.Min(tela[1].X, tela[2].X))));
            int x1 = Math.Min(w - 1, (int)MathF.Ceiling(MathF.Max(tela[0].X, MathF.Max(tela[1].X, tela[2].X))));
            int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(tela[0].Y, MathF.Min(tela[1].Y, tela[2].Y))));
            int y1 = Math.Min(h - 1, (int)MathF.Ceiling(MathF.Max(tela[0].Y, MathF.Max(tela[1].Y, tela[2].Y))));
            Vector2 s0 = p.St?[t] ?? default, s1 = p.St?[t + 1] ?? default, s2 = p.St?[t + 2] ?? default;
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float cx = x + 0.5f, cy = y + 0.5f;
                    float b0 = ((tela[1].X - cx) * (tela[2].Y - cy) - (tela[1].Y - cy) * (tela[2].X - cx)) / area;
                    float b1 = ((tela[2].X - cx) * (tela[0].Y - cy) - (tela[2].Y - cy) * (tela[0].X - cx)) / area;
                    float b2 = 1 - b0 - b1;
                    if (b0 < 0 || b1 < 0 || b2 < 0) continue;
                    float zz = b0 * tela[0].Z + b1 * tela[1].Z + b2 * tela[2].Z;
                    int i = y * w + x;
                    if (zz >= z[i]) continue;
                    z[i] = zz;
                    Vector3 cor = (p.Cor[t] * b0 + p.Cor[t + 1] * b1 + p.Cor[t + 2] * b2) * l;
                    if (tex != null && texLado > 0)
                    {
                        float u = s0.X * b0 + s1.X * b1 + s2.X * b2, v = s0.Y * b0 + s1.Y * b1 + s2.Y * b2;
                        int c = tex[Math.Clamp((int)(v * texLado), 0, texLado - 1) * texLado + Math.Clamp((int)(u * texLado), 0, texLado - 1)];
                        cor = new Vector3(((c >> 16) & 255) / 255f * cor.X, ((c >> 8) & 255) / 255f * cor.Y, (c & 255) / 255f * cor.Z);
                    }
                    px[i] = unchecked((int)0xFF000000) | ((int)(Math.Clamp(cor.X, 0, 1) * 255) << 16) | ((int)(Math.Clamp(cor.Y, 0, 1) * 255) << 8)
                        | (int)(Math.Clamp(cor.Z, 0, 1) * 255);
                }
            }
        }
    }
}
