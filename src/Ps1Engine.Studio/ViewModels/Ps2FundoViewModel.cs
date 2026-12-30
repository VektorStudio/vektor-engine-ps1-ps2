using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Sprites;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// HE17 (22/11/2026): a sub-aba 🖼 Fundo pré-renderizado da 🏠 Cena do PS2. Uma imagem própria (ou o render de uma cena no
/// Blender) com a câmera fixa da engine: a grade do chão por cima (a conta exata, <see cref="Ps2Fundo.Projetar(double[], Vector3)"/>),
/// as áreas de colisão desenhadas no chão (retângulo, círculo, faixa), as máscaras à mão, a IA de profundidade calibrada
/// pelo chão, a prévia em 256 cores com o boneco que some atrás do que está na frente, e o salvar (o json, o .FND e o
/// scripts/fundos_gerado.lua). Toda a conta fica no <see cref="Ps2FundoCena"/> do Core; aqui só o estado da tela.
/// </summary>
public sealed partial class Ps2FundoViewModel : ObservableObject
{
    public string Pasta { get; }
    public string RepoRoot { get; }

    /// <summary>Quem roda o Python da IA (os testes trocam).</summary>
    public IIaExecutor Executor { get; set; } = new IaExecutorProcesso();

    public static IReadOnlyList<string> Ferramentas { get; } = ["🎥 Câmera", "▭ Retângulo", "◯ Círculo", "〰 Faixa", "✂ Máscara", "🧍 Boneco"];
    public const int FerrCamera = 0, FerrRetangulo = 1, FerrCirculo = 2, FerrFaixa = 3, FerrMascara = 4, FerrBoneco = 5;

    public ObservableCollection<string> Fundos { get; } = [];
    public ObservableCollection<string> Formas { get; } = [];
    public ObservableCollection<string> Mascaras { get; } = [];
    public ObservableCollection<string> Passagens { get; } = [];
    public ObservableCollection<string> Camadas { get; } = [];

    [ObservableProperty] private string? _fundoEscolhido;
    [ObservableProperty] private string _nome = "F01";
    [ObservableProperty] private string _sala = "";
    [ObservableProperty] private string _fonteInfo = "Sem imagem: 🖼 Abrir imagem ou 🎬 Abrir cena.";
    [ObservableProperty] private double _camX, _camY = 1.7, _camZ = 5, _alvoX, _alvoY = 1, _alvoZ;
    [ObservableProperty] private double _giro, _inclinacao;
    [ObservableProperty] private bool _telaLarga;
    [ObservableProperty] private int _ferramenta = FerrCamera;
    [ObservableProperty] private double _alturaForma = 1, _larguraFaixa = 1, _distanciaMascara = 3;
    [ObservableProperty] private bool _fonteFormas = true, _fonteMascaras = true, _fonteIa, _fonteRender = true;
    [ObservableProperty] private bool _mostrarGrade = true, _mostrarZ;
    [ObservableProperty] private bool _zonaAuto = true;
    [ObservableProperty] private double _zonaX1, _zonaY1, _zonaZ1, _zonaX2, _zonaY2 = 3, _zonaZ2;
    [ObservableProperty] private int _formaIndex = -1, _mascaraIndex = -1, _passagemIndex = -1;
    [ObservableProperty] private string _passagemNome = "Porta";
    [ObservableProperty] private string _passagemDestino = "";
    [ObservableProperty] private double _passagemX, _passagemZ, _passagemRaio = 1.2, _passagemChegadaX, _passagemChegadaZ;
    [ObservableProperty] private int _passagemTipoIndex;
    public static IReadOnlyList<string> TiposPassagem { get; } = ["Porta", "Estrada", "Caminho"];
    public static IReadOnlyList<string> ModosCamada { get; } = ["Normal", "Aditivo (neon/brilho)", "Subtrativo (sombra)"];
    [ObservableProperty] private int _camadaIndex = -1, _camadaModoIndex = 1;
    [ObservableProperty] private string _camadaNome = "Neon";
    [ObservableProperty] private double _camadaX = 160, _camadaY = 80, _camadaW = 140, _camadaH = 48, _camadaZ = 4.0;
    [ObservableProperty] private double _camadaScrollX, _camadaFlickerHz = 2.0, _camadaPulseAmp = 0.4;
    [ObservableProperty] private bool _camadaZTeste = true;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _relatorio = "";
    [ObservableProperty] private bool _iaDisponivel;
    [ObservableProperty] private string _iaAviso = "";
    [ObservableProperty] private bool _ocupado;

    /// <summary>A prévia composta (640 × 448); muda a cada <see cref="PreviaMudou"/>.</summary>
    public ImagemRgba? Previa { get; private set; }

    public event Action? PreviaMudou;

    /// <summary>O documento que vai para o json.</summary>
    public Ps2FundoCenaDoc Doc => _doc;

    /// <summary>O boneco (os pés no chão), ou null.</summary>
    public Vector3? Boneco { get; set; }

    private Ps2FundoCenaDoc _doc = new();
    private ImagemRgba? _imagem;      // a imagem no tamanho da tela (antes das 256 cores)
    private ImagemRgba? _reduzida;    // a mesma em 256 cores (como vai ao console)
    private List<Ps2FundoTriangulo>? _trisRender;
    private (Vector3 Pos, Vector3 Alvo, bool Larga)? _cameraDoRender;
    private float[]? _ia;
    private int _versaoImagem;
    private bool _sincronizando;

