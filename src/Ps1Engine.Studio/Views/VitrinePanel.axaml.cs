using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>Tela da aba 📣 Vitrine; o DataContext é um <see cref="VitrineViewModel"/>. Aqui só os diálogos de arquivo.</summary>
public partial class VitrinePanel : UserControl
{
    public VitrinePanel()
    {
        InitializeComponent();
        LostFocus += (_, _) => Vm?.Salvar();
    }

    private VitrineViewModel? Vm => DataContext as VitrineViewModel;

    private async void OnGravarClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.GravarAsync();
    }

    private async void OnMontarClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.MontarAsync();
    }

    private void OnAbrirClick(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { Saida.Length: > 0 } vm) return;
        try
        {
            Ps1Engine.Core.Common.SistemaOperacional.AbrirOuLancar(vm.Saida);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            vm.Status = "✖ não abriu o vídeo: " + ex.Message;
        }
    }

    private async void OnAdicionarClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        var arquivos = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Vídeos para a vitrine",
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("Vídeos") { Patterns = ["*.mp4", "*.mkv", "*.avi", "*.mov", "*.webm"] }],
        });
        foreach (string p in arquivos.Select(a => a.TryGetLocalPath()).OfType<string>()) Vm?.AdicionarVideo(p);
    }

    private async void OnMusicaClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        var arquivos = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "A música do vídeo",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Áudio") { Patterns = ["*.wav", "*.ogg", "*.mp3", "*.flac"] }],
        });
        if (arquivos.Count > 0 && arquivos[0].TryGetLocalPath() is { } p) Vm?.EscolherMusica(p);
    }
}
