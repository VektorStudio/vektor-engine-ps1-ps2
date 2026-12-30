using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Ps1Engine.Studio.Play;

/// <summary>
/// O encaixe da tela do jogo no Linux (DT-85), pelo X11 (a libX11 do sistema): acha a janela do emulador pela
/// propriedade <c>_NET_WM_PID</c> (o número do processo, que o Qt do DuckStation grava), tira-a da moldura do
/// gerenciador de janelas e a põe dentro da janela nativa do Studio com <c>XReparentWindow</c>. Uma janela dentro de
/// outra janela que não é a raiz não tem moldura (quem desenha a borda é o gerenciador, só nas janelas da raiz).
/// <para>Usa uma conexão própria com o servidor X (a janela do Avalonia é do mesmo servidor, o número dela vale em
/// qualquer conexão) e uma trava, porque a busca roda fora da linha da interface. Os erros do X (uma janela que fechou
/// no meio) seriam fatais com o tratador padrão da libX11: um tratador próprio só os anota.</para>
/// </summary>
internal static partial class X11Windows
{
    private const string Lib = "libX11.so.6";
    private const int IsViewable = 2;
    // (as funções do X que devolvem um int sem significado, como o XMapWindow, estão declaradas sem retorno)
    private const nint AnyPropertyType = 0;

    private static readonly object Trava = new();
    private static nint _dpy;
    private static bool _tentou;
    private static XErrorHandler? _tratador; // guardado: o X chama o ponteiro depois

    private delegate int XErrorHandler(nint dpy, nint evento);

    [StructLayout(LayoutKind.Sequential)]
    private struct XWindowAttributes
    {
        public int X, Y, Width, Height, BorderWidth, Depth;
        public nint Visual, Root;
        public int Class, BitGravity, WinGravity, BackingStore;
        public nuint BackingPlanes, BackingPixel;
        public int SaveUnder;
        public nint Colormap;
        public int MapInstalled, MapState;
        public nint AllEventMasks, YourEventMask, DoNotPropagateMask;
        public int OverrideRedirect;
        public nint Screen;
    }

