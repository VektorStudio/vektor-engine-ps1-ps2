using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using EngineTests.Comum;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Temas;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A janela do PS2 responde (auditoria de 07/11/2026): o Salvar leva os painéis, o selo marca o que não foi salvo, o status
/// dos painéis chega ao rodapé, o jogo.lua editado fora não é apagado e todo tema desenha a janela.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2JanelaVivaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2viva_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2JanelaVivaTests() => Directory.CreateDirectory(_dir);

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

    private (Ps2Window W, Ps2ProjetoViewModel Vm, string Pasta) Abrir()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoVivo");
        var w = new Ps2Window(p, _f) { Width = 1400, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return (w, (Ps2ProjetoViewModel)w.DataContext!, p);
    }

    [AvaloniaFact]
    public void SaveCarriesThePanelsThatChanged()
    {
        var (w, vm, p) = Abrir();
        var spawns = (Ps2SpawnsViewModel)w.FindControl<Ps2SpawnsPanel>("SpawnsPanel")!.DataContext!;
        Assert.False(spawns.TemMudanca);
        spawns.Pontos.Add(new SpawnLinha { Nome = "guarda", Sala = "sala1", Tipo = "inimigo" });
        Assert.True(spawns.TemMudanca);
        vm.Salvar();
        Assert.False(spawns.TemMudanca);
        Assert.Contains("guarda", File.ReadAllText(Path.Combine(p, Ps2Spawns.Arquivo)), StringComparison.Ordinal);
        w.Close();
    }

    [AvaloniaFact]
    public void AnOptionChangeIsMarkedAndSavingClearsIt()
    {
        var (w, vm, _) = Abrir();
        Assert.False(vm.TemMudanca);
        vm.Multitap = !vm.Multitap;
        Assert.True(vm.TemMudanca);
        vm.Salvar();
        Assert.False(vm.TemMudanca);
        Assert.Contains("Compilar", vm.Status, StringComparison.Ordinal);
        w.Close();
    }

    [AvaloniaFact]
    public void APanelStatusReachesTheFooter()
    {
        var (w, vm, _) = Abrir();
        var cena = (Ps2CenaViewModel)w.FindControl<Ps2CenaPanel>("CenaPanel")!.DataContext!;
        cena.Status = "✔ teste do rodapé";
        Assert.Equal("✔ teste do rodapé", vm.Status);
        w.Close();
    }

    [AvaloniaFact]
    public void AnOutsideEditToTheScriptIsNotLost()
    {
        var (w, vm, p) = Abrir();
        string arq = Path.Combine(p, "scripts", "jogo.lua");
        vm.Salvar();
        File.WriteAllText(arq, "-- de fora\n");
        vm.Salvar();
        Assert.Equal("-- de fora\n", vm.Script);
        Assert.Equal("-- de fora\n", File.ReadAllText(arq));
        // os dois mudaram: a versão de fora fica no .bak
        File.WriteAllText(arq, "-- de fora 2\n");
        vm.Script = "-- do editor\n";
        vm.Salvar();
        Assert.Equal("-- do editor\n", File.ReadAllText(arq));
        Assert.Equal("-- de fora 2\n", File.ReadAllText(arq + ".bak"));
        w.Close();
    }

    [AvaloniaFact]
    public async Task TheComposerPutsAMidiInTheGameAndTheBuildSeesIt()
    {
        var (w, _, p) = Abrir();
        CompositorViewModel c = w.CompositorVm!;
        Assert.True(c.Ps2);
        c.Ler();
        // a música vira a faixa com o nome dela (o que o ps2.musica pede); um nome que não serve de faixa é recusado
        c.Nome = "Tema Um!";
        await c.PorNoJogo();
        Assert.StartsWith("✖", c.Status, StringComparison.Ordinal);
        c.Nome = "tema1";
        await c.PorNoJogo();
        string mid = Path.Combine(p, Ps2Musica.PastaMusica, "tema1.mid");
        Assert.True(File.Exists(mid), c.Status);
        Assert.Equal("MThd", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(mid), 0, 4));
        Assert.Contains("tema1", Ps2Musica.Faixas(p).Select(Path.GetFileNameWithoutExtension));
        Assert.Contains("ps2.musica(\"tema1\")", c.Status, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(p, "music.json")));
        w.Close();
    }

    /// <summary>O Editor de som do PS2 grava o .vag que o build leva (assets/sons) e guarda o .wav editável fora dele.</summary>
    [AvaloniaFact]
    public void TheSoundEditorSavesAVagTheGameTakes()
    {
        var (w, _, p) = Abrir();
        string wav = Path.Combine(_dir, "bip.wav");
        var pcm = new short[44100 / 4];
        for (int i = 0; i < pcm.Length; i++) pcm[i] = (short)(8000 * Math.Sin(i * 2 * Math.PI * 440 / 44100));
        File.WriteAllBytes(wav, Ps1Engine.Core.Audio.SomEditavel.Wav(pcm, 44100));
        var vm = new EditorSomViewModel(p) { Ps2 = true };
        Assert.Equal("Editor de som (PS2)", vm.Titulo);
        vm.Abrir(wav);
        vm.Nome = "bip";
        Assert.True(vm.Salvar(), vm.Status);
        Assert.Contains("bip", Ps2Projeto.ListarSons(p));
        Assert.True(File.Exists(Path.Combine(p, EditorSomViewModel.PastaEditorPs2, "bip.wav")));
        Assert.False(File.Exists(Path.Combine(p, Ps2Projeto.PastaSons, "bip.wav")));
        // acima da taxa dos efeitos o build guardaria um som maior que o necessário: o VAG sai na taxa dos efeitos
        byte[] vag = File.ReadAllBytes(Path.Combine(p, Ps2Projeto.PastaSons, "bip.vag"));
        Assert.Equal(Ps2Projeto.TaxaEfeitos, (vag[16] << 24) | (vag[17] << 16) | (vag[18] << 8) | vag[19]);
        vm.Dispose();
        w.Close();
    }

    [AvaloniaFact]
    public void TheSpritesTabUsesThePs2Limits()
    {
        var (w, _, _) = Abrir();
        SpritesViewModel s = w.SpritesVm!;
        Assert.True(s.Ps2);
        Assert.False(s.MostraSalas);
        s.Ler();
        s.NovoNome = "brilho";
        Assert.DoesNotContain("PS1", s.Info, StringComparison.Ordinal);
        w.Close();
    }

    [Fact]
    public void TheLogFilterKeepsWhatWasAskedFor()
    {
        const string log = "  make all\n! faltou\n  main.c: error: x\nPS2ENGINE:FRAME 10\nPS2ENGINE:ERR_VRAM 3\n";
        Assert.Equal(log, Ps2ProjetoViewModel.LogFiltrado(log, 0));
        Assert.Equal("! faltou\n  main.c: error: x\nPS2ENGINE:ERR_VRAM 3", Ps2ProjetoViewModel.LogFiltrado(log, 1));
        Assert.Equal("PS2ENGINE:FRAME 10\nPS2ENGINE:ERR_VRAM 3", Ps2ProjetoViewModel.LogFiltrado(log, 2));
    }

    [Theory]
    [InlineData("32", 3 * 640 * 448 * 4)]
    [InlineData("16", 3 * 640 * 448 * 2)]
    public void TheVramMapAddsUpToTheFourMegabytesOfTheGs(string tela, int telas)
    {
        List<Ps2HardwarePanel.FaixaVram> f = Ps2HardwarePanel.Faixas(tela, 100_000);
        Assert.Equal(Ps2HardwarePanel.VramBytes, f.Sum(x => x.Bytes));
        Assert.Equal(telas, f.Take(3).Sum(x => x.Bytes));
        Assert.Equal(100_000, f[3].Bytes);
        // textura demais não estoura o mapa: o resto vai pelo anel
        List<Ps2HardwarePanel.FaixaVram> cheio = Ps2HardwarePanel.Faixas(tela, 10_000_000);
        Assert.Equal(Ps2HardwarePanel.VramBytes, cheio.Sum(x => x.Bytes));
        Assert.Equal(0, cheio[4].Bytes);
    }

    [AvaloniaFact]
    public void ThePortedPanelsAndTheHardwareTabOpen()
    {
        var (w, _, _) = Abrir();
        foreach (string aba in new[] { "AbaSpritesQuadros", "AbaCompositor", "AbaVitrine", "AbaHardware" })
        {
            TabItem t = w.FindControl<TabItem>(aba)!;
            ((TabControl)t.Parent!).SelectedItem = t;
            ((TabItem)((TabControl)t.Parent!).Parent!).IsSelected = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(t.IsSelected, aba);
        }
        w.Close();
    }

    [AvaloniaFact]
    public void EveryThemeDrawsTheWindowWithItsOwnBackground()
    {
        var (w, _, _) = Abrir();
        string? saida = Environment.GetEnvironmentVariable("TEMAS_SAIDA");
        try
        {
            foreach (TemaVisual t in Tema.Todos)
            {
                Tema.Aplicar(t.Id);
                Dispatcher.UIThread.RunJobs();
                Avalonia.Media.Imaging.Bitmap? quadro = w.CaptureRenderedFrame();
                Assert.NotNull(quadro);
                if (saida != null)
                {
                    Directory.CreateDirectory(saida);
                    quadro!.Save(Path.Combine(saida, $"ps2_{t.Id}.png"));
                }
            }
        }
        finally
        {
            Tema.Aplicar("classico");
        }
        w.Close();
    }
}
