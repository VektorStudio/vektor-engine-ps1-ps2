using System.Buffers.Binary;
using System.Numerics;
using Ps1Engine.Core.Assets.Compilers;
using Ps1Engine.Core.Assets.Model;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// LC2 (12/11/2026, o laço do cenário): o TmdWriter junta dois triângulos vizinhos no mesmo plano num quad (FT4 0x2C, F4
/// 0x28, o layout da página do formato TMD do Net Yaroze Europe). A ordem em Z da GPU (v0, v1, v2, v3) desenha (v0, v1,
/// v2) e (v1, v2, v3): os mesmos dois triângulos de antes, com as mesmas UVs.
/// </summary>
public class TmdQuadTests
{
    private const int Prim = 12 + 28; // o cabeçalho e a tabela de objetos: a 1ª primitiva

    /// <summary>Um quadrado no plano XY (a normal +Z) em dois triângulos: t0 = (0, 1, 2) e t1 = (0, 2, 3).</summary>
    private static MeshData Quadrado(bool textura, bool uvCasa = true, float z3 = 0f, Vector4? cor1 = null)
    {
        var md = new MeshData();
        md.Positions.AddRange([new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, z3)]);
        md.Triangles.Add(new TriangleFace(0, 1, 2, 0, Vector3.UnitZ));
        md.Triangles.Add(new TriangleFace(0, 2, 3, 0, Vector3.Zero));
        md.FaceColors.AddRange([Vector4.One, cor1 ?? Vector4.One]);
        if (textura)
        {
            md.FaceTextures.Add(new FaceTexture(0, 0, 10, 0, 10, 10, 0x7800, 0x0005));
            md.FaceTextures.Add(new FaceTexture(0, 0, uvCasa ? (byte)10 : (byte)12, 10, 0, 10, 0x7800, 0x0005));
        }
        return md;
    }

    private static byte[] Tmd(MeshData md, bool quads) =>
        TmdWriter.Compile(new IntermediateModel { ModelId = "Q", VisualMesh = md }, 1024, quads);

    private static int Primitivas(byte[] tmd) => (int)BinaryPrimitives.ReadUInt32LittleEndian(tmd.AsSpan(12 + 20));

    [Fact]
    public void SemAOpcaoNadaMuda()
    {
        Assert.Equal(2, Primitivas(Tmd(Quadrado(true), false)));
        Assert.Equal(2, Primitivas(Tmd(Quadrado(false), false)));
    }

    [Fact]
    public void OQuadComTexturaTemOLayoutDaSonyEOsMesmosTriangulos()
    {
        byte[] t = Tmd(Quadrado(true), true);
        Assert.Equal(1, Primitivas(t));
        Assert.Equal(new byte[] { 9, 7, 0, 0x2C }, t[Prim..(Prim + 4)]);
        // v0 = o canto 1 de t0 (fora da aresta comum 2-0), v1 = 2, v2 = 0, v3 = o canto 3 de t1
        Assert.Equal((10, 0), (t[Prim + 4], t[Prim + 5]));
        Assert.Equal(0x7800, BinaryPrimitives.ReadUInt16LittleEndian(t.AsSpan(Prim + 6)));
        Assert.Equal((10, 10), (t[Prim + 8], t[Prim + 9]));
        Assert.Equal(0x0005, BinaryPrimitives.ReadUInt16LittleEndian(t.AsSpan(Prim + 10)));
        Assert.Equal((0, 0), (t[Prim + 12], t[Prim + 13]));
        Assert.Equal((0, 10), (t[Prim + 16], t[Prim + 17]));
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(t.AsSpan(Prim + 20))); // a normal da face 0
        ushort[] v = [.. Enumerable.Range(0, 4).Select(i => BinaryPrimitives.ReadUInt16LittleEndian(t.AsSpan(Prim + 22 + i * 2)))];
        Assert.Equal(new ushort[] { 1, 2, 0, 3 }, v);
    }

    [Fact]
    public void OQuadLisoTemOLayoutDaSony()
    {
        byte[] t = Tmd(Quadrado(false), true);
        Assert.Equal(1, Primitivas(t));
        Assert.Equal(new byte[] { 5, 4, 0, 0x28 }, t[Prim..(Prim + 4)]);
        Assert.Equal(0x28, t[Prim + 7]);
        ushort[] v = [.. Enumerable.Range(0, 4).Select(i => BinaryPrimitives.ReadUInt16LittleEndian(t.AsSpan(Prim + 10 + i * 2)))];
        Assert.Equal(new ushort[] { 1, 2, 0, 3 }, v);
    }

    private static byte[] Bloco2()
    {
        byte[] bloco = new byte[8 + 2 * 9 + 2];
        "TEST"u8.CopyTo(bloco);
        BinaryPrimitives.WriteUInt32LittleEndian(bloco.AsSpan(4), 2);
        for (int t = 0; t < 2; t++)
            for (int j = 0; j < 3; j++)
                bloco.AsSpan(8 + (t * 3 + j) * 3, 3).Fill((byte)(10 * t + j));
        return bloco;
    }

    [Fact]
    public void OBlocoPorCantoSegueOQuad()
    {
        // o bloco de 2 triângulos (a marca "TEST", 2 primitivas, 3 cantos × R, G, B): o valor de cada canto = 10·t + j
        MeshData md = Quadrado(true);
        var (_, novo) = TmdWriter.Soldar(md, 1024);
        List<TmdWriter.ParQuad> pares = TmdWriter.Pares(md, novo);
        Assert.Single(pares);
        byte[] bloco = Bloco2();
        byte[] q = TmdWriter.BlocoPorPrimitiva(bloco, pares, 2);
        Assert.Equal(1u, BinaryPrimitives.ReadUInt32LittleEndian(q.AsSpan(4)));
        // o quad (1, 2, 0, 3): os cantos 1, 2 e 0 de t0 e o canto 2 de t1
        Assert.Equal(new byte[] { 1, 2, 0, 12 }, new[] { q[8], q[11], q[14], q[17] });
        Assert.Equal(8 + 12, q.Length); // 1 primitiva × 4 cantos × 3 bytes
        // sem par (cada triângulo num pedaço) mas com outro par no modelo: o triângulo leva 4 cantos, o último zerado
        byte[] dois = TmdWriter.BlocoPorPrimitiva(Bloco2(), [new TmdWriter.ParQuad(5, 6, 0, 0)], 2);
        Assert.Equal(8 + 2 * 12, dois.Length);
        Assert.Equal(new byte[] { 0, 1, 2, 0, 10, 11, 12, 0 }, new[] { dois[8], dois[11], dois[14], dois[17], dois[20], dois[23], dois[26], dois[29] });
        // sem pares, o bloco volta igual
        Assert.Same(bloco, TmdWriter.BlocoPorPrimitiva(bloco, [], 2));
    }

    [Fact]
    public void SoJuntaDentroDoMesmoPedacoEAsFaixasSeguemOQuad()
    {
        MeshData md = Quadrado(true);
        var (_, novo) = TmdWriter.Soldar(md, 1024);
        // cada triângulo num pedaço: nenhum quad, e o TMD continua com 2 primitivas
        Assert.Empty(TmdWriter.Pares(md, novo, [0, 1]));
        Assert.Equal(2, Primitivas(TmdWriter.Compile(new IntermediateModel { ModelId = "Q", VisualMesh = md }, 1024, true, [0, 1])));
        Assert.Equal([(0, 0u, 1), (1, 24u, 1)], TmdWriter.Faixas(md, [], [0, 1]));
        // os dois no mesmo pedaço: 1 quad FT4 de 32 bytes
        List<TmdWriter.ParQuad> pares = TmdWriter.Pares(md, novo, [7, 7]);
        Assert.Equal([(7, 0u, 1)], TmdWriter.Faixas(md, pares, [7, 7]));
    }

    [Fact]
    public void OQueMudariaAImagemNaoViraQuad()
    {
        Assert.Equal(2, Primitivas(Tmd(Quadrado(true, uvCasa: false), true)));      // a UV da aresta comum não bate
        Assert.Equal(2, Primitivas(Tmd(Quadrado(true, z3: 0.5f), true)));          // fora do plano
        Assert.Equal(2, Primitivas(Tmd(Quadrado(false, cor1: new Vector4(1, 0, 0, 1)), true))); // cores diferentes
    }
}
