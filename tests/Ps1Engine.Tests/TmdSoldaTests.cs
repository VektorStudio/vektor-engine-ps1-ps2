using System.Buffers.Binary;
using System.Numerics;
using Ps1Engine.Core.Assets.Compilers;
using Ps1Engine.Core.Assets.Model;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A solda dos vértices no TMD (10/11/2026): dois triângulos de um quadrado, com 3 vértices cada (6 na malha), saem com os
/// 4 cantos do quadrado; os triângulos apontam para os mesmos cantos e as faces (a normal, a cor) não mudam.
/// </summary>
public class TmdSoldaTests
{
    [Fact]
    public void SharedCornersBecomeOneVertex()
    {
        var md = new MeshData();
        Vector3[] q = [new(0, 0, 0), new(1, 0, 0), new(1, 0, 1), new(0, 0, 1)];
        foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) md.Positions.Add(q[i]);
        md.Triangles.Add(new TriangleFace(0, 1, 2, 0, Vector3.UnitY));
        md.Triangles.Add(new TriangleFace(3, 4, 5, 0, Vector3.UnitY));
        md.FaceColors.Add(new Vector4(1, 0, 0, 1));
        md.FaceColors.Add(new Vector4(0, 1, 0, 1));

        byte[] tmd = TmdWriter.Compile(new IntermediateModel { ModelId = "q", VisualMesh = md });
        ReadOnlySpan<byte> obj = tmd.AsSpan(12);
        Assert.Equal(4u, BinaryPrimitives.ReadUInt32LittleEndian(obj[4..]));  // n_vert
        Assert.Equal(2u, BinaryPrimitives.ReadUInt32LittleEndian(obj[20..])); // n_primitive
        int prim = (int)BinaryPrimitives.ReadUInt32LittleEndian(obj[16..]);
        // F3: a cor em +4, os índices em +10, +12, +14 (16 bytes cada)
        ushort[] a = [BinaryPrimitives.ReadUInt16LittleEndian(obj[(prim + 10)..]), BinaryPrimitives.ReadUInt16LittleEndian(obj[(prim + 12)..]),
                      BinaryPrimitives.ReadUInt16LittleEndian(obj[(prim + 14)..])];
        ushort[] b = [BinaryPrimitives.ReadUInt16LittleEndian(obj[(prim + 26)..]), BinaryPrimitives.ReadUInt16LittleEndian(obj[(prim + 28)..]),
                      BinaryPrimitives.ReadUInt16LittleEndian(obj[(prim + 30)..])];
        Assert.Equal(new ushort[] { 0, 1, 2 }, a);
        Assert.Equal(new ushort[] { 0, 2, 3 }, b);
        Assert.Equal(255, obj[prim + 4]);      // a 1ª face vermelha
        Assert.Equal(255, obj[prim + 16 + 5]); // a 2ª verde
        // o 4º vértice é o canto (0, 0, 1) em unidades
        int vt = (int)BinaryPrimitives.ReadUInt32LittleEndian(obj);
        Assert.Equal(1024, BinaryPrimitives.ReadInt16LittleEndian(obj[(vt + 3 * 8 + 4)..]));
    }
}
