using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Ps1Engine.Core.Producao.Editor;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using SkiaSharp;

namespace Ps1Engine.Core.Producao;

/// <summary>O personagem por IA pronto: o .glb, a prévia (eixos do PS1), a textura e os números para a ficha.</summary>
public sealed record IaHumanoResultado(byte[] Glb, SceneMesh Previa, byte[]? TexturaPng, int Triangulos, int TriangulosComTextura,
    int Ossos, IReadOnlyList<string> Animacoes, string Ajuste);

/// <summary>
/// O personagem por IA antes do .glb (item 53): a malha no espaço do jogo de PS2 (Y para cima, a frente em +Z), os
/// triângulos, o S,T dos 3 cantos de cada um (null = sem textura), a cor de cada vértice, a textura PNG, o rig do console e
/// os alvos de morph (as expressões, 53e).
/// </summary>
public sealed record IaHumanoBase(string Nome, string Esqueleto, List<Vector3> Pos, List<(int, int, int)> Tris, Vector2[]?[] St,
    Vector3[] CorV, byte[]? TexturaPng, IaRigResultado Rig, IReadOnlyList<IaGlbMorph>? Morphs = null, IaGlbPaleta? Paleta = null);

/// <summary>
/// O personagem por IA do PS2 (a etapa "personagem humano por IA" da Produção IA): a malha que a IA de modelagem fez da
/// vista de frente vira um personagem animado do jogo, com código próprio:
/// <list type="number">
/// <item>a malha vai para o espaço do jogo (Y para cima, a frente em +Z), de pé no chão, na altura pedida;</item>
/// <item>é reduzida para o limite do PS2 (~4.500 triângulos, <see cref="Otimizacao.Reduzir"/>, a redução por quádricas),
/// com a cor de cada vértice vinda do vértice mais perto da malha original;</item>
/// <item>a textura de 256×256 (8 bits no jogo) é a própria vista de frente da IA de imagem: os triângulos virados para a
/// frente e que a câmera da frente enxerga (um zbuffer próprio) pegam o S,T da imagem; os outros (lados e costas) ficam
/// com a cor dos vértices. Com o Stable Fast 3D, vale o UV e a textura assada dele;</item>
/// <item>o rig (<see cref="IaRig"/>): o esqueleto do personagem pronto ajustado à malha, os pesos (até 2 ossos) e as
/// animações dele;</item>
/// <item>sai o .glb (<see cref="IaGlb"/>) que o jogador (<see cref="Ps2Personagem"/>) e os atores (<c>atores.json</c>) leem.</item>
/// </list>
/// </summary>
public static class IaHumano
{
    /// <summary>O limite de triângulos do personagem no PS2 (o PERS_MAX_VERTS do personagem.h dividido por 3).</summary>
    public const int MaxTriangulos = Ps2Personagem.MaxVerts / 3;

    /// <summary>
    /// O limite de triângulos de um ator (inimigo ou NPC). Cada ator vai no programa (as tabelas) e é copiado na RAM ao
    /// iniciar (~80 bytes por vértice); com 3 atores de 4.500 triângulos e o jogador, os dois pacotes do quadro (~5 MB cada)
    /// não couberam na RAM do jogo de teste do console (medido no PCSX2). Com 2.000 por ator sobra.
    /// </summary>
    public const int MaxTriangulosAtor = 2000;

    public const string ArquivoGlbAtor = "ator.glb";

    /// <summary>
    /// O lado da textura de um ator (128: um quarto da VRAM da de 256). Num jogo com a tela de 16 bits o quadro dos vídeos
    /// vai para a VRAM livre do fim (1,15 MB contínuos); com o jogador e 3 atores em 256 o vídeo do Farol pelo disco não
    /// achou esse espaço e não tocou (medido no gate ps2).
    /// </summary>
    public const int LadoTexturaAtor = 128;

    /// <summary>O lado da textura do personagem (256: o maior do GS em 8 bits que o personagem usa).</summary>
    public const int LadoTextura = 256;

    /// <summary>A grade do marching cubes do TripoSR para o personagem (mais detalhe que os objetos: a redução vem depois).</summary>
    public const int ResolucaoModelagem = 256;

    public const string ArquivoGlb = "personagem.glb";
    public const string ArquivoTextura = "textura_personagem.png";

    /// <summary>Os de 4 patas e os que voam ficam melhores na IA de modelagem vistos de lado (o corpo comprido aparece). A aranha
    /// fica de frente, na altura dos olhos: de lado a IA de imagem a faz vista de cima e as patas confundem o alinhamento.</summary>
    public static bool VistaDeLado(string esqueleto) => esqueleto is "Cão monstro" or "Corvo";

    /// <summary>A dica para a IA de imagem: a pose que o rig espera e a vista que a IA de modelagem entende melhor.</summary>
    public static string DicaImagem(string esqueleto) => esqueleto switch
    {
        "Cão monstro" => "full body creature, side view, facing left, standing on four legs, whole body visible, plain white background, even studio light, game creature model",
        "Corvo" => "full body bird, side view, facing left, wings slightly open, whole body visible, plain white background, even studio light, game creature model",
        "Aranha gigante" => "full body giant spider standing on the ground, front view at eye level, eight legs spread out to the sides and touching the ground, small in the frame with empty white margin around it, centered, plain white background, even studio light, game creature model",
        _ => "full body 3D character, T-pose, arms stretched out horizontally, legs slightly apart, front view, symmetric, centered, whole body visible from head to feet, plain white background, even studio light, game character model",
    };

