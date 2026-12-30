using System.Diagnostics;
using Ps1Engine.Studio.Play;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O encaixe da tela do jogo no Linux pelo X11 (DT-85, <see cref="X11Windows"/>). A regra de escolher a janela do processo
/// roda em todo sistema. O encaixe de verdade precisa de um servidor X (DISPLAY) e do python3: um processo à parte abre
/// uma janela com o _NET_WM_PID dele (como o Qt do DuckStation faz), o Studio a acha pelo número do processo, a põe dentro
/// de uma janela própria, muda o tamanho e a tira de volta. No Windows esta parte não prova nada e diz isso.
/// </summary>
public sealed class EncaixeX11Tests
{
    [Fact]
    public void TheBiggestVisibleWindowOfTheProcessIsChosen()
    {
        var janelas = new List<(nint, long, int, int, bool)>
        {
            (10, 42, 1, 1, true),        // a janela do grupo do Qt (pequena)
            (11, 42, 640, 480, false),   // escondida
            (12, 42, 320, 240, true),
            (13, 7, 1920, 1080, true),   // de outro processo
            (14, 42, 660, 520, true),    // a tela do jogo
        };
        Assert.Equal(14, X11Windows.Escolher(janelas, 42));
        Assert.Equal(0, X11Windows.Escolher(janelas, 99));
        Assert.Equal(0, X11Windows.Escolher([(20, 5, 60, 60, true)], 5)); // até 64x64 não é a tela do jogo
    }

    // a janela "do jogo": um processo python3 que abre uma janela X com o _NET_WM_PID dele e espera
    private const string Janela = """
import ctypes, os, time
x = ctypes.CDLL("libX11.so.6")
x.XOpenDisplay.restype = ctypes.c_void_p
x.XDefaultRootWindow.restype = ctypes.c_ulong
x.XDefaultRootWindow.argtypes = [ctypes.c_void_p]
x.XCreateSimpleWindow.restype = ctypes.c_ulong
x.XCreateSimpleWindow.argtypes = [ctypes.c_void_p, ctypes.c_ulong, ctypes.c_int, ctypes.c_int, ctypes.c_uint, ctypes.c_uint, ctypes.c_uint, ctypes.c_ulong, ctypes.c_ulong]
x.XInternAtom.restype = ctypes.c_ulong
x.XInternAtom.argtypes = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_int]
x.XChangeProperty.argtypes = [ctypes.c_void_p, ctypes.c_ulong, ctypes.c_ulong, ctypes.c_ulong, ctypes.c_int, ctypes.c_int, ctypes.c_void_p, ctypes.c_int]
x.XMapWindow.argtypes = [ctypes.c_void_p, ctypes.c_ulong]
x.XSync.argtypes = [ctypes.c_void_p, ctypes.c_int]
d = x.XOpenDisplay(None)
w = x.XCreateSimpleWindow(d, x.XDefaultRootWindow(d), 0, 0, 400, 300, 0, 0, 0xFF0000)
pid = ctypes.c_long(os.getpid())
x.XChangeProperty(d, w, x.XInternAtom(d, b"_NET_WM_PID", 0), 6, 32, 0, ctypes.byref(pid), 1)
x.XMapWindow(d, w)
x.XSync(d, 0)
print("JANELA", w, flush=True)
time.sleep(60)
""";

    [Fact]
    [Trait("Category", "Integration")]
    public void AnXWindowOfAnotherProcessIsReparentedIntoTheHostAndBack()
    {
        if (!X11Windows.Disponivel)
        {
            // sem servidor X (o Windows desta máquina): não há o que provar aqui
            Assert.False(OperatingSystem.IsLinux() && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")));
            return;
        }
        var psi = new ProcessStartInfo("python3") { UseShellExecute = false, RedirectStandardOutput = true };
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add(Janela);
        using Process p = Process.Start(psi)!;
        nint host = NativeWindows.CreateHostWindow(660, 520);
        try
        {
            Assert.NotEqual(0, host);
            Assert.StartsWith("JANELA", p.StandardOutput.ReadLine());
            nint jogo = NativeWindows.FindMainWindow(p, TimeSpan.FromSeconds(20));
            Assert.NotEqual(0, jogo);
            Assert.True(NativeWindows.Embed(jogo, host, 640, 480));
            Assert.Equal(host, NativeWindows.GetParent(jogo));
            NativeWindows.Resize(jogo, 320, 240);
            Assert.True(NativeWindows.IsWindow(jogo));
            // trocar de aba: sai do Studio (escondida, o processo segue) e volta
            NativeWindows.Unembed(jogo);
            Assert.NotEqual(host, NativeWindows.GetParent(jogo));
            Assert.False(p.HasExited);
            Assert.True(NativeWindows.Embed(jogo, host, 640, 480));
            Assert.Equal(host, NativeWindows.GetParent(jogo));
        }
        finally
        {
            if (!p.HasExited) p.Kill(true);
            NativeWindows.DestroyHostWindow(host);
        }
    }
}
