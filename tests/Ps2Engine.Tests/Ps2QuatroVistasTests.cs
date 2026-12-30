using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;
using Ps1Engine.Studio;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A tela em 4 vistas nas abas 🏠 Cena e Modelos do PS2 (a mesma <see cref="QuatroVistas"/> do Viewport do PS1): as vistas
/// fixas Topo, Frente e Direita são ortográficas e travadas, desenham com os eixos do PS2 e seguem a cena quando a aba
/// troca de sala.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2QuatroVistasTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2quatro_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2QuatroVistasTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [AvaloniaFact]
    public void CenaEModelosAbremEmQuatroVistasQueSeguemACena()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoQuatro");
        var w = new Ps2Window(p, _f) { Width = 1400, Height = 860 };
        w.Show();
        var cena = w.GetLogicalDescendants().OfType<Ps2CenaPanel>().First();
        var vm = (Ps2CenaViewModel)cena.DataContext!;
        vm.NovaSalaCommand.Execute(null);
        var livre = cena.FindControl<Viewport3DControl>("Vista")!;
        var lugar = livre.Parent;

        cena.Quatro.Alternar();
        Assert.True(cena.Quatro.Ligada);
        Assert.Equal(["Topo", "Frente", "Direita"], cena.Quatro.Fixas.Select(f => f.Camera.ViewName));
        Assert.All(cena.Quatro.Fixas, f =>
        {
            Assert.Same(livre.Scene, f.Scene);
            Assert.True(f.EixosPs2);
            Assert.True(f.GiroTravado);
            Assert.True(f.Camera.Orthographic);
            Assert.False(f.Ps1Preview);
        });

        // a aba troca a cena da vista livre (outra sala): no próximo desenho as fixas passam a mostrar a nova
        var outra = new SceneDocument();
        livre.Scene = outra;
        livre.Render(new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize(32, 32)).CreateDrawingContext());
        Assert.All(cena.Quatro.Fixas, f => Assert.Same(outra, f.Scene));

        cena.Quatro.Alternar();
        Assert.False(cena.Quatro.Ligada);
        Assert.Empty(cena.Quatro.Fixas);
        Assert.Same(lugar, livre.Parent);

        var modelos = w.GetLogicalDescendants().OfType<Ps2ModelosPanel>().First();
        var vista = modelos.FindControl<Viewport3DControl>("ModeloVista")!;
        modelos.Quatro.Alternar();
        Assert.Equal(3, modelos.Quatro.Fixas.Count);
        Assert.All(modelos.Quatro.Fixas, f => Assert.Same(vista.Scene, f.Scene));
        Assert.All(modelos.Quatro.Fixas, f => Assert.Same(vista.TextureLookup, f.TextureLookup));
        modelos.Quatro.Alternar();
        Assert.False(modelos.Quatro.Ligada);
        w.Close();
    }
}
