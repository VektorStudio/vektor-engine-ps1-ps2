using System.Globalization;
using System.Numerics;
using System.Text;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.World;

/// <summary>Uma peça exportada: vértices em unidades da GTE (1 m = 1024) no espaço da peça e triângulos com normal Q12.</summary>
public sealed record BakedPart(string Name, short[] Vertices, (ushort I0, ushort I1, ushort I2, byte R, byte G, byte B, short Nx, short Ny, short Nz)[] Triangles)
{
    /// <summary>A faixa da paleta de cada triângulo (item 53f; vai no pad do RenderTri); null = nenhuma.</summary>
    public byte[]? Faixas { get; init; }

    /// <summary>A UV de cada triângulo (o rosto com textura, DT-233; null = liso); null = a peça não tem.</summary>
    public TriangleUv?[]? Uv { get; init; }
}

/// <summary>
/// O rosto do PS1 de um personagem (DT-233) como vai para o <c>characters_data.c</c>: o personagem, a peça da cabeça, o
/// 1º triângulo do rosto (do <paramref name="TriFirst"/> ao fim da peça), a UV de cada um na célula 0 (6 bytes, já na
/// página), a página e a paleta da TIM, a largura da célula, os nomes das expressões, a TIM no CD e a soma dos pixels.
/// </summary>
public sealed record BakedFace(int Character, int Part, int TriFirst, byte[] Uv, ushort Tpage, ushort Clut, int Cell, string[] Names, string CdPath, uint PixelSum);

/// <summary>
/// O corpo do PS1 com textura (27/10) como vai para o <c>characters_data.c</c>: o personagem, a página e a paleta da TIM,
/// a TIM no CD, a soma dos pixels (o PELETEST confere na VRAM) e a UV de cada peça (6 bytes por triângulo, já na página;
/// null = a peça fica lisa). Os triângulos com textura são os primeiros da peça (os que vêm depois saem lisos: as peças
/// presas, o cabelo, a arma; e o rosto, por último).
/// </summary>
public sealed record BakedSkin(int Character, ushort Tpage, ushort Clut, string CdPath, uint PixelSum, byte[]?[] PartUv)
{
    /// <summary>As variações da pele (29/10, <see cref="CharacterProfile.CorpoVariantes"/>): o retângulo que muda de cada uma.</summary>
    public IReadOnlyList<BakedSkinPatch> Patches { get; init; } = [];
}

/// <summary>
/// Uma variação da pele (29/10): o nome, o retângulo que muda dentro da TIM da pele (x e largura em unidades de 16 bits
/// da VRAM, y e altura em linhas), as palavras desse retângulo (os índices da paleta da pele) e a soma das palavras da
/// textura inteira com a variação (o PELEVARTEST confere na VRAM).
/// </summary>
public sealed record BakedSkinPatch(string Name, int X, int Y, int W, int H, ushort[] Words, uint Sum)
{
    /// <summary>O mesmo retângulo da pele original (29/10: a volta no PS1 sai daqui, sem guardar o original na RAM).</summary>
    public ushort[] Original { get; init; } = [];
}

/// <summary>Um clipe exportado: para cada quadro, a matriz (GTE) de cada peça no espaço do personagem.</summary>
public sealed record BakedClip(string Name, int Frames, bool Loop, GteMatrix[] Poses)
{
    /// <summary>Quadros em que um pé toca o chão (o som de passo toca neles), até 4.</summary>
    public int[] Steps { get; init; } = [];

    /// <summary>As poses que vão para o PS1: quatérnio + posição (CharPoseCodec), uma a cada <see cref="Step"/> quadros.</summary>
    public CharPose[] Keys { get; init; } = [];

    /// <summary>2 = 15 poses/s (o PS1 interpola o quadro do meio); 1 = 30/s (movimento brusco demais para interpolar).</summary>
    public int Step { get; init; } = 2;
}

/// <summary>Uma perna para o IK dos pés (DT-190): a coxa e a canela (índices das peças) e a sola no espaço da canela (unidades).</summary>
public sealed record BakedLeg(int Thigh, int Shin, short SoleX, short SoleY, short SoleZ);

public sealed record BakedCharacter(string Name, List<BakedPart> Parts, List<BakedClip> Clips)
{
    public CharacterProfile Profile { get; init; } = new();

    /// <summary>As pernas achadas (<see cref="CharacterBuilder.Legs"/>), até 4; vazio = sem IK dos pés.</summary>
    public IReadOnlyList<BakedLeg> Legs { get; init; } = [];

    public int Triangles => Parts.Sum(p => p.Triangles.Length);
}

public sealed record CharacterBuildResult(List<BakedCharacter> Characters, List<string> Problems, List<string> Log, bool DataWritten)
{
    public bool Ok => Problems.Count == 0;
}

/// <summary>
/// Personagens do jogo (capítulo 5 do Viewport 3D). Cada personagem fica em <c>characters/&lt;nome&gt;.ps1char.json</c>
/// (o mesmo formato das cenas, com a raiz e as peças) e vira C em <c>src/characters_data.c</c>:
/// <list type="bullet">
/// <item>a malha de cada peça em unidades da GTE e as poses de cada clipe vão para o CD, um arquivo por personagem
/// (<c>assets/chars/PERSnn.CHR</c>, ver <see cref="Blob"/>); o executável guarda só a tabela (nomes, perfil, contagens)
/// e o jogo lê os dados para um espaço fixo: o jogador (e quem não é inimigo) na partida, os inimigos de cada sala ao
/// entrar nela. O espaço tem o tamanho do jogador + o maior grupo de inimigos de uma sala;</item>
/// <item>cada clipe já "assado": por quadro (30 por segundo), a matriz de cada peça no espaço do personagem, pronta
/// para a GTE. O jogo só compõe com a matriz do personagem e da câmera (<c>CompMatrix</c>); não calcula seno,
/// cosseno nem hierarquia por quadro.</item>
/// </list>
/// Tipos do C em <c>include/characters.h</c> (escrito à mão). Gerado pelo F5, por <c>ps1cli assets</c> e pelo
/// <c>Ps1ProjectBuilder</c>; sem personagens, gera a tabela vazia (o jogo usa o bloco no lugar do jogador).
/// </summary>
public static class CharacterBuilder
{
    public const string Folder = "characters";
    public const string Extension = ".ps1char.json";
    public const string GeneratorMarker = "AUTO-GERADO PELO PS1 ENGINE (CharacterBuilder)";

    /// <summary>Limite de triângulos por personagem (o jogador divide o buffer de 6553 por quadro com a sala).</summary>
    public const int MaxTriangles = 1500;

    public static string FileFor(string projectDir, string name) =>
        Path.Combine(projectDir, Folder, AssetFileName(name) + Extension);

    private static string AssetFileName(string name)
    {
        string iso = Assets.AssetCdStager.ToIsoBase(name).ToLowerInvariant();
        return iso.Length == 0 ? "personagem" : iso;
    }

    /// <summary>Grava o personagem (raiz e peças) em characters/. Devolve o caminho.</summary>
    public static string Save(string projectDir, IReadOnlyList<SceneObject> objects, SceneObject root)
    {
        if (root.Clips == null) throw new ArgumentException($"'{root.Name}' não é a raiz de um personagem (não tem clipes).", nameof(root));
        string path = FileFor(projectDir, root.Name);
        SceneFile.SaveObjects(CharacterRig.Parts(objects, root), path);
        return path;
    }

    /// <summary>Raiz e peças do personagem gravado.</summary>
    public static (SceneObject Root, List<SceneObject> Objects) Load(string path)
    {
        List<SceneObject> objs = SceneFile.Load(path);
        SceneObject root = objs.FirstOrDefault(o => o.Clips != null && (o.ParentId == null || objs.All(p => p.Id != o.ParentId)))
                           ?? throw new InvalidDataException($"'{Path.GetFileName(path)}' não tem a raiz de um personagem.");
        return (root, objs);
    }

    private static short Q12(float v) => (short)Math.Clamp((int)MathF.Round(v * 4096f), short.MinValue, short.MaxValue);

    /// <summary>Converte o personagem: peças com malha (as vazias só servem de junta) e os clipes amostrados por quadro.</summary>
    public static BakedCharacter Bake(IReadOnlyList<SceneObject> objects, SceneObject root, List<string> problems) => Bake(objects, root, problems, null);

