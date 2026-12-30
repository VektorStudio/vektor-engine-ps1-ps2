using System.Globalization;
using System.Numerics;

namespace Ps1Engine.Core.Scene;

/// <summary>Papel do objeto no jogo (capítulo 3 do viewport).</summary>
public enum ObjectKind
{
    /// <summary>Cenário: entra na malha única da sala (um TMD por sala), parado.</summary>
    Scenery = 0,

    /// <summary>Entidade: malha própria (TMD próprio) desenhada com a própria matriz (baús, portas, adereços).</summary>
    Entity = 1,

    /// <summary>Câmera da sala: de onde o jogo enxerga a sala (olha para +Z local, cima = -Y local). Não é desenhada no jogo.</summary>
    Camera = 2,
}

/// <summary>
/// Objeto da cena do viewport: uma malha com posição (metros), rotação (graus, eixos do PS1, ordem X→Y→Z) e escala,
/// e um pai opcional (hierarquia: base dos esqueletos). A malha é compartilhada entre cópias até ser editada.
/// </summary>
public sealed class SceneObject
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "Objeto";
    public SceneMesh Mesh { get; set; } = new();
    public Vector3 Position { get; set; }
    public Vector3 RotationDegrees { get; set; }
    public Vector3 Scale { get; set; } = Vector3.One;
    public Guid? ParentId { get; set; }
    public bool Hidden { get; set; }
    public ObjectKind Kind { get; set; }

    /// <summary>
    /// Clipes de animação (capítulo 5): só a raiz de um personagem tem; as peças são os filhos. A lista e os clipes
    /// não são alterados no lugar (editar troca a lista), então as cópias do desfazer continuam valendo.
    /// </summary>
    public IReadOnlyList<AnimationClip>? Clips { get; set; }

    /// <summary>Perfil de jogo do personagem (papel, vida, dano, velocidades...): só na raiz. Imutável (troca inteiro).</summary>
    public CharacterProfile? Profile { get; set; }

    /// <summary>Textura do objeto (biblioteca do projeto) e a repetição em metros; null = cor por face. Imutável.</summary>
    public Textures.ObjectTexture? Texture { get; set; }

    /// <summary>Se bloqueia o jogador e os inimigos no jogo (automático: o que está na altura do corpo).</summary>
    public World.CollisionMode Collision { get; set; }

    /// <summary>Tipo de terreno do piso (som dos passos); automático: pela textura.</summary>
    public World.SurfaceKind Surface { get; set; }

    /// <summary>Material PBR só para a prévia do Studio (Inspetor de Modelos): o PS1 não tem esses canais e a
    /// exportação nunca os leva. null = o padrão (não metálico, rugosidade 0,5, F0 0,04).</summary>
    public PreviewMaterial? Material { get; set; }

    /// <summary>
    /// Só nas câmeras (item 6 das ferramentas, 23/10): a área no chão que liga esta câmera no jogo, em metros
    /// [x0, z0, x1, z1]. Com o jogador dentro, a sala é vista por ela (estilo Resident Evil); fora de todas, fica a última.
    /// null = sem gatilho (a 1ª câmera da sala é a do começo).
    /// </summary>
    public float[]? Gatilho { get; set; }

    /// <summary>FOV vertical da câmera fixa em graus (null = usa o padrão da atmosfera da sala).</summary>
    public float? CameraFov { get; set; }

    /// <summary>Imagem pré-renderizada 320×240 vinculada a esta câmera fixa (relativa ao projeto, ex.: assets/fundos/cam1.png).</summary>
    public string? FundoImagem { get; set; }

    /// <summary>Profundidade de cor do fundo TIM: 0 = 8-bit CLUT (256 cores), 1 = 15-bit direto.</summary>
    public byte FundoBpp { get; set; }

    /// <summary>Máscaras de profundidade (recortes da própria imagem 320×240 que cobrem objetos atrás da distância dada).</summary>
    public List<FundoMascaraDef>? FundoMascaras { get; set; }

    /// <summary>
    /// Item 60e: o reflexo de metal no jogo (0 = nenhum, até 1 = forte), só nas entidades: uma 2ª passada somada com a
    /// textura de reflexo, a UV pela normal suave do vértice vista da câmera (como o Gran Turismo). Custa os triângulos
    /// do objeto mais uma vez.
    /// </summary>
    public float Reflexo { get; set; }

    /// <summary>
    /// DT-421: a mistura do objeto no jogo (vidro, água, fumaça): 0 = opaco, 1 = meio a meio (B/2 + F/2), 2 = soma
    /// (B + F), 3 = subtrai (B − F), 4 = um quarto (B + F/4); o 1 a 4 é o código ABR + 1 da GPU (psx-spx, "GPU"). Sem
    /// Z-buffer, o pedaço misturado entra na OT pela profundidade, como os outros. A GPU lê o fundo de cada pixel
    /// misturado: custa mais tempo de desenho.
    /// </summary>
    public byte Mistura { get; set; }

    /// <summary>
    /// B5 (26/10): o objeto é um decalque (uma mancha, sujeira, sangue, um cartaz): um plano encostado na parede com uma
    /// textura. Não vira geometria própria: na exportação o PC recorta a parede embaixo dele e põe ali uma textura nova,
    /// com a parede e a mancha já juntas (<see cref="Textures.Decalques"/>). 1 = recorte (a mancha por cima; o
    /// transparente mostra a parede); 2 = multiplicar (a parede vezes a cor da mancha: o branco não muda, o escuro
    /// escurece: sujeira, sangue seco, fuligem). 0 = não é decalque.
    /// </summary>
    public byte Decalque { get; set; }

    /// <summary>Nome do prefab vinculado (se veio de Prefabs.Instantiate); null = objeto solto.</summary>
    public string? PrefabSource { get; set; }

    /// <summary>Parâmetros editáveis caso este objeto seja um tentáculo/cadeia procedural estilo Morpha.</summary>
    public TentaculoConfig? Tentaculo { get; set; }

    /// <summary>Parâmetros editáveis caso este objeto represente física interativa (caixa, plataforma, escada, água).</summary>
    public FisicaObjetoConfig? FisicaObj { get; set; }

    /// <summary>Os nomes dos modos de decalque, na ordem do <see cref="Decalque"/>.</summary>
    public static readonly string[] DecalqueNomes = ["Não é decalque", "Recorte (cartaz, mancha com borda)", "Multiplicar (sujeira, sangue, fuligem)"];

    /// <summary>Os nomes das misturas, na ordem do <see cref="Mistura"/>.</summary>
    public static readonly string[] MisturaNomes = ["Opaco", "Meio a meio (vidro)", "Soma (fogo, luz)", "Subtrai (sombra)", "Um quarto (névoa leve)"];

    /// <summary>Matriz local (System.Numerics, vetor-linha): escala, rotação X, Y, Z e translação.</summary>
    public Matrix4x4 LocalMatrix =>
        Matrix4x4.CreateScale(Scale) *
        Matrix4x4.CreateRotationX(RotationDegrees.X * MathF.PI / 180f) *
        Matrix4x4.CreateRotationY(RotationDegrees.Y * MathF.PI / 180f) *
        Matrix4x4.CreateRotationZ(RotationDegrees.Z * MathF.PI / 180f) *
        Matrix4x4.CreateTranslation(Position);

    public SceneObject CloneWithSameId() => CloneWithId(Id);

    /// <summary>30/10: a cópia com todos os campos e outro Id (o Shift+D e os prefabs).</summary>
    public SceneObject CloneWithId(Guid id) => new()
    {
        Id = id, Name = Name, Mesh = Mesh, Position = Position, RotationDegrees = RotationDegrees, Scale = Scale,
        ParentId = ParentId, Hidden = Hidden, Kind = Kind, Clips = Clips, Profile = Profile, Texture = Texture,
        Collision = Collision, Surface = Surface, Material = Material, Gatilho = Gatilho is null ? null : [.. Gatilho],
        Reflexo = Reflexo, Mistura = Mistura, Decalque = Decalque, PrefabSource = PrefabSource,
        CameraFov = CameraFov, FundoImagem = FundoImagem, FundoBpp = FundoBpp,
        FundoMascaras = FundoMascaras == null ? null : [.. FundoMascaras],
        Tentaculo = Tentaculo?.Clone(),
        FisicaObj = FisicaObj?.Clone(),
    };
}

