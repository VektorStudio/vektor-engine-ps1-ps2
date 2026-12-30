using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// A tela inicial do Studio (DT-87), no padrão MVVM: continuar o último projeto, abrir uma pasta ou criar um projeto
/// novo. No "Novo", primeiro a plataforma (os blocos PS1 e PS2, cada um com a sua engine, nunca uma no lugar da outra),
/// depois 2D ou 3D (o 2D fica apagado até a documentação dele chegar) e o nome. Quando um projeto é escolhido,
/// <see cref="Abrir"/> avisa a janela, que abre a tela da plataforma. A regra fica em <see cref="StudioInicio"/>.
/// </summary>
public sealed partial class InicioViewModel : ObservableObject
{
    private readonly string _root;

    /// <summary>A raiz do repositório (o painel do app do celular procura o tools/ps2_captura_android a partir dela).</summary>
    public string Raiz => _root;
    private readonly EngineConfig _config;
    private readonly Action<EngineConfig> _salvar;

    /// <summary>Um projeto foi escolhido (ou criado): a janela abre a tela da plataforma dele.</summary>
    public event Action<ProjetoStudio>? Abrir;

    public ProjetoStudio? Ultimo { get; }
    public bool TemUltimo => Ultimo != null;
    public string UltimoTexto => Ultimo == null ? "Nenhum projeto aberto ainda." : $"{Ultimo.Nome} ({Ultimo.Plataforma}) — {Ultimo.Caminho}";
    public static bool Tem2D => StudioInicio.Tem2D;

    [ObservableProperty] private bool _novoAberto;
    [ObservableProperty] private Plataforma _plataforma = Plataforma.PS1;
    [ObservableProperty] private bool _plataformaEscolhida;
    [ObservableProperty] private string _nome = "MeuJogo";
    [ObservableProperty] private bool _casaFechada;
    [ObservableProperty] private string _mensagem = "";
    [ObservableProperty] private int _desenhoIndex;
    [ObservableProperty] private bool _tela16;
    [ObservableProperty] private bool _menuPs2;
    /// <summary>O tipo de jogo: 2D (item 46; a engine 2D do item 51) ou 3D.</summary>
    [ObservableProperty] private bool _tipo2D;

    /// <summary>Os projetos em desenvolvimento de cada plataforma, em blocos separados (item 46).</summary>
    public List<ProjetoStudio> ProjetosPs1 { get; }
    public List<ProjetoStudio> ProjetosPs2 { get; }
    public bool TemProjetosPs1 => ProjetosPs1.Count > 0;
    public bool TemProjetosPs2 => ProjetosPs2.Count > 0;

    /// <summary>Quem desenha o 3D no PS2 (o "desenho" do ps2projeto.json), com a explicação.</summary>
    public static IReadOnlyList<string> DesenhosPs2 { get; } =
    [
        "VU1 (o padrão: o microprograma próprio, o mais rápido)",
        "EE (tudo pelo processador principal: mais simples, mais lento)",
        "ps2gl (a biblioteca estilo OpenGL, LGPL-2.1: não vai para a ISO)",
    ];

    public bool EhPs1 => Plataforma == Plataforma.PS1;

    partial void OnPlataformaChanged(Plataforma value) => OnPropertyChanged(nameof(EhPs1));

    /// <summary>
    /// O console desta tela: null = os dois (o Ps1Engine.Studio); PS1 ou PS2 = só ele (os executáveis PS1EngineStudio e
    /// PS2EngineStudio, 21/10): o bloco do outro some e o "Novo" já começa no console dele.
    /// </summary>
    public Plataforma? Somente { get; }
    public bool MostraPs1 => Somente != Plataforma.PS2;
    public bool MostraPs2 => Somente != Plataforma.PS1;
    public string Titulo => Somente switch { Plataforma.PS1 => "Vektor Engine - PS1", Plataforma.PS2 => "Vektor Engine - PS2", _ => "Vektor Engine" };

    public InicioViewModel(string root, EngineConfig config, Action<EngineConfig>? salvar = null, Plataforma? somente = null)
    {
        _root = root;
        _config = config;
        _salvar = salvar ?? (c => c.Save());
        Somente = somente;
        Ultimo = StudioInicio.Ultimo(config, root, somente);
        ProjetosPs1 = StudioInicio.Listar(root, Plataforma.PS1);
        ProjetosPs2 = StudioInicio.Listar(root, Plataforma.PS2);
    }

    /// <summary>Abre um projeto em desenvolvimento da lista.</summary>
    [RelayCommand]
    private void AbrirExistente(ProjetoStudio? p)
    {
        if (p != null) Escolher(p);
    }

    partial void OnDesenhoIndexChanged(int value)
    {
        if (value == 2) Tela16 = false; // a tela de 16 bits não vale com o ps2gl
    }

    partial void OnTela16Changed(bool value)
    {
        if (value && DesenhoIndex == 2) DesenhoIndex = 0;
    }

    [RelayCommand]
    private void Continuar()
    {
        if (Ultimo != null) Escolher(Ultimo);
    }

    /// <summary>Abre uma pasta: a plataforma vem do próprio projeto (o ps2projeto.json marca o PS2).</summary>
    public void AbrirPasta(string pasta)
    {
        Plataforma? p = StudioInicio.PlataformaDe(pasta);
        if (p == null)
        {
            Mensagem = $"✖ {pasta} não é um projeto do Studio (falta o Makefile e o src do PS1, ou o ps2projeto.json do PS2).";
            return;
        }
        string abs = Path.GetFullPath(pasta);
        Escolher(new ProjetoStudio(p.Value, abs, Path.GetFileName(abs.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))));
    }

    [RelayCommand]
    private void Novo()
    {
        NovoAberto = true;
        PlataformaEscolhida = false;
        Mensagem = "";
        if (Somente is { } so) EscolherPlataforma(so.ToString()); // (o executável de um console só: já nele)
    }

    [RelayCommand]
    private void EscolherPlataforma(string? qual)
    {
        Plataforma = string.Equals(qual, "PS2", StringComparison.OrdinalIgnoreCase) ? Plataforma.PS2 : Plataforma.PS1;
        PlataformaEscolhida = true;
        Nome = Plataforma == Plataforma.PS2 ? "MeuJogoPS2Novo" : "MeuJogoNovo";
    }

    /// <summary>Cria o projeto (3D ou 2D) da plataforma escolhida e abre.</summary>
    [RelayCommand]
    private void Criar()
    {
        try
        {
            OpcoesPs2 ps2 = new(Ps2Projeto.Desenhos[Math.Clamp(DesenhoIndex, 0, Ps2Projeto.Desenhos.Length - 1)], Tela16 ? "16" : "32", MenuPs2);
            ProjetoStudio p = StudioInicio.Criar(_root, Plataforma, Nome.Trim(), Plataforma == Plataforma.PS1 && CasaFechada && !Tipo2D, Plataforma == Plataforma.PS2 ? ps2 : null, Tipo2D);
            Escolher(p);
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Mensagem = "✖ " + e.Message;
        }
    }

    private void Escolher(ProjetoStudio p)
    {
        StudioInicio.Lembrar(_config, p);
        try
        {
            _salvar(_config);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Mensagem = $"⚠ não deu para lembrar o projeto ({e.Message}).";
        }
        Abrir?.Invoke(p);
    }
}