    /// <summary>
    /// Converte o personagem com clipes a mais já calculados (item 54d, os filmes da aba 🎬 Filme 3D): o nome e, por
    /// quadro, a matriz de cada peça no espaço do personagem (rotação e posição). Entram depois dos clipes do personagem,
    /// sem laço e sem os quadros dos passos (os passos do filme são sons da cena).
    /// </summary>
    public static BakedCharacter Bake(IReadOnlyList<SceneObject> objects, SceneObject root, List<string> problems,
        IReadOnlyList<(string Nome, List<Dictionary<Guid, Matrix4x4>> Quadros)>? extras)
    {
        var parts = CharacterRig.ModelSpace(objects, root, null, 0).Select(x => x.Part).ToList();
        var drawn = parts.Where(p => !p.Hidden && p.Mesh.Triangles.Count > 0).ToList();
        var baked = new List<BakedPart>();
        foreach (SceneObject p in drawn)
        {
            var verts = new short[p.Mesh.Positions.Count * 3];
            for (int i = 0; i < p.Mesh.Positions.Count; i++)
            {
                Vector3 v = p.Mesh.Positions[i] * p.Scale * WorldBuilder.UnitsPerMeter; // a escala da peça vai na malha
                int[] c = [(int)MathF.Round(v.X), (int)MathF.Round(v.Y), (int)MathF.Round(v.Z)];
                if (c.Any(x => x < short.MinValue || x > short.MaxValue))
                {
                    problems.Add($"Personagem '{root.Name}', peça '{p.Name}': vértice fora de ±32 m.");
                    c = [.. c.Select(x => Math.Clamp(x, (int)short.MinValue, short.MaxValue))];
                }
                verts[i * 3] = (short)c[0];
                verts[i * 3 + 1] = (short)c[1];
                verts[i * 3 + 2] = (short)c[2];
            }
            if (p.Mesh.Positions.Count > ushort.MaxValue) problems.Add($"Personagem '{root.Name}', peça '{p.Name}': vértices demais.");
            var tris = p.Mesh.Triangles.Select(t =>
            {
                Vector3 a = p.Mesh.Positions[t.I0] * p.Scale, b = p.Mesh.Positions[t.I1] * p.Scale, c = p.Mesh.Positions[t.I2] * p.Scale;
                Vector3 n = Vector3.Cross(b - a, c - a);
                n = n.LengthSquared() > 1e-20f ? Vector3.Normalize(n) : Vector3.Zero;
                return ((ushort)t.I0, (ushort)t.I1, (ushort)t.I2, t.R, t.G, t.B, Q12(n.X), Q12(n.Y), Q12(n.Z));
            }).ToArray();
            baked.Add(new BakedPart(p.Name, verts, tris)
            {
                Faixas = p.Mesh.Faixas is { } fx && fx.Count == tris.Length ? [.. fx] : null,
                Uv = p.Mesh.Triangles.Any(t => t.Uv != null) ? [.. p.Mesh.Triangles.Select(t => t.Uv)] : null,
            });
        }
        int total = baked.Sum(b => b.Triangles.Length);
        if (total > MaxTriangles) problems.Add($"Personagem '{root.Name}': {total} triângulos (máximo {MaxTriangles} por personagem).");
        if (drawn.Count == 0) problems.Add($"Personagem '{root.Name}' não tem nenhuma peça com malha.");
        if (drawn.Count > 255) problems.Add($"Personagem '{root.Name}': peças demais (máximo 255).");

        var clips = new List<BakedClip>();
        foreach (AnimationClip clip in root.Clips ?? [])
        {
            var poses = new GteMatrix[clip.FrameCount * drawn.Count];
            for (int f = 0; f < clip.FrameCount; f++)
            {
                var model = CharacterRig.ModelSpace(objects, root, clip, f).ToDictionary(x => x.Part.Id, x => x.Model);
                for (int k = 0; k < drawn.Count; k++)
                {
                    // a escala da peça já foi aplicada nos vértices: a matriz leva só rotação e posição
                    Matrix4x4 m = model[drawn[k].Id];
                    Matrix4x4.Decompose(m, out _, out Quaternion q, out Vector3 t);
                    try
                    {
                        poses[f * drawn.Count + k] = WorldBuilder.ToGte(Matrix4x4.CreateFromQuaternion(q) * Matrix4x4.CreateTranslation(t));
                    }
                    catch (ArgumentOutOfRangeException ex)
                    {
                        problems.Add($"Personagem '{root.Name}', clipe '{clip.Name}': {ex.Message}");
                        poses[f * drawn.Count + k] = WorldBuilder.ToGte(Matrix4x4.Identity);
                    }
                }
            }
            // 15 poses/s se a interpolação fica perto do original; senão, todas as 30
            int step = 2;
            CharPose[] keys = Keys(poses, clip.FrameCount, drawn.Count, step, root.Name, clip.Name, problems);
            if (MidError(keys, poses, clip.FrameCount, drawn.Count) > CharPoseCodec.MaxMidError)
            {
                step = 1;
                keys = Keys(poses, clip.FrameCount, drawn.Count, step, root.Name, clip.Name, problems);
            }
            clips.Add(new BakedClip(clip.Name, clip.FrameCount, clip.Loop, poses) { Steps = ContactFrames(objects, root, clip), Keys = keys, Step = step });
        }
        foreach (var (nome, quadros) in extras ?? [])
        {
            int n = Math.Min(quadros.Count, AnimationClip.MaxFrames);
            if (n == 0) continue;
            // 31/10: a captura que troca um clipe com laço (o "andar" gravado no celular) também repete: a emenda do fim no
            // começo é espalhada pelos últimos quadros, e os passos saem das pernas, como nos clipes do Studio
            int ja = clips.FindIndex(x => x.Name == nome);
            bool laco = ja >= 0 && clips[ja].Loop;
            List<Dictionary<Guid, Matrix4x4>> qs = laco ? Emendar([.. quadros.Take(n)]) : quadros;
            var poses = new GteMatrix[n * drawn.Count];
            for (int f = 0; f < n; f++)
                for (int k = 0; k < drawn.Count; k++)
                {
                    Matrix4x4 m = qs[f].TryGetValue(drawn[k].Id, out Matrix4x4 x) ? x : Matrix4x4.Identity;
                    Matrix4x4.Decompose(m, out _, out Quaternion q, out Vector3 t);
                    try
                    {
                        poses[f * drawn.Count + k] = WorldBuilder.ToGte(Matrix4x4.CreateFromQuaternion(q) * Matrix4x4.CreateTranslation(t));
                    }
                    catch (ArgumentOutOfRangeException ex)
                    {
                        problems.Add($"Personagem '{root.Name}', clipe '{nome}': {ex.Message}");
                        poses[f * drawn.Count + k] = WorldBuilder.ToGte(Matrix4x4.Identity);
                    }
                }
            int step = 2;
            CharPose[] keys = Keys(poses, n, drawn.Count, step, root.Name, nome, problems);
            if (MidError(keys, poses, n, drawn.Count) > CharPoseCodec.MaxMidError)
            {
                step = 1;
                keys = Keys(poses, n, drawn.Count, step, root.Name, nome, problems);
            }
            // 29/10: o filme com o nome de um clipe que o personagem já tem troca o clipe no mesmo lugar (o "morrer" gravado
            // no celular no lugar do da engine)
            int[] passos = laco ? ContactFrames(objects, n, true, f => drawn.Select(p => (p, Matrix4x4.CreateScale(p.Scale) * (qs[f].TryGetValue(p.Id, out Matrix4x4 x) ? x : Matrix4x4.Identity)))) : [];
            var novo = new BakedClip(nome, n, laco, poses) { Steps = passos, Keys = keys, Step = step };
            if (ja >= 0) clips[ja] = novo;
            else clips.Add(novo);
        }
        if (clips.Count == 0) problems.Add($"Personagem '{root.Name}' não tem clipes.");
        CharacterProfile profile = root.Profile ?? new CharacterProfile();
        foreach (string p in profile.Validate()) problems.Add($"Personagem '{root.Name}': perfil com {p}.");
        return new BakedCharacter(root.Name, baked, clips) { Profile = profile, Legs = Legs(objects, root, drawn, baked) };
    }

    /// <summary>Quantos segundos do fim do clipe de laço levam a emenda (os mesmos 0,3 s do <c>animacao.py</c> da captura).</summary>
    public const float EmendaSegundos = 0.3f;

    /// <summary>
    /// 31/10: a emenda do laço de um clipe capturado (30 poses por segundo): o salto entre o último quadro e o primeiro é
    /// espalhado pelos últimos <see cref="EmendaSegundos"/> (até um quarto do clipe), peça por peça: o quadro i da cauda
    /// leva a fração (i + 1) / (k + 1) do giro e da posição que faltam. O último fica a 1/(k + 1) do salto do primeiro,
    /// o passo de um quadro normal; o começo não muda.
    /// </summary>
    public static List<Dictionary<Guid, Matrix4x4>> Emendar(List<Dictionary<Guid, Matrix4x4>> q)
    {
        int n = q.Count;
        int k = Math.Min((int)MathF.Round(EmendaSegundos * 30), n / 4);
        if (k < 1) return q;
        var r = q.Select(d => new Dictionary<Guid, Matrix4x4>(d)).ToList();
        foreach (Guid id in q[0].Keys)
        {
            if (!q[n - 1].TryGetValue(id, out Matrix4x4 fim)) continue;
            Matrix4x4.Decompose(q[0][id], out _, out Quaternion q0, out Vector3 t0);
            Matrix4x4.Decompose(fim, out _, out Quaternion qf, out Vector3 tf);
            Quaternion salto = Quaternion.Normalize(q0 * Quaternion.Inverse(qf));
            for (int i = 0; i < k; i++)
            {
                int f = n - k + i;
                if (!q[f].TryGetValue(id, out Matrix4x4 m)) continue;
                float w = (i + 1f) / (k + 1f);
                Matrix4x4.Decompose(m, out _, out Quaternion qm, out Vector3 tm);
                Quaternion g = Quaternion.Normalize(Quaternion.Slerp(Quaternion.Identity, salto, w) * qm);
                r[f][id] = Matrix4x4.CreateFromQuaternion(g) * Matrix4x4.CreateTranslation(tm + (t0 - tf) * w);
            }
        }
        return r;
    }

    /// <summary>Até quantos centímetros acima do ponto mais baixo do personagem a sola de uma perna pode ficar.</summary>
    public const float LegSoleTolerance = 0.10f;