    /// <summary>
    /// A malha da IA (o JSON do trabalhador: positions, faces, colors e, do Stable Fast 3D, uvs) mais a imagem da vista
    /// (a mesma que a IA de modelagem recebeu) viram o personagem. <paramref name="texturaAssada"/>: a textura do Stable
    /// Fast 3D (com o UV no JSON); null = a textura vem da projeção da imagem. <paramref name="vistaDeLado"/>: a imagem
    /// mostra o bicho de lado, olhando para a esquerda (null = o padrão do esqueleto, <see cref="VistaDeLado"/>).
    /// </summary>
    public static IaHumanoResultado Fazer(string json, byte[] imagem, string esqueleto, string nome, float altura,
        int maxTriangulos = MaxTriangulos, byte[]? texturaAssada = null, bool? vistaDeLado = null, int ladoTextura = LadoTextura)
    {
        IaHumanoBase b = Preparar(json, imagem, esqueleto, nome, altura, maxTriangulos, texturaAssada, vistaDeLado, ladoTextura);
        // o esqueleto de edição (item 53a) entre o rig e o .glb: o detalhado fica no Studio; o .glb leva a redução para o PS2
        // (os ossos e pesos do rig mais a mandíbula, DT-180: a boca mexe na fala)
        EsqueletoEditado ed = EsqueletoEdicao.Ajustar(b.Rig, b.Pos, b.Tris, esqueleto);
        return Resultado(b, ReducaoConsole.ParaPs2(ed, ReducaoConsole.ExtrasBoca(ed)));
    }

    /// <summary>O .glb e a prévia de um personagem já preparado, com o rig do console <paramref name="rig"/> (o do
    /// <see cref="IaRig"/> ou a redução do esqueleto de edição).</summary>
    public static IaHumanoResultado Resultado(IaHumanoBase b, IaRigResultado rig)
    {
        List<Vector3> jogo = b.Pos;
        List<(int, int, int)> tris = b.Tris;
        Vector2[]?[] st = b.St;
        Vector3[] corV = b.CorV;
        // os cantos e o .glb
        var cantos = new List<IaGlbCanto>(tris.Count * 3);
        int comTex = 0;
        for (int t = 0; t < tris.Count; t++)
        {
            int[] idx = [tris[t].Item1, tris[t].Item2, tris[t].Item3];
            if (st[t] != null) comTex++;
            for (int q = 0; q < 3; q++)
            {
                var (os, ps) = rig.Pesos[idx[q]];
                cantos.Add(new IaGlbCanto(jogo[idx[q]], st[t] != null ? Vector3.One : corV[idx[q]], st[t]?[q], os, ps));
            }
        }
        // os alvos de morph vão por canto (o .glb repete o vértice em cada triângulo)
        List<IaGlbMorph>? morphs = b.Morphs is { Count: > 0 } ms
            ? [.. ms.Select(m => new IaGlbMorph(m.Nome, [.. Enumerable.Range(0, tris.Count * 3).Select(i => m.Delta[i % 3 == 0 ? tris[i / 3].Item1 : i % 3 == 1 ? tris[i / 3].Item2 : tris[i / 3].Item3])]))]
            : null;
        byte[] glb = IaGlb.Gravar(cantos, rig, comTex > 0 ? b.TexturaPng : null, b.Nome, morphs, comTex > 0 ? b.Paleta : null);

        // a prévia do Studio: a malha reduzida nos eixos do PS1 (Y para baixo, a volta do triângulo invertida)
        var previa = new SceneMesh { Name = b.Nome };
        previa.Positions.AddRange(jogo.Select(v => new Vector3(v.X, -v.Y, v.Z)));
        foreach (var (a, bb, d) in tris)
        {
            Vector3 cm = (corV[a] + corV[bb] + corV[d]) / 3 * 255;
            previa.Triangles.Add(new MeshTriangle(a, d, bb, (byte)Math.Clamp(cm.X, 0, 255), (byte)Math.Clamp(cm.Y, 0, 255), (byte)Math.Clamp(cm.Z, 0, 255)));
        }
        return new IaHumanoResultado(glb, previa, comTex > 0 ? b.TexturaPng : null, tris.Count, comTex, rig.Ossos.Length, [.. rig.Clipes.Select(x => x.Nome)], rig.Ajuste);
    }

