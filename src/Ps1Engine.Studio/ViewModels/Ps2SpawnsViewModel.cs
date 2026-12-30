using System.Collections.ObjectModel;
using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>Um ponto de spawn editável (o <see cref="PontoSpawn"/> do <c>spawns.json</c>).</summary>
public sealed partial class SpawnLinha : ObservableObject
{
    public static IReadOnlyList<string> Tipos { get; } = ["mob", "npc", "chefe"];
    public static IReadOnlyList<string> Gatilhos { get; } = ["entrar", "perto", "onda"];
    public static IReadOnlyList<string> Renasceres { get; } = ["sempre", "uma_vez"];

    [ObservableProperty] private string _nome = "";
    [ObservableProperty] private string _sala = "";
    [ObservableProperty] private string _tipo = "mob";
    [ObservableProperty] private double _x;
    [ObservableProperty] private double _y;
    [ObservableProperty] private double _z;
    [ObservableProperty] private double _yawGraus;
    [ObservableProperty] private double _maximo = 1;
    [ObservableProperty] private double _total = 1;
    [ObservableProperty] private string _gatilho = "entrar";
    [ObservableProperty] private double _distancia = 5;
    [ObservableProperty] private string _depois = "";
    [ObservableProperty] private string _renascer = "sempre";
    [ObservableProperty] private double _marca;
    [ObservableProperty] private double _recarga = 120;
    [ObservableProperty] private double _modelo;
    [ObservableProperty] private string _ator = "";
    /* a IA (07/11): 0 = a de fábrica do tipo; a velocidade na tela em m/s (a engine usa metros por quadro, a 60 por segundo) */
    [ObservableProperty] private double _visao;
    [ObservableProperty] private double _alcance;
    [ObservableProperty] private double _velocidadeMs;
    [ObservableProperty] private double _hp;
    [ObservableProperty] private double _ataque;
    /// <summary>A patrulha como texto: "x, z; x, z; ..." (vazio = nenhuma).</summary>
    [ObservableProperty] private string _patrulha = "";

