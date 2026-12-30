using Ps1Engine.Core.Assets.Compilers;
using Xunit;

namespace Ps1Engine.Tests;

public class MeshImporterTests
{
    [Fact]
    public void ObjIsConvertedIntoProjectWithRealCounts()
    {
        string dir = Directory.CreateTempSubdirectory("ps1mesh_").FullName;
        try
        {
            string obj = Path.Combine(dir, "Cubo Padrão.obj");
            File.WriteAllText(obj, TmdWriterTests.CubeObj);
            var (path, info) = MeshImporter.ImportIntoProject(obj, Path.Combine(dir, "proj"));
            Assert.Equal("cubo_pad.tmd", Path.GetFileName(path));
            Assert.Equal(8, info.Vertices);
            Assert.Equal(12, info.Primitives);
            Assert.Empty(TmdWriterTests.Validate(File.ReadAllBytes(path)));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void HeaderOnlyTmdIsRejected()
    {
        string dir = Directory.CreateTempSubdirectory("ps1mesh_").FullName;
        try
        {
            // exatamente o que o antigo "Compilar para TMD" do Studio gravava (DT-01)
            byte[] fake = new byte[32];
            fake[0] = 0x41;
            fake[8] = 1;
            fake[12] = 16;
            string tmd = Path.Combine(dir, "fake.tmd");
            File.WriteAllBytes(tmd, fake);
            Assert.Throws<InvalidDataException>(() => MeshImporter.ToTmd(tmd));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void UnsupportedFormatFailsInsteadOfFabricating()
    {
        string dir = Directory.CreateTempSubdirectory("ps1mesh_").FullName;
        try
        {
            string fbx = Path.Combine(dir, "x.3ds"); // 3DS não é lido (FBX passou a ser)
            File.WriteAllText(fbx, "nao suportado");
            Assert.Throws<NotSupportedException>(() => MeshImporter.ToTmd(fbx));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
