using System.Numerics;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A captura de movimento para o personagem de 11 peças do PS1 (item 14 do pedido 2): o .bvh de exemplo do
/// tools/captura_webcam (gravado pelo webcam_bvh.py --teste: o braço esquerdo subindo de baixo até a horizontal) vira um
/// clipe do Studio em que o BraçoE do personagem sai de baixo e termina apontando para a esquerda dele, e o resto fica
/// como em pé. Também a conta dos ângulos na ordem do Studio.
/// </summary>
public sealed class CapturaWebcamPs1Tests
{
    private static string Exemplo()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            string f = Path.Combine(d.FullName, "tools", "captura_webcam", "exemplo_braco.bvh");
            if (File.Exists(f)) return f;
        }
        throw new FileNotFoundException("tools/captura_webcam/exemplo_braco.bvh");
    }

    [Fact]
    public void OsAngulosVoltamNaOrdemDoStudio()
    {
        var so = new SceneObject { RotationDegrees = new Vector3(20, -35, 50) };
        Quaternion q = Quaternion.CreateFromRotationMatrix(so.LocalMatrix);
        Vector3 g = CapturaPs1.Graus(q);
        Assert.Equal(20, g.X, 3);
        Assert.Equal(-35, g.Y, 3);
        Assert.Equal(50, g.Z, 3);
        Assert.Equal(Vector3.UnitY, Vector3.Transform(Vector3.UnitX, CapturaPs1.DeA(Vector3.UnitX, Vector3.UnitY)), new Vector3Comparer());
    }

    private sealed class Vector3Comparer : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 1e-4f;

        public int GetHashCode(Vector3 v) => 0;
    }

    private static Vector3 Dir(List<SceneObject> objs, SceneObject raiz, AnimationClip? c, int f, string de, string ate)
    {
        var m = CharacterRig.ModelSpace(objs, raiz, c, f).ToDictionary(x => x.Part.Name, x => x.Model.Translation);
        return Vector3.Normalize(m[ate] - m[de]);
    }

    [Fact]
    public void OBracoCapturadoSobeNoPersonagemDoPs1()
    {
        EsqueletoAnim bvh = Retarget.Ler(Exemplo());
        List<SceneObject> objs = CharacterPresets.Create("Humano", Vector3.Zero);
        SceneObject raiz = objs[0];
        var problemas = new List<string>();
        AnimationClip c = CapturaPs1.Clipe(bvh, 0, objs, raiz, "captura", problemas)!;
        Assert.Empty(problemas);
        Assert.Equal("captura", c.Name);
        Assert.Equal(11, c.Tracks.Count);
        int fim = c.FrameCount - 1;
        // no começo o braço aponta para baixo (o Y do Studio é para baixo), como em pé
        Vector3 repouso = Dir(objs, raiz, null, 0, "BraçoE", "AntebraçoE");
        Assert.True(Vector3.Dot(Dir(objs, raiz, c, 0, "BraçoE", "AntebraçoE"), repouso) > 0.99f);
        // no fim, na horizontal para a esquerda do personagem (o -X do Studio)
        Vector3 d = Dir(objs, raiz, c, fim, "BraçoE", "AntebraçoE");
        Assert.True(Vector3.Dot(d, -Vector3.UnitX) > 0.98f, $"o braço terminou em {d}");
        // o braço direito e as pernas ficam como em pé
        Assert.True(Vector3.Dot(Dir(objs, raiz, c, fim, "BraçoD", "AntebraçoD"), Dir(objs, raiz, null, 0, "BraçoD", "AntebraçoD")) > 0.99f);
        Assert.True(Vector3.Dot(Dir(objs, raiz, c, fim, "CoxaE", "CanelaE"), Dir(objs, raiz, null, 0, "CoxaE", "CanelaE")) > 0.99f);
        // um esqueleto sem as pernas diz o que falta
        var sem = new List<string>();
        EsqueletoAnim cortado = Retarget.LerBvh(File.ReadAllText(Exemplo()).Replace("LeftUpLeg", "Cauda1", StringComparison.Ordinal));
        Assert.Null(CapturaPs1.Clipe(cortado, 0, objs, raiz, "x", sem));
        Assert.Contains("CoxaE", sem[0]);
    }
}
