using System.Globalization;
using System.Numerics;
using Ps1Engine.Core.Assets;
using Ps1Engine.Core.Assets.Compilers;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.World;

/// <summary>Resumo de uma sala exportada.</summary>
public sealed record RoomBuildInfo(uint Id, string Name, int SceneryTriangles, int EntityTriangles, int Entities, bool HasCamera, string? TmdPath)
{
    /// <summary>O modo de eco escolhido (à mão ou pelo volume): o teto do banco de sons sai do maior (H1).</summary>
    public int Reverb { get; init; } = 1;
}

/// <summary>Resultado da exportação do mundo.</summary>
public sealed record WorldBuildResult(List<RoomBuildInfo> Rooms, List<string> Problems, List<string> Log, WorldRoomsWriteResult Code)
{
    public bool Ok => Problems.Count == 0;
}

/// <summary>
/// Liga o viewport ao jogo: lê o mundo (<c>rooms.json</c>) e a cena de cada sala e gera
/// <list type="bullet">
/// <item>o TMD da sala (<c>assets/models/salaNNN.tmd</c>) com todo o cenário, transformações aplicadas;</item>
/// <item>um TMD por malha de entidade e a tabela de entidades com a matriz de mundo pronta para a GTE;</item>
/// <item>a vista da câmera da sala (inversa da matriz da câmera), pronta para a GTE;</item>
/// <item><c>src/world_rooms_data.c</c> pelo <see cref="WorldRoomsCodegen"/> (limites, portais, câmera, entidades).</item>
/// </list>
/// Tudo em unidades da GTE (1 m = 1024), eixos do PS1. Confere o orçamento de triângulos de cada sala contra o
/// buffer de primitivas do jogo de referência (128 KB por quadro / 20 bytes por POLY_F3 = 6553 triângulos).
/// </summary>
public static class WorldBuilder
{
    public const int UnitsPerMeter = 1024;

    /// <summary>Buffer de primitivas do jogo de referência (main.c: PRIM_POOL_SIZE) e tamanho de um POLY_F3.</summary>
    public const int PrimPoolBytes = 128 * 1024, PolyF3Bytes = 20;

    public static int MaxTrianglesPerFrame => PrimPoolBytes / PolyF3Bytes;

    /// <summary>Aresta máxima dos triângulos exportados (metros). Ver <see cref="MeshSubdivision"/>.</summary>
    public const float MaxEdgeMeters = MeshSubdivision.DefaultMaxEdge;