    /// <summary>
    /// As pernas do IK dos pés (DT-190), achadas pela forma do esqueleto, sem depender do nome: uma canela é uma peça
    /// desenhada sem filhas desenhadas, filha única de outra peça desenhada (a coxa), cujo ponto mais baixo (na pose de
    /// descanso) fica a até <see cref="LegSoleTolerance"/> do ponto mais baixo do personagem (os braços e a arma ficam de
    /// fora: não chegam ao chão). A sola é o meio dos vértices mais baixos da canela (até 2 cm acima do mais baixo), no
    /// espaço dela. Até 4 pernas (o cão tem 4), na ordem das peças.
    /// </summary>
    public static List<BakedLeg> Legs(IReadOnlyList<SceneObject> objects, SceneObject root, IReadOnlyList<SceneObject> drawn, IReadOnlyList<BakedPart> baked)
    {
        var legs = new List<BakedLeg>();
        if (drawn.Count < 2) return legs;
        var rest = CharacterRig.ModelSpace(objects, root, null, 0).ToDictionary(x => x.Part.Id, x => x.Model);
        float Low(SceneObject p) => p.Mesh.Positions.Count == 0 || !rest.TryGetValue(p.Id, out Matrix4x4 m)
            ? float.MinValue : p.Mesh.Positions.Max(v => Vector3.Transform(v, m).Y); // Y para baixo: o mais baixo é o maior Y
        float bottom = drawn.Max(Low);
        for (int k = 0; k < drawn.Count && legs.Count < 4; k++)
        {
            SceneObject shin = drawn[k];
            if (drawn.Any(o => o.ParentId == shin.Id)) continue;
            int t = shin.ParentId is { } pid ? Enumerable.Range(0, drawn.Count).FirstOrDefault(i => drawn[i].Id == pid, -1) : -1;
            if (t < 0 || drawn.Count(o => o.ParentId == drawn[t].Id) != 1) continue;
            if (bottom - Low(shin) > LegSoleTolerance || Low(drawn[t]) >= Low(shin)) continue;
            short[] v = baked[k].Vertices;
            int maxY = int.MinValue;
            for (int i = 1; i < v.Length; i += 3) maxY = Math.Max(maxY, v[i]);
            long sx = 0, sz = 0, n = 0;
            for (int i = 0; i + 2 < v.Length; i += 3)
            {
                if (v[i + 1] < maxY - 20) continue; // 2 cm
                sx += v[i];
                sz += v[i + 2];
                n++;
            }
            if (n == 0 || t > 255 || k > 255) continue;
            legs.Add(new BakedLeg(t, k, (short)(sx / n), (short)maxY, (short)(sz / n)));
        }
        return legs;
    }

    /// <summary>
    /// As poses que vão para o PS1 (DT-77): um quadro sim, outro não (15/s), cada peça como quatérnio + posição. O sinal
    /// do quatérnio segue o da pose anterior (q e −q são a mesma rotação; assim a interpolação vai pelo caminho curto).
    /// </summary>
    private static CharPose[] Keys(GteMatrix[] poses, int frames, int parts, int step, string who, string clip, List<string> problems)
    {
        int n = CharPoseCodec.KeyCount(frames, step);
        var keys = new CharPose[n * parts];
        for (int k = 0; k < n; k++)
        {
            int f = CharPoseCodec.KeyFrame(k, frames, step);
            for (int p = 0; p < parts; p++)
            {
                CharPose q;
                try
                {
                    q = CharPoseCodec.FromGte(poses[f * parts + p]);
                }
                catch (ArgumentOutOfRangeException ex)
                {
                    problems.Add($"Personagem '{who}', clipe '{clip}': {ex.Message}");
                    q = new CharPose(16384, 0, 0, 0, 0, 0, 0);
                }
                if (k > 0)
                {
                    CharPose prev = keys[(k - 1) * parts + p];
                    if (prev.W * q.W + prev.X * q.X + prev.Y * q.Y + prev.Z * q.Z < 0) q = q with { W = (short)-q.W, X = (short)-q.X, Y = (short)-q.Y, Z = (short)-q.Z };
                }
                keys[k * parts + p] = q;
            }
        }
        return keys;
    }

    /// <summary>Maior diferença de rotação (1/4096) entre o quadro do meio que o PS1 interpola (passo 2) e o original.</summary>
    public static int MidError(CharPose[] keys, GteMatrix[] poses, int frames, int parts)
    {
        int worst = 0, n = CharPoseCodec.KeyCount(frames, 2);
        for (int k = 0; k + 1 < n; k++)
        {
            int mid = 2 * k + 1;
            if (mid >= frames) break;
            for (int p = 0; p < parts; p++)
            {
                GteMatrix got = CharPoseCodec.ToGte(keys[k * parts + p], keys[(k + 1) * parts + p], 2048);
                worst = Math.Max(worst, CharPoseCodec.Difference(got, poses[mid * parts + p]).Rotation);
            }
        }
        return worst;
    }

    /// <summary>
    /// Quadros de contato dos pés: em cada quadro, a peça mais baixa do personagem (maior Y, eixos do PS1) é a que está
    /// apoiada no chão; quando ela troca (o outro pé passa a ficar mais baixo, por mais de 1 cm) é um passo. No clipe
    /// com laço, o fim emenda no começo (uma volta de ensaio acha o pé de apoio da emenda). Até 4 por clipe (andar e
    /// correr têm 2). Parado: nenhum.
    /// </summary>
    public static int[] ContactFrames(IReadOnlyList<SceneObject> objects, SceneObject root, AnimationClip clip) =>
        ContactFrames(objects, clip.FrameCount, clip.Loop, f => CharacterRig.ModelSpace(objects, root, clip, f));

    /// <summary>
    /// 31/10: os mesmos passos pelas matrizes de cada quadro (o clipe da captura, que não é um <see cref="AnimationClip"/>):
    /// <paramref name="model"/> dá a peça e a matriz dela (rotação e posição; a escala da peça vai nos vértices).
    /// </summary>
    public static int[] ContactFrames(IReadOnlyList<SceneObject> objects, int n, bool loop, Func<int, IEnumerable<(SceneObject Part, Matrix4x4 Model)>> model)
    {
        if (n < 2) return [];
        var lowestPart = new Guid[n];
        var lowestY = new float[n];
        var perPart = new Dictionary<Guid, float>[n];
        // 27/10: com canelas (ou pés), só elas contam: na malha da IA o quadril às vezes desce abaixo do pé
        static bool Perna(string nome) => nome.StartsWith("Canela", StringComparison.Ordinal) || nome.StartsWith("Pé", StringComparison.Ordinal);
        bool soPernas = objects.Count(o => Perna(o.Name) && o.Mesh.Positions.Count > 0) >= 2;
        for (int f = 0; f < n; f++)
        {
            perPart[f] = [];
            foreach (var (part, m) in model(f))
            {
                if (part.Hidden || part.Mesh.Positions.Count == 0 || (soPernas && !Perna(part.Name))) continue;
                float y = part.Mesh.Positions.Max(p => Vector3.Transform(p, m).Y);
                perPart[f][part.Id] = y;
            }
            if (perPart[f].Count == 0) return [];
        }
        // 27/10: só as pernas: cada uma medida a partir do ponto mais baixo dela no clipe (na malha da IA uma perna sai mais
        // curta e ficava sempre acima da outra, mesmo apoiada); nos personagens simétricos a ordem não muda
        if (soPernas)
        {
            var fundo = perPart.SelectMany(d => d).GroupBy(kv => kv.Key).ToDictionary(g => g.Key, g => g.Max(kv => kv.Value));
            foreach (var d in perPart)
                foreach (Guid k in d.Keys.ToList()) d[k] -= fundo[k];
        }
        for (int f = 0; f < n; f++)
        {
            var low = perPart[f].MaxBy(kv => kv.Value);
            lowestPart[f] = low.Key;
            lowestY[f] = low.Value;
        }
        var steps = new List<int>();
        Guid support = lowestPart[loop ? n - 1 : 0];
        // 28/10: no laço, uma volta de ensaio antes acha o pé que está mesmo apoiado na emenda (o mais baixo do último
        // quadro pode ter passado o outro por menos de 1 cm: a troca dele não era contada e o andar ficava com 1 passo)
        for (int volta = loop ? 0 : 1; volta < 2; volta++)
        {
            for (int f = 0; f < n; f++)
            {
                Guid cand = lowestPart[f];
                if (cand == support) continue;
                // troca só se o novo pé está mais baixo que o de apoio por mais de 1 cm (evita trocar à toa quando empatam)
                float supportY = perPart[f].TryGetValue(support, out float sy) ? sy : float.MinValue;
                if (lowestY[f] - supportY <= 0.01f) continue;
                support = cand;
                if (volta == 1 && (f > 0 || loop)) steps.Add(f);
            }
        }
        return [.. steps.Distinct().Order().Take(4)];
    }

