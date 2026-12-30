using System.Globalization;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace Ps1Engine.Studio.Views;

/// <summary>Tela da aba 🤖 Produção IA; o DataContext é um <see cref="ViewModels.IaProducaoViewModel"/>.</summary>
public partial class IaProducaoPanel : UserControl
{
    private ViewModels.IaProducaoViewModel? _vm;

    public IaProducaoPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Ligar(DataContext as ViewModels.IaProducaoViewModel);
        // ícone e textura ampliados sem suavizar: cada pixel do PS1 aparece como um quadrado
        foreach (Image img in this.GetLogicalDescendants().OfType<Image>().Where(i => i.Classes.Contains("px")))
        {
            Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(img, Avalonia.Media.Imaging.BitmapInterpolationMode.None);
        }
    }
}

public partial class IaProducaoPanel
{
    /// <summary>O Viewport da prévia mostra a cena da prévia do ViewModel (não é uma propriedade de ligação do Avalonia).</summary>
    private void Ligar(ViewModels.IaProducaoViewModel? vm)
    {
        if (_vm != null) _vm.PropertyChanged -= OnVmChanged;
        _vm = vm;
        if (vm == null) return;
        vm.PropertyChanged += OnVmChanged;
        MostrarPrevia();
    }

    private void OnVmChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModels.IaProducaoViewModel.Previa)) MostrarPrevia();
    }

    private void MostrarPrevia()
    {
        if (this.FindControl<Viewport3DControl>("PreviewViewport") is not { } v || _vm == null) return;
        v.Scene = _vm.Previa ?? new Ps1Engine.Core.Scene.SceneDocument();
        v.FrameAll();
    }

    /// <summary>O Viewport da prévia (os testes conferem o que ele desenha).</summary>
    internal Viewport3DControl? Previa => this.FindControl<Viewport3DControl>("PreviewViewport");
}

/// <summary>Caminho de imagem → Bitmap (lido para a memória: o arquivo não fica preso e a etapa pode regravá-lo).</summary>
public sealed class PathToBitmapConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path || !File.Exists(path)) return null;
        try
        {
            using var ms = new MemoryStream(File.ReadAllBytes(path));
            return new Bitmap(ms);
        }
        catch (IOException)
        {
            return null;
        }
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
