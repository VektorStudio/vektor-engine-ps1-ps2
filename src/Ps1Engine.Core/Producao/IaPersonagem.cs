using System.Numerics;
using Ps1Engine.Core.Scene;
using SkiaSharp;

namespace Ps1Engine.Core.Producao;

/// <summary>
/// Personagem e monstro da Produção IA, com animações: a malha que a IA de modelagem faz é uma peça só (não dá para
/// animar), então o corpo vem de um personagem pronto (<see cref="CharacterPresets"/>: peças rígidas com todas as
/// animações, inclusive "pular"), levado para a altura pedida, e as cores vêm da imagem que a IA gerou: cada peça pega
/// a cor média da imagem na altura e no lado em que ela fica no corpo (o rosto, a roupa, as pernas). Os detalhes
/// pequenos de cada peça (olhos, botas, mãos) ficam com a cor do modelo.
/// </summary>
public static class IaPersonagem
{
    /// <summary>A altura do personagem pronto parado (do pé ao ponto mais alto), em metros.</summary>
    public static float Altura(IReadOnlyList<SceneObject> objs)
    {
        SceneObject root = objs[0];
        float min = 0, max = 0;
        foreach (var (part, model) in CharacterRig.ModelSpace(objs, root, null, 0))
        {
            foreach (Vector3 p in part.Mesh.Positions)
            {
                float y = Vector3.Transform(p, model).Y;
                min = MathF.Min(min, y);
                max = MathF.Max(max, y);
            }
        }
        return max - min;
    }

    /// <summary>
    /// Leva o personagem para <paramref name="alturaMetros"/>: as malhas, as juntas e as posições de todas as chaves de
    /// animação na mesma escala (as rotações não mudam). Os pés continuam em Y = 0.
    /// </summary>
    public static void Escalar(List<SceneObject> objs, float alturaMetros)
    {
        float h = Altura(objs);
        if (h <= 1e-4f) return;
        float k = alturaMetros / h;
        SceneObject root = objs[0];
        foreach (SceneObject p in objs.Skip(1))
        {
            p.Position *= k;
            for (int i = 0; i < p.Mesh.Positions.Count; i++) p.Mesh.Positions[i] *= k;
        }
        if (root.Clips == null) return;
        root.Clips = [.. root.Clips.Select(c => new AnimationClip(c.Name, c.FrameCount, c.Loop,
            c.Tracks.ToDictionary(t => t.Key, t => (IReadOnlyList<Keyframe>)[.. t.Value.Select(kf => kf with { Position = kf.Position * k })], StringComparer.Ordinal)))];
    }