    // o desenho em andamento
    private Ps2FundoForma? _pendente;
    private Ps2FundoMascara? _mascaraPendente;
    private bool _apertado, _arrastou;
    private double _px0, _py0, _giro0, _incl0;
    private Vector3 _cam0, _alvo0;

    private static readonly Lazy<ImagemRgba> Vazio = new(() =>
    {
        var px = new RgbaColor[Ps2Fundo.Largura * Ps2Fundo.Altura];
        for (int j = 0; j < Ps2Fundo.Altura; j++)
            for (int i = 0; i < Ps2Fundo.Largura; i++)
            {
                byte g = (byte)(((i >> 5) + (j >> 5)) % 2 == 0 ? 38 : 46);
                px[j * Ps2Fundo.Largura + i] = new RgbaColor(g, g, (byte)(g + 6), 255);
            }
        return new ImagemRgba(Ps2Fundo.Largura, Ps2Fundo.Altura, px);
    });

    public Ps2FundoViewModel(string pasta, string repoRoot)
    {
        Pasta = Path.GetFullPath(pasta);
        RepoRoot = repoRoot;
        var falta = new Ps2FundoIa(repoRoot, Executor).Falta();
        IaDisponivel = falta.Count == 0;
        IaAviso = IaDisponivel
            ? "A IA de profundidade (Depth-Anything V2 Small, Apache-2.0) está pronta: 🤖 Calcular, depois ligue a fonte."
            : "A IA de profundidade fica desligada. Falta: " + string.Join("; ", falta) + ".";
        LerFundos();
        DoDoc();
        Atualizar();
    }

    // ------------------------------------------------------------------ a lista de fundos do projeto

    private void LerFundos()
    {
        Fundos.Clear();
        foreach (Ps2FundoCenaDoc d in Ps2FundoCena.Todos(Pasta)) Fundos.Add(d.Nome);
    }

    [RelayCommand]
    private void AbrirFundo()
    {
        if (FundoEscolhido is not { Length: > 0 } nome) return;
        try
        {
            _doc = Ps2FundoCena.Ler(Ps2FundoCena.CaminhoJson(Pasta, nome));
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or InvalidDataException)
        {
            Status = $"✖ O {nome}{Ps2FundoCena.ExtensaoJson} não abre: {e.Message}";
            return;
        }
        LimparFonte();
        DoDoc();
        if (_doc.Imagem.Length > 0) CarregarImagem(Ps2FundoCena.Resolver(Pasta, _doc.Imagem), esperar: false);
        else if (_doc.Cena.Length > 0) FonteInfo = $"Cena: {_doc.Cena} (🎬 Renderizar para ver)";
        Status = $"📂 {nome} aberto.";
        Atualizar();
    }

    [RelayCommand]
    private void Novo()
    {
        int n = 1;
        while (Fundos.Contains($"F{n:00}")) n++;
        _doc = new Ps2FundoCenaDoc { Nome = $"F{n:00}" };
        LimparFonte();
        Boneco = null;
        DoDoc();
        Status = "Fundo novo: abra uma imagem ou uma cena.";
        Atualizar();
    }

    private void LimparFonte()
    {
        _imagem = _reduzida = null;
        _trisRender = null;
        _cameraDoRender = null;
        _ia = null;
        _pendente = null;
        _mascaraPendente = null;
        _versaoImagem++;
        FonteInfo = "Sem imagem: 🖼 Abrir imagem ou 🎬 Abrir cena.";
    }

    /// <summary>Do documento para os campos da tela.</summary>
    private void DoDoc()
    {
        _sincronizando = true;
        try
        {
            Nome = _doc.Nome;
            Sala = _doc.Sala;
            (CamX, CamY, CamZ) = (_doc.Camera[0], _doc.Camera[1], _doc.Camera[2]);
            (AlvoX, AlvoY, AlvoZ) = (_doc.Alvo[0], _doc.Alvo[1], _doc.Alvo[2]);
            (double g, double i) = Ps2FundoCena.Giro(_doc.Pos, _doc.AlvoV);
            (Giro, Inclinacao) = (Math.Round(g, 2), Math.Round(i, 2));
            TelaLarga = _doc.TelaLarga;
            FonteFormas = _doc.Fontes.Formas;
            FonteMascaras = _doc.Fontes.Mascaras;
            FonteIa = _doc.Fontes.Ia && IaDisponivel;
            FonteRender = _doc.Fontes.Render;
            ZonaAuto = _doc.Zona == null;
        }
        finally
        {
            _sincronizando = false;
        }
        AtualizarListas();
        AtualizarZonaCampos();
    }

    // ------------------------------------------------------------------ os campos para o documento

    partial void OnNomeChanged(string value)
    {
        if (!_sincronizando) _doc.Nome = (value ?? "").Trim().ToUpperInvariant();
    }

    partial void OnSalaChanged(string value)
    {
        if (!_sincronizando) _doc.Sala = (value ?? "").Trim();
    }

