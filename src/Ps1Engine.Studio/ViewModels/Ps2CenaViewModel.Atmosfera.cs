using CommunityToolkit.Mvvm.ComponentModel;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// A neblina e a lanterna de cada sala na 🏠 Cena do PS2 (o porte da atmosfera por sala do PS1, 07/11): o que vale ao
/// entrar na sala, gravado no cena.json e gerado como ps2.neblina e ps2.lanterna na cena_sala.
/// </summary>
public sealed partial class Ps2CenaViewModel
{
    /// <summary>A neblina ao entrar: 0 = não mexe (a da sala anterior ou a do script), 1 = liga, 2 = desliga.</summary>
    public static IReadOnlyList<string> ModosNeblina { get; } = ["não mexe (a da sala anterior)", "liga nesta sala", "desliga nesta sala"];
    /// <summary>A lanterna ao entrar: 0 = não mexe, 1 = liga, 2 = desliga.</summary>
    public static IReadOnlyList<string> ModosLanterna { get; } = ["não mexe", "liga ao entrar", "desliga ao entrar"];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeblinaLigada))]
    private int _neblinaModo;

    /// <summary>A sala liga a neblina (os campos de distância e cor aparecem).</summary>
    public bool NeblinaLigada => NeblinaModo == 1;
    [ObservableProperty] private double _neblinaPerto = 3;
    [ObservableProperty] private double _neblinaLonge = 7;
    [ObservableProperty] private double _neblinaR = 0.6;
    [ObservableProperty] private double _neblinaG = 0.65;
    [ObservableProperty] private double _neblinaB = 0.7;
    [ObservableProperty] private int _lanternaModo;
    /// <summary>A música ao entrar: "" não mexe, "-" para, ou o nome da faixa.</summary>
    [ObservableProperty] private string _musicaSala = "";

    /// <summary>As escolhas da música da sala: não mexe, para, e as faixas de assets/musica.</summary>
    public List<string> MusicasDaSala =>
        ["", "-", .. Ps1Engine.Core.Ps2.Ps2Musica.Faixas(Pasta).Select(f => System.IO.Path.GetFileNameWithoutExtension(f))];

    private bool _carregandoAtmosfera;

    /// <summary>Lê da sala aberta (chamado ao abrir a sala).</summary>
    private void CarregarAtmosfera(SalaCena? s)
    {
        _carregandoAtmosfera = true;
        try
        {
            NeblinaModo = s == null || s.NeblinaLonge == 0 ? 0 : s.NeblinaLonge > 0 ? 1 : 2;
            if (s is { NeblinaLonge: > 0 })
            {
                NeblinaPerto = s.NeblinaPerto;
                NeblinaLonge = s.NeblinaLonge;
            }
            if (s is { NeblinaCor.Length: 3 })
            {
                NeblinaR = s.NeblinaCor[0];
                NeblinaG = s.NeblinaCor[1];
                NeblinaB = s.NeblinaCor[2];
            }
            LanternaModo = s == null || s.Lanterna == 0 ? 0 : s.Lanterna > 0 ? 1 : 2;
            MusicaSala = s?.Musica ?? "";
        }
        finally
        {
            _carregandoAtmosfera = false;
        }
    }

    private void GuardarAtmosfera()
    {
        if (_carregandoAtmosfera || Atual is not { } s) return;
        s.NeblinaPerto = (float)NeblinaPerto;
        s.NeblinaLonge = NeblinaModo switch { 1 => (float)Math.Max(NeblinaLonge, 0.1), 2 => -1f, _ => 0f };
        s.NeblinaCor = [(float)Math.Clamp(NeblinaR, 0, 1), (float)Math.Clamp(NeblinaG, 0, 1), (float)Math.Clamp(NeblinaB, 0, 1)];
        s.Lanterna = LanternaModo switch { 1 => 1, 2 => -1, _ => 0 };
        s.Musica = (MusicaSala ?? "").Trim();
        Validar();
    }

    partial void OnNeblinaModoChanged(int value) => GuardarAtmosfera();
    partial void OnNeblinaPertoChanged(double value) => GuardarAtmosfera();
    partial void OnNeblinaLongeChanged(double value) => GuardarAtmosfera();
    partial void OnNeblinaRChanged(double value) => GuardarAtmosfera();
    partial void OnNeblinaGChanged(double value) => GuardarAtmosfera();
    partial void OnNeblinaBChanged(double value) => GuardarAtmosfera();
    partial void OnLanternaModoChanged(int value) => GuardarAtmosfera();
    partial void OnMusicaSalaChanged(string value) => GuardarAtmosfera();
}
