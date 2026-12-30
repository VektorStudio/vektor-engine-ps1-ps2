using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Capas;
using Ps1Engine.Core.Producao;
using SkiaSharp;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// O editor de capa e de manual (itens 40a e 40b), para o PS1 e o PS2: o modelo (as medidas da caixa), as páginas, os
/// elementos (texto, imagem e retângulo, em milímetros), a prévia com as guias das áreas, a arte pela IA de imagem do
/// Studio e a exportação em PNG (300 dpi) e PDF. O documento fica em <c>capas/&lt;nome&gt;.capa.json</c> do projeto,
/// com as imagens na mesma pasta.
/// </summary>
public sealed partial class CapaViewModel : ObservableObject
{
    private readonly Func<IaOrquestrador?>? _ia;
    private readonly Action<Action> _ui;
    private CapaDocumento _doc = new();
    private bool _carregando;

    public string Pasta { get; }
    public string PastaCapas => Path.Combine(Pasta, "capas");

    public static IReadOnlyList<string> Modelos { get; } = [.. CapaModelo.Todos.Select(m => m.Nome)];
    public static IReadOnlyList<string> Alinhamentos { get; } = ["esquerda", "centro", "direita"];
    public static IReadOnlyList<string> Regioes { get; } = CapaComandos.Regioes;

    /// <summary>As áreas reservadas do modelo aberto (o logo do console e o selo: 48a).</summary>
    public ObservableCollection<string> Reservadas { get; } = [];
    [ObservableProperty] private int _reservadaIndex;
    [ObservableProperty] private int _regiaoIndex;

    public ObservableCollection<string> Documentos { get; } = [];
    public ObservableCollection<string> Elementos { get; } = [];

    [ObservableProperty] private string _nome = "capa";
    [ObservableProperty] private int _modeloIndex;
    [ObservableProperty] private int _paginaIndex;
    [ObservableProperty] private string _paginaTexto = "página 1 de 1";
    [ObservableProperty] private string _fundo = "#101018";
    [ObservableProperty] private int _elementoIndex = -1;
    [ObservableProperty] private string _tipo = "";
    [ObservableProperty] private double _x;
    [ObservableProperty] private double _y;
    [ObservableProperty] private double _l;
    [ObservableProperty] private double _a;
    [ObservableProperty] private string _texto = "";
    [ObservableProperty] private double _fonte = 12;
    [ObservableProperty] private string _cor = "#FFFFFF";
    [ObservableProperty] private bool _negrito;
    [ObservableProperty] private int _alinharIndex;
    [ObservableProperty] private string _arquivoImagem = "";
    [ObservableProperty] private string _prompt = "capa de videogame, arte dramática, sem texto";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _ocupado;
    [ObservableProperty] private Avalonia.Media.Imaging.Bitmap? _previa;

    public CapaViewModel(string pasta, Func<IaOrquestrador?>? ia = null, Action<Action>? ui = null)
    {
        Pasta = Path.GetFullPath(pasta);
        _ia = ia;
        _ui = ui ?? (a => a());
        AtualizarDocumentos();
        Abrir(Documentos.Count > 0 ? Documentos[0] : "capa");
    }

    private string ArquivoDe(string nome) => Path.Combine(PastaCapas, nome + CapaDocumento.Extensao);

    public CapaDocumento Documento => _doc;

    public void AtualizarDocumentos()
    {
        Documentos.Clear();
        if (!Directory.Exists(PastaCapas)) return;
        foreach (string f in Directory.GetFiles(PastaCapas, "*" + CapaDocumento.Extensao).Order(StringComparer.Ordinal))
            Documentos.Add(Path.GetFileName(f)[..^CapaDocumento.Extensao.Length]);
    }

    /// <summary>Abre o documento pelo nome (sem ele, um novo com o modelo do console do projeto).</summary>
    public void Abrir(string nome)
    {
        Nome = string.IsNullOrWhiteSpace(nome) ? "capa" : nome.Trim();
        string arq = ArquivoDe(Nome);
        _doc = File.Exists(arq) ? CapaDocumento.Ler(arq) : new CapaDocumento { Modelo = File.Exists(Path.Combine(Pasta, "ps2projeto.json")) ? "ps2-capa" : "ps1-frente" };
        _carregando = true;
        ModeloIndex = Math.Max(0, CapaModelo.Todos.ToList().FindIndex(m => m.Id == _doc.Modelo));
        PaginaIndex = 0;
        _carregando = false;
        CarregarPagina();
    }

    private CapaPagina Pagina => _doc.Paginas[Math.Clamp(PaginaIndex, 0, _doc.Paginas.Count - 1)];