    /// <summary>
    /// Os passos 1 a 5 de <see cref="Fazer"/> (a malha no espaço do jogo, a redução, a textura e o rig), sem o .glb: a base
    /// do editor de personagem (item 53).
    /// </summary>
    public static IaHumanoBase Preparar(string json, byte[] imagem, string esqueleto, string nome, float altura,
        int maxTriangulos = MaxTriangulos, byte[]? texturaAssada = null, bool? vistaDeLado = null, int ladoTextura = LadoTextura, int alvoAranha = 0)
    {
        bool lado = vistaDeLado ?? VistaDeLado(esqueleto);
        if (altura <= 0.05f || altura > 20f) throw new IaException("A altura do personagem tem de ficar entre 0,05 m e 20 m.");
        // 1. a malha da IA no espaço da câmera da vista (Y para cima, a câmera em +Z olhando para -Z)
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement e = doc.RootElement;
        float[] p = [.. e.GetProperty("positions").EnumerateArray().Select(x => x.GetSingle())];
        int[] f = [.. e.GetProperty("faces").EnumerateArray().Select(x => x.GetInt32())];
        byte[] c = e.TryGetProperty("colors", out JsonElement ce) ? [.. ce.EnumerateArray().Select(x => (byte)x.GetInt32())] : [];
        float[]? uv = e.TryGetProperty("uvs", out JsonElement ue) ? [.. ue.EnumerateArray().Select(x => x.GetSingle())] : null;
        if (p.Length == 0 || p.Length % 3 != 0 || f.Length == 0 || f.Length % 3 != 0) throw new IaException("A malha da IA veio vazia ou com listas de tamanho errado.");
        if (uv != null && uv.Length != f.Length * 2) throw new IaException("A malha da IA veio com a UV de tamanho errado (6 números por face).");
        int nv = p.Length / 3;
        // o trabalhador entrega a frente da imagem em +X (a câmera do TripoSR) e o lado esquerdo da imagem em +Z:
        // um giro de -90° em Y leva a câmera para +Z (o lado esquerdo da imagem fica em -X, como uma câmera de verdade vê)
        var cam = new Vector3[nv];
        for (int i = 0; i < nv; i++) cam[i] = new Vector3(-p[i * 3 + 2], p[i * 3 + 1], p[i * 3]);
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (Vector3 v in cam)
        {
            mn = Vector3.Min(mn, v);
            mx = Vector3.Max(mx, v);
        }
        float h = mx.Y - mn.Y;
        if (h < 1e-5f) throw new IaException("A malha da IA não tem altura.");
        float k = altura / h;
        Vector3 pe = new((mn.X + mx.X) / 2, mn.Y, (mn.Z + mx.Z) / 2);
        for (int i = 0; i < nv; i++) cam[i] = (cam[i] - pe) * k;
        var cores = new Vector3[nv];
        for (int i = 0; i < nv; i++) cores[i] = c.Length == p.Length ? new Vector3(c[i * 3], c[i * 3 + 1], c[i * 3 + 2]) / 255f : new Vector3(0.7f);

        // 2. a redução (a cor e a UV de cada face vão junto)
        var m = new SceneMesh { Name = nome };
        m.Positions.AddRange(cam);
        for (int t = 0; t < f.Length / 3; t++)
        {
            int a = f[t * 3], b = f[t * 3 + 1], d = f[t * 3 + 2];
            if ((uint)a >= nv || (uint)b >= nv || (uint)d >= nv) throw new IaException("A malha da IA tem uma face com vértice que não existe.");
            Vector3 cm = (cores[a] + cores[b] + cores[d]) / 3 * 255;
            var tri = new MeshTriangle(a, b, d, (byte)cm.X, (byte)cm.Y, (byte)cm.Z);
            if (uv != null)
            {
                Vector2 U(int i) => Vector2.Clamp(new Vector2(uv[i * 2], uv[i * 2 + 1]), Vector2.Zero, Vector2.One);
                tri = tri with { Uv = new TriangleUv(U(t * 3), U(t * 3 + 1), U(t * 3 + 2)) };
            }
            m.Triangles.Add(tri);
        }
        // a aranha (DT-127, IaAranha): as patas fundidas vão sair e as 8 novas entram; a redução mira o corpo (a parte da
        // malha que fica) com o lugar das patas novas
        int alvoTris = maxTriangulos;
        if (esqueleto == IaAranha.Esqueleto)
        {
            float corpo = MathF.Max(0.05f, IaAranha.FracaoDoCorpo(cam, [.. Enumerable.Range(0, f.Length / 3).Select(t => (f[t * 3], f[t * 3 + 1], f[t * 3 + 2]))]));
            alvoTris = alvoAranha > 0 ? alvoAranha : Math.Max(200, (int)((maxTriangulos - IaAranha.TriangulosDasPatas) / corpo));
        }
        SceneMesh low = Otimizacao.Reduzir(m, alvoTris);
        if (low.Triangles.Count > alvoTris)
        {
            float Area(MeshTriangle t) => Vector3.Cross(low.Positions[t.I1] - low.Positions[t.I0], low.Positions[t.I2] - low.Positions[t.I0]).Length();
            var fica = low.Triangles.OrderByDescending(Area).Take(alvoTris).ToList();
            low.Triangles.Clear();
            low.Triangles.AddRange(fica);
        }
        List<Vector3> pos = low.Positions;
        var tris = low.Triangles.Select(t => (t.I0, t.I1, t.I2)).ToList();
        Vector3[] corV = CoresPerto(pos, cam, cores);

        // 3. a textura: a assada do Stable Fast 3D, ou a imagem da vista projetada nos triângulos que a câmera enxerga
        byte[]? texPng;
        var st = new Vector2[]?[low.Triangles.Count];
        if (texturaAssada != null && uv != null)
        {
            texPng = Quadrada(texturaAssada, ladoTextura);
            for (int t = 0; t < low.Triangles.Count; t++)
                if (low.Triangles[t].Uv is { } u) st[t] = [u.A, u.B, u.C];
        }
        else
        {
            (texPng, Func<Vector3, Vector2>? proj) = Projecao(imagem, pos, tris, ladoTextura);
            if (proj != null)
            {
                bool[] vis = Visiveis(pos, tris);
                for (int t = 0; t < tris.Count; t++)
                    if (vis[t]) st[t] = [proj(pos[tris[t].Item1]), proj(pos[tris[t].Item2]), proj(pos[tris[t].Item3])];
            }
        }

        // 4. o espaço do jogo (a frente em +Z): os vistos de lado olhavam para a esquerda da imagem (-X): um giro de 90° em Y
        var jogo = lado ? Alinhar(Nivelar([.. pos.Select(v => new Vector3(v.Z, v.Y, -v.X))])) : pos.ToList();
        // 5. a aranha: o corpo da IA e as 8 patas refeitas em cima dos ossos (DT-127); o rig usa a caixa da malha da IA
        if (esqueleto == IaAranha.Esqueleto)
        {
            IaAranhaMalha ar = IaAranha.Montar(jogo, tris, st, corV, texPng);
            // passou do limite (a redução não cortou por igual): de novo, mirando mais baixo
            if (ar.Tris.Count > maxTriangulos && alvoTris > 200)
                return Preparar(json, imagem, esqueleto, nome, altura, maxTriangulos, texturaAssada, vistaDeLado, ladoTextura,
                    Math.Max(200, (int)(alvoTris * (maxTriangulos - IaAranha.TriangulosDasPatas) / (float)ar.TriangulosDoCorpo * 0.97f)));
            IaRigResultado rigAranha = IaRig.Fazer(ar.Pos, ar.Tris, esqueleto, ar.Caixa);
            rigAranha = rigAranha with { Ajuste = rigAranha.Ajuste + "; " + ar.Resumo };
            return new IaHumanoBase(nome, esqueleto, ar.Pos, ar.Tris, ar.St, ar.CorV, texPng, rigAranha);
        }
        IaRigResultado rig = IaRig.Fazer(jogo, tris, esqueleto);
        return new IaHumanoBase(nome, esqueleto, jogo, tris, st, corV, texPng, rig);
    }