/// <summary>
/// Canais PBR de prévia (0..1): metalidade, rugosidade e reflexo especular de frente (F0). Só o Studio usa (para ver o
/// modelo como em outras ferramentas); o PS1 não tem PBR, o TMD não guarda isso e a exportação ignora. Imutável.
/// </summary>
public sealed record PreviewMaterial(float Metalness = 0f, float Roughness = 0.5f, float SpecularF0 = 0.04f)
{
    public static readonly PreviewMaterial Default = new();

    public PreviewMaterial Clamped() => new(Math.Clamp(Metalness, 0f, 1f), Math.Clamp(Roughness, 0f, 1f), Math.Clamp(SpecularF0, 0f, 1f));
}

/// <summary>
/// Cena editável do viewport: objetos, seleção (com objeto ativo), desfazer/refazer por instantâneos, escolha com
/// o mouse (raio contra triângulos) e as operações do Modo Objeto do Blender (duplicar, apagar, ocultar, parentesco).
/// </summary>
/// <summary>O que um passo do histórico muda fora da cena (desfeito e refeito junto com ele).</summary>
public interface IPassoExtra
{
    void Desfazer();

    void Refazer();
}

/// <summary>Um <see cref="IPassoExtra"/> com as duas ações.</summary>
public sealed class PassoExtra(Action desfazer, Action refazer) : IPassoExtra
{
    public void Desfazer() => desfazer();

    public void Refazer() => refazer();
}

public sealed class SceneDocument
{
    private readonly List<SceneObject> _objects = [];
    private readonly HashSet<Guid> _selected = [];
    private readonly List<Snapshot> _undo = [];
    private readonly List<Snapshot> _redo = [];

    private sealed record Snapshot(List<SceneObject> Objects, HashSet<Guid> Selected, Guid? Active, string Label, IPassoExtra? Extra = null);

    public const int MaxUndo = 64;

    public IReadOnlyList<SceneObject> Objects => _objects;
    public IReadOnlyCollection<Guid> Selected => _selected;
    public Guid? ActiveId { get; private set; }
    public SceneObject? Active => ActiveId is { } id ? Find(id) : null;
    public bool CanUndo => _undo.Count > 0;

    /// <summary>Passos guardados para desfazer.</summary>
    public int UndoCount => _undo.Count;
    public bool CanRedo => _redo.Count > 0;
    public string? LastUndoLabel => _undo.Count > 0 ? _undo[^1].Label : null;

    /// <summary>A cena mudou (objetos, transformações ou seleção).</summary>
    public event Action? Changed;

    public SceneObject? Find(Guid id) => _objects.FirstOrDefault(o => o.Id == id);

    public bool IsSelected(Guid id) => _selected.Contains(id);

    public IEnumerable<SceneObject> SelectedObjects => _objects.Where(o => _selected.Contains(o.Id));

    public Matrix4x4 WorldMatrix(SceneObject o)
    {
        Matrix4x4 m = o.LocalMatrix;
        var seen = new HashSet<Guid> { o.Id };
        Guid? p = o.ParentId;
        while (p is { } pid && Find(pid) is { } parent && seen.Add(pid))
        {
            m *= parent.LocalMatrix;
            p = parent.ParentId;
        }
        return m;
    }

    public Vector3 WorldPosition(SceneObject o) => Vector3.Transform(Vector3.Zero, WorldMatrix(o));

