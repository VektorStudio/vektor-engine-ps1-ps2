using System.Numerics;
using System.Text.Json.Nodes;
using Ps1Engine.Core.Scene;
using SkiaSharp;
using Elem = Ps1Engine.Core.Scene.FbxReader.Elem;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// O FBX binário (7.x) com esqueleto para o jogador e os atores do PS2 (DT-118), com código próprio: lê os elementos pelo
/// <see cref="FbxReader"/> e monta o mesmo GLB que o <see cref="Ps2Personagem"/> já lê (como <see cref="Ps2Importar.GltfParaGlb"/>
/// faz com o .gltf). O que é lido, conferido com o FBX que o Blender 5.0.1 grava e com o importador dele
/// (scripts/addons_core/io_scene_fbx):
/// <list type="bullet">
/// <item>os objetos <c>Model</c> (Null, LimbNode, Mesh) e a hierarquia pelas <c>Connections</c> "OO"; a transformação local
/// de cada um pela fórmula do <see cref="FbxReader"/> (pivôs, pré e pós-rotação e a ordem só com RotationActive, como o
/// Blender), com os valores do <c>PropertyTemplate</c> do <c>Definitions</c> quando o objeto não traz a propriedade;</item>
/// <item>a <c>Geometry</c>: <c>Vertices</c>, <c>PolygonVertexIndex</c> (o negativo fecha o polígono, em leque), a 1ª
/// <c>LayerElementUV</c> (ByPolygonVertex ou ByControlPoint, Direct ou IndexToDirect; o V é invertido para o glTF) e a
/// <c>LayerElementMaterial</c>;</item>
/// <item>o <c>Deformer</c> Skin com os Cluster (<c>Indexes</c>, <c>Weights</c>, <c>Transform</c> = da geometria para o osso,
/// <c>TransformLink</c> = o osso na ligação). O <c>Transform</c> vira a matriz inversa de ligação do glTF; o produto
/// TransformLink·Transform tem de ser o mesmo em todos os clusters (a malha na ligação), senão o arquivo é recusado;</item>
/// <item>o material (DiffuseColor) e a textura ligada a ele (o <c>Content</c> do <c>Video</c>, ou o arquivo ao lado);</item>
/// <item>as animações: cada <c>AnimationStack</c> vira um clipe (a 1ª <c>AnimationLayer</c>), com as
/// <c>AnimationCurveNode</c> T/R/S dos modelos e as <c>AnimationCurve</c> (<c>KeyTime</c> em KTime, <c>KeyValueFloat</c>,
/// constante ou linear pelo <c>KeyAttrFlags</c>), amostradas a <see cref="Ps2Personagem.Fps"/> quadros por segundo.</item>
/// </list>
/// O que não é lido (registrado na DT-118): as tangentes das chaves cúbicas (viram lineares, como no importador do
/// Blender), as camadas de animação além da 1ª, a transformação geométrica das malhas com skin, as cores por vértice e
/// as formas (blend shapes).
/// </summary>
public static class Ps2Fbx
{
    /// <summary>KTime por segundo até o FBX 7.6 (o Blender grava este: o TimeSpanStop de 1 s é 46186158000).</summary>
    public const long KTimeV7 = 46186158000;
    /// <summary>KTime por segundo do FBX 8000 em diante, ou do 7700 com o TCDefinition 0 (pelo importador do Blender).</summary>
    public const long KTimeV8 = 141120000;

    private sealed record Conexao(string Tipo, long Filho, long Pai, string? Prop);

    private sealed class Cena
    {
        public required List<Elem> Raizes;
        public required uint Versao;
        public readonly Dictionary<long, Elem> Objs = [];
        public readonly List<Conexao> Conexoes = [];
        public Dictionary<string, List<object>> ModeloPadrao = [];

        public IEnumerable<Elem> Filhos(long pai, string id, string? prop = null) =>
            Conexoes.Where(c => c.Pai == pai && (prop == null || c.Prop == prop) && Objs.TryGetValue(c.Filho, out Elem? e) && e.Id == id).Select(c => Objs[c.Filho]);

        public IEnumerable<(Elem Pai, string? Prop)> Pais(long filho, string id) =>
            Conexoes.Where(c => c.Filho == filho && Objs.TryGetValue(c.Pai, out Elem? e) && e.Id == id).Select(c => (Objs[c.Pai], c.Prop));

        /// <summary>As propriedades de um Model: as do template (Definitions) com as do objeto por cima.</summary>
        public Dictionary<string, List<object>> PropsModelo(Elem m)
        {
            var p = new Dictionary<string, List<object>>(ModeloPadrao, StringComparer.Ordinal);
            foreach (var (k, v) in FbxReader.Props70(m)) p[k] = v;
            return p;
        }
    }

    private static Cena Abrir(string arquivo)
    {
        List<Elem> raizes = FbxReader.ReadRoots(File.ReadAllBytes(arquivo), out uint versao);
        var c = new Cena { Raizes = raizes, Versao = versao };
        foreach (Elem o in raizes.FirstOrDefault(r => r.Id == "Objects")?.Children ?? []) c.Objs[FbxReader.IdOf(o)] = o;
        foreach (Elem k in raizes.FirstOrDefault(r => r.Id == "Connections")?.Children.Where(x => x.Id == "C") ?? [])
        {
            if (k.Props.Count < 3 || k.Props[0] is not string tipo || k.Props[1] is not long filho || k.Props[2] is not long pai) continue;
            c.Conexoes.Add(new Conexao(tipo, filho, pai, k.Props.Count > 3 ? k.Props[3] as string : null));
        }
        // o template dos Model (Definitions > ObjectType "Model" > PropertyTemplate > Properties70)
        Elem? def = raizes.FirstOrDefault(r => r.Id == "Definitions")?.Children
            .FirstOrDefault(o => o.Id == "ObjectType" && o.Props.FirstOrDefault() is "Model");
        if (def?.Child("PropertyTemplate") is { } tpl) c.ModeloPadrao = FbxReader.Props70(tpl);
        return c;
    }

