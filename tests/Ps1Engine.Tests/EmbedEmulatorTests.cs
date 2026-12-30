using System.Diagnostics;
using Ps1Engine.Core.Build;
using Ps1Engine.Studio.Play;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Aba ▶ Jogar: a janela do jogo do DuckStation encaixada numa janela nativa (o que o EmulatorHost faz dentro do
/// Studio). Abre o DuckStation de verdade com o disco do MeuJogoPS1 (-fastboot -nogui), encaixa, confere que virou
/// filha da janela, que o emulador continua rodando e que o jogo segue rodando (o log do emulador recebe as linhas do jogo
/// depois do encaixe: pelo menos 20 linhas dos autotestes). Precisa do Windows, do DuckStation e de um disco compilado; sem eles, o teste não prova nada
/// e diz isso (não finge).
/// </summary>
public sealed class EmbedEmulatorTests
{
    [Fact]
    [Trait("Category", "Integration")]
    public void DuckStationWindowIsEmbeddedAndTheGameRuns()
    {
        string emu = Environment.GetEnvironmentVariable("PS1_DUCKSTATION")
            ?? Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "", "Programs", "DuckStation", "duckstation-qt-x64-ReleaseLTCG.exe");
        string cue = Path.Combine(WorldRoomsCodegenTests.RepoRoot(), "projects", "MeuJogoPS1", "output", "game.cue");
        if (!OperatingSystem.IsWindows() || !File.Exists(emu) || !File.Exists(cue))
        {
            Assert.False(NativeWindows.Supported && File.Exists(emu) && File.Exists(cue)); // não roda: não há o que provar aqui
            return;
        }
        nint host = NativeWindows.CreateHostWindow(660, 520);
        Assert.NotEqual(0, host);
        var log = new EmulatorLog();
        log.SkipToEnd();
        var psi = new ProcessStartInfo(emu) { UseShellExecute = false };
        foreach (string a in new[] { "-fastboot", "-nogui", "--", cue }) psi.ArgumentList.Add(a);
        using Process p = Process.Start(psi)!;
        try
        {
            // 60 s (eram 30): com a máquina ocupada pelo gate dotnet o DuckStation passou dos 30 s para abrir a janela
            // (12/11/2026); sozinho, o teste passa em segundos
            nint game = NativeWindows.FindMainWindow(p, TimeSpan.FromSeconds(60));
            Assert.NotEqual(0, game);
            Assert.True(NativeWindows.Embed(game, host, 640, 480));
            Assert.Equal(host, NativeWindows.GetParent(game));
            // o jogo continua rodando encaixado: o que ele imprime DEPOIS do encaixe (os autotestes do começo do jogo)
            log.ReadNew(); // o que veio antes do encaixe não conta
            var after = new List<string>();
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < TimeSpan.FromSeconds(30) && after.Count < 20)
            {
                after.AddRange(log.ReadNew());
                Thread.Sleep(250);
            }
            Assert.False(p.HasExited);
            Assert.True(after.Count >= 20, $"{after.Count} linhas do jogo depois do encaixe: " + string.Join(" | ", after.Take(5)));
            Assert.Equal(host, NativeWindows.GetParent(game)); // continua encaixada
        }
        finally
        {
            if (!p.HasExited) p.Kill(true);
            NativeWindows.DestroyHostWindow(host);
        }
    }
}