    private static string PatrulhaTexto(List<float> v) => string.Join("; ",
        Enumerable.Range(0, v.Count / 2).Select(i => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{v[2 * i]:0.##}, {v[2 * i + 1]:0.##}")));

    /// <summary>O texto "x, z; x, z" em números (o que não for número é ignorado: o validador do spawn avisa a contagem).</summary>
    public static List<float> LerPatrulha(string t)
    {
        var r = new List<float>();
        foreach (string par in t.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] xz = par.Split(',', StringSplitOptions.TrimEntries);
            if (xz.Length == 2 && float.TryParse(xz[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x)
                && float.TryParse(xz[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z))
            {
                r.Add(x);
                r.Add(z);
            }
        }
        return r;
    }

    public static SpawnLinha De(PontoSpawn p) => new()
    {
        Visao = p.Visao, Alcance = p.Alcance, VelocidadeMs = Math.Round(p.Velocidade * 60, 2), Hp = p.Hp, Ataque = p.Ataque, Patrulha = PatrulhaTexto(p.Patrulha),
        Nome = p.Nome, Sala = p.Sala, Tipo = p.Tipo, X = p.X, Y = p.Y, Z = p.Z, YawGraus = Math.Round(p.Yaw * 180 / Math.PI, 1),
        Maximo = p.Maximo, Total = p.Total, Gatilho = p.Gatilho, Distancia = p.Distancia, Depois = p.Depois, Renascer = p.Renascer,
        Marca = p.Marca, Recarga = p.Recarga, Modelo = p.Modelo, Ator = p.Ator,
    };

    public PontoSpawn Ponto() => new()
    {
        Nome = Nome.Trim(), Sala = Sala.Trim(), Tipo = Tipo, X = (float)X, Y = (float)Y, Z = (float)Z, Yaw = (float)(YawGraus * Math.PI / 180),
        Maximo = (int)Maximo, Total = (int)Total, Gatilho = Gatilho, Distancia = (float)Distancia, Depois = Depois.Trim(), Renascer = Renascer,
        Marca = (int)Marca, Recarga = (int)Recarga, Modelo = (int)Modelo, Ator = Ator.Trim(),
        Visao = (float)Visao, Alcance = (float)Alcance, Velocidade = (float)(VelocidadeMs / 60), Hp = (int)Hp, Ataque = (int)Ataque,
        Patrulha = LerPatrulha(Patrulha),
    };
}

/// <summary>
/// A aba 👾 Spawns da janela do PS2 (item 41a): os pontos de spawn de cada sala (a lista e a vista de cima, onde o ponto
/// arrasta e a roda do mouse gira), o validador pelos limites da engine e o <c>spawns.json</c>, que a compilação põe no
/// fim do script (a <c>function spawns_sala</c>, ver <see cref="Ps2Spawns"/>).
/// </summary>
public sealed partial class Ps2SpawnsViewModel : ObservableObject
{
    // ------------------------------------------------------------------ o simulador da IA (07/11)
    [ObservableProperty] private double _simJogadorX = 4;
    [ObservableProperty] private double _simJogadorZ;
    [ObservableProperty] private double _simSegundos = 5;
    [ObservableProperty] private string _simResultado = "";

    /// <summary>Roda a IA do spawn escolhido com o jogador parado no ponto dado (a mesma conta do entidade.c, sem paredes).</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    public void Simular()
    {
        if (Selecionado is not { } l)
        {
            SimResultado = "Escolha na lista o spawn que vai ser simulado.";
            return;
        }
        var sim = new Ps1Engine.Core.Ps2.Ps2IaSimulador(l.Ponto());
        int quadros = (int)Math.Clamp(SimSegundos * 60, 1, 60 * 120);
        var mudancas = new List<string>();
        var antes = sim.Estado;
        for (int q = 0; q < quadros; q++)
        {
            sim.Passo((float)SimJogadorX, (float)SimJogadorZ);
            if (sim.Estado != antes)
            {
                mudancas.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{q / 60.0:0.0} s: {Ps1Engine.Core.Ps2.Ps2IaSimulador.Nome(sim.Estado)}"));
                antes = sim.Estado;
            }
        }
        int ataques = sim.Eventos.Count(e => e.Nome == "ataque");
        SimResultado = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{l.Tipo}: visão {sim.Visao:0.#} m, alcance {sim.Alcance:0.#} m, {sim.Velocidade * 60:0.#} m/s, vida {sim.HpMax}, ataque a cada {sim.Recarga} quadros. ")
            + (mudancas.Count > 0 ? "Mudanças: " + string.Join("; ", mudancas) + ". " : $"Fica {Ps1Engine.Core.Ps2.Ps2IaSimulador.Nome(sim.Estado)}. ")
            + string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Em {quadros / 60.0:0.#} s: {ataques} ataque(s); termina em ({sim.X:0.##}, {sim.Z:0.##}).");
    }

    public string Pasta { get; }
    public ObservableCollection<SpawnLinha> Pontos { get; } = [];
    public ObservableCollection<string> Salas { get; } = [];

    [ObservableProperty] private SpawnLinha? _selecionado;
    [ObservableProperty] private string _salaVista = "";
    [ObservableProperty] private string _validacao = "";
    [ObservableProperty] private string _status = "";

    /// <summary>As marcas do mapa redesenham (um ponto mudou ou entrou).</summary>
    public event Action? Mudou;

    /// <summary>A sala do mapa trocou (o documento 3D é outro: o viewport enquadra).</summary>
    public event Action? DocumentoTrocou;

    /// <summary>O "Ir para" pediu uma caixa (o espaço do Studio).</summary>
    public event Action<Vector3, Vector3>? IrPara;

    /// <summary>O mundo que o script do jogo monta (o Lua do PC, <see cref="Ps2MapaJogo"/>), ou null.</summary>
    public Ps2MapaJogo? Mapa { get; private set; }

    /// <summary>A sala da vista no viewport: o terreno e os objetos dela.</summary>
    public SceneDocument Documento { get; private set; } = new();

    /// <summary>Os lugares do "Ir para" da sala da vista.</summary>
    public ObservableCollection<Ps2MapaDestino> Destinos { get; } = [];

    [ObservableProperty] private Ps2MapaDestino? _destino;
    [ObservableProperty] private string _mapaInfo = "";
    /// <summary>O próximo clique no mapa põe o spawn (o escolhido, ou um novo).</summary>
    [ObservableProperty] private bool _porNoClique;

    private List<SalaCena> _cena = [];
    private Ps2TerrenoDados? _terreno;
    private readonly Dictionary<string, SceneMesh?> _malhas = new(StringComparer.Ordinal);

    public Ps2SpawnsViewModel(string pasta) : this(pasta, true)
    {
    }

    /// <summary>07/11 (A17): com <paramref name="lerMapaAgora"/> = false, o mapa (o Lua do PC, até 30 s) fica para o
    /// <see cref="LerMapaAsync"/>, e a janela abre sem esperar.</summary>
    public Ps2SpawnsViewModel(string pasta, bool lerMapaAgora)
    {
        Pasta = Path.GetFullPath(pasta);
        // 07/11 (A18): a sala nova salva na 🏠 Cena aparece na lista das salas
        Ps2Conteudo.Mudou += (p, oque) =>
        {
            if (oque != Ps2Conteudo.Salas || !Ps2Conteudo.Mesma(p, Pasta)) return;
            try
            {
                _cena = Ps2Cena.Ler(Pasta);
            }
            catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
            {
                return; // o cena.json que não abre: a Cena já avisou
            }
            AtualizarSalas();
        };
        Recarregar();
        if (lerMapaAgora) LerMapa();
        else MapaInfo = "⏳ Lendo o mapa do jogo (o script no Lua do PC)...";
    }

    private sealed record DadosMapa(Ps2MapaJogo? Mapa, List<SalaCena> Cena, Ps2TerrenoDados? Terreno, List<string> Problemas);

    private DadosMapa LerDadosMapa()
    {
        var problemas = new List<string>();
        Ps2MapaJogo? mapa = Ps2MapaJogo.Ler(Pasta, problemas);
        List<SalaCena> cena;
        try
        {
            cena = Ps2Cena.Ler(Pasta);
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
        {
            cena = [];
            problemas.Add($"O {Ps2Cena.Arquivo} não abre: {e.Message}");
        }
        return new DadosMapa(mapa, cena, Ps2Terreno.Ler(Pasta, problemas), problemas);
    }

    /// <summary>O <see cref="LerMapa"/> fora da thread da interface (o Lua do PC roda num processo à parte).</summary>
    public async Task LerMapaAsync()
    {
        MapaInfo = "⏳ Lendo o mapa do jogo (o script no Lua do PC)...";
        AplicarMapa(await Task.Run(LerDadosMapa));
    }

    /// <summary>
    /// Lê o mundo do jogo: o script no Lua do PC (as salas, os objetos, as criaturas, as portas e o começo), o cena.json e o
    /// terreno, e abre a sala da vista (a do começo do jogo, se nenhuma estava escolhida).
    /// </summary>
    [RelayCommand]
    public void LerMapa() => AplicarMapa(LerDadosMapa());

    private void AplicarMapa(DadosMapa d)
    {
        List<string> problemas = d.Problemas;
        Mapa = d.Mapa;
        _cena = d.Cena;
        _terreno = d.Terreno;
        _malhas.Clear();
        AtualizarSalas();
        if (SalaVista.Trim().Length == 0 || !Salas.Contains(SalaVista.Trim()))
            SalaVista = Mapa?.Comeco is { } c && Salas.Contains(c.Sala) ? c.Sala : Salas.FirstOrDefault() ?? "";
        else AbrirSala();
        int ents = Mapa?.Entidades.Count ?? 0, portas = Mapa?.Portas.Count ?? 0;
        MapaInfo = (Mapa == null ? "O mapa do script não foi lido. " : $"O mapa do script: {Mapa.Salas().Count} sala(s), {Mapa.Objetos.Count} objeto(s), {ents} criatura(s), {portas} porta(s). ")
                   + string.Join(" ", problemas.Concat(Mapa?.Erros.Select(e => "⚠ o script no PC: " + e) ?? []));
    }

    private int _faltaram;

    private void AbrirSala()
    {
        string sala = SalaVista.Trim();
        Documento = Ps2MapaVista.Montar(Pasta, sala, Mapa, _cena, _terreno, _malhas, out _faltaram);
        AtualizarDestinos();
        DocumentoTrocou?.Invoke();
    }

    private void AtualizarDestinos()
    {
        Destinos.Clear();
        foreach (Ps2MapaDestino d in Ps2MapaVista.Destinos(SalaVista.Trim(), Documento, Pontos, Mapa)) Destinos.Add(d);
    }

    partial void OnDestinoChanged(Ps2MapaDestino? value)
    {
        if (value != null) IrPara?.Invoke(value.Min, value.Max);
    }

    /// <summary>As marcas da sala da vista para o viewport.</summary>
    public List<ViewportOverlay> Marcas() => Ps2MapaVista.Marcas(SalaVista.Trim(), Pontos, Selecionado, Mapa);

    /// <summary>
    /// O clique no mapa com o 📍 ligado: o spawn escolhido vai para o ponto (o do jogo: Y para cima); sem escolhido, nasce um
    /// novo ali, na sala da vista.
    /// </summary>
    public void PorEm(Vector3 noStudio)
    {
        PorNoClique = false;
        if (Selecionado == null) Novo();
        if (Selecionado is not { } s) return;
        var (x, y, z) = Ps2MapaVista.NoJogo(noStudio);
        s.Sala = SalaVista.Trim();
        s.X = Math.Round(x, 2);
        s.Y = Math.Round(y, 2);
        s.Z = Math.Round(z, 2);
        Status = $"📍 {s.Nome} posto em X {s.X:0.##}, Y {s.Y:0.##}, Z {s.Z:0.##} na sala {s.Sala}. 💾 Salvar grava o {Ps2Spawns.Arquivo}.";
        AtualizarDestinos();
        Mudou?.Invoke();
    }

    /// <summary>A marca do spawn i foi clicada no mapa: ele fica escolhido na lista.</summary>
    public void EscolherPorIndice(int i)
    {
        if (i >= 0 && i < Pontos.Count) Selecionado = Pontos[i];
    }

    [RelayCommand]
    public void Recarregar()
    {
        RecarregarLista();
        _fotoGravada = Foto();
    }

    private void RecarregarLista()
    {
        foreach (SpawnLinha l in Pontos) l.PropertyChanged -= OnLinhaMudou;
        Pontos.Clear();
        try
        {
            foreach (PontoSpawn p in Ps2Spawns.Ler(Pasta)) Adicionar(SpawnLinha.De(p));
            Status = Pontos.Count == 0 ? "Sem spawns ainda: ➕ Novo ponto." : $"{Pontos.Count} ponto(s) do {Ps2Spawns.Arquivo}.";
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
        {
            Status = $"✖ O {Ps2Spawns.Arquivo} não abre: {e.Message}";
        }
        AtualizarSalas();
        if (SalaVista.Length == 0 && Salas.Count > 0) SalaVista = Salas[0];
        Validar();
    }

    private void Adicionar(SpawnLinha l)
    {
        l.PropertyChanged += OnLinhaMudou;
        Pontos.Add(l);
    }

    private void OnLinhaMudou(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SpawnLinha.Sala)) AtualizarSalas();
        Validar();
        Mudou?.Invoke();
    }

    private void AtualizarSalas()
    {
        // as salas do script (na ordem dele), as do cena.json e as dos spawns
        var nomes = (Mapa?.Salas() ?? []).Concat(_cena.Select(s => s.Nome)).Concat(Pontos.Select(p => p.Sala.Trim()).Order(StringComparer.Ordinal))
            .Where(s => s.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        foreach (string s in Salas.Except(nomes).ToList()) Salas.Remove(s);
        foreach (string s in nomes.Except(Salas).ToList()) Salas.Add(s);
    }

    partial void OnSalaVistaChanged(string value)
    {
        // 07/11 (C2): o combo põe nulo quando a sala escolhida sai da lista; nulo vira "" (antes o .Trim() derrubava o Studio)
        if (value is null)
        {
            SalaVista = "";
            return;
        }
        AbrirSala();
        Mudou?.Invoke();
    }

    partial void OnSelecionadoChanged(SpawnLinha? value) => Mudou?.Invoke();

    /// <summary>Os pontos da sala da vista de cima.</summary>
    public IEnumerable<SpawnLinha> PontosDaVista() => Pontos.Where(p => p.Sala.Trim() == SalaVista.Trim());

    [RelayCommand]
    public void Novo()
    {
        string sala = SalaVista.Trim().Length > 0 ? SalaVista.Trim() : "inicio";
        var l = new SpawnLinha { Sala = sala, Nome = $"spawn{Pontos.Count + 1}" };
        Adicionar(l);
        AtualizarSalas();
        SalaVista = sala;
        Selecionado = l;
        Status = $"{Pontos.Count} ponto(s); 💾 Salvar grava o {Ps2Spawns.Arquivo}.";
        Validar();
        Mudou?.Invoke();
    }

    [RelayCommand]
    public void Apagar()
    {
        if (Selecionado is not { } l)
        {
            Status = "Escolha na lista o spawn que vai ser apagado.";
            return;
        }
        l.PropertyChanged -= OnLinhaMudou;
        Pontos.Remove(l);
        Selecionado = null;
        AtualizarSalas();
        Validar();
        Mudou?.Invoke();
    }

    public void Validar()
    {
        var (erros, avisos) = Ps2Spawns.Validar(Pontos.Select(p => p.Ponto()).ToList());
        Validacao = erros.Count == 0 && avisos.Count == 0
            ? (Pontos.Count == 0 ? "" : "✔ Os spawns cabem nos limites da engine (32 por sala, 1 a 8 ao mesmo tempo, 64 entidades).")
            : string.Join("\n", erros.Select(e => "✖ " + e).Concat(avisos.Select(a => "⚠ " + a)));
    }

    private string _fotoGravada = "";

    private string Foto() => System.Text.Json.JsonSerializer.Serialize(Pontos.Select(p => p.Ponto()).ToList());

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
        List<PontoSpawn> pontos = Pontos.Select(p => p.Ponto()).ToList();
        var (erros, _) = Ps2Spawns.Validar(pontos);
        try
        {
            Ps2Spawns.Salvar(Pasta, pontos);
            Ps2Conteudo.Avisar(Pasta, Ps2Conteudo.Spawns);
            Status = erros.Count == 0
                ? $"✔ {pontos.Count} ponto(s) gravados no {Ps2Spawns.Arquivo}: entram no jogo na próxima compilação (a function spawns_sala)."
                : $"⚠ Gravado, mas com {erros.Count} erro(s): enquanto houver erro, os spawns não entram no jogo.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = "✖ Não gravou: " + e.Message;
        }
    }
}