    /// <summary>Se o FBX tem um Deformer Skin com pelo menos um Cluster ligado a um osso (lido pelos elementos, não pelo texto).</summary>
    public static bool TemEsqueleto(string arquivo)
    {
        Cena c;
        try
        {
            c = Abrir(arquivo);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or ArgumentException or IndexOutOfRangeException)
        {
            return false;
        }
        return c.Objs.Values.Any(o => o.Id == "Deformer" && o.Props.ElementAtOrDefault(2) is "Cluster" && c.Pais(FbxReader.IdOf(o), "Deformer").Any()
            && c.Filhos(FbxReader.IdOf(o), "Model").Any());
    }

    /// <summary>KTime por segundo do arquivo: o do FBX 7 até o 7.6; no 7700+ o OtherFlags/TCDefinition (127 = o do 7, 0 =
    /// o do 8) quando o FBXHeaderVersion é 1004 ou mais; do 8000 em diante, o do 8.</summary>
    private static long KTimePorSegundo(Cena c)
    {
        long k = c.Versao >= 8000 ? KTimeV8 : KTimeV7;
        Elem? h = c.Raizes.FirstOrDefault(r => r.Id == "FBXHeaderExtension");
        if (h?.Child("FBXHeaderVersion")?.Props.FirstOrDefault() is double hv && hv >= 1004
            && h.Child("OtherFlags")?.Child("TCDefinition")?.Props.FirstOrDefault() is double tc)
            k = tc == 127 ? KTimeV7 : KTimeV8;
        return k;
    }

    private static Matrix4x4 Matriz(double[] a) =>
        // o FBX grava a matriz de vetor-coluna por colunas: lida em ordem ela já é a de vetor-linha do System.Numerics
        new((float)a[0], (float)a[1], (float)a[2], (float)a[3], (float)a[4], (float)a[5], (float)a[6], (float)a[7],
            (float)a[8], (float)a[9], (float)a[10], (float)a[11], (float)a[12], (float)a[13], (float)a[14], (float)a[15]);

    private static double[]? Arr(Elem? e, string filho) => e?.Child(filho)?.Props.FirstOrDefault() as double[];

    private static string Txt(Elem? e, string filho) => e?.Child(filho)?.Props.FirstOrDefault() as string ?? "";

    private static long KTime(Dictionary<string, List<object>> p, string nome, long padrao) =>
        p.TryGetValue(nome, out var v) && v.Count > 0 ? v[0] switch { long l => l, double d => (long)d, _ => padrao } : padrao;

    /// <summary>Uma curva: os tempos (KTime), os valores e se cada trecho é constante (o resto é linear).</summary>
    private sealed record Curva(double[] T, double[] V, bool[] Constante)
    {
        public double Em(double t)
        {
            int n = T.Length;
            if (n == 0) return 0;
            if (t <= T[0]) return V[0];
            if (t >= T[n - 1]) return V[n - 1];
            int i = Array.BinarySearch(T, t);
            if (i >= 0) return V[i];
            i = ~i - 1;
            if (Constante[i]) return V[i];
            double u = (t - T[i]) / (T[i + 1] - T[i]);
            return V[i] + (V[i + 1] - V[i]) * u;
        }
    }

    private static Curva LerCurva(Elem c)
    {
        double[] t = Arr(c, "KeyTime") ?? [];
        double[] v = Arr(c, "KeyValueFloat") ?? [];
        if (t.Length != v.Length) throw new InvalidDataException($"uma AnimationCurve tem {t.Length} tempos e {v.Length} valores");
        // KeyAttrFlags vale para KeyAttrRefCount chaves seguidas; a interpolação nos bits 1-3 (2 constante, 4 linear, 8 cúbica)
        var constante = new bool[t.Length];
        double[] flags = Arr(c, "KeyAttrFlags") ?? [];
        double[] conta = Arr(c, "KeyAttrRefCount") ?? [];
        int k = 0;
        for (int g = 0; g < flags.Length && k < t.Length; g++)
        {
            bool cte = ((long)flags[g] & 0xE) == 0x2;
            int n = g < conta.Length ? (int)conta[g] : t.Length - k;
            for (int q = 0; q < n && k < t.Length; q++) constante[k++] = cte;
        }
        return new Curva(t, v, constante);
    }

