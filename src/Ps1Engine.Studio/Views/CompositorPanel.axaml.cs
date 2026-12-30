using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// Tela da aba 🎼 Compositor; o DataContext é um <see cref="CompositorViewModel"/>. Aqui só ficam o diálogo do MIDI e o
/// piano-roll ligado ao ViewModel (que começa no dó 4, no meio).
/// </summary>
public partial class CompositorPanel : UserControl
{
    public CompositorPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            Piano.Vm = DataContext as CompositorViewModel;
            // a rolagem começa perto do dó 4 (as notas do meio)
            Dispatcher.UIThread.Post(() => RolagemPiano.Offset = new Avalonia.Vector(0, (PianoRoll.NotaAlta - 72) * PianoRoll.AlturaLinha));
        };
    }

    private async void OnMidiClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } top || DataContext is not CompositorViewModel vm) return;
        var arquivos = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Um arquivo MIDI para virar a partitura",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("MIDI") { Patterns = ["*.mid", "*.midi"] }],
        });
        if (arquivos.Count > 0 && arquivos[0].TryGetLocalPath() is { } p) vm.ImportarMidi(p);
    }
}
