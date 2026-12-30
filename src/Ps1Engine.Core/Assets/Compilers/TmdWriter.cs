using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using Ps1Engine.Core.Assets.Model;

namespace Ps1Engine.Core.Assets.Compilers;

/// <summary>
/// Gravador do formato Sony TMD (modelo 3D do PS1).
/// <para>
/// Referência de formato: "PlayStation File Formats" (Sony), capítulo TMD, e a documentação PSX-SPX.
/// Layout gerado (1 objeto, FIXP = 0, ou seja, offsets relativos ao início da tabela de objetos):
/// <code>
///   0x00 ID 0x00000041 | 0x04 FLAGS 0 | 0x08 NOBJ 1
///   0x0C tabela de objetos (28 B): vert_top, n_vert, normal_top, n_normal, primitive_top, n_primitive, scale
///   primitivas F3 flat com cálculo de luz (16 B cada):
///       olen=4, ilen=3, flag=0, mode=0x20 | R, G, B, mode | NORM0, VERT0 | VERT1, VERT2   (uint16 LE)
///   primitivas FT3 (triângulo plano com textura, com luz; 24 B), layout do Filefrmt da Sony (TMD, "Flat, Texture"):
///       olen=7, ilen=5, flag=0, mode=0x24 | U0, V0, CBA | U1, V1, TSB | U2, V2, 0 | NORM0, VERT0 | VERT1, VERT2
///   vértices SVECTOR (vx, vy, vz, pad) int16 | normais SVECTOR em Q12 (4096 = 1.0)
/// </code>
/// </para>
/// </summary>
public static class TmdWriter
{
    public const uint TmdId = 0x41;
    private const int HeaderSize = 12;
    private const int ObjectEntrySize = 28;
    private const int PrimF3Size = 16;
    private const int PrimFt3Size = 24;
    private const byte ModeF3 = 0x20;
    private const byte ModeFt3 = 0x24;
    // LC2 (12/11/2026): os quads com a conta de luz, o mesmo pacote do triângulo com um ponto a mais (completado até a
    // palavra), pela página do formato TMD do Net Yaroze Europe (docs/jogos/LACO_CENARIO_PS1_2026-11-12.md):
    //   F4  olen=5, ilen=4, flag=0, mode=0x28 | R, G, B, mode | NORM0, VERT0 | VERT1, VERT2 | VERT3, 0
    //   FT4 olen=9, ilen=7, flag=0, mode=0x2C | U0, V0, CBA | U1, V1, TSB | U2, V2, 0 | U3, V3, 0 | NORM0, VERT0 | VERT1, VERT2 | VERT3, 0
    private const int PrimF4Size = 20;
    private const int PrimFt4Size = 32;
    private const byte ModeF4 = 0x28;
    private const byte ModeFt4 = 0x2C;

