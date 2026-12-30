using Ps1Engine.Core.Audio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// G4 (11/11/2026): o sounds.json gravado antes da variação de tom (sem o campo "variation") fica com a variação do padrão
/// (os passos e o tiro variam o tom a cada vez); o campo escrito, mesmo 0, vale como está.
/// </summary>
public class SomVariacaoTests
{
    [Fact]
    public void MissingVariationKeepsDefaultButExplicitZeroStays()
    {
        string dir = Path.Combine(Path.GetTempPath(), "somvar_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "sounds.json"), """
                { "slots": {
                    "PASSO": { "sample": "~passo", "volume": 55, "rate": 22050, "maxSeconds": 0.2 },
                    "CORRER": { "sample": "~corrida", "volume": 70, "rate": 22050, "maxSeconds": 0.2, "variation": 0 }
                } }
                """);
            SoundsFile f = SoundsFile.LoadOrDefaults(dir);
            Assert.Equal(GameSounds.Slots.First(s => s.Id == "PASSO").Variation, f.Slots["PASSO"].Variation);
            Assert.True(f.Slots["PASSO"].Variation > 0);
            Assert.Equal(0, f.Slots["CORRER"].Variation);
            Assert.True(f.Slots["TIRO"].Variation > 0); // o tiro também varia (o espaço que falta no arquivo vem do padrão)
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