    /// <summary>
    /// Converte o FBX num GLB (glTF 2.0 binário) com os nós, o skin, a textura e um clipe por AnimationStack, amostrado a
    /// <see cref="Ps2Personagem.Fps"/> quadros por segundo. Os avisos (o que ficou de fora) vão para <paramref name="avisos"/>.
    /// </summary>
    public static byte[] ParaGlb(string arquivo, List<string>? avisos = null)
    {
        avisos ??= [];
        Cena c = Abrir(arquivo);
        string pasta = Path.GetDirectoryName(Path.GetFullPath(arquivo)) ?? ".";

        // os eixos do arquivo para o glTF (Y para cima, +Z para a frente) e os centímetros do FBX para metros
        var cfg = FbxReader.Props70(c.Raizes.FirstOrDefault(r => r.Id == "GlobalSettings"));
        int Ix(string n, int d) => (int)FbxReader.Num(cfg, n, d);
        Matrix4x4 blender = FbxReader.AxisToBlender(Ix("UpAxis", 2), Ix("UpAxisSign", 1), Ix("FrontAxis", 1), Ix("FrontAxisSign", 1),
            Ix("CoordAxis", 0), Ix("CoordAxisSign", 1), avisos);
        var blenderParaGltf = new Matrix4x4(1, 0, 0, 0, 0, 0, -1, 0, 0, 1, 0, 0, 0, 0, 0, 1); // (x, y, z) -> (x, z, -y)
        Matrix4x4 eixos = Matrix4x4.CreateScale((float)(FbxReader.Num(cfg, "UnitScaleFactor", 1.0) / 100.0)) * blender * blenderParaGltf;

        // os nós: 0 = os eixos; depois cada Model na ordem do arquivo
        List<Elem> modelos = [.. c.Objs.Values.Where(o => o.Id == "Model")];
        var noDe = new Dictionary<long, int>();
        for (int i = 0; i < modelos.Count; i++) noDe[FbxReader.IdOf(modelos[i])] = i + 1;
        var props = modelos.Select(c.PropsModelo).ToList();
        var nos = new JsonArray();
        var raizNo = new JsonObject { ["name"] = "fbx_eixos" };
        Trs(raizNo, eixos, "os eixos", avisos);
        nos.Add(raizNo);
        var filhosDe = new Dictionary<int, List<int>> { [0] = [] };
        for (int i = 0; i < modelos.Count; i++)
        {
            long id = FbxReader.IdOf(modelos[i]);
            var no = new JsonObject { ["name"] = FbxReader.NameOf(modelos[i]) };
            var p = props[i];
            Trs(no, FbxReader.LocalTransform(p, FbxReader.Vec(p, "Lcl Translation", Vector3.Zero), FbxReader.Vec(p, "Lcl Rotation", Vector3.Zero),
                FbxReader.Vec(p, "Lcl Scaling", Vector3.One)), FbxReader.NameOf(modelos[i]), avisos);
            nos.Add(no);
            int pai = c.Pais(id, "Model").Select(x => noDe[FbxReader.IdOf(x.Pai)]).FirstOrDefault(0);
            if (!filhosDe.TryGetValue(pai, out var l)) filhosDe[pai] = l = [];
            l.Add(i + 1);
        }
        foreach (var (pai, fs) in filhosDe)
            if (fs.Count > 0) nos[pai]!["children"] = new JsonArray([.. fs.Select(f => (JsonNode)f)]);

        using var g = new GlbMontador();
        var malhas = new JsonArray();
        var skins = new JsonArray();
        var materiais = new JsonArray();
        var texturas = new JsonArray();
        var imagens = new JsonArray();
        var matDe = new Dictionary<long, int>();

        int Material(Elem mat)
        {
            long id = FbxReader.IdOf(mat);
            if (matDe.TryGetValue(id, out int k)) return k;
            var pm = FbxReader.Props70(mat);
            Vector3 cor = FbxReader.Vec(pm, "DiffuseColor", new Vector3(-1));
            if (cor.X < 0) cor = FbxReader.Vec(pm, "Diffuse", new Vector3(0.8f));
            // a textura ligada à cor difusa (ou, sem ela, a 1ª ligada ao material)
            Elem? tex = c.Filhos(id, "Texture", "DiffuseColor").FirstOrDefault() ?? c.Filhos(id, "Texture").FirstOrDefault();
            var pbr = new JsonObject();
            byte[]? img = tex != null ? Imagem(c, tex, pasta, Path.GetFileNameWithoutExtension(arquivo), avisos) : null;
            img ??= AlbedoPeloNome(pasta, Path.GetFileNameWithoutExtension(arquivo), FbxReader.NameOf(mat), avisos);
            if (img != null)
            {
                imagens.Add(new JsonObject { ["bufferView"] = g.Vista(img), ["mimeType"] = "image/png" });
                texturas.Add(new JsonObject { ["source"] = imagens.Count - 1 });
                pbr["baseColorTexture"] = new JsonObject { ["index"] = texturas.Count - 1 };
                pbr["baseColorFactor"] = new JsonArray(1, 1, 1, 1); // a textura ligada à DiffuseColor toma o lugar da cor
            }
            else pbr["baseColorFactor"] = new JsonArray(cor.X, cor.Y, cor.Z, 1);
            materiais.Add(new JsonObject { ["name"] = FbxReader.NameOf(mat), ["pbrMetallicRoughness"] = pbr });
            return matDe[id] = materiais.Count - 1;
        }

        int? semMaterial = null;
        bool semMaterialProcurado = false;
        int? SemMaterial()
        {
            if (semMaterialProcurado) return semMaterial;
            semMaterialProcurado = true;
            if (AlbedoPeloNome(pasta, Path.GetFileNameWithoutExtension(arquivo), "", avisos) is not { } img) return null;
            imagens.Add(new JsonObject { ["bufferView"] = g.Vista(img), ["mimeType"] = "image/png" });
            texturas.Add(new JsonObject { ["source"] = imagens.Count - 1 });
            var pbr = new JsonObject { ["baseColorTexture"] = new JsonObject { ["index"] = texturas.Count - 1 }, ["baseColorFactor"] = new JsonArray(1, 1, 1, 1) };
            materiais.Add(new JsonObject { ["name"] = "albedo", ["pbrMetallicRoughness"] = pbr });
            return semMaterial = materiais.Count - 1;
        }

        for (int i = 0; i < modelos.Count; i++)
        {
            long mid = FbxReader.IdOf(modelos[i]);
            Elem? geo = c.Filhos(mid, "Geometry").FirstOrDefault(x => x.Props.ElementAtOrDefault(2) is "Mesh");
            if (geo == null) continue;
            string nome = FbxReader.NameOf(modelos[i]);
            double[] vs = Arr(geo, "Vertices") ?? throw new InvalidDataException($"a malha \"{nome}\" não tem Vertices");
            double[] idx = Arr(geo, "PolygonVertexIndex") ?? throw new InvalidDataException($"a malha \"{nome}\" não tem PolygonVertexIndex");
            int nPontos = vs.Length / 3;
            var pontos = new Vector3[nPontos];
            for (int k = 0; k < nPontos; k++) pontos[k] = new Vector3((float)vs[3 * k], (float)vs[3 * k + 1], (float)vs[3 * k + 2]);

            // o skin: os clusters (osso, índices, pesos, Transform)
            long gid = FbxReader.IdOf(geo);
            Elem? skin = c.Filhos(gid, "Deformer").FirstOrDefault(d => d.Props.ElementAtOrDefault(2) is "Skin");
            var juntas = new List<int>();
            var inversas = new List<Matrix4x4>();
            var influencias = new List<(int J, float W)>[nPontos];
            for (int k = 0; k < nPontos; k++) influencias[k] = [];
            if (skin != null)
            {
                Matrix4x4? ligacao = null;
                foreach (Elem cl in c.Filhos(FbxReader.IdOf(skin), "Deformer").Where(d => d.Props.ElementAtOrDefault(2) is "Cluster"))
                {
                    Elem? osso = c.Filhos(FbxReader.IdOf(cl), "Model").FirstOrDefault();
                    if (osso == null) continue;
                    double[] tr = Arr(cl, "Transform") ?? throw new InvalidDataException($"o cluster \"{FbxReader.NameOf(cl)}\" não tem o Transform");
                    double[] tl = Arr(cl, "TransformLink") ?? throw new InvalidDataException($"o cluster \"{FbxReader.NameOf(cl)}\" não tem o TransformLink");
                    if (tr.Length != 16 || tl.Length != 16) throw new InvalidDataException($"o cluster \"{FbxReader.NameOf(cl)}\" tem matrizes que não são 4x4");
                    Matrix4x4 inv = Matriz(tr), m = inv * Matriz(tl);
                    // TransformLink·Transform é a malha na ligação: igual em todos os clusters
                    if (ligacao is { } l0 && !Perto(l0, m))
                        throw new InvalidDataException($"os clusters da malha \"{nome}\" não concordam na pose de ligação (o Transform de \"{FbxReader.NameOf(cl)}\" não é o que o Blender grava); exporte do programa de modelagem como glTF 2.0");
                    ligacao ??= m;
                    int j = juntas.Count;
                    juntas.Add(noDe[FbxReader.IdOf(osso)]);
                    inversas.Add(inv);
                    double[] ix = Arr(cl, "Indexes") ?? [];
                    double[] ws = Arr(cl, "Weights") ?? [];
                    if (ix.Length != ws.Length) throw new InvalidDataException($"o cluster \"{FbxReader.NameOf(cl)}\" tem {ix.Length} índices e {ws.Length} pesos");
                    for (int k = 0; k < ix.Length; k++)
                    {
                        int pt = (int)ix[k];
                        if (pt < 0 || pt >= nPontos) throw new InvalidDataException($"o cluster \"{FbxReader.NameOf(cl)}\" cita o ponto {pt}, e a malha tem {nPontos}");
                        if (ws[k] > 0) influencias[pt].Add((j, (float)ws[k]));
                    }
                }
                if (juntas.Count == 0) skin = null;
                else if (influencias.Any(x => x.Count == 0))
                {
                    // pontos sem peso seguem a própria malha (o nó dela, com a ligação inversa)
                    Matrix4x4.Invert(ligacao!.Value, out Matrix4x4 invMalha);
                    int j = juntas.Count;
                    juntas.Add(i + 1);
                    inversas.Add(invMalha);
                    foreach (var x in influencias.Where(x => x.Count == 0)) x.Add((j, 1f));
                }
            }
            Matrix4x4 geometrica = skin == null ? FbxReader.GeometricTransform(props[i]) : Matrix4x4.Identity;
            if (skin != null && FbxReader.GeometricTransform(props[i]) != Matrix4x4.Identity)
                avisos.Add($"A malha \"{nome}\" tem transformação geométrica com skin: ela não é aplicada.");

            // a UV (a 1ª camada) e o material por polígono
            Elem? luv = geo.Children.FirstOrDefault(x => x.Id == "LayerElementUV");
            double[]? uv = Arr(luv, "UV"), uvIdx = Arr(luv, "UVIndex");
            bool uvPorPonto = Txt(luv, "MappingInformationType") == "ByControlPoint";
            bool uvIndireto = Txt(luv, "ReferenceInformationType") == "IndexToDirect";
            if (luv != null && !uvPorPonto && Txt(luv, "MappingInformationType") != "ByPolygonVertex")
            {
                avisos.Add($"A UV da malha \"{nome}\" está em \"{Txt(luv, "MappingInformationType")}\" (o leitor faz ByPolygonVertex e ByControlPoint): ficou sem UV.");
                uv = null;
            }
            Elem? lmat = geo.Children.FirstOrDefault(x => x.Id == "LayerElementMaterial");
            double[]? matPoli = Arr(lmat, "Materials");
            bool matIgual = Txt(lmat, "MappingInformationType") == "AllSame";
            List<Elem> matsModelo = [.. c.Filhos(mid, "Material")];

            // os triângulos (em leque) por material, com um vértice por canto
            var porMat = new SortedDictionary<int, (List<Vector3> P, List<Vector2> T, List<(int J, float W)[]> I)>();
            var poli = new List<(int Ponto, int Canto)>();
            int canto = 0, nPoli = 0;
            foreach (double bruto in idx)
            {
                int k = (int)bruto;
                bool fim = k < 0;
                if (fim) k = -k - 1;
                if (k >= nPontos) throw new InvalidDataException($"a malha \"{nome}\" cita o ponto {k}, e tem {nPontos}");
                poli.Add((k, canto++));
                if (!fim) continue;
                int ms = matPoli == null || matPoli.Length == 0 ? 0 : (int)(matIgual ? matPoli[0] : nPoli < matPoli.Length ? matPoli[nPoli] : 0);
                if (!porMat.TryGetValue(ms, out var lista)) porMat[ms] = lista = ([], [], []);
                for (int q = 1; q + 1 < poli.Count; q++)
                {
                    foreach (var (pt, cn) in new[] { poli[0], poli[q], poli[q + 1] })
                    {
                        lista.P.Add(Vector3.Transform(pontos[pt], geometrica));
                        Vector2 st = Vector2.Zero;
                        if (uv != null)
                        {
                            int u = uvPorPonto ? pt : cn;
                            if (uvIndireto) u = uvIdx != null && u < uvIdx.Length ? (int)uvIdx[u] : -1;
                            if (u >= 0 && 2 * u + 1 < uv.Length) st = new Vector2((float)uv[2 * u], 1f - (float)uv[2 * u + 1]);
                        }
                        lista.T.Add(st);
                        lista.I.Add([.. influencias[pt].OrderByDescending(x => x.W).Take(4)]);
                    }
                }
                poli.Clear();
                nPoli++;
            }
            if (porMat.Count == 0) continue;
            var prims = new JsonArray();
            foreach (var (ms, (P, T, I)) in porMat)
            {
                var at = new JsonObject { ["POSITION"] = g.Acessor(P), ["TEXCOORD_0"] = g.Acessor(T) };
                if (skin != null)
                {
                    at["JOINTS_0"] = g.Juntas(I);
                    at["WEIGHTS_0"] = g.Pesos(I);
                }
                var prim = new JsonObject { ["attributes"] = at };
                if (ms >= 0 && ms < matsModelo.Count) prim["material"] = Material(matsModelo[ms]);
                else if (SemMaterial() is int sm) prim["material"] = sm; // 30/10: sem material no FBX (o pacote de Unity): a cor do pacote pelo nome
                prims.Add(prim);
            }
            malhas.Add(new JsonObject { ["name"] = nome, ["primitives"] = prims });
            nos[i + 1]!["mesh"] = malhas.Count - 1;
            if (skin != null)
            {
                skins.Add(new JsonObject
                {
                    ["joints"] = new JsonArray([.. juntas.Select(j => (JsonNode)j)]),
                    ["inverseBindMatrices"] = g.Matrizes(inversas),
                });
                nos[i + 1]!["skin"] = skins.Count - 1;
            }
        }
        if (malhas.Count == 0) throw new InvalidDataException("o FBX não tem malha (Geometry) ligada a um Model");

        // as animações: um clipe por AnimationStack
        var anims = new JsonArray();
        long kps = KTimePorSegundo(c);
        foreach (Elem pilha in c.Objs.Values.Where(o => o.Id == "AnimationStack"))
        {
            long pid = FbxReader.IdOf(pilha);
            List<Elem> camadas = [.. c.Filhos(pid, "AnimationLayer")];
            if (camadas.Count == 0) continue;
            if (camadas.Count > 1) avisos.Add($"A animação \"{NomeClipe(pilha)}\" tem {camadas.Count} camadas: só a 1ª é lida.");
            // as curvas de cada modelo: (modelo, "Lcl Translation"/"Lcl Rotation"/"Lcl Scaling") -> os 3 eixos
            var trilhas = new Dictionary<int, Dictionary<string, (Curva? X, Curva? Y, Curva? Z, Vector3 Padrao)>>();
            double fim = 0;
            foreach (Elem cn in c.Filhos(FbxReader.IdOf(camadas[0]), "AnimationCurveNode"))
            {
                long cid = FbxReader.IdOf(cn);
                var alvo = c.Conexoes.FirstOrDefault(k => k.Filho == cid && k.Prop is "Lcl Translation" or "Lcl Rotation" or "Lcl Scaling" && noDe.ContainsKey(k.Pai));
                if (alvo == null) continue;
                var pcn = FbxReader.Props70(cn);
                Curva? Eixo(string e)
                {
                    Elem? cv = c.Filhos(cid, "AnimationCurve", "d|" + e).FirstOrDefault();
                    if (cv == null) return null;
                    Curva r = LerCurva(cv);
                    if (r.T.Length > 0) fim = Math.Max(fim, r.T[^1]);
                    return r;
                }
                Vector3 padrao = new((float)FbxReader.Num(pcn, "d|X", double.NaN), (float)FbxReader.Num(pcn, "d|Y", double.NaN), (float)FbxReader.Num(pcn, "d|Z", double.NaN));
                int no = noDe[alvo.Pai];
                if (!trilhas.TryGetValue(no, out var d)) trilhas[no] = d = [];
                d[alvo.Prop!] = (Eixo("X"), Eixo("Y"), Eixo("Z"), padrao);
            }
            if (trilhas.Count == 0) continue;
            var pp = FbxReader.Props70(pilha);
            long ini = KTime(pp, "LocalStart", 0), parar = KTime(pp, "LocalStop", 0);
            if (parar <= ini) parar = (long)Math.Max(fim, ini);
            double dur = (parar - ini) / (double)kps;
            int quadros = (int)Math.Ceiling(dur * Ps2Personagem.Fps - 1e-6) + 1;
            if (quadros > Ps2Personagem.MaxQuadros)
            {
                avisos.Add($"A animação \"{NomeClipe(pilha)}\" tem {dur:0.0} s: o PS2 fica com os primeiros {Ps2Personagem.MaxQuadros} quadros ({Ps2Personagem.MaxQuadros / Ps2Personagem.Fps} s).");
                quadros = Ps2Personagem.MaxQuadros;
            }
            float[] tempos = [.. Enumerable.Range(0, quadros).Select(f => (float)f / Ps2Personagem.Fps)];
            int entrada = g.Escalares(tempos);
            var amostras = new JsonArray();
            var canais = new JsonArray();
            foreach (var (no, d) in trilhas)
            {
                var p = props[no - 1];
                Vector3 Valor(string prop, Vector3 estatico, double t)
                {
                    if (!d.TryGetValue(prop, out var tr)) return estatico;
                    float E(Curva? cv, float padrao, float est) => cv != null ? (float)cv.Em(t) : float.IsNaN(padrao) ? est : padrao;
                    return new Vector3(E(tr.X, tr.Padrao.X, estatico.X), E(tr.Y, tr.Padrao.Y, estatico.Y), E(tr.Z, tr.Padrao.Z, estatico.Z));
                }
                Vector3 t0 = FbxReader.Vec(p, "Lcl Translation", Vector3.Zero), r0 = FbxReader.Vec(p, "Lcl Rotation", Vector3.Zero), s0 = FbxReader.Vec(p, "Lcl Scaling", Vector3.One);
                var ts = new List<Vector3>();
                var rs = new List<Quaternion>();
                var ss = new List<Vector3>();
                foreach (float tq in tempos)
                {
                    double kt = ini + Math.Min((double)tq * kps, parar - ini);
                    Matrix4x4 local = FbxReader.LocalTransform(p, Valor("Lcl Translation", t0, kt), Valor("Lcl Rotation", r0, kt), Valor("Lcl Scaling", s0, kt));
                    if (!Matrix4x4.Decompose(local, out Vector3 s, out Quaternion r, out Vector3 tt))
                        throw new InvalidDataException($"a pose de \"{nos[no]!["name"]}\" na animação \"{NomeClipe(pilha)}\" não se decompõe em translação, rotação e escala");
                    if (rs.Count > 0 && Quaternion.Dot(rs[^1], r) < 0) r = Quaternion.Negate(r); // o caminho curto entre os quadros
                    ts.Add(tt);
                    rs.Add(r);
                    ss.Add(s);
                }
                foreach (var (caminho, saida) in new[] { ("translation", g.Acessor(ts)), ("rotation", g.Acessor(rs)), ("scale", g.Acessor(ss)) })
                {
                    amostras.Add(new JsonObject { ["input"] = entrada, ["output"] = saida, ["interpolation"] = "LINEAR" });
                    canais.Add(new JsonObject { ["sampler"] = amostras.Count - 1, ["target"] = new JsonObject { ["node"] = no, ["path"] = caminho } });
                }
            }
            anims.Add(new JsonObject { ["name"] = NomeClipe(pilha), ["samplers"] = amostras, ["channels"] = canais });
        }

        var raiz = new JsonObject
        {
            ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "Vektor Engine (Ps2Fbx, de " + Path.GetFileName(arquivo) + ")" },
            ["scene"] = 0,
            ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray(0) }),
            ["nodes"] = nos,
            ["meshes"] = malhas,
        };
        if (skins.Count > 0) raiz["skins"] = skins;
        if (materiais.Count > 0) raiz["materials"] = materiais;
        if (texturas.Count > 0)
        {
            raiz["textures"] = texturas;
            raiz["images"] = imagens;
        }
        if (anims.Count > 0) raiz["animations"] = anims;
        return g.Fechar(raiz);
    }

    /// <summary>O nome do clipe: o da AnimationStack sem o "Objeto|" que o Blender põe na frente ("Armature|andar" = "andar").</summary>
    private static string NomeClipe(Elem pilha)
    {
        string n = FbxReader.NameOf(pilha);
        int b = n.LastIndexOf('|');
        return b >= 0 && b < n.Length - 1 ? n[(b + 1)..] : n;
    }

    private static bool Perto(Matrix4x4 a, Matrix4x4 b)
    {
        float escala = 1e-6f, dif = 0;
        for (int r = 0; r < 4; r++)
            for (int k = 0; k < 4; k++)
            {
                escala = Math.Max(escala, Math.Abs(a[r, k]));
                dif = Math.Max(dif, Math.Abs(a[r, k] - b[r, k]));
            }
        return dif <= 1e-3f * escala;
    }

    private static void Trs(JsonObject no, Matrix4x4 m, string nome, List<string> avisos)
    {
        if (!Matrix4x4.Decompose(m, out Vector3 s, out Quaternion r, out Vector3 t))
        {
            avisos.Add($"A transformação de \"{nome}\" tem cisalhamento (escala não uniforme sob rotação): ficou aproximada.");
        }
        no["translation"] = new JsonArray(t.X, t.Y, t.Z);
        no["rotation"] = new JsonArray(r.X, r.Y, r.Z, r.W);
        no["scale"] = new JsonArray(s.X, s.Y, s.Z);
    }

    /// <summary>
    /// 10/11/2026 (o bloco J, os pacotes baixados): o FBX que cita a textura pelo caminho da máquina do autor. Primeiro o
    /// mesmo nome de arquivo nas pastas em volta (a do FBX e as de baixo da pasta de cima e da avó, até 3 níveis; a avó
    /// desde 11/11/2026: o Characters PSX tem os modelos em Extras/Male e as texturas em Textures, irmã de Extras); senão,
    /// se a pasta do FBX tem uma imagem só, ela (o pacote que dá a cada modelo a sua pasta com a sua imagem), com o aviso.
    /// Sempre pelo nome exato do arquivo.
    /// </summary>
    public static byte[]? ImagemPerto(string pasta, List<string> nomes, string nomeArq, List<string> avisos)
    {
        string[] ext = [".png", ".jpg", ".jpeg", ".tga", ".bmp"];
        try
        {
            string cima = Path.GetDirectoryName(Path.GetFullPath(pasta)) ?? pasta;
            string avo = Path.GetDirectoryName(cima) ?? cima;
            var bases = new HashSet<string>(nomes.Select(n => Path.GetFileName(n.Replace('\\', '/'))), StringComparer.OrdinalIgnoreCase);
            var opcoes = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true };
            foreach (string raiz in new[] { pasta, cima, avo }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string? achado = Directory.EnumerateFiles(raiz, "*", opcoes).FirstOrDefault(f => bases.Contains(Path.GetFileName(f)));
                if (achado != null) return File.ReadAllBytes(achado);
            }
            var soltas = Directory.GetFiles(pasta).Where(f => ext.Contains(Path.GetExtension(f).ToLowerInvariant())).ToList();
            if (soltas.Count == 1)
            {
                avisos.Add($"A textura \"{nomeArq}\" não existe no pacote: usada a única imagem da pasta do modelo ({Path.GetFileName(soltas[0])}).");
                return File.ReadAllBytes(soltas[0]);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // a pasta não pôde ser lida: fica sem a textura (o aviso de sempre)
            avisos.Add($"Não foi possível ler a pasta da textura \"{nomeArq}\": {ex.Message}");
        }
        return null;
    }

    /// <summary>A imagem da textura em PNG: o Content do Video (embutida) ou o arquivo citado, ao lado do FBX ou na pasta
    /// .fbm dele. PNG e JPEG passam como estão; TGA e o que o Skia lê viram PNG.</summary>
    private static byte[]? Imagem(Cena c, Elem tex, string pasta, string nomeFbx, List<string> avisos)
    {
        Elem? video = c.Filhos(FbxReader.IdOf(tex), "Video").FirstOrDefault();
        byte[]? d = video?.Child("Content")?.Props.FirstOrDefault() as byte[];
        string nomeArq = "";
        if (d is not { Length: > 0 })
        {
            d = null;
            var nomes = new[] { Txt(tex, "RelativeFilename"), Txt(tex, "FileName"), Txt(video, "RelativeFilename"), Txt(video, "Filename") }.Where(x => x.Length > 0).ToList();
            nomeArq = nomes.FirstOrDefault() ?? FbxReader.NameOf(tex);
            foreach (string n in nomes)
            {
                string base_ = Path.GetFileName(n.Replace('\\', '/'));
                foreach (string f in new[] { Path.Combine(pasta, n.Replace('\\', Path.DirectorySeparatorChar)), n, Path.Combine(pasta, base_), Path.Combine(pasta, nomeFbx + ".fbm", base_) })
                {
                    try
                    {
                        if (File.Exists(f))
                        {
                            d = File.ReadAllBytes(f);
                            break;
                        }
                    }
                    catch (ArgumentException)
                    {
                        // um caminho de textura inválido no FBX: tenta a próxima pasta
                    }
                    catch (NotSupportedException)
                    {
                        // um caminho de textura inválido no FBX: tenta a próxima pasta
                    }
                    catch (IOException)
                    {
                        // o arquivo sumiu ou está preso: tenta a próxima pasta
                    }
                }
                if (d != null) break;
            }
            if (d == null) d = ImagemPerto(pasta, nomes, nomeArq, avisos);
        }
        if (d == null)
        {
            avisos.Add($"A textura \"{nomeArq}\" não está dentro do FBX nem ao lado dele: o personagem ficou só com a cor.");
            return null;
        }
        if (d.Length > 8 && d[0] == 0x89 && d[1] == (byte)'P' && d[2] == (byte)'N' && d[3] == (byte)'G') return d;
        using SKBitmap? bmp = Ps2Importar.Tga(d) ?? SKBitmap.Decode(d);
        if (bmp == null)
        {
            avisos.Add($"A textura \"{nomeArq}\" não pôde ser lida: o personagem ficou só com a cor.");
            return null;
        }
        using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    /// <summary>
    /// 30/10: a textura que o FBX cita e não está junto (o caminho do computador do autor) ou que não foi ligada ao
    /// material: a imagem de cor do pacote pelo nome, como os pacotes de Unity e Substance a gravam
    /// (<c>&lt;modelo&gt;_&lt;material&gt;_Albedo.png</c>, ou BaseColor/Diffuse), na pasta do FBX ou na de cima. Avisa qual achou.
    /// </summary>
    private static byte[]? AlbedoPeloNome(string pasta, string nomeFbx, string material, List<string> avisos)
    {
        static string Norm(string s) => new([.. s.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit)]);
        string fbx = Norm(nomeFbx), mat = Norm(material);
        if (fbx.Length == 0) return null;
        string raiz = Directory.GetParent(pasta)?.FullName ?? pasta;
        List<string> cores;
        try
        {
            cores = [.. Directory.EnumerateFiles(raiz, "*", SearchOption.AllDirectories)
                .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".tga")
                .Where(f => Norm(Path.GetFileNameWithoutExtension(f)) is var n && n.StartsWith(fbx, StringComparison.Ordinal)
                            && (n.Contains("albedo", StringComparison.Ordinal) || n.Contains("basecolor", StringComparison.Ordinal) || n.Contains("diffuse", StringComparison.Ordinal)))
                .Order(StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        // o do material antes (o mesmo modelo pode ter mais de um), senão o 1º do modelo
        string? achou = cores.FirstOrDefault(f => mat.Length > 0 && Norm(Path.GetFileNameWithoutExtension(f)).Contains(mat, StringComparison.Ordinal)) ?? cores.FirstOrDefault();
        if (achou == null) return null;
        byte[] d = File.ReadAllBytes(achou);
        if (!(d.Length > 8 && d[0] == 0x89 && d[1] == (byte)'P'))
        {
            using SKBitmap? bmp = Ps2Importar.Tga(d) ?? SKBitmap.Decode(d);
            if (bmp == null) return null;
            using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
            d = png.ToArray();
        }
        avisos.Add($"A textura do material \"{material}\" achada pelo nome no pacote: {Path.GetFileName(achou)}.");
        return d;
    }

    /// <summary>O pedaço binário do GLB, com os acessores e as bufferViews.</summary>
    private sealed class GlbMontador : IDisposable
    {
        public void Dispose() => _bin.Dispose();

        private readonly MemoryStream _bin = new();
        private readonly JsonArray _vistas = [];
        private readonly JsonArray _acessores = [];

        public int Vista(byte[] d)
        {
            while (_bin.Length % 4 != 0) _bin.WriteByte(0);
            _vistas.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = _bin.Length, ["byteLength"] = d.Length });
            _bin.Write(d);
            return _vistas.Count - 1;
        }

        private int Acessor(byte[] d, int tipo, int conta, string forma, JsonArray? min = null, JsonArray? max = null)
        {
            var a = new JsonObject { ["bufferView"] = Vista(d), ["componentType"] = tipo, ["count"] = conta, ["type"] = forma };
            if (min != null) a["min"] = min;
            if (max != null) a["max"] = max;
            _acessores.Add(a);
            return _acessores.Count - 1;
        }

        private static byte[] Floats(IEnumerable<float> v) => [.. v.SelectMany(BitConverter.GetBytes)];

        public int Escalares(float[] v) => Acessor(Floats(v), 5126, v.Length, "SCALAR", [v.Min()], [v.Max()]);

        public int Acessor(List<Vector3> v)
        {
            Vector3 mn = v.Aggregate(new Vector3(float.MaxValue), Vector3.Min), mx = v.Aggregate(new Vector3(float.MinValue), Vector3.Max);
            return Acessor(Floats(v.SelectMany(p => new[] { p.X, p.Y, p.Z })), 5126, v.Count, "VEC3", [mn.X, mn.Y, mn.Z], [mx.X, mx.Y, mx.Z]);
        }

        public int Acessor(List<Vector2> v) => Acessor(Floats(v.SelectMany(p => new[] { p.X, p.Y })), 5126, v.Count, "VEC2");

        public int Acessor(List<Quaternion> v) => Acessor(Floats(v.SelectMany(q => new[] { q.X, q.Y, q.Z, q.W })), 5126, v.Count, "VEC4");

        public int Matrizes(List<Matrix4x4> v) => Acessor(Floats(v.SelectMany(m => new[]
        {
            m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44,
        })), 5126, v.Count, "MAT4");

        public int Juntas(List<(int J, float W)[]> v)
        {
            var d = new byte[v.Count * 8];
            for (int i = 0; i < v.Count; i++)
                for (int k = 0; k < v[i].Length; k++) BitConverter.TryWriteBytes(d.AsSpan(i * 8 + k * 2), (ushort)v[i][k].J);
            return Acessor(d, 5123, v.Count, "VEC4");
        }

        public int Pesos(List<(int J, float W)[]> v) => Acessor(Floats(v.SelectMany(x =>
        {
            float soma = x.Sum(y => y.W);
            return Enumerable.Range(0, 4).Select(k => k < x.Length && soma > 0 ? x[k].W / soma : 0f);
        })), 5126, v.Count, "VEC4");

        public byte[] Fechar(JsonObject raiz)
        {
            while (_bin.Length % 4 != 0) _bin.WriteByte(0);
            raiz["accessors"] = _acessores;
            raiz["bufferViews"] = _vistas;
            raiz["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = _bin.Length });
            return Ps2Importar.MontarGlb(raiz, _bin.ToArray());
        }
    }
}
