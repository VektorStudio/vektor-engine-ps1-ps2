using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>Uma marca editável da linha do tempo (a <see cref="MarcaCinematica"/> do <c>cinematicas.json</c>).</summary>
public sealed partial class MarcaLinha : ObservableObject
{
    public static IReadOnlyList<string> Tipos => Ps2Cinematicas.Tipos;
    public static IReadOnlyList<string> Estados => Ps2Cinematicas.Estados;

    [ObservableProperty] private double _t;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EhCamera), nameof(EhFala), nameof(EhAndar), nameof(EhEstado), nameof(EhEscuro), nameof(EhMusica), nameof(TemEntidade), nameof(TemSegundos))]
    private string _tipo = "camera";
    [ObservableProperty] private double _cx;
    [ObservableProperty] private double _cy = 2;
    [ObservableProperty] private double _cz = -5;
    [ObservableProperty] private double _ax;
    [ObservableProperty] private double _ay = 1;
    [ObservableProperty] private double _az;
    [ObservableProperty] private string _quem = "";
    [ObservableProperty] private string _texto = "";
    [ObservableProperty] private string _voz = "";
    [ObservableProperty] private double _segundos = 2;
    [ObservableProperty] private string _entidade = "";
    [ObservableProperty] private double _x;
    [ObservableProperty] private double _z;
    [ObservableProperty] private string _estado = "parado";
    [ObservableProperty] private double _alfa = 128;
    [ObservableProperty] private double _volume = 100;
    [ObservableProperty] private string _faixa = "";

    public bool EhCamera => Tipo == "camera";
    public bool EhFala => Tipo == "fala";
    public bool EhAndar => Tipo == "andar";
    public bool EhEstado => Tipo == "estado";
    public bool EhEscuro => Tipo == "escuro";
    public bool EhMusica => Tipo == "musica";
    public bool TemEntidade => Tipo is "andar" or "estado";
    public bool TemSegundos => Tipo is "fala" or "andar" or "escuro";

    public static MarcaLinha De(MarcaCinematica m)
    {
        float[] c = m.Camera.Length == 6 ? m.Camera : [0, 2, -5, 0, 1, 0];
        return new MarcaLinha
        {
            T = m.T, Tipo = m.Tipo, Cx = c[0], Cy = c[1], Cz = c[2], Ax = c[3], Ay = c[4], Az = c[5], Quem = m.Quem, Texto = m.Texto, Voz = m.Voz,
            Segundos = m.Segundos, Entidade = m.Entidade, X = m.X, Z = m.Z, Estado = m.Estado, Alfa = m.Alfa, Volume = m.Volume, Faixa = m.Faixa,
        };
    }

    public MarcaCinematica Marca() => new()
    {
        T = (float)T, Tipo = Tipo, Camera = [(float)Cx, (float)Cy, (float)Cz, (float)Ax, (float)Ay, (float)Az], Quem = Quem.Trim(), Texto = Texto.Trim(),
        Voz = Voz.Trim(), Segundos = (float)Segundos, Entidade = Entidade.Trim(), X = (float)X, Z = (float)Z, Estado = Estado, Alfa = (float)Alfa, Volume = (int)Volume, Faixa = Faixa.Trim(),
    };
}

/// <summary>Uma cena editável: o nome e as marcas.</summary>
public sealed partial class CinematicaLinha : ObservableObject
{
    [ObservableProperty] private string _nome = "";
    [ObservableProperty] private string _resumo = "";
    public ObservableCollection<MarcaLinha> Marcas { get; } = [];

    public Cinematica Cena() => new() { Nome = Nome.Trim(), Marcas = Marcas.Select(m => m.Marca()).ToList() };
}

/// <summary>
/// A aba 🎬 Cinemáticas da janela do PS2 (item 49h): as cenas do jogo (a abertura, o encontro com o chefe, o final), cada
/// uma uma linha do tempo de marcas (a câmera, as falas com a legenda e a voz, quem anda, os estados, o escuro e a
/// música), o validador pelos limites da engine e o <c>cinematicas.json</c>, que a compilação põe no fim do script
/// (a <c>cinematica_tocar(nome)</c>, ver <see cref="Ps2Cinematicas"/>).
/// </summary>
public sealed partial class Ps2CinematicasViewModel : ObservableObject
{
    public string Pasta { get; }
    public ObservableCollection<CinematicaLinha> Cenas { get; } = [];

