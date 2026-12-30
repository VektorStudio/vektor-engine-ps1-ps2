using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Textures;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// A conta do "Material do console" (item 7 das ferramentas estilo Blender): a VRAM da textura do PS1 com a paleta, as
/// passadas do reflexo (só nas entidades) e as linhas do resumo do PS1 e do PS2.
/// </summary>
public sealed class MaterialConsoleTests
{
    [Fact]
    public void AVramDaTexturaContaOsPixelsEAPaleta()
    {
        // 4 bits: meio byte por pixel + 16 cores de 2 bytes; 8 bits: 1 byte por pixel + 256 cores de 2 bytes
        Assert.Equal(64 * 64 / 2 + 32, MaterialConsole.VramPs1(64, 64, 4));
        Assert.Equal(128 * 128 + 512, MaterialConsole.VramPs1(128, 128, 8));
        Assert.Equal(16 * 16 * 2, MaterialConsole.VramPs1(16, 16, 16));
    }

    [Fact]
    public void OResumoDoPs1MostraOCustoDeCadaEscolha()
    {
        var doc = new SceneDocument();
        SceneObject o = doc.Add(Primitives.Create("Cubo"), "Caixa");
        Assert.Contains(MaterialConsole.ResumoPs1(o, null), l => l.StartsWith("Textura: nenhuma", StringComparison.Ordinal));

        int[] argb = new int[16 * 16];
        Array.Fill(argb, unchecked((int)0xFF336699));
        argb[0] = 0; // a cor transparente
        var tex = new TextureEntry("ab01", "x.tim", 16, 16, 4, argb);
        o.Texture = new ObjectTexture("ab01", 2f);
        o.Mistura = 2;
        List<string> r = MaterialConsole.ResumoPs1(o, tex);
        Assert.Contains(r, l => l.Contains("16×16, 4 bits (16 cores): 160 bytes", StringComparison.Ordinal));
        Assert.Contains(r, l => l.Contains("recorte", StringComparison.Ordinal));
        Assert.Contains(r, l => l.Contains("Soma (fogo, luz)", StringComparison.Ordinal) && l.Contains("lê o fundo", StringComparison.Ordinal));
        int tris = o.Mesh.Triangles.Count;
        Assert.Contains(r, l => l == $"Triângulos desenhados: {tris} ({tris} da malha × 1 passada).");

        // o reflexo só conta nas entidades: no cenário avisa, na entidade dobra os triângulos
        o.Reflexo = 0.5f;
        Assert.Equal(1, MaterialConsole.PassadasPs1(o));
        Assert.Contains(MaterialConsole.ResumoPs1(o, tex), l => l.Contains("só vale nas entidades", StringComparison.Ordinal));
        o.Kind = ObjectKind.Entity;
        Assert.Equal(2, MaterialConsole.PassadasPs1(o));
        Assert.Contains(MaterialConsole.ResumoPs1(o, tex), l => l == $"Triângulos desenhados: {tris * 2} ({tris} da malha × 2 passadas).");

        // textura que sumiu da biblioteca
        Assert.Contains(MaterialConsole.ResumoPs1(o, null), l => l.Contains("não está na biblioteca", StringComparison.Ordinal));
    }

    [Fact]
    public void OResumoDoPs2UsaATexturaConvertida()
    {
        // 16 cores em 32×32 a 4 bits: max(32, 128) × 32 / 2 + 256 bytes (a conta do mundo.c)
        // todos os pixels no índice 0 (uma cor só usada, mesmo com 16 na paleta)
        var t = new Ps1Engine.Core.Ps2.Ps2Projeto.Ps2Textura(32, new byte[32 * 16], [.. Enumerable.Range(0, 16).Select(i => (uint)i)], 4);
        List<string> r = MaterialConsole.ResumoPs2(t, 5, 12);
        Assert.Equal($"Textura no GS: 32×32, 4 bits, 1 cores usadas: {128 * 32 / 2 + 256} bytes de VRAM.", r[0]);
        Assert.Contains("Recorte por alfa ativo no GS", r[1], StringComparison.Ordinal);
        Assert.Equal("Triângulos: 12.", r[2]);
        Assert.StartsWith("Sem pixels", MaterialConsole.ResumoPs2(t, 0, 12)[1], StringComparison.Ordinal);
        Assert.StartsWith("Textura: nenhuma", MaterialConsole.ResumoPs2(null, 0, 4)[0], StringComparison.Ordinal);
    }
}
