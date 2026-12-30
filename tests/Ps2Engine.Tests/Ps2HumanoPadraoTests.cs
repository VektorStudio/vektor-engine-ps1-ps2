using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>MJ4: o humano padrão (os ossos que o retarget e a camada do tronco ou das pernas precisam, pelo nome).</summary>
public sealed class Ps2HumanoPadraoTests
{
    private static readonly string[] Mixamo =
    [
        "mixamorig:Hips", "mixamorig:Spine", "mixamorig:Spine1", "mixamorig:Neck", "mixamorig:Head",
        "mixamorig:LeftShoulder", "mixamorig:LeftArm", "mixamorig:LeftForeArm", "mixamorig:LeftHand",
        "mixamorig:RightShoulder", "mixamorig:RightArm", "mixamorig:RightForeArm", "mixamorig:RightHand",
        "mixamorig:LeftUpLeg", "mixamorig:LeftLeg", "mixamorig:LeftFoot", "mixamorig:RightUpLeg", "mixamorig:RightLeg", "mixamorig:RightFoot",
    ];

    [Fact]
    public void OsNomesDoMixamoEDoBlenderFecham()
    {
        Assert.Empty(Retarget.FaltasDoHumano(Mixamo));
        string[] blender = ["hips", "spine", "head", "upper_arm.L", "forearm.L", "hand.L", "upper_arm.R", "forearm.R", "hand.R", "thigh.L", "shin.L", "foot.L", "thigh.R", "shin.R", "foot.R"];
        Assert.Empty(Retarget.FaltasDoHumano(blender));
    }

    [Fact]
    public void OQueFaltaApareceComOLado()
    {
        string[] semAntebracoE = [.. Mixamo.Where(o => o != "mixamorig:LeftForeArm")];
        Assert.Equal(["antebracoE"], Retarget.FaltasDoHumano(semAntebracoE));
        // a mão e o pé são opcionais
        Assert.Empty(Retarget.FaltasDoHumano(Mixamo.Where(o => !o.EndsWith("Hand", StringComparison.Ordinal) && !o.EndsWith("Foot", StringComparison.Ordinal))));
        // os nomes sem lado ("Arm", "Leg") não contam como braço ou perna de um lado
        Assert.Contains("bracoE", Retarget.FaltasDoHumano(["Hips", "Spine", "Head", "Arm", "Leg"]));
    }

    [Fact]
    public void OsHumanosDeTesteTemOEsqueletoCompleto()
    {
        string dir = Path.Combine(Raiz.Repo(), "tests", "Ps2Engine.Tests", "dados", "personagens");
        foreach (string glb in new[] { "humano_4500.glb", "corpo2000.glb" })
            Assert.True(Ps2Importar.AvisoHumano(Path.Combine(dir, glb)) == "", glb + ": " + Ps2Importar.AvisoHumano(Path.Combine(dir, glb)));
    }
}