    [ObservableProperty] private CinematicaLinha? _selecionada;
    [ObservableProperty] private MarcaLinha? _marcaSelecionada;
    [ObservableProperty] private string _tipoNovo = "camera";
    [ObservableProperty] private string _validacao = "";
    [ObservableProperty] private string _status = "";

    public static IReadOnlyList<string> Tipos => Ps2Cinematicas.Tipos;

    /// <summary>O tempo da prévia, em segundos (a linha amarela da linha do tempo).</summary>
    [ObservableProperty] private double _tempo;
    /// <summary>A sala em que a prévia toca a cena (as salas do script do jogo, como na aba 👾 Spawns).</summary>
    [ObservableProperty] private string _salaPrevia = "";
    public ObservableCollection<string> SalasPrevia { get; } = [];

    /// <summary>A sala da prévia no viewport (o terreno e os objetos dela).</summary>
    public SceneDocument DocumentoPrevia { get; private set; } = new();

    /// <summary>Uma cena ou marca mudou (a linha do tempo redesenha).</summary>
    public event Action? Mudou;

    /// <summary>A sala da prévia trocou (o viewport troca a cena).</summary>
    public event Action? PreviaTrocou;

    private Ps2MapaJogo? _mapa;
    private Ps2TerrenoDados? _terreno;
    private readonly Dictionary<string, SceneMesh?> _malhas = new(StringComparer.Ordinal);

    public Ps2CinematicasViewModel(string pasta) : this(pasta, true)
    {
    }

    /// <summary>07/11 (A17): com <paramref name="lerSalasAgora"/> = false, as salas (o Lua do PC) ficam para o
    /// <see cref="LerSalasAsync"/>, e a janela abre sem esperar.</summary>
    public Ps2CinematicasViewModel(string pasta, bool lerSalasAgora)
    {
        Pasta = Path.GetFullPath(pasta);
        Recarregar();
        if (lerSalasAgora) LerSalas();
    }

    /// <summary>O <see cref="LerSalas"/> fora da thread da interface.</summary>
    public async Task LerSalasAsync()
    {
        var problemas = new List<string>();
        var (mapa, terreno) = await Task.Run(() => (Ps2MapaJogo.Ler(Pasta, problemas), Ps2Terreno.Ler(Pasta, problemas)));
        AplicarSalas(mapa, terreno);
    }

    /// <summary>As salas do jogo para a prévia (o script no Lua do PC); começa na do começo do jogo.</summary>
    public void LerSalas()
    {
        var problemas = new List<string>();
        AplicarSalas(Ps2MapaJogo.Ler(Pasta, problemas), Ps2Terreno.Ler(Pasta, problemas));
    }

    private void AplicarSalas(Ps2MapaJogo? mapa, Ps2TerrenoDados? terreno)
    {
        _mapa = mapa;
        _terreno = terreno;
        _malhas.Clear();
        SalasPrevia.Clear();
        foreach (string s in _mapa?.Salas() ?? []) SalasPrevia.Add(s);
        string inicial = _mapa?.Comeco is { } c && SalasPrevia.Contains(c.Sala) ? c.Sala : SalasPrevia.FirstOrDefault() ?? "";
        if (SalaPrevia == inicial) AbrirPrevia();
        else SalaPrevia = inicial;
    }

    partial void OnSalaPreviaChanged(string value)
    {
        // 07/11 (C2): o combo põe nulo quando a sala escolhida sai da lista; nulo vira "" (antes o .Trim() derrubava o Studio)
        if (value is null)
        {
            SalaPrevia = "";
            return;
        }
        AbrirPrevia();
    }

