using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Scripting;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>Um valor do nó escolhido, como a tela mostra (caixa de texto ou lista de escolhas).</summary>
public sealed partial class CampoNoViewModel : ObservableObject
{
    private readonly Action<string> _mudou;

    public CampoNoViewModel(ValorNo v, string valor, Action<string> mudou)
    {
        Chave = v.Chave;
        Rotulo = v.Rotulo + (v.Tipo == TipoValor.Inteiro ? $" ({v.Min} a {v.Max})" : "");
        Opcoes = v.Opcoes;
        VariasLinhas = v.Tipo == TipoValor.Bruto;
        _valor = valor;
        _mudou = mudou;
    }

    public string Chave { get; }
    public string Rotulo { get; }
    public IReadOnlyList<string>? Opcoes { get; }
    public bool EhEscolha => Opcoes != null;
    public bool EhTexto => Opcoes == null;

    /// <summary>O texto livre (DT-210): a caixa aceita várias linhas.</summary>
    public bool VariasLinhas { get; }

    [ObservableProperty] private string _valor;

    partial void OnValorChanged(string value) => _mudou(value ?? "");
}

/// <summary>Os caminhos e as ligações do editor de nós com o resto da janela (o editor de texto de cada linguagem).</summary>
public sealed class NosAcoes
{
    /// <summary>O arquivo do grafo (ex.: projeto/eventos.nos.json).</summary>
    public required Func<string> CaminhoGrafo { get; init; }

    /// <summary>O texto que está no editor de texto agora (null = ler do disco).</summary>
    public Func<string?>? TextoAtual { get; init; }

    /// <summary>Depois de gravar: o editor de texto da linguagem recarrega.</summary>
    public Action<string>? TextoGravado { get; init; }

    /// <summary>A conferência do Lua do PS2 no Lua do PC (null = só o compilador do PS1).</summary>
    public Func<string, Task<(bool Ok, string Linha)>>? ConferirLua { get; init; }

    /// <summary>Na IA do PS1: o nome do personagem.</summary>
    public string Personagem { get; init; } = "";
}

/// <summary>
/// O editor de scripts visuais por nós (item 52c, 2.3): o grafo aberto, a paleta dos nós do alvo, os valores do nó
/// escolhido, o texto gerado (a prévia, sempre atualizada) e o "Gerar e gravar", que confere no compilador da engine
/// (PS1) ou no validar.lua (PS2) antes de gravar. Se o texto do arquivo foi mudado à mão depois da última geração, o
/// editor avisa e só substitui com a caixa "substituir" marcada, ou lê o texto de volta para os nós ("📥 Ler o texto para
/// os nós", DT-210: o que nenhum nó escreve vira um nó de texto livre).
/// </summary>
public sealed partial class NosViewModel : ObservableObject
{
    private readonly NosAcoes _acoes;

    public NosViewModel(AlvoGrafo alvo, NosAcoes acoes)
    {
        Alvo = alvo;
        _acoes = acoes;
        foreach (TipoNo t in CatalogoNos.Tipos(alvo)) Tipos.Add(t);
        TipoEscolhido = Tipos.FirstOrDefault();
        Abrir();
    }

    public AlvoGrafo Alvo { get; }
    public GrafoScript Grafo { get; private set; } = new();
    public ObservableCollection<TipoNo> Tipos { get; } = [];
    public ObservableCollection<CampoNoViewModel> Campos { get; } = [];

    /// <summary>O grafo mudou (o controle redesenha).</summary>
    public event Action? GrafoMudou;

    [ObservableProperty] private TipoNo? _tipoEscolhido;
    [ObservableProperty] private string? _selecionadoId;
    [ObservableProperty] private string _texto = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _aviso = "";
    [ObservableProperty] private bool _sobrescrever;
    [ObservableProperty] private bool _podeLer;
    [ObservableProperty] private string _tituloNo = "Nenhum nó escolhido";

    public string ArquivoTexto => GrafoScript.ArquivoDoTexto(_acoes.CaminhoGrafo(), Alvo);

