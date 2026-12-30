using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.Director;

/// <summary>Ação de um botão do menu de título, na ordem da lista do Studio.</summary>
public enum TitleMenuActionKind
{
    NewGame = 0,
    LoadGame = 1,
    Options = 2,
    Credits = 3,
    Exit = 4,

    /// <summary>Sala de som: ouvir as músicas do jogo.</summary>
    SoundTest = 5,
}

/// <summary>Botão do menu de título (posições em Q12, relativas à tela).</summary>
public sealed record TitleMenuButton(string Label, TitleMenuActionKind Action, int PosXQ12, int PosYQ12, int TargetSceneId);

/// <summary>
/// Gera o <c>title_menu_data.c</c> do jogo (DT-11/DT-16), compatível com <c>include/title_menu_data.h</c>.
/// Antes o Studio gravava os números da lista dele (0 = Novo Jogo), mas no jogo 0 é TITLE_MENU_ACTION_NONE:
/// todas as ações saíam deslocadas. Também gerava um <c>TitleMenu_ExecuteAction</c> vazio; as ações são tratadas
/// pelo <c>main.c</c> do jogo.
/// </summary>
public static class TitleMenuCodegen
{
    private static readonly string[] s_actionNames =
        ["TITLE_MENU_ACTION_NEW_GAME", "TITLE_MENU_ACTION_LOAD_GAME", "TITLE_MENU_ACTION_OPTIONS", "TITLE_MENU_ACTION_CREDITS", "TITLE_MENU_ACTION_EXIT", "TITLE_MENU_ACTION_SOUND_TEST"];

    public static string GenerateCSource(IReadOnlyList<TitleMenuButton> buttons, string backgroundTim, string fontTim, string cursorSfx, string confirmSfx)
    {
        ArgumentNullException.ThrowIfNull(buttons);
        if (buttons.Count == 0)
        {
            throw new ArgumentException("O menu precisa de pelo menos um botão.", nameof(buttons));
        }
        var sb = new StringBuilder();
        sb.AppendLine("/* Gerado pelo PS1 Engine Studio (TitleMenuCodegen). Não edite à mão. */");
        sb.AppendLine("#include \"title_menu_data.h\"");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"const char g_MenuBackgroundTim[] = \"{Escape(backgroundTim)}\";");
        sb.AppendLine(CultureInfo.InvariantCulture, $"const char g_MenuFontTim[]       = \"{Escape(fontTim)}\";");
        sb.AppendLine(CultureInfo.InvariantCulture, $"const char g_MenuCursorSfx[]     = \"{Escape(cursorSfx)}\";");
        sb.AppendLine(CultureInfo.InvariantCulture, $"const char g_MenuConfirmSfx[]    = \"{Escape(confirmSfx)}\";");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"const uint32_t g_TitleMenuButtonCount = {buttons.Count};");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"const TitleMenuButtonEntry g_TitleMenuButtons[{buttons.Count}] = {{");
        for (int i = 0; i < buttons.Count; i++)
        {
            TitleMenuButton b = buttons[i];
            if (!Enum.IsDefined(b.Action))
            {
                throw new ArgumentException($"Ação inválida no botão {i + 1}.", nameof(buttons));
            }
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"    {{ \"{Escape(b.Label)}\", {s_actionNames[(int)b.Action]}, {Clamp16(b.PosXQ12)}, {Clamp16(b.PosYQ12)}, {Clamp16(b.TargetSceneId)} }}{(i == buttons.Count - 1 ? "" : ",")}");
        }
        sb.AppendLine("};");
        return sb.ToString();
    }

    private static int Clamp16(int v) => Math.Clamp(v, short.MinValue, short.MaxValue);

    private static string Escape(string s) =>
        (s ?? string.Empty).Replace("\\", "/", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
}