    private void AbrirPrevia()
    {
        List<SalaCena> cena;
        try
        {
            cena = Ps2Cena.Ler(Pasta);
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
        {
            cena = [];
        }
        DocumentoPrevia = Ps2MapaVista.Montar(Pasta, SalaPrevia, _mapa, cena, _terreno, _malhas, out _);
        PreviaTrocou?.Invoke();
    }

    /// <summary>Quanto a cena escolhida dura (a conta da engine).</summary>
    public double Duracao => Selecionada is { } c ? Ps2Cinematicas.Duracao(c.Cena()) : 0;

    /// <summary>A cena escolhida no tempo da prévia (a câmera, a legenda, o escuro e o flash), ou null sem cena.</summary>
    public Ps2CinematicaQuadro? QuadroDaPrevia() => Selecionada is { } c ? Ps2CinematicaPrevia.Em(c.Cena(), (float)Tempo) : null;

    partial void OnTempoChanged(double value) => Mudou?.Invoke();

    partial void OnSelecionadaChanged(CinematicaLinha? value)
    {
        Tempo = 0;
        Mudou?.Invoke();
    }

    partial void OnMarcaSelecionadaChanged(MarcaLinha? value)
    {
        if (value != null) Tempo = value.T; // escolher a marca leva a prévia até ela
        Mudou?.Invoke();
    }

    [RelayCommand]
    public void Recarregar()
    {
        RecarregarLista();
        _fotoGravada = Foto();
    }

    private void RecarregarLista()
    {
        foreach (CinematicaLinha c in Cenas) Desligar(c);
        Cenas.Clear();
        try
        {
            foreach (Cinematica c in Ps2Cinematicas.Ler(Pasta))
            {
                var l = new CinematicaLinha { Nome = c.Nome };
                foreach (MarcaCinematica m in c.Marcas) l.Marcas.Add(MarcaLinha.De(m));
                Ligar(l);
                Cenas.Add(l);
            }
            Status = Cenas.Count == 0 ? "Sem cenas ainda: ➕ Nova cena." : $"{Cenas.Count} cena(s) do {Ps2Cinematicas.Arquivo}.";
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
        {
            Status = $"✖ O {Ps2Cinematicas.Arquivo} não abre: {e.Message}";
        }
        Selecionada = Cenas.FirstOrDefault();
        Validar();
    }

    private void Ligar(CinematicaLinha c)
    {
        c.PropertyChanged += OnMudou;
        c.Marcas.CollectionChanged += OnMarcasMudaram;
        foreach (MarcaLinha m in c.Marcas) m.PropertyChanged += OnMudou;
    }

    private void Desligar(CinematicaLinha c)
    {
        c.PropertyChanged -= OnMudou;
        c.Marcas.CollectionChanged -= OnMarcasMudaram;
        foreach (MarcaLinha m in c.Marcas) m.PropertyChanged -= OnMudou;
    }

    private void OnMarcasMudaram(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        foreach (MarcaLinha m in e.OldItems?.OfType<MarcaLinha>() ?? []) m.PropertyChanged -= OnMudou;
        foreach (MarcaLinha m in e.NewItems?.OfType<MarcaLinha>() ?? []) m.PropertyChanged += OnMudou;
        Validar();
    }

    private void OnMudou(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CinematicaLinha.Resumo)) Validar();
    }

    [RelayCommand]
    public void NovaCena()
    {
        var c = new CinematicaLinha { Nome = Cenas.Count == 0 ? "abertura" : $"cena{Cenas.Count + 1}" };
        // a cena começa com uma câmera e o fim em 3 s (o mínimo que já toca)
        c.Marcas.Add(new MarcaLinha { Tipo = "camera" });
        c.Marcas.Add(new MarcaLinha { Tipo = "fim", T = 3 });
        Ligar(c);
        Cenas.Add(c);
        Selecionada = c;
        Status = $"{Cenas.Count} cena(s); 💾 Salvar grava o {Ps2Cinematicas.Arquivo}.";
        Validar();
    }

    [RelayCommand]
    public void ApagarCena()
    {
        if (Selecionada is not { } c)
        {
            Status = "Escolha na lista a cinemática que vai ser apagada.";
            return;
        }
        Desligar(c);
        Cenas.Remove(c);
        Selecionada = Cenas.FirstOrDefault();
        Validar();
    }