    // ------------------------------------------------------------ desfazer / refazer

    /// <summary>Guarda o estado atual antes de uma alteração (o rótulo aparece no histórico).</summary>
    public void Checkpoint(string label) => Checkpoint(label, null);

    /// <summary>
    /// Como <see cref="Checkpoint(string)"/>, com o que muda fora da cena junto deste passo (ex.: o portal que a porta
    /// recortada criou, item 52c): desfazer o passo chama <see cref="IPassoExtra.Desfazer"/>; refazer, o
    /// <see cref="IPassoExtra.Refazer"/>.
    /// </summary>
    public void Checkpoint(string label, IPassoExtra? extra)
    {
        _undo.Add(Capture(label) with { Extra = extra });
        if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
        _redo.Clear();
    }

    private Snapshot Capture(string label) =>
        new(_objects.Select(o => o.CloneWithSameId()).ToList(), [.. _selected], ActiveId, label);

    private void Restore(Snapshot s)
    {
        _objects.Clear();
        _objects.AddRange(s.Objects.Select(o => o.CloneWithSameId()));
        _selected.Clear();
        foreach (Guid g in s.Selected) _selected.Add(g);
        ActiveId = s.Active;
        if (Edit is { } e)
        {
            // no Modo Edição a seleção de vértices/faces continua, só sem índices que deixaram de existir
            if (EditObject is { } eo) e.Prune(eo.Mesh);
            else Edit = null;
        }
        Changed?.Invoke();
    }

    // ------------------------------------------------------------ Modo Edição (Tab)

    /// <summary>Modo Edição do objeto ativo (null = Modo Objeto).</summary>
    public MeshEditState? Edit { get; private set; }

    public SceneObject? EditObject => Edit is { } e ? Find(e.ObjectId) : null;

    /// <summary>Tab: entra no Modo Edição do objeto ativo (câmeras não têm malha do jogo para editar).</summary>
    public bool EnterEditMode()
    {
        if (Active is not { } a || a.Hidden || a.Kind == ObjectKind.Camera) return false;
        Edit = new MeshEditState { ObjectId = a.Id };
        Changed?.Invoke();
        return true;
    }

    public void ExitEditMode()
    {
        if (Edit == null) return;
        Edit = null;
        Changed?.Invoke();
    }