    partial void OnCamXChanged(double value) => CameraMudou(true);
    partial void OnCamYChanged(double value) => CameraMudou(true);
    partial void OnCamZChanged(double value) => CameraMudou(true);
    partial void OnAlvoXChanged(double value) => CameraMudou(true);
    partial void OnAlvoYChanged(double value) => CameraMudou(true);
    partial void OnAlvoZChanged(double value) => CameraMudou(true);
    partial void OnGiroChanged(double value) => CameraMudou(false);
    partial void OnInclinacaoChanged(double value) => CameraMudou(false);

    /// <summary>A câmera mudou pelos números: pela posição e pelo alvo, ou pelo giro e pela inclinação (o alvo anda junto).</summary>
    private void CameraMudou(bool porAlvo)
    {
        if (_sincronizando) return;
        _sincronizando = true;
        try
        {
            var pos = new Vector3((float)CamX, (float)CamY, (float)CamZ);
            var alvo = new Vector3((float)AlvoX, (float)AlvoY, (float)AlvoZ);
            if (porAlvo)
            {
                if (Vector3.Distance(pos, alvo) < 1e-3f) return;
                (double g, double i) = Ps2FundoCena.Giro(pos, alvo);
                (Giro, Inclinacao) = (Math.Round(g, 2), Math.Round(i, 2));
            }
            else
            {
                double dist = Math.Max(1, Vector3.Distance(pos, alvo));
                alvo = Ps2FundoCena.AlvoDeGiro(pos, Giro, Inclinacao, dist);
                (AlvoX, AlvoY, AlvoZ) = (Math.Round(alvo.X, 3), Math.Round(alvo.Y, 3), Math.Round(alvo.Z, 3));
                alvo = new Vector3((float)AlvoX, (float)AlvoY, (float)AlvoZ);
            }
            _doc.Camera = [pos.X, pos.Y, pos.Z];
            _doc.Alvo = [alvo.X, alvo.Y, alvo.Z];
        }
        finally
        {
            _sincronizando = false;
        }
        AvisarRenderVelho();
        AtualizarZonaCampos();
        Atualizar();
    }

    private void AvisarRenderVelho()
    {
        if (_cameraDoRender is { } c && (c.Pos != _doc.Pos || c.Alvo != _doc.AlvoV || c.Larga != _doc.TelaLarga))
            Status = "⚠ A câmera mudou depois do render: a imagem é da câmera antiga. 🎬 Renderizar de novo.";
    }

    partial void OnTelaLargaChanged(bool value)
    {
        if (_sincronizando) return;
        _doc.TelaLarga = value;
        // a imagem própria é cortada para o formato da tela: corta de novo
        if (_doc.Imagem.Length > 0 && _doc.Cena.Length == 0) CarregarImagem(Ps2FundoCena.Resolver(Pasta, _doc.Imagem), esperar: false);
        AvisarRenderVelho();
        Atualizar();
    }

    partial void OnFonteFormasChanged(bool value) => Fontes(f => f.Formas = value);
    partial void OnFonteMascarasChanged(bool value) => Fontes(f => f.Mascaras = value);
    partial void OnFonteRenderChanged(bool value) => Fontes(f => f.Render = value);

    partial void OnFonteIaChanged(bool value)
    {
        if (value && !IaDisponivel)
        {
            Status = "✖ " + IaAviso;
            FonteIa = false;
            return;
        }
        Fontes(f => f.Ia = value);
        if (value && _ia == null && !_sincronizando) Status = "A fonte da IA está ligada: 🤖 Calcular a profundidade para ver na prévia (o Salvar calcula sozinho).";
    }

    private void Fontes(Action<Ps2FundoFontesZ> f)
    {
        if (_sincronizando) return;
        f(_doc.Fontes);
        Atualizar();
    }

    partial void OnMostrarGradeChanged(bool value) => Atualizar();
    partial void OnMostrarZChanged(bool value) => Atualizar();

    partial void OnAlturaFormaChanged(double value)
    {
        if (_sincronizando || FormaEscolhida() is not { } f) return;
        f.Altura = Math.Max(0.05, value);
        AtualizarListas();
        Atualizar();
    }

    partial void OnLarguraFaixaChanged(double value)
    {
        if (_sincronizando || FormaEscolhida() is not { Tipo: Ps2FundoForma.Faixa } f) return;
        f.Largura = Math.Max(0.05, value);
        AtualizarListas();
        Atualizar();
    }

    partial void OnDistanciaMascaraChanged(double value)
    {
        if (_sincronizando || MascaraIndex < 0 || MascaraIndex >= _doc.Mascaras.Count) return;
        _doc.Mascaras[MascaraIndex].Distancia = Math.Max(Ps2Fundo.Perto, value);
        AtualizarListas();
        Atualizar();
    }

    partial void OnFormaIndexChanged(int value)
    {
        if (FormaEscolhida() is not { } f) return;
        _sincronizando = true;
        try
        {
            AlturaForma = f.Altura;
            if (f.Tipo == Ps2FundoForma.Faixa) LarguraFaixa = f.Largura;
        }
        finally
        {
            _sincronizando = false;
        }
    }

