using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>A sub-aba 🖼 Fundo pré-renderizado (HE17, ver <see cref="Ps2FundoViewModel"/>): liga a tela ao estado e abre os arquivos.</summary>
public partial class Ps2FundoPanel : UserControl
{
    private Ps2FundoViewModel? _vm;

    public Ps2FundoPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Ligar(DataContext as Ps2FundoViewModel);
        Tela.Apertou += (px, py, direito, shift) => _vm?.Apertar(px, py, direito, shift);
        Tela.Moveu += (px, py, shift) => _vm?.Mover(px, py, shift);
        Tela.Soltou += (px, py) => _vm?.Soltar(px, py);
        Tela.Rodou += d => _vm?.Rodar(d);
        Tela.DuploClique += () => _vm?.Concluir();
        Tela.Religar += Mostrar;
    }

    private void Ligar(Ps2FundoViewModel? vm)
    {
        if (_vm != null)
        {
            _vm.PreviaMudou -= Mostrar;
            _vm.PropertyChanged -= Mudou;
        }
        _vm = vm;
        if (vm == null) return;
        vm.PreviaMudou += Mostrar;
        vm.PropertyChanged += Mudou;
        Mostrar();
    }

    private void Mudou(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Ps2FundoViewModel.TelaLarga)) Mostrar();
    }

    private void Mostrar()
    {
        if (_vm == null) return;
        Tela.TelaLarga = _vm.TelaLarga;
        Tela.Mostrar(_vm.Previa);
    }

    private async void OnAbrirImagemClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } top || _vm == null) return;
        var arquivos = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Imagem externa para o fundo",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Imagem") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp"] }],
        });
        if (arquivos.Count > 0 && arquivos[0].TryGetLocalPath() is { } p) _vm.AbrirImagem(p);
    }

    private async void OnAbrirCenaClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } top || _vm == null) return;
        var arquivos = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "A cena do fundo (o Blender renderiza com a câmera da engine)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Cena") { Patterns = ["*.blend", "*.glb", "*.gltf"] }],
        });
        if (arquivos.Count > 0 && arquivos[0].TryGetLocalPath() is { } p) _vm.AbrirCena(p);
    }
}