    /// <summary>
    /// A imagem do bicho vista um pouco de cima faz a IA de modelagem montá-lo inclinado (ela supõe a câmera na altura
    /// dele). O nível: entre as inclinações de até 30° para a frente e para o lado (de 2 em 2°), a que põe mais pontos
    /// encostados no chão (as patas no mesmo nível); no empate, a menor. Os pés voltam para Y = 0.
    /// </summary>
    public static List<Vector3> Nivelar(List<Vector3> v)
    {
        if (v.Count < 3) return v;
        Matrix4x4 melhor = Matrix4x4.Identity;
        int melhorConta = -1;
        float melhorAng = float.MaxValue;
        for (int ax = -30; ax <= 30; ax += 2)
        {
            for (int az = -30; az <= 30; az += 2)
            {
                Matrix4x4 r = Matrix4x4.CreateRotationX(ax * MathF.PI / 180) * Matrix4x4.CreateRotationZ(az * MathF.PI / 180);
                float y0 = float.MaxValue, y1 = float.MinValue;
                foreach (Vector3 p in v)
                {
                    float y = p.X * r.M12 + p.Y * r.M22 + p.Z * r.M32;
                    y0 = MathF.Min(y0, y);
                    y1 = MathF.Max(y1, y);
                }
                float lim = y0 + 0.03f * (y1 - y0);
                int conta = 0;
                foreach (Vector3 p in v)
                    if (p.X * r.M12 + p.Y * r.M22 + p.Z * r.M32 <= lim) conta++;
                float ang = MathF.Abs(ax) + MathF.Abs(az);
                if (conta > melhorConta || (conta == melhorConta && ang < melhorAng))
                {
                    melhorConta = conta;
                    melhorAng = ang;
                    melhor = r;
                }
            }
        }
        var res = v.Select(p => Vector3.Transform(p, melhor)).ToList();
        float chao = res.Min(p => p.Y);
        return [.. res.Select(p => p with { Y = p.Y - chao })];
    }