    /// <summary>Compila a malha visual do modelo. <paramref name="unitsPerMeter"/> converte as posições para int16
    /// (padrão 1024, a mesma escala do runtime: 1 m = 1024 unidades GTE).</summary>
    /// <param name="juntarQuads">LC2: junta os pares de triângulos vizinhos no mesmo plano (a mesma textura, cor e mistura,
    /// a mesma UV na aresta comum, o quadrilátero convexo) num quad F4/FT4. A GPU desenha o quad como os mesmos dois
    /// triângulos; o console faz uma transformação de 4 vértices e uma primitiva no lugar de duas. Desligado por padrão:
    /// os blocos do fim do TMD e o desenho do PS1 precisam saber do quad (<see cref="Pares"/>).</param>
    /// <param name="grupo">LC2: o grupo de cada triângulo (o pedaço que o PS1 recorta); só os do mesmo grupo viram quad.</param>
    public static byte[] Compile(IntermediateModel model, int unitsPerMeter = 1024, bool juntarQuads = false,
                                 IReadOnlyList<int>? grupo = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        MeshData mesh = model.VisualMesh ?? throw new ArgumentException("Modelo sem VisualMesh.", nameof(model));
        if (mesh.Positions.Count == 0 || mesh.Triangles.Count == 0)
        {
            throw new ArgumentException("Malha vazia: é preciso pelo menos 1 vértice e 1 triângulo.", nameof(model));
        }
        if (mesh.Triangles.Count > ushort.MaxValue)
        {
            throw new ArgumentException("Malha grande demais para índices de 16 bits do TMD.", nameof(model));
        }
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(unitsPerMeter);

        // 10/11/2026 (a lanterna nas salas de dentro do Hollow): os vértices que caem na mesma posição em unidades viram um
        // só. As malhas chegavam com 3 vértices por triângulo (a Sala de estar: 3.342 vértices em 1.114 triângulos) e o
        // runtime faz por vértice o que é por vértice (a luz da lanterna, a transformação dos pedaços): sem vértice
        // dividido, cada conta era feita 3 vezes. Tudo o que é por face (a normal, a cor, a UV, a mistura) e os blocos do
        // fim do arquivo (por canto de primitiva) não mudam.
        var (soldados, novo) = Soldar(mesh, unitsPerMeter);
        if (soldados.Count > ushort.MaxValue)
        {
            throw new ArgumentException("Malha grande demais para índices de 16 bits do TMD.", nameof(model));
        }
        int nVert = soldados.Count;
        int nTri = mesh.Triangles.Count;
        int nNorm = nTri; // uma normal por face (flat)

        FaceTexture? Tex(int t) => t < mesh.FaceTextures.Count ? mesh.FaceTextures[t] : null;
        // LC2: os pares que viram quad (o 1º triângulo leva o quad, o 2º sai da lista)
        var quadDe = new Dictionary<int, ParQuad>();
        var engolido = new HashSet<int>();
        if (juntarQuads)
        {
            foreach (ParQuad pq in Pares(mesh, novo, grupo))
            {
                quadDe[pq.T] = pq;
                engolido.Add(pq.U);
            }
        }
        int nPrim = nTri - engolido.Count;
        int primBytes = 0;
        for (int t = 0; t < nTri; t++)
        {
            if (engolido.Contains(t)) continue;
            bool quad = quadDe.ContainsKey(t);
            primBytes += Tex(t) != null ? (quad ? PrimFt4Size : PrimFt3Size) : (quad ? PrimF4Size : PrimF3Size);
        }
        int primTop = ObjectEntrySize;                 // relativo ao início da tabela de objetos
        int vertTop = primTop + primBytes;
        int normTop = vertTop + nVert * 8;
        int total = HeaderSize + normTop + nNorm * 8;

        byte[] tmd = new byte[total];
        Span<byte> o = tmd;
        BinaryPrimitives.WriteUInt32LittleEndian(o, TmdId);
        BinaryPrimitives.WriteUInt32LittleEndian(o[4..], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(o[8..], 1);

        Span<byte> obj = o[HeaderSize..];
        BinaryPrimitives.WriteUInt32LittleEndian(obj, (uint)vertTop);
        BinaryPrimitives.WriteUInt32LittleEndian(obj[4..], (uint)nVert);
        BinaryPrimitives.WriteUInt32LittleEndian(obj[8..], (uint)normTop);
        BinaryPrimitives.WriteUInt32LittleEndian(obj[12..], (uint)nNorm);
        BinaryPrimitives.WriteUInt32LittleEndian(obj[16..], (uint)primTop);
        BinaryPrimitives.WriteUInt32LittleEndian(obj[20..], (uint)nPrim);
        BinaryPrimitives.WriteInt32LittleEndian(obj[24..], 0); // scale 2^0

        int primPos = primTop;
        for (int t = 0; t < nTri; t++)
        {
            TriangleFace f = mesh.Triangles[t];
            Vector4 c = t < mesh.FaceColors.Count ? mesh.FaceColors[t] : f.I0 < mesh.Colors.Count ? mesh.Colors[f.I0] : Vector4.One;
            Vector3 n = f.Normal;
            if (n.LengthSquared() < 1e-12f)
            {
                n = Vector3.Cross(mesh.Positions[f.I1] - mesh.Positions[f.I0], mesh.Positions[f.I2] - mesh.Positions[f.I0]);
            }
            int i0 = novo[f.I0], i1 = novo[f.I1], i2 = novo[f.I2];

            // DT-421: a face misturada: o bit ABE no código (0x02) e o modo (ABR) na página da textura (bits 5-6) ou, sem
            // textura, nos bits 4-5 da flag (o jogo põe o modo num DR_TPAGE; o código da GPU do F3 não tem onde)
            byte blend = t < mesh.FaceBlend.Count ? mesh.FaceBlend[t] : (byte)0;
            byte abe = blend is >= 1 and <= 4 ? (byte)0x02 : (byte)0;
            int abr = abe != 0 ? blend - 1 : 0;
            if (engolido.Contains(t))
            {
                // LC2: o 2º triângulo do par já está no quad do 1º; a normal dele fica na tabela (o índice é o da face)
            }
            else if (quadDe.TryGetValue(t, out ParQuad pq))
            {
                // LC2: o quad na ordem em Z da GPU (v0, v1, v2, v3): o triângulo t a partir do canto que não está na aresta
                // comum (x, a, b) e o canto do vizinho que sobra (y); a GPU desenha (v0, v1, v2) e (v1, v2, v3)
                int r = pq.RotT;
                TriangleFace fu = mesh.Triangles[pq.U];
                int[] ct = [f.I0, f.I1, f.I2], cu = [fu.I0, fu.I1, fu.I2];
                int qx = novo[ct[r]], qa = novo[ct[(r + 1) % 3]], qb = novo[ct[(r + 2) % 3]], qy = novo[cu[(pq.CantoU + 2) % 3]];
                if (Tex(t) is { } tq)
                {
                    if (abe != 0) tq = tq with { Tsb = (ushort)((tq.Tsb & ~0x60) | (abr << 5)) };
                    FaceTexture tu = Tex(pq.U)!.Value;
                    (byte U, byte V)[] uvt = [(tq.U0, tq.V0), (tq.U1, tq.V1), (tq.U2, tq.V2)];
                    (byte U, byte V)[] uvu = [(tu.U0, tu.V0), (tu.U1, tu.V1), (tu.U2, tu.V2)];
                    Span<byte> q = obj.Slice(primPos, PrimFt4Size);
                    q[0] = 9;          // olen
                    q[1] = 7;          // ilen
                    q[2] = 0;          // flag: com cálculo de luz, face única
                    q[3] = (byte)(ModeFt4 | abe);
                    q[4] = uvt[r].U;
                    q[5] = uvt[r].V;
                    BinaryPrimitives.WriteUInt16LittleEndian(q[6..], tq.Cba);
                    q[8] = uvt[(r + 1) % 3].U;
                    q[9] = uvt[(r + 1) % 3].V;
                    BinaryPrimitives.WriteUInt16LittleEndian(q[10..], tq.Tsb);
                    q[12] = uvt[(r + 2) % 3].U;
                    q[13] = uvt[(r + 2) % 3].V;
                    q[16] = uvu[(pq.CantoU + 2) % 3].U;
                    q[17] = uvu[(pq.CantoU + 2) % 3].V;
                    BinaryPrimitives.WriteUInt16LittleEndian(q[20..], (ushort)t);
                    BinaryPrimitives.WriteUInt16LittleEndian(q[22..], (ushort)qx);
                    BinaryPrimitives.WriteUInt16LittleEndian(q[24..], (ushort)qa);
                    BinaryPrimitives.WriteUInt16LittleEndian(q[26..], (ushort)qb);
                    BinaryPrimitives.WriteUInt16LittleEndian(q[28..], (ushort)qy);
                    primPos += PrimFt4Size;
                }
                else
                {
                    Span<byte> p4 = obj.Slice(primPos, PrimF4Size);
                    p4[0] = 5;          // olen
                    p4[1] = 4;          // ilen
                    p4[2] = (byte)(abr << 4);
                    p4[3] = (byte)(ModeF4 | abe);
                    p4[4] = ToByte(c.X);
                    p4[5] = ToByte(c.Y);
                    p4[6] = ToByte(c.Z);
                    p4[7] = (byte)(ModeF4 | abe);
                    BinaryPrimitives.WriteUInt16LittleEndian(p4[8..], (ushort)t);
                    BinaryPrimitives.WriteUInt16LittleEndian(p4[10..], (ushort)qx);
                    BinaryPrimitives.WriteUInt16LittleEndian(p4[12..], (ushort)qa);
                    BinaryPrimitives.WriteUInt16LittleEndian(p4[14..], (ushort)qb);
                    BinaryPrimitives.WriteUInt16LittleEndian(p4[16..], (ushort)qy);
                    primPos += PrimF4Size;
                }
            }
            else if (Tex(t) is { } tx)
            {
                if (abe != 0) tx = tx with { Tsb = (ushort)((tx.Tsb & ~0x60) | (abr << 5)) };
                Span<byte> q = obj.Slice(primPos, PrimFt3Size);
                q[0] = 7;          // olen
                q[1] = 5;          // ilen
                q[2] = 0;          // flag: com cálculo de luz, face única
                q[3] = (byte)(ModeFt3 | abe);
                q[4] = tx.U0;
                q[5] = tx.V0;
                BinaryPrimitives.WriteUInt16LittleEndian(q[6..], tx.Cba);
                q[8] = tx.U1;
                q[9] = tx.V1;
                BinaryPrimitives.WriteUInt16LittleEndian(q[10..], tx.Tsb);
                q[12] = tx.U2;
                q[13] = tx.V2;
                BinaryPrimitives.WriteUInt16LittleEndian(q[16..], (ushort)t);
                BinaryPrimitives.WriteUInt16LittleEndian(q[18..], (ushort)i0);
                BinaryPrimitives.WriteUInt16LittleEndian(q[20..], (ushort)i1);
                BinaryPrimitives.WriteUInt16LittleEndian(q[22..], (ushort)i2);
                primPos += PrimFt3Size;
            }
            else
            {
                Span<byte> p = obj.Slice(primPos, PrimF3Size);
                p[0] = 4;          // olen: palavras do pacote de GPU gerado
                p[1] = 3;          // ilen: palavras de dados que seguem
                p[2] = (byte)(abr << 4); // flag: com cálculo de luz, face única; bits 4-5: o modo da mistura (DT-421)
                p[3] = (byte)(ModeF3 | abe);
                p[4] = ToByte(c.X);
                p[5] = ToByte(c.Y);
                p[6] = ToByte(c.Z);
                p[7] = (byte)(ModeF3 | abe);
                BinaryPrimitives.WriteUInt16LittleEndian(p[8..], (ushort)t);
                BinaryPrimitives.WriteUInt16LittleEndian(p[10..], (ushort)i0);
                BinaryPrimitives.WriteUInt16LittleEndian(p[12..], (ushort)i1);
                BinaryPrimitives.WriteUInt16LittleEndian(p[14..], (ushort)i2);
                primPos += PrimF3Size;
            }

            n = n.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(n);
            WriteSVector(obj.Slice(normTop + t * 8, 8), n, 4096, $"normal da face {t}");
        }

        for (int v = 0; v < nVert; v++)
        {
            Span<byte> d = obj.Slice(vertTop + v * 8, 8);
            BinaryPrimitives.WriteInt16LittleEndian(d, soldados[v].X);
            BinaryPrimitives.WriteInt16LittleEndian(d[2..], soldados[v].Y);
            BinaryPrimitives.WriteInt16LittleEndian(d[4..], soldados[v].Z);
            BinaryPrimitives.WriteInt16LittleEndian(d[6..], 0);
        }
        return tmd;
    }

    /// <summary>LC2: um par de triângulos que vira quad. <see cref="T"/> leva o quad (o menor índice); <see cref="RotT"/> é o
    /// canto de T fora da aresta comum (o v0 do quad); <see cref="CantoU"/> é o canto de U onde a aresta comum começa (o
    /// canto que sobra, o v3 do quad, é o (CantoU + 2) % 3).</summary>
    public readonly record struct ParQuad(int T, int U, int RotT, int CantoU);

    /// <summary>
    /// LC2: os pares de triângulos que viram quad, escolhidos em ordem (o 1º vizinho que serve de cada triângulo ainda
    /// livre). Servem: o vizinho pela aresta no sentido contrário (a mesma face para fora), a mesma textura (CBA e TSB) e a
    /// mesma UV nos dois cantos da aresta, ou os dois sem textura e com a mesma cor; a mesma mistura; o mesmo plano (as
    /// normais a menos de ~2 graus); e o quadrilátero convexo (os cantos da aresta de lados opostos da diagonal x–y). Assim
    /// os dois triângulos que a GPU desenha do quad são os mesmos de antes.
    /// </summary>
    public static List<ParQuad> Pares(MeshData mesh, int[] novo, IReadOnlyList<int>? grupo = null)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(novo);
        int nTri = mesh.Triangles.Count;
        var aresta = new Dictionary<(int, int), (int Tri, int Canto)>();
        for (int t = 0; t < nTri; t++)
        {
            TriangleFace f = mesh.Triangles[t];
            int[] c = [novo[f.I0], novo[f.I1], novo[f.I2]];
            for (int k = 0; k < 3; k++) aresta.TryAdd((c[k], c[(k + 1) % 3]), (t, k));
        }
        Vector3 Normal(int t)
        {
            TriangleFace f = mesh.Triangles[t];
            Vector3 n = f.Normal.LengthSquared() < 1e-12f
                ? Vector3.Cross(mesh.Positions[f.I1] - mesh.Positions[f.I0], mesh.Positions[f.I2] - mesh.Positions[f.I0])
                : f.Normal;
            return n.LengthSquared() < 1e-12f ? Vector3.Zero : Vector3.Normalize(n);
        }
        FaceTexture? Tex(int t) => t < mesh.FaceTextures.Count ? mesh.FaceTextures[t] : null;
        Vector4 Cor(int t) => t < mesh.FaceColors.Count ? mesh.FaceColors[t] : Vector4.One;
        byte Mistura(int t) => t < mesh.FaceBlend.Count ? mesh.FaceBlend[t] : (byte)0;

        var usado = new bool[nTri];
        var pares = new List<ParQuad>();
        for (int t = 0; t < nTri; t++)
        {
            if (usado[t]) continue;
            TriangleFace f = mesh.Triangles[t];
            int[] ct = [novo[f.I0], novo[f.I1], novo[f.I2]];
            int[] ot = [f.I0, f.I1, f.I2];
            Vector3 nt = Normal(t);
            if (nt == Vector3.Zero) continue;
            for (int r = 0; r < 3; r++)
            {
                int a = ct[(r + 1) % 3], b = ct[(r + 2) % 3];
                if (!aresta.TryGetValue((b, a), out var viz) || viz.Tri == t || usado[viz.Tri]) continue;
                int u = viz.Tri, ku = viz.Canto; // em U a aresta comum vai do canto ku (b) ao ku + 1 (a)
                if (grupo != null && grupo[u] != grupo[t]) continue; // outro pedaço
                if (Mistura(u) != Mistura(t)) continue;
                Vector3 nu = Normal(u);
                if (Vector3.Dot(nt, nu) < 0.9995f) continue;
                FaceTexture? ttn = Tex(t), tun = Tex(u);
                if (ttn.HasValue != tun.HasValue) continue;
                if (ttn is { } tt && tun is { } tu)
                {
                    if (tt.Cba != tu.Cba || tt.Tsb != tu.Tsb) continue;
                    (byte, byte)[] uvt = [(tt.U0, tt.V0), (tt.U1, tt.V1), (tt.U2, tt.V2)];
                    (byte, byte)[] uvu = [(tu.U0, tu.V0), (tu.U1, tu.V1), (tu.U2, tu.V2)];
                    if (uvt[(r + 1) % 3] != uvu[(ku + 1) % 3] || uvt[(r + 2) % 3] != uvu[ku]) continue;
                }
                else if (Cor(t) != Cor(u))
                {
                    continue;
                }
                TriangleFace fu = mesh.Triangles[u];
                int[] ou = [fu.I0, fu.I1, fu.I2];
                Vector3 px = mesh.Positions[ot[r]], pa = mesh.Positions[ot[(r + 1) % 3]], pb = mesh.Positions[ot[(r + 2) % 3]];
                Vector3 py = mesh.Positions[ou[(ku + 2) % 3]];
                Vector3 d = py - px;
                float sa = Vector3.Dot(Vector3.Cross(d, pa - px), nt), sb = Vector3.Dot(Vector3.Cross(d, pb - px), nt);
                if (!(sa * sb < 0)) continue; // não convexo (ou degenerado)
                usado[t] = usado[u] = true;
                pares.Add(new ParQuad(t, u, r, ku));
                break;
            }
        }
        return pares;
    }

