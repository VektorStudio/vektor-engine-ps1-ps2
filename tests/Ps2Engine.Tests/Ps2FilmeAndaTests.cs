using System.Numerics;
using Ps1Engine.Core.Filme3d;
using Ps1Engine.Core.Ps2.Captura;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// 31/10 (DT-334): o ator anda no Filme 3D do PS2, como no PS1. O projeto do PS2 com o personagem pronto Humano (o
/// mesmo do gate) e a tomada sintética que anda 1 m de lado (a lente e os pontos na imagem): os ossos do clipe vão junto
/// com o quadril medido; a tomada antiga fica no lugar.
/// </summary>
public sealed class Ps2FilmeAndaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2anda_" + Guid.NewGuid().ToString("N"));

    public Ps2FilmeAndaTests()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "ps2projeto.json"), """{"plataforma": "PS2", "tipo": "3D", "nome": "Anda", "modelo": "modelo3d", "personagem": "Humano"}""");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // o antivírus segurando um arquivo: a pasta temporária fica
        }
    }

    /// <summary>O menor deslocamento entre os ossos do primeiro ao último quadro (o corpo inteiro andou isso).</summary>
    private float Anda(float andaM)
    {
        Filme3dExemplo.Gravar(Path.Combine(_dir, "t.psmov3d"), 4.0, andaM);
        var f = new Filme3dDef { Nome = "t", Tomada = "t.psmov3d", Camera = CameraFilme.Celular, DistanciaM = andaM > 0 ? null : 2.5495f };
        var problemas = new List<string>();
        var r = Filme3dExportar.ParaPs2(_dir, f, problemas);
        Assert.True(r != null, string.Join("\n", problemas));
        List<Matrix4x4[]> m = r.Value.No.Matrizes;
        return Enumerable.Range(0, m[0].Length).Min(b => Vector3.Distance(m[0][b].Translation, m[^1][b].Translation));
    }

    [Fact]
    public void OsOssosDoClipeAndamComOQuadril()
    {
        Assert.InRange(Anda(1), 0.9f, 1.1f);
        // a tomada antiga (sem os pontos na imagem): no lugar (o aceno e a marcha mexem as pontas, não o corpo inteiro)
        Assert.InRange(Anda(0), 0, 0.1f);
    }
}