    /// <summary>
    /// O bicho visto de lado nem sempre fica de perfil na imagem (a IA de imagem às vezes faz 3/4): a direção principal do
    /// corpo (a parte de cima da malha, sem as patas, no chão X,Z) vira o eixo Z, do lado da frente que a vista já dava
    /// (+Z). O meio volta para X = Z = 0.
    /// </summary>
    public static List<Vector3> Alinhar(List<Vector3> v)
    {
        if (v.Count < 3) return v;
        float y0 = v.Min(p => p.Y), y1 = v.Max(p => p.Y), corte = y0 + 0.5f * (y1 - y0);
        var corpo = v.Where(p => p.Y >= corte).ToList();
        if (corpo.Count < 3) corpo = v;
        float mx = corpo.Average(p => p.X), mz = corpo.Average(p => p.Z);
        double sxx = 0, szz = 0, sxz = 0;
        foreach (Vector3 p in corpo)
        {
            sxx += (p.X - mx) * (p.X - mx);
            szz += (p.Z - mz) * (p.Z - mz);
            sxz += (p.X - mx) * (p.Z - mz);
        }
        // o ângulo do eixo principal no plano X,Z (medido a partir de +Z)
        double ang = 0.5 * Math.Atan2(2 * sxz, szz - sxx);
        var eixo = new Vector2((float)Math.Sin(ang), (float)Math.Cos(ang)); // (x, z)
        if (eixo.Y < 0) eixo = -eixo; // a frente continua do lado de +Z
        float giro = MathF.Atan2(eixo.X, eixo.Y); // quanto o corpo está virado para +X
        Matrix4x4 r = Matrix4x4.CreateRotationY(-giro);
        var res = v.Select(p => Vector3.Transform(p, r)).ToList();
        float cx = (res.Min(p => p.X) + res.Max(p => p.X)) / 2, cz = (res.Min(p => p.Z) + res.Max(p => p.Z)) / 2;
        return [.. res.Select(p => new Vector3(p.X - cx, p.Y, p.Z - cz))];
    }

    /// <summary>A cor de cada vértice da malha reduzida: a do vértice mais perto da malha original (uma grade de busca).</summary>
    private static Vector3[] CoresPerto(IReadOnlyList<Vector3> pos, Vector3[] orig, Vector3[] cores)
    {
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (Vector3 v in orig)
        {
            mn = Vector3.Min(mn, v);
            mx = Vector3.Max(mx, v);
        }
        float lado = MathF.Max(1e-4f, MathF.Max(mx.X - mn.X, MathF.Max(mx.Y - mn.Y, mx.Z - mn.Z)) / 64f);
        var grade = new Dictionary<(int, int, int), List<int>>();
        (int, int, int) Cel(Vector3 v) => ((int)MathF.Floor((v.X - mn.X) / lado), (int)MathF.Floor((v.Y - mn.Y) / lado), (int)MathF.Floor((v.Z - mn.Z) / lado));
        for (int i = 0; i < orig.Length; i++)
        {
            var k = Cel(orig[i]);
            if (!grade.TryGetValue(k, out var l)) grade[k] = l = [];
            l.Add(i);
        }
        var r = new Vector3[pos.Count];
        for (int i = 0; i < pos.Count; i++)
        {
            var (cx, cy, cz) = Cel(pos[i]);
            int melhor = -1;
            float dm = float.MaxValue;
            for (int raio = 1; raio <= 4 && melhor < 0; raio++)
                for (int dx = -raio; dx <= raio; dx++)
                    for (int dy = -raio; dy <= raio; dy++)
                        for (int dz = -raio; dz <= raio; dz++)
                            if (grade.TryGetValue((cx + dx, cy + dy, cz + dz), out var l))
                                foreach (int j in l)
                                {
                                    float d = Vector3.DistanceSquared(pos[i], orig[j]);
                                    if (d < dm)
                                    {
                                        dm = d;
                                        melhor = j;
                                    }
                                }
            r[i] = melhor >= 0 ? cores[melhor] : new Vector3(0.7f);
        }
        return r;
    }

    /// <summary>A imagem num quadrado de <paramref name="lado"/> (PNG), esticada.</summary>
    private static byte[] Quadrada(byte[] img, int lado)
    {
        using SKBitmap bmp = SKBitmap.Decode(img) ?? throw new IaException("A textura assada não abre.");
        using SKBitmap q = bmp.Resize(new SKImageInfo(lado, lado, SKColorType.Rgba8888, SKAlphaType.Unpremul), SKFilterQuality.High) ?? throw new IaException("A textura não redimensiona.");
        using SKImage im = SKImage.FromBitmap(q);
        using SKData d = im.Encode(SKEncodedImageFormat.Png, 100);
        return d.ToArray();
    }

    /// <summary>
    /// O recorte do fundo branco (o mesmo do trabalhador da modelagem: o quase branco ligado à borda) e a caixa do que
    /// sobra (a silhueta). Null se a imagem é toda fundo.
    /// </summary>
    public static (int X0, int Y0, int X1, int Y1)? Silhueta(SKBitmap bmp, int limite = 232)
    {
        int w = bmp.Width, h = bmp.Height;
        var fundo = new bool[w * h];
        var fila = new Queue<(int, int)>();
        bool Branco(int x, int y)
        {
            SKColor k = bmp.GetPixel(x, y);
            return k.Alpha < 16 || (k.Red >= limite && k.Green >= limite && k.Blue >= limite);
        }
        void Por(int x, int y)
        {
            if (x < 0 || y < 0 || x >= w || y >= h || fundo[y * w + x] || !Branco(x, y)) return;
            fundo[y * w + x] = true;
            fila.Enqueue((x, y));
        }
        for (int x = 0; x < w; x++)
        {
            Por(x, 0);
            Por(x, h - 1);
        }
        for (int y = 0; y < h; y++)
        {
            Por(0, y);
            Por(w - 1, y);
        }
        while (fila.Count > 0)
        {
            var (x, y) = fila.Dequeue();
            Por(x + 1, y);
            Por(x - 1, y);
            Por(x, y + 1);
            Por(x, y - 1);
        }
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (!fundo[y * w + x])
                {
                    x0 = Math.Min(x0, x);
                    x1 = Math.Max(x1, x);
                    y0 = Math.Min(y0, y);
                    y1 = Math.Max(y1, y);
                }
        return x1 < 0 ? null : (x0, y0, x1, y1);
    }