    [LibraryImport(Lib)] private static partial nint XOpenDisplay(nint name);
    [LibraryImport(Lib)] private static partial nint XDefaultRootWindow(nint dpy);
    [LibraryImport(Lib)] private static partial nint XSetErrorHandler(nint handler); // devolve o tratador anterior
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] private static partial nint XInternAtom(nint dpy, string name, int onlyIfExists);
    [LibraryImport(Lib)] private static partial int XQueryTree(nint dpy, nint w, out nint root, out nint parent, out nint children, out uint n);
    [LibraryImport(Lib)] private static partial int XGetWindowAttributes(nint dpy, nint w, out XWindowAttributes a);
    [LibraryImport(Lib)]
    private static partial int XGetWindowProperty(nint dpy, nint w, nint prop, nint offset, nint length, int delete, nint type,
        out nint actualType, out int actualFormat, out nuint nItems, out nuint bytesAfter, out nint data);
    [LibraryImport(Lib)] private static partial void XFree(nint data);
    [LibraryImport(Lib)] private static partial void XReparentWindow(nint dpy, nint w, nint parent, int x, int y);
    [LibraryImport(Lib)] private static partial void XMoveResizeWindow(nint dpy, nint w, int x, int y, uint wd, uint h);
    [LibraryImport(Lib)] private static partial void XMapWindow(nint dpy, nint w);
    [LibraryImport(Lib)] private static partial void XUnmapWindow(nint dpy, nint w);
    [LibraryImport(Lib)] private static partial void XSync(nint dpy, int discard);
    [LibraryImport(Lib)] private static partial nint XCreateSimpleWindow(nint dpy, nint parent, int x, int y, uint w, uint h, uint borda, nuint corBorda, nuint fundo);
    [LibraryImport(Lib)] private static partial void XDestroyWindow(nint dpy, nint w);

    /// <summary>O Studio roda num servidor X (no Wayland, pelo XWayland) e a libX11 abriu.</summary>
    public static bool Disponivel
    {
        get
        {
            if (!OperatingSystem.IsLinux() || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))) return false;
            lock (Trava) return Abrir() != 0;
        }
    }

    private static nint Abrir()
    {
        if (_dpy != 0 || _tentou) return _dpy;
        _tentou = true;
        try
        {
            _dpy = XOpenDisplay(0);
            if (_dpy != 0)
            {
                _tratador = (_, _) => 0;
                _ = XSetErrorHandler(Marshal.GetFunctionPointerForDelegate(_tratador));
            }
        }
        catch (DllNotFoundException)
        {
            _dpy = 0;
        }
        return _dpy;
    }

    /// <summary>As janelas filhas de <paramref name="w"/> (vazio se ela não existe mais).</summary>
    private static List<nint> Filhas(nint dpy, nint w, out nint pai)
    {
        var r = new List<nint>();
        pai = 0;
        if (XQueryTree(dpy, w, out _, out pai, out nint lista, out uint n) == 0) return r;
        for (int i = 0; i < n; i++) r.Add(Marshal.ReadIntPtr(lista, i * IntPtr.Size));
        if (lista != 0) XFree(lista);
        return r;
    }

    /// <summary>O número do processo gravado na janela (_NET_WM_PID), ou -1.</summary>
    private static long Pid(nint dpy, nint w, nint atomo)
    {
        if (XGetWindowProperty(dpy, w, atomo, 0, 1, 0, AnyPropertyType, out _, out int formato, out nuint n, out _, out nint dados) != 0)
            return -1;
        try
        {
            // o formato 32 do X volta como "long" do C (8 bytes no Linux de 64 bits)
            return formato == 32 && n >= 1 && dados != 0 ? Marshal.ReadIntPtr(dados) : -1;
        }
        finally
        {
            if (dados != 0) XFree(dados);
        }
    }

    /// <summary>A maior janela visível do processo (a tela do jogo), esperando até <paramref name="timeout"/>.</summary>
    public static nint FindMainWindow(Process p, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout && !p.HasExited)
        {
            nint achada = 0;
            lock (Trava)
            {
                nint dpy = Abrir();
                if (dpy == 0) return 0;
                nint atomo = XInternAtom(dpy, "_NET_WM_PID", 1);
                if (atomo != 0)
                {
                    var janelas = new List<(nint Janela, long Pid, int Largura, int Altura, bool Visivel)>();
                    var fila = new Queue<nint>([XDefaultRootWindow(dpy)]);
                    while (fila.Count > 0 && janelas.Count < 20000)
                    {
                        nint w = fila.Dequeue();
                        foreach (nint f in Filhas(dpy, w, out _))
                        {
                            fila.Enqueue(f);
                            long pid = Pid(dpy, f, atomo);
                            if (pid >= 0 && XGetWindowAttributes(dpy, f, out XWindowAttributes a) != 0)
                                janelas.Add((f, pid, a.Width, a.Height, a.MapState == IsViewable));
                        }
                    }
                    achada = Escolher(janelas, p.Id);
                }
            }
            if (achada != 0) return achada;
            Thread.Sleep(100);
        }
        return 0;
    }

    /// <summary>A regra da escolha (separada para o teste): a janela visível de maior área do processo, maior que 64x64.</summary>
    internal static nint Escolher(IEnumerable<(nint Janela, long Pid, int Largura, int Altura, bool Visivel)> janelas, int pid)
    {
        nint melhor = 0;
        long area = 0;
        foreach (var j in janelas)
        {
            if (j.Pid != pid || !j.Visivel) continue;
            long a = (long)j.Largura * j.Altura;
            if (a > area)
            {
                area = a;
                melhor = j.Janela;
            }
        }
        return area > 64 * 64 ? melhor : 0;
    }

    /// <summary>Põe <paramref name="child"/> dentro de <paramref name="parent"/>, ocupando w x h.</summary>
    public static bool Embed(nint child, nint parent, int w, int h)
    {
        lock (Trava)
        {
            nint dpy = Abrir();
            if (dpy == 0) return false;
            // sai da moldura do gerenciador primeiro (escondida), depois entra na janela do Studio
            XUnmapWindow(dpy, child);
            XSync(dpy, 0);
            XReparentWindow(dpy, child, parent, 0, 0);
            XMoveResizeWindow(dpy, child, 0, 0, (uint)Math.Max(1, w), (uint)Math.Max(1, h));
            XMapWindow(dpy, child);
            XSync(dpy, 0);
            Filhas(dpy, child, out nint pai);
            return pai == parent;
        }
    }

    /// <summary>Tira a janela do jogo de dentro do Studio e a esconde (o jogo continua rodando).</summary>
    public static void Unembed(nint child)
    {
        lock (Trava)
        {
            nint dpy = Abrir();
            if (dpy == 0 || !Existe(dpy, child)) return;
            XUnmapWindow(dpy, child);
            XReparentWindow(dpy, child, XDefaultRootWindow(dpy), 0, 0);
            XSync(dpy, 0);
        }
    }

    public static void Show(nint w)
    {
        lock (Trava)
        {
            nint dpy = Abrir();
            if (dpy == 0) return;
            XMapWindow(dpy, w);
            XSync(dpy, 0);
        }
    }

    public static void Resize(nint child, int w, int h)
    {
        lock (Trava)
        {
            nint dpy = Abrir();
            if (dpy == 0 || !Existe(dpy, child)) return;
            XMoveResizeWindow(dpy, child, 0, 0, (uint)Math.Max(1, w), (uint)Math.Max(1, h));
            XSync(dpy, 0);
        }
    }

    public static bool IsWindow(nint w)
    {
        lock (Trava)
        {
            nint dpy = Abrir();
            return dpy != 0 && Existe(dpy, w);
        }
    }

    public static nint GetParent(nint w)
    {
        lock (Trava)
        {
            nint dpy = Abrir();
            if (dpy == 0) return 0;
            Filhas(dpy, w, out nint pai);
            return pai;
        }
    }

    private static bool Existe(nint dpy, nint w) => w != 0 && XGetWindowAttributes(dpy, w, out _) != 0;

    /// <summary>Uma janela simples na raiz para receber o jogo fora do Avalonia (o teste de encaixe).</summary>
    public static nint CreateHostWindow(int w, int h)
    {
        lock (Trava)
        {
            nint dpy = Abrir();
            if (dpy == 0) return 0;
            nint j = XCreateSimpleWindow(dpy, XDefaultRootWindow(dpy), 0, 0, (uint)w, (uint)h, 0, 0, 0);
            XMapWindow(dpy, j);
            XSync(dpy, 0);
            return j;
        }
    }

    public static void DestroyHostWindow(nint w)
    {
        lock (Trava)
        {
            nint dpy = Abrir();
            if (dpy == 0 || w == 0) return;
            XDestroyWindow(dpy, w);
            XSync(dpy, 0);
        }
    }
}
