using System.Numerics;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// 30/10: os prefabs (um grupo guardado no projeto e posto em qualquer cena) e o Shift+D que copia todos os campos.
/// </summary>
public sealed class PrefabsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "prefab_" + Guid.NewGuid().ToString("N"));

    public PrefabsTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    private static SceneObject Caixa(string nome, Vector3 pos) => new()
    {
        Name = nome, Mesh = Primitives.Cube(1f), Position = pos, Kind = ObjectKind.Entity,
        Collision = Ps1Engine.Core.World.CollisionMode.Solido, Mistura = 1, Decalque = 2, Reflexo = 0.5f,
    };

    [Fact]
    public void GuardaEPoeComIdsNovosNoPontoPedido()
    {
        SceneObject porta = Caixa("Porta de vidro", new Vector3(10, 0, 5));
        SceneObject macaneta = Caixa("Macaneta", new Vector3(0.4f, -1, 0));
        macaneta.ParentId = porta.Id;
        Assert.Null(Prefabs.Save(_dir, Prefabs.NomeDe(porta.Name), [porta, macaneta]));
        Assert.Equal(["Porta_de_vidro"], Prefabs.List(_dir));
        Assert.Equal(new Vector3(10, 0, 5), porta.Position); // a cena não muda

        List<SceneObject> a = Prefabs.Instantiate(_dir, "Porta_de_vidro", new Vector3(-2, 0, 3));
        List<SceneObject> b = Prefabs.Instantiate(_dir, "Porta_de_vidro", Vector3.Zero);
        Assert.Equal(2, a.Count);
        SceneObject raiz = a.Single(o => o.ParentId == null), filho = a.Single(o => o.ParentId != null);
        Assert.Equal(new Vector3(-2, 0, 3), raiz.Position);          // a raiz no ponto pedido
        Assert.Equal(new Vector3(0.4f, -1, 0), filho.Position);      // o filho relativo ao pai
        Assert.Equal(raiz.Id, filho.ParentId);
        Assert.NotEqual(porta.Id, raiz.Id);
        Assert.Empty(a.Select(o => o.Id).Intersect(b.Select(o => o.Id))); // duas cópias, Ids diferentes
        // os campos do jogo vêm junto
        Assert.Equal(ObjectKind.Entity, raiz.Kind);
        Assert.Equal(Ps1Engine.Core.World.CollisionMode.Solido, raiz.Collision);
        Assert.Equal((byte)1, raiz.Mistura);
        Assert.Equal(12, raiz.Mesh.Triangles.Count);
    }

    [Fact]
    public void RecusaONomeRuimEONadaEscolhido()
    {
        Assert.NotNull(Prefabs.Save(_dir, "com espaço", [Caixa("a", Vector3.Zero)]));
        Assert.NotNull(Prefabs.Save(_dir, "vazio", []));
        Assert.Equal("Cadeira_velha", Prefabs.NomeDe("Cadeira velha"));
        Assert.Equal("acao", Prefabs.NomeDe("ação"));
    }

    [Fact]
    public void OShiftDCopiaTodosOsCampos()
    {
        var doc = new SceneDocument();
        SceneObject o = Caixa("Vidro", Vector3.One);
        doc.AddGroup([o], "teste");
        doc.SelectOnly(o.Id);
        SceneObject c = doc.DuplicateSelected().Single();
        Assert.NotEqual(o.Id, c.Id);
        Assert.Equal(o.Collision, c.Collision);
        Assert.Equal(o.Mistura, c.Mistura);
        Assert.Equal(o.Decalque, c.Decalque);
        Assert.Equal(o.Reflexo, c.Reflexo);
    }
}