    private CapaElemento? Atual => ElementoIndex >= 0 && ElementoIndex < Pagina.Elementos.Count ? Pagina.Elementos[ElementoIndex] : null;

    private static string Rotulo(CapaElemento e) => e.Tipo switch
    {
        "imagem" => $"🖼 {e.Arquivo}",
        "retangulo" => $"▭ {e.Cor}",
        _ => $"T {(e.Texto.Length > 30 ? e.Texto[..30] + "…" : e.Texto)}",
    };

    private void CarregarPagina()
    {
        _carregando = true;
        if (!Reservadas.SequenceEqual(CapaComandos.Reservadas(_doc.ModeloAtual).Select(a => a.Nome))) AtualizarReservadas();
        PaginaTexto = $"página {PaginaIndex + 1} de {_doc.Paginas.Count}";
        Fundo = Pagina.Fundo;
        Elementos.Clear();
        foreach (CapaElemento e in Pagina.Elementos) Elementos.Add(Rotulo(e));
        ElementoIndex = Elementos.Count > 0 ? 0 : -1;
        _carregando = false;
        CarregarElemento();
        Redesenhar();
    }

    private void CarregarElemento()
    {
        _carregando = true;
        CapaElemento? e = Atual;
        Tipo = e?.Tipo ?? "";
        X = e?.X ?? 0;
        Y = e?.Y ?? 0;
        L = e?.L ?? 0;
        A = e?.A ?? 0;
        Texto = e?.Texto ?? "";
        Fonte = e?.Fonte ?? 12;
        Cor = e?.Cor ?? "#FFFFFF";
        Negrito = e?.Negrito ?? false;
        AlinharIndex = Math.Max(0, Alinhamentos.ToList().IndexOf(e?.Alinhar ?? "esquerda"));
        ArquivoImagem = e?.Arquivo ?? "";
        _carregando = false;
    }

    /// <summary>Os campos da tela voltam para o elemento escolhido e a prévia é refeita.</summary>
    private void Aplicar()
    {
        if (_carregando) return;
        Pagina.Fundo = Fundo;
        if (Atual is { } e)
        {
            e.X = (float)X;
            e.Y = (float)Y;
            e.L = (float)Math.Max(1, L);
            e.A = (float)Math.Max(1, A);
            e.Texto = Texto;
            e.Fonte = (float)Math.Clamp(Fonte, 4, 200);
            e.Cor = Cor;
            e.Negrito = Negrito;
            e.Alinhar = Alinhamentos[Math.Clamp(AlinharIndex, 0, Alinhamentos.Count - 1)];
            int i = ElementoIndex;
            if (i >= 0 && i < Elementos.Count && Elementos[i] != Rotulo(e))
            {
                _carregando = true;
                Elementos[i] = Rotulo(e);
                ElementoIndex = i;
                _carregando = false;
            }
        }
        Redesenhar();
    }

    partial void OnModeloIndexChanged(int value)
    {
        if (_carregando) return;
        _doc.Modelo = CapaModelo.Todos[Math.Clamp(value, 0, CapaModelo.Todos.Count - 1)].Id;
        if (!_doc.ModeloAtual.Paginas && _doc.Paginas.Count > 1) _doc.Paginas.RemoveRange(1, _doc.Paginas.Count - 1);
        PaginaIndex = 0;
        CarregarPagina();
    }

    partial void OnElementoIndexChanged(int value)
    {
        if (!_carregando) CarregarElemento();
    }

    partial void OnXChanged(double value) => Aplicar();
    partial void OnYChanged(double value) => Aplicar();
    partial void OnLChanged(double value) => Aplicar();
    partial void OnAChanged(double value) => Aplicar();
    partial void OnTextoChanged(string value) => Aplicar();
    partial void OnFonteChanged(double value) => Aplicar();
    partial void OnCorChanged(string value) => Aplicar();
    partial void OnNegritoChanged(bool value) => Aplicar();
    partial void OnAlinharIndexChanged(int value) => Aplicar();
    partial void OnFundoChanged(string value) => Aplicar();

