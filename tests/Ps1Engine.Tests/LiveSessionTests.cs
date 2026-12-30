using System.Buffers.Binary;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Atualização ao vivo (LiveSession): a pasta do PC recebe só o que mudou e a versão sobe; o EVENTOS.BIN tem o formato
/// que o script_vm.c lê; a configuração do DuckStation é guardada e devolvida. O jogo de verdade (PCDrv, recarga da sala e
/// dos scripts sem reiniciar) é o gate "hotreload" (HOTRELOADTEST).
/// </summary>
[Collection("Studio")]
public sealed class LiveSessionTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public LiveSessionTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        try
        {
            CliContractsTests.DeleteTempProject(_project);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [Fact]
    public void UpdateCopiesWhatChangedAndBumpsTheVersion()
    {
        LiveUpdateResult a = LiveSession.Update(_project);
        Assert.True(a.Ok, string.Join("; ", a.Problems));
        Assert.Equal(1, a.Version);
        string vivo = LiveSession.VivoDir(_project);
        Assert.Contains(a.Changed, c => c.StartsWith("ASSETS/MODELS/", StringComparison.Ordinal));
        Assert.Contains(a.Changed, c => c.StartsWith("ASSETS/TEXTURES/", StringComparison.Ordinal));
        Assert.Contains(LiveSession.ScriptsFile, a.Changed);
        Assert.Equal("1", File.ReadAllText(Path.Combine(vivo, LiveSession.VersionFile)));
        // nada mudou: nenhum arquivo, mas a versão sobe (o jogo recarrega do mesmo jeito)
        LiveUpdateResult b = LiveSession.Update(_project);
        Assert.Empty(b.Changed);
        Assert.Equal(2, b.Version);
        // um script novo: só o EVENTOS.BIN muda
        File.WriteAllText(Path.Combine(_project, ScriptCompiler.FileName), "quando sinal 5\n  ligar_flag 3\n");
        LiveUpdateResult c = LiveSession.Update(_project);
        Assert.Equal([LiveSession.ScriptsFile], c.Changed);
        Assert.Equal(ScriptCompiler.Blob(ScriptCompiler.Compile("quando sinal 5\n  ligar_flag 3\n")), File.ReadAllBytes(Path.Combine(vivo, LiveSession.ScriptsFile)));
        // script com erro: não manda nada e diz a linha
        File.WriteAllText(Path.Combine(_project, ScriptCompiler.FileName), "quando sinal 5\n  voar\n");
        LiveUpdateResult d = LiveSession.Update(_project);
        Assert.False(d.Ok);
        Assert.Contains(d.Problems, p => p.Contains("linha 2", StringComparison.Ordinal));
        Assert.Equal(3, LiveSession.ReadVersion(vivo));
    }

    [Fact]
    public void BlobHasTheLayoutTheVmReads()
    {
        CompiledScript s = ScriptCompiler.Compile("quando entrar_sala 2\n  som SINO\nquando sinal 9\n  mensagem \"OLÁ\"\n");
        byte[] b = ScriptCompiler.Blob(s);
        Assert.Equal("PSCR"u8.ToArray(), b[..4]);
        Assert.Equal(1, b[4]);
        Assert.Equal(2, BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(6)));
        Assert.Equal((uint)s.Code.Length, BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(8)));
        Assert.Equal(s.Strings.Count, BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(12)));
        Assert.Equal((ushort)ScriptEvent.Sinal, BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(16 + 8)));
        Assert.Equal(9, BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(16 + 8 + 2)));
        Assert.Equal((uint)s.Handlers[1].Offset, BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(16 + 8 + 4)));
        int code = 16 + 2 * 8;
        Assert.Equal(s.Code, b[code..(code + s.Code.Length)]);
        int str = code + (s.Code.Length + 3) / 4 * 4;
        string tail = Encoding.UTF8.GetString(b, str, b.Length - str);
        Assert.Equal("SINO\0OLÁ\0", tail);
    }

    [Fact]
    public void EmulatorSettingsAreKeptAndGivenBack()
    {
        string dir = Path.Combine(Path.GetTempPath(), "gs_" + Guid.NewGuid().ToString("N"));
        string ini = Path.Combine(dir, "MAINEXE.ini");
        try
        {
            // sem arquivo antes: liga cria o nosso; parar apaga
            LiveSession.EnablePcDrv(Path.Combine(dir, "vivo"), ini);
            Assert.Contains("[PCDrv]\nEnabled = true", File.ReadAllText(ini), StringComparison.Ordinal);
            LiveSession.DisablePcDrv(ini);
            Assert.False(File.Exists(ini));
            // com o arquivo da pessoa: guardado e devolvido igual
            File.WriteAllText(ini, "[GPU]\nResolutionScale = 4\n");
            LiveSession.EnablePcDrv(Path.Combine(dir, "vivo"), ini);
            Assert.Contains("Root = ", File.ReadAllText(ini), StringComparison.Ordinal);
            LiveSession.DisablePcDrv(ini);
            Assert.Equal("[GPU]\nResolutionScale = 4\n", File.ReadAllText(ini));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [AvaloniaFact]
    public void StudioHasTheButtonsAndDoesNothingWhenNotLive()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal("🔴 Ao vivo", w.FindControl<Button>("LiveToggleButton")!.Content);
        Assert.False(w.FindControl<Button>("LiveUpdateButton")!.IsEnabled);
        Assert.False(w.LiveRunning);
        Assert.Null(w.LiveUpdateAsync().GetAwaiter().GetResult());
        w.Close();
    }
}
