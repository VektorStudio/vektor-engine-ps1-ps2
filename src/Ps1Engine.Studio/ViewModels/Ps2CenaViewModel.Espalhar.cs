using System.Globalization;
using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// Espalhar objetos na sala aberta da 🏠 Cena (GP2, 16/11/2026; <see cref="Ps2Espalhar"/>): os objetos escolhidos, a
/// quantidade, a distância entre eles, a inclinação e a faixa de altura do chão, a distância da estrada do terreno, a
/// escala e a semente. Os objetos entram como um grupo só no desfazer (Ctrl+Z tira todos), assentados pelo chão mais
/// baixo debaixo da base de cada um, longe das portas, dos itens, dos gatilhos e dos spawns da sala, dos lugares planos do
/// terreno e dos objetos que já estão nela.
/// </summary>
public sealed partial class Ps2CenaViewModel
{
    [ObservableProperty] private string _espModelos = "";
    [ObservableProperty] private decimal _espQuantidade = 12;
    [ObservableProperty] private decimal _espDistancia = 2;
    [ObservableProperty] private decimal _espInclinacao = 20;
    [ObservableProperty] private string _espAlturaMin = "";
    [ObservableProperty] private string _espAlturaMax = "";
    [ObservableProperty] private decimal _espLongeEstrada = 2;
    [ObservableProperty] private decimal _espEscalaMin = 0.85m;
    [ObservableProperty] private decimal _espEscalaMax = 1.15m;
    [ObservableProperty] private decimal _espSemente = 1;
    [ObservableProperty] private bool _espColide = true;

    /// <summary>GP9 (20/11/2026): os objetos do viewport que o 🌱 Espalhar pôs (gravados com "espalhado": true no cena.json),
    /// pelo Id (o desfazer devolve cópias com o mesmo Id).</summary>
    private readonly HashSet<Guid> _espalhados = [];

    private bool EhEspalhado(SceneObject so) => _espalhados.Contains(so.Id);

    /// <summary>Quantos objetos espalhados a sala aberta tem.</summary>
    public int EspalhadosNaSala => Documento.Objects.Count(EhEspalhado);

    /// <summary>Apaga os espalhados da sala aberta num passo só do desfazer; devolve quantos.</summary>
    private int ApagarEspalhados()
    {
        var tirar = Documento.Objects.Where(EhEspalhado).ToList();
        if (tirar.Count == 0) return 0;
        Documento.SelectOnly(tirar[0].Id, notify: false);
        foreach (SceneObject so in tirar.Skip(1)) Documento.ToggleSelect(so.Id);
        return Documento.DeleteSelected();
    }

    /// <summary>GP9: tira da sala aberta só os objetos que o 🌱 Espalhar pôs (um passo só no desfazer); os postos à mão ficam.</summary>
    [RelayCommand]
    private void EspTirarEspalhados()
    {
        int n = ApagarEspalhados();
        if (n == 0) { Status = "Nenhum objeto espalhado nesta sala."; return; }
        Validar();
        Status = $"🧹 {n} objeto(s) espalhado(s) tirado(s); os postos à mão ficaram. Ctrl+Z volta; grave a cena para ir ao jogo.";
    }

    /// <summary>GP9: refaz os espalhados: tira os que estão na sala e espalha de novo com as regras da tela.</summary>
    [RelayCommand]
    private void EspRefazer()
    {
        ApagarEspalhados();
        Espalhar();
    }

    /// <summary>Junta o objeto escolhido na lista à lista do espalhar.</summary>
    [RelayCommand]
    private void EspAdicionarModelo()
    {
        if (ModeloIndex < 0 || ModeloIndex >= Modelos.Count) { Status = "✖ Escolha um objeto na lista do projeto."; return; }
        var nomes = EspModelos.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        nomes.Add(Modelos[ModeloIndex]);
        EspModelos = string.Join(", ", nomes);
    }

