using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ps1Engine.Core.Ps2.Modelagem;

/// <summary>
/// Um esqueleto com animações, lido de um .bvh, .glb, .gltf ou .fbx: os nós em ordem (pais antes dos filhos), a pose de
/// repouso de cada um (posição, rotação e escala em relação ao pai) e os clipes amostrados a <see cref="Ps2Personagem.Fps"/>
/// quadros por segundo.
/// </summary>
public sealed class EsqueletoAnim
{
    public required string[] Nomes { get; init; }
    public required int[] Pais { get; init; }
    public required Vector3[] T { get; init; }
    public required Quaternion[] R { get; init; }
    public required Vector3[] S { get; init; }
    /// <summary>O índice do nó no arquivo (no .glb, o nó do glTF; no .bvh, a ordem das juntas).</summary>
    public required int[] NoDoArquivo { get; init; }
    public List<ClipeAnim> Clipes { get; } = [];
    /// <summary>Pontos do corpo em repouso, no mundo do arquivo (os cantos das malhas, as pontas do .bvh): o chão.</summary>
    public List<Vector3> Pontos { get; } = [];

    public int N => Nomes.Length;

    /// <summary>As matrizes globais de uma pose (rotações e posições locais de cada nó).</summary>
    public Matrix4x4[] Globais(Quaternion[] r, Vector3[] t)
    {
        var g = new Matrix4x4[N];
        for (int i = 0; i < N; i++)
        {
            Matrix4x4 l = Matrix4x4.CreateScale(S[i]) * Matrix4x4.CreateFromQuaternion(r[i]) * Matrix4x4.CreateTranslation(t[i]);
            g[i] = Pais[i] >= 0 ? l * g[Pais[i]] : l;
        }
        return g;
    }

    /// <summary>As rotações globais de uma pose (sem as escalas).</summary>
    public Quaternion[] RotGlobais(Quaternion[] r)
    {
        var g = new Quaternion[N];
        for (int i = 0; i < N; i++) g[i] = Pais[i] >= 0 ? Quaternion.Normalize(g[Pais[i]] * r[i]) : r[i];
        return g;
    }
}

/// <summary>Um clipe: o nome, se repete, e as rotações e posições locais de cada nó em cada quadro (30 por segundo).</summary>
public sealed record ClipeAnim(string Nome, bool Laco, Quaternion[][] R, Vector3[][] T);

/// <summary>O resultado de passar as animações: os clipes novos, o par de ossos de cada osso do alvo e os avisos.</summary>
public sealed record RetargetResultado(List<ClipeAnim> Clipes, Dictionary<string, string> Mapa, List<string> Avisos);

/// <summary>
/// O retargeting da aba 🧱 Modelagem 3D (item 38), com código próprio no lugar do soma-retargeter (um pacote Python
/// novo): passa as animações de um esqueleto qualquer (um .bvh de captura de movimento, um .glb/.gltf ou um .fbx com
/// animação, de outro programa) para o esqueleto do personagem do PS2 (o do jogador, de um ator ou de um personagem da
/// Produção IA), que são lidos e gravados como .glb.
/// <list type="number">
/// <item><b>Os pares de ossos.</b> Pelo nome igual e, se não, pelo papel do osso no corpo, reconhecido em português e
/// inglês e nos nomes do Mixamo, do Unreal, do Blender, do 3ds Max (Bip01) e dos .bvh (quadril/hips/pelvis, tronco/spine/
/// chest, cabeça/head, braço/upperarm/arm, antebraço/forearm/lowerarm, mão/hand, coxa/thigh/upleg, canela/shin/calf/leg,
/// pé/foot) e o lado (E/D, left/right, L/R). Uma corrente de vários ossos (as vértebras) vai em proporção para a outra.
/// O par pode ser dado à mão.</item>
/// <item><b>Os eixos do mundo.</b> O "para cima" (do quadril à cabeça) e o "lado" (da coxa direita à esquerda) dos dois
/// esqueletos dão o giro <c>W</c> que leva o mundo da fonte para o do alvo (o .bvh com Z para cima, a frente trocada).</item>
/// <item><b>A pose.</b> Cada osso do alvo aponta para onde o par dele aponta na fonte: com <c>Q</c> o giro do osso da fonte
/// desde o repouso (no mundo) e <c>A</c> o giro que leva a direção do osso da fonte em repouso para a do alvo em repouso
/// (até o 1º filho que tem par), a rotação global do alvo é <c>W·Q·W⁻¹ · A⁻¹ · repouso</c>. Assim, uma fonte em pose T
/// num alvo em pose A sai certa (o braço vai para onde o da fonte vai, não 45° abaixo). Os ossos sem par seguem o pai.</item>
/// <item><b>O passo.</b> A raiz anda o mesmo que a da fonte, na proporção da altura do quadril dos dois.</item>
/// </list>
/// Os clipes novos entram no .glb do alvo como animações do glTF (rotação de cada junta e posição da raiz, linear, 30
/// quadros por segundo), sem mexer na malha, no skin nem nos clipes que já estavam (um clipe com o mesmo nome é trocado).
/// </summary>
public static class Retarget
{
    public const int Fps = Ps2Personagem.Fps;

    // ------------------------------------------------------------------ os leitores

    /// <summary>Lê o esqueleto e as animações de um .bvh, .glb, .gltf ou .fbx.</summary>
    public static EsqueletoAnim Ler(string arquivo)
    {
        string ext = Path.GetExtension(arquivo).ToLowerInvariant();
        return ext switch
        {
            ".bvh" => LerBvh(File.ReadAllText(arquivo), Path.GetFileNameWithoutExtension(arquivo)),
            ".glb" => LerGlb(File.ReadAllBytes(arquivo)),
            ".gltf" => LerGlb(Ps2Importar.GltfParaGlb(arquivo)),
            ".fbx" => LerGlb(Ps2Fbx.ParaGlb(arquivo)),
            _ => throw new InvalidDataException($"a animação vem de um .bvh, .glb, .gltf ou .fbx (não de {ext})"),
        };
    }