    /// <summary>
    /// Pinta as peças com as cores da imagem (o personagem de frente, em fundo branco): a imagem é cortada no contorno do
    /// personagem e cada peça pega a cor média da janela da imagem que corresponde ao centro dela (altura e lado; de
    /// frente, a esquerda do personagem fica à direita da imagem). Só a primeira caixa de cada peça (12 triângulos: o
    /// corpo da peça) muda; os detalhes ficam.
    /// </summary>
    public static int Pintar(List<SceneObject> objs, byte[] imagem)
    {
        using SKCodec? codec = SKCodec.Create(new SKMemoryStream(imagem));
        using SKBitmap bmp = (codec == null ? null : SKBitmap.Decode(codec)) ?? throw new InvalidDataException("A imagem do personagem não abre.");
        static bool Fundo(SKColor c) => c.Red > 225 && c.Green > 225 && c.Blue > 225;
        int x0 = bmp.Width, y0 = bmp.Height, x1 = -1, y1 = -1;
        for (int y = 0; y < bmp.Height; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                if (Fundo(bmp.GetPixel(x, y))) continue;
                x0 = Math.Min(x0, x);
                x1 = Math.Max(x1, x);
                y0 = Math.Min(y0, y);
                y1 = Math.Max(y1, y);
            }
        }
        if (x1 < x0 || y1 < y0) return 0; // imagem toda branca: fica com as cores do modelo
        SceneObject root = objs[0];
        var parts = CharacterRig.ModelSpace(objs, root, null, 0).Where(x => x.Part.Mesh.Triangles.Count > 0).ToList();
        Vector3 Center(SceneObject p, Matrix4x4 m) => p.Mesh.Positions.Take(8).Aggregate(Vector3.Zero, (a, v) => a + Vector3.Transform(v, m)) / Math.Min(8, p.Mesh.Positions.Count);
        var centers = parts.Select(x => Center(x.Part, x.Model)).ToList();
        float minY = centers.Min(c => c.Y), maxY = centers.Max(c => c.Y), minX = centers.Min(c => c.X), maxX = centers.Max(c => c.X);
        int painted = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            float fy = maxY - minY < 1e-4f ? 0.5f : (centers[i].Y - minY) / (maxY - minY);  // 0 = em cima (Y para baixo)
            float fx = maxX - minX < 1e-4f ? 0.5f : 1f - (centers[i].X - minX) / (maxX - minX); // espelho: personagem de frente
            int cy = y0 + (int)(fy * (y1 - y0)), cx = x0 + (int)(fx * (x1 - x0));
            int ry = Math.Max(2, (y1 - y0) / 25), rx = Math.Max(2, (x1 - x0) / 12);
            long r = 0, g = 0, b = 0, n = 0;
            for (int y = Math.Max(0, cy - ry); y <= Math.Min(bmp.Height - 1, cy + ry); y++)
            {
                for (int x = Math.Max(0, cx - rx); x <= Math.Min(bmp.Width - 1, cx + rx); x++)
                {
                    SKColor c = bmp.GetPixel(x, y);
                    if (Fundo(c)) continue;
                    r += c.Red;
                    g += c.Green;
                    b += c.Blue;
                    n++;
                }
            }
            if (n == 0) continue;
            SceneMesh mesh = parts[i].Part.Mesh;
            for (int t = 0; t < Math.Min(12, mesh.Triangles.Count); t++)
            {
                mesh.Triangles[t] = mesh.Triangles[t] with { R = (byte)(r / n), G = (byte)(g / n), B = (byte)(b / n) };
            }
            painted++;
        }
        return painted;
    }

    /// <summary>O personagem da esteira: o pronto, na altura pedida, pintado pela imagem; o nome da raiz é o do objeto.</summary>
    public static List<SceneObject> Criar(string esqueleto, string nome, float alturaMetros, byte[]? imagem)
    {
        List<SceneObject> objs = CharacterPresets.Create(esqueleto, Vector3.Zero);
        Escalar(objs, alturaMetros);
        if (imagem != null) Pintar(objs, imagem);
        objs[0].Name = nome;
        return objs;
    }

    /// <summary>
    /// Arma para a mão: a malha deitada vira de pé ao longo de +Y (o eixo do antebraço do personagem pronto), com o cabo
    /// em Y ≈ 0 (a mão) e centrada em X/Z. É a orientação da peça "Arma" do Soldado.
    /// </summary>
    public static SceneMesh ArmaNaMao(SceneMesh m)
    {
        var (min, max) = m.Bounds();
        Vector3 ext = max - min;
        int axis = ext.X >= ext.Y && ext.X >= ext.Z ? 0 : ext.Z >= ext.Y ? 2 : 1;
        var r = m.Clone();
        Vector3 c = (min + max) / 2;
        for (int i = 0; i < r.Positions.Count; i++)
        {
            Vector3 p = r.Positions[i] - c;
            // o maior lado vai para Y (girar troca dois eixos e inverte um, para manter a volta dos triângulos)
            r.Positions[i] = axis switch
            {
                0 => new Vector3(-p.Y, p.X, p.Z),
                2 => new Vector3(p.X, p.Z, -p.Y),
                _ => p,
            };
        }
        var (nmin, _) = r.Bounds();
        float lift = nmin.Y + 0.03f; // o cabo um pouco para dentro da mão
        for (int i = 0; i < r.Positions.Count; i++) r.Positions[i] -= new Vector3(0, lift, 0);
        return r;
    }
}
