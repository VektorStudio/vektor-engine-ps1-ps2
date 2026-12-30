using System.Runtime.InteropServices;

namespace Ps1Engine.Studio.Infra;

/// <summary>
/// Alerta nativo Win32 (MessageBoxW) usado quando o Avalonia ainda não subiu ou falhou fatalmente.
/// Em sistemas não-Windows apenas escreve no stderr.
/// </summary>
public static partial class AlertaNativoWindows
{
    private const uint MB_OK = 0x00000000;
    private const uint MB_ICONERROR = 0x00000010;
    private const uint MB_ICONWARNING = 0x00000030;
    private const uint MB_SETFOREGROUND = 0x00010000;

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    public static void ExibirErro(string titulo, string mensagem, bool aviso = false)
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine($"[{titulo}] {mensagem}");
            if (OperatingSystem.IsLinux()) ExibirNoLinux(titulo, mensagem, aviso);
            return;
        }
        try
        {
            uint flags = MB_OK | MB_SETFOREGROUND | (aviso ? MB_ICONWARNING : MB_ICONERROR);
            _ = MessageBoxW(IntPtr.Zero, mensagem, titulo, flags);
        }
        catch (Exception)
        {
            Console.Error.WriteLine($"[{titulo}] {mensagem}");
        }
    }

    /// <summary>
    /// No Linux (Debian, Ubuntu, Mint, Pop!_OS...): a mesma caixa de aviso, pelo zenity (GNOME/XFCE/Cinnamon), kdialog (KDE) ou
    /// xmessage (X11 puro), quando há tela gráfica. Sem tela, ou com VEKTOR_SEM_ALERTA_NATIVO=1 (testes), só o stderr.
    /// </summary>
    private static void ExibirNoLinux(string titulo, string mensagem, bool aviso)
    {
        if (Environment.GetEnvironmentVariable("VEKTOR_SEM_ALERTA_NATIVO") == "1") return;
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")) && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))) return;
        (string Programa, string[] Argumentos)[] opcoes =
        [
            ("zenity", [aviso ? "--warning" : "--error", "--no-markup", "--title=" + titulo, "--text=" + mensagem]),
            ("kdialog", [aviso ? "--sorry" : "--error", mensagem, "--title", titulo]),
            ("xmessage", ["-center", titulo + "\n\n" + mensagem]),
        ];
        foreach ((string programa, string[] argumentos) in opcoes)
        {
            string? exe = Ps1Engine.Core.Common.SistemaOperacional.EncontrarExecutavelNoPath(programa);
            if (exe == null) continue;
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
                foreach (string a in argumentos) psi.ArgumentList.Add(a);
                using System.Diagnostics.Process? p = System.Diagnostics.Process.Start(psi);
                p?.WaitForExit(120000);
                return;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Console.Error.WriteLine($"[{titulo}] {programa} falhou: {ex.Message}");
            }
        }
    }
}
