using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio.Views;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A modelagem extra no PS2 (item 2 das ferramentas estilo Blender): o ✏ Editar a malha da prévia do objeto abre o Modo
/// Edição com o mesmo Viewport; o chanfro, o corte em laço e o separar mudam a malha, e o Gravar grava o modelo do
/// objeto (com outro número de triângulos) e põe a parte separada como objeto novo do projeto, com a textura.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2ModelagemExtraTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2mod_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2ModelagemExtraTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [AvaloniaFact]
    public void EditarAMalhaGravaOModeloEAParteSeparada()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoModelagem");
        string png = Path.Combine(_dir, "t.png");
        using (var bmp = new SKBitmap(32, 32))
        {
            bmp.Erase(new SKColor(120, 90, 60));
            using SKData d = bmp.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(png, d.ToArray());
        }
        (string pasta, string nome) = Ps2Modelagem.CriarObjeto(p, "Caixa", Primitives.Create("Cubo"), png, "teste", "teste", 1f);
        var prev = new Ps2PreviaWindow(p, Path.GetFileName(pasta));
        prev.Show();
        Assert.Contains(prev.GetLogicalDescendants().OfType<Button>(), b => b.Name == "BtnEditarMalhaPs2");
        Ps2EditarMalhaWindow ed = prev.EditarMalha()!;
        ed.Show();
        foreach (string n in new[] { "BtnPs2EdAresta", "BtnPs2EdInset", "BtnPs2EdChanfro", "BtnPs2EdLaco", "BtnPs2EdSeparar", "BtnPs2EdOcultar", "BtnPs2EdGravar" })
            Assert.Contains(ed.GetLogicalDescendants().OfType<Button>(), b => b.Name == n);
        SceneDocument doc = ed.Vista.Scene;
        Assert.NotNull(doc.Edit);

        // o corte em laço por uma aresta de quina: 12 → 20 triângulos
        SceneMesh m = doc.EditObject!.Mesh;
        int a = 0, b = m.Positions.FindIndex(x => System.Numerics.Vector3.Distance(x, m.Positions[0]) is > 1.99f and < 2.01f);
        ed.Vista.SetSelectMode(MeshSelectMode.Edge);
        doc.Edit!.PickAresta(a, b, toggle: false);
        Assert.True(ed.Vista.CorteEmLaco());
        Assert.Equal(20, doc.EditObject!.Mesh.Triangles.Count);

        // separar 2 faces: o objeto novo fica na cena da janela
        ed.Vista.SetSelectMode(MeshSelectMode.Face);
        doc.Edit.Clear();
        doc.Edit.Faces.UnionWith([0, 1]);
        Assert.True(ed.Vista.Separar());
        Assert.Equal(2, doc.Objects.Count);
        Assert.Contains("1 parte(s) separada(s)", ed.InfoText);

        // gravar: o modelo do objeto com 18 triângulos e o objeto novo com a parte e a textura
        Assert.True(ed.Gravar(), ed.InfoText);
        IaObjeto o = IaObjeto.Load(pasta);
        Assert.Equal(Ps2Importar.ArquivoModelo, o.Malha);
        Assert.Equal(18, o.Faces);
        Assert.Equal(18, SceneFile.Load(Path.Combine(pasta, Ps2Importar.ArquivoModelo))[0].Mesh.Triangles.Count);
        string dirParte = Path.Combine(IaOrquestrador.PastaIa(p), IaOrquestrador.Slug(nome + " separado"));
        IaObjeto parte = IaObjeto.Load(dirParte);
        Assert.Equal(2, parte.Faces);
        Assert.Equal("textura.png", parte.Textura);
        Assert.True(File.Exists(Path.Combine(dirParte, "textura.png")));
        Assert.True(prev.Mudou);
        // a prévia recarregou o objeto com a malha nova
        Assert.Equal(18, prev.Previa!.Malha!.Triangles.Count);
        ed.Close();
        prev.Close();
    }
}
