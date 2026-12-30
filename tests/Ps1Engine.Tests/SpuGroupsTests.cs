using System.Text.RegularExpressions;
using Ps1Engine.Core.Audio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Grupos de vozes da SPU: cada som do jogo vai para um grupo (interface, jogador, inimigos, ambiente, cena), a soma é
/// 24 vozes sem sobreposição, e a tabela do C (spu_audio.c) é a mesma da Core. O comportamento no hardware (reserva,
/// prioridade pela distância, pan, liberação pelo ENDX) é o SPUGROUPTEST do emulador.
/// </summary>
public sealed partial class SpuGroupsTests
{
    [Fact]
    public void EverySoundHasAGroup()
    {
        Assert.Equal(GameSounds.GroupInterface, GameSounds.GroupOf("MENUMV"));
        Assert.Equal(GameSounds.GroupInterface, GameSounds.GroupOf("MENUOK"));
        Assert.Equal(GameSounds.GroupEnemies, GameSounds.GroupOf("CAO"));
        Assert.Equal(GameSounds.GroupEnemies, GameSounds.GroupOf("IMORTE"));
        Assert.Equal(GameSounds.GroupPlayer, GameSounds.GroupOf("TIRO"));
        Assert.Equal(GameSounds.GroupPlayer, GameSounds.GroupOf("PMAD"));
        Assert.Equal(GameSounds.GroupAmbience, GameSounds.GroupOf("TROVAO")); // susto (não é espaço de som)
        Assert.All(GameSounds.Slots, s => Assert.InRange(GameSounds.GroupOf(s.Id), 0, 4));
    }

    [Fact]
    public void GroupsCover24VoicesAndMatchTheGame()
    {
        int next = 0;
        foreach (var (first, count) in GameSounds.Groups)
        {
            Assert.Equal(next, first);
            Assert.True(count > 0);
            next = first + count;
        }
        Assert.Equal(24, next);
        string c = File.ReadAllText(Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "engines", "ps1", "src", "spu_audio.c"));
        int[] Table(string name) => FirstRe().Match(c[c.IndexOf(name, StringComparison.Ordinal)..]).Groups[1].Value
            .Split(',').Select(x => int.Parse(x.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal(GameSounds.Groups.Select(g => g.First), Table("s_group_first["));
        Assert.Equal(GameSounds.Groups.Select(g => g.Count), Table("s_group_size["));
    }

    [GeneratedRegex(@"\{\s*([0-9,\s]+)\}")]
    private static partial Regex FirstRe();
}
