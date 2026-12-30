using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// Lanterna do jogador (Roteiro do jogo) no padrão MVVM (T11.2): a tela (Views/FlashlightPanel.axaml) só liga os campos
/// a estas propriedades; aqui fica a regra — cada mudança vira um roteiro novo, gravado com a validação do roteiro, e o
/// painel volta a mostrar o que ficou gravado (uma mudança recusada some). Não depende da janela: os testes usam direto.
/// </summary>
public sealed partial class FlashlightViewModel : ObservableObject
{
    private readonly Func<GameFlowDef> _current;
    private readonly Func<GameFlowDef, string, bool> _save;
    private bool _loading;

    [ObservableProperty] private bool _enabled;
    [ObservableProperty] private bool _startOn;
    [ObservableProperty] private decimal? _range = 8;
    [ObservableProperty] private decimal? _angle = 40;
    [ObservableProperty] private decimal? _red = 255;
    [ObservableProperty] private decimal? _green = 236;
    [ObservableProperty] private decimal? _blue = 190;
    /// <summary>O estilo (FR3, 20/11/2026; o <c>flashlightStyle</c>): 0 = a clássica, 1 = presa ao tronco, com o brilho na lente.</summary>
    [ObservableProperty] private int _style;
    [ObservableProperty] private string _info = "";

    /// <summary>Os nomes dos estilos, na ordem do número gravado no roteiro.</summary>
    public static IReadOnlyList<string> Styles { get; } = ["A clássica (na mão)", "Presa ao tronco, com o brilho na lente"];

    /// <param name="current">o roteiro gravado agora</param>
    /// <param name="save">grava um roteiro novo (com a validação); devolve false se recusou</param>
    public FlashlightViewModel(Func<GameFlowDef> current, Func<GameFlowDef, string, bool> save)
    {
        _current = current ?? throw new ArgumentNullException(nameof(current));
        _save = save ?? throw new ArgumentNullException(nameof(save));
        Load();
    }

    /// <summary>Mostra o roteiro gravado (sem gravar nada).</summary>
    public void Load()
    {
        GameFlowDef f = _current();
        _loading = true;
        try
        {
            Enabled = f.FlashlightEnabled;
            StartOn = f.FlashlightStartOn;
            Range = (decimal)f.FlashlightRange;
            Angle = f.FlashlightAngle;
            int[] c = f.FlashlightColor is { Length: 3 } cc ? cc : [255, 236, 190];
            Red = c[0];
            Green = c[1];
            Blue = c[2];
            Style = f.FlashlightStyle is 0 or 1 ? f.FlashlightStyle : 0;
            Info = f.FlashlightEnabled
                ? "Custa CPU: cada vértice na tela passa pela conta do cone (~0,26 linha por triângulo; a regra de peso já soma). Alcance menor = mais barato."
                : "Desligada: o jogo não tem lanterna e não paga nada.";
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Grava o que está nos campos. Devolve false se o roteiro recusou (os campos voltam ao gravado).</summary>
    public bool Apply()
    {
        GameFlowDef next = _current().Clone();
        next.FlashlightEnabled = Enabled;
        next.FlashlightStartOn = StartOn;
        next.FlashlightRange = (float)(Range ?? 8);
        next.FlashlightAngle = (int)(Angle ?? 40);
        next.FlashlightColor = [(int)(Red ?? 255), (int)(Green ?? 236), (int)(Blue ?? 190)];
        next.FlashlightStyle = Style;
        bool ok = _save(next, next.FlashlightEnabled
            ? string.Create(CultureInfo.InvariantCulture, $"lanterna {next.FlashlightRange:0.#} m, {next.FlashlightAngle}°")
            : "sem lanterna");
        Load();
        return ok;
    }

    /// <summary>Muda vários campos de uma vez sem gravar (quem chama decide quando gravar com <see cref="Apply"/>).</summary>
    public void Set(bool enabled, double range, int angle)
    {
        _loading = true;
        try
        {
            Enabled = enabled;
            Range = (decimal)range;
            Angle = angle;
        }
        finally
        {
            _loading = false;
        }
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_loading && e.PropertyName != nameof(Info)) Apply();
    }
}
