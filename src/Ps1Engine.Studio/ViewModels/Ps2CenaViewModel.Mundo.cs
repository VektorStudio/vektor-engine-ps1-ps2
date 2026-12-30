using System.Collections.ObjectModel;
using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// O mundo do jogo na 🏠 Cena (DT-403, 22/10): o que o script monta em cada sala (o <see cref="Ps2MapaJogo"/>, como na aba
/// 👾 Spawns), só para ver: o viewport troca para a sala do jogo, com as portas, as criaturas, o começo do jogador e os
/// spawns, e o "Ir para". Ao desligar, volta a sala do cena.json que estava aberta (a edição não muda: o que o script
/// põe não vai para o cena.json).
/// </summary>
public sealed partial class Ps2CenaViewModel
{
    /// <summary>Mostra o mundo do jogo no viewport (só ver) em vez da sala do cena.json.</summary>
    [ObservableProperty] private bool _verMundo;
    [ObservableProperty] private string _salaMundo = "";
    [ObservableProperty] private Ps2MapaDestino? _destinoMundo;
    [ObservableProperty] private string _mundoInfo = "";

    public ObservableCollection<string> SalasMundo { get; } = [];
    public ObservableCollection<Ps2MapaDestino> DestinosMundo { get; } = [];

    /// <summary>A sala do jogo no viewport (o terreno e os objetos que o script põe).</summary>
    public SceneDocument DocumentoMundo { get; private set; } = new();

    /// <summary>O viewport troca de cena: a do jogo (ligado) ou a do cena.json (desligado).</summary>
    public event Action? MundoTrocou;

    /// <summary>O "Ir para" do mundo pediu uma caixa (o espaço do Studio).</summary>
    public event Action<Vector3, Vector3>? IrParaMundo;

    private Ps2MapaJogo? _mapaMundo;
    private Ps2TerrenoDados? _terrenoMundo;
    private readonly Dictionary<string, SceneMesh?> _malhasMundo = new(StringComparer.Ordinal);
    private List<SpawnLinha> _spawnsMundo = [];

    /// <summary>Lê de novo o mundo do jogo (o script no Lua do PC, o terreno e o spawns.json).</summary>
    [RelayCommand]
    public void LerMundo()
    {
        var problemas = new List<string>();
        _mapaMundo = Ps2MapaJogo.Ler(Pasta, problemas);
        _terrenoMundo = Ps2Terreno.Ler(Pasta, problemas);
        try
        {
            _spawnsMundo = [.. Ps2Spawns.Ler(Pasta).Select(SpawnLinha.De)];
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
        {
            _spawnsMundo = [];
            problemas.Add($"O {Ps2Spawns.Arquivo} não abre: {e.Message}");
        }
        _malhasMundo.Clear();
        SalasMundo.Clear();
        foreach (string s in _mapaMundo?.Salas() ?? []) SalasMundo.Add(s);
        MundoInfo = (_mapaMundo == null ? "O mapa do script não foi lido. " : $"{SalasMundo.Count} sala(s) montadas pelo script. ") + string.Join(" ", problemas);
        string inicial = _mapaMundo?.Comeco is { } c && SalasMundo.Contains(c.Sala) ? c.Sala : SalasMundo.FirstOrDefault() ?? "";
        if (SalaMundo == inicial) AbrirSalaMundo();
        else SalaMundo = inicial;
    }

    partial void OnVerMundoChanged(bool value)
    {
        if (value && _mapaMundo == null) LerMundo();
        MundoTrocou?.Invoke();
    }

    partial void OnSalaMundoChanged(string value)
    {
        // 07/11 (C2): o combo põe nulo quando a sala escolhida sai da lista; nulo vira "" (antes o .Trim() derrubava o Studio)
        if (value is null)
        {
            SalaMundo = "";
            return;
        }
        AbrirSalaMundo();
    }

    private void AbrirSalaMundo()
    {
        DocumentoMundo = Ps2MapaVista.Montar(Pasta, SalaMundo, _mapaMundo, _salas, _terrenoMundo, _malhasMundo, out int faltaram);
        DestinosMundo.Clear();
        foreach (Ps2MapaDestino d in Ps2MapaVista.Destinos(SalaMundo, DocumentoMundo, _spawnsMundo, _mapaMundo)) DestinosMundo.Add(d);
        if (faltaram > 0) MundoInfo = $"⚠ {faltaram} objeto(s) da sala {SalaMundo} sem malha no projeto (não aparecem).";
        if (VerMundo) MundoTrocou?.Invoke();
    }

    /// <summary>As marcas da sala do jogo: as criaturas e os spawns, as portas e o começo do jogador.</summary>
    public List<ViewportOverlay> MarcasMundo() => Ps2MapaVista.Marcas(SalaMundo, _spawnsMundo, null, _mapaMundo);

    partial void OnDestinoMundoChanged(Ps2MapaDestino? value)
    {
        if (value != null) IrParaMundo?.Invoke(value.Min, value.Max);
    }
}
