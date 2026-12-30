using Ps1Engine.Core.Ps2.Captura;
using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O Modelo 3D exato no PS1 (item 57): a malha exata da fotogrametria vira o personagem de peças rígidas do PS1 pelo
/// editor de personagem (o mesmo <c>ConstrucaoConsole.SalvarPs1</c> do item 53), dentro do orçamento do PS1.
/// </summary>
public sealed class ModeloExatoPs1Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps1exato_" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void AMalhaExataViraOPersonagemDePecasRigidasDoPs1()
    {
        string pasta = Path.Combine(_dir, "exato");
        MalhaExataDeTeste.Gravar(pasta);
        string projeto = Path.Combine(_dir, "projeto");
        Directory.CreateDirectory(Path.Combine(projeto, "src"));
        string msg = ModeloExato.ParaPs1(projeto, pasta, "Joana");
        Assert.StartsWith("✔ PS1:", msg, StringComparison.Ordinal);
        string arq = Assert.Single(Directory.GetFiles(Path.Combine(projeto, "characters"), "*.ps1char.json"));
        var (raiz, objs) = CharacterBuilder.Load(arq);
        Assert.Equal("Joana", raiz.Name, ignoreCase: true);
        int tris = objs.Sum(o => o.Mesh.Triangles.Count);
        Assert.InRange(tris, 500, CharacterBuilder.MaxTriangles);
        Assert.True(objs.Count(o => o.Mesh is { Triangles.Count: > 0 }) >= 10, "as peças rígidas: uma por osso");
        Assert.True(CharacterBuilder.Build(projeto).Ok);
    }
}
