using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>Uma cadeia de dois ossos do personagem: a peça de cima (braço, coxa) e a de baixo (antebraço, canela).</summary>
public sealed record IkChain(SceneObject Upper, SceneObject Lower);

/// <summary>Um grupo de peças do personagem (as "coleções de ossos" do Blender): o nome e as peças.</summary>
public sealed record PartGroup(string Name, IReadOnlyList<SceneObject> Parts);

/// <summary>
/// Ferramentas de pose dos personagens de peças rígidas (item 5 das ferramentas estilo Blender, 04/11/2026). Tudo é só
/// para o editor: o resultado vira chave (I) e o jogo recebe as matrizes já calculadas como sempre, sem custo novo no
/// console.
/// <list type="bullet">
/// <item><b>IK de dois ossos</b> (<see cref="SolveTwoBone"/>): a ponta do antebraço ou da canela vai até um ponto e o
/// braço e o antebraço (ou a coxa e a canela) giram para chegar lá, dobrando no mesmo lado em que já estavam dobrados
/// (o cotovelo não vira ao contrário). É a lei dos cossenos, a mesma do ik.c do PS2 e do IK dos pés do PS1.</item>
/// <item><b>Copiar e colar espelhado</b> (<see cref="CopyPose"/>, <see cref="PastePose"/>): a pose da peça esquerda vai
/// para a direita e vice-versa (os nomes terminados em E/D, Esquerdo/Direito, L/R, Left/Right); a peça do meio espelha
/// nela mesma. Com isso o passo do andar se faz pela metade: a pose do quadro 0, espelhada, é a do meio do ciclo.</item>
/// <item><b>Grupos</b> (<see cref="Groups"/>): cabeça e tronco, braço esquerdo, braço direito, perna esquerda e perna
/// direita, achados pela hierarquia (não pelo nome), para escolher um membro inteiro de uma vez.</item>
/// </list>
/// </summary>
public static class CharacterPose
{
    private const float Eps = 1e-5f;

    /// <summary>
    /// A cadeia que termina na peça: ela (a de baixo) e o pai (a de cima), quando o pai tem só esse filho e o avô tem
    /// mais de um (o braço preso no tronco junto com a cabeça, a coxa presa no quadril junto com o tronco). Assim a arma
    /// presa no antebraço não vira uma cadeia antebraço-arma. Null se a peça não é ponta de membro.
    /// </summary>
    public static IkChain? ChainOf(SceneDocument doc, SceneObject part)
    {
        if (part.ParentId is not { } up || doc.Find(up) is not { } upper || upper.ParentId is not { } gp) return null;
        if (upper.Clips != null || doc.Find(gp) is null) return null; // o pai é a raiz do personagem
        if (doc.Objects.Count(o => o.ParentId == upper.Id) != 1) return null;
        if (doc.Objects.Count(o => o.ParentId == gp) < 2) return null;
        return new IkChain(upper, part);
    }

    /// <summary>A cadeia da peça ou de quem ela está presa (arma/mão/dedo leva ao antebraço), subindo até 5 níveis.</summary>
    public static IkChain? ChainFor(SceneDocument doc, SceneObject part)
    {
        SceneObject? cur = part;
        for (int i = 0; i < 6 && cur != null; i++)
        {
            if (ChainOf(doc, cur) is { } c) return c;
            cur = cur.ParentId is { } p ? doc.Find(p) : null;
        }
        return null;
    }

    /// <summary>
    /// A ponta da peça no espaço dela: o meio dos vértices do fim da peça, medido ao longo do eixo dela (da junta para o
    /// meio da malha): o punho no fim do antebraço, o tornozelo no fim da canela (numa caixa, o centro da face de baixo,
    /// não um canto; a bota avançada não puxa a ponta para o dedo). Sem malha, null.
    /// </summary>
    public static Vector3? TipLocal(SceneObject part)
    {
        IReadOnlyList<Vector3> pos = part.Mesh.Positions;
        if (pos.Count == 0) return null;
        Vector3 meio = Vector3.Zero;
        foreach (Vector3 p in pos) meio += p;
        meio /= pos.Count;
        if (meio.LengthSquared() <= Eps) return null;
        Vector3 eixo = Vector3.Normalize(meio);
        float max = float.MinValue;
        foreach (Vector3 p in pos) max = MathF.Max(max, Vector3.Dot(p, eixo));
        if (max <= 0) return null;
        Vector3 soma = Vector3.Zero;
        int n = 0;
        foreach (Vector3 p in pos)
        {
            if (Vector3.Dot(p, eixo) < max * 0.95f) continue;
            soma += p;
            n++;
        }
        Vector3 fim = soma / n;
        Vector3 tip = eixo * Vector3.Dot(fim, eixo); // no eixo, na altura do fim
        return tip.LengthSquared() > Eps ? tip : null;
    }