    /// <summary>Espalha na sala aberta com as regras da tela.</summary>
    [RelayCommand]
    private void Espalhar()
    {
        if (Atual is not { } sala) { Status = "✖ Crie ou abra uma sala antes."; return; }
        var nomes = EspModelos.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var semMalha = nomes.Where(n => Malha(n) == null).Distinct(StringComparer.Ordinal).ToList();
        if (semMalha.Count > 0) { Status = $"✖ Sem malha no projeto: {string.Join(", ", semMalha)}."; return; }
        float? Num(string s) => float.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : null;
        if ((EspAlturaMin.Length > 0 && Num(EspAlturaMin) == null) || (EspAlturaMax.Length > 0 && Num(EspAlturaMax) == null))
        {
            Status = "✖ A faixa de altura é um número em metros (ou vazio).";
            return;
        }
        var regras = new Ps2EspalharRegras
        {
            Modelos = nomes,
            Quantidade = (int)EspQuantidade,
            DistanciaMin = (float)EspDistancia,
            InclinacaoMax = (float)EspInclinacao,
            AlturaMin = EspAlturaMin.Length > 0 ? Num(EspAlturaMin) : null,
            AlturaMax = EspAlturaMax.Length > 0 ? Num(EspAlturaMax) : null,
            LongeDaEstrada = (float)EspLongeEstrada,
            EscalaMin = (float)Math.Min(EspEscalaMin, EspEscalaMax),
            EscalaMax = (float)Math.Max(EspEscalaMin, EspEscalaMax),
            Semente = (int)EspSemente,
            Colide = EspColide,
            // o raio da base de cada objeto pela malha (a metade do maior lado no chão): ele assenta pelo chão mais baixo
            // debaixo dela, e o círculo a evitar conta com ele
            RaiosBase = nomes.Distinct(StringComparer.Ordinal).ToDictionary(n => n, n =>
            {
                (Vector3 mn, Vector3 mx) = Malha(n)!.Bounds();
                return Math.Max(0.05f, Math.Max(mx.X - mn.X, mx.Z - mn.Z) / 2);
            }, StringComparer.Ordinal),
        };
        var problemas = new List<string>();
        Ps2TerrenoDados? terreno = Ps2Terreno.Ler(Pasta, problemas);
        // os objetos que já estão na sala, como o viewport mostra agora (o Y do viewport é para baixo)
        var naSala = Documento.Objects.Select(o => new ObjetoCena { Modelo = o.Name, X = o.Position.X, Y = -o.Position.Y, Z = o.Position.Z }).ToList();
        // as portas, os itens, os gatilhos e os spawns da sala não ficam cobertos
        List<PontoSpawn> spawns;
        try { spawns = Ps2Spawns.Ler(Pasta); }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            spawns = [];
            problemas.Add($"O {Ps2Spawns.Arquivo} não abre ({ex.Message}): os spawns não foram evitados.");
        }
        Ps2Espalhado e = Ps2Espalhar.Espalhar(regras, terreno, Ps2TerrenoGerador.LerReceita(Pasta), naSala, Ps2Espalhar.EvitarDaSala(sala, spawns));
        if (e.Objetos.Count == 0)
        {
            Status = "✖ Nenhum objeto coube. " + string.Join(" ", e.Avisos.Concat(problemas));
            return;
        }
        var novos = e.Objetos.Select(o => new SceneObject
        {
            Name = o.Modelo,
            Mesh = Malha(o.Modelo)!,
            Position = new Vector3(o.X, -o.Y, o.Z),
            RotationDegrees = new Vector3(0, o.Giro * 180f / MathF.PI, 0),
            Scale = new Vector3(o.Escala),
            Collision = o.Colide ? CollisionMode.Solido : CollisionMode.Atravessavel,
        }).ToList();
        Documento.AddGroup(novos, $"Espalhar {novos.Count} objeto(s)");
        foreach (SceneObject so in novos) _espalhados.Add(so.Id); // GP9
        Validar();
        string recusas = e.Recusados.Count == 0 ? "" : " Recusados: " + string.Join(", ", e.Recusados.Select(kv => $"{kv.Value} {kv.Key}")) + ".";
        Status = $"🌱 {novos.Count} objeto(s) espalhado(s) (semente {regras.Semente}"
            + (terreno == null ? ", sem terreno: no chão plano" : ", no chão do terreno") + ")."
            + recusas + string.Concat(e.Avisos.Concat(problemas).Select(a => " ⚠ " + a)) + " Ctrl+Z tira todos; grave a cena para ir ao jogo.";
    }

    /// <summary>Outra semente (os outros controles ficam).</summary>
    [RelayCommand]
    private void EspSementeNova() => EspSemente = Random.Shared.Next(1, 100000);
}