    partial void OnMascaraIndexChanged(int value)
    {
        if (value < 0 || value >= _doc.Mascaras.Count) return;
        _sincronizando = true;
        try
        {
            DistanciaMascara = _doc.Mascaras[value].Distancia;
        }
        finally
        {
            _sincronizando = false;
        }
    }

    private Ps2FundoForma? FormaEscolhida() => FormaIndex >= 0 && FormaIndex < _doc.Formas.Count ? _doc.Formas[FormaIndex] : null;

    partial void OnZonaAutoChanged(bool value)
    {
        if (_sincronizando) return;
        _doc.Zona = value ? null : Ps2FundoCena.ZonaAutomatica(_doc);
        AtualizarZonaCampos();
        Atualizar();
    }

    partial void OnZonaX1Changed(double value) => ZonaMudou();
    partial void OnZonaY1Changed(double value) => ZonaMudou();
    partial void OnZonaZ1Changed(double value) => ZonaMudou();
    partial void OnZonaX2Changed(double value) => ZonaMudou();
    partial void OnZonaY2Changed(double value) => ZonaMudou();
    partial void OnZonaZ2Changed(double value) => ZonaMudou();

    private void ZonaMudou()
    {
        if (_sincronizando || ZonaAuto) return;
        _doc.Zona = [ZonaX1, ZonaY1, ZonaZ1, ZonaX2, ZonaY2, ZonaZ2];
        Atualizar();
    }

    private void AtualizarZonaCampos()
    {
        double[] z = Ps2FundoCena.Zona(_doc);
        _sincronizando = true;
        try
        {
            (ZonaX1, ZonaY1, ZonaZ1, ZonaX2, ZonaY2, ZonaZ2) = (z[0], z[1], z[2], z[3], z[4], z[5]);
        }
        finally
        {
            _sincronizando = false;
        }
    }

    private void AtualizarListas()
    {
        int fi = FormaIndex, mi = MascaraIndex;
        Formas.Clear();
        foreach (Ps2FundoForma f in _doc.Formas.Where(f => f != _pendente)) Formas.Add(Descrever(f));
        Mascaras.Clear();
        foreach (Ps2FundoMascara m in _doc.Mascaras.Where(m => m != _mascaraPendente))
            Mascaras.Add(string.Create(CultureInfo.InvariantCulture, $"✂ {m.Pontos.Count} cantos a {m.Distancia:0.##} m"));
        Passagens.Clear();
        foreach (Ps2FundoPassagem p in _doc.Passagens ?? [])
            Passagens.Add(string.Create(CultureInfo.InvariantCulture, $"🚪 {p.Tipo} → {p.DestinoSala} em ({p.X:0.#}; {p.Z:0.#})"));
        Camadas.Clear();
        foreach (Ps2FundoCamadaAnimada ca in _doc.CamadasAnimadas ?? [])
            Camadas.Add(string.Create(CultureInfo.InvariantCulture, $"✨ {ca.Nome} ({ca.W:0}×{ca.H:0} @ {ca.ZMetros:0.#}m, {ModosCamada[Math.Clamp(ca.Modo, 0, 2)]})"));
        _sincronizando = true;
        try
        {
            FormaIndex = fi < Formas.Count ? fi : Formas.Count - 1;
            MascaraIndex = mi < Mascaras.Count ? mi : Mascaras.Count - 1;
            PassagemIndex = Passagens.Count > 0 ? Math.Clamp(PassagemIndex, 0, Passagens.Count - 1) : -1;
            CamadaIndex = Camadas.Count > 0 ? Math.Clamp(CamadaIndex, 0, Camadas.Count - 1) : -1;
        }
        finally
        {
            _sincronizando = false;
        }
    }

    private static string Descrever(Ps2FundoForma f)
    {
        var p = f.Pontos;
        string P(double[] q) => string.Create(CultureInfo.InvariantCulture, $"({q[0]:0.##}; {q[1]:0.##})");
        return f.Tipo switch
        {
            Ps2FundoForma.Retangulo when p.Count >= 2 => string.Create(CultureInfo.InvariantCulture, $"▭ {P(p[0])} a {P(p[1])}, {f.Altura:0.##} m de altura"),
            Ps2FundoForma.Circulo when p.Count >= 1 => string.Create(CultureInfo.InvariantCulture, $"◯ {P(p[0])}, raio {f.Raio:0.##} m, {f.Altura:0.##} m de altura"),
            Ps2FundoForma.Faixa => string.Create(CultureInfo.InvariantCulture, $"〰 {p.Count} pontos, {f.Largura:0.##} m de largura, {f.Altura:0.##} m de altura"),
            _ => f.Tipo,
        };
    }

    [RelayCommand]
    private void AdicionarPassagem()
    {
        if (string.IsNullOrWhiteSpace(PassagemDestino))
        {
            Status = "Escreva o nome da sala de destino antes de adicionar a passagem.";
            return;
        }
        _doc.Passagens ??= [];
        _doc.Passagens.Add(new Ps2FundoPassagem
        {
            Nome = PassagemNome.Trim(),
            DestinoSala = PassagemDestino.Trim(),
            X = PassagemX,
            Z = PassagemZ,
            Raio = Math.Max(0.3, PassagemRaio),
            ChegadaX = PassagemChegadaX,
            ChegadaZ = PassagemChegadaZ,
            Tipo = TiposPassagem[Math.Clamp(PassagemTipoIndex, 0, TiposPassagem.Count - 1)],
        });
        AtualizarListas();
        Status = $"✔ Passagem para \"{PassagemDestino.Trim()}\" adicionada (gera ps2.porta no Lua).";
    }

