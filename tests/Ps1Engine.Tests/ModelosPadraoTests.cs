using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Os corpos base dos modelos padrão (item 10 do pedido 2): os 6 .glb de tools/modelos_padrao (o MakeHuman em 3 níveis,
/// homem e mulher, pelo tools/blender/corpo_base.py) têm o esqueleto que cai inteiro nas 11 peças do PS1 pelo esqueleto
/// nomeado, e cada nível tem menos triângulos que o seguinte.
/// </summary>
public sealed class ModelosPadraoTests
{
    public static string Pasta()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            string p = Path.Combine(d.FullName, "tools", "modelos_padrao");
            if (Directory.Exists(p)) return p;
        }
        throw new DirectoryNotFoundException("tools/modelos_padrao");
    }

    [Theory]
    [InlineData("corpo_m")]
    [InlineData("corpo_f")]
    public void OsOssosCaemNas11PecasDoPs1(string corpo)
    {
        long antes = 0;
        foreach (int nivel in new[] { 300, 600, 1200 })
        {
            string glb = Path.Combine(Pasta(), $"{corpo}_{nivel}.glb");
            EsqueletoAnim e = Retarget.LerGlb(File.ReadAllBytes(glb));
            EsqueletoNomeado.Mapa(e.Nomes, out _, out List<string> faltando);
            Assert.Empty(faltando);
            Assert.True(new FileInfo(glb).Length > antes, $"{glb}: o nível maior tem de ser maior");
            antes = new FileInfo(glb).Length;
        }
    }
}