    /// <summary>Lê o grafo do disco (ou começa um vazio) e confere se o texto foi mudado à mão.</summary>
    public void Abrir()
    {
        string p = _acoes.CaminhoGrafo();
        try
        {
            Grafo = File.Exists(p) ? GrafoScript.Ler(p) : new GrafoScript { Alvo = Alvo, Nome = _acoes.Personagem };
            if (Grafo.Alvo != Alvo) throw new InvalidDataException($"o grafo é de outro alvo ({Grafo.Alvo})");
            Status = File.Exists(p) ? $"Grafo aberto: {Path.GetFileName(p)} ({Grafo.Nos.Count} nós)." : $"Grafo novo (será gravado em {Path.GetFileName(p)}).";
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            Grafo = new GrafoScript { Alvo = Alvo, Nome = _acoes.Personagem };
            Status = "✖ Não li o grafo: " + e.Message;
        }
        if (Alvo == AlvoGrafo.Ps1Ia && _acoes.Personagem.Length > 0) Grafo.Nome = _acoes.Personagem;
        SelecionadoId = null;
        Atualizar();
    }

    private string? TextoDoArquivo()
    {
        string? t = _acoes.TextoAtual?.Invoke();
        if (t != null) return t;
        return File.Exists(ArquivoTexto) ? File.ReadAllText(ArquivoTexto) : null;
    }

    /// <summary>Refaz a prévia do texto e o aviso de texto mudado à mão; avisa o controle.</summary>
    public void Atualizar()
    {
        TextoGerado r = Grafo.Gerar();
        Texto = r.Ok ? r.Texto : "-- o grafo ainda não vira texto:\n" + string.Join("\n", r.Erros.Select(e => "-- " + e));
        string? noArquivo = TextoDoArquivo();
        bool mudado = Grafo.MudadoAMao(noArquivo);
        // o texto pode voltar para os nós quando foi mudado à mão ou quando existe um texto e o grafo ainda não
        PodeLer = noArquivo != null && (mudado || (Grafo.TextoHash.Length == 0 && Grafo.Nos.Count == 0 && noArquivo.Trim().Length > 0));
        Aviso = mudado
            ? $"⚠ O {Path.GetFileName(ArquivoTexto)} foi mudado à mão depois da última geração. Use \"📥 Ler o texto para os nós\" para trazer as mudanças para o grafo, ou marque \"substituir\" para gerar por cima."
            : PodeLer ? $"ℹ O {Path.GetFileName(ArquivoTexto)} já existe e ainda não tem grafo: \"📥 Ler o texto para os nós\" monta o grafo com ele."
            : r.Avisos.Count > 0 ? "ℹ " + string.Join(" · ", r.Avisos) : "";
        GrafoMudou?.Invoke();
    }

    partial void OnSelecionadoIdChanged(string? value)
    {
        Campos.Clear();
        NoGrafo? n = value == null ? null : Grafo.No(value);
        TipoNo? t = n == null ? null : CatalogoNos.Tipo(Alvo, n.Tipo);
        TituloNo = t == null ? "Nenhum nó escolhido" : $"{n!.Id}: {t.Rotulo}";
        if (n == null || t == null) return;
        foreach (ValorNo v in t.Valores)
        {
            string chave = v.Chave;
            Campos.Add(new CampoNoViewModel(v, n.Valores.TryGetValue(chave, out string? s) ? s : v.Padrao, novo =>
            {
                n.Valores[chave] = novo;
                Atualizar();
            }));
        }
    }

    /// <summary>Põe um nó do tipo escolhido (perto do nó escolhido, ou no canto) e escolhe ele.</summary>
    [RelayCommand]
    public void Adicionar()
    {
        if (TipoEscolhido == null) return;
        NoGrafo? perto = SelecionadoId == null ? null : Grafo.No(SelecionadoId);
        double x = perto != null ? perto.X + 220 : 30, y = perto != null ? perto.Y : 30 + 70 * Grafo.Nos.Count(n => n.X < 200);
        NoGrafo novo = Grafo.Adicionar(TipoEscolhido.Id, x, y);
        // o nó escolhido continua a corrente: a ação ou condição nova entra na saída "seguinte" dele, se estiver livre
        if (perto != null && !Grafo.Ligacoes.Any(l => l.De == perto.Id && l.Saida == GrafoScript.Seguinte)) Grafo.Ligar(perto.Id, GrafoScript.Seguinte, novo.Id);
        SelecionadoId = novo.Id;
        Atualizar();
    }

