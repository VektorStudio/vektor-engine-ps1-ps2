using System;
using System.Runtime.InteropServices;

namespace Ps1Engine.Core.Common;

/// <summary>
/// Opções do diálogo de confirmação de fechamento da engine.
/// </summary>
public enum CloseChoice
{
    Save,      // "Salvar": Salva todas as edições, consolida arquivos e fecha
    Discard,   // "Não Salvar": Descarta alterações recentes e fecha imediatamente
    Cancel     // "Cancelar": Aborta a ação de fechar e mantém na interface
}

/// <summary>
/// Gerenciador de confirmação de encerramento da engine (Capítulo 4).
/// Intercepta fechamento da janela e coordena persistência/descarte/cancelamento.
/// </summary>
public static class CloseConfirmationManager
{
    private const uint MbYesNoCancel = 0x00000003;
    private const uint MbIconWarning = 0x00000030;
    private const int IdYes = 6;
    private const int IdNo = 7;
    private const int IdCancel = 2;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "MessageBoxW", SetLastError = true)]
    private static extern int MessageBoxW(IntPtr hWnd, string lpText, string lpCaption, uint uType);

    /// <summary>
    /// Exibe uma caixa de diálogo nativa do sistema operacional (Win32 MessageBoxW) se suportado.
    /// </summary>
    public static CloseChoice ShowNativeMessageBox(string projectName, IntPtr? parentHwnd = null)
    {
        if (!OperatingSystem.IsWindows())
        {
            return CloseChoice.Cancel;
        }

        string caption = "Vektor Engine - Confirmação de Fechamento";
        string text = $"O projeto '{projectName}' possui alterações não consolidadas em disco.\n\n" +
                      "• Clique em 'Sim' para SALVAR todas as alterações e fechar.\n" +
                      "• Clique em 'Não' para DESCARTAR as alterações e fechar imediatamente.\n" +
                      "• Clique em 'Cancelar' para continuar editando na engine.";

        try
        {
            int result = MessageBoxW(parentHwnd ?? IntPtr.Zero, text, caption, MbYesNoCancel | MbIconWarning);
            return result switch
            {
                IdYes => CloseChoice.Save,
                IdNo => CloseChoice.Discard,
                _ => CloseChoice.Cancel
            };
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // sem a caixa de diálogo nativa (fora do Windows): na dúvida, não fecha
            return CloseChoice.Cancel;
        }
    }
}
