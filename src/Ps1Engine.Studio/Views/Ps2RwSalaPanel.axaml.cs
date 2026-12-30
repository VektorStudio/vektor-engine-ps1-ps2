using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>A sub-aba 🧱 Sala RenderWare (HE16, ver <see cref="Ps2RwSalaViewModel"/>): liga a tela ao estado e abre os arquivos.</summary>
public partial class Ps2RwSalaPanel : UserControl
{
    private Ps2RwSalaViewModel? _vm;

    public Ps2RwSalaPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Ligar(DataContext as Ps2RwSalaViewModel);
        Vista.Clicou += (x, z, shift) => _vm?.CliqueVista(x, z, shift);
    }

    private void Ligar(Ps2RwSalaViewModel? vm)
    {
        if (_vm != null) _vm.VistaMudou -= Mostrar;
        _vm = vm;
        if (vm == null) return;
        vm.VistaMudou += Mostrar;
        Mostrar();
    }

    private void Mostrar()
    {
        if (_vm != null) Vista.Mostrar(_vm.Pontos);
    }

    private async Task Abrir(string titulo, string tipo, string[] padroes)
    {
        if (TopLevel.GetTopLevel(this) is not { } top || _vm == null) return;
        var arquivos = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = titulo,
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType(tipo) { Patterns = padroes }],
        });
        foreach (var a in arquivos)
            if (a.TryGetLocalPath() is { } p) _vm.Adicionar(p);
    }

    private async void OnAdicionarTxdClick(object? sender, RoutedEventArgs e) =>
        await Abrir("As texturas RenderWare da sala (.txd)", "Texturas RenderWare", ["*.txd"]);

    private async void OnAdicionarModeloClick(object? sender, RoutedEventArgs e) =>
        await Abrir("Os modelos RenderWare da sala (.dff ou .bsp)", "Modelos RenderWare", ["*.dff", "*.bsp"]);
}