    /// <summary>A ponta da peça no mundo (ver <see cref="TipLocal"/>).</summary>
    public static Vector3? TipWorld(SceneDocument doc, SceneObject part) =>
        TipLocal(part) is { } t ? Vector3.Transform(t, doc.WorldMatrix(part)) : null;

    /// <summary>
    /// Gira a peça de cima e a de baixo da cadeia para a ponta chegar ao alvo (no mundo). Longe demais, o membro estica
    /// na direção do alvo; perto demais, dobra o máximo. Não grava no histórico (quem chama faz o Checkpoint uma vez
    /// antes de arrastar). Devolve a distância que sobrou entre a ponta e o alvo (0 = chegou).
    /// </summary>
    public static float SolveTwoBone(SceneDocument doc, IkChain chain, Vector3 target) =>
        SolveTwoBone(doc, chain, target, null);

    public static float SolveTwoBone(SceneDocument doc, IkChain chain, Vector3 target, SceneObject? effector)
    {
        SceneObject u = chain.Upper, l = chain.Lower;
        Matrix4x4 wu = doc.WorldMatrix(u), wl = doc.WorldMatrix(l);
        Vector3 tipLocal;
        if (effector != null && effector.Id != l.Id)
        {
            if (!Matrix4x4.Invert(wl, out Matrix4x4 invL)) return float.NaN;
            Vector3 effW = TipWorld(doc, effector) ?? doc.WorldPosition(effector);
            tipLocal = Vector3.Transform(effW, invL);
            if (tipLocal.LengthSquared() <= Eps) return float.NaN;
        }
        else if (TipLocal(l) is { } tl)
        {
            tipLocal = tl;
        }
        else
        {
            return float.NaN;
        }
        Vector3 s = wu.Translation, k = wl.Translation, e = Vector3.Transform(tipLocal, wl);
        float a = Vector3.Distance(s, k), b = Vector3.Distance(k, e);
        if (a < Eps || b < Eps) return Vector3.Distance(e, target);
        Vector3 toT = target - s;
        float dist = toT.Length();
        if (dist < Eps) return Vector3.Distance(e, target);
        Vector3 dir = toT / dist;
        float d = Math.Clamp(dist, MathF.Abs(a - b) + 1e-4f, a + b - 1e-4f);

        // o lado da dobra: o de agora (o cotovelo não vira ao contrário); com o membro quase reto (menos de ~11 graus), o
        // natural: o joelho para a frente do personagem e o cotovelo para trás
        Vector3 bend = k - s - dir * Vector3.Dot(k - s, dir);
        Vector3 ku = Vector3.Normalize(k - s), kl = Vector3.Normalize(e - k);
        Vector3 perp;
        if (Vector3.Cross(ku, kl).Length() > 0.2f && bend.LengthSquared() > 1e-10f) perp = Vector3.Normalize(bend);
        else
        {
            Vector3 hint = NaturalBend(doc, chain);
            perp = hint - dir * Vector3.Dot(hint, dir);
            if (perp.LengthSquared() < 1e-8f) perp = Vector3.Cross(dir, Vector3.UnitX);
            if (perp.LengthSquared() < 1e-8f) return Vector3.Distance(e, target);
            perp = Vector3.Normalize(perp);
        }
        float cosA = Math.Clamp((a * a + d * d - b * b) / (2 * a * d), -1f, 1f);
        float sinA = MathF.Sqrt(1 - cosA * cosA);
        Vector3 k2 = s + a * (dir * cosA + perp * sinA);
        Vector3 t2 = s + dir * d;

        // a de cima gira em volta do ombro (ou do quadril); a de baixo, em volta do cotovelo (ou do joelho)
        SetWorld(doc, u, wu * About(s, FromTo(k - s, k2 - s)));
        Matrix4x4 wl1 = doc.WorldMatrix(l);
        Vector3 k1 = wl1.Translation, e1 = Vector3.Transform(tipLocal, wl1);
        SetWorld(doc, l, wl1 * About(k1, FromTo(e1 - k1, t2 - k1)));
        Vector3? fim = effector != null && effector.Id != l.Id
            ? (TipWorld(doc, effector) ?? doc.WorldPosition(effector))
            : TipWorld(doc, l);
        return fim is { } fp ? Vector3.Distance(fp, target) : float.NaN;
    }

