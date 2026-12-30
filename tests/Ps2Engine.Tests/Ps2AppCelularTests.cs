using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Captura;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A frente de usabilidade de 21/10, item E: o app do celular na aba 📱 Captura (onde está o APK, se está velho, gerar e
/// instalar pelo cabo).
/// </summary>
[Collection("Ps2")]
public sealed class Ps2AppCelularTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2app_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2AppCelularTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [Fact]
    public void ApkIsOldWhenTheAppCodeChangedAfterIt()
    {
        string app = Path.Combine(_dir, "tools", "ps2_captura_android");
        string src = Path.Combine(app, "app", "src", "main", "java");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(app, "compilar.sh"), "#!/bin/sh\n");
        Assert.Equal(app, AppCelular.Pasta(Path.Combine(_dir, "tools")));
        string kt = Path.Combine(src, "Inicio.kt");
        File.WriteAllText(kt, "class Inicio");
        Assert.True(AppCelular.Desatualizado(app)); // sem APK
        Assert.Contains("Ainda não há APK", AppCelular.Estado(app), StringComparison.Ordinal);
        string apk = AppCelular.Apk(app);
        Directory.CreateDirectory(Path.GetDirectoryName(apk)!);
        File.WriteAllBytes(apk, new byte[2048]);
        File.SetLastWriteTimeUtc(kt, DateTime.UtcNow.AddHours(-2));
        File.SetLastWriteTimeUtc(apk, DateTime.UtcNow.AddHours(-1));
        Assert.False(AppCelular.Desatualizado(app));
        Assert.Contains("em dia", AppCelular.Estado(app), StringComparison.Ordinal);
        File.SetLastWriteTimeUtc(kt, DateTime.UtcNow); // o código mudou depois do APK
        Assert.True(AppCelular.Desatualizado(app));
        Assert.Contains("DESATUALIZADO", AppCelular.Estado(app), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void CaptureTabShowsWhereTheApkIsAndTheButtons()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoApp");
        var w = new Ps2Window(p, _f) { Width = 1400, Height = 860 };
        w.Show();
        w.FindControl<TabItem>("AbaModelos")!.IsSelected = true;
        w.GetLogicalDescendants().OfType<TabItem>().First(t => Equals(t.Header, "📱 Captura")).IsSelected = true;
        string estado = w.FindControl<TextBlock>("AppEstadoText")!.Text ?? "";
        Assert.True(estado.Contains("app-debug.apk", StringComparison.Ordinal) || estado.Contains("Ainda não há APK", StringComparison.Ordinal), estado);
        Assert.NotNull(w.FindControl<Button>("GerarApkBotao"));
        Assert.NotNull(w.FindControl<Button>("InstalarApkBotao"));
        Assert.NotNull(w.FindControl<Button>("PastaApkBotao"));
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "ps2_captura_app_celular.png"));
        w.Close();
    }
}