    /// <summary>Refaz a prévia (3 pixels por milímetro, com as guias das áreas).</summary>
    public void Redesenhar()
    {
        CapaModelo m = _doc.ModeloAtual;
        const float k = 3f;
        using var bmp = new SKBitmap((int)(m.Largura * k), (int)(m.Altura * k));
        using (var c = new SKCanvas(bmp)) _doc.Desenhar(c, PaginaIndex, k, PastaCapas, guias: true);
        using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 90);
        using var ms = new MemoryStream(png.ToArray());
        Previa = new Avalonia.Media.Imaging.Bitmap(ms);
    }

    private void Adicionar(CapaElemento e)
    {
        Pagina.Elementos.Add(e);
        Elementos.Add(Rotulo(e));
        ElementoIndex = Elementos.Count - 1;
        Redesenhar();
    }

    /// <summary>A área principal do modelo (a frente ou a arte) para pôr o elemento novo.</summary>
    private CapaArea AreaPrincipal()
    {
        CapaModelo m = _doc.ModeloAtual;
        return m.Areas.FirstOrDefault(a => a.Nome is "frente" or "arte" or "margem") ?? new CapaArea("página", 0, 0, m.Largura, m.Altura);
    }

    /// <summary>Atualiza a lista das áreas reservadas pelo modelo aberto.</summary>
    public void AtualizarReservadas()
    {
        Reservadas.Clear();
        foreach (CapaArea a in CapaComandos.Reservadas(_doc.ModeloAtual)) Reservadas.Add(a.Nome);
        ReservadaIndex = Reservadas.Count > 0 ? 0 : -1;
    }

    /// <summary>48a: a imagem do usuário (a tarja do console ou o selo que ele tem direito de usar) no tamanho exato da área.</summary>
    public void PreencherReservada(string arquivo)
    {
        IReadOnlyList<CapaArea> r = CapaComandos.Reservadas(_doc.ModeloAtual);
        if (ReservadaIndex < 0 || ReservadaIndex >= r.Count)
        {
            Status = "✖ Este modelo não tem área reservada.";
            return;
        }
        Directory.CreateDirectory(PastaCapas);
        string nome = Path.GetFileName(arquivo);
        string destino = Path.Combine(PastaCapas, nome);
        if (!string.Equals(Path.GetFullPath(arquivo), Path.GetFullPath(destino), StringComparison.OrdinalIgnoreCase)) File.Copy(arquivo, destino, overwrite: true);
        Adicionar(CapaComandos.ImagemNaArea(r[ReservadaIndex], nome));
        Status = $"✔ {nome} na área \"{r[ReservadaIndex].Nome}\".";
    }

    /// <summary>48a: o texto da região (NTSC U/C, NTSC J ou PAL) no pé da tarja do logo.</summary>
    [RelayCommand]
    public void AdicionarRegiao()
    {
        string regiao = RegiaoIndex >= 0 && RegiaoIndex < Regioes.Count ? Regioes[RegiaoIndex] : Regioes[0];
        Adicionar(CapaComandos.TextoRegiao(_doc.ModeloAtual, regiao));
    }

    /// <summary>48b: uma página nova com os comandos do projeto (o controls.json no PS1; os da engine e do ps2projeto.json no PS2).</summary>
    [RelayCommand]
    public void PaginaComandos()
    {
        if (!_doc.ModeloAtual.Paginas)
        {
            Status = "✖ A página de comandos é do manual: escolha um modelo de manual.";
            return;
        }
        List<LinhaComando> linhas = CapaComandos.DoProjeto(Pasta);
        if (linhas.Count == 0)
        {
            Status = "✖ O projeto não tem comandos (o controls.json do PS1 ou o \"comandos\" do ps2projeto.json).";
            return;
        }
        _doc.Paginas.Insert(PaginaIndex + 1, CapaComandos.Pagina(_doc.ModeloAtual, linhas, Pagina.Fundo));
        PaginaIndex++;
        CarregarPagina();
        Status = $"✔ Página de comandos com {linhas.Count} linha(s).";
    }

    [RelayCommand]
    public void AdicionarTexto()
    {
        CapaArea a = AreaPrincipal();
        Adicionar(new CapaElemento { Tipo = "texto", X = a.X + 8, Y = a.Y + 24, L = a.L - 16, A = 30, Texto = "TÍTULO DO JOGO", Fonte = 28, Negrito = true, Alinhar = "centro" });
    }

    [RelayCommand]
    public void AdicionarRetangulo()
    {
        CapaArea a = AreaPrincipal();
        Adicionar(new CapaElemento { Tipo = "retangulo", X = a.X, Y = a.Y + a.A - 30, L = a.L, A = 30, Cor = "#000000" });
    }

    /// <summary>Copia a imagem para a pasta das capas e a põe na área principal.</summary>
    public void AdicionarImagem(string arquivo)
    {
        Directory.CreateDirectory(PastaCapas);
        string nome = Path.GetFileName(arquivo);
        string destino = Path.Combine(PastaCapas, nome);
        if (!string.Equals(Path.GetFullPath(arquivo), Path.GetFullPath(destino), StringComparison.OrdinalIgnoreCase)) File.Copy(arquivo, destino, overwrite: true);
        CapaArea a = AreaPrincipal();
        Adicionar(new CapaElemento { Tipo = "imagem", X = a.X, Y = a.Y, L = a.L, A = a.A, Arquivo = nome });
    }

    [RelayCommand]
    public void ApagarElemento()
    {
        int i = ElementoIndex;
        if (i < 0 || i >= Pagina.Elementos.Count) return;
        Pagina.Elementos.RemoveAt(i);
        CarregarPagina();
        ElementoIndex = Math.Min(i, Elementos.Count - 1);
    }

    /// <summary>Muda a ordem: o de baixo da lista fica por cima no desenho.</summary>
    [RelayCommand]
    public void SubirElemento() => Trocar(ElementoIndex, ElementoIndex + 1);

    [RelayCommand]
    public void DescerElemento() => Trocar(ElementoIndex, ElementoIndex - 1);

    private void Trocar(int i, int j)
    {
        var lista = Pagina.Elementos;
        if (i < 0 || j < 0 || i >= lista.Count || j >= lista.Count) return;
        (lista[i], lista[j]) = (lista[j], lista[i]);
        CarregarPagina();
        ElementoIndex = j;
    }

    [RelayCommand]
    public void PaginaAnterior()
    {
        if (PaginaIndex <= 0) return;
        PaginaIndex--;
        CarregarPagina();
    }

    [RelayCommand]
    public void ProximaPagina()
    {
        if (PaginaIndex >= _doc.Paginas.Count - 1) return;
        PaginaIndex++;
        CarregarPagina();
    }

    [RelayCommand]
    public void NovaPagina()
    {
        if (!_doc.ModeloAtual.Paginas)
        {
            Status = "✖ Só o manual tem várias páginas: escolha um modelo de manual.";
            return;
        }
        _doc.Paginas.Insert(PaginaIndex + 1, new CapaPagina { Fundo = Pagina.Fundo });
        PaginaIndex++;
        CarregarPagina();
    }

    [RelayCommand]
    public void ApagarPagina()
    {
        if (_doc.Paginas.Count <= 1) return;
        _doc.Paginas.RemoveAt(PaginaIndex);
        PaginaIndex = Math.Min(PaginaIndex, _doc.Paginas.Count - 1);
        CarregarPagina();
    }

    [RelayCommand]
    public void Salvar()
    {
        try
        {
            _doc.Gravar(ArquivoDe(Nome));
            AtualizarDocumentos();
            Status = $"✔ {Path.Combine("capas", Nome + CapaDocumento.Extensao)} gravado.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = "✖ Não gravou: " + e.Message;
        }
    }

    /// <summary>O PNG de 300 dpi de cada página (capas/&lt;nome&gt;.png ou &lt;nome&gt;_p1.png...) e o PDF de todas.</summary>
    [RelayCommand]
    public void Exportar()
    {
        try
        {
            Salvar();
            var feitos = new List<string>();
            for (int i = 0; i < _doc.Paginas.Count; i++)
            {
                string nome = _doc.Paginas.Count == 1 ? Nome + ".png" : $"{Nome}_p{i + 1}.png";
                File.WriteAllBytes(Path.Combine(PastaCapas, nome), _doc.Png(i, PastaCapas));
                feitos.Add(nome);
            }
            File.WriteAllBytes(Path.Combine(PastaCapas, Nome + ".pdf"), _doc.Pdf(PastaCapas));
            feitos.Add(Nome + ".pdf");
            Status = $"✔ Exportado em capas/: {string.Join(", ", feitos)} (PNG a {CapaDocumento.DpiPng} dpi; as guias não vão).";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = "✖ Não exportou: " + e.Message;
        }
    }

    /// <summary>A arte pela IA de imagem do Studio (o motor escolhido na Produção IA), posta como imagem na área principal.</summary>
    [RelayCommand]
    public async Task GerarArte()
    {
        if (Ocupado) return;
        IaOrquestrador? orq = _ia?.Invoke();
        if (orq == null)
        {
            Status = "✖ A IA de imagem não está disponível nesta janela.";
            return;
        }
        Ocupado = true;
        Status = "⏳ Gerando a arte pela IA (pode levar alguns segundos)...";
        string nome = $"arte_{DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}.png";
        string saida = Path.Combine(PastaCapas, nome);
        try
        {
            await orq.GerarImagemAsync(Prompt, Environment.TickCount & 0xFFFF, saida);
            _ui(() =>
            {
                AdicionarImagem(saida);
                Status = $"✔ Arte gerada: capas/{nome}.";
            });
        }
        catch (Exception e) when (e is IaException or IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _ui(() => Status = "✖ A IA não gerou a arte: " + e.Message);
        }
        finally
        {
            _ui(() => Ocupado = false);
        }
    }
}
