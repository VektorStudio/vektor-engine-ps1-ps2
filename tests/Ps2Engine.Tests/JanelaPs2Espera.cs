using System.Diagnostics;
using Avalonia.Threading;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A janela do PS2 lê os mapas do jogo (o Lua do PC) depois de abrir, sem travar a interface (A17). O teste que confere
/// os Spawns ou as Cinemáticas espera essa leitura terminar, rodando a fila da interface enquanto isso.
/// </summary>
internal static class JanelaPs2Espera
{
    public static void Mapas(Ps2Window w)
    {
        var relogio = Stopwatch.StartNew();
        while (!w.MapasLidos.IsCompleted && relogio.Elapsed < TimeSpan.FromSeconds(90))
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
        Dispatcher.UIThread.RunJobs();
        Assert.True(w.MapasLidos.IsCompleted, "a leitura dos mapas do jogo não terminou em 90 s");
        w.MapasLidos.GetAwaiter().GetResult(); // o erro da leitura, se houve, aparece aqui
    }
}