    /// <summary>
    /// A textura da vista: o quadrado em volta da silhueta, em 256×256; e a projeção de um ponto da malha (espaço da
    /// câmera, ver <see cref="Fazer"/>) para o S,T dela: a caixa da malha vista de frente casa com a caixa da silhueta.
    /// </summary>
    private static (byte[]? Png, Func<Vector3, Vector2>? Proj) Projecao(byte[] imagem, IReadOnlyList<Vector3> pos, IReadOnlyList<(int, int, int)> tris, int ladoTex)
    {
        using SKBitmap? bmp = SKBitmap.Decode(imagem);
        if (bmp == null || Silhueta(bmp) is not { } s) return (null, null);
        float bw = s.X1 - s.X0 + 1, bh = s.Y1 - s.Y0 + 1, lado = MathF.Max(bw, bh);
        float qx = s.X0 + bw / 2 - lado / 2, qy = s.Y0 + bh / 2 - lado / 2;
        using var tex = new SKBitmap(ladoTex, ladoTex, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using (var cv = new SKCanvas(tex))
        {
            cv.Clear(SKColors.White);
            using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
            cv.DrawBitmap(bmp, new SKRect(qx, qy, qx + lado, qy + lado), new SKRect(0, 0, ladoTex, ladoTex), paint);
        }
        using SKImage im = SKImage.FromBitmap(tex);
        using SKData d = im.Encode(SKEncodedImageFormat.Png, 100);
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (var (a, b, c) in tris)
            foreach (int i in new[] { a, b, c })
            {
                mn = Vector3.Min(mn, pos[i]);
                mx = Vector3.Max(mx, pos[i]);
            }
        float mw = MathF.Max(1e-5f, mx.X - mn.X), mh = MathF.Max(1e-5f, mx.Y - mn.Y);
        Vector2 Proj(Vector3 v)
        {
            float col = s.X0 + (v.X - mn.X) / mw * bw, lin = s.Y0 + (mx.Y - v.Y) / mh * bh;
            return Vector2.Clamp(new Vector2((col - qx) / lado, (lin - qy) / lado), Vector2.Zero, Vector2.One);
        }
        return (d.ToArray(), Proj);
    }

    /// <summary>
    /// A cor de cada vértice de uma malha da IA de modelagem que só dá a forma (o Hunyuan3D-2mini, DT-140), pela imagem
    /// da vista, do mesmo jeito que a textura do personagem por IA: a malha nos eixos do trabalhador (a frente da imagem em
    /// +X, o lado esquerdo dela em +Z, Y para cima) vista de frente; a caixa da malha casa com a caixa da silhueta (o
    /// maior peça que não é fundo, <see cref="PecaPrincipal"/>) e os vértices dos triângulos que a câmera enxerga
    /// (<see cref="Visiveis"/>) pegam a cor do pixel deles. Os outros (os lados e as costas) pegam a do vizinho pintado
    /// mais perto pela malha. Devolve r, g, b por vértice (0 a 255); vazio se a imagem não abre ou é toda fundo.
    /// </summary>
    public static byte[] CoresPelaVista(float[] p, int[] f, byte[] imagem)
    {
        int nv = p.Length / 3;
        using SKBitmap? bmp = SKBitmap.Decode(imagem);
        if (bmp == null || nv == 0 || PecaPrincipal(bmp) is not { } s) return [];
        var cam = new Vector3[nv];
        for (int i = 0; i < nv; i++) cam[i] = new Vector3(-p[i * 3 + 2], p[i * 3 + 1], p[i * 3]);
        var tris = new List<(int, int, int)>(f.Length / 3);
        for (int t = 0; t + 2 < f.Length; t += 3)
            if ((uint)f[t] < nv && (uint)f[t + 1] < nv && (uint)f[t + 2] < nv) tris.Add((f[t], f[t + 1], f[t + 2]));
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (Vector3 v in cam)
        {
            mn = Vector3.Min(mn, v);
            mx = Vector3.Max(mx, v);
        }
        float bw = s.X1 - s.X0 + 1, bh = s.Y1 - s.Y0 + 1;
        float mw = MathF.Max(1e-5f, mx.X - mn.X), mh = MathF.Max(1e-5f, mx.Y - mn.Y);
        // a volta dos triângulos: o Visiveis quer a normal para fora; a malha que veio ao contrário (o volume com sinal
        // negativo) é conferida com a volta trocada (a malha em si não muda)
        double volume = 0;
        foreach (var (a, b, c) in tris) volume += Vector3.Dot(cam[a], Vector3.Cross(cam[b], cam[c]));
        bool[] vis = Visiveis(cam, volume >= 0 ? tris : [.. tris.Select(t => (t.Item1, t.Item3, t.Item2))]);
        var soma = new Vector3[nv];
        var conta = new int[nv];
        for (int t = 0; t < tris.Count; t++)
        {
            if (!vis[t]) continue;
            var (a, b, c) = tris[t];
            foreach (int i in new[] { a, b, c })
            {
                // o vértice na borda da caixa cai no último pixel da silhueta, não no fundo logo depois
                int col = Math.Clamp((int)MathF.Round(s.X0 + (cam[i].X - mn.X) / mw * (bw - 1)), s.X0, s.X1);
                int lin = Math.Clamp((int)MathF.Round(s.Y0 + (mx.Y - cam[i].Y) / mh * (bh - 1)), s.Y0, s.Y1);
                SKColor k = bmp.GetPixel(col, lin);
                soma[i] += new Vector3(k.Red, k.Green, k.Blue);
                conta[i]++;
            }
        }
        // os que a câmera não vê: a cor do vizinho pintado (em ondas pela malha, a partir dos pintados)
        var viz = new List<int>[nv];
        foreach (var (a, b, c) in tris)
            foreach (var (u, w) in new[] { (a, b), (b, c), (c, a) })
            {
                (viz[u] ??= []).Add(w);
                (viz[w] ??= []).Add(u);
            }
        var cor = new Vector3[nv];
        var pintado = new bool[nv];
        var fila = new Queue<int>();
        for (int i = 0; i < nv; i++)
            if (conta[i] > 0)
            {
                cor[i] = soma[i] / conta[i];
                pintado[i] = true;
                fila.Enqueue(i);
            }
        if (fila.Count == 0) return [];
        while (fila.Count > 0)
        {
            int i = fila.Dequeue();
            foreach (int w in viz[i] ?? [])
                if (!pintado[w])
                {
                    cor[w] = cor[i];
                    pintado[w] = true;
                    fila.Enqueue(w);
                }
        }
        // as peças soltas que não encostam em nenhum pintado: a cor média dos pintados
        Vector3 media = Vector3.Zero;
        int np = 0;
        for (int i = 0; i < nv; i++)
            if (conta[i] > 0)
            {
                media += cor[i];
                np++;
            }
        media /= Math.Max(np, 1);
        var out_ = new byte[nv * 3];
        for (int i = 0; i < nv; i++)
        {
            Vector3 c = pintado[i] ? cor[i] : media;
            out_[i * 3] = (byte)Math.Clamp(c.X, 0, 255);
            out_[i * 3 + 1] = (byte)Math.Clamp(c.Y, 0, 255);
            out_[i * 3 + 2] = (byte)Math.Clamp(c.Z, 0, 255);
        }
        return out_;
    }

    /// <summary>
    /// A caixa da maior peça que não é fundo (o pixel mais escuro que o quase branco, ligado aos vizinhos): a imagem da IA
    /// às vezes tem uma sombra ou um canto mais escuro no fundo, longe do objeto, que a <see cref="Silhueta"/> põe na
    /// caixa (medido no barco do Farol: a caixa ia de x 100 a 511 e de y 0 a 418, o barco só de y 300 a 415). Null se não
    /// tem peça nenhuma.
    /// </summary>
    public static (int X0, int Y0, int X1, int Y1)? PecaPrincipal(SKBitmap bmp, int limite = 232)
    {
        int w = bmp.Width, h = bmp.Height;
        var obj = new bool[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                SKColor k = bmp.GetPixel(x, y);
                obj[y * w + x] = k.Alpha >= 16 && (k.Red < limite || k.Green < limite || k.Blue < limite);
            }
        var visto = new bool[w * h];
        (int X0, int Y0, int X1, int Y1)? melhor = null;
        int maior = 0;
        var fila = new Queue<int>();
        for (int i0 = 0; i0 < w * h; i0++)
        {
            if (!obj[i0] || visto[i0]) continue;
            int n = 0, x0 = w, y0 = h, x1 = -1, y1 = -1;
            visto[i0] = true;
            fila.Enqueue(i0);
            while (fila.Count > 0)
            {
                int i = fila.Dequeue(), x = i % w, y = i / w;
                n++;
                x0 = Math.Min(x0, x);
                x1 = Math.Max(x1, x);
                y0 = Math.Min(y0, y);
                y1 = Math.Max(y1, y);
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                        int j = yy * w + xx;
                        if (obj[j] && !visto[j])
                        {
                            visto[j] = true;
                            fila.Enqueue(j);
                        }
                    }
            }
            if (n > maior)
            {
                maior = n;
                melhor = (x0, y0, x1, y1);
            }
        }
        return melhor;
    }