    /// <summary>
    /// Aplica uma operação de malha no objeto em edição. A operação recebe cópias (malha e seleção); se devolver
    /// uma malha, o estado anterior vai para o histórico e o objeto passa a usar a malha nova (cópia na escrita:
    /// as outras cópias do objeto que compartilhavam a malha não mudam).
    /// </summary>
    public bool ApplyMeshEdit(string label, Func<SceneMesh, MeshEditState, SceneMesh?> op)
    {
        if (Edit is not { } e || EditObject is not { } o) return false;
        var st = e.Clone();
        SceneMesh? result = op(o.Mesh.Clone(), st);
        if (result == null) return false;
        Checkpoint(label);
        int antes = o.Mesh.Triangles.Count;
        o.Mesh = result;
        e.CopyFrom(st);
        if (result.Triangles.Count != antes) e.Ocultas.Clear(); // os números das faces mudaram: mostra tudo
        e.Prune(result);
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// P (item 2 das ferramentas estilo Blender): as faces escolhidas saem do objeto em edição e viram um objeto novo
    /// irmão dele, com o mesmo lugar, giro, escala, pai, papel, textura e material. Um passo só de desfazer. Devolve o
    /// objeto novo, ou null se não há faces escolhidas ou se elas são a malha inteira.
    /// </summary>
    public SceneObject? SepararEdicao()
    {
        if (Edit is not { } e || EditObject is not { } o) return null;
        var st = e.Clone();
        if (ModelagemExtra.Separar(o.Mesh.Clone(), st, out SceneMesh parte) is not { } resto) return null;
        Checkpoint("Separar");
        o.Mesh = resto;
        e.CopyFrom(st);
        e.Prune(resto);
        SceneObject n = o.CloneWithId(Guid.NewGuid());
        n.Name = UniqueName(o.Name + " separado");
        n.Mesh = parte;
        n.Clips = null;
        n.Profile = null;
        _objects.Add(n);
        Changed?.Invoke();
        return n;
    }

    public string? Undo()
    {
        if (_undo.Count == 0) return null;
        Snapshot s = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(Capture(s.Label) with { Extra = s.Extra });
        Restore(s);
        s.Extra?.Desfazer();
        return s.Label;
    }

    public string? Redo()
    {
        if (_redo.Count == 0) return null;
        Snapshot s = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(Capture(s.Label) with { Extra = s.Extra });
        Restore(s);
        s.Extra?.Refazer();
        return s.Label;
    }

    /// <summary>Avisa que algo mudou sem passar pelos métodos da cena (ex.: transformação interativa).</summary>
    public void NotifyChanged() => Changed?.Invoke();

    /// <summary>Ângulo em [0, 360).</summary>
    public static float WrapDegrees(float deg)
    {
        float d = deg % 360f;
        if (d < 0) d += 360f;
        return MathF.Abs(d - 360f) < 1e-4f ? 0 : d;
    }

    /// <summary>
    /// Gira os objetos selecionados num eixo (0 = X, 1 = Y, 2 = Z): <paramref name="absolute"/> põe todos no ângulo dado;
    /// senão soma o ângulo ao de cada um. Cada um gira em volta do próprio centro; um filho cujo pai (ou avô) também está
    /// selecionado fica de fora (gira junto com o pai, sem girar duas vezes). Ângulos guardados em [0, 360). Um passo
    /// no histórico. Devolve quantos giraram.
    /// </summary>
    public int RotateSelected(int axis, float degrees, bool absolute)
    {
        if (axis is < 0 or > 2 || !float.IsFinite(degrees)) return 0;
        var roots = SelectedObjects.Where(o => !HasSelectedAncestor(o)).ToList();
        if (roots.Count == 0) return 0;
        Checkpoint(absolute ? $"Girar para {degrees:0.#}°" : $"Girar {degrees:+0.#;-0.#}°");
        foreach (SceneObject o in roots)
        {
            Vector3 r = o.RotationDegrees;
            float v = absolute ? degrees : (axis == 0 ? r.X : axis == 1 ? r.Y : r.Z) + degrees;
            v = WrapDegrees(v);
            o.RotationDegrees = axis == 0 ? r with { X = v } : axis == 1 ? r with { Y = v } : r with { Z = v };
        }
        NotifyChanged();
        return roots.Count;
    }

    /// <summary>Algum pai, avô... do objeto está selecionado (ele anda junto)?</summary>
    public bool HasSelectedAncestor(SceneObject o)
    {
        var seen = new HashSet<Guid> { o.Id };
        Guid? p = o.ParentId;
        while (p is { } pid && seen.Add(pid))
        {
            if (_selected.Contains(pid)) return true;
            p = Find(pid)?.ParentId;
        }
        return false;
    }

    // ------------------------------------------------------------ objetos

    public SceneObject Add(SceneMesh mesh, string? name = null, Vector3? position = null, ObjectKind kind = ObjectKind.Scenery)
    {
        Checkpoint("Adicionar");
        var o = new SceneObject { Name = UniqueName(name ?? mesh.Name), Mesh = mesh, Position = position ?? Vector3.Zero, Kind = kind };
        _objects.Add(o);
        SelectOnly(o.Id, notify: false);
        Changed?.Invoke();
        return o;
    }

    /// <summary>Adiciona todas as malhas de um arquivo como objetos (cada um com origem no centro da própria malha).</summary>
    public List<SceneObject> AddModel(LoadedModel model, string label = "Importar")
    {
        Checkpoint(label);
        var added = new List<SceneObject>();
        foreach (SceneMesh m in model.Meshes)
        {
            var (min, max) = m.Bounds();
            Vector3 center = (min + max) / 2;
            SceneMesh local = m.Clone();
            for (int i = 0; i < local.Positions.Count; i++) local.Positions[i] -= center;
            var o = new SceneObject { Name = UniqueName(m.Name), Mesh = local, Position = center };
            _objects.Add(o);
            added.Add(o);
        }
        _selected.Clear();
        foreach (SceneObject o in added) _selected.Add(o.Id);
        ActiveId = added.LastOrDefault()?.Id;
        Changed?.Invoke();
        return added;
    }

    public string UniqueName(string baseName)
    {
        string name = string.IsNullOrWhiteSpace(baseName) ? "Objeto" : baseName.Trim();
        if (_objects.All(o => o.Name != name)) return name;
        string stem = name;
        int dot = name.LastIndexOf('.');
        if (dot > 0 && int.TryParse(name[(dot + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out _)) stem = name[..dot];
        for (int i = 1; ; i++)
        {
            string candidate = string.Create(CultureInfo.InvariantCulture, $"{stem}.{i:000}"); // como o Blender: Cubo.001
            if (_objects.All(o => o.Name != candidate)) return candidate;
        }
    }

    /// <summary>Troca o perfil de jogo do personagem (raiz), com desfazer.</summary>
    public void SetProfile(Guid rootId, CharacterProfile profile, string label = "Perfil do personagem")
    {
        if (Find(rootId) is not { } o || o.Profile == profile) return;
        Checkpoint(label);
        o.Profile = profile;
        Changed?.Invoke();
    }

    /// <summary>Põe (ou tira, com null) a textura destes objetos, com desfazer.</summary>
    public int SetTexture(IEnumerable<Guid> ids, Textures.ObjectTexture? texture, string label = "Textura")
    {
        var targets = ids.Select(Find).Where(o => o != null && o.Texture != texture).Cast<SceneObject>().ToList();
        if (targets.Count == 0) return 0;
        Checkpoint(label);
        foreach (SceneObject o in targets) o.Texture = texture;
        Changed?.Invoke();
        return targets.Count;
    }

    /// <summary>Troca a malha de um objeto (ex.: a arma na mão do personagem), com desfazer.</summary>
    public void SetMesh(Guid id, SceneMesh mesh, string label = "Trocar a malha")
    {
        if (Find(id) is not { } o) return;
        Checkpoint(label);
        o.Mesh = mesh;
        Changed?.Invoke();
    }

    /// <summary>Troca os clipes do personagem (raiz), com desfazer.</summary>
    public void SetClips(Guid rootId, IReadOnlyList<AnimationClip> clips, string label)
    {
        if (Find(rootId) is not { } o) return;
        Checkpoint(label);
        o.Clips = clips;
        Changed?.Invoke();
    }

    /// <summary>Muda o papel do objeto no jogo (cenário, entidade ou câmera da sala).</summary>
    public void SetKind(Guid id, ObjectKind kind)
    {
        if (Find(id) is not { } o || o.Kind == kind) return;
        Checkpoint("Mudar tipo");
        o.Kind = kind;
        Changed?.Invoke();
    }

    /// <summary>Colisão no jogo dos objetos (com desfazer). Devolve false se nada mudou.</summary>
    public bool SetCollision(IEnumerable<Guid> ids, World.CollisionMode mode)
    {
        var objs = ids.Select(Find).OfType<SceneObject>().Where(o => o.Collision != mode).ToList();
        if (objs.Count == 0) return false;
        Checkpoint("Colisão");
        foreach (SceneObject o in objs) o.Collision = mode;
        Changed?.Invoke();
        return true;
    }

    /// <summary>Material de prévia (PBR, só no Studio) dos objetos, com desfazer. Devolve false se nada mudou.</summary>
    public bool SetMaterial(IEnumerable<Guid> ids, PreviewMaterial material)
    {
        PreviewMaterial m = material.Clamped();
        var objs = ids.Select(Find).OfType<SceneObject>().Where(o => (o.Material ?? PreviewMaterial.Default) != m).ToList();
        if (objs.Count == 0) return false;
        Checkpoint("Material de prévia");
        foreach (SceneObject o in objs) o.Material = m == PreviewMaterial.Default ? null : m;
        Changed?.Invoke();
        return true;
    }

    /// <summary>Terreno do piso dos objetos (com desfazer). Devolve false se nada mudou.</summary>
    public bool SetSurface(IEnumerable<Guid> ids, World.SurfaceKind kind)
    {
        var objs = ids.Select(Find).OfType<SceneObject>().Where(o => o.Surface != kind).ToList();
        if (objs.Count == 0) return false;
        Checkpoint("Terreno");
        foreach (SceneObject o in objs) o.Surface = kind;
        Changed?.Invoke();
        return true;
    }

    /// <summary>DT-421: a mistura dos objetos no jogo (0 opaco a 4; ver <see cref="SceneObject.Mistura"/>), com desfazer.</summary>
    public bool SetMistura(IEnumerable<Guid> ids, byte mistura)
    {
        if (mistura > 4) mistura = 0;
        var objs = ids.Select(Find).OfType<SceneObject>().Where(o => o.Mistura != mistura).ToList();
        if (objs.Count == 0) return false;
        Checkpoint("Mistura");
        foreach (SceneObject o in objs) o.Mistura = mistura;
        Changed?.Invoke();
        return true;
    }

    /// <summary>B5: o modo de decalque dos objetos (0 = não é, 1 = recorte, 2 = multiplicar), com desfazer.</summary>
    public bool SetDecalque(IEnumerable<Guid> ids, byte modo)
    {
        if (modo > 2) modo = 0;
        var objs = ids.Select(Find).OfType<SceneObject>().Where(o => o.Decalque != modo).ToList();
        if (objs.Count == 0) return false;
        Checkpoint("Decalque");
        foreach (SceneObject o in objs) o.Decalque = modo;
        Changed?.Invoke();
        return true;
    }

    /// <summary>B4: a faixa de acabamento da textura dos objetos (0 = a textura inteira), com desfazer.</summary>
    public bool SetFaixa(IEnumerable<Guid> ids, int faixa)
    {
        var objs = ids.Select(Find).OfType<SceneObject>().Where(o => o.Texture != null && o.Texture.Faixa != faixa).ToList();
        if (objs.Count == 0) return false;
        Checkpoint("Faixa de acabamento");
        foreach (SceneObject o in objs) o.Texture = o.Texture! with { Faixa = Math.Max(0, faixa) };
        Changed?.Invoke();
        return true;
    }

    /// <summary>B3: a variante de paleta da textura dos objetos (os que têm textura), com desfazer.</summary>
    public bool SetVariante(IEnumerable<Guid> ids, int variante)
    {
        var objs = ids.Select(Find).OfType<SceneObject>().Where(o => o.Texture != null && o.Texture.Variante != variante).ToList();
        if (objs.Count == 0) return false;
        Checkpoint("Variante de paleta");
        foreach (SceneObject o in objs) o.Texture = o.Texture! with { Variante = Math.Max(0, variante) };
        Changed?.Invoke();
        return true;
    }

    /// <summary>Item 60e: o reflexo de metal dos objetos (0 a 1; só as entidades usam no jogo), com desfazer.</summary>
    public bool SetReflexo(IEnumerable<Guid> ids, float reflexo)
    {
        reflexo = float.IsFinite(reflexo) ? Math.Clamp(reflexo, 0f, 1f) : 0f;
        var objs = ids.Select(Find).OfType<SceneObject>().Where(o => o.Reflexo != reflexo).ToList();
        if (objs.Count == 0) return false;
        Checkpoint("Reflexo");
        foreach (SceneObject o in objs) o.Reflexo = reflexo;
        Changed?.Invoke();
        return true;
    }

    public void Rename(Guid id, string name)
    {
        if (Find(id) is not { } o || string.IsNullOrWhiteSpace(name) || o.Name == name.Trim()) return;
        Checkpoint("Renomear");
        ApplyName(o, name);
        Changed?.Invoke();
    }

    /// <summary>
    /// Troca o nome (único na cena). Se o objeto é peça de um personagem, as trilhas dos clipes acompanham o nome
    /// novo (como renomear um osso no Blender). Não entra no histórico sozinho: chame <see cref="Checkpoint"/> antes.
    /// </summary>
    public void ApplyName(SceneObject o, string name)
    {
        string old = o.Name;
        string fresh = UniqueName(name.Trim());
        o.Name = fresh;
        if (o.ParentId is { } pid && Find(pid) is { } parent && CharacterRig.RootOf(this, parent) is { Clips: { } clips } root)
        {
            root.Clips = [.. clips.Select(c => c.Tracks.ContainsKey(old)
                ? new AnimationClip(c.Name, c.FrameCount, c.Loop, c.Tracks.ToDictionary(kv => kv.Key == old ? fresh : kv.Key, kv => kv.Value, StringComparer.Ordinal))
                : c)];
        }
    }

    /// <summary>
    /// Adiciona um grupo pronto (ex.: um personagem) num passo só do histórico. Só a raiz (sem pai no grupo) ganha
    /// nome único; as peças mantêm os nomes, que são as chaves das trilhas de animação.
    /// </summary>
    public List<SceneObject> AddGroup(List<SceneObject> objects, string label)
    {
        if (objects.Count == 0) return objects;
        Checkpoint(label);
        var ids = objects.Select(o => o.Id).ToHashSet();
        foreach (SceneObject o in objects)
        {
            if (o.ParentId is not { } p || !ids.Contains(p)) o.Name = UniqueName(o.Name);
            _objects.Add(o);
        }
        _selected.Clear();
        _selected.Add(objects[0].Id);
        ActiveId = objects[0].Id;
        Changed?.Invoke();
        return objects;
    }

    /// <summary>Shift+D do Blender: copia os selecionados (mesma malha, nomes .001) e seleciona as cópias.</summary>
    public List<SceneObject> DuplicateSelected()
    {
        var src = SelectedObjects.ToList();
        if (src.Count == 0) return [];
        Checkpoint("Duplicar");
        var map = new Dictionary<Guid, Guid>();
        var copies = new List<SceneObject>();
        foreach (SceneObject o in src)
        {
            // 30/10: com todos os campos (antes a cópia perdia a colisão, o terreno, o material, o reflexo, a mistura e o
            // decalque: uma porta de vidro duplicada saía opaca e sem colisão)
            SceneObject c = o.CloneWithId(Guid.NewGuid());
            c.Name = UniqueName(o.Name);
            map[o.Id] = c.Id;
            copies.Add(c);
            _objects.Add(c);
        }
        foreach (SceneObject c in copies)
        {
            if (c.ParentId is { } p && map.TryGetValue(p, out Guid np)) c.ParentId = np; // filho copiado junto com o pai
        }
        _selected.Clear();
        foreach (SceneObject c in copies) _selected.Add(c.Id);
        ActiveId = ActiveId is { } a && map.TryGetValue(a, out Guid na) ? na : copies[^1].Id;
        Changed?.Invoke();
        return copies;
    }

    /// <summary>X/Delete do Blender. Os filhos dos apagados passam a ficar soltos, mantendo a posição no mundo.</summary>
    public int DeleteSelected()
    {
        var del = SelectedObjects.ToList();
        if (del.Count == 0) return 0;
        Checkpoint("Apagar");
        var ids = del.Select(d => d.Id).ToHashSet();
        foreach (SceneObject child in _objects.Where(o => o.ParentId is { } p && ids.Contains(p)).ToList())
        {
            KeepWorld(child, null);
        }
        _objects.RemoveAll(o => ids.Contains(o.Id));
        _selected.Clear();
        ActiveId = null;
        Changed?.Invoke();
        return del.Count;
    }

    // ------------------------------------------------------------ seleção

    public void SelectOnly(Guid? id, bool notify = true)
    {
        _selected.Clear();
        if (id is { } g && Find(g) != null) _selected.Add(g);
        ActiveId = id is { } a && Find(a) != null ? a : null;
        if (notify) Changed?.Invoke();
    }

    /// <summary>Shift+clique: alterna o objeto na seleção (o clicado vira o ativo).</summary>
    public void ToggleSelect(Guid id)
    {
        if (Find(id) == null) return;
        if (_selected.Contains(id) && ActiveId == id)
        {
            _selected.Remove(id);
            ActiveId = _selected.Count > 0 ? _selected.Last() : null;
        }
        else
        {
            _selected.Add(id);
            ActiveId = id;
        }
        Changed?.Invoke();
    }

    public void SelectAll()
    {
        _selected.Clear();
        foreach (SceneObject o in _objects.Where(o => !o.Hidden)) _selected.Add(o.Id);
        if (ActiveId is not { } a || !_selected.Contains(a)) ActiveId = _selected.Count > 0 ? _selected.Last() : null;
        Changed?.Invoke();
    }

    public void DeselectAll()
    {
        _selected.Clear();
        ActiveId = null;
        Changed?.Invoke();
    }

    public void InvertSelection()
    {
        var now = _objects.Where(o => !o.Hidden && !_selected.Contains(o.Id)).Select(o => o.Id).ToList();
        _selected.Clear();
        foreach (Guid g in now) _selected.Add(g);
        ActiveId = now.Count > 0 ? now[^1] : null;
        Changed?.Invoke();
    }

    // ------------------------------------------------------------ ocultar e parentesco

    /// <summary>H: oculta os selecionados; Shift+H (<paramref name="unselected"/>): oculta os outros.</summary>
    public void HideSelected(bool unselected = false)
    {
        Checkpoint("Ocultar");
        foreach (SceneObject o in _objects)
        {
            if (unselected ? !_selected.Contains(o.Id) : _selected.Contains(o.Id)) o.Hidden = true;
        }
        if (!unselected)
        {
            _selected.Clear();
            ActiveId = null;
        }
        Changed?.Invoke();
    }

    /// <summary>Alt+H: mostra todos os ocultos e os seleciona (como no Blender).</summary>
    public void RevealAll()
    {
        Checkpoint("Mostrar ocultos");
        foreach (SceneObject o in _objects.Where(o => o.Hidden))
        {
            o.Hidden = false;
            _selected.Add(o.Id);
        }
        Changed?.Invoke();
    }

    /// <summary>Ctrl+P: os selecionados viram filhos do ativo, sem sair do lugar no mundo.</summary>
    public bool ParentSelectedToActive()
    {
        if (Active is not { } parent) return false;
        var kids = SelectedObjects.Where(o => o.Id != parent.Id && !IsAncestor(o.Id, parent.Id)).ToList();
        if (kids.Count == 0) return false;
        Checkpoint("Definir pai");
        foreach (SceneObject k in kids) KeepWorld(k, parent.Id);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Alt+P: remove o pai dos selecionados, sem sair do lugar no mundo.</summary>
    public void ClearParentOfSelected()
    {
        var kids = SelectedObjects.Where(o => o.ParentId != null).ToList();
        if (kids.Count == 0) return;
        Checkpoint("Remover pai");
        foreach (SceneObject k in kids) KeepWorld(k, null);
        Changed?.Invoke();
    }

    public enum OriginMode
    {
        Center,
        Bottom,
        Point,
    }

    /// <summary>
    /// Ctrl+J: une todos os objetos selecionados (exceto câmeras e personagens) dentro da malha do objeto ativo,
    /// mantendo posição no mundo, escala, texturas por face e filhos. Devolve o objeto ativo unido, ou null.
    /// </summary>
    public SceneObject? JoinSelected()
    {
        if (Edit != null || Active is not { } target || target.Kind == ObjectKind.Camera || target.Clips != null) return null;
        var others = SelectedObjects.Where(o => o.Id != target.Id && o.Kind != ObjectKind.Camera && o.Clips == null).ToList();
        if (others.Count == 0) return null;
        Checkpoint("Unir objetos");
        if (!Matrix4x4.Invert(WorldMatrix(target), out Matrix4x4 invTarget)) invTarget = Matrix4x4.Identity;
        SceneMesh merged = target.Mesh.Clone();
        bool hasUntexturedOther = target.Texture != null && others.Any(o => o.Texture == null && o.Mesh.Triangles.Any(t => t.TextureName == null));
        if (hasUntexturedOther && target.Texture is { } tt)
        {
            for (int i = 0; i < merged.Triangles.Count; i++)
            {
                if (merged.Triangles[i].TextureName == null)
                    merged.Triangles[i] = merged.Triangles[i] with { TextureName = tt.Name };
            }
            target.Texture = null;
        }
        foreach (SceneObject o in others)
        {
            Matrix4x4 rel = WorldMatrix(o) * invTarget;
            bool mirrored = rel.GetDeterminant() < 0;
            int offset = merged.Positions.Count;
            foreach (Vector3 p in o.Mesh.Positions)
                merged.Positions.Add(Vector3.Transform(p, rel));
            string? inheritTex = o.Texture?.Name != target.Texture?.Name ? o.Texture?.Name : null;
            for (int ti = 0; ti < o.Mesh.Triangles.Count; ti++)
            {
                MeshTriangle t = o.Mesh.Triangles[ti];
                if (mirrored) t = t with { I1 = t.I2, I2 = t.I1, Uv = t.Uv?.Flipped(), Cores = t.Cores?.Flipped() };
                t = t with { I0 = t.I0 + offset, I1 = t.I1 + offset, I2 = t.I2 + offset };
                if (t.TextureName == null && inheritTex != null)
                    t = t with { TextureName = inheritTex };
                merged.Triangles.Add(t);
                if (merged.Faixas != null)
                    merged.Faixas.Add(o.Mesh.Faixas != null && ti < o.Mesh.Faixas.Count ? o.Mesh.Faixas[ti] : (byte)0);
            }
            if (merged.Faixas == null && o.Mesh.Faixas != null)
            {
                int prev = merged.Triangles.Count - o.Mesh.Triangles.Count;
                merged.Faixas = [.. Enumerable.Repeat((byte)0, prev)];
                for (int ti = 0; ti < o.Mesh.Triangles.Count; ti++)
                    merged.Faixas.Add(ti < o.Mesh.Faixas.Count ? o.Mesh.Faixas[ti] : (byte)0);
            }
            foreach (SceneObject child in _objects.Where(c => c.ParentId == o.Id).ToList())
            {
                if (!IsAncestor(child.Id, target.Id)) KeepWorld(child, target.Id);
            }
            _objects.Remove(o);
        }
        merged.Touch();
        target.Mesh = merged;
        SelectOnly(target.Id, notify: false);
        Changed?.Invoke();
        return target;
    }

    /// <summary>
    /// Move o pivô/origem dos objetos selecionados sem deslocar os vértices nem os filhos no mundo.
    /// </summary>
    public int SetOriginSelected(OriginMode mode, Vector3? worldPoint = null)
    {
        var targets = SelectedObjects.Where(o => o.Kind != ObjectKind.Camera && o.Mesh.Positions.Count > 0).ToList();
        if (targets.Count == 0) return 0;
        Checkpoint("Mudar origem");
        int moved = 0;
        foreach (SceneObject o in targets)
        {
            Vector3 localOrigin;
            if (mode == OriginMode.Point)
            {
                if (worldPoint is not { } wp || !Matrix4x4.Invert(WorldMatrix(o), out Matrix4x4 inv)) continue;
                localOrigin = Vector3.Transform(wp, inv);
            }
            else
            {
                var (min, max) = o.Mesh.Bounds();
                localOrigin = mode == OriginMode.Bottom
                    ? new Vector3((min.X + max.X) * 0.5f, max.Y, (min.Z + max.Z) * 0.5f)
                    : (min + max) * 0.5f;
            }
            if (localOrigin.LengthSquared() < 1e-10f) continue;
            var children = _objects.Where(c => c.ParentId == o.Id).Select(c => (Child: c, World: WorldMatrix(c))).ToList();
            SceneMesh shifted = o.Mesh.Clone();
            for (int i = 0; i < shifted.Positions.Count; i++) shifted.Positions[i] -= localOrigin;
            shifted.Touch();
            o.Mesh = shifted;
            o.Position = Vector3.Transform(localOrigin, o.LocalMatrix);
            Matrix4x4 newParentWorld = WorldMatrix(o);
            if (Matrix4x4.Invert(newParentWorld, out Matrix4x4 invParent))
            {
                foreach (var (child, childWorld) in children)
                    SetLocalFromMatrix(child, childWorld * invParent);
            }
            moved++;
        }
        if (moved > 0) Changed?.Invoke();
        return moved;
    }

    private bool IsAncestor(Guid ancestor, Guid of)
    {
        Guid? p = Find(of)?.ParentId;
        var seen = new HashSet<Guid>();
        while (p is { } id && seen.Add(id))
        {
            if (id == ancestor) return true;
            p = Find(id)?.ParentId;
        }
        return false;
    }

    /// <summary>Troca o pai mantendo a matriz de mundo (decompõe a nova matriz local em posição/rotação/escala).</summary>
    private void KeepWorld(SceneObject o, Guid? newParent)
    {
        Matrix4x4 world = WorldMatrix(o);
        o.ParentId = newParent;
        Matrix4x4 parentWorld = newParent is { } p && Find(p) is { } po ? WorldMatrix(po) : Matrix4x4.Identity;
        Matrix4x4.Invert(parentWorld, out Matrix4x4 inv);
        SetLocalFromMatrix(o, world * inv);
    }

    /// <summary>Decompõe uma matriz em escala, rotação (graus, ordem X→Y→Z) e posição do objeto.</summary>
    public static void SetLocalFromMatrix(SceneObject o, Matrix4x4 m)
    {
        if (!Matrix4x4.Decompose(m, out Vector3 scale, out Quaternion q, out Vector3 t)) return;
        o.Position = t;
        o.Scale = scale;
        o.RotationDegrees = EulerXyzDegrees(Matrix4x4.CreateFromQuaternion(q));
    }

    /// <summary>Ângulos (graus) de uma rotação R = Rx · Ry · Rz (vetor-linha: gira X, depois Y, depois Z).</summary>
    public static Vector3 EulerXyzDegrees(Matrix4x4 r)
    {
        // linha-vetor: M13 = -sin(y), M11 = cos(y)cos(z), M12 = cos(y)sin(z). Em double e com atan2 (asin perde
        // precisão perto de ±90°, onde um "R Y 90" dava 89,98°).
        double m11 = r.M11, m12 = r.M12, m13 = r.M13, m22 = r.M22, m23 = r.M23, m32 = r.M32, m33 = r.M33;
        double cy = Math.Sqrt(m11 * m11 + m12 * m12);
        double y = Math.Atan2(-m13, cy), x, z;
        if (cy > 1e-6)
        {
            x = Math.Atan2(m23, m33);
            z = Math.Atan2(m12, m11);
        }
        else
        {
            x = Math.Atan2(-m32, m22); // trava de cardan: Z absorvido em X
            z = 0;
        }
        const double k = 180.0 / Math.PI;
        return new Vector3((float)Clean(x * k), (float)Clean(y * k), (float)Clean(z * k));
    }

    /// <summary>Tira o ruído de ponto flutuante (89,99999 → 90): arredonda a 1/10000 de grau.</summary>
    private static double Clean(double deg) => Math.Round(deg * 10000.0) / 10000.0;

    // ------------------------------------------------------------ escolha com o mouse

    /// <summary>Objeto visível atingido primeiro pelo raio (Möller–Trumbore em cada triângulo), ou null.</summary>
    public SceneObject? Pick(Vector3 origin, Vector3 direction, out float distance)
    {
        distance = float.MaxValue;
        SceneObject? best = null;
        foreach (SceneObject o in _objects.Where(o => !o.Hidden))
        {
            Matrix4x4 w = WorldMatrix(o);
            var pts = o.Mesh.Positions.Select(p => Vector3.Transform(p, w)).ToArray();
            foreach (MeshTriangle t in o.Mesh.Triangles)
            {
                if (RayTriangle(origin, direction, pts[t.I0], pts[t.I1], pts[t.I2], out float d) && d < distance)
                {
                    distance = d;
                    best = o;
                }
            }
        }
        return best;
    }

    public static bool RayTriangle(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
    {
        t = 0;
        Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(d, e2);
        float det = Vector3.Dot(e1, p);
        if (MathF.Abs(det) < 1e-9f) return false; // as duas faces contam (como o Blender no Modo Objeto)
        float inv = 1f / det;
        Vector3 s = o - a;
        float u = Vector3.Dot(s, p) * inv;
        if (u < 0 || u > 1) return false;
        Vector3 q = Vector3.Cross(s, e1);
        float v = Vector3.Dot(d, q) * inv;
        if (v < 0 || u + v > 1) return false;
        t = Vector3.Dot(e2, q) * inv;
        return t > 1e-6f;
    }

    /// <summary>Todas as malhas com a transformação aplicada (para compilar a cena num TMD).</summary>
    public IEnumerable<SceneMesh> BakedMeshes(bool selectedOnly = false, ObjectKind? kind = null)
    {
        // câmeras nunca viram geometria
        // nem as caixas invisíveis (só chão, só área, impedimento/escada/queda/oclusor pré-render invisíveis): não vão ao TMD
        foreach (SceneObject o in _objects.Where(o => !o.Hidden && o.Kind != ObjectKind.Camera &&
                                                      o.Collision is not (World.CollisionMode.SoChao or World.CollisionMode.SoArea or World.CollisionMode.ImpedimentoInvisivel or World.CollisionMode.EscadaRampaInvisivel or World.CollisionMode.ZonaQueda or World.CollisionMode.OclusorPreRender) &&
                                                      (kind == null || o.Kind == kind) &&
                                                      (!selectedOnly || _selected.Contains(o.Id))))
        {
            Matrix4x4 w = WorldMatrix(o);
            var m = new SceneMesh { Name = o.Name, Texture = o.Texture, Mistura = o.Mistura, Decalque = o.Decalque };
            m.Positions.AddRange(o.Mesh.Positions.Select(p => Vector3.Transform(p, w)));
            bool mirrored = w.GetDeterminant() < 0;
            m.Triangles.AddRange(o.Mesh.Triangles.Select(t => mirrored ? t with { I1 = t.I2, I2 = t.I1, Uv = t.Uv?.Flipped(), Cores = t.Cores?.Flipped() } : t));
            yield return m;
        }
    }

    /// <summary>Substitui toda a cena (abrir arquivo de cena). Limpa o histórico.</summary>
    public void ReplaceAll(IEnumerable<SceneObject> objects)
    {
        _objects.Clear();
        _objects.AddRange(objects);
        _selected.Clear();
        ActiveId = null;
        Edit = null;
        _undo.Clear();
        _redo.Clear();
        Changed?.Invoke();
    }
}