    [RelayCommand]
    private void ApagarPassagem()
    {
        if (_doc.Passagens == null || PassagemIndex < 0 || PassagemIndex >= _doc.Passagens.Count) return;
        _doc.Passagens.RemoveAt(PassagemIndex);
        AtualizarListas();
    }

    [RelayCommand]
    private void AdicionarCamada()
    {
        _doc.CamadasAnimadas ??= [];
        if (_doc.CamadasAnimadas.Count >= 8)
        {
            Status = "Máximo de 8 camadas animadas por fundo (FUNDO_CAMADAS_MAX).";
            return;
        }
        _doc.CamadasAnimadas.Add(new Ps2FundoCamadaAnimada
        {
            Nome = string.IsNullOrWhiteSpace(CamadaNome) ? $"Camada {_doc.CamadasAnimadas.Count + 1}" : CamadaNome.Trim(),
            X = (float)CamadaX,
            Y = (float)CamadaY,
            W = (float)Math.Max(4, CamadaW),
            H = (float)Math.Max(4, CamadaH),
            ZMetros = (float)Math.Clamp(CamadaZ, 1.0, 1999.0),
            Modo = Math.Clamp(CamadaModoIndex, 0, 2),
            ScrollX = (float)CamadaScrollX,
            FlickerHz = (float)Math.Max(0, CamadaFlickerHz),
            PulseAmp = (float)Math.Clamp(CamadaPulseAmp, 0, 1),
            ZTeste = CamadaZTeste,
        });
        AtualizarListas();
        Status = $"✨ Camada animada \"{CamadaNome}\" adicionada (gera ps2.fundo_camada no Lua).";
    }

    [RelayCommand]
    private void ApagarCamada()
    {
        if (_doc.CamadasAnimadas == null || CamadaIndex < 0 || CamadaIndex >= _doc.CamadasAnimadas.Count) return;
        _doc.CamadasAnimadas.RemoveAt(CamadaIndex);
        AtualizarListas();
    }

    [RelayCommand]
    private void ApagarForma()
    {
        if (FormaEscolhida() is not { } f) return;
        _doc.Formas.Remove(f);
        AtualizarListas();
        AtualizarZonaCampos();
        Atualizar();
    }

    [RelayCommand]
    private void ApagarMascara()
    {
        if (MascaraIndex < 0 || MascaraIndex >= _doc.Mascaras.Count) return;
        _doc.Mascaras.RemoveAt(MascaraIndex);
        AtualizarListas();
        Atualizar();
    }

    [RelayCommand]
    private void TirarBoneco()
    {
        Boneco = null;
        Atualizar();
    }

    // ------------------------------------------------------------------ a imagem e a cena

    /// <summary>A imagem própria (PNG, JPG): ajustada à tela, depois reduzida a 256 cores (em segundo plano, ou já, com <paramref name="esperar"/>).</summary>
    public void AbrirImagem(string arquivo, bool esperar = false)
    {
        _doc.Imagem = Ps2FundoCena.Relativo(Pasta, Path.GetFullPath(arquivo));
        _doc.Cena = "";
        _trisRender = null;
        _cameraDoRender = null;
        _ia = null;
        CarregarImagem(arquivo, esperar);
        Atualizar();
    }

    private void CarregarImagem(string arquivo, bool esperar)
    {
        try
        {
            _imagem = Ps2FundoCena.AjustarImagem(arquivo, _doc.TelaLarga);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            Status = $"✖ A imagem não abre: {e.Message}";
            return;
        }
        FonteInfo = $"Imagem: {_doc.Imagem}";
        Reduzir(esperar);
    }

