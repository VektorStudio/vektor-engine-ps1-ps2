using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace Ps1Engine.Studio.Play;

/// <summary>
/// O lugar da tela do jogo na aba ▶ Jogar: uma janela nativa do Avalonia (NativeControlHost) onde a janela do
/// DuckStation é encaixada (<see cref="NativeWindows.Embed"/>) e acompanha o tamanho. Fora do Windows não encaixa.
/// </summary>
public sealed class EmulatorHost : NativeControlHost
{
    private nint _host;
    private nint _child;

    /// <summary>A janela nativa onde o jogo entra (0 até o controle aparecer na tela).</summary>
    public nint HostHandle => _host;

    /// <summary>A janela do jogo encaixada (0 = nenhuma).</summary>
    public nint Child => _child;

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        IPlatformHandle h = base.CreateNativeControlCore(parent);
        _host = h.Handle;
        if (_child != 0)
        {
            // voltou para a aba: encaixa de novo o jogo que estava escondido
            (int w, int hh) = PixelSize();
            NativeWindows.Embed(_child, _host, w, hh);
        }
        return h;
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        // trocar de aba destrói esta janela: o jogo sai antes (escondido, rodando), senão o Windows o destruiria junto
        NativeWindows.Unembed(_child);
        _host = 0;
        base.DestroyNativeControlCore(control);
    }

    /// <summary>Encaixa a janela do jogo. False se não deu (outro sistema, sem janela nativa ainda).</summary>
    public bool Attach(nint child)
    {
        if (_host == 0 || child == 0) return false;
        (int w, int h) = PixelSize();
        if (!NativeWindows.Embed(child, _host, w, h)) return false;
        _child = child;
        return true;
    }

    /// <summary>O jogo fechou: esquece a janela dele.</summary>
    public void Detach() => _child = 0;

    private (int, int) PixelSize()
    {
        double s = VisualRoot?.RenderScaling ?? 1;
        return ((int)(Bounds.Width * s), (int)(Bounds.Height * s));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BoundsProperty && _child != 0)
        {
            (int w, int h) = PixelSize();
            NativeWindows.Resize(_child, w, h);
        }
    }
}
