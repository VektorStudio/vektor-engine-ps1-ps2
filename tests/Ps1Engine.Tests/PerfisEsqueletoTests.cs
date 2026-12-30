using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O esqueleto nomeado e os perfis de modelo 3D (itens 12 e 11 do pedido 2): os ossos do Mixamo, do Blender, de um BVH e
/// do próprio Studio caem na mesma peça do PS1; os perfis só trazem números com fonte; a conferência e a redução; e a
/// janela do PS1 pelo botão 📏 Perfil, com o desfazer da redução.
/// </summary>
[Collection("Studio")]
public sealed class PerfisEsqueletoTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public PerfisEsqueletoTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        try
        {
            CliContractsTests.DeleteTempProject(_project);
        }
        catch (IOException)
        {
            // o log do Studio pode ainda estar aberto; a pasta é temporária
        }
    }

    [Theory]
    [InlineData("mixamorig:Hips", "Quadril", false)]
    [InlineData("mixamorig:Spine2", "Tronco", false)]
    [InlineData("mixamorig:Neck", "Tronco", true)]
    [InlineData("mixamorig:Head", "Cabeça", false)]
    [InlineData("mixamorig:LeftShoulder", "Tronco", true)]
    [InlineData("mixamorig:LeftArm", "BraçoE", false)]
    [InlineData("mixamorig:LeftForeArm", "AntebraçoE", false)]
    [InlineData("mixamorig:LeftHand", "AntebraçoE", true)]
    [InlineData("mixamorig:RightUpLeg", "CoxaD", false)]
    [InlineData("mixamorig:RightLeg", "CanelaD", false)]
    [InlineData("mixamorig:RightFoot", "CanelaD", true)]
    [InlineData("upper_arm.L", "BraçoE", false)]
    [InlineData("forearm.R", "AntebraçoD", false)]
    [InlineData("thigh.L", "CoxaE", false)]
    [InlineData("shin.R", "CanelaD", false)]
    [InlineData("hips", "Quadril", false)]
    [InlineData("LeftUpArm", "BraçoE", false)]
    [InlineData("RightLowArm", "AntebraçoD", false)]
    [InlineData("Chest", "Tronco", false)]
    [InlineData("BraçoE", "BraçoE", false)]
    [InlineData("CanelaD", "CanelaD", false)]
    [InlineData("Cabeça", "Cabeça", false)]
    public void OOssoCaiNaPecaCerta(string osso, string peca, bool juntado)
    {
        Assert.Equal(peca, EsqueletoNomeado.PecaDe(osso, out bool j));
        Assert.Equal(juntado, j);
    }

    [Fact]
    public void OMapaDoMixamoCobreAs11PecasESeparaOsDedos()
    {
        string[] mixamo = [.. EsqueletoNomeado.Pecas.Select(p => p.Mixamo), "mixamorig:LeftHand", "mixamorig:LeftHandIndex1", "mixamorig:Neck"];
        Dictionary<string, string> m = EsqueletoNomeado.Mapa(mixamo, out List<string> semPeca, out List<string> faltando);
        Assert.Empty(faltando);
        Assert.Equal(["mixamorig:LeftHandIndex1"], semPeca);
        foreach (PecaNomeada p in EsqueletoNomeado.Pecas)
        {
            Assert.Equal(p.Peca, m[p.Mixamo]);
            Assert.Equal(p.Peca, EsqueletoNomeado.PecaDe(p.Blender, out _));
        }
        // os pais da tabela são os mesmos do personagem pronto do Studio
        List<SceneObject> objs = CharacterPresets.Create("Humano", System.Numerics.Vector3.Zero);
        foreach (PecaNomeada p in EsqueletoNomeado.Pecas)
        {
            SceneObject o = objs.Single(x => x.Name == p.Peca);
            Assert.Equal(p.Pai ?? objs[0].Name, objs.Single(x => x.Id == o.ParentId).Name);
        }
        // um esqueleto sem pernas diz o que falta
        EsqueletoNomeado.Mapa(["Hips", "Spine", "Head"], out _, out faltando);
        Assert.Contains("CoxaE", faltando);
        Assert.Equal(8, faltando.Count);
    }

    [Fact]
    public void OsPerfisTemFonteEConferem()
    {
        Assert.All(PerfisModelo3D.Todos, p => Assert.False(string.IsNullOrWhiteSpace(p.Fonte)));
        // um perfil por tipo em cada console
        foreach (string c in new[] { PerfisModelo3D.Ps1, PerfisModelo3D.Ps2 })
            Assert.Equal(Enum.GetValues<TipoModelo>().Length, PerfisModelo3D.Todos.Count(p => p.Console == c));
        PerfilModelo heroi = PerfisModelo3D.Perfil(PerfisModelo3D.Ps1, TipoModelo.Heroi);
        Assert.Equal(640, heroi.MaxTriangulos);
        Assert.Empty(PerfisModelo3D.Conferir(heroi, 640, 128, 8));
        List<string> fora = PerfisModelo3D.Conferir(heroi, 700, 256, 8);
        Assert.Equal(2, fora.Count);
        // sem número medido não reduz nem reclama dos triângulos
        PerfilModelo objeto = PerfisModelo3D.Perfil(PerfisModelo3D.Ps1, TipoModelo.Objeto);
        Assert.Null(objeto.MaxTriangulos);
        Assert.Empty(PerfisModelo3D.Conferir(objeto, 99999, null, null));
        SceneMesh esfera = Primitives.Create("Esfera", 32);
        Assert.Null(PerfisModelo3D.Reduzir(objeto, esfera));
        SceneMesh r = PerfisModelo3D.Reduzir(PerfisModelo3D.Perfil(PerfisModelo3D.Ps2, TipoModelo.Npc), esfera)!;
        Assert.True(esfera.Triangles.Count > 300);
        Assert.InRange(r.Triangles.Count, 1, 300);
    }

    [AvaloniaFact]
    public void AJanelaDoPerfilReduzComDesfazer()
    {
        var w = new MainWindow { Width = 1400, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Contains(w.GetLogicalDescendants().OfType<Button>(), b => b.Name == "BtnPerfil");
        SceneObject esfera = w.Scene.Add(Primitives.Create("Esfera", 32), "Esfera grande");
        int antes = esfera.Mesh.Triangles.Count;
        Assert.True(antes > 420);
        PerfilModeloWindow p = w.AbrirPerfil()!;
        p.Show();
        p.Tipo = TipoModelo.Npc;
        Assert.Contains("420 no máximo", p.PerfilTexto);
        Assert.Contains("Arthur", p.PerfilTexto);
        Assert.StartsWith("✖", p.Conferencia, StringComparison.Ordinal);
        Assert.Contains("Mixamo: mixamorig:LeftForeArm", string.Join("\n", p.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text)));
        Assert.True(p.Reduzir());
        Assert.InRange(w.Scene.Find(esfera.Id)!.Mesh.Triangles.Count, 1, 420);
        Assert.StartsWith("✔", p.Conferencia, StringComparison.Ordinal);
        w.Scene.Undo();
        Assert.Equal(antes, w.Scene.Find(esfera.Id)!.Mesh.Triangles.Count);
        p.Tipo = TipoModelo.Objeto;
        Assert.Contains("não medido", p.PerfilTexto);
        Assert.False(p.Reduzir());
        p.Close();
        w.Close();
    }
}