    /// <summary>LC2: a faixa de cada grupo (o pedaço) nas primitivas do TMD com quads: o grupo, o início em bytes a partir da
    /// 1ª primitiva e o número de primitivas, na ordem dos triângulos (os grupos vêm em sequência).</summary>
    public static List<(int Grupo, uint Inicio, int Primitivas)> Faixas(MeshData mesh, IReadOnlyList<ParQuad> pares,
                                                                         IReadOnlyList<int> grupo)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(pares);
        ArgumentNullException.ThrowIfNull(grupo);
        var quad = new HashSet<int>(pares.Select(p => p.T));
        var engolido = new HashSet<int>(pares.Select(p => p.U));
        var r = new List<(int, uint, int)>();
        uint bytes = 0, inicio = 0;
        int atual = -1, n = 0;
        for (int t = 0; t < mesh.Triangles.Count; t++)
        {
            if (grupo[t] != atual)
            {
                if (atual >= 0) r.Add((atual, inicio, n));
                atual = grupo[t];
                inicio = bytes;
                n = 0;
            }
            if (engolido.Contains(t)) continue;
            bool tex = t < mesh.FaceTextures.Count && mesh.FaceTextures[t] != null;
            bool q = quad.Contains(t);
            bytes += (uint)(tex ? (q ? PrimFt4Size : PrimFt3Size) : (q ? PrimF4Size : PrimF3Size));
            n++;
        }
        if (atual >= 0) r.Add((atual, inicio, n));
        return r;
    }

    /// <summary>
    /// LC2: um bloco do fim do TMD por canto (o "AOC1" da oclusão, o "SMN1" da normal suave e o "LUZ1" da luz assada têm o
    /// mesmo formato: a marca, u32 primitivas e, por primitiva na ordem do TMD, 3 cantos × 3 bytes, até múltiplo de 4),
    /// calculado por triângulo, passado para as primitivas do TMD com quads: o quad leva os 3 cantos do triângulo T na
    /// ordem do quad (a partir do RotT) e o canto que sobra de U (4 × 3 bytes); o triângulo engolido sai; o triângulo que
    /// fica leva um 4º canto zerado (com quads, toda primitiva tem 4 cantos: 12 bytes). Sem pares, o bloco volta igual.
    /// </summary>
    public static byte[] BlocoPorPrimitiva(byte[] bloco, IReadOnlyList<ParQuad> pares, int nTri)
    {
        ArgumentNullException.ThrowIfNull(bloco);
        ArgumentNullException.ThrowIfNull(pares);
        if (pares.Count == 0) return bloco;
        if (bloco.Length < 8 || BinaryPrimitives.ReadUInt32LittleEndian(bloco.AsSpan(4)) != (uint)nTri || bloco.Length < 8 + nTri * 9)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"O bloco não é de {nTri} triângulos com 3 cantos de 3 bytes."), nameof(bloco));
        }
        var quadDe = new Dictionary<int, ParQuad>();
        var engolido = new HashSet<int>();
        foreach (ParQuad pq in pares)
        {
            quadDe[pq.T] = pq;
            engolido.Add(pq.U);
        }
        var saida = new List<byte>(bloco.Length + pares.Count * 3);
        saida.AddRange(bloco.AsSpan(0, 4).ToArray());
        saida.AddRange(new byte[4]);
        ReadOnlySpan<byte> Canto(int t, int j) => bloco.AsSpan(8 + (t * 3 + j) * 3, 3);
        int nPrim = 0;
        for (int t = 0; t < nTri; t++)
        {
            if (engolido.Contains(t)) continue;
            nPrim++;
            if (quadDe.TryGetValue(t, out ParQuad pq))
            {
                for (int j = 0; j < 3; j++) saida.AddRange(Canto(t, (pq.RotT + j) % 3).ToArray());
                saida.AddRange(Canto(pq.U, (pq.CantoU + 2) % 3).ToArray());
            }
            else
            {
                for (int j = 0; j < 3; j++) saida.AddRange(Canto(t, j).ToArray());
                saida.AddRange(new byte[3]); // 4 cantos em toda primitiva: o PS1 acha a primitiva i em 12·i
            }
        }
        while (saida.Count % 4 != 0) saida.Add(0);
        byte[] r = [.. saida];
        BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(4), (uint)nPrim);
        return r;
    }

    /// <summary>
    /// As posições em unidades (int16, a mesma conta do <see cref="WriteSVector"/>) sem repetição, na ordem em que aparecem
    /// nos triângulos, e o novo índice de cada vértice da malha. Os vértices que nenhum triângulo usa ficam de fora.
    /// </summary>
    public static (List<(short X, short Y, short Z)> Posicoes, int[] Novo) Soldar(MeshData mesh, int unitsPerMeter)
    {
        var lista = new List<(short, short, short)>();
        var indice = new Dictionary<(short, short, short), int>();
        int[] novo = new int[mesh.Positions.Count];
        Array.Fill(novo, -1);
        for (int t = 0; t < mesh.Triangles.Count; t++)
        {
            TriangleFace f = mesh.Triangles[t];
            foreach (int i in (ReadOnlySpan<int>)[f.I0, f.I1, f.I2])
            {
                CheckIndex(i, mesh.Positions.Count, t);
                if (novo[i] >= 0) continue;
                var k = Unidades(mesh.Positions[i], unitsPerMeter, $"vértice {i}");
                if (!indice.TryGetValue(k, out int j))
                {
                    j = lista.Count;
                    indice[k] = j;
                    lista.Add(k);
                }
                novo[i] = j;
            }
        }
        return (lista, novo);
    }

    private static (short, short, short) Unidades(Vector3 v, int scale, string what)
    {
        Span<int> comps = [(int)MathF.Round(v.X * scale), (int)MathF.Round(v.Y * scale), (int)MathF.Round(v.Z * scale)];
        for (int i = 0; i < 3; i++)
        {
            if (comps[i] < short.MinValue || comps[i] > short.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(v), string.Create(CultureInfo.InvariantCulture,
                    $"{what}: componente {comps[i]} não cabe em int16 (escala {scale}). Reduza a escala ou o modelo."));
            }
        }
        return ((short)comps[0], (short)comps[1], (short)comps[2]);
    }

    private static void CheckIndex(int index, int count, int tri)
    {
        if (index < 0 || index >= count)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"Triângulo {tri}: índice de vértice {index} fora de 0..{count - 1}."));
        }
    }

    private static byte ToByte(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);

    private static void WriteSVector(Span<byte> dst, Vector3 v, int scale, string what)
    {
        Span<int> comps = [(int)MathF.Round(v.X * scale), (int)MathF.Round(v.Y * scale), (int)MathF.Round(v.Z * scale)];
        for (int i = 0; i < 3; i++)
        {
            if (comps[i] < short.MinValue || comps[i] > short.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(v), string.Create(CultureInfo.InvariantCulture,
                    $"{what}: componente {comps[i]} não cabe em int16 (escala {scale}). Reduza a escala ou o modelo."));
            }
            BinaryPrimitives.WriteInt16LittleEndian(dst[(i * 2)..], (short)comps[i]);
        }
        BinaryPrimitives.WriteInt16LittleEndian(dst[6..], 0);
    }
}
