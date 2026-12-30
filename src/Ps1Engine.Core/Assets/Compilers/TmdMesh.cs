using System.Buffers.Binary;

namespace Ps1Engine.Core.Assets.Compilers;

/// <summary>Triângulo lido de um TMD (índices de vértice e cor RGB da primitiva).</summary>
public readonly record struct TmdTriangle(int I0, int I1, int I2, byte R, byte G, byte B);

/// <summary>
/// Geometria de um TMD para pré-visualização (DT-09). Lê os vértices do primeiro objeto e as primitivas
/// flat F3 (modo 0x20, ilen 3) e F4 (modo 0x28, ilen 4), que são as geradas pelo <see cref="TmdWriter"/> e
/// as mais comuns. Primitivas de outros modos são contadas em <see cref="SkippedPrimitives"/>.
/// </summary>
public sealed class TmdMesh
{
    public List<(short X, short Y, short Z)> Vertices { get; } = [];
    public List<TmdTriangle> Triangles { get; } = [];
    public int SkippedPrimitives { get; private set; }

    /// <summary>Triângulos com textura lidos (aparecem em cinza no viewport; a textura fica no jogo).</summary>
    public int TexturedTriangles { get; private set; }

    public static TmdMesh Parse(ReadOnlySpan<byte> tmd)
    {
        TmdInfo.Read(tmd); // valida a estrutura (lança se inválido)
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(tmd[4..]);
        int rel = (flags & 1) != 0 ? 0 : 12;
        ReadOnlySpan<byte> obj = tmd[12..];
        int vertTop = (int)BinaryPrimitives.ReadUInt32LittleEndian(obj) + rel;
        int nVert = (int)BinaryPrimitives.ReadUInt32LittleEndian(obj[4..]);
        int primTop = (int)BinaryPrimitives.ReadUInt32LittleEndian(obj[16..]) + rel;
        int nPrim = (int)BinaryPrimitives.ReadUInt32LittleEndian(obj[20..]);

        var mesh = new TmdMesh();
        for (int v = 0; v < nVert; v++)
        {
            ReadOnlySpan<byte> sv = tmd[(vertTop + v * 8)..];
            mesh.Vertices.Add((BinaryPrimitives.ReadInt16LittleEndian(sv), BinaryPrimitives.ReadInt16LittleEndian(sv[2..]),
                BinaryPrimitives.ReadInt16LittleEndian(sv[4..])));
        }

        int pos = primTop;
        for (int p = 0; p < nPrim; p++)
        {
            int ilen = tmd[pos + 1];
            byte mode = tmd[pos + 3];
            ReadOnlySpan<byte> d = tmd[(pos + 4)..];
            int code = mode & 0xFC; // ignora os bits de transparência/brilho
            if (code == 0x20 && ilen >= 3)
            {
                AddTri(mesh, d[0], d[1], d[2], Idx(d, 6), Idx(d, 8), Idx(d, 10), nVert);
            }
            else if (code == 0x24 && ilen >= 5)
            {
                // triângulo plano com textura (Filefrmt): U0 V0 CBA | U1 V1 TSB | U2 V2 0 | NORM0 VERT0 | VERT1 VERT2
                AddTri(mesh, 128, 128, 128, Idx(d, 14), Idx(d, 16), Idx(d, 18), nVert);
                mesh.TexturedTriangles++;
            }
            else if (code == 0x28 && ilen >= 4)
            {
                int v0 = Idx(d, 6), v1 = Idx(d, 8), v2 = Idx(d, 10), v3 = Idx(d, 12);
                AddTri(mesh, d[0], d[1], d[2], v0, v1, v2, nVert);
                AddTri(mesh, d[0], d[1], d[2], v1, v3, v2, nVert);
            }
            else
            {
                mesh.SkippedPrimitives++;
            }
            pos += 4 + ilen * 4;
        }
        return mesh;
    }

    private static int Idx(ReadOnlySpan<byte> d, int off) => BinaryPrimitives.ReadUInt16LittleEndian(d[off..]);

    private static void AddTri(TmdMesh m, byte r, byte g, byte b, int i0, int i1, int i2, int nVert)
    {
        if (i0 < nVert && i1 < nVert && i2 < nVert)
        {
            m.Triangles.Add(new TmdTriangle(i0, i1, i2, r, g, b));
        }
        else
        {
            m.SkippedPrimitives++;
        }
    }
}