    /// <summary>Lê characters/*.ps1char.json, converte e grava src/characters_data.c (vazio se não houver personagens).</summary>
    public static CharacterBuildResult Build(string projectDir)
    {
        var problems = new List<string>();
        var log = new List<string>();
        var chars = new List<BakedCharacter>();
        string dir = Path.Combine(projectDir, Folder);
        // o jogador (o chamado "Jogador" ou o primeiro com esse papel) leva os clipes dos filmes da aba 🎬 Filme 3D (item 54d)
        string? jogador = Filme3d.Filme3dPs1.Jogador(projectDir)?.Arquivo;
        if (Directory.Exists(dir))
        {
            foreach (string f in Directory.EnumerateFiles(dir, "*" + Extension).OrderBy(x => x, StringComparer.Ordinal))
            {
                try
                {
                    var (root, objs) = Load(f);
                    var filmes = Filme3d.Filme3dPs1.Clipes(projectDir, objs, root, problems, f == jogador);
                    BakedCharacter c = Bake(objs, root, problems, filmes);
                    if (chars.Any(x => x.Name == c.Name)) problems.Add($"Dois personagens com o nome '{c.Name}'.");
                    chars.Add(c);
                    int bytes = c.Clips.Sum(x => x.Keys.Length) * 16;
                    log.Add(string.Create(CultureInfo.InvariantCulture,
                        $"Personagem '{c.Name}': {c.Parts.Count} peças, {c.Triangles} triângulos, {c.Clips.Count} clipes ({string.Join(", ", c.Clips.Select(x => $"{x.Name} {x.Frames}q"))}), poses {bytes / 1024.0:0.0} KB."));
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
                {
                    problems.Add($"{Path.GetFileName(f)}: {ex.Message}");
                }
            }
        }
        // inimigos colocados nas cenas das salas também vão para o jogo (sem precisar gravar em characters/)
        var roomSets = new List<HashSet<string>>();
        if (WorldFile.TryLoadQuiet(projectDir, problems) is { } world)
        {
            foreach (WorldRoomDef room in world.Rooms)
            {
                string scene = Path.Combine(projectDir, room.Scene.Length > 0 ? room.Scene : WorldRoomDef.DefaultScenePath(room.Id));
                if (!File.Exists(scene)) continue;
                List<SceneObject> objs;
                try
                {
                    objs = SceneFile.Load(scene);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
                {
                    continue; // o WorldBuilder já reporta a cena ilegível
                }
                roomSets.Add([.. objs.Where(o => o.Clips != null && o.Profile is { Role: CharacterRole.Inimigo } && !o.Hidden).Select(o => o.Name)]);
                // os inimigos e os NPCs (Bloco 3: o neutro marcado como NPC; fica sempre na memória, como o jogador)
                foreach (SceneObject root in objs.Where(o => o.Clips != null && o.Profile is { Role: CharacterRole.Inimigo } or { Role: CharacterRole.Neutro, Npc: true }))
                {
                    if (chars.Any(c => c.Name == root.Name))
                    {
                        continue; // o primeiro com o nome vale (characters/ primeiro, depois as salas em ordem)
                    }
                    // 29/10: os filmes com o nome dele (o Filme 3D de um inimigo: "queimar", "morrer"...)
                    BakedCharacter c = Bake(objs, root, problems, Filme3d.Filme3dPs1.Clipes(projectDir, objs, root, problems, false));
                    chars.Add(c);
                    log.Add(string.Create(CultureInfo.InvariantCulture,
                        $"{(root.Profile is { Role: CharacterRole.Neutro, Npc: true } ? "NPC" : "Inimigo")} '{c.Name}' (sala {room.Id}): {c.Parts.Count} peças, {c.Triangles} triângulos, {c.Clips.Count} clipes."));
                }
            }
        }
        bool written = false;
        if (problems.Count == 0)
        {
            string path = Path.Combine(projectDir, "src", "characters_data.c");
            var sets = roomSets.Select(s => (IReadOnlyCollection<int>)[.. s.Select(n => chars.FindIndex(c => c.Name == n)).Where(i => i >= 0)]).ToList();
            List<BakedFace> faces = Faces(projectDir, chars, problems);
            List<BakedSkin> skins = Skins(projectDir, chars, faces, problems);
            if (problems.Count > 0) return new CharacterBuildResult(chars, problems, log, false);
            string code = Generate(chars, sets, faces, skins);
            foreach (BakedSkin s in skins)
            {
                int com = s.PartUv.Where(u => u != null).Sum(u => u!.Length / 6);
                log.Add($"Personagem '{chars[s.Character].Name}': o corpo com textura, {com} triângulos com textura em {s.PartUv.Count(u => u != null)} de {s.PartUv.Length} peças.");
            }
            foreach (BakedFace f in faces)
                log.Add($"Personagem '{chars[f.Character].Name}': o rosto com textura, {(chars[f.Character].Parts[f.Part].Triangles.Length - f.TriFirst)} triângulos e {f.Names.Length} expressões ({string.Join(", ", f.Names)}).");
            WriteBlobs(projectDir, chars, log);
            if (File.Exists(path))
            {
                string old = File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);
                if (!old.Contains(GeneratorMarker, StringComparison.Ordinal))
                {
                    problems.Add($"'{path}' não foi gerado pelo CharacterBuilder (sem o marcador) e foi preservado.");
                    return new CharacterBuildResult(chars, problems, log, false);
                }
                if (old == code)
                {
                    log.Add("Personagens: dados inalterados.");
                    return new CharacterBuildResult(chars, problems, log, false);
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, code);
            written = true;
            log.Add($"Personagens: {chars.Count} gravado(s) em src/characters_data.c.");
        }
        return new CharacterBuildResult(chars, problems, log, written);
    }

    private static string CString(string s) => CText.Literal(s);

    private static string Matrix(GteMatrix g) => string.Create(CultureInfo.InvariantCulture,
        $"{{ {{ {{{g.M[0]}, {g.M[1]}, {g.M[2]}}}, {{{g.M[3]}, {g.M[4]}, {g.M[5]}}}, {{{g.M[6]}, {g.M[7]}, {g.M[8]}}} }}, {{ {g.T[0]}, {g.T[1]}, {g.T[2]} }} }}");

    private static int U(float meters) => (int)MathF.Round(meters * WorldBuilder.UnitsPerMeter);

    /// <summary>F7: a tabela g_CharClipSons (CharClipSom: o clipe, o quadro na pose guardada, o tom e o som), em ordem de
    /// personagem e de clipe, até <see cref="CharacterProfile.ClipSoundsPorClipe"/> por clipe; sem sons, nada (a engine
    /// tem a tabela vazia).</summary>
    public static string ClipSoundsTable(IReadOnlyList<BakedCharacter> chars)
    {
        var linhas = new List<string>();
        for (int c = 0; c < chars.Count; c++)
        {
            for (int k = 0; k < chars[c].Clips.Count; k++)
            {
                BakedClip cl = chars[c].Clips[k];
                foreach (ClipSound s in (chars[c].Profile.ClipSounds ?? [])
                             .Where(s => string.Equals(s.Clip, cl.Name, StringComparison.OrdinalIgnoreCase)).Take(CharacterProfile.ClipSoundsPorClipe))
                {
                    linhas.Add(string.Create(CultureInfo.InvariantCulture,
                        $"    {{ &s_c{c}_clips[{k}], {CharPoseCodec.ToKey(s.Frame, cl.Step)}, {s.Cents}, \"{CString(s.Sound)}\" }},\n"));
                }
            }
        }
        if (linhas.Count == 0) return "";
        return string.Create(CultureInfo.InvariantCulture, $"/* F7: os sons nos quadros dos clipes */\nconst CharClipSom g_CharClipSons[{linhas.Count}] = {{\n")
               + string.Concat(linhas) + string.Create(CultureInfo.InvariantCulture, $"}};\nconst uint32_t g_CharClipSonsCount = {linhas.Count};\n");
    }

    /// <summary>CharProfile do C: velocidades em unidades/s, distâncias em unidades, tempo em milissegundos.</summary>
    private static string Profile(CharacterProfile p, int attackStep) => string.Create(CultureInfo.InvariantCulture,
        $"{{ {(int)p.Role}, {(int)p.Movement}, {p.Health}, {p.AttackDamage}, {CharPoseCodec.ToKey(p.AttackHitFrame, attackStep)}, {U(p.WalkSpeed)}, {U(p.RunSpeed)}, {U(p.SightRange)}, {U(p.AttackRange)}, {(int)MathF.Round(p.AttackCooldown * 1000)}, {U(p.FlyHeight)}, {U(p.HitRadius)}, {U(p.BodyHeight)}, {(int)MathF.Round(p.PoisonSeconds * 1000)} }}");

    /// <summary>Pasta dos dados dos personagens no projeto (vão para o CD em \ASSETS\CHARS).</summary>
    public const string BlobFolder = "chars";

    public static string BlobName(int index) => string.Create(CultureInfo.InvariantCulture, $"PERS{index:00}.CHR");

    /// <summary>
    /// Os dados de um personagem para o CD: cabeçalho de 16 bytes ("PCHR", versão 1, peças, clipes, tamanho) e, alinhados
    /// em 4, os vértices (SVECTOR, 8 bytes) e triângulos (RenderTri, 18 bytes) de cada peça e as poses (CharPose, 16
    /// bytes) de cada clipe, na ordem do characters.h. Devolve onde cada um começa (do início do arquivo) e a soma dos
    /// bytes depois do cabeçalho, que o jogo confere ao ler.
    /// </summary>
    public static (byte[] Data, uint[] PartOffsets, uint[] ClipOffsets, uint Checksum) Blob(BakedCharacter ch)
    {
        ArgumentNullException.ThrowIfNull(ch);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("PCHR"u8);
        w.Write((ushort)1);
        w.Write((ushort)ch.Parts.Count);
        w.Write((ushort)ch.Clips.Count);
        w.Write((ushort)0);
        w.Write(0u); // tamanho, preenchido no fim
        void Align()
        {
            while (ms.Position % 4 != 0) w.Write((byte)0);
        }
        var parts = new uint[ch.Parts.Count * 2];
        for (int p = 0; p < ch.Parts.Count; p++)
        {
            BakedPart part = ch.Parts[p];
            Align();
            parts[2 * p] = (uint)ms.Position;
            for (int i = 0; i < part.Vertices.Length; i += 3)
            {
                w.Write(part.Vertices[i]);
                w.Write(part.Vertices[i + 1]);
                w.Write(part.Vertices[i + 2]);
                w.Write((short)0);
            }
            Align();
            parts[2 * p + 1] = (uint)ms.Position;
            for (int ti = 0; ti < part.Triangles.Length; ti++)
            {
                var t = part.Triangles[ti];
                w.Write(t.I0);
                w.Write(t.I1);
                w.Write(t.I2);
                w.Write(t.R);
                w.Write(t.G);
                w.Write(t.B);
                w.Write(part.Faixas is { } fx ? fx[ti] : (byte)0); // a faixa da paleta (item 53f) no pad
                w.Write(t.Nx);
                w.Write(t.Ny);
                w.Write(t.Nz);
                w.Write((short)0);
            }
        }
        var clips = new uint[ch.Clips.Count];
        for (int k = 0; k < ch.Clips.Count; k++)
        {
            Align();
            clips[k] = (uint)ms.Position;
            foreach (CharPose q in ch.Clips[k].Keys)
            {
                w.Write(q.W);
                w.Write(q.X);
                w.Write(q.Y);
                w.Write(q.Z);
                w.Write(q.Tx);
                w.Write(q.Ty);
                w.Write(q.Tz);
                w.Write((short)0);
            }
        }
        Align();
        w.Flush();
        byte[] data = ms.ToArray();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), (uint)data.Length);
        uint sum = 0;
        for (int i = 16; i < data.Length; i++) sum += data[i];
        return (data, parts, clips, sum);
    }

