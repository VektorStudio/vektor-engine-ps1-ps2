using System.Buffers.Binary;
using System.Numerics;
using Ps1Engine.Core.Assets.Compilers;
using Ps1Engine.Core.Assets.Model;
using Xunit;

namespace Ps1Engine.Tests;

public class TmdWriterTests
{
    internal const string CubeObj = """
        # cubo de 1 m centrado na origem
        v -0.5 -0.5 -0.5
        v  0.5 -0.5 -0.5
        v  0.5  0.5 -0.5
        v -0.5  0.5 -0.5
        v -0.5 -0.5  0.5
        v  0.5 -0.5  0.5
        v  0.5  0.5  0.5
        v -0.5  0.5  0.5
        f 1 2 3 4
        f 6 5 8 7
        f 5 1 4 8
        f 2 6 7 3
        f 4 3 7 8
        f 5 6 2 1
        """;

    /// <summary>Validador estrutural independente (mesma regra do tools/verify/verify.py check_tmd).</summary>
    internal static List<string> Validate(byte[] d)
    {
        var p = new List<string>();
        if (d.Length < 12 || BinaryPrimitives.ReadUInt32LittleEndian(d) != 0x41) { p.Add("magic"); return p; }
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(4));
        uint nobj = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(8));
        for (int o = 0; o < nobj; o++)
        {
            var e = d.AsSpan(12 + o * 28);
            int rel = (flags & 1) != 0 ? 0 : 12;
            uint vt = BinaryPrimitives.ReadUInt32LittleEndian(e), nv = BinaryPrimitives.ReadUInt32LittleEndian(e[4..]);
            uint nt = BinaryPrimitives.ReadUInt32LittleEndian(e[8..]), nn = BinaryPrimitives.ReadUInt32LittleEndian(e[12..]);
            uint pt = BinaryPrimitives.ReadUInt32LittleEndian(e[16..]), np = BinaryPrimitives.ReadUInt32LittleEndian(e[20..]);
            if (rel + vt + nv * 8 > d.Length) p.Add("vértices além do fim");
            if (rel + nt + nn * 8 > d.Length) p.Add("normais além do fim");
            long pos = rel + pt;
            for (int i = 0; i < np; i++)
            {
                if (pos + 4 > d.Length) { p.Add($"primitiva {i} além do fim"); break; }
                pos += 4 + d[(int)pos + 1] * 4;
                if (pos > d.Length) { p.Add($"primitiva {i} termina além do fim"); break; }
            }
        }
        return p;
    }

    [Fact]
    public void CubeFromObjProducesValidTmdWithExpectedCounts()
    {
        IntermediateModel model = ObjReader.Parse(CubeObj.Split('\n'), "cube");
        byte[] tmd = TmdWriter.Compile(model);

        Assert.Empty(Validate(tmd));
        Assert.Equal(8u, BinaryPrimitives.ReadUInt32LittleEndian(tmd.AsSpan(12 + 4)));   // n_vert
        Assert.Equal(12u, BinaryPrimitives.ReadUInt32LittleEndian(tmd.AsSpan(12 + 20)));  // n_primitive (6 quads em leque)
        Assert.Equal(12 + 28 + 12 * 16 + 8 * 8 + 12 * 8, tmd.Length);

        // primeiro vértice (-0.5 m * 1024) = -512
        uint vertTop = BinaryPrimitives.ReadUInt32LittleEndian(tmd.AsSpan(12));
        Assert.Equal(-512, BinaryPrimitives.ReadInt16LittleEndian(tmd.AsSpan(12 + (int)vertTop)));
        // primeira primitiva: olen 4, ilen 3, mode 0x20
        Assert.Equal(new byte[] { 4, 3, 0, 0x20 }, tmd[(12 + 28)..(12 + 28 + 4)]);
    }

    [Fact]
    public void FaceNormalsAreUnitQ12()
    {
        byte[] tmd = TmdWriter.Compile(ObjReader.Parse(CubeObj.Split('\n'), "cube"));
        uint normTop = BinaryPrimitives.ReadUInt32LittleEndian(tmd.AsSpan(12 + 8));
        for (int i = 0; i < 12; i++)
        {
            var n = tmd.AsSpan(12 + (int)normTop + i * 8);
            int x = BinaryPrimitives.ReadInt16LittleEndian(n), y = BinaryPrimitives.ReadInt16LittleEndian(n[2..]), z = BinaryPrimitives.ReadInt16LittleEndian(n[4..]);
            Assert.Equal(4096, Math.Abs(x) + Math.Abs(y) + Math.Abs(z)); // eixo-alinhadas no cubo
        }
    }

    [Fact]
    public void OverflowingCoordinatesAreRejected()
    {
        IntermediateModel model = ObjReader.Parse(CubeObj.Split('\n'), "cube");
        Assert.Throws<ArgumentOutOfRangeException>(() => TmdWriter.Compile(model, unitsPerMeter: 100000));
    }

    [Fact]
    public void ObjWithBadIndexReportsLine()
    {
        var ex = Assert.Throws<FormatException>(() => ObjReader.Parse(["v 0 0 0", "v 1 0 0", "f 1 2 9"], "x"));
        Assert.Contains("linha 3", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BrokenRoomTmdFromAuditFailsValidator()
    {
        // ROOM.TMD arquivado: 40 bytes com cabeçalho anunciando 8 vértices e nenhum dado.
        byte[] broken = new byte[40];
        BinaryPrimitives.WriteUInt32LittleEndian(broken, 0x41);
        BinaryPrimitives.WriteUInt32LittleEndian(broken.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(broken.AsSpan(12), 28);
        BinaryPrimitives.WriteUInt32LittleEndian(broken.AsSpan(16), 8);
        Assert.NotEmpty(Validate(broken));
    }
}
