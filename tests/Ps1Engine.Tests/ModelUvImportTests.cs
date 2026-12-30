using System.Numerics;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Ps1Engine.Studio;
using SkiaSharp;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Importar modelos com UV e textura: glTF/GLB (TEXCOORD_0 + baseColorTexture embutida) e OBJ (vt + map_Kd do MTL),
/// um objeto por textura, UV levada para a página (deslocamento inteiro, V do OBJ invertido), a imagem convertida
/// para TIM no projeto e o Studio ligando o objeto à textura.
/// </summary>
[Collection("Studio")]
public sealed class ModelUvImportTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;
    private readonly string _tmp = Path.Combine(Path.GetTempPath(), $"uvimp_{Guid.NewGuid():N}");

    public ModelUvImportTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
        Directory.CreateDirectory(_tmp);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        try
        {
            CliContractsTests.DeleteTempProject(_project);
            Directory.Delete(_tmp, recursive: true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    /// <summary>PNG de 200×100: metade esquerda vermelha, direita azul.</summary>
    private static byte[] Png()
    {
        using var bmp = new SKBitmap(200, 100);
        for (int y = 0; y < 100; y++) for (int x = 0; x < 200; x++) bmp.SetPixel(x, y, x < 100 ? new SKColor(220, 30, 30) : new SKColor(30, 30, 220));
        using SKData d = bmp.Encode(SKEncodedImageFormat.Png, 100);
        return d.ToArray();
    }

    /// <summary>GLB com 2 primitivas: um quadrado com textura (UV) e um triângulo sem material.</summary>
    private string Glb()
    {
        var bin = new MemoryStream();
        void F(params float[] v)
        {
            foreach (float x in v) bin.Write(BitConverter.GetBytes(x));
        }
        F(0, 0, 0, 1, 0, 0, 1, 1, 0, 0, 1, 0);          // 0: posições do quadrado (48)
        F(0, 1, 1, 1, 1, 0, 0, 0);                       // 48: UV (32) — V do glTF para baixo
        foreach (ushort i in new ushort[] { 0, 1, 2, 0, 2, 3 }) bin.Write(BitConverter.GetBytes(i)); // 80: índices (12)
        F(3, 0, 0, 4, 0, 0, 3, 1, 0);                    // 92: triângulo liso (36)
        int imgOff = (int)bin.Length;
        byte[] png = Png();
        bin.Write(png);
        while (bin.Length % 4 != 0) bin.WriteByte(0);
        string json = """
        {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"mesh":0,"name":"Placa"}],
         "meshes":[{"primitives":[{"attributes":{"POSITION":0,"TEXCOORD_0":1},"indices":2,"material":0},{"attributes":{"POSITION":3}}]}],
         "materials":[{"pbrMetallicRoughness":{"baseColorTexture":{"index":0}}}],"textures":[{"source":0}],
         "images":[{"bufferView":4,"mimeType":"image/png","name":"placa_cor"}],
         "accessors":[{"bufferView":0,"componentType":5126,"count":4,"type":"VEC3"},{"bufferView":1,"componentType":5126,"count":4,"type":"VEC2"},
           {"bufferView":2,"componentType":5123,"count":6,"type":"SCALAR"},{"bufferView":3,"componentType":5126,"count":3,"type":"VEC3"}],
         "bufferViews":[{"buffer":0,"byteOffset":0,"byteLength":48},{"buffer":0,"byteOffset":48,"byteLength":32},{"buffer":0,"byteOffset":80,"byteLength":12},
           {"buffer":0,"byteOffset":92,"byteLength":36},{"buffer":0,"byteOffset":IMGOFF,"byteLength":PNGLEN}],
         "buffers":[{"byteLength":BINLEN}]}
        """;
        json = json.Replace("IMGOFF", imgOff.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("PNGLEN", png.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("BINLEN", bin.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        byte[] j = Encoding.UTF8.GetBytes(json);
        int jl = (j.Length + 3) & ~3;
        string path = Path.Combine(_tmp, "placa.glb");
        using var w = new BinaryWriter(File.Create(path));
        w.Write(0x46546C67u);
        w.Write(2u);
        w.Write((uint)(12 + 8 + jl + 8 + bin.Length));
        w.Write((uint)jl);
        w.Write(0x4E4F534Au);
        w.Write(j);
        for (int i = j.Length; i < jl; i++) w.Write((byte)' ');
        w.Write((uint)bin.Length);
        w.Write(0x004E4942u);
        w.Write(bin.ToArray());
        return path;
    }

    [Fact]
    public void GltfBringsUvAndTheImage()
    {
        LoadedModel m = ModelLoader.Load(Glb());
        Assert.Equal(2, m.Meshes.Count);                          // a parte com textura e a lisa, separadas
        SceneMesh tex = m.Meshes.Single(x => x.SourceImage != null);
        Assert.Equal("Placa", tex.Name);
        Assert.Equal("placa_cor", tex.SourceImage!.Name);
        Assert.Equal(2, tex.Triangles.Count);
        Assert.All(tex.Triangles, t => Assert.Equal((128, 128, 128), (t.R, t.G, t.B)));
        // canto (0,0,0) tem UV (0,1): embaixo à esquerda da imagem (o glTF mede V de cima para baixo, como a TIM)
        MeshTriangle t0 = tex.Triangles[0];
        Assert.Equal(new Vector2(0, 1), t0.Uv!.Value.A);
        SceneMesh plain = m.Meshes.Single(x => x.SourceImage == null);
        Assert.Null(plain.Triangles[0].Uv);

        string? name = ModelTextureImport.Import(_project, tex.SourceImage);
        Assert.NotNull(name);
        var (w, h, bpp, argb) = TextureLibrary.Decode(File.ReadAllBytes(TextureLibrary.PathFor(_project, name!)));
        Assert.Equal((128, 64, 4), (w, h, bpp));                  // 200×100 → potência de 2 até 128; 2 cores = 4 bits
        Assert.True(((argb[10 * 128 + 5] >> 16) & 255) > 150);   // esquerda vermelha
        Assert.True((argb[10 * 128 + 120] & 255) > 150);          // direita azul
        Assert.Equal("Modelo: placa_cor", TexturePacks.Labels(_project)[name!]);
        var cache = new Dictionary<string, string>();
        string? a = ModelTextureImport.Import(_project, tex.SourceImage, cache);
        Assert.Equal(a, ModelTextureImport.Import(_project, tex.SourceImage, cache)); // mesma imagem, mesma textura
    }

    [Fact]
    public void ObjBringsUvMapKdAndShiftsTiles()
    {
        File.WriteAllBytes(Path.Combine(_tmp, "parede.png"), Png());
        File.WriteAllText(Path.Combine(_tmp, "casa.mtl"), "newmtl Tijolo\nKd 1 1 1\nmap_Kd -s 1 1 1 parede.png\nnewmtl Liso\nKd 0 1 0\n");
        File.WriteAllText(Path.Combine(_tmp, "casa.obj"), string.Join('\n',
            "mtllib casa.mtl", "o Casa", "v 0 0 0", "v 1 0 0", "v 1 1 0", "v 0 1 0", "v 2 0 0",
            "vt 2.0 0.0", "vt 3.0 0.0", "vt 3.0 1.0", "vt 2.0 1.0",
            "usemtl Tijolo", "f 1/1 2/2 3/3 4/4", "usemtl Liso", "f 2 5 3"));
        LoadedModel m = ModelLoader.Load(Path.Combine(_tmp, "casa.obj"));
        Assert.Equal(2, m.Meshes.Count);
        SceneMesh wall = m.Meshes.Single(x => x.SourceImage != null);
        Assert.Equal("parede", wall.SourceImage!.Name);
        Assert.Equal(2, wall.Triangles.Count);
        // vt 2..3 (ladrilho repetido) volta para 0..1; V do OBJ (para cima) vira V da TIM (para baixo)
        TriangleUv uv = wall.Triangles[0].Uv!.Value;
        Assert.Equal(new Vector2(0, 1), uv.A);
        Assert.Equal(new Vector2(1, 1), uv.B);
        Assert.Equal(new Vector2(1, 0), uv.C);
        SceneMesh green = m.Meshes.Single(x => x.SourceImage == null);
        Assert.Equal((0, 255, 0), (green.Triangles[0].R, green.Triangles[0].G, green.Triangles[0].B));
        Assert.Equal(new TriangleUv(new(0, 0), new(1, 0), new(1, 1)), TriangleUv.FromTexcoords(new(5, -2), new(6, -2), new(6, -1)));
    }

    [AvaloniaFact]
    public void StudioImportsATexturedModel()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var v = w.FindControl<Viewport3DControl>("Viewport3D")!;
        int before = v.Scene.Objects.Count;
        w.LoadMeshIntoViewport(Glb());
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var added = v.Scene.Objects.Skip(before).ToList();
        Assert.Equal(2, added.Count);
        SceneObject placa = added.Single(o => o.Texture != null);
        Assert.Contains(w.TextureLibraryItems, t => t.Name == placa.Texture!.Name && t.Width == 128);
        Assert.All(placa.Mesh.Triangles, t => Assert.NotNull(t.Uv));
        Assert.Null(added.Single(o => o != placa).Texture);
        w.Close();
    }
}
