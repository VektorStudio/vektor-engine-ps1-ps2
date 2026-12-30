using Avalonia.Controls;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>Tela da aba 📜 Scripts; o DataContext é um <see cref="ScriptsViewModel"/>.</summary>
public partial class ScriptsPanel : UserControl
{
    public ScriptsPanel()
    {
        InitializeComponent();
        AjudaTexto.Text = ScriptsViewModel.Ajuda;
    }
}