    /// <summary>
    /// A porta sem tela de carregamento (item 59), em unidades: a origem da sala de destino nas coordenadas da sala de
    /// origem (a porta de volta, também sem tela de carregamento, fica em cima desta: os centros das duas caixas
    /// coincidem) e a abertura, o retângulo no meio da caixa da porta pelo lado mais fino dela (de pé, do chão ao alto
    /// da caixa). Para as outras portas, zeros. Os problemas vão para a lista.
    /// </summary>
    public static (int[] Offset, int[] Opening) SeamlessLink(WorldFile world, WorldPortalDef p, List<string> problems)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(problems);
        if (p.Transition != WorldPortalDef.TransitionSeamless) return ([0, 0, 0], new int[12]);
        WorldPortalDef? back = world.Portals.FirstOrDefault(q => q.From == p.To && q.To == p.From);
        WorldRoomDef? from = world.Rooms.FirstOrDefault(r => r.Id == p.From), to = world.Rooms.FirstOrDefault(r => r.Id == p.To);
        if (back == null || back.Transition != WorldPortalDef.TransitionSeamless)
        {
            problems.Add($"Portal {p.From}->{p.To} sem tela de carregamento: falta a porta de volta {p.To}->{p.From}, também sem tela de carregamento.");
            return ([0, 0, 0], new int[12]);
        }
        if (from is { LoadRadius: > 0 } || to is { LoadRadius: > 0 })
        {
            problems.Add($"Portal {p.From}->{p.To} sem tela de carregamento: as duas salas têm de ser inteiras (\"carregar até\" = 0).");
            return ([0, 0, 0], new int[12]);
        }
        int[] min = [.. p.TriggerMin.Select(ToUnits)], max = [.. p.TriggerMax.Select(ToUnits)];
        int[] bmin = [.. back.TriggerMin.Select(ToUnits)], bmax = [.. back.TriggerMax.Select(ToUnits)];
        int[] off = [.. Enumerable.Range(0, 3).Select(k => (min[k] + max[k]) / 2 - (bmin[k] + bmax[k]) / 2)];
        // o lado mais fino da caixa no chão é a espessura da porta: a abertura fica de pé no meio dele
        bool alongX = max[0] - min[0] <= max[2] - min[2];
        int mid = alongX ? (min[0] + max[0]) / 2 : (min[2] + max[2]) / 2;
        int u0 = alongX ? min[2] : min[0], u1 = alongX ? max[2] : max[0];
        int[] P(int u, int y) => alongX ? [mid, y, u] : [u, y, mid];
        int[] open = [.. P(u0, max[1]), .. P(u1, max[1]), .. P(u1, min[1]), .. P(u0, min[1])];
        return (off, open);
    }

    /// <summary>0..1 para 0..255 (a cor média da textura, item 58, 1a).</summary>
    private static byte Byte(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255), 0, 255);

    public static int ToUnits(float meters) => (int)MathF.Round(meters * UnitsPerMeter);

    /// <summary>A caixa como o jogo a lê (unidades); a rampa (F23) vai no item_id RampaBase + sentido, com o y1 = o topo do pé.</summary>
    public static RoomColliderExport ExportBox(ColliderBox b, byte entity = 0) =>
        new(ToUnits(b.Min.X), ToUnits(b.Min.Z), ToUnits(b.Max.X), ToUnits(b.Max.Z), ToUnits(b.Min.Y),
            ToUnits(b.Rampa != 0 ? b.RampaY : b.Max.Y), b.Rampa != 0 ? (byte)(RoomCollision.RampaBase + b.Rampa) : b.ItemId,
            b.Walk ? RoomCollision.ColliderFloor : (byte)0, entity);

    /// <summary>
    /// As caixas de colisão da sala, como o build exporta: as áreas das portas desta sala e a do final ficam livres para o
    /// jogador chegar nelas; a caixa da entidade de um item some quando ele é pego.
    /// </summary>
    internal static List<ColliderBox> CaixasDaSala(SceneDocument doc, WorldFile world, GameFlowDef flow, WorldRoomDef r, ISet<Guid> characterParts)
    {
        var openAreas = world.Portals.Where(p => p.From == r.Id && p.TriggerMin is { Length: 3 } && p.TriggerMax is { Length: 3 })
            .Select(p => (new Vector3(p.TriggerMin[0], p.TriggerMin[1], p.TriggerMin[2]), new Vector3(p.TriggerMax[0], p.TriggerMax[1], p.TriggerMax[2]))).ToList();
        if (flow.EndingRoom == r.Id && flow.EndingMin is { Length: 3 } endMin && flow.EndingMax is { Length: 3 } endMax)
        {
            openAreas.Add((new Vector3(endMin[0], endMin[1], endMin[2]), new Vector3(endMax[0], endMax[1], endMax[2])));
        }
        byte ItemOf(SceneObject o) => o.Kind != ObjectKind.Entity ? (byte)0 : r.Interactions.FirstOrDefault(it => it.Kind == InteractionKind.Item &&
            it.ItemObject.Length > 0 && string.Equals(it.ItemObject, o.Name, StringComparison.Ordinal))?.ItemId ?? (byte)0;
        return RoomCollision.AllColliders(doc.Objects, doc.WorldMatrix, openAreas, ItemOf, characterParts);
    }

    /// <summary>
    /// H1 (11/11/2026): as caixas de colisão da sala (em unidades, como o jogo recebe) e onde os inimigos nascem, pela
    /// mesma conta do build, sem gravar nada (o simulador sem emulador). Sala sem cena: nenhuma caixa.
    /// </summary>
    public static void ColisaoDaSalaSemBuild(string projectDir, WorldFile world, GameFlowDef flow, WorldRoomDef r, List<string> problems,
        out List<RoomColliderExport> caixas, out List<(int[] Pos, string Nome)> inimigos)
    {
        caixas = [];
        inimigos = [];
        string scenePath = Path.Combine(projectDir, r.Scene.Replace('/', Path.DirectorySeparatorChar));
        if (r.Scene.Length == 0 || !File.Exists(scenePath)) return;
        var doc = new SceneDocument();
        try
        {
            doc.ReplaceAll(SceneFile.Load(scenePath));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            problems.Add($"Sala {r.Id}: cena '{r.Scene}' ilegível: {ex.Message}");
            return;
        }
        var characterParts = new HashSet<Guid>();
        foreach (SceneObject ch in doc.Objects.Where(o => o.Clips != null))
        {
            foreach (SceneObject part in CharacterRig.Parts(doc, ch)) characterParts.Add(part.Id);
            if (ch.Profile is not { Role: CharacterRole.Inimigo } || ch.Hidden) continue;
            Vector3 pos = Vector3.Transform(Vector3.Zero, doc.WorldMatrix(ch));
            inimigos.Add(([ToUnits(pos.X), ToUnits(pos.Y), ToUnits(pos.Z)], ch.Name));
        }
        List<ColliderBox> boxes = CaixasDaSala(doc, world, flow, r, characterParts);
        if (boxes.Count > RoomCollision.MaxBoxes) problems.Add($"Sala {r.Id}: {boxes.Count} caixas de colisão (o jogo aceita até {RoomCollision.MaxBoxes}).");
        caixas = [.. boxes.Take(RoomCollision.MaxBoxes).Select(b => ExportBox(b))];
    }

    /// <summary>
    /// O volume da sala em m³ para o reverb automático (item 52b): a caixa que cabe todo o cenário da sala; sem cenário, a
    /// caixa dos limites da sala (<see cref="WorldRoomDef.BoundsMin"/> e <see cref="WorldRoomDef.BoundsMax"/>).
    /// </summary>
    public static double RoomVolumeM3(IEnumerable<SceneMesh> scenery, WorldRoomDef r)
    {
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (SceneMesh m in scenery)
        {
            foreach (Vector3 p in m.Positions)
            {
                mn = Vector3.Min(mn, p);
                mx = Vector3.Max(mx, p);
            }
        }
        if (mn.X > mx.X)
        {
            mn = new Vector3(r.BoundsMin[0], r.BoundsMin[1], r.BoundsMin[2]);
            mx = new Vector3(r.BoundsMax[0], r.BoundsMax[1], r.BoundsMax[2]);
        }
        Vector3 d = Vector3.Abs(mx - mn);
        return (double)d.X * d.Y * d.Z;
    }

    /// <summary>Inimigos por sala (game_combat.c: COMBAT_MAX_ENEMIES).</summary>
    public const int MaxEnemiesPerRoom = 8;

    /// <summary>Bloco 3: até quantos NPCs numa sala (npc.c, NPC_MAX).</summary>
    public const int MaxNpcsPerRoom = 4;

    /// <summary>Até quantos vértices a lanterna acende numa sala (room_render.c, FLASH_MAX_VERTS).</summary>
    public const int FlashMaxVerts = 8192;

    /// <summary>Acima de quantos inimigos vivos ao mesmo tempo a sala avisa do peso (item 41b: o PS1 aguenta 4 a 6).</summary>
    public const int SpawnAviso = 6;

    /// <summary>Os inimigos "uma vez só" do jogo inteiro (os bits do bloco SPWN do save, item 48d).</summary>
    public const int MaxSpawnOnceBits = 64;

    /// <summary>Maior fator de escala de uma matriz de mundo (comprimento dos eixos), no mínimo 1e-3.</summary>
    public static float MaxScale(Matrix4x4 m) => MathF.Max(1e-3f, MathF.Max(
        new Vector3(m.M11, m.M12, m.M13).Length(),
        MathF.Max(new Vector3(m.M21, m.M22, m.M23).Length(), new Vector3(m.M31, m.M32, m.M33).Length())));

    /// <summary>Matriz de mundo (System.Numerics, vetor-linha, metros) para a GTE (vetor-coluna, Q12 e unidades).</summary>
    public static GteMatrix ToGte(Matrix4x4 m)
    {
        // GTE: v' = M·v + T. System.Numerics: v' = v·N  =>  M[i][j] = N[j][i]
        short Q(float v)
        {
            int q = (int)MathF.Round(v * 4096f);
            if (q < short.MinValue || q > short.MaxValue) throw new ArgumentOutOfRangeException(nameof(m), "Escala grande demais para a GTE (máximo ~8x em Q12).");
            return (short)q;
        }
        short[] mm = [Q(m.M11), Q(m.M21), Q(m.M31), Q(m.M12), Q(m.M22), Q(m.M32), Q(m.M13), Q(m.M23), Q(m.M33)];
        int[] t = [ToUnits(m.M41), ToUnits(m.M42), ToUnits(m.M43)];
        return new GteMatrix(mm, t);
    }

    /// <summary>
    /// Divisão para exportar: malhas lisas em pedaços de até <paramref name="maxEdge"/>; com textura, o corte nas
    /// repetições (TexturePlan) já limita o tamanho dos pedaços, e dividir antes só criaria lascas fora da grade.
    /// </summary>
    public static SceneMesh PrepareForExport(SceneMesh m, float maxEdge) =>
        m.Texture is { } t && t.TileMeters <= MaxEdgeMeters ? m : MeshSubdivision.Subdivide(m, maxEdge);

    /// <summary>Junta a malha <paramref name="src"/> no fim de <paramref name="dst"/> (índices deslocados).</summary>
    private static void Append(Assets.Model.MeshData dst, Assets.Model.MeshData src)
    {
        int b = dst.Positions.Count;
        // DT-421: a mistura de cada face (uma malha sem nenhuma: as faces dela opacas)
        if (dst.FaceBlend.Count < dst.Triangles.Count) dst.FaceBlend.AddRange(Enumerable.Repeat((byte)0, dst.Triangles.Count - dst.FaceBlend.Count));
        dst.FaceBlend.AddRange(src.FaceBlend.Count == src.Triangles.Count ? src.FaceBlend : Enumerable.Repeat((byte)0, src.Triangles.Count));
        dst.Positions.AddRange(src.Positions);
        foreach (Assets.Model.TriangleFace f in src.Triangles) dst.Triangles.Add(f with { I0 = f.I0 + b, I1 = f.I1 + b, I2 = f.I2 + b });
        dst.FaceColors.AddRange(src.FaceColors);
        dst.FaceTextures.AddRange(src.FaceTextures);
    }

    /// <summary>
    /// Grava o TMD (triângulos lisos e com textura) em assets/models/&lt;nome 8.3&gt;.tmd; com <paramref name="ao"/>, o bloco
    /// da oclusão de ambiente (item 52a, <see cref="OclusaoBloco"/>) vai no fim do arquivo, depois do TMD.
    /// </summary>
    /// <remarks>LC2: com <paramref name="chunks"/> (a opção <see cref="WorldFile.Quads"/>), os pares de triângulos de cada
    /// pedaço [<paramref name="chunkFirst"/>, <paramref name="chunkEnd"/>) viram quads; os blocos por canto passam a
    /// primitivas e cada pedaço ganha o início e o número de primitivas novos (o PS1 recorta por eles).</remarks>
    private static string WriteTmd(Assets.Model.MeshData md, string name, string projectDir, byte[]? ao = null, byte[]? suave = null,
                                   byte[]? luz = null, List<RoomChunkExport>? chunks = null, int chunkFirst = 0, int chunkEnd = 0)
    {
        var model = new Assets.Model.IntermediateModel { ModelId = name, VisualMesh = md };
        int[]? grupo = chunks != null ? GruposDosPedacos(md, chunks, chunkFirst, chunkEnd) : null;
        byte[] tmd;
        if (grupo != null)
        {
            var (_, novo) = TmdWriter.Soldar(md, UnitsPerMeter);
            List<TmdWriter.ParQuad> pares = TmdWriter.Pares(md, novo, grupo);
            tmd = TmdWriter.Compile(model, UnitsPerMeter, juntarQuads: true, grupo);
            int nTri = md.Triangles.Count;
            if (ao != null) ao = TmdWriter.BlocoPorPrimitiva(ao, pares, nTri);
            if (suave != null) suave = TmdWriter.BlocoPorPrimitiva(suave, pares, nTri);
            if (luz != null) luz = TmdWriter.BlocoPorPrimitiva(luz, pares, nTri);
            RefazerPedacos(md, pares, grupo, chunks!);
        }
        else
        {
            tmd = TmdWriter.Compile(model, UnitsPerMeter);
        }
        if (ao != null) tmd = [.. tmd, .. ao];
        if (suave != null) tmd = [.. tmd, .. suave]; // item 60d: depois da oclusão (o room_render.c procura nessa ordem)
        if (luz != null) tmd = [.. tmd, .. luz];     // A2: a luz assada por último
        string dir = Path.Combine(projectDir, "assets", "models");
        Directory.CreateDirectory(dir);
        string target = Path.Combine(dir, AssetCdStager.ToIsoBase(name).ToLowerInvariant() + ".tmd");
        File.WriteAllBytes(target, tmd);
        return target;
    }

    /// <summary>LC2: o pedaço de cada triângulo (os pedaços guardam o número de triângulos em ordem); null se a soma não
    /// bate com a malha (aí não junta nada).</summary>
    private static int[]? GruposDosPedacos(Assets.Model.MeshData md, List<RoomChunkExport> chunks, int first, int end)
    {
        var g = new int[md.Triangles.Count];
        int t = 0;
        for (int c = first; c < end; c++)
        {
            int n = chunks[c].PrimCount;
            if (t + n > g.Length) return null;
            Array.Fill(g, c, t, n);
            t += n;
        }
        return t == g.Length ? g : null;
    }

    /// <summary>LC2: o início (em bytes) e o número de primitivas de cada pedaço depois de juntar os quads.</summary>
    private static void RefazerPedacos(Assets.Model.MeshData md, List<TmdWriter.ParQuad> pares, int[] grupo,
                                       List<RoomChunkExport> chunks)
    {
        foreach (var (g, inicio, n) in TmdWriter.Faixas(md, pares, grupo))
            chunks[g] = chunks[g] with { PrimOffset = inicio, PrimCount = (ushort)n };
    }

    /// <summary>LC2: o número de primitivas gravado no TMD (o objeto 0).</summary>
    private static uint PrimitivasDoTmd(string path)
    {
        byte[] b = File.ReadAllBytes(path);
        return System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(12 + 20));
    }

    /// <summary>
    /// B5: as texturas dos decalques de todas as salas, gravadas na biblioteca (tex_z001...). Para cada decalque (um objeto
    /// de cenário marcado, com textura): o retângulo dele, as paredes paralelas encostadas (os pedaços com a UV em texels,
    /// a mesma conta da exportação), a densidade de texels da parede e a mancha; a textura nova junta as duas. As
    /// texturas geradas da vez anterior saem antes (os nomes z + 3 números são só dos decalques).
    /// </summary>
    private static Dictionary<uint, List<(Textures.Decalques.Retangulo R, string Tex)>> PrepararDecalques(string projectDir, WorldFile world, List<string> log, List<string> problems)
    {
        var r = new Dictionary<uint, List<(Textures.Decalques.Retangulo, string)>>();
        string pasta = Textures.TextureLibrary.Folder(projectDir);
        if (Directory.Exists(pasta))
        {
            foreach (string f in Directory.GetFiles(pasta, Textures.TextureLibrary.Prefix + "z*.tim"))
                if (Textures.Decalques.NomeGerado(Path.GetFileNameWithoutExtension(f)[Textures.TextureLibrary.Prefix.Length..])) File.Delete(f);
        }
        var biblioteca = Textures.TextureLibrary.Scan(projectDir).ToDictionary(e => e.Name, StringComparer.Ordinal);
        var variantesPx = new Dictionary<(string, int), int[]>();
        int[] Pixels(Textures.TextureEntry e, int variante)
        {
            if (variante == 0) return e.Argb;
            if (!variantesPx.TryGetValue((e.Name, variante), out int[]? px))
                variantesPx[(e.Name, variante)] = px = Textures.TexturePlan.ArgbDaLinha(e.Path, variante);
            return px;
        }
        int k = 0;
        foreach (WorldRoomDef room in world.Rooms)
        {
            string scenePath = Path.Combine(projectDir, room.Scene.Replace('/', Path.DirectorySeparatorChar));
            if (room.Scene.Length == 0 || !File.Exists(scenePath)) continue;
            var doc = new SceneDocument();
            try
            {
                doc.ReplaceAll(SceneFile.Load(scenePath));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
            {
                continue; // a sala acusa a cena ilegível depois
            }
            List<SceneMesh> todos = [.. doc.BakedMeshes(kind: ObjectKind.Scenery)];
            List<SceneMesh> placas = [.. todos.Where(m => m.Decalque > 0)];
            if (placas.Count == 0) continue;
            List<SceneMesh> paredes;
            try
            {
                paredes = [.. todos.Where(m => m.Decalque == 0).Select(m => PrepareForExport(m, MaxEdgeMeters))];
            }
            catch (ArgumentException)
            {
                continue;
            }
            foreach (SceneMesh placa in placas)
            {
                if (Textures.Decalques.DaPlaca(placa) is not { } ret)
                {
                    problems.Add($"Sala {room.Id}: decalque '{placa.Name}' sem área (uma placa plana com largura e altura).");
                    continue;
                }
                if (placa.Texture is not { } mt || !biblioteca.TryGetValue(mt.Name, out Textures.TextureEntry? mancha))
                {
                    problems.Add($"Sala {room.Id}: decalque '{placa.Name}' sem textura da biblioteca (a mancha).");
                    continue;
                }
                // os pedaços de parede encostados, com a UV em texels (a mesma conta do TMD) e os pixels da textura deles
                var pedacos = new List<Textures.Decalques.Parede>();
                float densidade = 0;
                foreach (SceneMesh pm in paredes)
                {
                    if (pm.Texture is { } pt && biblioteca.TryGetValue(pt.Name, out Textures.TextureEntry? te))
                    {
                        List<(Textures.TexturedTriangle Piece, Vector3 Normal)> pc;
                        try
                        {
                            pc = Textures.TexturePlan.MapMesh(pm, null, pt.TileMeters, te.Width, te.Height);
                        }
                        catch (ArgumentException)
                        {
                            continue;
                        }
                        foreach (var (pz, _) in pc)
                        {
                            if (!Textures.Decalques.NaParede(ret, pz.P0, pz.P1, pz.P2)) continue;
                            pedacos.Add(new Textures.Decalques.Parede(pz.P0, pz.P1, pz.P2, pz.Uv0, pz.Uv1, pz.Uv2, Pixels(te, pt.Variante), te.Width, te.Height));
                            densidade = MathF.Max(densidade, te.Width / pt.TileMeters);
                        }
                    }
                    else
                    {
                        foreach (Scene.MeshTriangle t in pm.Triangles)
                        {
                            Vector3 a = pm.Positions[t.I0], b = pm.Positions[t.I1], c = pm.Positions[t.I2];
                            if (!Textures.Decalques.NaParede(ret, a, b, c)) continue;
                            int cor = unchecked((int)0xFF000000) | (t.R << 16) | (t.G << 8) | t.B;
                            pedacos.Add(new Textures.Decalques.Parede(a, b, c, Vector2.Zero, Vector2.Zero, Vector2.Zero, [cor], 1, 1));
                        }
                    }
                }
                if (pedacos.Count == 0)
                {
                    problems.Add($"Sala {room.Id}: decalque '{placa.Name}' longe de qualquer parede (encoste-o a até {Textures.Decalques.Encosto * 100:0} cm, paralelo a ela).");
                    continue;
                }
                if (densidade <= 0) densidade = mancha.Width / MathF.Max(ret.Largura, 0.01f); // parede lisa: a resolução da mancha
                var (w, h) = Textures.Decalques.Tamanho(ret, densidade);
                Assets.Textures.RgbaColor[] px = Textures.Decalques.Compor(ret, pedacos, Pixels(mancha, mt.Variante), mancha.Width, mancha.Height, placa.Decalque, w, h);
                k++;
                if (k > 999)
                {
                    problems.Add("Decalques: no máximo 999 no jogo.");
                    return r;
                }
                string nome = Textures.Decalques.Prefixo + k.ToString("000", CultureInfo.InvariantCulture);
                Textures.TextureLibrary.Save(projectDir, nome, w, h, px, eightBit: true);
                if (!r.TryGetValue(room.Id, out var lista)) r[room.Id] = lista = [];
                lista.Add((ret, nome));
                log.Add(string.Create(CultureInfo.InvariantCulture,
                    $"Sala {room.Id} ({room.Name}): decalque '{placa.Name}' ({ret.Largura:0.##} x {ret.Altura:0.##} m, {(placa.Decalque == 1 ? "recorte" : "multiplicar")}) em {pedacos.Count} pedaços de parede: textura tex_{nome} {w}x{h}."));
            }
        }
        return r;
    }

    /// <summary>A marca do bloco da oclusão de ambiente no fim do TMD da sala ("AOC1").</summary>
    public const uint OclusaoMagica = 0x31434F41;

    /// <summary>
    /// Os triângulos do cenário como obstáculos da oclusão (item 52a), com a cor de cada um para o rebote: a cor da face
    /// (lisa) ou, com textura, a cor média da textura (DT-201, lida da TIM pelo <paramref name="texturas"/>: o console
    /// pinta a textura com a cor 128, então a cor que a face devolve é a da textura). Sem o plano (ou textura fora dele),
    /// o cinza do meio, como antes.
    /// </summary>
    public static List<Luz.TrianguloOclusor> Oclusores(Assets.Model.MeshData md, Textures.TexturePlan? texturas = null)
    {
        var r = new List<Luz.TrianguloOclusor>(md.Triangles.Count);
        for (int t = 0; t < md.Triangles.Count; t++)
        {
            Assets.Model.TriangleFace f = md.Triangles[t];
            Assets.Model.FaceTexture? ft = t < md.FaceTextures.Count ? md.FaceTextures[t] : null;
            Vector3 cor;
            if (ft is { } tf) cor = texturas?.MeanColor(tf) ?? new Vector3(0.5f);
            else
            {
                Vector4 c = t < md.FaceColors.Count ? md.FaceColors[t] : new Vector4(0.5f);
                cor = new Vector3(c.X, c.Y, c.Z);
            }
            r.Add(new Luz.TrianguloOclusor(md.Positions[f.I0], md.Positions[f.I1], md.Positions[f.I2], cor));
        }
        return r;
    }

    /// <summary>
    /// As faces do cenário para a luz assada (A1): os cantos, a normal da face (a mesma do console) e a cor que a face
    /// devolve no rebatimento (a da face ou a média da textura, como nos oclusores).
    /// </summary>
    public static List<Luz.LuzAssada.Face> FacesDaLuz(Assets.Model.MeshData md, Textures.TexturePlan? texturas = null)
    {
        List<Luz.TrianguloOclusor> oc = Oclusores(md, texturas);
        var r = new List<Luz.LuzAssada.Face>(oc.Count);
        for (int t = 0; t < oc.Count; t++)
        {
            Assets.Model.TriangleFace f = md.Triangles[t];
            Vector3 n = f.Normal;
            if (n.LengthSquared() < 1e-12f) n = Vector3.Cross(oc[t].B - oc[t].A, oc[t].C - oc[t].A);
            n = n.LengthSquared() < 1e-12f ? -Vector3.UnitY : Vector3.Normalize(n);
            r.Add(new Luz.LuzAssada.Face(oc[t].A, oc[t].B, oc[t].C, n, oc[t].Cor));
        }
        return r;
    }

    /// <summary>
    /// Assa a luz de uma sala inteira (todas as partes juntas: a parede de uma célula faz sombra e rebate na outra) e
    /// devolve o bloco "LUZ1" de cada parte, na ordem.
    /// </summary>
    public static (List<byte[]> Blocos, Luz.LuzAssada.Resultado R) AssarSala(IReadOnlyList<Assets.Model.MeshData> partes,
        Textures.TexturePlan? texturas, WorldLightDef luz, Luz.LuzAssadaParametros par) => AssarSala(partes, texturas, luz, par, out _);

    /// <summary>Igual, e as faces da sala (na ordem do resultado: as sondas dos personagens usam, A4).</summary>
    public static (List<byte[]> Blocos, Luz.LuzAssada.Resultado R) AssarSala(IReadOnlyList<Assets.Model.MeshData> partes,
        Textures.TexturePlan? texturas, WorldLightDef luz, Luz.LuzAssadaParametros par, out List<Luz.LuzAssada.Face> facesSala)
    {
        var faces = new List<Luz.LuzAssada.Face>();
        var inicio = new List<int>();
        foreach (Assets.Model.MeshData md in partes)
        {
            inicio.Add(faces.Count);
            faces.AddRange(FacesDaLuz(md, texturas));
        }
        bool[] fixas = [.. (luz.Points ?? []).Select(p => !p.Ligavel)];
        Luz.LuzAssada.Resultado r = Luz.LuzAssada.Assar(faces, luz, fixas, par);
        facesSala = faces;
        var blocos = new List<byte[]>(partes.Count);
        for (int i = 0; i < partes.Count; i++) blocos.Add(Luz.LuzAssada.Bloco(r, inicio[i], partes[i].Triangles.Count));
        return (blocos, r);
    }

    private static string RelatorioLuz(WorldRoomDef r, Luz.LuzAssada.Resultado lr, int faces, int lisos) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Sala {r.Id} ({r.Name}): luz assada: {faces} triângulos ({lisos} lisos), {lr.Pontos} pontos, {lr.Raios / 1000.0:0.#} mil raios; luz média {lr.Media:0.00}, máxima {lr.Maximo:0.00}")
        + (lr.Estourados > 0 ? $", {lr.Estourados} cantos acima do teto da GPU (2x)" : "");

    /// <summary>
    /// O bloco da oclusão de ambiente de um TMD (item 52a), lido pelo room_render.c (Tmd_Bind): "AOC1", u32 primitivas e,
    /// para cada primitiva na ordem do TMD, os 3 vértices (I0, I1, I2) com 3 bytes cada (R, G, B; 128 = nada muda), até
    /// múltiplo de 4. O ponto de cada vértice é a posição dele com a normal da face (a mesma da luz do console).
    /// </summary>
    public static byte[] OclusaoBloco(Assets.Model.MeshData md, Luz.OclusaoAmbiente oc, Luz.OclusaoParametros par)
    {
        var pontos = new List<(Vector3 P, Vector3 N)>(md.Triangles.Count * 3);
        foreach (Assets.Model.TriangleFace f in md.Triangles)
        {
            Vector3 n = f.Normal;
            if (n.LengthSquared() < 1e-12f) n = Vector3.Cross(md.Positions[f.I1] - md.Positions[f.I0], md.Positions[f.I2] - md.Positions[f.I0]);
            n = n.LengthSquared() < 1e-12f ? -Vector3.UnitY : Vector3.Normalize(n);
            pontos.Add((md.Positions[f.I0], n));
            pontos.Add((md.Positions[f.I1], n));
            pontos.Add((md.Positions[f.I2], n));
        }
        Vector3[] fat = oc.Fatores(pontos, par);
        byte[] b = new byte[(8 + fat.Length * 3 + 3) & ~3];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(b, OclusaoMagica);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), (uint)md.Triangles.Count);
        for (int i = 0; i < fat.Length; i++)
        {
            var (r, g, bl) = Luz.OclusaoAmbiente.Bytes(fat[i]);
            b[8 + i * 3] = r;
            b[9 + i * 3] = g;
            b[10 + i * 3] = bl;
        }
        return b;
    }

    /// <summary>Quantos vértices do bloco escurecem (algum canal abaixo de 128).</summary>
    public static int OclusaoEscurecidos(byte[] bloco)
    {
        int n = 0, total = bloco.Length >= 8 ? (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bloco.AsSpan(4)) * 3 : 0;
        for (int i = 0; i < total && 10 + i * 3 < bloco.Length; i++) n += bloco[8 + i * 3] < 128 || bloco[9 + i * 3] < 128 || bloco[10 + i * 3] < 128 ? 1 : 0;
        return n;
    }

    /// <summary>Vista (mundo → câmera) a partir da matriz de mundo da câmera, ignorando a escala.</summary>
    /// <summary>
    /// Os nomes das entidades da sala na ordem em que o build as exporta (os objetos soltos que não são peças de um
    /// personagem): o que o script pode esconder, mostrar e girar.
    /// </summary>
    public static List<string> EntidadesDaSala(SceneDocument doc)
    {
        var partes = new HashSet<Guid>();
        foreach (SceneObject ch in doc.Objects.Where(o => o.Clips != null))
        {
            foreach (SceneObject part in CharacterRig.Parts(doc, ch)) partes.Add(part.Id);
        }
        return [.. doc.Objects.Where(o => o.Kind == ObjectKind.Entity && !o.Hidden && !partes.Contains(o.Id)).Select(o => o.Name)];
    }

    public static Matrix4x4 ViewFromCamera(Matrix4x4 cameraWorld)
    {
        Matrix4x4.Decompose(cameraWorld, out _, out Quaternion q, out Vector3 t);
        Matrix4x4 rigid = Matrix4x4.CreateFromQuaternion(q) * Matrix4x4.CreateTranslation(t);
        Matrix4x4.Invert(rigid, out Matrix4x4 view);
        return view;
    }

    /// <summary>
    /// O jogo pode ser terminado? Da primeira sala, anda pelos portais abertos, pega os itens das salas alcançadas e
    /// abre as portas cujo item já tem, até não mudar mais. Devolve o problema se a sala do final não for alcançada
    /// (ex.: a chave está atrás da porta que ela mesma abre), ou null.
    /// </summary>
    public static string? EndingUnreachable(WorldFile world, GameFlowDef flow, IReadOnlyList<(uint Room, byte Item)>? scriptItems = null)
    {
        if (flow.EndingRoom == 0 || world.Rooms.Count == 0 || world.Rooms.All(r => r.Id != flow.EndingRoom)) return null;
        var reached = new HashSet<uint> { world.Rooms[0].Id };
        var items = new HashSet<byte>();
        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (WorldRoomDef r in world.Rooms.Where(r => reached.Contains(r.Id)))
            {
                foreach (WorldInteractionDef it in r.Interactions.Where(i => i.Kind == InteractionKind.Item)) changed |= items.Add(it.ItemId);
            }
            // 25/10: os itens que o eventos.ps1s dá (na sala do "entrar_sala", ou em qualquer uma nos outros eventos)
            foreach (var (sala, item) in scriptItems ?? [])
            {
                if (sala == 0 || reached.Contains(sala)) changed |= items.Add(item);
            }
            foreach (WorldPortalDef p in world.Portals.Where(p => reached.Contains(p.From) && (p.RequiresItem == 0 || items.Contains(p.RequiresItem))))
            {
                changed |= reached.Add(p.To);
            }
            // 07/11/2026: a travessia (o gancho) também leva a outra sala
            foreach (WorldRoomDef r in world.Rooms.Where(r => reached.Contains(r.Id)))
            {
                foreach (WorldInteractionDef t in r.Interactions.Where(t => t.Kind == InteractionKind.Travessia && t.SalaDestino != 0))
                    changed |= reached.Add(t.SalaDestino);
            }
        }
        if (reached.Contains(flow.EndingRoom)) return null;
        var locked = world.Portals.Where(p => reached.Contains(p.From) && !reached.Contains(p.To) && p.RequiresItem != 0).Select(p => $"{p.From}->{p.To} (item {p.RequiresItem})");
        return $"O final (sala {flow.EndingRoom}) não pode ser alcançado a partir da sala {world.Rooms[0].Id}" +
               (locked.Any() ? $": portas trancadas sem o item ao alcance: {string.Join(", ", locked)}." : ": nenhum portal leva até ela.");
    }

    /// <summary>Exporta o mundo se o projeto tiver <c>rooms.json</c>; senão devolve null (projeto sem mundo).</summary>
    public static WorldBuildResult? BuildIfPresent(string projectDir)
    {
        WorldFile? world;
        try
        {
            world = WorldFile.TryLoad(projectDir);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            return new WorldBuildResult([], [$"rooms.json inválido: {ex.Message}"], [], new WorldRoomsWriteResult(false, false, "não gerado"));
        }
        return world == null ? null : Build(projectDir, world);
    }

    public static WorldBuildResult Build(string projectDir, WorldFile world)
    {
        var problems = new List<string>();
        var log = new List<string>();
        var infos = new List<RoomBuildInfo>();
        var rooms = new List<RoomGraphRoom>();
        var fisicaObjs = new List<RoomFisicaExport>();
        int onceBit = 0; // o bit do "uma vez só" de cada inimigo com essa regra, no jogo todo (item 48d; o save guarda 64)
        string modelsDir = Path.Combine(projectDir, "assets", "models");
        var entityFiles = new Dictionary<SceneMesh, (string Path, int Triangles, List<string?> Lods)>(ReferenceEqualityComparer.Instance);
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (world.Rooms.Count == 0) problems.Add("O mundo não tem salas.");
        var stpTextures = new SortedSet<string>(StringComparer.Ordinal); // DT-421
        Luz.OclusaoParametros? aoPar = world.Oclusao is { Ligada: true } oo ? oo.Parametros() : null;
        if (aoPar != null && aoPar.Validar() is { Count: > 0 } aoErros)
        {
            problems.AddRange(aoErros.Select(e => $"rooms.json: oclusão: {e}."));
            aoPar = null;
        }
        Luz.LuzAssadaParametros? luzPar = world.LuzAssada is { Ligada: true } la ? la.Parametros() : null;
        if (luzPar != null && luzPar.Validar() is { Count: > 0 } luzErros)
        {
            problems.AddRange(luzErros.Select(e => $"rooms.json: luz assada: {e}."));
            luzPar = null;
        }
        // texturas: o mesmo lugar na VRAM que o estágio do CD vai dar (o TMD já sai com página, paleta e UV)
        int created = Textures.TextureLibrary.EnsureDefaults(projectDir);
        if (created > 0) log.Add($"Texturas: {created} texturas de exemplo criadas em assets/textures (tex_*.tim).");
        // neblina em imagem: a textura (gerada, com o bit de semitransparência) entra na biblioteca antes do plano da VRAM
        // o reflexo de metal (item 60e): a textura entra na biblioteca antes do plano da VRAM, se alguma entidade pede
        if (ReflexoTexture.Pedido(projectDir, world) && ReflexoTexture.Ensure(projectDir))
            log.Add($"Reflexo de metal: textura gerada em assets/textures/tex_{ReflexoTexture.Name}.tim (64x64, 4 bits, para somar).");
        if (world.Rooms.Any(r => r.FogImage is { Enabled: true }) && FogTexture.Ensure(projectDir))
        {
            log.Add($"Neblina em imagem: textura gerada em assets/textures/tex_{FogTexture.Name}.tim (64x64, 4 bits, semitransparente).");
        }
        // B5: as texturas dos decalques (a parede e a mancha já juntas) entram na biblioteca antes do plano da VRAM
        Dictionary<uint, List<(Textures.Decalques.Retangulo R, string Tex)>> decalquesPorSala = PrepararDecalques(projectDir, world, log, problems);
        Textures.TexturePlan texPlan = Textures.TexturePlan.Build(projectDir);
        bool texPlanReported = false;
        GameFlowDef flowForCollision;
        try
        {
            flowForCollision = GameFlowDef.Load(projectDir);
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            flowForCollision = new GameFlowDef(); // o erro do roteiro aparece mais adiante
        }
        foreach (WorldRoomDef r in world.Rooms)
        {
            var roomTextures = new HashSet<string>(StringComparer.Ordinal);
            var entityTextures = new HashSet<string>(StringComparer.Ordinal); // ficam sempre carregadas (com células)
            var chunks = new List<RoomChunkExport>();
            var cellExports = new List<(RoomCellExport Cell, HashSet<string> Textures)>();
            (byte[] Bytes, Luz.LuzAssada.Grade Grade)? sondasSala = null; // A4
            foreach (string lp in r.Light.Validate()) problems.Add($"Sala {r.Id}: luz: {lp}.");
            foreach (string fp in WorldRoomDef.ValidateFog(r.FogNear, r.FogFar)) problems.Add($"Sala {r.Id}: {fp}.");
            foreach (string fp in WorldRoomDef.ValidateFogColor(r.FogColor)) problems.Add($"Sala {r.Id}: {fp}.");
            foreach (string fp in WorldRoomDef.ValidateTexFar(r.TexFar)) problems.Add($"Sala {r.Id}: {fp}.");
            if (r.Ceu != null) foreach (string fp in r.Ceu.Validate()) problems.Add($"Sala {r.Id}: {fp}.");
            if (r.Ceu != null) foreach (string rp in WorldTerrainDef.ValidarRelevo(r.Terreno)) problems.Add($"Sala {r.Id}: {rp}."); // regra 19
            foreach (string wp in r.Clima?.Validate() ?? []) problems.Add($"Sala {r.Id}: {wp}.");
            foreach (string pp in WorldRoomDef.ValidatePocas(r.Pocas)) problems.Add($"Sala {r.Id}: {pp}.");
            foreach (string mp in r.Mar?.Validate() ?? []) problems.Add($"Sala {r.Id}: {mp}.");
            foreach (string tp in r.Terreno?.Validate() ?? []) problems.Add($"Sala {r.Id}: {tp}.");
            foreach (string fp in r.FogImage?.Validate() ?? []) problems.Add($"Sala {r.Id}: {fp}.");
            if (r.Interactions.Count > WorldInteractionDef.MaxPerRoom) problems.Add($"Sala {r.Id}: no máximo {WorldInteractionDef.MaxPerRoom} interações por sala.");
            for (int k = 0; k < r.Interactions.Count; k++)
            {
                foreach (string ip in r.Interactions[k].Validate()) problems.Add($"Sala {r.Id}: interação {k + 1}: {ip}.");
            }
            var doc = new SceneDocument();
            string scenePath = Path.Combine(projectDir, r.Scene.Replace('/', Path.DirectorySeparatorChar));
            if (r.Scene.Length > 0 && File.Exists(scenePath))
            {
                try
                {
                    doc.ReplaceAll(SceneFile.Load(scenePath));
                    // DT-421: as texturas dos objetos misturados ganham o bit STP na cópia do CD
                    foreach (SceneObject so in doc.Objects.Where(o => o.Mistura > 0 && o.Texture != null && !o.Hidden)) stpTextures.Add(so.Texture!.Name);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
                {
                    problems.Add($"Sala {r.Id}: cena '{r.Scene}' ilegível: {ex.Message}");
                }
            }
            else if (r.Scene.Length > 0)
            {
                log.Add($"Sala {r.Id} ({r.Name}): cena '{r.Scene}' ainda não existe — sala sem geometria.");
            }

            // cenário: um TMD por sala
            string? tmdCd = null;
            // polígonos enormes: divide em pedaços de até 4 m; o jogo divide de novo, na hora, só os colados na câmera
            List<SceneMesh> scenery;
            try
            {
                // os decalques (B5) não viram geometria: recortam a parede embaixo deles (ToMeshData)
                scenery = doc.BakedMeshes(kind: ObjectKind.Scenery).Where(m => m.Decalque == 0).Select(m => PrepareForExport(m, MaxEdgeMeters)).ToList();
            }
            catch (ArgumentException ex)
            {
                problems.Add($"Sala {r.Id}: cenário: {ex.Message}");
                scenery = [];
            }
            int sceneryTris = scenery.Sum(m => m.Triangles.Count);
            // P1 (30/10): a textura que vira risca num objeto fino e a repetição que corta o objeto (um aviso por nome de objeto,
            // com quantos iguais: as 10 travessas da cerca dão uma linha só)
            {
                var porNome = new Dictionary<string, (string Aviso, int Vezes)>(StringComparer.Ordinal);
                foreach (SceneMesh m in scenery)
                {
                    if (m.Texture is not { } tx || tx.Faixa > 0 || texPlan.Find(tx.Name) is not { } pt) continue;
                    var med = Textures.DensidadeTextura.Medir(m, tx.TileMeters, pt.Entry.Width, pt.Entry.Height);
                    foreach (string a in Textures.DensidadeTextura.Avisos(m.Name, tx.Name, tx.TileMeters, med))
                    {
                        string chave = m.Name + "|" + a.Contains("risca", StringComparison.Ordinal);
                        porNome[chave] = porNome.TryGetValue(chave, out var v) ? (v.Aviso, v.Vezes + 1) : (a, 1);
                    }
                }
                foreach (var (aviso, vezes) in porNome.Values)
                    log.Add($"Aviso: Sala {r.Id} ({r.Name}): {aviso}{(vezes > 1 ? $" ({vezes} objetos com o mesmo nome)" : "")}");
            }
            string? tmdPath = null;
            if (sceneryTris > 0)
            {
                string baseName = string.Create(CultureInfo.InvariantCulture, $"SALA{r.Id:000}");
                if (baseName.Length > 8) baseName = baseName[..8];
                try
                {
                    var texProblems = new List<string>();
                    // um pedaço por objeto (com a esfera que o envolve): o jogo pula os que estão fora da câmera
                    List<Textures.TexturePlan.DecalquePlanejado> roomDecals = decalquesPorSala.TryGetValue(r.Id, out var dl)
                        ? [.. dl.Select(d => texPlan.Find(d.Tex) is { } pt ? new Textures.TexturePlan.DecalquePlanejado(d.R, pt) : null).OfType<Textures.TexturePlan.DecalquePlanejado>()]
                        : [];
                    // A4: as sondas da luz dos personagens, depois da luz assada (a grade sobre o chão da sala)
                    void Sondas(List<Luz.LuzAssada.Face> facesSala, Luz.LuzAssada.Resultado lr)
                    {
                        var grade = Luz.LuzAssada.Grade.Sobre(r.BoundsMin[0], r.BoundsMin[2], r.BoundsMax[0], r.BoundsMax[2]);
                        var s = Luz.LuzAssada.Sondas(facesSala, lr, r.Light, [.. (r.Light.Points ?? []).Select(p => !p.Ligavel)], luzPar!, grade.Pontos().ToList());
                        sondasSala = (Luz.LuzAssada.SondasBytes(s), grade);
                        log.Add(string.Create(CultureInfo.InvariantCulture,
                            $"Sala {r.Id} ({r.Name}): luz dos personagens: {grade.Nx} x {grade.Nz} sondas a cada {grade.Passo:0.#} m (luz {s.Min(x => (x.Luz.X + x.Luz.Y + x.Luz.Z) / 3):0.00} a {s.Max(x => (x.Luz.X + x.Luz.Y + x.Luz.Z) / 3):0.00})."));
                    }
                    // A3: a luz direta da sala (sem subdividir) decide onde cortar os triângulos de cada pedaço
                    Luz.LuzAssada.Oraculo? oraculo = null;
                    int orcamentoLuz = 0, trisAntes = 0;
                    if (luzPar != null && world.LuzAssada.Subdividir)
                    {
                        var facesOr = scenery.SelectMany(m => FacesDaLuz(texPlan.ToMeshData([m], null, [], new HashSet<string>(StringComparer.Ordinal), roomDecals), texPlan)).ToList();
                        oraculo = new Luz.LuzAssada.Oraculo(facesOr, r.Light, [.. (r.Light.Points ?? []).Select(p => !p.Ligavel)], luzPar);
                        trisAntes = facesOr.Count;
                        orcamentoLuz = facesOr.Count * Math.Clamp(r.LuzExtraMax >= 0 ? r.LuzExtraMax : world.LuzAssada.ExtraMax, 0, 200) / 100;
                    }
                    Assets.Model.MeshData BuildPieces(IEnumerable<SceneMesh> pieces, HashSet<string> texUsed)
                    {
                        var md = new Assets.Model.MeshData();
                        uint primBytes = 0;
                        foreach (SceneMesh piece in pieces)
                        {
                            Assets.Model.MeshData part = texPlan.ToMeshData([piece], null, texProblems, texUsed, roomDecals);
                            if (oraculo != null)
                                part = Luz.LuzAssada.Subdividir(part, oraculo.Direta, world.LuzAssada.Tolerancia, world.LuzAssada.ArestaMin,
                                    Math.Clamp(world.LuzAssada.Niveis, 0, 4), ref orcamentoLuz);
                            // 07/11: as paredes grandes com textura saem divididas (a textura não entorta nem pula ao andar)
                            if (r.ArestaTextura > 0) part = Luz.LuzAssada.SubdividirTextura(part, r.ArestaTextura, 3);
                            if (part.Triangles.Count == 0) continue;
                            Vector3 min = part.Positions.Aggregate(Vector3.Min), max = part.Positions.Aggregate(Vector3.Max), center = (min + max) / 2;
                            float radius = part.Positions.Max(p => Vector3.Distance(p, center));
                            chunks.Add(new RoomChunkExport(primBytes, (ushort)Math.Min(ushort.MaxValue, part.Triangles.Count),
                                [(short)ToUnits(center.X), (short)ToUnits(center.Y), (short)ToUnits(center.Z)], ToUnits(radius) + 1));
                            primBytes += (uint)part.FaceTextures.Sum(f => f != null ? 24 : 16);
                            Append(md, part);
                        }
                        return md;
                    }
                    foreach (string lp in WorldRoomDef.ValidateLoadRadius(r.LoadRadius)) problems.Add($"Sala {r.Id}: {lp}.");
                    if (r.LoadRadius > 0 && WorldRoomDef.ValidateLoadRadius(r.LoadRadius).Count == 0)
                    {
                        // carregamento por distância: células de chão (pelo centro de cada objeto), um TMD por célula
                        float cell = WorldRoomDef.CellMeters(r.LoadRadius);
                        static Vector3 Mid(SceneMesh m) => (m.Positions.Aggregate(Vector3.Min) + m.Positions.Aggregate(Vector3.Max)) / 2;
                        var groups = scenery.Where(m => m.Triangles.Count > 0)
                            .GroupBy(m => ((int)MathF.Floor(Mid(m).X / cell), (int)MathF.Floor(Mid(m).Z / cell)))
                            .OrderBy(g => g.Key.Item2).ThenBy(g => g.Key.Item1).ToList();
                        int cellTris = 0, index = 0;
                        var cellMeshes = new List<(Assets.Model.MeshData Md, HashSet<string> Used, int First)>();
                        foreach (var g in groups)
                        {
                            var used = new HashSet<string>(StringComparer.Ordinal);
                            int first = chunks.Count;
                            Assets.Model.MeshData cmd = BuildPieces(g, used);
                            if (cmd.Triangles.Count == 0) continue;
                            cellMeshes.Add((cmd, used, first));
                        }
                        // a oclusão olha a sala inteira (a parede de uma célula escurece o chão da outra); a luz assada (A1)
                        // inclui a oclusão e a troca
                        List<byte[]>? cellLuz = null;
                        if (luzPar != null)
                        {
                            var (blocos, lr) = AssarSala(cellMeshes.Select(c => c.Md).ToList(), texPlan, r.Light, luzPar, out var facesSala);
                            cellLuz = blocos;
                            Sondas(facesSala, lr);
                            log.Add(RelatorioLuz(r, lr, cellMeshes.Sum(c => c.Md.Triangles.Count), blocos.Sum(Luz.LuzAssada.Lisos)));
                            if (oraculo != null) log.Add($"Sala {r.Id} ({r.Name}): subdivisão pela luz (A3): {cellMeshes.Sum(c => c.Md.Triangles.Count) - trisAntes} triângulos a mais (teto {world.LuzAssada.ExtraMax}%).");
                        }
                        Luz.OclusaoAmbiente? cellAo = aoPar != null && cellLuz == null ? new Luz.OclusaoAmbiente(cellMeshes.SelectMany(c => Oclusores(c.Md, texPlan)).ToList()) : null;
                        int aoDark = 0, aoTotal = 0, smoothCorners = 0;
                        for (int ci = 0; ci < cellMeshes.Count; ci++)
                        {
                            var (md, used, first) = cellMeshes[ci];
                            int chunkEnd = ci + 1 < cellMeshes.Count ? cellMeshes[ci + 1].First : chunks.Count;
                            roomTextures.UnionWith(used);
                            string cellName = string.Create(CultureInfo.InvariantCulture, $"R{r.Id:00}C{index:000}");
                            if (cellName.Length > 8) cellName = cellName[..8];
                            byte[]? ao = cellAo != null ? OclusaoBloco(md, cellAo, aoPar!) : null;
                            if (ao != null)
                            {
                                aoDark += OclusaoEscurecidos(ao);
                                aoTotal += md.Triangles.Count * 3;
                            }
                            byte[]? suave = world.Suavizacao.Ligada ? Luz.Suavizacao.Bloco(md, world.Suavizacao.Angulo) : null;
                            if (suave != null) smoothCorners += Luz.Suavizacao.Suavizados(md, world.Suavizacao.Angulo);
                            string path = world.Quads
                                ? WriteTmd(md, cellName, projectDir, ao, suave, cellLuz?[ci], chunks, first, chunkEnd)
                                : WriteTmd(md, cellName, projectDir, ao, suave, cellLuz?[ci]);
                            tmdPath ??= path;
                            usedNames.Add(cellName);
                            Vector3 min = md.Positions.Aggregate(Vector3.Min), max = md.Positions.Aggregate(Vector3.Max), center = (min + max) / 2;
                            float radius = md.Positions.Max(p => Vector3.Distance(p, center));
                            cellExports.Add((new RoomCellExport($"\\ASSETS\\MODELS\\{AssetCdStager.ToIsoBase(cellName)}.TMD;1",
                                [(short)ToUnits(center.X), (short)ToUnits(center.Y), (short)ToUnits(center.Z)], ToUnits(radius) + 1,
                                (ushort)first, (ushort)(chunkEnd - first), 0, (uint)new FileInfo(path).Length,
                                world.Quads ? PrimitivasDoTmd(path) : (uint)md.Triangles.Count), used));
                            cellTris += md.Triangles.Count;
                            index++;
                        }
                        sceneryTris = cellTris;
                        if (cellAo != null)
                            log.Add(string.Create(CultureInfo.InvariantCulture, $"Sala {r.Id} ({r.Name}): oclusão de ambiente: {aoDark} de {aoTotal} vértices escurecidos."));
                        if (world.Suavizacao.Ligada)
                            log.Add(string.Create(CultureInfo.InvariantCulture, $"Sala {r.Id} ({r.Name}): luz suavizada (até {world.Suavizacao.Angulo:0.#}°): {smoothCorners} cantos."));
                        log.Add(string.Create(CultureInfo.InvariantCulture,
                            $"Sala {r.Id} ({r.Name}): carregamento por distância: {cellExports.Count} células de {cell:0.#} m, carrega até {r.LoadRadius:0.#} m do jogador."));
                    }
                    else
                    {
                        int chunk0 = chunks.Count;
                        Assets.Model.MeshData md = BuildPieces(scenery, roomTextures);
                        sceneryTris = md.Triangles.Count;
                        // 29/10: a lanterna conta a luz por vértice (room_render.c, FLASH_MAX_VERTS); acima, ela não acende a sala
                        if (md.Positions.Count > FlashMaxVerts)
                            log.Add(string.Create(CultureInfo.InvariantCulture,
                                $"⚠ Sala {r.Id} ({r.Name}): {md.Positions.Count} vértices: a lanterna só acende salas com até {FlashMaxVerts} (junte objetos ou divida a sala em células)."));
                        byte[]? ao = null, luzBloco = null;
                        if (luzPar != null)
                        {
                            var (blocos, lr) = AssarSala([md], texPlan, r.Light, luzPar, out var facesSala);
                            luzBloco = blocos[0];
                            Sondas(facesSala, lr);
                            log.Add(RelatorioLuz(r, lr, md.Triangles.Count, Luz.LuzAssada.Lisos(luzBloco)));
                            if (oraculo != null) log.Add($"Sala {r.Id} ({r.Name}): subdivisão pela luz (A3): {md.Triangles.Count - trisAntes} triângulos a mais (teto {world.LuzAssada.ExtraMax}%).");
                        }
                        else if (aoPar != null)
                        {
                            ao = OclusaoBloco(md, new Luz.OclusaoAmbiente(Oclusores(md, texPlan)), aoPar);
                            log.Add(string.Create(CultureInfo.InvariantCulture,
                                $"Sala {r.Id} ({r.Name}): oclusão de ambiente: {OclusaoEscurecidos(ao)} de {md.Triangles.Count * 3} vértices escurecidos."));
                        }
                        byte[]? suave = null;
                        if (world.Suavizacao.Ligada)
                        {
                            suave = Luz.Suavizacao.Bloco(md, world.Suavizacao.Angulo);
                            log.Add(string.Create(CultureInfo.InvariantCulture,
                                $"Sala {r.Id} ({r.Name}): luz suavizada (até {world.Suavizacao.Angulo:0.#}°): {Luz.Suavizacao.Suavizados(md, world.Suavizacao.Angulo)} de {md.Triangles.Count * 3} cantos."));
                        }
                        string path = world.Quads
                            ? WriteTmd(md, baseName, projectDir, ao, suave, luzBloco, chunks, chunk0, chunks.Count)
                            : WriteTmd(md, baseName, projectDir, ao, suave, luzBloco);
                        tmdPath = path;
                        usedNames.Add(baseName);
                        tmdCd = $"\\ASSETS\\MODELS\\{AssetCdStager.ToIsoBase(baseName)}.TMD;1";
                    }
                    problems.AddRange(texProblems.Select(p => $"Sala {r.Id}: {p}"));
                }
                catch (ArgumentException ex)
                {
                    problems.Add($"Sala {r.Id}: cenário fora dos limites do TMD: {ex.Message}");
                }
            }

            // câmera da sala (a 1ª) e as câmeras com gatilho (item 6: a que tem o jogador no gatilho é a usada)
            GteMatrix? camera = null;
            RoomPreBgExport? defaultPreBg = null;
            SceneObject? cam = doc.Objects.FirstOrDefault(o => o.Kind == ObjectKind.Camera);
            if (cam != null)
            {
                try
                {
                    camera = ToGte(ViewFromCamera(doc.WorldMatrix(cam)));
                    if (!string.IsNullOrWhiteSpace(cam.FundoImagem))
                        defaultPreBg = Ps1FundoPreBuilder.CompilarFundo(projectDir, r.Id, 0, cam.FundoImagem!, cam.FundoBpp,
                            Ps1FundoPreBuilder.MesclarMascaras(doc, cam), problems);
                }
                catch (ArgumentOutOfRangeException ex)
                {
                    problems.Add($"Sala {r.Id}: câmera '{cam.Name}': {ex.Message}");
                }
            }
            var cameraZones = new List<RoomCameraZoneExport>();
            int czIndex = 1;
            foreach (SceneObject c in doc.Objects.Where(o => o.Kind == ObjectKind.Camera && !o.Hidden && o.Gatilho is { Length: 4 }))
            {
                try
                {
                    float[] g = c.Gatilho!;
                    RoomPreBgExport? zBg = !string.IsNullOrWhiteSpace(c.FundoImagem)
                        ? Ps1FundoPreBuilder.CompilarFundo(projectDir, r.Id, czIndex, c.FundoImagem!, c.FundoBpp,
                            Ps1FundoPreBuilder.MesclarMascaras(doc, c), problems)
                        : null;
                    cameraZones.Add(new RoomCameraZoneExport(ToUnits(g[0]), ToUnits(g[1]), ToUnits(g[2]), ToUnits(g[3]), ToGte(ViewFromCamera(doc.WorldMatrix(c)))) { PreBg = zBg });
                    czIndex++;
                }
                catch (ArgumentOutOfRangeException ex)
                {
                    problems.Add($"Sala {r.Id}: câmera '{c.Name}': {ex.Message}");
                }
            }
            if (doc.Objects.Count(o => o.Kind == ObjectKind.Camera) > 1) log.Add($"Sala {r.Id}: mais de uma câmera; usada '{cam!.Name}'.");

            // entidades: TMD por malha (compartilhado) + matriz de mundo
            var entities = new List<RoomEntityExport>();
            var tentacles = new List<RoomTentacleExport>();
            foreach (SceneObject te in doc.Objects.Where(o => o.Tentaculo != null && !o.Hidden))
            {
                if (tentacles.Count >= 4) break;
                TentaculoConfig tc = te.Tentaculo!;
                Vector3 wp = Vector3.Transform(Vector3.Zero, doc.WorldMatrix(te));
                float[] rel = tc.AlvoRelativo is { Length: >= 3 } ? tc.AlvoRelativo : [2.0f, -1.2f, 0.5f];
                static short ClampS16(int v) => (short)Math.Clamp(v, short.MinValue, short.MaxValue);
                byte[] cb = tc.CorBase is { Length: >= 3 } ? tc.CorBase : [(byte)70, (byte)155, (byte)255];
                byte[] ct = tc.CorPonta is { Length: >= 3 } ? tc.CorPonta : [(byte)190, (byte)235, (byte)255];
                tentacles.Add(new RoomTentacleExport(
                    ClampS16(ToUnits(wp.X)), ClampS16(ToUnits(wp.Y)), ClampS16(ToUnits(wp.Z)),
                    ClampS16(ToUnits(wp.X + rel[0])), ClampS16(ToUnits(wp.Y + rel[1])), ClampS16(ToUnits(wp.Z + rel[2])),
                    ClampS16(Math.Max(256, ToUnits(tc.Comprimento))),
                    ClampS16(ToUnits(tc.Amplitude)),
                    ClampS16(Math.Max(16, ToUnits(tc.RaioBase))),
                    ClampS16(Math.Max(8, ToUnits(tc.RaioPonta))),
                    ClampS16(ToUnits(tc.RaioCurl)),
                    (ushort)Math.Clamp((int)MathF.Round(tc.BlendPose * 4096f), 0, 4096),
                    (byte)Math.Clamp(tc.Segmentos, 6, 18),
                    (byte)tc.Modo,
                    (byte)(tc.Semitransparente ? 1 : 0),
                    (byte)Math.Clamp((int)MathF.Round(tc.Frequencia * 16f), 1, 255),
                    cb[0], cb[1], cb[2], ct[0], ct[1], ct[2]));
            }
            foreach (SceneObject fo in doc.Objects.Where(o => o.FisicaObj != null && !o.Hidden))
            {
                Vector3 wp = Vector3.Transform(Vector3.Zero, doc.WorldMatrix(fo));
                fisicaObjs.Add(FisicaMundoCodegen.FromSceneObject((ushort)r.Id, wp, fo.Scale, fo.FisicaObj!));
            }
            int entityTris = 0;
            // personagens (raiz com clipes e as peças) não viram entidades paradas no TMD da sala. Os inimigos viram
            // a lista de inimigos da sala (o modelo vai para characters_data.c pelo CharacterBuilder).
            var characterParts = new HashSet<Guid>();
            var enemies = new List<RoomEnemyExport>();
            var npcs = new List<RoomNpcExport>();
            int enemyTris = 0;
            foreach (SceneObject ch in doc.Objects.Where(o => o.Clips != null))
            {
                foreach (SceneObject part in CharacterRig.Parts(doc, ch)) characterParts.Add(part.Id);
                if (ch.Profile is { Role: CharacterRole.Neutro, Npc: true } np && !ch.Hidden)
                {
                    // Bloco 3: o NPC (anda na caixa dele, olha o jogador e fala)
                    Matrix4x4 nw = doc.WorldMatrix(ch);
                    Vector3 npos = Vector3.Transform(Vector3.Zero, nw);
                    Vector3 nf = Vector3.TransformNormal(Vector3.UnitZ, nw);
                    nf.Y = 0;
                    nf = nf.LengthSquared() > 1e-8f ? Vector3.Normalize(nf) : Vector3.UnitZ;
                    foreach (string erro in np.Validate()) problems.Add($"Sala {r.Id}: NPC '{ch.Name}': {erro}.");
                    if (npcs.Count >= MaxNpcsPerRoom)
                    {
                        problems.Add($"Sala {r.Id}: mais de {MaxNpcsPerRoom} NPCs (o jogo aceita até {MaxNpcsPerRoom} por sala).");
                        continue;
                    }
                    npcs.Add(new RoomNpcExport(ch.Name, [ToUnits(npos.X), ToUnits(npos.Y), ToUnits(npos.Z)],
                        (short)MathF.Round(nf.X * 4096), (short)MathF.Round(nf.Z * 4096),
                        (ushort)Math.Clamp(ToUnits(np.NpcZonaLargura / 2), 0, 32000), (ushort)Math.Clamp(ToUnits(np.NpcZonaFundo / 2), 0, 32000),
                        (byte)Math.Clamp(np.NpcTimbre, 0, CharacterProfile.NpcTimbres.Length - 1),
                        [.. (np.NpcFala ?? []).Take(CharacterProfile.NpcLinhas).Select(l => l ?? "")],
                        (byte)Math.Clamp(np.NpcFlag, 0, 255), (byte)Math.Clamp(np.NpcAteFlag, 0, 255), np.NpcSeguir));
                    continue;
                }
                if (ch.Profile is not { Role: CharacterRole.Inimigo } || ch.Hidden)
                {
                    log.Add($"Sala {r.Id}: personagem '{ch.Name}' não é inimigo; fica fora da sala (o jogador vem de characters/).");
                    continue;
                }
                enemyTris += CharacterRig.Parts(doc, ch).Sum(p => p.Hidden ? 0 : p.Mesh.Triangles.Count);
                Matrix4x4 w = doc.WorldMatrix(ch);
                Vector3 pos = Vector3.Transform(Vector3.Zero, w);
                Vector3 fwd = Vector3.TransformNormal(Vector3.UnitZ, w);
                fwd.Y = 0;
                fwd = fwd.LengthSquared() > 1e-8f ? Vector3.Normalize(fwd) : Vector3.UnitZ;
                // fora de ±32 m o gerador do C recusa (CheckInt16) e o problema aparece no build
                CharacterProfile sp = ch.Profile;
                byte bit = 0xFF;
                if (sp.SpawnOnce)
                {
                    if (onceBit < MaxSpawnOnceBits) bit = (byte)onceBit++;
                    else problems.Add($"Sala {r.Id}: '{ch.Name}': mais de {MaxSpawnOnceBits} inimigos \"uma vez só\" no jogo (o save guarda {MaxSpawnOnceBits}).");
                }
                // a variação de cor escolhida (DT-232): no jogo 0 = em roda, 1 = a base, k + 1 = a variação k
                int nPaletas = sp.Paletas?.Count ?? 0;
                if (sp.SpawnPalette > nPaletas)
                    problems.Add($"Sala {r.Id}: '{ch.Name}': a variação de cor {sp.SpawnPalette} não existe (o personagem tem {nPaletas}; 0 é a base).");
                byte paleta = sp.SpawnPalette < 0 ? (byte)0 : (byte)(Math.Min(sp.SpawnPalette, nPaletas) + 1);
                // a flag dos scripts para nascer: N ligada, ou 0x80 | N desligada (fora de 1 a 32 o Validate do perfil recusa)
                int fl = Math.Clamp(sp.SpawnFlag, -32, 32);
                byte flag = fl > 0 ? (byte)fl : fl < 0 ? (byte)(0x80 | -fl) : (byte)0;
                enemies.Add(new RoomEnemyExport(ch.Name, [ToUnits(pos.X), ToUnits(pos.Y), ToUnits(pos.Z)],
                    (short)MathF.Round(fwd.X * 4096), (short)MathF.Round(fwd.Z * 4096), (byte)Math.Clamp(sp.SpawnMax, 1, 8),
                    (byte)Math.Clamp(sp.SpawnTotal, 0, 99), sp.SpawnNear, (ushort)Math.Clamp(MathF.Round(sp.SpawnDistance * 10f), 0f, 640f),
                    (ushort)Math.Clamp(MathF.Round(sp.SpawnCooldown * 1000f), 0f, 60000f), bit, paleta, flag));
            }
            // os spawns (item 48d): os que podem estar vivos ao mesmo tempo, somados; o PS1 aguenta 4 a 6 com folga
            int aoMesmoTempo = enemies.Sum(e => (int)e.MaxAlive);
            if (aoMesmoTempo > MaxEnemiesPerRoom)
            {
                problems.Add($"Sala {r.Id}: até {aoMesmoTempo} inimigos ao mesmo tempo (o jogo aceita até {MaxEnemiesPerRoom} por sala).");
            }
            else if (aoMesmoTempo > SpawnAviso)
            {
                log.Add($"⚠ Sala {r.Id}: até {aoMesmoTempo} inimigos ao mesmo tempo; acima de {SpawnAviso} pesam no processador do PS1.");
            }
            bool roomReflexo = false; // item 60e: alguma entidade da sala com reflexo
            var entityNames = new List<string>(); // na ordem da exportação: a caixa de colisão de uma entidade aponta para ela
            foreach (SceneObject e in doc.Objects.Where(o => o.Kind == ObjectKind.Entity && !o.Hidden && o.Tentaculo == null && o.FisicaObj == null && !characterParts.Contains(o.Id)))
            {
                try
                {
                    float reflexo = Math.Clamp(e.Reflexo, 0f, 1f);
                    if (reflexo > 0) roomReflexo = true;
                    if (reflexo > 0 || !entityFiles.TryGetValue(e.Mesh, out var cdPath))
                    {
                        string baseName = AssetCdStager.ToIsoBase(e.Name);
                        if (baseName.Length == 0) baseName = "ENTIDADE";
                        string unique = baseName;
                        for (int n = 1; usedNames.Contains(unique); n++)
                        {
                            string suffix = n.ToString(CultureInfo.InvariantCulture);
                            unique = baseName[..Math.Min(baseName.Length, 8 - suffix.Length)] + suffix;
                        }
                        usedNames.Add(unique);
                        // a malha da entidade fica no espaço local: a aresta máxima desconta a escala do objeto
                        var withTex = e.Mesh.Clone();
                        withTex.Texture = e.Texture;
                        withTex.Mistura = e.Mistura; // DT-421
                        SceneMesh local = PrepareForExport(withTex, MaxEdgeMeters / MaxScale(doc.WorldMatrix(e)));
                        // a repetição da textura é medida em metros do mundo: a escala do objeto entra na UV
                        Matrix4x4 ew = doc.WorldMatrix(e);
                        var scale = new Vector3(new Vector3(ew.M11, ew.M12, ew.M13).Length(), new Vector3(ew.M21, ew.M22, ew.M23).Length(), new Vector3(ew.M31, ew.M32, ew.M33).Length());
                        var texProblems = new List<string>();
                        Assets.Model.MeshData md = texPlan.ToMeshData([local], p => p * scale, texProblems, entityTextures);
                        roomTextures.UnionWith(entityTextures);
                        problems.AddRange(texProblems.Select(p => $"Sala {r.Id}: {p}"));
                        // item 60e: o reflexo pede a normal suave de cada canto (a UV da textura de reflexo sai dela)
                        WriteTmd(md, unique, projectDir, null, reflexo > 0 ? Luz.Suavizacao.Bloco(md, Luz.Suavizacao.AnguloReflexo) : null);
                        // níveis de detalhe (LOD1..LOD3): cada um vira um TMD com o nome da entidade + o número do nível
                        var lods = new List<string?>();
                        foreach (SceneMesh? lvl in Scene.MeshLod.Levels(local))
                        {
                            if (lvl == null)
                            {
                                lods.Add(null);
                                continue;
                            }
                            string lodName = unique[..Math.Min(unique.Length, 7)] + (lods.Count + 1).ToString(CultureInfo.InvariantCulture);
                            for (int n = 1; usedNames.Contains(lodName); n++)
                            {
                                string suffix = n.ToString(CultureInfo.InvariantCulture) + (lods.Count + 1).ToString(CultureInfo.InvariantCulture);
                                lodName = unique[..Math.Min(unique.Length, 8 - suffix.Length)] + suffix;
                            }
                            usedNames.Add(lodName);
                            Assets.Model.MeshData lmd = texPlan.ToMeshData([lvl], p => p * scale, texProblems, entityTextures);
                            WriteTmd(lmd, lodName, projectDir, null, reflexo > 0 ? Luz.Suavizacao.Bloco(lmd, Luz.Suavizacao.AnguloReflexo) : null);
                            lods.Add($"\\ASSETS\\MODELS\\{lodName}.TMD;1");
                        }
                        cdPath = ($"\\ASSETS\\MODELS\\{unique}.TMD;1", md.Triangles.Count, lods);
                        if (e.Texture == null && reflexo <= 0) entityFiles[e.Mesh] = cdPath; // com textura (a escala muda a UV) ou reflexo: não reaproveita
                    }
                    // entidade que é o objeto de um item: some quando o jogador pega
                    byte itemId = r.Interactions.FirstOrDefault(it => it.Kind == InteractionKind.Item && it.ItemObject.Length > 0 &&
                        string.Equals(it.ItemObject, e.Name, StringComparison.Ordinal))?.ItemId ?? 0;
                    entities.Add(new RoomEntityExport(cdPath.Path, ToGte(doc.WorldMatrix(e))) { ItemId = itemId, LodCdPaths = cdPath.Lods, NameHash = Scripting.ScriptCompiler.NomeHash(e.Name), Reflexo = (byte)MathF.Round(reflexo * 255) });
                    entityNames.Add(e.Name);
                    entityTris += cdPath.Triangles;
                }
                catch (ArgumentException ex)
                {
                    problems.Add($"Sala {r.Id}: entidade '{e.Name}': {ex.Message}");
                }
            }

            // colisão automática (o jogador e os inimigos não atravessam o cenário) e o terreno do piso (som dos passos):
            // as áreas das portas desta sala e a do final ficam livres para o jogador chegar nelas
            // com os pisos (degraus, rampas, plataformas, andares) e as paredes em cada andar que eles criam
            List<ColliderBox> colliderBoxes = CaixasDaSala(doc, world, flowForCollision, r, characterParts);
            if (colliderBoxes.Count > RoomCollision.MaxBoxes)
            {
                problems.Add($"Sala {r.Id}: {colliderBoxes.Count} caixas de colisão (o jogo aceita até {RoomCollision.MaxBoxes}); simplifique o cenário ou marque objetos como atravessáveis.");
            }
            List<SurfaceBox> surfaceBoxes = RoomCollision.Surfaces(doc.Objects, doc.WorldMatrix, characterParts);

            bool fogImage = r.FogImage is { Enabled: true } && texPlan.Find(FogTexture.Name) != null;
            bool reflexoTex = roomReflexo && texPlan.Find(ReflexoTexture.Name) != null;
            if (reflexoTex)
            {
                roomTextures.Add(ReflexoTexture.Name);
                entityTextures.Add(ReflexoTexture.Name); // com células: fica sempre carregada
            }
            else if (roomReflexo) log.Add($"⚠ Sala {r.Id}: entidade com reflexo, mas a textura tex_{ReflexoTexture.Name}.tim não entrou no plano da VRAM.");
            if (fogImage)
            {
                roomTextures.Add(FogTexture.Name);
                entityTextures.Add(FogTexture.Name); // com células: fica sempre carregada
            }
            foreach (WorldInteractionDef it in r.Interactions.Where(x => x.Kind == InteractionKind.Enigma && !string.IsNullOrWhiteSpace(x.EnigmaTextura)))
            {
                if (texPlan.Find(it.EnigmaTextura) != null)
                {
                    roomTextures.Add(it.EnigmaTextura);
                    entityTextures.Add(it.EnigmaTextura);
                }
                else
                {
                    problems.Add($"Sala {r.Id}: o puzzle '{it.EnigmaTitulo}' pede a textura '{it.EnigmaTextura}', que não foi encontrada na biblioteca de texturas.");
                }
            }
            List<string> sortedTextures = [.. roomTextures.OrderBy(n => n, StringComparer.Ordinal)];
            // a paleta animada (item 58, 1c): a textura tem de ser desta sala; a paleta dela vem do plano da VRAM
            var palCycles = new List<RoomPalCycleExport>();
            if (r.PaletteCycles is { Count: > 0 } pcs)
            {
                if (pcs.Count > WorldPaletteCycleDef.MaxPerRoom) problems.Add($"Sala {r.Id}: no máximo {WorldPaletteCycleDef.MaxPerRoom} paletas animadas.");
                foreach (WorldPaletteCycleDef pc in pcs.Take(WorldPaletteCycleDef.MaxPerRoom))
                {
                    int ti = sortedTextures.IndexOf(pc.Texture);
                    Textures.PlannedTexture? pt = texPlan.Find(pc.Texture);
                    if (ti < 0 || pt == null)
                    {
                        problems.Add($"Sala {r.Id}: a paleta animada pede a textura '{pc.Texture}', que esta sala não usa.");
                        continue;
                    }
                    List<string> pp = pc.Validate(pt.Entry.Bpp == 8 ? 256 : 16);
                    problems.AddRange(pp.Select(x => $"Sala {r.Id}: {x}."));
                    if (pp.Count == 0)
                        palCycles.Add(new RoomPalCycleExport((ushort)((pt.Cba & 0x3F) * 16), (ushort)(pt.Cba >> 6), (byte)ti, (byte)pc.First, (byte)pc.Count, (byte)pc.Frames));
                }
            }
            uint Mask(HashSet<string> names)
            {
                uint m = 0;
                for (int k = 0; k < sortedTextures.Count && k < 32; k++) if (names.Contains(sortedTextures[k])) m |= 1u << k;
                return m;
            }
            foreach (WorldInteractionDef it in r.Interactions.Where(x => x.Kind == InteractionKind.Item && x.ItemObject.Length > 0))
            {
                if (!doc.Objects.Any(o => o.Kind == ObjectKind.Entity && !o.Hidden && string.Equals(o.Name, it.ItemObject, StringComparison.Ordinal)))
                {
                    problems.Add($"Sala {r.Id}: o objeto '{it.ItemObject}' do item {it.ItemId} precisa ser uma entidade da cena (o cenário não some).");
                }
            }
            if (roomTextures.Count > 0 && !texPlanReported)
            {
                problems.AddRange(texPlan.Problems.Select(p => "Texturas: " + p));
                texPlanReported = true;
            }
            int total = sceneryTris + entityTris + enemyTris;
            if (total > MaxTrianglesPerFrame)
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture,
                    $"Sala {r.Id} ({r.Name}): {total} triângulos passam do buffer de primitivas do jogo ({MaxTrianglesPerFrame} por quadro)."));
            }
            infos.Add(new RoomBuildInfo(r.Id, r.Name, sceneryTris, entityTris, entities.Count, camera != null, tmdPath));
            log.Add($"Sala {r.Id}: colisão automática com {colliderBoxes.Count} caixa(s), {surfaceBoxes.Count} área(s) de terreno.");
            log.Add(string.Create(CultureInfo.InvariantCulture,
                $"Sala {r.Id} ({r.Name}): cenário {sceneryTris} tri · {entities.Count} entidade(s) {entityTris} tri · {enemies.Count} inimigo(s) {enemyTris} tri · câmera: {(camera != null ? "sim" : "não (vista padrão)")} · {total}/{MaxTrianglesPerFrame} tri do buffer."));

            // o reverb (item 52b): o escolhido à mão, ou o automático pelo volume da sala (a caixa do cenário; sem cenário,
            // os limites da sala)
            byte reverb = r.ReverbMode;
            if (!r.ReverbIsManual)
            {
                double volume = RoomVolumeM3(scenery, r);
                reverb = (byte)SpuReverbPresets.ModoPeloVolume(volume);
                log.Add(string.Create(CultureInfo.InvariantCulture,
                    $"Sala {r.Id} ({r.Name}): reverb automático {SpuReverbPresets.Names[reverb]} ({volume:0} m³)."));
            }
            infos[^1] = infos[^1] with { Reverb = reverb };
            try
            {
                rooms.Add(new RoomGraphRoom(r.Id, r.Name, tmdCd ?? string.Empty, r.TimAsset,
                    ToUnits(r.BoundsMin[0]), ToUnits(r.BoundsMin[1]), ToUnits(r.BoundsMin[2]),
                    ToUnits(r.BoundsMax[0]), ToUnits(r.BoundsMax[1]), ToUnits(r.BoundsMax[2]),
                    r.EstimatedRamBytes, r.AmbientSfxId, r.CddaTrack, reverb, r.Atmosphere)
                {
                    TmdCdPath = tmdCd, Camera = camera, CameraZones = cameraZones, Entities = entities, Disc = CdRom.Ps1MultiDisco.DiscoDa(r),
                    Hazards = [.. r.Hazards.Select(h => new RoomHazardExport([.. h.Min.Select(ToUnits)], [.. h.Max.Select(ToUnits)], h.DamagePerSecond, (byte)h.Kind))],
                    Enemies = enemies,
                    Npcs = npcs,
                    Textures = [.. sortedTextures.Select(n => texPlan.Find(n)!.CdPath)],
                    Cells = [.. cellExports.Select(c => c.Cell with { TextureMask = Mask(c.Textures) })],
                    LoadRadius = cellExports.Count > 0 ? ToUnits(r.LoadRadius) : 0,
                    AlwaysTextureMask = Mask(entityTextures),
                    Interactions = [.. r.Interactions.Select(it => new RoomInteractionExport([.. it.Min.Select(ToUnits)], [.. it.Max.Select(ToUnits)],
                        (byte)it.Kind, it.Kind == InteractionKind.Item ? it.ItemId : (byte)0,
                        it.Kind == InteractionKind.FalaCena && it.FalaAoEntrar
                            ? []
                            : [.. it.Lines.Take(WorldInteractionDef.MaxLines).Select(l => l ?? string.Empty)]) {
                        Style = AcoesObjeto.IndiceDoEstilo(projectDir, it.Estilo, problems),
                        Destino = it.Kind == InteractionKind.Travessia ? [.. it.Destino.Select(ToUnits)] : [0, 0, 0],
                        SalaDestino = it.Kind == InteractionKind.Travessia ? it.SalaDestino : 0,
                        Arco = it.Kind == InteractionKind.Travessia ? ToUnits(it.Arco) : 0,
                        Quadros = it.Kind == InteractionKind.Travessia ? it.Quadros : 0,
                    })],
                    Light = r.Light.Validate().Count == 0 ? RoomLightExport.From(r.Light, luzPar != null) : RoomLightExport.From(new WorldLightDef()),
                    Chunks = chunks,
                    FogImage = fogImage ? RoomFogImageExport.From(r.FogImage!, texPlan.Find(FogTexture.Name)!) : null,
                    Reflexo = reflexoTex ? RoomReflexoExport.From(texPlan.Find(ReflexoTexture.Name)!) : null,
                    WeatherKind = r.Clima is { } cl && cl.Validate().Count == 0 ? (byte)cl.Tipo : (byte)0,
                    WeatherCount = r.Clima is { } cc && cc.Validate().Count == 0 ? (byte)cc.Particulas : (byte)0,
                    WindX = r.Clima is { } cx && cx.Validate().Count == 0 ? WorldWeatherDef.VentoQ4(cx.VentoX) : (short)0,
                    WindZ = r.Clima is { } cz && cz.Validate().Count == 0 ? WorldWeatherDef.VentoQ4(cz.VentoZ) : (short)0,
                    Sondas = sondasSala?.Bytes,
                    SondaX0 = sondasSala is { } sg ? (short)ToUnits(sg.Grade.X0) : (short)0,
                    SondaZ0 = sondasSala is { } sg2 ? (short)ToUnits(sg2.Grade.Z0) : (short)0,
                    SondaPasso = sondasSala is { } sg3 ? (ushort)ToUnits(sg3.Grade.Passo) : (ushort)0,
                    SondaNx = sondasSala is { } sg4 ? (byte)sg4.Grade.Nx : (byte)0,
                    SondaNz = sondasSala is { } sg5 ? (byte)sg5.Grade.Nz : (byte)0,
                    Pocas = WorldRoomDef.ValidatePocas(r.Pocas).Count == 0 && r.Pocas != null
                        ? [.. r.Pocas.Select(q => new short[] { (short)ToUnits(MathF.Min(q[0], q[2])), (short)ToUnits(MathF.Min(q[1], q[3])),
                            (short)ToUnits(MathF.Max(q[0], q[2])), (short)ToUnits(MathF.Max(q[1], q[3])) })]
                        : [],
                    TerrenoX = r.Terreno is { } tx && tx.Validate().Count == 0 ? [.. tx.X.Select(v => (short)ToUnits(v))] : [],
                    TerrenoZ = r.Terreno is { } tz && tz.Validate().Count == 0 ? [.. tz.Z.Select(v => (short)ToUnits(v))] : [],
                    TerrenoY = r.Terreno is { } ty && ty.Validate().Count == 0 ? [.. ty.Y.Select(v => (short)ToUnits(v))] : [],
                    TerrenoDiagonal = r.Terreno is { } td && td.Validate().Count == 0 ? [.. td.Diagonal.Select(v => (byte)v)] : [],
                    FogNear = WorldRoomDef.ValidateFog(r.FogNear, r.FogFar).Count == 0 ? ToUnits(r.FogNear) : 0,
                    FogFar = WorldRoomDef.ValidateFog(r.FogNear, r.FogFar).Count == 0 ? ToUnits(r.FogFar) : 0,
                    FogColor = WorldRoomDef.FogColorCode(r.FogColor),
                    SkyTop = r.Ceu is { } c1 && c1.Validate().Count == 0 ? WorldSkyDef.Codigo(c1.Topo) : 0u,
                    SkyMid = r.Ceu is { } c2 && c2.Validate().Count == 0 ? WorldSkyDef.Codigo(c2.Meio) : 0u,
                    SkyStars = r.Ceu is { } c3 && c3.Validate().Count == 0 ? c3.Estrelas : 0,
                    SkyBright = r.Ceu is { } c4 && c4.Validate().Count == 0 ? c4.Brilho : 0,
                    SkySeed = r.Ceu is { } c5 && c5.Validate().Count == 0 ? c5.Semente : 0,
                    Mar = WorldSeaDef.Codigo(r.Mar),
                    PalCycles = palCycles,
                    TexFar = WorldRoomDef.ValidateTexFar(r.TexFar).Count == 0 ? ToUnits(r.TexFar) : 0,
                    TexMeans = [.. sortedTextures.Select(n => texPlan.Find(n)).Where(t => t != null)
                        .Select(t => (t!.Cba, Mean: Textures.TexturePlan.MeanColor(t.Entry.Argb)))
                        .Where(x => x.Mean != null)
                        .Select(x => new RoomTexMeanExport(x.Cba, Byte(x.Mean!.Value.X), Byte(x.Mean.Value.Y), Byte(x.Mean.Value.Z)))],
                    Colliders = [.. colliderBoxes.Take(RoomCollision.MaxBoxes).Select(b => ExportBox(b,
                        (byte)(entityNames.IndexOf(b.Name) is int ei && ei is >= 0 and < 127 ? ei + 1 : 0)))],
                    Surfaces = [.. surfaceBoxes.Select(s => new RoomSurfaceExport(ToUnits(s.Min.X), ToUnits(s.Min.Z), ToUnits(s.Max.X), ToUnits(s.Max.Z), (byte)s.Kind))],
                    Surface = (byte)r.Surface,
                    FollowDist = r.CameraSeguir is { Length: 2 } fc && WorldRoomDef.ValidateFollow(fc).Count == 0 ? ToUnits(fc[0]) : 0,
                    FollowHeight = r.CameraSeguir is { Length: 2 } fh && WorldRoomDef.ValidateFollow(fh).Count == 0 ? ToUnits(fh[1]) : 0,
                    DefaultPreBg = defaultPreBg,
                    SkyOotFlags = r.Ceu is { } cs && cs.Validate().Count == 0 ? cs.FlagsByte() : (byte)0,
                    SkyOotCloudSpeed = r.Ceu is { } cs2 && cs2.Validate().Count == 0 ? WorldSkyDef.VelocidadeNuvensQ4(cs2.VelocidadeNuvens) : (byte)16,
                    SkyOotStartTime = r.Ceu is { } cs3 && cs3.Validate().Count == 0 ? WorldSkyDef.HoraParaU16(cs3.HoraInicial) : (ushort)0,
                    SkyOotDaySecs = r.Ceu is { } cs4 && cs4.Validate().Count == 0 ? cs4.DuracaoDiaU16() : (ushort)0,
                    Tentacles = tentacles,
                    VisualPreset = (byte)(r.VisualPreset switch { "noir" => 1, "quente" => 2, "frio" => 3, "terror" => 4, _ => 0 }),
                    DitheringOff = (byte)(r.DitheringAtivo == false ? 1 : 0),
                    TransicaoEntrada = (byte)(r.TransicaoEntrada switch { "wipe_h" => 1, "wipe_v" => 2, "iris" => 3, "dissolve" => 4, _ => 0 }),
                    OrcamentoVfx = (byte)Math.Clamp(r.OrcamentoVfx ?? 0, 0, 128),
                    CameraLivre = (byte)(r.CameraLivre == true ? 1 : 0),
                });
            }
            catch (ArgumentException ex)
            {
                problems.Add($"Sala {r.Id}: {ex.Message}");
            }
        }

        var links = world.Portals.Select(p =>
        {
            (int[] off, int[] open) = SeamlessLink(world, p, problems);
            return new RoomGraphLink(p.From, p.To, p.Transition)
            {
                TriggerMin = [.. p.TriggerMin.Select(ToUnits)],
                TriggerMax = [.. p.TriggerMax.Select(ToUnits)],
                Spawn = [.. p.Spawn.Select(ToUnits)],
                RequiresItem = p.RequiresItem,
                LockedText = p.LockedText ?? string.Empty,
                DoorHash = p.PortaObjeto.Length > 0 ? Scripting.ScriptCompiler.NomeHash(p.PortaObjeto) : 0u,
                DoorDegrees = p.PortaGraus,
                LinkOffset = off,
                Opening = open,
                SpawnYaw = WorldPortalDef.YawParaPs1(p.SpawnYaw),
                TargetCameraZone = p.TargetCameraZone,
            };
        }).ToList();

        // Validação anti-loop para passagens automáticas (estradas/caminhos/cortes pré-render):
        // se o ponto de chegada cair dentro do gatilho automático de volta na sala destino, o jogador ficaria indo e voltando.
        foreach (WorldPortalDef p in world.Portals)
        {
            foreach (WorldPortalDef backAuto in world.Portals.Where(q =>
                q.From == p.To &&
                q.Transition is WorldPortalDef.TransitionPassagem or WorldPortalDef.TransitionCortePreRender))
            {
                if (p.Spawn is { Length: >= 3 } sp &&
                    backAuto.TriggerMin is { Length: >= 3 } bmin &&
                    backAuto.TriggerMax is { Length: >= 3 } bmax &&
                    sp[0] >= bmin[0] && sp[0] <= bmax[0] &&
                    sp[2] >= bmin[2] && sp[2] <= bmax[2])
                {
                    problems.Add(string.Create(CultureInfo.InvariantCulture,
                        $"Portal {p.From}->{p.To}: ponto de chegada ({sp[0]:0.#}, {sp[2]:0.#}) cai dentro do gatilho automático de volta ({p.To}->{backAuto.To}), o que causaria loop de transição."));
                }
            }
        }

        // itens: números únicos no jogo; portas trancadas pedem um item que existe; o objeto que some é uma entidade
        var itemRooms = new Dictionary<byte, uint>();
        foreach (WorldRoomDef r in world.Rooms)
        {
            foreach (WorldInteractionDef it in r.Interactions.Where(x => x.Kind == InteractionKind.Item && x.ItemId > 0))
            {
                if (itemRooms.TryGetValue(it.ItemId, out uint other)) problems.Add($"Item {it.ItemId} repetido (salas {other} e {r.Id}): cada item tem um número só seu.");
                else itemRooms[it.ItemId] = r.Id;
            }
        }
        // 25/10: os itens que o eventos.ps1s dá também abrem portas (a pistola do gabinete, o quadro de fusíveis ligado)
        string eventos = Path.Combine(projectDir, Scripting.ScriptCompiler.FileName);
        var itensScript = Scripting.ScriptCompiler.ItensDados((File.Exists(eventos) ? File.ReadAllText(eventos) : string.Empty) + AcoesObjeto.GerarScript(world));
        foreach (WorldPortalDef p in world.Portals.Where(p => p.RequiresItem != 0))
        {
            if (!itemRooms.ContainsKey(p.RequiresItem) && !(itensScript ?? []).Any(x => x.Item == p.RequiresItem))
                problems.Add($"Portal {p.From} -> {p.To}: precisa do item {p.RequiresItem}, que nenhuma sala nem o eventos.ps1s dá (o jogo ficaria trancado).");
            if (GameFlowDef.ForBiosFont(p.LockedText ?? string.Empty).Length > GameFlowDef.MaxColumns) problems.Add($"Portal {p.From} -> {p.To}: mensagem de trancada com mais de {GameFlowDef.MaxColumns} letras.");
        }

        // roteiro do jogo (tela de início, área do final, tela do final): gerado junto com as salas
        GameFlowDef flow;
        try
        {
            flow = GameFlowDef.Load(projectDir);
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            problems.Add($"game_flow.json inválido: {ex.Message}");
            flow = new GameFlowDef();
        }
        problems.AddRange(flow.Validate(world));
        if (!string.IsNullOrEmpty(flow.SplashImage))
        {
            string img = Path.Combine(projectDir, SplashImage.Resolve(projectDir, flow.SplashImage));
            if (!File.Exists(img)) problems.Add($"roteiro: a imagem da abertura do estúdio '{flow.SplashImage}' não existe");
            else if (SplashImage.CenterColor(File.ReadAllBytes(img)) == null) problems.Add($"roteiro: '{flow.SplashImage}' não é uma TIM de 16 bits (importe a imagem pelo Game Director, submódulo 1)");
            else if (flow.SplashImage != SplashImage.GeneratedLogo && !flow.SplashImage.Replace('\\', '/').StartsWith(SplashImage.Folder + "/", StringComparison.OrdinalIgnoreCase)) problems.Add($"roteiro: a imagem da abertura do estúdio fica em {SplashImage.Folder}");
        }
        if (EndingUnreachable(world, flow, itensScript) is { } why) problems.Add(why);

        // cenas (cutscenes): validadas com o mundo e geradas junto
        Cutscenes.CutscenesFile cuts;
        try
        {
            cuts = Cutscenes.CutscenesFile.Load(projectDir);
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            problems.Add($"cutscenes.json inválido: {ex.Message}");
            cuts = new Cutscenes.CutscenesFile();
        }
        problems.AddRange(cuts.Validate(world).Select(x => "Cenas: " + x + "."));
        HashSet<string> videoIds;
        try
        {
            videoIds = Video.VideosFile.Load(projectDir).Videos.Select(v => v.Id).ToHashSet();
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            problems.Add($"videos.json inválido: {ex.Message}");
            videoIds = [];
        }
        foreach (Cutscenes.CutsceneDef c in cuts.Cutscenes)
        {
            if (c.Trigger == Cutscenes.CutsceneTrigger.InicioDoJogo && world.Rooms.Count > 0 && c.Room != world.Rooms[0].Id)
            {
                problems.Add($"Cenas: '{c.Id}' é de início do jogo e precisa ser na primeira sala ({world.Rooms[0].Id}).");
            }
            if (c.IsVideo && !videoIds.Contains(c.Video))
            {
                problems.Add($"Cenas: '{c.Id}' toca o vídeo '{c.Video}', que não existe no videos.json.");
            }
            if (c.Trigger == Cutscenes.CutsceneTrigger.AntesDoFinal && c.Room != flow.EndingRoom)
            {
                problems.Add($"Cenas: '{c.Id}' é de antes do final e precisa ser na sala do final ({flow.EndingRoom}).");
            }
        }

        problems.AddRange(CdRom.Ps1MultiDisco.Validar(world));
        WorldRoomsWriteResult code = new(false, false, "não gerado");
        if (problems.Count == 0 && rooms.Count > 0)
        {
            try
            {
                code = WorldRoomsCodegen.WriteToProject(projectDir, world.Title, rooms, links, world.Quads ? 4 : 3);
                log.Add(code.Message);
                // item 58, 3b: a ordem dos arquivos das salas no disco (o "make iso" passa ao cdrom_master)
                List<string> ordem = WorldRoomsCodegen.DiscOrder(rooms, links, GameStructure.EffectiveStartRoom(world, flow));
                Directory.CreateDirectory(Path.Combine(projectDir, "build"));
                File.WriteAllText(Path.Combine(projectDir, "build", "cd_order.txt"),
                    "# os arquivos das salas na ordem em que o jogo lê (gerado pelo build; item 58, 3b)\n" + string.Join("\n", ordem) + "\n");
                log.Add($"Disco: {ordem.Count} arquivos das salas na ordem das portas, a partir da sala {GameStructure.EffectiveStartRoom(world, flow)}.");
                // o plano do Multi-CD (build/discos.json): o build grava um disco por vez a partir dele
                CdRom.PlanoDeDiscos discos = CdRom.Ps1MultiDisco.PlanoDe(world, rooms);
                CdRom.Ps1MultiDisco.GravarManifesto(projectDir, discos);
                if (discos.Total > 1) log.Add($"Multi-CD: {discos.Total} discos ({string.Join(", ", Enumerable.Range(1, discos.Total).Select(d => $"disco {d}: {discos.Salas.Count(s => s.Disco == d)} sala(s)"))}).");
                GameFlowCodegen.WriteToProject(projectDir, flow);
                FisicaMundoCodegen.WriteToProject(projectDir, fisicaObjs);
                if (fisicaObjs.Count > 0) log.Add($"Física interativa: {fisicaObjs.Count} objeto(s) gerado(s) em src/fisica_mundo_data.c.");
                ScreenMode.WriteToProject(projectDir, flow.ScreenWidth, flow.ScreenHeight, ScreenMode.WidthsOf(flow));
                Cutscenes.CutsceneCodegen.WriteToProject(projectDir, cuts);
                if (cuts.Cutscenes.Count > 0) log.Add($"Cenas: {cuts.Cutscenes.Count} ({string.Join(", ", cuts.Cutscenes.Select(c => $"{c.Id} {c.Duration:0.#} s"))}).");
                log.Add(flow.EndingRoom != 0
                    ? $"Roteiro: início \"{flow.Title}\", final na sala {flow.EndingRoom} ({flow.EndingLines.Count} linhas, {flow.EndingSeconds} s)."
                    : $"Roteiro: início \"{flow.Title}\", sem final (game_flow.json).");
            }
            catch (ArgumentException ex)
            {
                problems.Add(ex.Message);
            }
        }
        // DT-421: a lista das texturas com o bit STP para a etapa do CD (AssetCdStager); sem nenhuma, o arquivo sai
        Textures.TexturaStp.GravarLista(projectDir, stpTextures);
        if (stpTextures.Count > 0) log.Add($"Mistura: {stpTextures.Count} textura(s) com o bit de semitransparência no CD ({string.Join(", ", stpTextures)}).");
        return new WorldBuildResult(infos, problems, log, code);
    }
}
