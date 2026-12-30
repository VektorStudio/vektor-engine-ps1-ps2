using System.ComponentModel;
using System.Globalization;
using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// Girar os selecionados por graus (painel de propriedades do Viewport), no padrão MVVM (T11.2): eixo X/Y/Z, a caixa
/// de 0 a 360° (põe todos no ângulo digitado) e os botões −90°/−1°/+1°/+90° (somam). Quem gira é a cena da janela
/// (SceneDocument.RotateSelected, com desfazer), recebida como função; a tela é Views/RotatePanel.axaml.
/// </summary>
public sealed partial class RotateViewModel : ObservableObject
{
    private readonly Func<int, float, bool, int> _rotate;
    private readonly Func<(int Count, Vector3? Degrees)> _selection;
    private readonly Action<string>? _status;
    private bool _loading;

    public static IReadOnlyList<string> AxisNames { get; } = ["X", "Y", "Z"];

    [ObservableProperty] private int _axisIndex = 1;
    [ObservableProperty] private decimal? _angle = 0;
    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private string _info = "";

    /// <param name="rotate">gira os selecionados (eixo, graus, absoluto) e devolve quantos giraram</param>
    /// <param name="selection">quantos estão selecionados e o ângulo (graus) do ativo ou do primeiro</param>
    /// <param name="status">mensagem para a barra de status (opcional)</param>
    public RotateViewModel(Func<int, float, bool, int> rotate, Func<(int Count, Vector3? Degrees)> selection, Action<string>? status = null)
    {
        _rotate = rotate ?? throw new ArgumentNullException(nameof(rotate));
        _selection = selection ?? throw new ArgumentNullException(nameof(selection));
        _status = status;
        Refresh();
    }

    /// <summary>A caixa mostra o ângulo do objeto ativo (ou do primeiro selecionado) no eixo escolhido.</summary>
    public void Refresh()
    {
        (int count, Vector3? deg) = _selection();
        _loading = true;
        try
        {
            HasSelection = count > 0;
            if (deg is { } d)
            {
                float v = AxisIndex == 0 ? d.X : AxisIndex == 1 ? d.Y : d.Z;
                Angle = (decimal)SceneDocument.WrapDegrees(v);
            }
            Info = count == 0 ? "Selecione um ou mais objetos para girar." : $"{count} selecionado(s): cada um gira em volta do próprio centro.";
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Gira os selecionados (absoluto: todos no ângulo; senão soma). Devolve quantos giraram.</summary>
    public int Rotate(float degrees, bool absolute)
    {
        int n = _rotate(AxisIndex, degrees, absolute);
        if (n == 0)
        {
            Info = "Selecione um ou mais objetos para girar.";
            return 0;
        }
        char axis = "XYZ"[Math.Clamp(AxisIndex, 0, 2)];
        _status?.Invoke(absolute
            ? string.Create(CultureInfo.InvariantCulture, $"✔ {n} objeto(s) em {degrees:0.#}° no eixo {axis} (Ctrl+Z desfaz).")
            : string.Create(CultureInfo.InvariantCulture, $"✔ {n} objeto(s) girados {degrees:+0.#;-0.#}° no eixo {axis} (Ctrl+Z desfaz)."));
        Refresh();
        return n;
    }

    /// <summary>Botões −90°/−1°/+1°/+90°: o parâmetro é o número de graus ("−1", "+90"...).</summary>
    [RelayCommand]
    private void Step(string degrees) =>
        Rotate(float.Parse(degrees.Replace('−', '-'), NumberStyles.Float, CultureInfo.InvariantCulture), absolute: false);

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_loading) return;
        if (e.PropertyName == nameof(AxisIndex)) Refresh();
        else if (e.PropertyName == nameof(Angle) && Angle is { } a) Rotate((float)a, absolute: true);
    }
}