    /// <summary>
    /// Para onde o membro reto dobra, no mundo: a frente do personagem (+Z da raiz) para a perna, a trás para o braço.
    /// Perna ou braço pela mesma regra dos <see cref="Groups"/> (a junta de cima abaixo ou acima do quadril).
    /// </summary>
    private static Vector3 NaturalBend(SceneDocument doc, IkChain chain)
    {
        SceneObject root = chain.Upper;
        for (int i = 0; i < 16 && root.Clips == null && root.ParentId is { } p && doc.Find(p) is { } up; i++) root = up;
        Matrix4x4 wr = doc.WorldMatrix(root);
        Vector3 frente = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, wr));
        List<SceneObject> parts = CharacterRig.Parts(doc, root).Where(x => x != root && x.ParentId == root.Id).ToList();
        if (parts.Count == 0 || !Matrix4x4.Invert(wr, out Matrix4x4 toRoot)) return frente;
        float hipY = parts.Max(x => Vector3.Transform(doc.WorldPosition(x), toRoot).Y);
        bool braco = Vector3.Transform(doc.WorldPosition(chain.Upper), toRoot).Y < hipY - 0.05f;
        return braco ? -frente : frente;
    }

    private static Matrix4x4 About(Vector3 pivot, Quaternion q) =>
        Matrix4x4.CreateTranslation(-pivot) * Matrix4x4.CreateFromQuaternion(q) * Matrix4x4.CreateTranslation(pivot);

    /// <summary>A menor rotação que leva a direção <paramref name="from"/> à <paramref name="to"/>.</summary>
    public static Quaternion FromTo(Vector3 from, Vector3 to)
    {
        if (from.LengthSquared() < 1e-12f || to.LengthSquared() < 1e-12f) return Quaternion.Identity;
        Vector3 f = Vector3.Normalize(from), t = Vector3.Normalize(to);
        float c = Math.Clamp(Vector3.Dot(f, t), -1f, 1f);
        if (c > 1 - 1e-7f) return Quaternion.Identity;
        Vector3 axis = Vector3.Cross(f, t);
        if (axis.LengthSquared() < 1e-12f)
        {
            axis = Vector3.Cross(f, MathF.Abs(f.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY); // meia-volta: qualquer eixo de lado
        }
        return Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(c));
    }

    /// <summary>Põe a peça na matriz de mundo dada (a posição, a rotação e a escala locais saem dela pelo pai).</summary>
    private static void SetWorld(SceneDocument doc, SceneObject o, Matrix4x4 world)
    {
        Matrix4x4 parent = o.ParentId is { } p && doc.Find(p) is { } po ? doc.WorldMatrix(po) : Matrix4x4.Identity;
        if (!Matrix4x4.Invert(parent, out Matrix4x4 inv)) return;
        Vector3 scale = o.Scale;
        SceneDocument.SetLocalFromMatrix(o, world * inv);
        o.Scale = scale; // a conta em float não muda a escala da peça
    }

    // ------------------------------------------------------------------------------------------------ espelhar

    private static readonly (string A, string B)[] Lados =
    [
        ("Esquerdo", "Direito"), ("Esquerda", "Direita"), ("esquerdo", "direito"), ("esquerda", "direita"),
        ("Left", "Right"), ("left", "right"), ("_L", "_R"), (".L", ".R"), ("_l", "_r"), (".l", ".r"), ("E", "D"), ("L", "R"),
    ];

    /// <summary>O nome da peça do outro lado (BraçoE ↔ BraçoD, Coxa.L ↔ Coxa.R, ...), ou null se o nome não tem lado.</summary>
    public static string? MirrorName(string name)
    {
        foreach (var (a, b) in Lados)
        {
            if (name.Length > a.Length && name.EndsWith(a, StringComparison.Ordinal)) return name[..^a.Length] + b;
            if (name.Length > b.Length && name.EndsWith(b, StringComparison.Ordinal)) return name[..^b.Length] + a;
        }
        return null;
    }

    /// <summary>A pose local (posição e rotação) das peças dadas, pelo nome.</summary>
    public static Dictionary<string, (Vector3 Position, Vector3 RotationDegrees)> CopyPose(IEnumerable<SceneObject> parts) =>
        parts.GroupBy(p => p.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => (g.First().Position, g.First().RotationDegrees), StringComparer.Ordinal);

    /// <summary>
    /// Cola a pose copiada nas peças do personagem; espelhada, cada pose vai para a peça do outro lado (a do meio fica
    /// nela mesma) refletida pelo plano X = 0 do personagem: a posição troca o sinal de X, a rotação o de Y e Z. Não grava
    /// no histórico (quem chama faz o Checkpoint). Devolve quantas peças mudaram.
    /// </summary>
    public static int PastePose(SceneDocument doc, SceneObject root, IReadOnlyDictionary<string, (Vector3 Position, Vector3 RotationDegrees)> pose, bool mirrored)
    {
        var parts = CharacterRig.Parts(doc, root).Where(p => p != root).ToDictionary(p => p.Name, StringComparer.Ordinal);
        int n = 0;
        foreach (var (name, (pos, rot)) in pose)
        {
            string alvo = mirrored ? MirrorName(name) is { } m && parts.ContainsKey(m) ? m : name : name;
            if (!parts.TryGetValue(alvo, out SceneObject? o)) continue;
            o.Position = mirrored ? new Vector3(-pos.X, pos.Y, pos.Z) : pos;
            o.RotationDegrees = mirrored ? new Vector3(rot.X, SceneDocument.WrapDegrees(-rot.Y), SceneDocument.WrapDegrees(-rot.Z)) : rot;
            n++;
        }
        if (n > 0) doc.NotifyChanged();
        return n;
    }

    // ------------------------------------------------------------------------------------------------ grupos

    /// <summary>
    /// Os grupos do personagem pela hierarquia: cada cadeia de dois ossos (com o que estiver preso na ponta, como a
    /// arma) vira um membro; o lado vem da posição da junta no espaço do personagem (ele olha para +Z e a direita dele é
    /// +X) e a altura diz se é braço (acima da junta do quadril) ou perna. O resto é "Cabeça e tronco".
    /// </summary>
    public static List<PartGroup> Groups(SceneDocument doc, SceneObject root)
    {
        List<SceneObject> parts = CharacterRig.Parts(doc, root).Where(p => p != root).ToList();
        if (parts.Count == 0) return [];
        Matrix4x4.Invert(doc.WorldMatrix(root), out Matrix4x4 toRoot);
        Vector3 Local(SceneObject o) => Vector3.Transform(doc.WorldPosition(o), toRoot);
        // a junta mais baixa entre as peças presas direto na raiz é o quadril (Y do Studio cresce para baixo)
        SceneObject hip = parts.Where(p => p.ParentId == root.Id).OrderByDescending(p => Local(p).Y).First();
        float hipY = Local(hip).Y;
        var membros = new Dictionary<string, List<SceneObject>>(StringComparer.Ordinal);
        var usadas = new HashSet<Guid>();
        foreach (SceneObject p in parts)
        {
            if (ChainOf(doc, p) is not { } c) continue;
            Vector3 j = Local(c.Upper);
            string nome = (j.Y < hipY - 0.05f ? "Braço " : "Perna ") + (j.X > 0 ? "direito" : "esquerdo");
            if (nome.StartsWith("Perna", StringComparison.Ordinal)) nome = nome.Replace("esquerdo", "esquerda", StringComparison.Ordinal).Replace("direito", "direita", StringComparison.Ordinal);
            List<SceneObject> m = [c.Upper, .. CharacterRig.Parts(doc, c.Lower)];
            if (!membros.TryGetValue(nome, out var lista)) membros[nome] = lista = [];
            lista.AddRange(m.Where(x => usadas.Add(x.Id)));
        }
        var grupos = new List<PartGroup> { new("Cabeça e tronco", parts.Where(p => !usadas.Contains(p.Id)).ToList()) };
        foreach (string nome in new[] { "Braço esquerdo", "Braço direito", "Perna esquerda", "Perna direita" })
        {
            if (membros.TryGetValue(nome, out var l)) grupos.Add(new PartGroup(nome, l));
        }
        return grupos;
    }
}