    /// <summary>
    /// Os triângulos que a câmera da frente (em +Z, sem perspectiva) enxerga: virados para ela e na frente de tudo no
    /// zbuffer (uma grade de 256 pontos no maior lado).
    /// </summary>
    public static bool[] Visiveis(IReadOnlyList<Vector3> pos, IReadOnlyList<(int A, int B, int C)> tris, int grade = 256)
    {
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (Vector3 v in pos)
        {
            mn = Vector3.Min(mn, v);
            mx = Vector3.Max(mx, v);
        }
        float cel = MathF.Max(mx.X - mn.X, mx.Y - mn.Y) / grade;
        if (cel <= 0) return new bool[tris.Count];
        int gw = (int)((mx.X - mn.X) / cel) + 2, gh = (int)((mx.Y - mn.Y) / cel) + 2;
        var z = new float[gw * gh];
        Array.Fill(z, float.MinValue);
        Vector2 G(Vector3 v) => new((v.X - mn.X) / cel, (mx.Y - v.Y) / cel);
        foreach (var (a, b, c) in tris)
        {
            Vector2 pa = G(pos[a]), pb = G(pos[b]), pc = G(pos[c]);
            float area = (pb.X - pa.X) * (pc.Y - pa.Y) - (pc.X - pa.X) * (pb.Y - pa.Y);
            if (MathF.Abs(area) < 1e-9f) continue;
            int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(pa.X, MathF.Min(pb.X, pc.X)))), x1 = Math.Min(gw - 1, (int)MathF.Ceiling(MathF.Max(pa.X, MathF.Max(pb.X, pc.X))));
            int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(pa.Y, MathF.Min(pb.Y, pc.Y)))), y1 = Math.Min(gh - 1, (int)MathF.Ceiling(MathF.Max(pa.Y, MathF.Max(pb.Y, pc.Y))));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var q = new Vector2(x + 0.5f, y + 0.5f);
                    float w0 = ((pb.X - q.X) * (pc.Y - q.Y) - (pc.X - q.X) * (pb.Y - q.Y)) / area;
                    float w1 = ((pc.X - q.X) * (pa.Y - q.Y) - (pa.X - q.X) * (pc.Y - q.Y)) / area;
                    float w2 = 1 - w0 - w1;
                    if (w0 < -1e-4f || w1 < -1e-4f || w2 < -1e-4f) continue;
                    float zz = w0 * pos[a].Z + w1 * pos[b].Z + w2 * pos[c].Z;
                    if (zz > z[y * gw + x]) z[y * gw + x] = zz;
                }
        }
        float tol = 0.02f * (mx.Y - mn.Y);
        var vis = new bool[tris.Count];
        for (int t = 0; t < tris.Count; t++)
        {
            var (a, b, c) = tris[t];
            Vector3 n = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]);
            if (n.LengthSquared() < 1e-20f || Vector3.Normalize(n).Z < 0.25f) continue;
            // os 3 cantos e o meio na frente de tudo (com a folga da grade)
            bool ok = true;
            foreach (Vector3 v in new[] { pos[a], pos[b], pos[c], (pos[a] + pos[b] + pos[c]) / 3 })
            {
                Vector2 g = G(v);
                int x = Math.Clamp((int)g.X, 0, gw - 1), y = Math.Clamp((int)g.Y, 0, gh - 1);
                float frente = float.MinValue;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx >= 0 && yy >= 0 && xx < gw && yy < gh) frente = MathF.Max(frente, z[yy * gw + xx]);
                    }
                if (v.Z < frente - tol)
                {
                    ok = false;
                    break;
                }
            }
            vis[t] = ok;
        }
        return vis;
    }

    // ------------------------------------------------------------------ no projeto

    /// <summary>O personagem vira o jogador do projeto de PS2 (o <c>assets/personagem/personagem.glb</c>; o jogo usa um só).</summary>
    public static string UsarComoJogador(string projectDir, string glb) => Ps2Importar.Jogador(projectDir, glb);

    /// <summary>
    /// O personagem vira o ator <paramref name="nome"/> do projeto de PS2: o .glb vai para <c>assets/atores/&lt;nome&gt;.glb</c>
    /// e o <c>atores.json</c> aponta para ele (um ator com esse nome, pronto ou não, é trocado; os outros ficam).
    /// </summary>
    public static string UsarComoAtor(string projectDir, string glb, string nome)
    {
        if (!Ps2Projeto.EhPs2(projectDir)) throw new IaException("Não é um projeto de PS2 (falta ps2projeto.json).");
        string slug = IaOrquestrador.Slug(nome);
        var problemas = new List<string>();
        if (Ps2Personagem.Ler(glb, problemas) == null) throw new IaException("O .glb do personagem não abre no leitor do PS2: " + string.Join(" ", problemas));
        List<AtorDef> atores = Ps2Atores.Ler(projectDir);
        int i = atores.FindIndex(a => a.Nome == slug);
        if (i < 0 && atores.Count >= Ps2Atores.Max) throw new IaException($"O jogo aceita até {Ps2Atores.Max} tipos de ator.");
        string rel = "assets/atores/" + slug + ".glb";
        string dest = Path.Combine(projectDir, "assets", "atores", slug + ".glb");
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        if (!string.Equals(Path.GetFullPath(glb), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase)) File.Copy(glb, dest, overwrite: true);
        var def = new AtorDef { Nome = slug, Fonte = rel };
        if (i >= 0) atores[i] = def;
        else atores.Add(def);
        Ps2Atores.Salvar(projectDir, atores);
        return slug;
    }

    /// <summary>Um resumo para a ficha e o relatório.</summary>
    public static string Resumo(IaHumanoResultado r) => string.Create(CultureInfo.InvariantCulture,
        $"{r.Triangulos} triângulos ({r.TriangulosComTextura} com a textura da vista), {r.Ossos} ossos, {r.Animacoes.Count} animações ({string.Join(", ", r.Animacoes)}); esqueleto ajustado {r.Ajuste}");
}