    /// <summary>
    /// Lê um .bvh (o formato de texto da captura de movimento): a hierarquia (ROOT, JOINT, End Site, OFFSET, CHANNELS) e
    /// o MOTION (Frames, Frame Time e uma linha por quadro). As rotações de cada junta valem na ordem dos canais (a 1ª do
    /// lado de fora: ZXY é Rz·Rx·Ry); a posição, quando a junta tem os canais dela, troca o OFFSET.
    /// </summary>
    public static EsqueletoAnim LerBvh(string texto, string nome = "bvh")
    {
        string[] tk = texto.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        int i = 0;
        string Prox() => i < tk.Length ? tk[i++] : throw new InvalidDataException("o .bvh acabou no meio");
        float Num() => float.Parse(Prox(), NumberStyles.Float, CultureInfo.InvariantCulture);
        if (!Prox().Equals("HIERARCHY", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("não é um .bvh (falta o HIERARCHY)");
        var nomes = new List<string>();
        var pais = new List<int>();
        var offs = new List<Vector3>();
        var canais = new List<string[]>();
        var pilha = new Stack<int>();
        var pontas = new List<(int Junta, Vector3 Off)>();
        int atual = -1;
        bool fimDeSite = false;
        while (true)
        {
            string t = Prox();
            if (t is "ROOT" or "JOINT")
            {
                string n = Prox();
                nomes.Add(n);
                pais.Add(atual);
                offs.Add(Vector3.Zero);
                canais.Add([]);
                atual = nomes.Count - 1;
                if (Prox() != "{") throw new InvalidDataException($"falta o {{ depois da junta {n}");
                pilha.Push(atual);
            }
            else if (t == "End")
            {
                Prox(); // Site
                if (Prox() != "{") throw new InvalidDataException("falta o { do End Site");
                fimDeSite = true;
            }
            else if (t == "OFFSET")
            {
                var o = new Vector3(Num(), Num(), Num());
                if (!fimDeSite) offs[atual] = o;
                else pontas.Add((atual, o));
            }
            else if (t == "CHANNELS")
            {
                int n = int.Parse(Prox(), CultureInfo.InvariantCulture);
                var c = new string[n];
                for (int k = 0; k < n; k++) c[k] = Prox();
                canais[atual] = c;
            }
            else if (t == "}")
            {
                if (fimDeSite) fimDeSite = false;
                else
                {
                    pilha.Pop();
                    atual = pilha.Count > 0 ? pilha.Peek() : -1;
                }
            }
            else if (t.Equals("MOTION", StringComparison.OrdinalIgnoreCase)) break;
            else throw new InvalidDataException($"palavra inesperada no .bvh: {t}");
        }
        if (nomes.Count == 0) throw new InvalidDataException("o .bvh não tem juntas");
        if (!Prox().StartsWith("Frames", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("falta o Frames: do .bvh");
        int quadros = int.Parse(Prox(), CultureInfo.InvariantCulture);
        if (!Prox().Equals("Frame", StringComparison.OrdinalIgnoreCase) || !Prox().StartsWith("Time", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("falta o Frame Time: do .bvh");
        float dt = Num();
        if (quadros <= 0 || !(dt > 0)) throw new InvalidDataException("o .bvh não tem quadros");
        int nj = nomes.Count;
        var e = new EsqueletoAnim
        {
            Nomes = [.. nomes], Pais = [.. pais], T = [.. offs], R = Enumerable.Repeat(Quaternion.Identity, nj).ToArray(),
            S = Enumerable.Repeat(Vector3.One, nj).ToArray(), NoDoArquivo = [.. Enumerable.Range(0, nj)],
        };
        var rq = new Quaternion[quadros][];
        var tq = new Vector3[quadros][];
        for (int f = 0; f < quadros; f++)
        {
            rq[f] = new Quaternion[nj];
            tq[f] = new Vector3[nj];
            for (int j = 0; j < nj; j++)
            {
                Quaternion q = Quaternion.Identity;
                Vector3 p = offs[j];
                bool temPos = false;
                Vector3 pos = Vector3.Zero;
                foreach (string c in canais[j])
                {
                    float v = Num();
                    switch (c.ToLowerInvariant())
                    {
                        case "xposition": pos.X = v; temPos = true; break;
                        case "yposition": pos.Y = v; temPos = true; break;
                        case "zposition": pos.Z = v; temPos = true; break;
                        case "xrotation": q *= Quaternion.CreateFromAxisAngle(Vector3.UnitX, v * MathF.PI / 180); break;
                        case "yrotation": q *= Quaternion.CreateFromAxisAngle(Vector3.UnitY, v * MathF.PI / 180); break;
                        case "zrotation": q *= Quaternion.CreateFromAxisAngle(Vector3.UnitZ, v * MathF.PI / 180); break;
                        default: throw new InvalidDataException($"canal desconhecido no .bvh: {c}");
                    }
                }
                rq[f][j] = Quaternion.Normalize(q);
                tq[f][j] = temPos ? pos : p;
            }
        }
        e.Clipes.Add(Reamostrar(nome, rq, tq, dt));
        Matrix4x4[] g = e.Globais(e.R, e.T);
        e.Pontos.AddRange(pontas.Select(p => Vector3.Transform(p.Off, g[p.Junta])));
        return e;
    }

    /// <summary>Leva quadros de <paramref name="dt"/> segundos para 30 por segundo (o slerp entre os vizinhos).</summary>
    private static ClipeAnim Reamostrar(string nome, Quaternion[][] r, Vector3[][] t, float dt)
    {
        float dur = (r.Length - 1) * dt;
        int n = Math.Max(1, (int)MathF.Round(dur * Fps) + 1);
        var rr = new Quaternion[n][];
        var tt = new Vector3[n][];
        for (int f = 0; f < n; f++)
        {
            float x = Math.Min(f / (float)Fps / dt, r.Length - 1);
            int a = (int)MathF.Floor(x), b = Math.Min(a + 1, r.Length - 1);
            float u = x - a;
            rr[f] = [.. r[a].Zip(r[b], (p, q) => Quaternion.Slerp(p, q, u))];
            tt[f] = [.. t[a].Zip(t[b], (p, q) => Vector3.Lerp(p, q, u))];
        }
        return new ClipeAnim(nome, PareceLaco(rr), rr, tt);
    }

    /// <summary>O clipe repete quando o último quadro volta para perto do primeiro (até 12° em cada osso).</summary>
    private static bool PareceLaco(Quaternion[][] r)
    {
        if (r.Length < 3) return false;
        for (int j = 0; j < r[0].Length; j++)
            if (Angulo(r[0][j], r[^1][j]) > 12f * MathF.PI / 180) return false;
        return true;
    }

    private static float Angulo(Quaternion a, Quaternion b) => 2 * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(Quaternion.Normalize(a), Quaternion.Normalize(b))), 0, 1));

    /// <summary>O JSON e o BIN de um .glb.</summary>
    private static (JsonNode J, byte[] Bin) AbrirGlb(byte[] d)
    {
        if (d.Length < 20 || Encoding.ASCII.GetString(d, 0, 4) != "glTF") throw new InvalidDataException("não é um GLB (falta o \"glTF\")");
        if (BitConverter.ToUInt32(d, 4) != 2) throw new InvalidDataException("só o glTF 2.0 é lido");
        int jt = BitConverter.ToInt32(d, 12);
        if (BitConverter.ToUInt32(d, 16) != 0x4E4F534A) throw new InvalidDataException("o 1º pedaço do GLB não é o JSON");
        JsonNode j = JsonNode.Parse(Encoding.UTF8.GetString(d, 20, jt)) ?? throw new InvalidDataException("o JSON do GLB está vazio");
        int o = 20 + jt;
        byte[] bin = o + 8 <= d.Length && BitConverter.ToUInt32(d, o + 4) == 0x004E4942 ? d.AsSpan(o + 8, BitConverter.ToInt32(d, o)).ToArray() : [];
        return (j, bin);
    }

    private static float[][] Acessor(JsonNode j, byte[] bin, int idx)
    {
        JsonNode a = j["accessors"]![idx]!;
        int count = a["count"]!.GetValue<int>(), tipo = a["componentType"]!.GetValue<int>();
        int comps = a["type"]!.GetValue<string>() switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, "MAT4" => 16, var x => throw new InvalidDataException($"acessor {x}") };
        bool norm = a["normalized"]?.GetValue<bool>() ?? false;
        var r = new float[count][];
        if (a["bufferView"] is not { } bvi)
        {
            for (int i = 0; i < count; i++) r[i] = new float[comps];
            return r;
        }
        JsonNode bv = j["bufferViews"]![bvi.GetValue<int>()]!;
        int tam = tipo switch { 5120 or 5121 => 1, 5122 or 5123 => 2, 5125 or 5126 => 4, _ => throw new InvalidDataException($"componente {tipo}") };
        int ini = (bv["byteOffset"]?.GetValue<int>() ?? 0) + (a["byteOffset"]?.GetValue<int>() ?? 0);
        int passo = bv["byteStride"]?.GetValue<int>() ?? tam * comps;
        for (int i = 0; i < count; i++)
        {
            var v = new float[comps];
            for (int c = 0; c < comps; c++)
            {
                int o = ini + i * passo + c * tam;
                v[c] = tipo switch
                {
                    5126 => BitConverter.ToSingle(bin, o),
                    5121 => norm ? bin[o] / 255f : bin[o],
                    5120 => norm ? Math.Max((sbyte)bin[o] / 127f, -1f) : (sbyte)bin[o],
                    5123 => norm ? BitConverter.ToUInt16(bin, o) / 65535f : BitConverter.ToUInt16(bin, o),
                    5122 => norm ? Math.Max(BitConverter.ToInt16(bin, o) / 32767f, -1f) : BitConverter.ToInt16(bin, o),
                    _ => BitConverter.ToUInt32(bin, o),
                };
            }
            r[i] = v;
        }
        return r;
    }

    /// <summary>
    /// O esqueleto de um .glb: as juntas do 1º skin e os nós acima delas (o "Armature" dos programas); sem skin, os nós
    /// animados e os de cima. Os clipes são amostrados a 30 quadros por segundo.
    /// </summary>
    public static EsqueletoAnim LerGlb(byte[] glb)
    {
        var (j, bin) = AbrirGlb(glb);
        JsonArray nos = j["nodes"] as JsonArray ?? throw new InvalidDataException("o .glb não tem nós");
        int n = nos.Count;
        var pai = Enumerable.Repeat(-1, n).ToArray();
        for (int i = 0; i < n; i++)
            if (nos[i]!["children"] is JsonArray ch)
                foreach (JsonNode? c in ch) pai[c!.GetValue<int>()] = i;
        var usados = new HashSet<int>();
        if (j["skins"] is JsonArray sk && sk.Count > 0)
            foreach (JsonNode? x in sk[0]!["joints"]!.AsArray()) usados.Add(x!.GetValue<int>());
        else if (j["animations"] is JsonArray an0)
            foreach (JsonNode? a in an0)
                foreach (JsonNode? c in a!["channels"]!.AsArray())
                    if (c!["target"]?["node"] is { } no) usados.Add(no.GetValue<int>());
        if (usados.Count == 0) throw new InvalidDataException("o .glb não tem esqueleto nem animação");
        foreach (int u in usados.ToList())
            for (int p = pai[u]; p >= 0; p = pai[p]) usados.Add(p);
        // pais antes dos filhos
        var ordem = new List<int>();
        var visto = new HashSet<int>();
        void Visitar(int i)
        {
            if (!visto.Add(i)) return;
            if (pai[i] >= 0) Visitar(pai[i]);
            ordem.Add(i);
        }
        foreach (int u in usados.Order()) Visitar(u);
        int m = ordem.Count;
        var idx = new Dictionary<int, int>();
        for (int k = 0; k < m; k++) idx[ordem[k]] = k;
        var t = new Vector3[m];
        var r = new Quaternion[m];
        var s = new Vector3[m];
        for (int k = 0; k < m; k++)
        {
            JsonNode no = nos[ordem[k]]!;
            r[k] = Quaternion.Identity;
            s[k] = Vector3.One;
            if (no["matrix"] is JsonArray mm)
            {
                float[] f = [.. mm.Select(x => x!.GetValue<float>())];
                Matrix4x4.Decompose(new Matrix4x4(f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7], f[8], f[9], f[10], f[11], f[12], f[13], f[14], f[15]), out s[k], out r[k], out t[k]);
            }
            if (no["translation"] is JsonArray tt) t[k] = new Vector3(tt[0]!.GetValue<float>(), tt[1]!.GetValue<float>(), tt[2]!.GetValue<float>());
            if (no["rotation"] is JsonArray rr) r[k] = Quaternion.Normalize(new Quaternion(rr[0]!.GetValue<float>(), rr[1]!.GetValue<float>(), rr[2]!.GetValue<float>(), rr[3]!.GetValue<float>()));
            if (no["scale"] is JsonArray ss) s[k] = new Vector3(ss[0]!.GetValue<float>(), ss[1]!.GetValue<float>(), ss[2]!.GetValue<float>());
        }
        var e = new EsqueletoAnim
        {
            Nomes = [.. ordem.Select(i => nos[i]!["name"]?.GetValue<string>() is { Length: > 0 } nm ? nm : $"nó {i}")],
            Pais = [.. ordem.Select(i => pai[i] >= 0 && idx.TryGetValue(pai[i], out int p) ? p : -1)],
            T = t, R = r, S = s, NoDoArquivo = [.. ordem],
        };
        // o chão: os cantos da caixa de cada malha (o min e o max do POSITION), pelo lugar do nó dela em repouso
        Matrix4x4[] gTodos = GlobaisDoArquivo(nos, pai);
        for (int i = 0; i < n; i++)
        {
            if (nos[i]!["mesh"] is not { } mi || j["meshes"]?[mi.GetValue<int>()]?["primitives"] is not JsonArray prims) continue;
            // a malha com skin vai pelo 1º osso dela (a matriz inversa de ligação vezes o lugar do osso em repouso; o lugar do
            // nó da malha não conta, pela regra do glTF); a sem skin, pelo nó
            Matrix4x4 lugar = gTodos[i];
            if (nos[i]!["skin"] is { } si && j["skins"]?[si.GetValue<int>()] is { } sk0 && sk0["joints"] is JsonArray js && js.Count > 0)
            {
                int j0 = js[0]!.GetValue<int>();
                lugar = gTodos[j0];
                if (sk0["inverseBindMatrices"] is { } ibi)
                {
                    float[] f = Acessor(j, bin, ibi.GetValue<int>())[0];
                    lugar = new Matrix4x4(f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7], f[8], f[9], f[10], f[11], f[12], f[13], f[14], f[15]) * gTodos[j0];
                }
            }
            foreach (JsonNode? pr in prims)
            {
                if (pr?["attributes"]?["POSITION"] is not { } pa || j["accessors"]?[pa.GetValue<int>()] is not { } ac) continue;
                if (ac["min"] is not JsonArray mn || ac["max"] is not JsonArray mx || mn.Count < 3 || mx.Count < 3) continue;
                for (int c = 0; c < 8; c++)
                {
                    var v = new Vector3(((c & 1) != 0 ? mx : mn)[0]!.GetValue<float>(), ((c & 2) != 0 ? mx : mn)[1]!.GetValue<float>(), ((c & 4) != 0 ? mx : mn)[2]!.GetValue<float>());
                    e.Pontos.Add(Vector3.Transform(v, lugar));
                }
            }
        }
        if (j["animations"] is not JsonArray an) return e;
        int ai = 0;
        foreach (JsonNode? a in an)
        {
            var trilhas = new List<(int K, string Cam, float[] Tm, float[][] V, string Interp)>();
            float dur = 0;
            JsonArray samplers = a!["samplers"]!.AsArray();
            foreach (JsonNode? ch in a["channels"]!.AsArray())
            {
                if (ch!["target"]?["node"] is not { } no || !idx.TryGetValue(no.GetValue<int>(), out int k)) continue;
                string cam = ch["target"]!["path"]!.GetValue<string>();
                if (cam is not ("translation" or "rotation")) continue;
                JsonNode sm = samplers[ch["sampler"]!.GetValue<int>()]!;
                float[] tm = [.. Acessor(j, bin, sm["input"]!.GetValue<int>()).Select(x => x[0])];
                if (tm.Length == 0) continue;
                trilhas.Add((k, cam, tm, Acessor(j, bin, sm["output"]!.GetValue<int>()), sm["interpolation"]?.GetValue<string>() ?? "LINEAR"));
                dur = MathF.Max(dur, tm[^1]);
            }
            string nome = a["name"]?.GetValue<string>() is { Length: > 0 } nn ? nn : $"clipe {ai}";
            ai++;
            if (trilhas.Count == 0) continue;
            int q = Math.Max(1, (int)MathF.Round(dur * Fps) + 1);
            var rq = new Quaternion[q][];
            var tq = new Vector3[q][];
            for (int f = 0; f < q; f++)
            {
                rq[f] = (Quaternion[])r.Clone();
                tq[f] = (Vector3[])t.Clone();
                foreach (var tr in trilhas)
                {
                    float[] v = Amostrar(tr.Tm, tr.V, tr.Interp, tr.Cam == "rotation", f / (float)Fps);
                    if (tr.Cam == "rotation") rq[f][tr.K] = Quaternion.Normalize(new Quaternion(v[0], v[1], v[2], v[3]));
                    else tq[f][tr.K] = new Vector3(v[0], v[1], v[2]);
                }
            }
            bool? laco = a["extras"]?["laco"] is JsonValue lv && lv.TryGetValue(out bool b) ? b : null;
            e.Clipes.Add(new ClipeAnim(nome, laco ?? PareceLaco(rq), rq, tq));
        }
        return e;
    }

