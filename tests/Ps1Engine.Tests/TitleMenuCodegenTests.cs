using Ps1Engine.Core.Director;
using Xunit;

namespace Ps1Engine.Tests;

public class TitleMenuCodegenTests
{
    [Fact]
    public void ActionsUseTheGameEnumNamesNotTheStudioIndexes()
    {
        string c = TitleMenuCodegen.GenerateCSource(
            [new("NOVO JOGO", TitleMenuActionKind.NewGame, 2048, 1800, 0), new("SAIR \"JA\"", TitleMenuActionKind.Exit, 2048, 99999, 1)],
            "assets\\textures\\bg.tim", "f.tim", "c.vag", "k.vag");
        Assert.Contains("{ \"NOVO JOGO\", TITLE_MENU_ACTION_NEW_GAME, 2048, 1800, 0 },", c, StringComparison.Ordinal);
        Assert.Contains("TITLE_MENU_ACTION_EXIT, 2048, 32767, 1 }", c, StringComparison.Ordinal); // Q12 limitado a int16
        Assert.Contains("SAIR \\\"JA\\\"", c, StringComparison.Ordinal);
        Assert.Contains("\"assets/textures/bg.tim\"", c, StringComparison.Ordinal);
        Assert.Contains("g_TitleMenuButtonCount = 2;", c, StringComparison.Ordinal);
        Assert.DoesNotContain("TitleMenu_ExecuteAction", c, StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyMenuIsRejected()
    {
        Assert.Throws<ArgumentException>(() => TitleMenuCodegen.GenerateCSource([], "a", "b", "c", "d"));
    }
}