    private static long Sectors(long bytes) => (bytes + 2047) / 2048 * 2048;

    /// <summary>
    /// Espaço dos personagens no jogo: os que não são inimigos (ficam sempre) + o maior grupo de inimigos de uma sala
    /// (ou o maior inimigo sozinho, se for maior), cada arquivo em setores inteiros (o CD lê setores de 2048).
    /// </summary>
    public static long PoolBytes(IReadOnlyList<BakedCharacter> chars, IReadOnlyList<IReadOnlyCollection<int>>? roomSets)
    {
        ArgumentNullException.ThrowIfNull(chars);
        long[] size = [.. chars.Select(c => Sectors(Blob(c).Data.Length))];
        long fixedPart = 0, single = 0;
        for (int i = 0; i < chars.Count; i++)
        {
            if (chars[i].Profile.Role == CharacterRole.Inimigo) single = Math.Max(single, size[i]);
            else fixedPart += size[i];
        }
        long rooms = 0;
        foreach (IReadOnlyCollection<int> set in roomSets ?? [])
        {
            rooms = Math.Max(rooms, set.Distinct().Where(i => i >= 0 && i < chars.Count && chars[i].Profile.Role == CharacterRole.Inimigo).Sum(i => size[i]));
        }
        return Math.Max(4, fixedPart + Math.Max(rooms, single));
    }

