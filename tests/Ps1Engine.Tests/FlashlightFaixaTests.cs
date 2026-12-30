using Ps1Engine.Core.World;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// P17 (13/11/2026): a conta da lanterna (World.Flashlight.Intensity, a mesma do RoomRender_FlashIntensity do console)
/// sem estouro nos alcances de 4, 16, 22 e 30 m: igual à mesma conta feita toda em 64 bits, e o fim do facho aceso. Antes,
/// o along² &lt;&lt; 12 em 32 bits virava negativo acima de ~11,3 m de alcance e a luz sumia no fim do facho.
/// </summary>
public class FlashlightFaixaTests
{
    private const int CosIn = 3849, CosOut = 3138; // 20 e 40 graus de meia abertura (Q12)

    /// <summary>A conta da Intensity, toda em 64 bits (a referência: nada estoura).</summary>
    private static long Referencia(int range, int x, int y, int z)
    {
        long dx = x, dy = y, dz = z;
        long sx = dx >> 4, sy = dy >> 4, sz = dz >> 4, r = range >> 4;
        long d2 = (sx * sx) + (sy * sy) + (sz * sz), r2 = r * r;
        if (d2 >= r2) return 0;
        long along = (dz * 4096) >> 16;
        if (along <= 0) return 0;
        long cos2 = d2 == 0 ? 4096 : (along * along << 12) / d2;
        if (cos2 > 4096) cos2 = 4096;
        long co2 = (long)CosOut * CosOut >> 12, ci2 = (long)CosIn * CosIn >> 12;
        if (cos2 <= co2) return 0;
        long cone = cos2 >= ci2 || ci2 <= co2 ? 4096 : (cos2 - co2) * (16777216 / (ci2 - co2)) >> 12;
        if (cone > 4096) cone = 4096;
        long atten = ((r2 - d2) >> 4 << 12) / Math.Max(1, r2 >> 4);
        return cone * atten >> 12;
    }

    [Theory]
    [InlineData(4)]
    [InlineData(16)]
    [InlineData(22)]
    [InlineData(30)]
    public void ALanternaNaoEstouraEmNenhumAlcance(int metros)
    {
        int range = metros * WorldBuilder.UnitsPerMeter;
        for (int k = 1; k < 20; k++)
        {
            int z = range * k / 20;
            foreach (int x in new[] { 0, z / 8, z / 4, -z / 3 })
                foreach (int y in new[] { 0, -z / 10 })
                    Assert.Equal(Referencia(range, x, y, z), Flashlight.Intensity(0, 0, 0, 0, 4096, range, CosIn, CosOut, x, y, z));
        }
        // o fim do facho aceso (a 90% do alcance, bem na frente): antes do P17 dava 0 a partir de 16 m
        Assert.True(Flashlight.Intensity(0, 0, 0, 0, 4096, range, CosIn, CosOut, 0, 0, range * 9 / 10) > 0, $"{metros} m");
    }

    /// <summary>A tabela do autoteste FLASHFAIXA do console (main_autotestes.c desde o P08, lanterna de 20 m) é a que o Studio calcula.</summary>
    [Fact]
    public void ATabelaDoFlashfaixaDoConsoleEADoStudio()
    {
        string c = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "engines", "ps1", "src", "main_autotestes.c"));
        int ini = c.IndexOf("s_flash_faixa[12][4] = {", StringComparison.Ordinal);
        Assert.True(ini > 0);
        string bloco = c[ini..c.IndexOf("};", ini, StringComparison.Ordinal)];
        var linhas = System.Text.RegularExpressions.Regex.Matches(bloco, @"\{ (-?\d+), (-?\d+), (-?\d+), (-?\d+) \}");
        Assert.Equal(12, linhas.Count);
        foreach (System.Text.RegularExpressions.Match m in linhas)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            int x = int.Parse(m.Groups[1].Value, inv), y = int.Parse(m.Groups[2].Value, inv), z = int.Parse(m.Groups[3].Value, inv);
            Assert.Equal(int.Parse(m.Groups[4].Value, inv), Flashlight.Intensity(0, 0, 0, 0, 4096, 20480, CosIn, CosOut, x, y, z));
        }
    }
}
