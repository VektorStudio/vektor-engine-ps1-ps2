using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// Os perfis de modelo 3D no PS2 (item 11 do pedido 2): o 📏 Perfil da prévia do objeto mostra o orçamento medido do PS2,
/// confere o modelo e o Reduzir para o perfil grava o modelo do objeto com os triângulos do perfil.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2PerfilModeloTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2perf_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2PerfilModeloTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [AvaloniaFact]
    public void OPerfilDoPs2ReduzEGravaOModelo()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoPerfil");
        SceneMesh esfera = Primitives.Create("Esfera", 32);
        Assert.True(esfera.Triangles.Count > 300);
        (string pasta, _) = Ps2Modelagem.CriarObjeto(p, "Bola", esfera, null, "teste", "teste", 1f);
        var prev = new Ps2PreviaWindow(p, Path.GetFileName(pasta));
        prev.Show();
        Assert.Contains(prev.GetLogicalDescendants().OfType<Button>(), b => b.Name == "BtnPerfilPs2");
        PerfilModeloWindow w = prev.Perfil()!;
        w.Show();
        w.Tipo = TipoModelo.Npc;
        Assert.Contains("300 no máximo", w.PerfilTexto);
        Assert.Contains("DT-302", w.PerfilTexto);
        Assert.StartsWith("✖", w.Conferencia, StringComparison.Ordinal);
        Assert.True(w.Reduzir());
        int faces = IaObjeto.Load(pasta).Faces;
        Assert.InRange(faces, 1, 300);
        Assert.Equal(faces, SceneFile.Load(Path.Combine(pasta, Ps2Importar.ArquivoModelo))[0].Mesh.Triangles.Count);
        Assert.StartsWith("✔", w.Conferencia, StringComparison.Ordinal);
        Assert.True(prev.Mudou);
        w.Close();
        prev.Close();
    }
}