    /// <summary>A matriz de repouso de cada nó do arquivo no mundo.</summary>
    private static Matrix4x4[] GlobaisDoArquivo(JsonArray nos, int[] pai)
    {
        int n = nos.Count;
        var g = new Matrix4x4[n];
        var feito = new bool[n];
        static Matrix4x4 Local(JsonNode no)
        {
            if (no["matrix"] is JsonArray mm)
            {
                float[] f = [.. mm.Select(x => x!.GetValue<float>())];
                return new Matrix4x4(f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7], f[8], f[9], f[10], f[11], f[12], f[13], f[14], f[15]);
            }
            Vector3 t = no["translation"] is JsonArray tt ? new(tt[0]!.GetValue<float>(), tt[1]!.GetValue<float>(), tt[2]!.GetValue<float>()) : Vector3.Zero;
            Quaternion r = no["rotation"] is JsonArray rr ? Quaternion.Normalize(new(rr[0]!.GetValue<float>(), rr[1]!.GetValue<float>(), rr[2]!.GetValue<float>(), rr[3]!.GetValue<float>())) : Quaternion.Identity;
            Vector3 s = no["scale"] is JsonArray ss ? new(ss[0]!.GetValue<float>(), ss[1]!.GetValue<float>(), ss[2]!.GetValue<float>()) : Vector3.One;
            return Matrix4x4.CreateScale(s) * Matrix4x4.CreateFromQuaternion(r) * Matrix4x4.CreateTranslation(t);
        }
        Matrix4x4 G(int i)
        {
            if (feito[i]) return g[i];
            feito[i] = true; // contra ciclos
            g[i] = pai[i] >= 0 ? Local(nos[i]!) * G(pai[i]) : Local(nos[i]!);
            return g[i];
        }
        for (int i = 0; i < n; i++) G(i);
        return g;
    }

    private static float[] Amostrar(float[] tm, float[][] v, string interp, bool rot, float t)
    {
        bool cubica = interp == "CUBICSPLINE";
        float[] Valor(int k) => cubica ? v[3 * k + 1] : v[k];
        int n = tm.Length;
        if (t <= tm[0]) return Valor(0);
        if (t >= tm[n - 1]) return Valor(n - 1);
        int i = Array.BinarySearch(tm, t);
        if (i >= 0) return Valor(i);
        i = ~i - 1;
        if (interp == "STEP") return Valor(i);
        float u = (t - tm[i]) / (tm[i + 1] - tm[i]);
        float[] a = Valor(i), b = Valor(i + 1);
        if (rot)
        {
            Quaternion q = Quaternion.Slerp(new Quaternion(a[0], a[1], a[2], a[3]), new Quaternion(b[0], b[1], b[2], b[3]), u);
            return [q.X, q.Y, q.Z, q.W];
        }
        return [.. a.Zip(b, (x, y) => x + (y - x) * u)];
    }

    // ------------------------------------------------------------------ os pares de ossos

    /// <summary>Tira os acentos, o prefixo do Mixamo ("mixamorig:") e põe em minúsculas.</summary>
    private static string Limpo(string s)
    {
        s = Ps2Personagem.NomeSimples(s);
        int c = s.LastIndexOf(':');
        if (c >= 0) s = s[(c + 1)..];
        return s.Replace("mixamorig", "", StringComparison.Ordinal).Trim();
    }

    /// <summary>
    /// O lado do osso: 'E' (esquerda), 'D' (direita) ou ' ' (o meio). Pelo nome: left/right, esq/dir, L/R separados
    /// ("l_", "_l", ".l", "bip01 l "), e o E/D maiúsculo no fim (os nomes do Studio: "BraçoE").
    /// </summary>
    public static char Lado(string nomeOriginal)
    {
        string s = Limpo(nomeOriginal);
        if (s.Contains("left", StringComparison.Ordinal) || s.Contains("esq", StringComparison.Ordinal)) return 'E';
        if (s.Contains("right", StringComparison.Ordinal) || s.Contains("dir", StringComparison.Ordinal)) return 'D';
        string[] partes = s.Split([' ', '_', '.', '-'], StringSplitOptions.RemoveEmptyEntries);
        if (partes.Contains("l")) return 'E';
        if (partes.Contains("r")) return 'D';
        // "BraçoE" / "CoxaD" (a última letra maiúscula depois de uma minúscula); "LUpLeg" (L maiúsculo antes de outra maiúscula)
        string o = nomeOriginal.Contains(':') ? nomeOriginal[(nomeOriginal.LastIndexOf(':') + 1)..] : nomeOriginal;
        o = o.Trim();
        if (o.Length >= 2 && char.IsLower(o[^2]) && (o[^1] == 'E' || o[^1] == 'L')) return 'E';
        if (o.Length >= 2 && char.IsLower(o[^2]) && (o[^1] == 'D' || o[^1] == 'R')) return 'D';
        if (o.Length >= 2 && char.IsUpper(o[1]) && o[0] == 'L') return 'E';
        if (o.Length >= 2 && char.IsUpper(o[1]) && o[0] == 'R') return 'D';
        return ' ';
    }

    /// <summary>Os ossos do humano padrão (MJ4): as 11 peças do <see cref="Scene.EsqueletoNomeado"/> pelos papéis do
    /// <see cref="Papel"/> (o meio e cada lado, "bracoE"). Mão, pé, ombro e pescoço são opcionais.</summary>
    public static readonly IReadOnlyList<string> HumanoPadrao =
        ["quadril", "tronco", "cabeca", "bracoE", "antebracoE", "bracoD", "antebracoD", "coxaE", "canelaE", "coxaD", "canelaD"];

    /// <summary>
    /// MJ4 (28/11/2026): os ossos do <see cref="HumanoPadrao"/> que o esqueleto não tem pelo nome. Sem eles, o retarget não
    /// acha o par e a camada do tronco ou das pernas (o <c>PERS_MASCARA_*</c> do jogo) não separa o corpo. Vazio = completo.
    /// </summary>
    public static List<string> FaltasDoHumano(IEnumerable<string> ossos)
    {
        var tem = new HashSet<string>(StringComparer.Ordinal);
        foreach (string o in ossos)
            if (Papel(o) is { } p)
                tem.Add(p is "quadril" or "tronco" or "pescoco" or "cabeca" ? p : p + Lado(o));
        return [.. HumanoPadrao.Where(x => !tem.Contains(x))];
    }

    /// <summary>O papel do osso no corpo (sem o lado), ou null se não é reconhecido.</summary>
    public static string? Papel(string nomeOriginal)
    {
        string s = Limpo(nomeOriginal);
        bool Tem(params string[] k) => k.Any(x => s.Contains(x, StringComparison.Ordinal));
        if (Tem("finger", "dedo", "thumb", "polegar", "index", "middle", "ring", "pinky", "indicador", "toe_end", "end")) return null;
        if (Tem("toe", "dedopé", "dedos do pe", "ball")) return "dedos_pe";
        if (Tem("hips", "pelvis", "quadril", "bacia", "cintura") && !Tem("hipsend")) return "quadril";
        if (Tem("forearm", "lowerarm", "lower_arm", "lowarm", "low_arm", "antebraco", "elbow", "cotovelo")) return "antebraco";
        if (Tem("upperarm", "upper_arm", "uparm", "braco") || s.EndsWith("arm", StringComparison.Ordinal) || Tem("arm ", "arm_", "arm.")) return "braco";
        if (Tem("hand", "mao", "wrist", "pulso")) return "mao";
        if (Tem("shoulder", "clavicle", "collar", "ombro", "clavicula")) return "ombro";
        if (Tem("upleg", "up_leg", "upperleg", "upper_leg", "thigh", "coxa", "femur")) return "coxa";
        if (Tem("neck", "pescoco")) return "pescoco";
        // o "pé" como palavra ("PéE", "pe_l"), não dentro de outra ("upper", "spine")
        if (Tem("foot", "ankle", "tornozelo") || System.Text.RegularExpressions.Regex.IsMatch(s, "(^|[^a-z])pe(e|d)?([^a-z]|$)")) return "pe";
        if (Tem("shin", "calf", "canela", "lowerleg", "lower_leg", "knee", "joelho", "tibia") || s.EndsWith("leg", StringComparison.Ordinal) || Tem("leg ", "leg_", "leg.")) return "canela";
        if (Tem("head", "cabeca", "cranio")) return "cabeca";
        if (Tem("spine", "chest", "tronco", "torso", "coluna", "abdomen", "peito", "barriga", "back")) return "tronco";
        return null;
    }

    /// <summary>
    /// O par de cada osso do alvo na fonte (índices; -1 = sem par): o nome igual, depois o papel e o lado. As correntes do
    /// mesmo papel (as vértebras, o pescoço) vão em proporção, com o último do alvo no último da fonte. <paramref name="manual"/>
    /// (alvo → fonte, pelos nomes) vence.
    /// </summary>
    public static int[] Pares(EsqueletoAnim alvo, EsqueletoAnim fonte, IReadOnlyDictionary<string, string>? manual = null)
    {
        var par = Enumerable.Repeat(-1, alvo.N).ToArray();
        var limposFonte = fonte.Nomes.Select(Limpo).ToArray();
        for (int t = 0; t < alvo.N; t++)
        {
            if (manual != null && manual.TryGetValue(alvo.Nomes[t], out string? f))
            {
                int k = Array.IndexOf(fonte.Nomes, f);
                if (k < 0) throw new InvalidDataException($"o osso \"{f}\" do par manual não está na fonte");
                par[t] = k;
                continue;
            }
            par[t] = Array.IndexOf(limposFonte, Limpo(alvo.Nomes[t]));
        }
        // pelo papel: as correntes em ordem do esqueleto (pais antes dos filhos)
        var grupos = new Dictionary<(string, char), (List<int> A, List<int> F)>();
        for (int t = 0; t < alvo.N; t++)
            if (par[t] < 0 && Papel(alvo.Nomes[t]) is { } p)
            {
                var g = (p, Lado(alvo.Nomes[t]));
                if (!grupos.TryGetValue(g, out var l)) grupos[g] = l = ([], []);
                l.A.Add(t);
            }
        var usadosFonte = par.Where(x => x >= 0).ToHashSet();
        for (int s = 0; s < fonte.N; s++)
            if (!usadosFonte.Contains(s) && Papel(fonte.Nomes[s]) is { } p && grupos.TryGetValue((p, Lado(fonte.Nomes[s])), out var l))
                l.F.Add(s);
        foreach (var (a, f) in grupos.Values)
        {
            if (f.Count == 0) continue;
            if (a.Count == 1)
            {
                // um osso só pega a corrente inteira: o último da fonte (a rotação dele junta as de baixo); o quadril, o 1º
                par[a[0]] = Papel(alvo.Nomes[a[0]]) == "quadril" ? f[0] : f[^1];
                continue;
            }
            // mais ossos no alvo que na fonte (as 3 vértebras do MakeHuman e a coluna única do .bvh da webcam): a conta dava -1
            for (int k = 0; k < a.Count; k++) par[a[k]] = f[Math.Clamp((int)MathF.Round((k + 1) * f.Count / (float)a.Count) - 1, 0, f.Count - 1)];
        }
        // o que fica acima do quadril (o "Armature" dos programas, a raiz de cena) não anda pela fonte
        int q = Quadril(alvo, par);
        if (q >= 0)
            for (int p = alvo.Pais[q]; p >= 0; p = alvo.Pais[p])
                if (manual == null || !manual.ContainsKey(alvo.Nomes[p])) par[p] = -1;
        return par;
    }

    /// <summary>O quadril do alvo com par (o osso que leva o passo), ou -1.</summary>
    private static int Quadril(EsqueletoAnim alvo, int[] par) =>
        Enumerable.Range(0, alvo.N).FirstOrDefault(t => par[t] >= 0 && Papel(alvo.Nomes[t]) == "quadril", -1);

    // ------------------------------------------------------------------ a passagem

    private static Vector3 Pos(Matrix4x4 m) => m.Translation;

    /// <summary>Um par do alvo e da fonte com a direção ao 1º filho que também tem par.</summary>
    private static int FilhoComPar(EsqueletoAnim e, int b, int[] par)
    {
        var fila = new Queue<int>();
        for (int c = 0; c < e.N; c++)
            if (e.Pais[c] == b) fila.Enqueue(c);
        while (fila.Count > 0)
        {
            int c = fila.Dequeue();
            if (par[c] >= 0) return c;
            for (int d = 0; d < e.N; d++)
                if (e.Pais[d] == c) fila.Enqueue(d);
        }
        return -1;
    }

    /// <summary>O giro que leva o referencial (lado, cima) da fonte para o do alvo; identidade sem as pernas e a cabeça.</summary>
    private static Quaternion Mundo(EsqueletoAnim alvo, Matrix4x4[] gA, EsqueletoAnim fonte, Matrix4x4[] gF, int[] par, List<string> avisos)
    {
        int Achar(string papel, char lado) => Enumerable.Range(0, alvo.N).FirstOrDefault(t => par[t] >= 0 && Papel(alvo.Nomes[t]) == papel && Lado(alvo.Nomes[t]) == lado, -1);
        int q = Achar("quadril", ' '), c = Achar("cabeca", ' '), ce = Achar("coxa", 'E'), cd = Achar("coxa", 'D');
        if (q < 0 || c < 0 || ce < 0 || cd < 0)
        {
            avisos.Add("sem o quadril, a cabeça e as duas coxas com par, os eixos do mundo ficam como estão (sem giro)");
            return Quaternion.Identity;
        }
        Matrix4x4 Base(Vector3 cima, Vector3 lado)
        {
            Vector3 y = Vector3.Normalize(cima);
            Vector3 x = Vector3.Normalize(lado - y * Vector3.Dot(lado, y));
            Vector3 z = Vector3.Cross(x, y);
            return new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1);
        }
        Matrix4x4 ba = Base(Pos(gA[c]) - Pos(gA[q]), Pos(gA[ce]) - Pos(gA[cd]));
        Matrix4x4 bf = Base(Pos(gF[par[c]]) - Pos(gF[par[q]]), Pos(gF[par[ce]]) - Pos(gF[par[cd]]));
        // as linhas da base são os eixos: v na fonte → coordenadas (bfᵀ) → mundo do alvo (ba)
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(Matrix4x4.Transpose(bf) * ba));
    }

    /// <summary>
    /// Passa os clipes da <paramref name="fonte"/> para o esqueleto do <paramref name="alvo"/> (ver a classe). Só os clipes
    /// em <paramref name="clipes"/> (os nomes; null = todos), com o nome trocado por <paramref name="nomeNovo"/> quando é um só.
    /// </summary>
    public static RetargetResultado Passar(EsqueletoAnim alvo, EsqueletoAnim fonte, IReadOnlyCollection<string>? clipes = null,
        string? nomeNovo = null, IReadOnlyDictionary<string, string>? manual = null)
    {
        var avisos = new List<string>();
        List<ClipeAnim> escolhidos = clipes == null ? fonte.Clipes : [.. fonte.Clipes.Where(c => clipes.Contains(c.Nome))];
        if (escolhidos.Count == 0) throw new InvalidDataException(fonte.Clipes.Count == 0 ? "a fonte não tem animações" : $"a fonte não tem os clipes pedidos (tem: {string.Join(", ", fonte.Clipes.Select(c => c.Nome))})");
        int[] par = Pares(alvo, fonte, manual);
        int comPar = par.Count(x => x >= 0);
        if (comPar == 0) throw new InvalidDataException("nenhum osso do alvo achou par na fonte (dê os pares à mão)");
        var mapa = new Dictionary<string, string>();
        for (int t = 0; t < alvo.N; t++)
            if (par[t] >= 0) mapa[alvo.Nomes[t]] = fonte.Nomes[par[t]];
        var semPar = Enumerable.Range(0, alvo.N).Where(t => par[t] < 0 && Papel(alvo.Nomes[t]) != null).Select(t => alvo.Nomes[t]).ToList();
        if (semPar.Count > 0) avisos.Add($"sem par (seguem o pai): {string.Join(", ", semPar)}");

        Matrix4x4[] gA = alvo.Globais(alvo.R, alvo.T), gF = fonte.Globais(fonte.R, fonte.T);
        Quaternion[] rA = alvo.RotGlobais(alvo.R), rF = fonte.RotGlobais(fonte.R);
        Quaternion w = Mundo(alvo, gA, fonte, gF, par, avisos), wi = Quaternion.Conjugate(w);
        // A de cada osso com par: a direção da fonte (girada para o mundo do alvo) até a do alvo, em repouso
        var a = new Quaternion[alvo.N];
        for (int t = 0; t < alvo.N; t++)
        {
            a[t] = t > 0 && alvo.Pais[t] >= 0 ? a[alvo.Pais[t]] : Quaternion.Identity;
            if (par[t] < 0) continue;
            int c = FilhoComPar(alvo, t, par);
            if (c < 0) continue;
            Vector3 dA = Pos(gA[c]) - Pos(gA[t]), dF = Vector3.Transform(Pos(gF[par[c]]) - Pos(gF[par[t]]), w);
            if (dA.LengthSquared() < 1e-12f || dF.LengthSquared() < 1e-12f) continue;
            a[t] = Producao.IaRig.Giro(dF, dA);
        }
        // a raiz: o osso com par mais alto na hierarquia; o passo na proporção da altura do quadril
        int raizA = Quadril(alvo, par) is int qa and >= 0 ? qa : Enumerable.Range(0, alvo.N).First(t => par[t] >= 0);
        int raizF = par[raizA];
        // a altura do quadril acima do chão (o ponto mais baixo: as juntas, as malhas e as pontas)
        float altA = Pos(gA[raizA]).Y - gA.Select(m => m.Translation.Y).Concat(alvo.Pontos.Select(p => p.Y)).Min();
        Vector3 rfRepouso = Vector3.Transform(Pos(gF[raizF]), w);
        float altF = rfRepouso.Y - gF.Select(m => m.Translation).Concat(fonte.Pontos).Select(p => Vector3.Transform(p, w).Y).Min();
        float k = altF > 1e-6f ? altA / altF : 1f;
        if (altF <= 1e-6f) avisos.Add("a fonte não tem altura no quadril: o passo vai sem escala");
        Matrix4x4 paiRaiz = alvo.Pais[raizA] >= 0 ? gA[alvo.Pais[raizA]] : Matrix4x4.Identity;
        Matrix4x4.Invert(paiRaiz, out Matrix4x4 paiRaizInv);

        var saida = new List<ClipeAnim>();
        foreach (ClipeAnim c in escolhidos)
        {
            int nq = Math.Min(c.R.Length, Ps2Personagem.MaxQuadros);
            if (c.R.Length > nq) avisos.Add($"\"{c.Nome}\" tem {c.R.Length} quadros; o PS2 leva os {nq} primeiros");
            var rr = new Quaternion[nq][];
            var tt = new Vector3[nq][];
            for (int f = 0; f < nq; f++)
            {
                Quaternion[] gq = fonte.RotGlobais(c.R[f]);
                Matrix4x4[] gm = fonte.Globais(c.R[f], c.T[f]);
                var g = new Quaternion[alvo.N];
                rr[f] = new Quaternion[alvo.N];
                tt[f] = (Vector3[])alvo.T.Clone();
                for (int t = 0; t < alvo.N; t++)
                {
                    int p = alvo.Pais[t];
                    if (par[t] < 0)
                    {
                        g[t] = p >= 0 ? Quaternion.Normalize(g[p] * alvo.R[t]) : alvo.R[t];
                        rr[f][t] = alvo.R[t];
                        continue;
                    }
                    int s = par[t];
                    Quaternion q = Quaternion.Normalize(gq[s] * Quaternion.Conjugate(rF[s]));
                    g[t] = Quaternion.Normalize(w * q * wi * Quaternion.Conjugate(a[t]) * rA[t]);
                    rr[f][t] = p >= 0 ? Quaternion.Normalize(Quaternion.Conjugate(g[p]) * g[t]) : g[t];
                }
                // o passo da raiz, no espaço do pai dela
                Vector3 desl = (Vector3.Transform(Pos(gm[raizF]), w) - rfRepouso) * k;
                tt[f][raizA] = Vector3.Transform(Pos(gA[raizA]) + desl, paiRaizInv);
            }
            string nome = escolhidos.Count == 1 && nomeNovo is { Length: > 0 } nn ? nn : c.Nome;
            saida.Add(new ClipeAnim(nome, c.Laco, rr, tt));
        }
        return new RetargetResultado(saida, mapa, avisos);
    }

    // ------------------------------------------------------------------ a gravação no .glb

    /// <summary>
    /// Grava os clipes no .glb do alvo (as animações do glTF: um sampler de rotação por nó do esqueleto e o de posição
    /// da raiz). A malha, o skin e os outros clipes ficam; um clipe com o mesmo nome é trocado.
    /// </summary>
    public static byte[] GravarNoGlb(byte[] glb, EsqueletoAnim alvo, IReadOnlyList<ClipeAnim> clipes)
    {
        var (j, bin0) = AbrirGlb(glb);
        var bin = new List<byte>(bin0);
        JsonArray acessores = j["accessors"] as JsonArray ?? (JsonArray)(j["accessors"] = new JsonArray());
        JsonArray vistas = j["bufferViews"] as JsonArray ?? (JsonArray)(j["bufferViews"] = new JsonArray());
        JsonArray anims = j["animations"] as JsonArray ?? (JsonArray)(j["animations"] = new JsonArray());
        if (j["buffers"] is not JsonArray bufs || bufs.Count == 0) j["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = 0 });

        int Gravar(float[] dados, int comps, string tipo, bool minMax)
        {
            while (bin.Count % 4 != 0) bin.Add(0);
            int ini = bin.Count;
            foreach (float x in dados) bin.AddRange(BitConverter.GetBytes(x));
            vistas.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = ini, ["byteLength"] = dados.Length * 4 });
            var a = new JsonObject { ["bufferView"] = vistas.Count - 1, ["componentType"] = 5126, ["count"] = dados.Length / comps, ["type"] = tipo };
            if (minMax)
            {
                a["min"] = new JsonArray(dados.Min());
                a["max"] = new JsonArray(dados.Max());
            }
            acessores.Add(a);
            return acessores.Count - 1;
        }

        foreach (ClipeAnim c in clipes)
        {
            for (int i = anims.Count - 1; i >= 0; i--)
                if (anims[i]?["name"]?.GetValue<string>() == c.Nome) anims.RemoveAt(i);
            int nq = c.R.Length;
            int tempos = Gravar([.. Enumerable.Range(0, nq).Select(f => f / (float)Fps)], 1, "SCALAR", true);
            var samplers = new JsonArray();
            var canais = new JsonArray();
            for (int b = 0; b < alvo.N; b++)
            {
                var r = new float[nq * 4];
                for (int f = 0; f < nq; f++)
                {
                    Quaternion q = c.R[f][b];
                    // o mesmo hemisfério do quadro anterior (o slerp do leitor não dá a volta comprida)
                    if (f > 0 && Quaternion.Dot(q, c.R[f - 1][b]) < 0) c.R[f][b] = q = -q;
                    (r[f * 4], r[f * 4 + 1], r[f * 4 + 2], r[f * 4 + 3]) = (q.X, q.Y, q.Z, q.W);
                }
                samplers.Add(new JsonObject { ["input"] = tempos, ["output"] = Gravar(r, 4, "VEC4", false), ["interpolation"] = "LINEAR" });
                canais.Add(new JsonObject { ["sampler"] = samplers.Count - 1, ["target"] = new JsonObject { ["node"] = alvo.NoDoArquivo[b], ["path"] = "rotation" } });
                // a posição só onde muda (a raiz)
                bool anda = Enumerable.Range(0, nq).Any(f => Vector3.DistanceSquared(c.T[f][b], alvo.T[b]) > 1e-10f);
                if (!anda) continue;
                var t = new float[nq * 3];
                for (int f = 0; f < nq; f++) (t[f * 3], t[f * 3 + 1], t[f * 3 + 2]) = (c.T[f][b].X, c.T[f][b].Y, c.T[f][b].Z);
                samplers.Add(new JsonObject { ["input"] = tempos, ["output"] = Gravar(t, 3, "VEC3", false), ["interpolation"] = "LINEAR" });
                canais.Add(new JsonObject { ["sampler"] = samplers.Count - 1, ["target"] = new JsonObject { ["node"] = alvo.NoDoArquivo[b], ["path"] = "translation" } });
            }
            anims.Add(new JsonObject { ["name"] = c.Nome, ["samplers"] = samplers, ["channels"] = canais, ["extras"] = new JsonObject { ["laco"] = c.Laco } });
        }
        while (bin.Count % 4 != 0) bin.Add(0);
        j["buffers"]![0]!["byteLength"] = bin.Count;
        j["buffers"]![0]!.AsObject().Remove("uri");

        byte[] js = Encoding.UTF8.GetBytes(j.ToJsonString());
        int pj = (4 - js.Length % 4) % 4;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(0x46546C67u);
        w.Write(2u);
        w.Write((uint)(12 + 8 + js.Length + pj + 8 + bin.Count));
        w.Write((uint)(js.Length + pj));
        w.Write(0x4E4F534Au);
        w.Write(js);
        for (int i = 0; i < pj; i++) w.Write((byte)' ');
        w.Write((uint)bin.Count);
        w.Write(0x004E4942u);
        w.Write(bin.ToArray());
        return ms.ToArray();
    }

    /// <summary>
    /// O caminho inteiro: passa as animações de <paramref name="fonte"/> para o .glb <paramref name="alvoGlb"/> e grava em
    /// <paramref name="saida"/> (pode ser o próprio alvo). Confere no leitor do personagem do PS2 antes de gravar.
    /// </summary>
    public static RetargetResultado Arquivo(string alvoGlb, string fonte, string saida, IReadOnlyCollection<string>? clipes = null,
        string? nomeNovo = null, IReadOnlyDictionary<string, string>? manual = null)
    {
        if (!alvoGlb.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("o alvo é o .glb do personagem (o jogador, um ator ou um personagem da Produção IA)");
        byte[] d = File.ReadAllBytes(alvoGlb);
        EsqueletoAnim a = LerGlb(d), f = Ler(fonte);
        RetargetResultado r = Passar(a, f, clipes, nomeNovo, manual);
        byte[] novo = GravarNoGlb(d, a, r.Clipes);
        string tmp = Path.Combine(Path.GetTempPath(), "retarget_" + Guid.NewGuid().ToString("N")[..8] + ".glb");
        try
        {
            File.WriteAllBytes(tmp, novo);
            var problemas = new List<string>();
            if (Ps2Personagem.Ler(tmp, problemas) == null) throw new InvalidDataException("o .glb com os clipes novos não abre no leitor do PS2: " + string.Join(" ", problemas));
        }
        finally
        {
            File.Delete(tmp);
        }
        File.WriteAllBytes(saida, novo);
        return r;
    }
}
