using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// DSU2 (16/11/2026, docs/ANALISE_UX_STUDIO.md): a janela do PS2 não tinha o Ctrl+S. Agora o atalho grava o projeto,
/// pelo mesmo comando do botão 💾 Salvar.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2AtalhoSalvarTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2ctrls_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2AtalhoSalvarTests() => Directory.CreateDirectory(_dir);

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

    [AvaloniaFact]
    public void CtrlSGravaOProjeto()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoCtrlS");
        var w = new Ps2Window(p, _f) { Width = 1400, Height = 860 };
        w.Show();
        KeyBinding? atalho = w.KeyBindings.FirstOrDefault(k => k.Gesture == new KeyGesture(Key.S, KeyModifiers.Control));
        Assert.NotNull(atalho);
        Assert.NotNull(atalho!.Command);
        string json = Directory.GetFiles(p, "ps2projeto.json", SearchOption.AllDirectories).First();
        DateTime antes = DateTime.UtcNow.AddMinutes(-10);
        File.SetLastWriteTimeUtc(json, antes);
        Assert.True(atalho.Command.CanExecute(atalho.CommandParameter));
        atalho.Command.Execute(atalho.CommandParameter);
        Assert.True(File.GetLastWriteTimeUtc(json) > antes, "o Ctrl+S não gravou o ps2projeto.json");
        w.Close();
    }
}
