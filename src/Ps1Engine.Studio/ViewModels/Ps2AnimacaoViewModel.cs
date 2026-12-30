using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Ps2.Modelagem;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// PA2 (28/11/2026): a aba 🎞 Animação da janela do PS2, a linha do tempo do PS1 (<c>MainWindow.Animacao.cs</c>) no
/// esqueleto do .glb do personagem (o jogador, um ator ou um personagem da Produção IA): o clipe, o quadro, o osso e o
/// giro dele em graus (nos eixos do osso, em relação ao repouso; Y para cima como no PS2), as chaves (<c>I</c> põe,
/// <c>Alt+I</c> tira), tocar e gravar no .glb. A prévia é a conta do jogo (<see cref="LinhaDoTempoPs2.Previa"/>). A regra
/// é o Core.
/// </summary>
public sealed partial class Ps2AnimacaoViewModel : ObservableObject
{
    private readonly string _pasta;
    private readonly Func<IEnumerable<string>> _listar;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(1000.0 / Ps2Personagem.Fps) };
    private LinhaDoTempoPs2? _l;
    private (Ps2PersonagemDados Dados, int Clipe)? _previa;
    private bool _pendente;
    private bool _sync;

    public ObservableCollection<string> Personagens { get; } = [];
    public ObservableCollection<string> Clipes { get; } = [];
    public ObservableCollection<string> Ossos { get; } = [];

    [ObservableProperty] private int _personagemIndex = -1;
    [ObservableProperty] private int _clipeIndex = -1;
    [ObservableProperty] private int _ossoIndex = -1;
    [ObservableProperty] private int _quadro;
    [ObservableProperty] private int _ultimoQuadro;
    [ObservableProperty] private bool _laco = true;
    [ObservableProperty] private double _giroX;
    [ObservableProperty] private double _giroY;
    [ObservableProperty] private double _giroZ;
    [ObservableProperty] private string _nomeNovo = "andar";
    [ObservableProperty] private int _quadrosNovo = 30;
    [ObservableProperty] private string _chaves = "";
    [ObservableProperty] private bool _tocando;
    [ObservableProperty] private string _status = "Escolha o personagem (o .glb com esqueleto) e abra.";
    [ObservableProperty] private SceneDocument _previaCena = new();

    public Ps2AnimacaoViewModel(string pasta, Func<IEnumerable<string>> listar)
    {
        _pasta = pasta;
        _listar = listar;
        _timer.Tick += (_, _) => Avancar();
        Atualizar();
    }

    /// <summary>A linha do tempo aberta (null = nenhuma).</summary>
    public LinhaDoTempoPs2? Linha => _l;

    private ClipeChaves? Clipe => _l != null && ClipeIndex >= 0 && ClipeIndex < _l.Clipes.Count ? _l.Clipes[ClipeIndex] : null;

    [RelayCommand]
    public void Atualizar()
    {
        Personagens.Clear();
        foreach (string p in _listar()) Personagens.Add(p);
        if (Personagens.Count > 0 && (PersonagemIndex < 0 || PersonagemIndex >= Personagens.Count)) PersonagemIndex = 0;
    }

    /// <summary>Abre o .glb escolhido na lista.</summary>
    [RelayCommand]
    public void Abrir()
    {
        if (PersonagemIndex < 0 || PersonagemIndex >= Personagens.Count) return;
        try
        {
            AbrirArquivo(Path.Combine(_pasta, Personagens[PersonagemIndex]));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or KeyNotFoundException or ArgumentException)
        {
            Status = "✖ " + e.Message;
        }
    }

    /// <summary>Abre um .glb (os testes chamam direto).</summary>
    public void AbrirArquivo(string glb)
    {
        PararDeTocar();
        _l = LinhaDoTempoPs2.Abrir(glb);
        Ossos.Clear();
        foreach (string n in _l.Esqueleto.Nomes) Ossos.Add(n);
        RefazerClipes(0);
        OssoIndex = Ossos.Count > 0 ? 0 : -1;
        Status = $"Aberto: {Path.GetFileName(glb)} ({_l.Esqueleto.N} ossos, {_l.Clipes.Count} clipes). Escolha o osso, gire e aperte I para a chave.";
    }

    private void RefazerClipes(int escolher)
    {
        Clipes.Clear();
        foreach (ClipeChaves c in _l?.Clipes ?? []) Clipes.Add(c.Nome);
        ClipeIndex = -1;
        ClipeIndex = Clipes.Count > 0 ? Math.Clamp(escolher, 0, Clipes.Count - 1) : -1;
    }

    partial void OnClipeIndexChanged(int value)
    {
        _previa = null;
        _pendente = false;
        if (Clipe is not { } c) return;
        _sync = true;
        UltimoQuadro = c.Quadros - 1;
        Laco = c.Laco;
        _sync = false;
        Quadro = Math.Clamp(Quadro, 0, UltimoQuadro);
        Mostrar();
    }

    partial void OnOssoIndexChanged(int value)
    {
        _pendente = false;
        Mostrar();
    }

    partial void OnQuadroChanged(int value)
    {
        _pendente = false;
        Mostrar();
    }

    partial void OnLacoChanged(bool value)
    {
        if (_sync || Clipe is not { } c || c.Laco == value) return;
        c.Laco = value;
        _l!.Mexidos.Add(c.Nome);
    }

    partial void OnGiroXChanged(double value) => GiroMudou();

    partial void OnGiroYChanged(double value) => GiroMudou();

    partial void OnGiroZChanged(double value) => GiroMudou();

    private void GiroMudou()
    {
        if (_sync || Clipe == null || OssoIndex < 0) return;
        _pendente = true;
        Desenhar();
    }

    /// <summary>Os campos do osso no quadro (o giro em graus e as chaves) e a prévia.</summary>
    private void Mostrar()
    {
        if (_l == null || Clipe is not { } c || OssoIndex < 0 || OssoIndex >= _l.Esqueleto.N)
        {
            Desenhar();
            return;
        }
        var (r, _) = c.Amostra(_l.Esqueleto, OssoIndex, Quadro);
        Vector3 g = _l.GrausDe(OssoIndex, r);
        _sync = true;
        GiroX = Math.Round(g.X, 1);
        GiroY = Math.Round(g.Y, 1);
        GiroZ = Math.Round(g.Z, 1);
        _sync = false;
        var ch = c.Chaves[OssoIndex].Keys;
        Chaves = ch.Count == 0 ? "sem chave (no repouso)" : ch.Count > 12 ? $"{ch.Count} chaves ({ch.First()} a {ch.Last()})" : "chaves: " + string.Join(", ", ch);
        Desenhar();
    }

    /// <summary>A pose pendente: o giro dos campos como chave numa cópia do clipe.</summary>
    private ClipeChaves ComPendente(ClipeChaves c)
    {
        ClipeChaves k = c.Clone();
        var (_, t) = c.Amostra(_l!.Esqueleto, OssoIndex, Quadro);
        k.Chaves[OssoIndex][Quadro] = (_l.DeGraus(OssoIndex, new Vector3((float)GiroX, (float)GiroY, (float)GiroZ)), t);
        return k;
    }

    /// <summary>O personagem no quadro pela conta do jogo (com a pose pendente, se tem).</summary>
    private void Desenhar()
    {
        if (_l == null || Clipe is not { } c)
        {
            PreviaCena = new SceneDocument();
            return;
        }
        try
        {
            var p = _pendente ? _l.Previa(ComPendente(c)) : _previa ??= _l.Previa(c);
            PreviaCena = Cena(p.Dados, p.Clipe, Math.Min(Quadro, p.Dados.Clipes[p.Clipe].Quadros.Count - 1));
        }
        catch (InvalidDataException e)
        {
            Status = "✖ " + e.Message;
        }
    }

    /// <summary>O personagem no quadro como o PS2 desenha (o skin do <see cref="Ps2Personagem.PosicaoNoJogo"/>), no espaço do Viewport.</summary>
    public static SceneDocument Cena(Ps2PersonagemDados d, int clipe, int quadro)
    {
        var m = new SceneMesh { Name = "Personagem" };
        for (int v = 0; v < d.Pos.Count; v++)
        {
            Vector3 q = Ps2Personagem.PosicaoNoJogo(d, clipe, quadro, v);
            m.Positions.Add(new Vector3(-q.X, -q.Y, q.Z)); // o jogo (Y para cima) no Viewport (o espaço do PS1, como a prévia do editor)
        }
        for (int v = 0; v + 2 < d.Pos.Count; v += 3)
        {
            Vector3 c = Vector3.Clamp((d.Cor[v] + d.Cor[v + 1] + d.Cor[v + 2]) / 3, Vector3.Zero, Vector3.One) * 255;
            m.Triangles.Add(new MeshTriangle(v, v + 1, v + 2, (byte)c.X, (byte)c.Y, (byte)c.Z));
        }
        var doc = new SceneDocument();
        doc.Add(m, "Personagem", Vector3.Zero, ObjectKind.Entity);
        return doc;
    }

    /// <summary>I: a chave do osso escolhido no quadro, com o giro dos campos.</summary>
    [RelayCommand]
    public void InserirChave()
    {
        if (_l == null || Clipe is not { } c || OssoIndex < 0) return;
        var (_, t) = c.Amostra(_l.Esqueleto, OssoIndex, Quadro);
        _l.PorChave(ClipeIndex, OssoIndex, Quadro, _l.DeGraus(OssoIndex, new Vector3((float)GiroX, (float)GiroY, (float)GiroZ)), t);
        _previa = null;
        _pendente = false;
        Status = $"Chave: {Ossos[OssoIndex]} no quadro {Quadro} de \"{c.Nome}\".";
        Mostrar();
    }

    /// <summary>Alt+I: tira a chave do osso escolhido no quadro.</summary>
    [RelayCommand]
    public void TirarChave()
    {
        if (_l == null || Clipe is not { } c || OssoIndex < 0) return;
        bool tinha = _l.TirarChave(ClipeIndex, OssoIndex, Quadro);
        _previa = null;
        _pendente = false;
        Status = tinha ? $"Chave tirada: {Ossos[OssoIndex]} no quadro {Quadro}." : $"{Ossos[OssoIndex]} não tem chave no quadro {Quadro}.";
        Mostrar();
    }

    /// <summary>Um clipe novo (o nome e os quadros dos campos; todos os ossos no repouso).</summary>
    [RelayCommand]
    public void NovoClipe()
    {
        if (_l == null) return;
        string nome = NomeNovo.Trim();
        if (nome.Length == 0)
        {
            Status = "✖ Dê o nome do clipe (o jogo escolhe pelo papel: parado, andar, correr, pular, atacar...).";
            return;
        }
        int i = _l.NovoClipe(nome, QuadrosNovo, Laco);
        RefazerClipes(i);
        Status = $"Clipe \"{nome}\" ({_l.Clipes[i].Quadros} quadros). Gire os ossos e aperte I em cada quadro-chave.";
    }

    [RelayCommand]
    public void Tocar()
    {
        if (Tocando) PararDeTocar();
        else if (Clipe != null)
        {
            Tocando = true;
            _timer.Start();
        }
    }

    private void PararDeTocar()
    {
        _timer.Stop();
        Tocando = false;
    }

    private void Avancar()
    {
        if (Clipe is not { } c) return;
        if (Quadro < c.Quadros - 1) Quadro++;
        else if (c.Laco) Quadro = 0;
        else PararDeTocar();
    }

    [RelayCommand]
    public void QuadroAnterior() => Quadro = Math.Max(0, Quadro - 1);

    [RelayCommand]
    public void QuadroSeguinte() => Quadro = Math.Min(UltimoQuadro, Quadro + 1);

    [RelayCommand]
    public void Inicio() => Quadro = 0;

    [RelayCommand]
    public void Fim() => Quadro = UltimoQuadro;

    /// <summary>Grava os clipes mexidos no .glb (o jogo toca no próximo build).</summary>
    [RelayCommand]
    public void Salvar()
    {
        if (_l == null) return;
        try
        {
            string[] mexidos = [.. _l.Mexidos.Order(StringComparer.Ordinal)];
            _l.Salvar();
            Status = mexidos.Length == 0 ? "Nada mudou." : string.Create(CultureInfo.InvariantCulture,
                $"✔ {string.Join(", ", mexidos.Select(m => $"\"{m}\""))} em {Path.GetFileName(_l.Arquivo)} (o antes ficou em .antes_animacao). O jogo toca no próximo build.");
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status = "✖ Não gravou: " + e.Message;
        }
    }
}
