using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// Neblina em imagem da sala (painel da sala no Viewport), no padrão MVVM (T11.2): a tela (Views/FogImagePanel.axaml)
/// só liga os campos; aqui fica a regra — cada mudança vira uma <see cref="WorldFogImageDef"/>, validada e gravada na
/// sala do Viewport, e o painel volta a mostrar o que ficou gravado (uma mudança recusada some). Sem sala aberta, o
/// painel fica desligado.
/// </summary>
public sealed partial class FogImageViewModel : ObservableObject
{
    private readonly Func<WorldFogImageDef?> _current;
    private readonly Func<WorldFogImageDef, bool> _save;
    private bool _loading;

    public static IReadOnlyList<string> BlendNames { get; } = ["meia (translúcida)", "soma (fumaça clara)", "subtrai (sombra)", "quarto (névoa leve)"];

    [ObservableProperty] private bool _hasRoom;
    [ObservableProperty] private bool _enabled;
    [ObservableProperty] private int _blendIndex = 3;
    [ObservableProperty] private decimal? _speedU;
    [ObservableProperty] private decimal? _speedV;
    [ObservableProperty] private decimal? _red = 128;
    [ObservableProperty] private decimal? _green = 128;
    [ObservableProperty] private decimal? _blue = 128;

    /// <param name="current">a neblina em imagem da sala do Viewport, ou null sem sala aberta</param>
    /// <param name="save">valida e grava na sala; false se recusou</param>
    public FogImageViewModel(Func<WorldFogImageDef?> current, Func<WorldFogImageDef, bool> save)
    {
        _current = current ?? throw new ArgumentNullException(nameof(current));
        _save = save ?? throw new ArgumentNullException(nameof(save));
        Load();
    }

    /// <summary>Mostra a sala aberta (sem gravar nada).</summary>
    public void Load()
    {
        WorldFogImageDef? f = _current();
        _loading = true;
        try
        {
            HasRoom = f != null;
            f ??= new WorldFogImageDef();
            Enabled = f.Enabled;
            BlendIndex = (int)f.Blend;
            SpeedU = (decimal)f.SpeedU;
            SpeedV = (decimal)f.SpeedV;
            int[] c = f.Color is { Length: 3 } cc ? cc : [128, 128, 128];
            Red = c[0];
            Green = c[1];
            Blue = c[2];
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Grava o que está nos campos na sala. False se recusou (valor inválido) ou não há sala.</summary>
    public bool Apply()
    {
        if (_current() == null)
        {
            Load();
            return false;
        }
        var f = new WorldFogImageDef
        {
            Enabled = Enabled,
            Blend = (FogImageBlend)Math.Max(0, BlendIndex),
            SpeedU = (float)(SpeedU ?? 0),
            SpeedV = (float)(SpeedV ?? 0),
            Color = [(int)(Red ?? 128), (int)(Green ?? 128), (int)(Blue ?? 128)],
        };
        bool ok = _save(f);
        Load();
        return ok;
    }

    /// <summary>Muda vários campos de uma vez sem gravar (quem chama decide quando gravar com <see cref="Apply"/>).</summary>
    public void Set(bool on, int blend, double su, double sv)
    {
        _loading = true;
        try
        {
            Enabled = on;
            BlendIndex = blend;
            SpeedU = (decimal)su;
            SpeedV = (decimal)sv;
        }
        finally
        {
            _loading = false;
        }
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_loading && e.PropertyName != nameof(HasRoom)) Apply();
    }
}