    private void Reduzir(bool esperar)
    {
        if (_imagem is not { } im) return;
        int versao = ++_versaoImagem;
        _reduzida = null;
        if (esperar)
        {
            _reduzida = Ps2Fundo.Reduzir256(im).Previa;
            return;
        }
        Status = "🎨 A imagem em 256 cores (como vai ao console)...";
        _ = Task.Run(() => Ps2Fundo.Reduzir256(im).Previa).ContinueWith(t =>
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (versao != _versaoImagem || t.IsFaulted) return;
                _reduzida = t.Result;
                Status = "✔ A imagem em 256 cores está na prévia.";
                Atualizar();
            });
        }, TaskScheduler.Default);
    }

    /// <summary>A cena do Blender (.blend, .glb, .gltf) como fonte; o 🎬 Renderizar faz a imagem e o Z.</summary>
    public void AbrirCena(string arquivo)
    {
        _doc.Cena = Ps2FundoCena.Relativo(Pasta, Path.GetFullPath(arquivo));
        _doc.Imagem = "";
        LimparFonte();
        FonteInfo = $"Cena: {_doc.Cena} (🎬 Renderizar para ver)";
        Atualizar();
    }

    [RelayCommand]
    private async Task Renderizar()
    {
        if (_doc.Cena.Length == 0)
        {
            Status = "Abra uma cena (.blend, .glb) primeiro.";
            return;
        }
        if (Ocupado) return;
        Ocupado = true;
        Status = "🎬 O Blender renderiza com a câmera da engine...";
        string cena = Ps2FundoCena.Resolver(Pasta, _doc.Cena);
        Vector3 pos = _doc.Pos, alvo = _doc.AlvoV;
        bool larga = _doc.TelaLarga;
        string pasta = Ps2Fundo.PastaTemporaria();
        try
        {
            (ImagemRgba im, List<Ps2FundoTriangulo> tris, string motor) = await Task.Run(() =>
            {
                (string png, List<Ps2FundoTriangulo> t, string m) = Ps2Fundo.RenderizarNoBlender(cena, pos, alvo, larga, pasta);
                return (ImagemRgba.Abrir(png), t, m);
            });
            _imagem = im;
            _trisRender = tris;
            _cameraDoRender = (pos, alvo, larga);
            _ia = null;
            FonteInfo = $"Cena: {_doc.Cena} ({tris.Count} triângulos, motor {motor})";
            Reduzir(esperar: false);
            Status = $"✔ Render pronto ({tris.Count} triângulos).";
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or InvalidOperationException)
        {
            Status = "✖ " + e.Message;
        }
        finally
        {
            Ocupado = false;
            try { Directory.Delete(pasta, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        Atualizar();
    }

    [RelayCommand]
    private async Task CalcularIa()
    {
        if (_imagem is not { } im)
        {
            Status = "Abra uma imagem primeiro.";
            return;
        }
        if (!IaDisponivel)
        {
            Status = "✖ " + IaAviso;
            return;
        }
        if (Ocupado) return;
        Ocupado = true;
        Status = "🤖 A IA de profundidade (Depth-Anything V2 Small)...";
        string pasta = Ps2Fundo.PastaTemporaria();
        try
        {
            _ia = await new Ps2FundoIa(RepoRoot, Executor).ProfundidadeAsync(im, pasta);
            FonteIa = true;
            Status = "✔ A profundidade da IA está na prévia (calibrada pelo chão: veja o relatório).";
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException)
        {
            Status = "✖ " + e.Message;
        }
        finally
        {
            Ocupado = false;
            try { Directory.Delete(pasta, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        Atualizar();
    }

    // ------------------------------------------------------------------ a prévia

    /// <summary>Refaz o Z das fontes ligadas e a prévia (a imagem em 256 cores, ou a de antes enquanto reduz).</summary>
    public void Atualizar()
    {
        var cam = Ps2FundoCamera.De(_doc);
        uint[]? zRender = _trisRender != null ? Ps2Fundo.RasterizarZ(_trisRender, cam.Pos, cam.Alvo, cam.TelaLarga) : null;
        uint[] z = Ps2FundoCena.ZFinal(_doc, cam, zRender, _ia, out Ps2FundoCalibracao? cal);
        ushort[] z16 = Ps2Fundo.ZParaU16(z);
        var linhas = new List<string>();
        if (cal != null) linhas.Add(Ps2FundoCena.Relatorio(cal));
        else if (_doc.Fontes.Ia) linhas.Add("IA: ligada, ainda sem a profundidade (🤖 Calcular).");
        var par = Ps2FundoCena.ParedesDe(_doc);
        linhas.Add(string.Create(CultureInfo.InvariantCulture, $"Z cobre {100 * Ps2Fundo.Cobertura(z16):0.0}% da tela; {_doc.Formas.Count} forma(s) = {par.Count} caixa(s) de colisão; {_doc.Mascaras.Count} máscara(s)."));
        if (par.Count > Ps2FundoCena.ParedesMax) linhas.Add($"⚠ {par.Count} caixas: a engine aceita {Ps2FundoCena.ParedesMax} por sala.");
        Relatorio = string.Join("\n", linhas);
        Previa = Ps2FundoCena.Compor(_reduzida ?? _imagem ?? Vazio.Value, z16, _doc, Boneco, new Ps2FundoCamadas(MostrarGrade, true, true, true, MostrarZ));
        PreviaMudou?.Invoke();
    }

    // ------------------------------------------------------------------ o mouse sobre a imagem (pixels da tela da engine)

    private Ps2FundoCamera Cam => Ps2FundoCamera.De(_doc);

    /// <summary>O botão apertado no pixel (px, py) da tela da engine; o direito conclui a faixa ou a máscara.</summary>
    public void Apertar(double px, double py, bool direito, bool shift)
    {
        if (direito)
        {
            Concluir();
            return;
        }
        _apertado = true;
        _arrastou = false;
        (_px0, _py0) = (px, py);
        Vector3? chao = Cam.NoChao(px, py);
        switch (Ferramenta)
        {
            case FerrCamera:
                (_giro0, _incl0, _cam0, _alvo0) = (Giro, Inclinacao, _doc.Pos, _doc.AlvoV);
                break;
            case FerrRetangulo or FerrCirculo:
                if (chao is not { } c)
                {
                    Status = "Esse ponto não está no chão (y = 0) na frente da câmera.";
                    return;
                }
                if (_pendente != null)
                {
                    // o segundo clique (dois cliques em vez de arrastar)
                    Mexer(_pendente, c);
                    Fechar();
                    return;
                }
                _pendente = Ferramenta == FerrRetangulo
                    ? new Ps2FundoForma { Tipo = Ps2FundoForma.Retangulo, Pontos = [[c.X, c.Z], [c.X, c.Z]], Altura = AlturaForma }
                    : new Ps2FundoForma { Tipo = Ps2FundoForma.Circulo, Pontos = [[c.X, c.Z]], Raio = 0.01, Altura = AlturaForma };
                _doc.Formas.Add(_pendente);
                break;
            case FerrFaixa:
                if (chao is not { } d)
                {
                    Status = "Esse ponto não está no chão (y = 0) na frente da câmera.";
                    return;
                }
                if (_pendente == null)
                {
                    _pendente = new Ps2FundoForma { Tipo = Ps2FundoForma.Faixa, Pontos = [[d.X, d.Z], [d.X, d.Z]], Largura = LarguraFaixa, Altura = AlturaForma };
                    _doc.Formas.Add(_pendente);
                    Status = "〰 A faixa: clique em cada ponto; o botão direito (ou ✔ Concluir) termina.";
                }
                else
                {
                    _pendente.Pontos[^1] = [d.X, d.Z];
                    _pendente.Pontos.Add([d.X, d.Z]);
                }
                break;
            case FerrMascara:
                if (_mascaraPendente == null)
                {
                    _mascaraPendente = new Ps2FundoMascara { Pontos = [[px, py], [px, py]], Distancia = DistanciaMascara };
                    _doc.Mascaras.Add(_mascaraPendente);
                    Status = "✂ A máscara: clique em cada canto em volta do que fica na frente; o botão direito (ou ✔ Concluir) fecha.";
                }
                else
                {
                    _mascaraPendente.Pontos[^1] = [px, py];
                    _mascaraPendente.Pontos.Add([px, py]);
                }
                break;
            case FerrBoneco:
                if (chao is { } b) Boneco = b;
                break;
        }
        Atualizar();
    }

    /// <summary>O mouse andou (com ou sem o botão apertado).</summary>
    public void Mover(double px, double py, bool shift)
    {
        if (_apertado && Math.Abs(px - _px0) + Math.Abs(py - _py0) > 3) _arrastou = true;
        Vector3? chao = Cam.NoChao(px, py);
        switch (Ferramenta)
        {
            case FerrCamera when _apertado:
                double dx = px - _px0, dy = py - _py0;
                if (shift)
                {
                    // Shift + arrastar: anda com a câmera (e o alvo) pelo chão, para os lados e para a frente
                    Vector3 f = _alvo0 - _cam0;
                    var fh = Vector3.Normalize(new Vector3(f.X, 0, f.Z) + new Vector3(0, 0, 1e-6f));
                    var dir = new Vector3(-fh.Z, 0, fh.X);
                    Vector3 delta = (dir * (float)(-dx) + fh * (float)dy) * 0.02f;
                    MoverCamera(_cam0 + delta, _alvo0 + delta);
                }
                else
                {
                    // arrastar: gira a câmera (para a direita o giro diminui, como o yaw da engine) e inclina
                    Giro = Math.Round(_giro0 - dx * 0.15, 2);
                    Inclinacao = Math.Round(Math.Clamp(_incl0 - dy * 0.15, -89, 89), 2);
                }
                return;
            case FerrRetangulo or FerrCirculo when _pendente != null && chao is { } c:
                Mexer(_pendente, c);
                Atualizar();
                return;
            case FerrFaixa when _pendente != null && chao is { } d:
                _pendente.Pontos[^1] = [d.X, d.Z];
                Atualizar();
                return;
            case FerrMascara when _mascaraPendente != null:
                _mascaraPendente.Pontos[^1] = [px, py];
                Atualizar();
                return;
            case FerrBoneco when _apertado && chao is { } b:
                Boneco = b;
                Atualizar();
                return;
        }
    }

    /// <summary>O botão solto: o retângulo e o círculo arrastados terminam; sem arrastar, esperam o segundo clique.</summary>
    public void Soltar(double px, double py)
    {
        _apertado = false;
        if (Ferramenta is FerrRetangulo or FerrCirculo && _pendente != null && _arrastou) Fechar();
    }

    /// <summary>A roda do mouse: no modo câmera, sobe e desce a câmera (e o alvo) 10 cm por dente.</summary>
    public void Rodar(double dentes)
    {
        if (Ferramenta != FerrCamera) return;
        var d = new Vector3(0, (float)(dentes * 0.1), 0);
        MoverCamera(_doc.Pos + d, _doc.AlvoV + d);
    }

    private void MoverCamera(Vector3 pos, Vector3 alvo)
    {
        _sincronizando = true;
        try
        {
            (CamX, CamY, CamZ) = (Math.Round(pos.X, 3), Math.Round(pos.Y, 3), Math.Round(pos.Z, 3));
            (AlvoX, AlvoY, AlvoZ) = (Math.Round(alvo.X, 3), Math.Round(alvo.Y, 3), Math.Round(alvo.Z, 3));
        }
        finally
        {
            _sincronizando = false;
        }
        CameraMudou(true);
    }

    private static void Mexer(Ps2FundoForma f, Vector3 c)
    {
        if (f.Tipo == Ps2FundoForma.Retangulo) f.Pontos[1] = [c.X, c.Z];
        else f.Raio = Math.Max(0.05, Math.Sqrt(Math.Pow(c.X - f.Pontos[0][0], 2) + Math.Pow(c.Z - f.Pontos[0][1], 2)));
    }

    private void Fechar()
    {
        if (_pendente is { } f)
        {
            bool vazio = f.Tipo == Ps2FundoForma.Retangulo && f.Pontos.Count >= 2
                && (Math.Abs(f.Pontos[0][0] - f.Pontos[1][0]) < 0.05 || Math.Abs(f.Pontos[0][1] - f.Pontos[1][1]) < 0.05);
            if (vazio)
            {
                _doc.Formas.Remove(f);
                Status = "O retângulo ficou fino demais (menos de 5 cm): desenhe de novo.";
            }
            else Status = $"✔ {Descrever(f)}.";
        }
        _pendente = null;
        AtualizarListas();
        FormaIndex = Formas.Count - 1;
        AtualizarZonaCampos();
        Atualizar();
    }

    /// <summary>Termina a faixa (tira o ponto que segue o mouse) ou fecha a máscara.</summary>
    [RelayCommand]
    public void Concluir()
    {
        if (_pendente is { Tipo: Ps2FundoForma.Faixa } f)
        {
            if (f.Pontos.Count > 2) f.Pontos.RemoveAt(f.Pontos.Count - 1);
            if (f.Pontos.Count < 2 || (f.Pontos.Count == 2 && Math.Abs(f.Pontos[0][0] - f.Pontos[1][0]) + Math.Abs(f.Pontos[0][1] - f.Pontos[1][1]) < 0.05))
            {
                _doc.Formas.Remove(f);
                Status = "A faixa precisa de 2 pontos.";
            }
            _pendente = null;
            AtualizarListas();
            FormaIndex = Formas.Count - 1;
            AtualizarZonaCampos();
        }
        else if (_pendente != null) Fechar();
        if (_mascaraPendente is { } m)
        {
            if (m.Pontos.Count > 3) m.Pontos.RemoveAt(m.Pontos.Count - 1);
            if (m.Pontos.Count < 3)
            {
                _doc.Mascaras.Remove(m);
                Status = "A máscara precisa de 3 cantos.";
            }
            else Status = string.Create(CultureInfo.InvariantCulture, $"✔ Máscara de {m.Pontos.Count} cantos a {m.Distancia:0.##} m.");
            _mascaraPendente = null;
            AtualizarListas();
            MascaraIndex = Mascaras.Count - 1;
        }
        Atualizar();
    }

    /// <summary>Joga fora o desenho em andamento.</summary>
    [RelayCommand]
    public void Cancelar()
    {
        if (_pendente != null) _doc.Formas.Remove(_pendente);
        if (_mascaraPendente != null) _doc.Mascaras.Remove(_mascaraPendente);
        _pendente = null;
        _mascaraPendente = null;
        Atualizar();
    }

    partial void OnFerramentaChanged(int value)
    {
        Cancelar();
        Status = value switch
        {
            FerrCamera => "🎥 Arraste para girar e inclinar; Shift + arrastar anda; a roda sobe e desce. Case a grade com o chão da imagem.",
            FerrRetangulo => "▭ Arraste no chão (ou dois cliques) para a caixa; a altura vem do campo Altura.",
            FerrCirculo => "◯ Clique no centro e arraste até o raio (ou dois cliques).",
            FerrFaixa => "〰 Clique em cada ponto da faixa; o botão direito termina.",
            FerrMascara => "✂ Clique nos cantos em volta do que fica na frente; o botão direito fecha. A distância é a do campo.",
            _ => "🧍 Clique e arraste no chão: o boneco de 1,7 m some atrás do que está na frente.",
        };
    }

    // ------------------------------------------------------------------ salvar

    [RelayCommand]
    private async Task Salvar()
    {
        Concluir();
        _doc.Nome = (Nome ?? "").Trim().ToUpperInvariant();
        if (!Ps2FundoCena.NomeValido(_doc.Nome))
        {
            Status = $"✖ O nome \"{_doc.Nome}\" não vale no disco (de 1 a 8 letras, números ou _).";
            return;
        }
        if (Ocupado) return;
        Ocupado = true;
        Status = "💾 Gravando o fundo (o .FND, a prévia e o Lua)...";
        try
        {
            Ps2FundoCenaResultado r = await Ps2FundoCena.GerarAsync(Pasta, _doc, RepoRoot, Executor, l => Avalonia.Threading.Dispatcher.UIThread.Post(() => Status = l));
            Relatorio = r.Relatorio;
            Status = $"✔ {Path.GetRelativePath(Pasta, r.Fnd)} ({r.Bytes / 1024} KB), {Path.GetRelativePath(Pasta, r.Json)} e {Path.GetRelativePath(Pasta, r.Lua)} gravados.";
            string nome = _doc.Nome;
            LerFundos();
            FundoEscolhido = nome;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            Status = "✖ " + e.Message;
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>A prévia gravada em PNG (para o teste e para mandar ao usuário).</summary>
    public void GravarPrevia(string arquivo) => Previa?.GravarPng(arquivo);
}