    /// <summary>Grava assets/chars/PERSnn.CHR (só os que mudaram) e apaga os que sobraram de personagens que saíram.</summary>
    private static void WriteBlobs(string projectDir, IReadOnlyList<BakedCharacter> chars, List<string> log)
    {
        string dir = Path.Combine(projectDir, "assets", BlobFolder);
        Directory.CreateDirectory(dir);
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        for (int c = 0; c < chars.Count; c++)
        {
            byte[] data = Blob(chars[c]).Data;
            string f = Path.Combine(dir, BlobName(c));
            keep.Add(f);
            total += data.Length;
            if (!File.Exists(f) || !File.ReadAllBytes(f).AsSpan().SequenceEqual(data)) File.WriteAllBytes(f, data);
        }
        foreach (string old in Directory.EnumerateFiles(dir, "*.CHR").Concat(Directory.EnumerateFiles(dir, "*.chr")).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!keep.Contains(old)) File.Delete(old);
        }
        if (chars.Count > 0) log.Add(string.Create(CultureInfo.InvariantCulture, $"Personagens no CD: {chars.Count} arquivo(s) em assets/{BlobFolder} ({total / 1024.0:0.0} KB), lidos quando precisa."));
    }

    /// <summary>Texto de src/characters_data.c (sem os grupos de inimigos por sala: o espaço cabe o maior inimigo).</summary>
    public static string Generate(IReadOnlyList<BakedCharacter> chars) => Generate(chars, null);

    /// <summary>
    /// Os rostos com textura (DT-233): para cada personagem com <see cref="CharacterProfile.RostoTextura"/>, a textura da
    /// biblioteca (o lugar dela na VRAM pelo <see cref="Textures.TexturePlan"/>), a peça "Cabeça" com os triângulos com UV
    /// no fim dela e a UV levada para a página.
    /// </summary>
    public static List<BakedFace> Faces(string projectDir, IReadOnlyList<BakedCharacter> chars, List<string> problems)
    {
        var r = new List<BakedFace>();
        if (!chars.Any(c => c.Profile.RostoTextura != null)) return r;
        Textures.TexturePlan plan = Textures.TexturePlan.Build(projectDir);
        for (int c = 0; c < chars.Count; c++)
        {
            BakedCharacter ch = chars[c];
            if (ch.Profile.RostoTextura is not { } nome) continue;
            string quem = $"Personagem '{ch.Name}'";
            if (plan.Find(nome) is not { } tex)
            {
                problems.Add($"{quem}: a textura do rosto '{nome}' não está na biblioteca (assets/textures/tex_{nome}.tim) ou ficou sem lugar na VRAM.");
                continue;
            }
            int part = ch.Parts.FindIndex(p => p.Name == "Cabeça" && p.Uv != null);
            if (part < 0)
            {
                problems.Add($"{quem}: o rosto com textura precisa da peça \"Cabeça\" com os triângulos do rosto (com UV).");
                continue;
            }
            TriangleUv?[] uv = ch.Parts[part].Uv!;
            int first = ch.Profile.RostoTriangulos is > 0 and var nr && nr <= uv.Length ? uv.Length - nr : Array.FindIndex(uv, u => u != null);
            if (uv.Skip(first).Any(u => u == null))
            {
                problems.Add($"{quem}: os triângulos do rosto têm de ficar no fim da peça \"Cabeça\" (refaça pelo editor de personagem).");
                continue;
            }
            string[] names = [.. ch.Profile.RostoExpressoes ?? ["neutro"]];
            int w = tex.Entry.Width, h = tex.Entry.Height, cell = ch.Profile.RostoCelula;
            if (cell <= 0 || names.Length * cell > w || tex.UOffset + w > 256)
            {
                problems.Add($"{quem}: a textura do rosto ({w}x{h}) não tem as {names.Length} células de {cell} texels numa página.");
                continue;
            }
            var bytes = new List<byte>();
            for (int t = first; t < uv.Length; t++)
            {
                TriangleUv q = uv[t]!.Value;
                foreach (System.Numerics.Vector2 v in new[] { q.A, q.B, q.C })
                {
                    bytes.Add((byte)(tex.UOffset + TriangleUv.ToByte(v.X, w)));
                    bytes.Add((byte)(tex.VOffset + TriangleUv.ToByte(v.Y, h)));
                }
            }
            uint soma = Producao.Editor.RostoPs1.SomaPixels(File.ReadAllBytes(tex.Entry.Path));
            r.Add(new BakedFace(c, part, first, [.. bytes], tex.Tsb, tex.Cba, cell, names, tex.CdPath, soma));
        }
        return r;
    }

    /// <summary>
    /// Os corpos com textura (27/10): para cada personagem com <see cref="CharacterProfile.CorpoTextura"/>, a textura da
    /// biblioteca (o lugar dela na VRAM pelo <see cref="Textures.TexturePlan"/>, numa página só) e a UV dos primeiros
    /// triângulos de cada peça que têm UV (até o 1º sem UV ou o rosto), levada para a página.
    /// </summary>
    public static List<BakedSkin> Skins(string projectDir, IReadOnlyList<BakedCharacter> chars, IReadOnlyList<BakedFace> faces, List<string> problems)
    {
        var r = new List<BakedSkin>();
        if (!chars.Any(c => c.Profile.CorpoTextura != null)) return r;
        Textures.TexturePlan plan = Textures.TexturePlan.Build(projectDir);
        for (int c = 0; c < chars.Count; c++)
        {
            BakedCharacter ch = chars[c];
            if (ch.Profile.CorpoTextura is not { } nome) continue;
            string quem = $"Personagem '{ch.Name}'";
            if (plan.Find(nome) is not { } tex)
            {
                problems.Add($"{quem}: a textura do corpo '{nome}' não está na biblioteca (assets/textures/tex_{nome}.tim) ou ficou sem lugar na VRAM.");
                continue;
            }
            int w = tex.Entry.Width, h = tex.Entry.Height, pagina = 64 * (16 / Math.Max(4, tex.Entry.Bpp));
            if (tex.UOffset + w > pagina || tex.VOffset + h > 256)
            {
                problems.Add($"{quem}: a textura do corpo ({w}x{h}, {tex.Entry.Bpp} bits) não cabe numa página da VRAM ({pagina}x256 texels).");
                continue;
            }
            var uvs = new byte[]?[ch.Parts.Count];
            for (int p = 0; p < ch.Parts.Count; p++)
            {
                TriangleUv?[]? uv = ch.Parts[p].Uv;
                BakedFace? f = faces.FirstOrDefault(x => x.Character == c && x.Part == p);
                int lim = f?.TriFirst ?? ch.Parts[p].Triangles.Length;
                int fim = 0;
                while (uv != null && fim < lim && uv[fim] != null) fim++;
                if (uv == null || fim == 0) continue; // a peça fica lisa
                var bytes = new byte[fim * 6];
                for (int t = 0; t < fim; t++)
                {
                    TriangleUv q = uv[t]!.Value;
                    int k = t * 6;
                    foreach (System.Numerics.Vector2 v in new[] { q.A, q.B, q.C })
                    {
                        bytes[k++] = (byte)(tex.UOffset + TriangleUv.ToByte(v.X, w));
                        bytes[k++] = (byte)(tex.VOffset + TriangleUv.ToByte(v.Y, h));
                    }
                }
                uvs[p] = bytes;
            }
            if (uvs.All(u => u == null))
            {
                problems.Add($"{quem}: a textura do corpo pede triângulos com UV no começo das peças, e nenhuma peça tem.");
                continue;
            }
            byte[] timBytes = File.ReadAllBytes(tex.Entry.Path);
            uint soma = Producao.Editor.RostoPs1.SomaPixels(timBytes);
            var remendos = new List<BakedSkinPatch>();
            foreach ((string vnome, string png) in ch.Profile.CorpoVariantes ?? new Dictionary<string, string>())
            {
                string arq = Path.IsPathRooted(png) ? png : Path.Combine(projectDir, png);
                if (SkinPatch(timBytes, arq, vnome, out string? erro) is { } rem) remendos.Add(rem);
                else problems.Add($"{quem}: a variação da pele '{vnome}' ({png}): {erro}.");
            }
            r.Add(new BakedSkin(c, tex.Tsb, tex.Cba, tex.CdPath, soma, uvs) { Patches = remendos });
        }
        return r;
    }

    /// <summary>O maior remendo de pele (palavras de 16 bits): o character.c guarda o original num espaço deste tamanho.</summary>
    public const int MaxSkinPatchWords = 2048;

    /// <summary>
    /// A variação da pele (29/10): a imagem <paramref name="png"/>, do tamanho da TIM da pele, levada para a paleta dela
    /// (a cor mais perto; o pixel transparente ou da mesma cor fica como está), e o retângulo que muda, alinhado às
    /// unidades de 16 bits da VRAM. null com o motivo quando a imagem não serve.
    /// </summary>
    public static BakedSkinPatch? SkinPatch(byte[] tim, string png, string name, out string? erro)
    {
        erro = null;
        if (tim.Length < 8 || BitConverter.ToUInt32(tim, 0) != Assets.Textures.TimTextureCompiler.TimMagic)
        {
            erro = "a TIM da pele não abre";
            return null;
        }
        uint flag = BitConverter.ToUInt32(tim, 4);
        int bpp = (flag & 7) switch { 0 => 4, 1 => 8, _ => 0 };
        if (bpp == 0 || (flag & 8) == 0)
        {
            erro = "a pele não é uma TIM de 4 ou 8 bits com paleta";
            return null;
        }
        int pos = 8;
        int clutLen = (int)BitConverter.ToUInt32(tim, pos);
        int nCores = BitConverter.ToUInt16(tim, pos + 8) * BitConverter.ToUInt16(tim, pos + 10);
        var cores = new ushort[nCores];
        for (int i = 0; i < nCores; i++) cores[i] = BitConverter.ToUInt16(tim, pos + 12 + i * 2);
        pos += clutLen;
        int unidades = BitConverter.ToUInt16(tim, pos + 8), linhas = BitConverter.ToUInt16(tim, pos + 10);
        int porUnidade = 16 / bpp, largura = unidades * porUnidade;
        var palavras = new ushort[unidades * linhas];
        for (int i = 0; i < palavras.Length; i++) palavras[i] = BitConverter.ToUInt16(tim, pos + 12 + i * 2);
        if (!File.Exists(png))
        {
            erro = "a imagem não existe";
            return null;
        }
        using SkiaSharp.SKBitmap? bmp = SkiaSharp.SKBitmap.Decode(png);
        if (bmp == null || bmp.Width != largura || bmp.Height != linhas)
        {
            erro = bmp == null ? "a imagem não abre" : $"a imagem tem {bmp.Width}x{bmp.Height} e a pele {largura}x{linhas}";
            return null;
        }
        int Indice(int x, int y) => (palavras[y * unidades + x / porUnidade] >> (x % porUnidade * bpp)) & ((1 << bpp) - 1);
        static (int R, int G, int B) Rgb(ushort c) => ((c & 31) * 255 / 31, ((c >> 5) & 31) * 255 / 31, ((c >> 10) & 31) * 255 / 31);
        var novas = (ushort[])palavras.Clone();
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
        for (int y = 0; y < linhas; y++)
            for (int x = 0; x < largura; x++)
            {
                SkiaSharp.SKColor p = bmp.GetPixel(x, y);
                if (p.Alpha < 128) continue;
                int velho = Indice(x, y);
                (int R, int G, int B) cv = Rgb(cores[velho]);
                if (Math.Abs(cv.R - p.Red) <= 8 && Math.Abs(cv.G - p.Green) <= 8 && Math.Abs(cv.B - p.Blue) <= 8) continue;
                int melhor = velho, dist = int.MaxValue;
                for (int k = 0; k < Math.Min(nCores, 1 << bpp); k++)
                {
                    if (cores[k] == 0) continue; // a cor 0x0000 é o transparente da GPU
                    (int R, int G, int B) q = Rgb(cores[k]);
                    int d = (q.R - p.Red) * (q.R - p.Red) + (q.G - p.Green) * (q.G - p.Green) + (q.B - p.Blue) * (q.B - p.Blue);
                    if (d < dist)
                    {
                        dist = d;
                        melhor = k;
                    }
                }
                if (melhor == velho) continue;
                int w = y * unidades + x / porUnidade, sh = x % porUnidade * bpp;
                novas[w] = (ushort)((novas[w] & ~(((1 << bpp) - 1) << sh)) | (melhor << sh));
                x0 = Math.Min(x0, x / porUnidade);
                x1 = Math.Max(x1, x / porUnidade);
                y0 = Math.Min(y0, y);
                y1 = Math.Max(y1, y);
            }
        if (x1 < 0)
        {
            erro = "a imagem é igual à pele (nada muda)";
            return null;
        }
        // a área em número par de palavras: o DMA da GPU anda de 32 em 32 bits, e meia palavra a mais entra na fila de
        // comandos da GPU e a trava (o LoadImage/StoreImage do character.c)
        if ((x1 - x0 + 1) * (y1 - y0 + 1) % 2 != 0)
        {
            if (x1 + 1 < unidades) x1++;
            else if (x0 > 0) x0--;
            else if (y1 + 1 < linhas) y1++;
            else if (y0 > 0) y0--;
        }
        int ru = x1 - x0 + 1, rh = y1 - y0 + 1;
        if (ru * rh > MaxSkinPatchWords)
        {
            erro = $"o retângulo que muda tem {ru * rh} palavras de 16 bits (até {MaxSkinPatchWords}: mude só o pedaço da pele que precisa)";
            return null;
        }
        var ret = new ushort[ru * rh];
        var orig = new ushort[ru * rh];
        for (int y = 0; y < rh; y++)
            for (int x = 0; x < ru; x++)
            {
                ret[y * ru + x] = novas[(y0 + y) * unidades + x0 + x];
                orig[y * ru + x] = palavras[(y0 + y) * unidades + x0 + x];
            }
        uint soma = 0;
        foreach (ushort v in novas) soma += v;
        return new BakedSkinPatch(name, x0, y0, ru, rh, ret, soma) { Original = orig };
    }

    /// <summary>Texto de src/characters_data.c: a tabela dos personagens (os dados vão para o CD) e o espaço para ler.</summary>
    public static string Generate(IReadOnlyList<BakedCharacter> chars, IReadOnlyList<IReadOnlyCollection<int>>? roomSets) => Generate(chars, roomSets, []);

    public static string Generate(IReadOnlyList<BakedCharacter> chars, IReadOnlyList<IReadOnlyCollection<int>>? roomSets, IReadOnlyList<BakedFace> faces) =>
        Generate(chars, roomSets, faces, []);

    public static string Generate(IReadOnlyList<BakedCharacter> chars, IReadOnlyList<IReadOnlyCollection<int>>? roomSets, IReadOnlyList<BakedFace> faces,
        IReadOnlyList<BakedSkin> skins)
    {
        ArgumentNullException.ThrowIfNull(chars);
        CultureInfo ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("/*\n * ").Append(GeneratorMarker).Append(".\n");
        sb.Append(" * Não edite: vem dos arquivos .ps1char.json da pasta characters (Viewport 3D do Studio). Tipos em include/characters.h.\n");
        sb.Append(" * Os vértices, triângulos e poses vão para o CD (\\ASSETS\\CHARS\\PERSnn.CHR); aqui fica a tabela, onde cada um começa no\n");
        sb.Append(" * arquivo e o espaço para ler (character.c). Vértices em unidades do mundo (1 m = 1024); poses em quatérnio + posição.\n */\n");
        sb.Append("/* NormalClip vem do ps1_libgte.h; a versão inline do psxgte.h conflitaria */\n");
        sb.Append("#define _PSXGTE_NO_INLINE_NORMALCLIP 1\n#include \"characters.h\"\n\n");
        for (int c = 0; c < chars.Count; c++)
        {
            BakedCharacter ch = chars[c];
            var (blob, partOffs, clipOffs, _) = Blob(ch);
            sb.Append(ci, $"/* ---- {ch.Name.Replace("*/", "* /", StringComparison.Ordinal)}: {BlobName(c)}, {blob.Length} bytes ---- */\n");
            sb.Append(ci, $"static CharPart s_c{c}_parts[] = {{\n");
            for (int p = 0; p < ch.Parts.Count; p++)
            {
                sb.Append(ci, $"    {{ \"{CString(ch.Parts[p].Name)}\", NULL, {ch.Parts[p].Vertices.Length / 3}, {ch.Parts[p].Triangles.Length}, NULL }},\n");
            }
            sb.Append("};\n");
            sb.Append(ci, $"static const uint32_t s_c{c}_part_offs[] = {{ {string.Join(", ", partOffs)} }}; /* vértices e triângulos de cada peça */\n");
            sb.Append(ci, $"static const uint32_t s_c{c}_clip_offs[] = {{ {string.Join(", ", clipOffs)} }}; /* poses de cada clipe */\n");
            sb.Append(ci, $"static CharClip s_c{c}_clips[] = {{\n");
            for (int k = 0; k < ch.Clips.Count; k++)
            {
                BakedClip cl = ch.Clips[k];
                int[] keySteps = [.. cl.Steps.Select(f => CharPoseCodec.ToKey(f, cl.Step)).Distinct()];
                int[] st = [.. keySteps, 0, 0, 0, 0];
                sb.Append(ci, $"    {{ \"{CString(cl.Name)}\", {CharPoseCodec.KeyCount(cl.Frames, cl.Step)}, {(cl.Loop ? 1 : 0)}, {CharPoseCodec.Fps(cl.Step)}, {keySteps.Length}, {{ {st[0]}, {st[1]}, {st[2]}, {st[3]} }}, NULL }},\n");
            }
            sb.Append("};\n\n");
        }
        if (chars.Count == 0)
        {
            sb.Append("/* nenhum personagem em characters/: o jogo desenha o bloco no lugar do jogador */\n");
            sb.Append("const CharModel g_Characters[1] = { { \"\", 0, 0, 0, 0, { 0 } } };\n");
            sb.Append("const CharData g_CharData[1] = { { \"\", 0, 0, 0, 0, 0, 0, 0 } };\n");
            sb.Append("uint8_t g_CharLoaded[1];\n");
        }
        else
        {
            sb.Append(ci, $"const CharModel g_Characters[{chars.Count}] = {{\n");
            for (int c = 0; c < chars.Count; c++)
            {
                sb.Append(ci, $"    {{ \"{CString(chars[c].Name)}\", {chars[c].Parts.Count}, {chars[c].Clips.Count}, s_c{c}_parts, s_c{c}_clips, {Profile(chars[c].Profile, chars[c].Clips.FirstOrDefault(x => x.Name == "atacar")?.Step ?? 2)} }},\n");
            }
            sb.Append("};\n");
            // as variações de cor por faixa (item 53f): só os personagens que têm; sem nenhum, nada (os símbolos são fracos)
            var conjuntos = new List<string>();
            for (int c = 0; c < chars.Count; c++)
            {
                if (Tintas(chars[c]) is not { } tintas) continue;
                sb.Append(ci, $"static const CharBandTint s_c{c}_pal[{tintas.Length}] = {{ {string.Join(", ", tintas.Select(t => $"{{ {t.R}, {t.G}, {t.B}, {(t.On ? 1 : 0)}, {t.InvLum}, 0 }}"))} }};\n");
                string chk = "NULL";
                if (ConferenciaPaleta(chars[c], tintas) is { } k)
                {
                    sb.Append(ci, $"static const CharBandCheck s_c{c}_palchk = {{ {k.Paleta}, {k.Peca}, {k.Tri}, {k.R}, {k.G}, {k.B}, 0 }};\n");
                    chk = $"&s_c{c}_palchk";
                }
                conjuntos.Add($"    {{ {c}, {tintas.Length / Faixas}, s_c{c}_pal, {chk} }},");
            }
            if (conjuntos.Count > 0)
            {
                sb.Append(ci, $"const CharPaletteSet g_CharPalettes[{conjuntos.Count}] = {{\n{string.Join("\n", conjuntos)}\n");
                sb.Append(ci, $"}};\nconst uint32_t g_CharPaletteSetCount = {conjuntos.Count};\n");
            }
            else sb.Append("/* nenhum personagem com variações de cor por faixa (item 53f) */\n");
            // os rostos com textura (DT-233): só os personagens que têm; sem nenhum, nada (os símbolos são fracos)
            if (faces.Count > 0)
            {
                for (int i = 0; i < faces.Count; i++)
                {
                    BakedFace f = faces[i];
                    sb.Append(ci, $"static const uint8_t s_face{i}_uv[{f.Uv.Length}] = {{ {string.Join(", ", f.Uv)} }};\n");
                    sb.Append(ci, $"static const char *const s_face{i}_names[{f.Names.Length}] = {{ {string.Join(", ", f.Names.Select(n => $"\"{CString(n)}\""))} }};\n");
                }
                sb.Append(ci, $"const CharFace g_CharFaces[{faces.Count}] = {{\n");
                for (int i = 0; i < faces.Count; i++)
                {
                    BakedFace f = faces[i];
                    sb.Append(ci, $"    {{ {f.Character}, {f.Part}, {f.Names.Length}, {f.Cell}, {f.TriFirst}, {f.Tpage}, {f.Clut}, s_face{i}_uv, \"{CString(f.CdPath)}\", s_face{i}_names, {f.PixelSum}u }},\n");
                }
                sb.Append(ci, $"}};\nconst uint32_t g_CharFaceCount = {faces.Count};\n");
            }
            else sb.Append("/* nenhum personagem com o rosto com textura (DT-233) */\n");
            // os corpos com textura (27/10): só os personagens que têm; sem nenhum, nada (os símbolos são fracos)
            if (skins.Count > 0)
            {
                for (int i = 0; i < skins.Count; i++)
                {
                    BakedSkin s = skins[i];
                    for (int p = 0; p < s.PartUv.Length; p++)
                        if (s.PartUv[p] is { } u)
                            sb.Append(ci, $"static const uint8_t s_skin{i}_p{p}[{u.Length}] = {{ {string.Join(", ", u)} }};\n");
                    sb.Append(ci, $"static const uint8_t *const s_skin{i}_uv[{s.PartUv.Length}] = {{ {string.Join(", ", s.PartUv.Select((u, p) => u == null ? "NULL" : $"s_skin{i}_p{p}"))} }};\n");
                    sb.Append(ci, $"static const uint16_t s_skin{i}_n[{s.PartUv.Length}] = {{ {string.Join(", ", s.PartUv.Select(u => u == null ? 0 : u.Length / 6))} }};\n");
                }
                sb.Append(ci, $"const CharSkin g_CharSkins[{skins.Count}] = {{\n");
                for (int i = 0; i < skins.Count; i++)
                {
                    BakedSkin s = skins[i];
                    sb.Append(ci, $"    {{ {s.Character}, {s.PartUv.Length}, {s.Tpage}, {s.Clut}, s_skin{i}_uv, s_skin{i}_n, \"{CString(s.CdPath)}\", {s.PixelSum}u }},\n");
                }
                sb.Append(ci, $"}};\nconst uint32_t g_CharSkinCount = {skins.Count};\n");
                // as variações da pele (29/10): só o retângulo que muda; sem nenhuma, nada (os símbolos são fracos)
                var remendos = skins.SelectMany(s => s.Patches.Select(p => (s.Character, P: p))).ToList();
                if (remendos.Count > 0)
                {
                    for (int i = 0; i < remendos.Count; i++)
                    {
                        sb.Append(ci, $"static const uint16_t s_skinvar{i}[{remendos[i].P.Words.Length}] = {{ {string.Join(", ", remendos[i].P.Words)} }};\n");
                        sb.Append(ci, $"static const uint16_t s_skinorig{i}[{remendos[i].P.Original.Length}] = {{ {string.Join(", ", remendos[i].P.Original)} }};\n");
                    }
                    sb.Append(ci, $"const CharSkinPatch g_CharSkinPatches[{remendos.Count}] = {{\n");
                    for (int i = 0; i < remendos.Count; i++)
                    {
                        BakedSkinPatch p = remendos[i].P;
                        sb.Append(ci, $"    {{ {remendos[i].Character}, \"{CString(p.Name)}\", {p.X}, {p.Y}, {p.W}, {p.H}, s_skinvar{i}, s_skinorig{i}, {p.Sum}u }},\n");
                    }
                    sb.Append(ci, $"}};\nconst uint32_t g_CharSkinPatchCount = {remendos.Count};\n");
                }
            }
            else sb.Append("/* nenhum personagem com o corpo com textura */\n");
            // as pernas do IK dos pés (DT-190): no executável, o .CHR do CD não muda; sem nenhuma, nada (os símbolos são fracos)
            var pernas = Enumerable.Range(0, chars.Count).Where(c => chars[c].Legs.Count > 0).ToList();
            if (pernas.Count > 0)
            {
                sb.Append("/* as pernas do IK dos pés (DT-190): a coxa, a canela e a sola no espaço da canela (unidades) */\n");
                sb.Append(ci, $"const CharLegSet g_CharLegs[{pernas.Count}] = {{\n");
                foreach (int c in pernas)
                {
                    var l = chars[c].Legs.Take(4).Select(x => $"{{ {x.Thigh}, {x.Shin}, {{ {x.SoleX}, {x.SoleY}, {x.SoleZ} }} }}").ToList();
                    while (l.Count < 4) l.Add("{ 0, 0, { 0, 0, 0 } }");
                    sb.Append(ci, $"    {{ {c}, {Math.Min(4, chars[c].Legs.Count)}, {{ {string.Join(", ", l)} }} }},\n");
                }
                sb.Append(ci, $"}};\nconst uint32_t g_CharLegSetCount = {pernas.Count};\n");
            }
            else sb.Append("/* nenhum personagem com pernas para o IK dos pés (DT-190) */\n");
            sb.Append("/* onde ler cada um: arquivo do CD, tamanho, soma dos bytes depois do cabeçalho, fica sempre (não é inimigo) */\n");
            sb.Append(ci, $"const CharData g_CharData[{chars.Count}] = {{\n");
            for (int c = 0; c < chars.Count; c++)
            {
                var (blob, _, _, sum) = Blob(chars[c]);
                int permanent = chars[c].Profile.Role == CharacterRole.Inimigo ? 0 : 1;
                sb.Append(ci, $"    {{ \"\\\\ASSETS\\\\CHARS\\\\{BlobName(c)};1\", {blob.Length}, {sum}u, {permanent}, s_c{c}_parts, s_c{c}_part_offs, s_c{c}_clips, s_c{c}_clip_offs }},\n");
            }
            sb.Append("};\n");
            sb.Append(ci, $"uint8_t g_CharLoaded[{chars.Count}];\n");
        }
        long pool = PoolBytes(chars, roomSets);
        sb.Append(ci, $"/* espaço para ler: quem fica sempre + o maior grupo de inimigos de uma sala (setores inteiros) */\n");
        sb.Append(ci, $"uint8_t g_CharPool[{pool}] __attribute__((aligned(4)));\n");
        sb.Append(ci, $"const uint32_t g_CharPoolBytes = {pool};\n");
        sb.Append(ci, $"const uint32_t g_CharacterCount = {chars.Count};\n");
        sb.Append(ClipSoundsTable(chars));
        sb.Append(PoseCheck(chars));
        return sb.ToString();
    }

    /// <summary>
    /// Conferência do autoteste (CHARTEST): a matriz que o Studio calculou (30/s, sem compressão) para 2 quadros do
    /// 1º personagem — um quadro guardado (pose k) e o quadro do meio (entre k e k+1, que o PS1 interpola) — para o PS1
    /// comparar com a que ele monta do quatérnio.
    /// </summary>
    /// <summary>As faixas da paleta no PS1 (pele, olhos, cabelo, roupa 1, roupa 2).</summary>
    public const int Faixas = 5;

    /// <summary>Uma entrada do CharBandTint do jogo: a cor nova da faixa, se ela troca e 65536 / o brilho médio da faixa.</summary>
    public readonly record struct Tinta(byte R, byte G, byte B, bool On, ushort InvLum);

    /// <summary>O brilho de uma cor como o PS1 calcula: (r*77 + g*150 + b*29) >> 8.</summary>
    public static int Brilho(int r, int g, int b) => (r * 77 + g * 150 + b * 29) >> 8;

    /// <summary>
    /// A cor do triângulo com a variação (a mesma conta inteira do RoomRender_BandColor do PS1): a cor nova da faixa vezes
    /// o brilho do triângulo sobre o brilho médio da faixa.
    /// </summary>
    public static (byte R, byte G, byte B) CorDaFaixa(byte r, byte g, byte b, byte faixa, IReadOnlyList<Tinta>? tintas, int inicio = 0)
    {
        if (tintas == null || faixa == 0 || faixa > Faixas) return (r, g, b);
        Tinta k = tintas[inicio + faixa - 1];
        if (!k.On) return (r, g, b);
        uint q = ((uint)Brilho(r, g, b) * k.InvLum) >> 8;
        static byte C(uint v) => (byte)Math.Min(255u, v);
        return (C((k.R * q) >> 8), C((k.G * q) >> 8), C((k.B * q) >> 8));
    }

    /// <summary>As tintas de todas as variações do personagem (paleta após paleta, <see cref="Faixas"/> cada); null = não tem.</summary>
    public static Tinta[]? Tintas(BakedCharacter ch)
    {
        if (ch.Profile.Paletas is not { Count: > 0 } pals) return null;
        // o brilho médio de cada faixa (a média das cores dos triângulos dela)
        var inv = new ushort[Faixas];
        for (int f = 1; f <= Faixas; f++)
        {
            long sr = 0, sg = 0, sb = 0, n = 0;
            foreach (BakedPart p in ch.Parts)
                for (int t = 0; t < p.Triangles.Length; t++)
                    if (p.Faixas is { } fx && fx[t] == f)
                    {
                        sr += p.Triangles[t].R;
                        sg += p.Triangles[t].G;
                        sb += p.Triangles[t].B;
                        n++;
                    }
            int lum = n == 0 ? 0 : Brilho((int)(sr / n), (int)(sg / n), (int)(sb / n));
            inv[f - 1] = lum <= 0 ? (ushort)0 : (ushort)Math.Min(65535, 65536 / lum);
        }
        var r = new Tinta[pals.Count * Faixas];
        for (int k = 0; k < pals.Count; k++)
            for (int f = 0; f < Faixas; f++)
            {
                int c = pals[k][f];
                r[k * Faixas + f] = c < 0 || inv[f] == 0 ? new Tinta(0, 0, 0, false, inv[f]) : new Tinta((byte)(c >> 16), (byte)(c >> 8), (byte)c, true, inv[f]);
            }
        return r;
    }

    /// <summary>A conferência do PALETATEST: o 1º triângulo que muda de cor na variação 1, e a cor nova.</summary>
    public static (int Paleta, int Peca, int Tri, byte R, byte G, byte B)? ConferenciaPaleta(BakedCharacter ch, Tinta[] tintas)
    {
        for (int p = 0; p < ch.Parts.Count; p++)
        {
            BakedPart part = ch.Parts[p];
            if (part.Faixas == null) continue;
            for (int t = 0; t < part.Triangles.Length; t++)
            {
                var tr = part.Triangles[t];
                var nova = CorDaFaixa(tr.R, tr.G, tr.B, part.Faixas[t], tintas);
                if (nova != (tr.R, tr.G, tr.B)) return (1, p, t, nova.R, nova.G, nova.B);
            }
        }
        return null;
    }

    private static string PoseCheck(IReadOnlyList<BakedCharacter> chars)
    {
        CultureInfo ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("\n/* conferência: personagem, clipe, pose, peça, fração (Q12) e a matriz original do Studio */\n");
        BakedCharacter? ch = chars.FirstOrDefault(c => c.Clips.Any(k => k.Frames >= 10 && k.Step == 2) && c.Parts.Count > 1);
        // o clipe e a peça que mais giram entre os quadros 6 e 8 (o teste vale mais onde a interpolação trabalha)
        int clip = -1, part = 1, best = -1;
        const int key = 3;
        for (int k = 0; ch != null && k < ch.Clips.Count; k++)
        {
            if (ch.Clips[k].Frames < 10 || ch.Clips[k].Step != 2) continue;
            for (int p = 0; p < ch.Parts.Count; p++)
            {
                GteMatrix a = ch.Clips[k].Poses[2 * key * ch.Parts.Count + p], b = ch.Clips[k].Poses[(2 * key + 2) * ch.Parts.Count + p];
                int d = CharPoseCodec.Difference(a, b).Rotation;
                if (d > best)
                {
                    (best, clip, part) = (d, k, p);
                }
            }
        }
        if (ch == null || clip < 0)
        {
            sb.Append("const CharPoseCheck g_CharPoseCheck[2] = { { 255, 0, 0, 0, 0, { { { 0 } }, { 0 } } }, { 255, 0, 0, 0, 0, { { { 0 } }, { 0 } } } };\n");
            return sb.ToString();
        }
        int c0 = chars.ToList().IndexOf(ch), parts = ch.Parts.Count;
        BakedClip cl = ch.Clips[clip];
        sb.Append("const CharPoseCheck g_CharPoseCheck[2] = {\n");
        foreach (var (frac, frame) in new[] { (0, 2 * key), (2048, 2 * key + 1) })
        {
            sb.Append(ci, $"    {{ {c0}, {clip}, {key}, {part}, {frac}, {Matrix(cl.Poses[frame * parts + part])} }},\n");
        }
        sb.Append("};\n");
        return sb.ToString();
    }
}
