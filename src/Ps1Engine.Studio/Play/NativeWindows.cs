using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Ps1Engine.Studio.Play;

/// <summary>
/// Encaixar a janela do jogo do DuckStation dentro do Studio (Windows): acha a janela da tela do jogo pelo processo
/// (com <c>-nogui</c> o DuckStation abre só ela), tira a borda e a torna filha de uma janela do Studio. O emulador não
/// é modificado nem distribuído: é o que a pessoa instalou, rodando como programa à parte. No Linux com X11 (DT-85) cada
/// função passa para o <see cref="X11Windows"/>; nos outros sistemas o jogo fica numa janela à parte.
/// </summary>
internal static partial class NativeWindows
{
    private const int GWL_STYLE = -16;
    private const long WS_CHILD = 0x40000000L, WS_VISIBLE = 0x10000000L, WS_POPUP = 0x80000000L, WS_CAPTION = 0x00C00000L;
    private const long WS_THICKFRAME = 0x00040000L, WS_SYSMENU = 0x00080000L, WS_MINIMIZEBOX = 0x00020000L, WS_MAXIMIZEBOX = 0x00010000L;

    public static bool Supported => OperatingSystem.IsWindows() || X11Windows.Disponivel;

    /// <summary>O encaixe vai pelo X11 (Linux) e não pela API do Windows.</summary>
    private static bool X11 => !OperatingSystem.IsWindows() && X11Windows.Disponivel;

    private delegate bool EnumProc(nint hwnd, nint lparam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumWindows(EnumProc cb, nint lparam);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint hwnd, out uint pid);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint hwnd);

    [LibraryImport("user32.dll", EntryPoint = "IsWindow")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowWin(nint hwnd);

    [LibraryImport("user32.dll", EntryPoint = "GetParent")]
    private static partial nint GetParentWin(nint hwnd);

    public static bool IsWindow(nint hwnd) => X11 ? X11Windows.IsWindow(hwnd) : OperatingSystem.IsWindows() && IsWindowWin(hwnd);

    public static nint GetParent(nint hwnd) => X11 ? X11Windows.GetParent(hwnd) : OperatingSystem.IsWindows() ? GetParentWin(hwnd) : 0;

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint SetParent(nint child, nint parent);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint hwnd, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial nint SetWindowLongPtr(nint hwnd, int index, nint value);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MoveWindow(nint hwnd, int x, int y, int w, int h, [MarshalAs(UnmanagedType.Bool)] bool repaint);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint hwnd, out Rect r);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    /// <summary>A maior janela visível do processo (a tela do jogo), esperando até <paramref name="timeout"/>.</summary>
    public static nint FindMainWindow(Process p, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(p);
        if (X11) return X11Windows.FindMainWindow(p, timeout);
        if (!OperatingSystem.IsWindows()) return 0;
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout && !p.HasExited)
        {
            nint best = 0;
            long bestArea = 0;
            uint pid = (uint)p.Id;
            EnumWindows((h, _) =>
            {
                GetWindowThreadProcessId(h, out uint wp);
                if (wp == pid && IsWindowVisible(h) && GetWindowRect(h, out Rect r))
                {
                    long area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
                    if (area > bestArea)
                    {
                        bestArea = area;
                        best = h;
                    }
                }
                return true;
            }, 0);
            if (best != 0 && bestArea > 64 * 64) return best;
            Thread.Sleep(100);
        }
        return 0;
    }

    /// <summary>Torna <paramref name="child"/> filha de <paramref name="parent"/>, sem borda, ocupando w x h.</summary>
    public static bool Embed(nint child, nint parent, int w, int h)
    {
        if (!Supported || child == 0 || parent == 0) return false;
        if (X11) return X11Windows.Embed(child, parent, w, h);
        long style = GetWindowLongPtr(child, GWL_STYLE);
        style &= ~(WS_POPUP | WS_CAPTION | WS_THICKFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX);
        style |= WS_CHILD | WS_VISIBLE;
        SetWindowLongPtr(child, GWL_STYLE, (nint)style);
        if (SetParent(child, parent) == 0 && Marshal.GetLastWin32Error() != 0) return false;
        MoveWindow(child, 0, 0, Math.Max(1, w), Math.Max(1, h), true);
        ShowWindow(child, 5); // SW_SHOW (pode ter sido escondida pelo Unembed)
        return GetParent(child) == parent;
    }

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowEx(int ex, string cls, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint param);

    [LibraryImport("user32.dll", EntryPoint = "DestroyWindow")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindowNative(nint hwnd);

    /// <summary>Uma janela nativa simples (classe STATIC) para receber o jogo fora do Avalonia (o teste de encaixe).</summary>
    public static nint CreateHostWindow(int w, int h) =>
        X11 ? X11Windows.CreateHostWindow(w, h) : OperatingSystem.IsWindows() ? CreateWindowEx(0, "STATIC", "ps1engine-encaixe", 0x00CF0000, 0, 0, w, h, 0, 0, 0, 0) : 0;

    public static void DestroyHostWindow(nint hwnd)
    {
        if (X11) X11Windows.DestroyHostWindow(hwnd);
        else if (OperatingSystem.IsWindows() && hwnd != 0) DestroyWindowNative(hwnd);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hwnd, int cmd);

    /// <summary>
    /// Desencaixa e esconde a janela do jogo (o jogo continua rodando): antes de a janela do Studio que a recebe ser
    /// destruída (trocar de aba destrói a janela nativa, e destruir a mãe destrói as filhas, fechando o emulador).
    /// </summary>
    public static void Unembed(nint child)
    {
        if (!Supported || child == 0 || !IsWindow(child)) return;
        if (X11)
        {
            X11Windows.Unembed(child);
            return;
        }
        ShowWindow(child, 0); // SW_HIDE
        SetParent(child, 0);
    }

    public static void Show(nint hwnd)
    {
        if (X11) X11Windows.Show(hwnd);
        else if (Supported && hwnd != 0) ShowWindow(hwnd, 5); // SW_SHOW
    }

    public static void Resize(nint child, int w, int h)
    {
        if (X11) X11Windows.Resize(child, w, h);
        else if (Supported && child != 0 && IsWindow(child)) MoveWindow(child, 0, 0, Math.Max(1, w), Math.Max(1, h), true);
    }
}
