using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Ps1Engine.Core.Audio;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>Aba Sons pela interface: catálogo filtrado, trocar o som de um espaço, prévia do PS1, salvar e converter.</summary>
[Collection("Studio")]
public sealed class SoundsUiTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;
    private readonly string _library;

    public SoundsUiTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
        _library = GameSoundsTests.FakeLibrary();
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        try
        {
            CliContractsTests.DeleteTempProject(_project);
            Directory.Delete(Path.GetDirectoryName(_library)!, true);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [AvaloniaFact]
    public void CatalogFiltersChangeASlotPreviewAndBuild()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        w.UseSoundLibrary(_library);
        Assert.Equal(GameSoundsTests.LibraryDefaults + 4 + SoundSynth.Presets.Length, w.SoundLibraryItems.Count); // + os sintetizados

        // filtro por família
        var fam = w.FindControl<ComboBox>("SndCategory")!;
        fam.SelectedItem = "Guitarra";
        Assert.Single(w.SoundLibraryShown);
        fam.SelectedIndex = 0;
        w.FindControl<TextBox>("SndSearch")!.Text = "acidic";
        Avalonia.Threading.Dispatcher.UIThread.RunJobs(); // o TextChanged chega pela fila da interface
        Assert.Single(w.SoundLibraryShown);

        // o baixo "acidic" vira o som do tiro
        var slots = w.FindControl<ListBox>("SndSlots")!;
        slots.SelectedIndex = Array.FindIndex(GameSounds.Slots, s => s.Id == "TIRO");
        w.FindControl<ListBox>("SndList")!.SelectedIndex = 0;
        Assert.True(w.UseSelectedSampleForSlot());
        Assert.Equal("bass_synth/acidic.wav", w.GameSoundsFile!.Slots["TIRO"].Sample);

        // prévia do PS1: WAV de 22050 Hz com 0,5 s (a duração do espaço do tiro)
        byte[] wav = w.Ps1PreviewWav()!;
        Assert.Equal(22050, BitConverter.ToInt32(wav, 24));
        Assert.InRange(BitConverter.ToInt32(wav, 40) / 2, (int)(0.49 * 22050), (int)(0.51 * 22050) + 28);

        // volume inválido é recusado; válido grava
        w.FindControl<TextBox>("SndSlotVolume")!.Text = "150";
        Assert.False(w.ApplySlotFields());
        w.FindControl<TextBox>("SndSlotVolume")!.Text = "60";
        Assert.True(w.ApplySlotFields());

        Assert.True(w.SaveAndBuildSounds());
        Assert.Equal(60, SoundsFile.LoadOrDefaults(_project).Slots["TIRO"].Volume);
        Assert.True(File.Exists(GameSounds.VagPath(_project, "TIRO")));
        Assert.Contains("{ \"TIRO\", ", File.ReadAllText(Path.Combine(_project, "src", "sound_bank_data.c")));

        // foto da aba
        w.SelectMainTab("🔊 Sons"); // dentro da etapa Som (DSU8)
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        string? dir = Environment.GetEnvironmentVariable("VP_SHOTS");
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir ?? Path.GetTempPath(), "sons_aba.png"));
        w.Close();
    }
}