    /// <summary>Uma marca nova do tipo escolhido, logo depois da escolhida (ou no fim), no tempo dela.</summary>
    [RelayCommand]
    public void NovaMarca()
    {
        if (Selecionada is not { } c)
        {
            Status = "Escolha na lista a cinemática que recebe a marca nova.";
            return;
        }
        int i = MarcaSelecionada is { } s ? c.Marcas.IndexOf(s) + 1 : c.Marcas.Count;
        double t = MarcaSelecionada?.T ?? (c.Marcas.Count > 0 ? c.Marcas.Max(m => m.T) : 0);
        var m = new MarcaLinha { Tipo = TipoNovo, T = t };
        if (TipoNovo == "camera" && c.Marcas.LastOrDefault(x => x.EhCamera) is { } ant)
        {
            // a câmera nova começa onde a anterior estava (para deslizar dali)
            (m.Cx, m.Cy, m.Cz, m.Ax, m.Ay, m.Az) = (ant.Cx, ant.Cy, ant.Cz, ant.Ax, ant.Ay, ant.Az);
        }
        c.Marcas.Insert(Math.Clamp(i, 0, c.Marcas.Count), m);
        MarcaSelecionada = m;
    }

    [RelayCommand]
    public void ApagarMarca()
    {
        if (Selecionada is not { } c)
        {
            Status = "Escolha na lista a cinemática da marca que vai ser apagada.";
            return;
        }
        if (MarcaSelecionada is not { } m)
        {
            Status = "Escolha na lista a marca que vai ser apagada.";
            return;
        }
        c.Marcas.Remove(m);
        MarcaSelecionada = null;
    }

    /// <summary>Põe as marcas da cena escolhida na ordem do tempo (a engine já toca na ordem; isto é para ler a lista).</summary>
    [RelayCommand]
    public void Ordenar()
    {
        if (Selecionada is not { } c)
        {
            Status = "Escolha na lista a cinemática cujas marcas vão ser postas em ordem.";
            return;
        }
        List<MarcaLinha> ordem = c.Marcas.OrderBy(m => m.T).ToList();
        for (int i = 0; i < ordem.Count; i++)
        {
            int j = c.Marcas.IndexOf(ordem[i]);
            if (j != i) c.Marcas.Move(j, i);
        }
    }

    public void Validar()
    {
        List<Cinematica> cenas = Cenas.Select(c => c.Cena()).ToList();
        for (int i = 0; i < cenas.Count; i++)
            Cenas[i].Resumo = $"{cenas[i].Marcas.Count} marca(s), {Ps2Cinematicas.Duracao(cenas[i]).ToString("0.#", CultureInfo.CurrentCulture)} s";
        var (erros, avisos) = Ps2Cinematicas.Validar(cenas);
        Validacao = erros.Count == 0 && avisos.Count == 0
            ? (cenas.Count == 0 ? "" : $"✔ As cenas cabem nos limites da engine ({Ps2Cinematicas.MarcasMax} marcas por cena, a fala com até {Ps2Cinematicas.TextoMax} bytes).")
            : string.Join("\n", erros.Select(e => "✖ " + e).Concat(avisos.Select(a => "⚠ " + a)));
        Mudou?.Invoke();
    }

    private string _fotoGravada = "";

    private string Foto() => System.Text.Json.JsonSerializer.Serialize(Cenas.Select(c => c.Cena()).ToList());

    /// <summary>Tem mudança na tela que ainda não foi para o disco.</summary>
    public bool TemMudanca => Foto() != _fotoGravada;

    /// <summary>Grava só se mudou: assim não apaga o que outra ferramenta escreveu no arquivo.</summary>
    public void SalvarSeMudou()
    {
        if (TemMudanca) Salvar();
    }

    [RelayCommand]
    public void Salvar()
    {
        _fotoGravada = Foto();
        List<Cinematica> cenas = Cenas.Select(c => c.Cena()).ToList();
        var (erros, _) = Ps2Cinematicas.Validar(cenas);
        try
        {
            Ps2Cinematicas.Salvar(Pasta, cenas);
            Status = erros.Count == 0
                ? $"✔ {cenas.Count} cena(s) gravadas no {Ps2Cinematicas.Arquivo}: entram no jogo na próxima compilação (no Lua: cinematica_tocar(\"nome\"))."
                : $"⚠ Gravado, mas com {erros.Count} erro(s): enquanto houver erro, as cenas não entram no jogo.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = "✖ Não gravou: " + e.Message;
        }
    }
}
