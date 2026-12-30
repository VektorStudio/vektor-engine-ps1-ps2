using System.Numerics;
using System.Text;
using Ps1Engine.Core.Assets.Compilers;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Leitura de modelos 3D para o viewport. Os arquivos em Data/Modelos foram exportados pelo Blender 5.0.1
/// (cubo de 0,5 m em x=1, y=-2 (frente), z=3 (cima), material vermelho; Suzanne; cena com dois objetos; cena com
/// hierarquia, rotação e escala em GLB e em FBX com três configurações de eixo/unidade).
/// </summary>
public class ModelLoaderTests
{
    private static string Data(string name) => Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "tests", "Ps1Engine.Tests", "Data", "Modelos", name);

    private static Vector3 Center(SceneMesh m)
    {
        var (min, max) = m.Bounds();
        return (min + max) / 2;
    }

    [Theory]
    [InlineData("eixos_blender.obj")]
    [InlineData("eixos_blender.glb")]
    [InlineData("eixos_blender.ply")]
    public void BlenderAxesBecomePs1Axes(string file)
    {
        // Blender (Z para cima, frente = -Y): (1, -2, 3) -> PS1 (Y para baixo, Z afastando da câmera): (1, -3, -2)
        LoadedModel m = ModelLoader.Load(Data(file));
        Vector3 c = Center(m.Meshes.Single());
        Assert.Equal(1f, c.X, 3);
        Assert.Equal(-3f, c.Y, 3);
        Assert.Equal(-2f, c.Z, 3);
        Assert.Equal(12, m.TriangleCount);
    }

    [Theory]
    [InlineData("eixos_blender.obj")]
    [InlineData("eixos_blender.glb")]
    [InlineData("eixos_blender.ply")]
    public void FacesKeepPointingOutwards(string file)
    {
        // a conversão de eixos é uma rotação (não espelha): a normal pela ordem dos vértices continua para fora
        SceneMesh mesh = ModelLoader.Load(Data(file)).Meshes.Single();
        Vector3 c = Center(mesh);
        foreach (MeshTriangle t in mesh.Triangles)
        {
            Vector3 a = mesh.Positions[t.I0], b = mesh.Positions[t.I1], d = mesh.Positions[t.I2];
            Vector3 n = Vector3.Cross(b - a, d - a);
            Assert.True(Vector3.Dot(n, (a + b + d) / 3 - c) > 0, $"{file}: face voltada para dentro");
        }
    }

    [Theory]
    [InlineData("eixos_blender.obj")]
    [InlineData("eixos_blender.glb")]
    public void MaterialColorIsRead(string file)
    {
        MeshTriangle t = ModelLoader.Load(Data(file)).Meshes.Single().Triangles[0];
        Assert.Equal((255, 0, 0), (t.R, t.G, t.B));
    }

    [Fact]
    public void ObjObjectsBecomeSeparateMeshes()
    {
        LoadedModel m = ModelLoader.Load(Data("blender_dois_objetos.obj"));
        Assert.Equal(2, m.Meshes.Count);
        Assert.Equal(136, m.TriangleCount);
        Assert.All(m.Meshes, x => Assert.False(string.IsNullOrWhiteSpace(x.Name)));
    }

    [Fact]
    public void SuzanneGlbHasAllTriangles()
    {
        LoadedModel m = ModelLoader.Load(Data("blender_suzanne.glb"));
        Assert.Equal(968, m.TriangleCount);
    }

    [Fact]
    public void PlyAsciiAndBigEndianAreRead()
    {
        string dir = Directory.CreateTempSubdirectory("ply_").FullName;
        try
        {
            string ascii = Path.Combine(dir, "a.ply");
            File.WriteAllText(ascii, "ply\nformat ascii 1.0\nelement vertex 4\nproperty float x\nproperty float y\nproperty float z\n" +
                "property uchar red\nproperty uchar green\nproperty uchar blue\nelement face 1\nproperty list uchar int vertex_indices\nend_header\n" +
                "0 0 0 10 20 30\n1 0 0 10 20 30\n1 1 0 10 20 30\n0 1 0 10 20 30\n4 0 1 2 3\n");
            LoadedModel a = ModelLoader.Load(ascii, SourceUpAxis.Y);
            Assert.Equal(2, a.TriangleCount); // quadrado em leque
            Assert.Equal((10, 20, 30), (a.Meshes[0].Triangles[0].R, a.Meshes[0].Triangles[0].G, a.Meshes[0].Triangles[0].B));

            var ms = new MemoryStream();
            ms.Write(Encoding.ASCII.GetBytes("ply\nformat binary_big_endian 1.0\nelement vertex 3\nproperty float x\nproperty float y\nproperty float z\n" +
                "element face 1\nproperty list uchar uint vertex_indices\nend_header\n"));
            foreach (float v in new[] { 0f, 0f, 0f, 2f, 0f, 0f, 0f, 3f, 0f })
            {
                byte[] b = BitConverter.GetBytes(v);
                Array.Reverse(b);
                ms.Write(b);
            }
            ms.WriteByte(3);
            foreach (uint i in new uint[] { 0, 1, 2 })
            {
                byte[] b = BitConverter.GetBytes(i);
                Array.Reverse(b);
                ms.Write(b);
            }
            string big = Path.Combine(dir, "b.ply");
            File.WriteAllBytes(big, ms.ToArray());
            LoadedModel b2 = ModelLoader.Load(big, SourceUpAxis.Y);
            Assert.Equal(new Vector3(2, 0, 0), b2.Meshes[0].Positions[1]);
            Assert.Equal(new Vector3(0, -3, 0), b2.Meshes[0].Positions[2]); // Y para cima vira Y para baixo
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Theory]
    [InlineData("hierarquia_blender.fbx", 1f)]        // padrão do exportador do Blender (Y cima, -Z frente)
    [InlineData("hierarquia_blender_zcima.fbx", 1f)]  // eixos do próprio Blender (Z cima, Y frente)
    [InlineData("hierarquia_blender_escala2.fbx", 2f)] // escala global 2 gravada como unidade do FBX
    public void FbxMatchesTheGlbOfTheSameBlenderScene(string file, float scale)
    {
        // pai girado 30°; filho girado (20°, 40°, 60°), escala (1, 2, 0,5) e deslocado; material verde
        var glb = ModelLoader.Load(Data("hierarquia_blender.glb")).Meshes.Single().Positions.Distinct().ToList();
        SceneMesh fbx = ModelLoader.Load(Data(file)).Meshes.Single();
        Assert.Equal(8, fbx.Positions.Count);
        foreach (Vector3 p in fbx.Positions)
        {
            float best = glb.Min(g => Vector3.Distance(g * scale, p));
            Assert.True(best < 1e-3f, $"{file}: vértice {p} não existe no glTF (mais perto: {best} m)");
        }
        Assert.All(fbx.Triangles, t => Assert.Equal((0, 255, 0), (t.R, t.G, t.B)));
    }

    [Fact]
    public void SuzanneFbxHasAllTriangles()
    {
        LoadedModel m = ModelLoader.Load(Data("blender_suzanne.fbx"));
        Assert.Equal(968, m.TriangleCount);
        Assert.StartsWith("FBX 7.", m.Format, StringComparison.Ordinal);
    }

    [Fact]
    public void AsciiFbxExplainsHowToExport()
    {
        string dir = Directory.CreateTempSubdirectory("fbx_").FullName;
        try
        {
            string f = Path.Combine(dir, "x.fbx");
            File.WriteAllText(f, "; FBX 6.1.0 project file\nFBXHeaderExtension:  {\n}");
            var ex = Assert.Throws<NotSupportedException>(() => ModelLoader.Load(f));
            Assert.Contains("binário", ex.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void BigModelGetsASuggestedScaleThatFitsTheTmd()
    {
        var mesh = new SceneMesh();
        mesh.Positions.AddRange([new Vector3(-40, 0, 0), new Vector3(40, 0, 0), new Vector3(0, 40, 0)]);
        mesh.Triangles.Add(new MeshTriangle(0, 1, 2, 1, 2, 3));
        ModelReport r = ModelReport.Analyze([mesh]);
        Assert.False(r.FitsInt16);
        Assert.NotEmpty(r.Problems);
        Assert.Throws<ArgumentOutOfRangeException>(() => MeshImporter.FromScene([mesh], "x"));
        byte[] tmd = MeshImporter.FromScene([mesh], "x", 1024, r.SuggestedScale);
        var parsed = TmdMesh.Parse(tmd);
        Assert.InRange(parsed.Vertices[1].X, 32000, 32767);
        Assert.Equal((1, 2, 3), (parsed.Triangles[0].R, parsed.Triangles[0].G, parsed.Triangles[0].B)); // cor da face no TMD
    }

    [Fact]
    public void ConvertedTmdKeepsTheUpDirection()
    {
        byte[] tmd = MeshImporter.ToTmd(Data("eixos_blender.obj"));
        var parsed = TmdMesh.Parse(tmd);
        Assert.All(parsed.Vertices, v => Assert.True(v.Y < 0, "acima do chão no PS1 é Y negativo"));
        Assert.Equal((255, 0, 0), (parsed.Triangles[0].R, parsed.Triangles[0].G, parsed.Triangles[0].B));
    }
}
