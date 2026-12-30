using Avalonia;
using Avalonia.Headless;
using Ps1Engine.Studio;
using Xunit;

[assembly: Avalonia.Headless.AvaloniaTestApplication(typeof(Ps2Engine.Tests.Ps2HeadlessApp))]
// DT-499: o Dispatcher da sessão headless é um só; um teste comum que toca o Studio em paralelo o recria sem o headless
// (o Ps2Tim2Tests caiu a 0,5 s da rodada, antes de qualquer janela)
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Ps2Engine.Tests;

/// <summary>O Studio sem janela de verdade para os testes da janela de PS2 (desenhando com o Skia, para as imagens).</summary>
public static class Ps2HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            // DT-499: a janela do PS2 lê os mapas depois de abrir; fechar espera a leitura, para o resto dela (os await na
            // interface) não cair no Dispatcher do teste seguinte, quando a sessão headless já reiniciou
            .AfterSetup(_ => Avalonia.Controls.Window.WindowClosedEvent.AddClassHandler<Ps1Engine.Studio.Views.Ps2Window>((w, _) => JanelaPs2Espera.Mapas(w)));
}

/// <summary>Os testes do PS2 rodam um de cada vez: o Play! e o PCSX2 precisam do processador e da placa de vídeo livres.</summary>
[CollectionDefinition("Ps2", DisableParallelization = true)]
public sealed class Ps2Grupo
{
}
