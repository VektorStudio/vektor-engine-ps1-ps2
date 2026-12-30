using System.Numerics;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O leitor de Collada (10/11/2026, o bloco J): um quadrado em <c>polylist</c> (vira 2 triângulos), num nó com translação,
/// unidade em centímetros e o eixo Z para cima, com a textura ligada pelo material, o efeito, o sampler e o surface.
/// </summary>
public class ColladaReaderTests
{
    private const string Dae = """
        <?xml version="1.0" encoding="utf-8"?>
        <COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1">
          <asset><unit name="centimeter" meter="0.01"/><up_axis>Z_UP</up_axis></asset>
          <library_images><image id="img1"><init_from>parede.png</init_from></image></library_images>
          <library_effects><effect id="ef1"><profile_COMMON>
            <newparam sid="surf"><surface type="2D"><init_from>img1</init_from></surface></newparam>
            <newparam sid="samp"><sampler2D><source>surf</source></sampler2D></newparam>
            <technique sid="common"><lambert><diffuse><texture texture="samp" texcoord="UVMap"/></diffuse></lambert></technique>
          </profile_COMMON></effect></library_effects>
          <library_materials><material id="mat1"><instance_effect url="#ef1"/></material></library_materials>
          <library_geometries><geometry id="g1" name="Quadrado"><mesh>
            <source id="pos"><float_array id="pa" count="12">0 0 0 100 0 0 100 0 100 0 0 100</float_array>
              <technique_common><accessor source="#pa" count="4" stride="3"/></technique_common></source>
            <source id="uv"><float_array id="ua" count="8">0 0 1 0 1 1 0 1</float_array>
              <technique_common><accessor source="#ua" count="4" stride="2"/></technique_common></source>
            <vertices id="vt"><input semantic="POSITION" source="#pos"/></vertices>
            <polylist material="sym1" count="1">
              <input semantic="VERTEX" source="#vt" offset="0"/><input semantic="TEXCOORD" source="#uv" offset="1" set="0"/>
              <vcount>4</vcount><p>0 0 1 1 2 2 3 3</p>
            </polylist>
          </mesh></geometry></library_geometries>
          <library_visual_scenes><visual_scene id="cena"><node id="n1" name="Parede">
            <translate>0 0 200</translate>
            <instance_geometry url="#g1"><bind_material><technique_common>
              <instance_material symbol="sym1" target="#mat1"/></technique_common></bind_material></instance_geometry>
          </node></visual_scene></library_visual_scenes>
          <scene><instance_visual_scene url="#cena"/></scene>
        </COLLADA>
        """;

    [Fact]
    public void PolylistNodeUnitsAxisAndTexture()
    {
        string dir = Path.Combine(Path.GetTempPath(), "dae_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string arq = Path.Combine(dir, "parede.dae");
            File.WriteAllText(arq, Dae);
            File.WriteAllBytes(Path.Combine(dir, "parede.png"), [0x89, 0x50, 0x4E, 0x47]);
            LoadedModel m = ColladaReader.Read(arq);
            SceneMesh s = Assert.Single(m.Meshes);
            Assert.Equal(2, s.Triangles.Count);
            Assert.NotNull(s.SourceImage);
            Assert.Equal("parede", s.SourceImage!.Name);
            Assert.All(s.Triangles, t => Assert.NotNull(t.Uv));
            // 1 m de lado; o nó sobe 2 m no Z do arquivo, que vira o Y (Z para cima -> Y para cima: (x, z, -y))
            (Vector3 min, Vector3 max) = s.Bounds();
            Assert.Equal(0f, min.X, 3);
            Assert.Equal(1f, max.X, 3);
            Assert.Equal(2f, min.Y, 3);
            Assert.Equal(3f, max.Y, 3);
            Assert.Equal(0f, min.Z, 3);
            Assert.Equal(0f, max.Z, 3);
            // pelo ModelLoader também (a extensão .dae)
            Assert.Equal(2, ModelLoader.Load(arq).TriangleCount);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
