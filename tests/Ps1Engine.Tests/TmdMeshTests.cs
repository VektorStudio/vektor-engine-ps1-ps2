using System.Buffers.Binary;
using Ps1Engine.Core.Assets.Compilers;
using Ps1Engine.Core.Assets.Model;
using Xunit;

namespace Ps1Engine.Tests;

public class TmdMeshTests
{
    [Fact]
    public void ReadsGeometryWrittenByTmdWriter()
    {
        byte[] tmd = TmdWriter.Compile(ObjReader.Parse(TmdWriterTests.CubeObj.Split('\n'), "cube"));
        TmdMesh mesh = TmdMesh.Parse(tmd);
        Assert.Equal(8, mesh.Vertices.Count);
        Assert.Equal(12, mesh.Triangles.Count);
        Assert.Equal(0, mesh.SkippedPrimitives);
        Assert.Equal((short)-512, mesh.Vertices[0].X); // -0,5 m * 1024
        Assert.All(mesh.Triangles, t => Assert.True(t.I0 < 8 && t.I1 < 8 && t.I2 < 8));
    }

    [Fact]
    public void QuadPrimitiveBecomesTwoTriangles()
    {
        // TMD mínimo com 4 vértices e 1 primitiva F4 com luz (olen 5, ilen 4, modo 0x28)
        byte[] t = new byte[12 + 28 + 20 + 32 + 8];
        BinaryPrimitives.WriteUInt32LittleEndian(t, 0x41);
        BinaryPrimitives.WriteUInt32LittleEndian(t.AsSpan(8), 1);
        Span<byte> o = t.AsSpan(12);
        BinaryPrimitives.WriteUInt32LittleEndian(o, 28 + 20);        // vert_top
        BinaryPrimitives.WriteUInt32LittleEndian(o[4..], 4);         // n_vert
        BinaryPrimitives.WriteUInt32LittleEndian(o[8..], 28 + 20 + 32); // normal_top
        BinaryPrimitives.WriteUInt32LittleEndian(o[12..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(o[16..], 28);       // primitive_top
        BinaryPrimitives.WriteUInt32LittleEndian(o[20..], 1);
        Span<byte> p = o[28..];
        p[0] = 5; p[1] = 4; p[2] = 0; p[3] = 0x28;
        p[4] = 200; p[5] = 100; p[6] = 50; p[7] = 0x28;
        BinaryPrimitives.WriteUInt16LittleEndian(p[10..], 0);
        BinaryPrimitives.WriteUInt16LittleEndian(p[12..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(p[14..], 2);
        BinaryPrimitives.WriteUInt16LittleEndian(p[16..], 3);
        TmdMesh mesh = TmdMesh.Parse(t);
        Assert.Equal(2, mesh.Triangles.Count);
        Assert.Equal((byte)200, mesh.Triangles[0].R);
    }
}