    [RelayCommand]
    public void Apagar()
    {
        if (SelecionadoId == null) return;
        Grafo.Apagar(SelecionadoId);
        SelecionadoId = null;
        Atualizar();
    }

    /// <summary>Liga a saída de um nó a outro (o controle chama ao soltar o arrasto); false se a ligação não vale.</summary>
    public bool Ligar(string de, string saida, string para)
    {
        bool ok = Grafo.Ligar(de, saida, para);
        Status = ok ? $"Ligado: {de} ({saida}) → {para}." : "✖ Essa ligação não vale (o evento não recebe ligação, a saída não existe ou fecharia um laço).";
        Atualizar();
        return ok;
    }

    public void Desligar(string de, string saida)
    {
        Grafo.Desligar(de, saida);
        Atualizar();
    }

    /// <summary>O nó foi arrastado para outro lugar (não muda o texto).</summary>
    public void Mover(string id, double x, double y)
    {
        if (Grafo.No(id) is { } n)
        {
            n.X = Math.Round(x);
            n.Y = Math.Round(y);
            GrafoMudou?.Invoke();
        }
    }

    /// <summary>
    /// Lê o texto (o do arquivo ou o do editor de texto) de volta para os nós (DT-210) e grava o grafo no lugar do antigo:
    /// o que um nó escreve igual vira o nó; o resto vira "texto livre", que volta igual ao gerar. O texto não muda.
    /// </summary>
    [RelayCommand]
    public void LerTexto()
    {
        string? texto = TextoDoArquivo();
        if (texto == null)
        {
            Status = $"✖ Não há {Path.GetFileName(ArquivoTexto)} para ler.";
            return;
        }
        LeituraTexto r;
        try
        {
            r = ArquivoNos.LerEGravar(Alvo, texto, _acoes.CaminhoGrafo(), _acoes.Personagem);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = "✖ " + e.Message;
            return;
        }
        if (!r.Ok)
        {
            Status = "✖ Não li o texto para os nós: " + string.Join(" · ", r.Erros.Take(4));
            return;
        }
        Grafo = r.Grafo;
        SelecionadoId = null;
        Sobrescrever = false;
        Status = $"✔ {Path.GetFileName(ArquivoTexto)} lido para os nós: {r.Nos} nós, {r.Livres} de texto livre (o que nenhum nó escreve). " +
                 (r.Exato ? "Gerar de novo dá o mesmo texto." : "Gerar de novo dá as mesmas linhas, com o recuo e as linhas em branco do editor.");
        Atualizar();
    }

    /// <summary>Gera o texto, confere (o compilador do PS1 ou o Lua do PC no PS2) e grava o texto e o grafo.</summary>
    [RelayCommand]
    public async Task Gerar()
    {
        TextoGerado r = Grafo.Gerar();
        if (!r.Ok)
        {
            Status = "✖ " + string.Join(" · ", r.Erros.Take(4));
            return;
        }
        if (Grafo.MudadoAMao(TextoDoArquivo()) && !Sobrescrever)
        {
            Status = $"✖ O {Path.GetFileName(ArquivoTexto)} foi mudado à mão: marque \"substituir o texto mudado à mão\" para gerar por cima.";
            return;
        }
        if (Alvo == AlvoGrafo.Ps2Lua && _acoes.ConferirLua != null)
        {
            (bool ok, string linha) = await _acoes.ConferirLua(r.Texto);
            if (!ok)
            {
                Status = "✖ Conferência no Lua do PC: " + linha;
                return;
            }
        }
        try
        {
            r = ArquivoNos.GerarEGravar(Grafo, _acoes.CaminhoGrafo());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = "✖ " + e.Message;
            return;
        }
        if (!r.Ok)
        {
            Status = "✖ " + string.Join(" · ", r.Erros.Take(4));
            return;
        }
        Sobrescrever = false;
        _acoes.TextoGravado?.Invoke(r.Texto);
        Status = $"✔ {Path.GetFileName(ArquivoTexto)} gerado e conferido ({r.Texto.Split('\n').Length - 1} linhas); o grafo ficou em {Path.GetFileName(_acoes.CaminhoGrafo())}.";
        Atualizar();
    }
}
