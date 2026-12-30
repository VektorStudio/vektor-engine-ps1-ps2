using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// A lógica sem código da 🏠 Cena do PS2 (07/11/2026, o que o painel "Ação do objeto" faz no PS1): os itens no chão, que
/// o jogador pega com um botão, e os gatilhos de área (mensagem, som, marca, vídeo, troca de sala). Vão para o cena.json
/// e viram o Lua do <see cref="Ps2Cena.LuaQuadroDaCena"/>. As portas com chave ficam nos campos da porta.
/// </summary>
public sealed partial class Ps2CenaViewModel
{
    public ObservableCollection<string> Itens { get; } = [];
    public ObservableCollection<string> Gatilhos { get; } = [];
    public static IReadOnlyList<string> AcoesGatilho => Ps2Cena.AcoesGatilho;
    public static IReadOnlyList<string> BotoesItem => Ps2Cena.BotoesItem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemItemEscolhido))]
    private int _itemIndex = -1;
    [ObservableProperty] private string _itemModelo = "";
    [ObservableProperty] private double _itemX, _itemY, _itemZ, _itemNumero = 1, _itemQuantidade = 1, _itemMarca, _itemRaio = 1.2;
    [ObservableProperty] private string _itemBotao = "x";
    [ObservableProperty] private string _itemMensagem = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemGatilhoEscolhido))]
    private int _gatIndex = -1;
    [ObservableProperty] private string _gatAcao = "mensagem";
    [ObservableProperty] private string _gatValor = "";
    [ObservableProperty] private double _gatX, _gatY, _gatZ, _gatL = 2, _gatA = 2, _gatP = 2, _gatMarca, _gatRequer;
    [ObservableProperty] private double _gatChegadaX, _gatChegadaY, _gatChegadaZ;
    /// <summary>M7 (o porte do PS1, 08/11/2026): o botão do gatilho ("" = ao entrar), a palavra do aviso e o cadeado
    /// (as chaves em texto, "5, 6", se gasta e a legenda de abrir).</summary>
    [ObservableProperty] private string _gatBotao = "";
    [ObservableProperty] private string _gatAviso = "";
    [ObservableProperty] private string _gatChaves = "";
    [ObservableProperty] private bool _gatGastaChaves;
    [ObservableProperty] private string _gatAbriu = "";

    /// <summary>Os botões do gatilho: vazio (ao entrar na área) ou um dos botões de pegar.</summary>
    public static IReadOnlyList<string> BotoesGatilho { get; } = ["", .. Ps2Cena.BotoesItem];

    /// <summary>A chave da porta escolhida (o número do item; 0 = sem chave) e as mensagens dela.</summary>
    [ObservableProperty] private double _portaChave;
    [ObservableProperty] private bool _portaGastaChave;
    [ObservableProperty] private string _portaMsgTrancada = "";
    [ObservableProperty] private string _portaMsgAbriu = "";
    /// <summary>M7: a folha da porta (o objeto que gira na troca; vazio = sem), o lugar e o giro dela, a dobradiça na ponta
    /// do fim do lado comprido (senão na do começo) e se abre para o outro lado.</summary>
    [ObservableProperty] private string _portaFolha = "";
    [ObservableProperty] private double _portaFolhaX, _portaFolhaY, _portaFolhaZ, _portaFolhaGiroGraus, _portaFolhaEscala = 1;
    [ObservableProperty] private bool _portaDobradicaNoFim, _portaAbreAoContrario;

    /// <summary>As chaves do cadeado lidas do texto ("5, 6" ou "5 6"); o que não é número fica de fora.</summary>
    public static List<int> ChavesDoTexto(string? texto) =>
        [.. (texto ?? "").Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries)
            .Select(t => int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int k) ? k : 0).Where(k => k != 0)];

    public bool TemItemEscolhido => ItemIndex >= 0;
    public bool TemGatilhoEscolhido => GatIndex >= 0;

    /// <summary>A próxima marca livre do projeto (a partir de 1000, para não bater com as que o script costuma usar).</summary>
    public int ProximaMarca()
    {
        int maior = 999;
        foreach (SalaCena s in _salas)
        {
            foreach (ItemCena i in s.Itens) maior = Math.Max(maior, i.Marca);
            foreach (GatilhoCena g in s.Gatilhos) maior = Math.Max(maior, g.Marca);
            foreach (PortaCena p in s.Portas) maior = Math.Max(maior, p.Marca);
        }
        return Math.Min(32767, maior + 1);
    }

    private static string RotuloItem(ItemCena i) =>
        string.Create(CultureInfo.InvariantCulture, $"🔑 item {i.Item} x{i.Quantidade}{(i.Modelo.Length > 0 ? " (" + i.Modelo + ")" : "")} em ({i.X:0.#}, {i.Z:0.#}), botão {i.Botao}, marca {i.Marca}");

    private static string RotuloGatilho(GatilhoCena g) =>
        string.Create(CultureInfo.InvariantCulture, $"⚡ {g.Acao} \"{g.Valor}\" em ({g.X:0.#}, {g.Z:0.#}){(g.Botao.Length > 0 ? $", no {g.Botao}" : "")}{(g.Marca > 0 ? ", uma vez" : "")}{(g.Requer > 0 ? $", com o item {g.Requer}" : "")}{(g.Acao == "cadeado" ? $", chaves {string.Join(" ", g.Chaves)}" : "")}");

    private void AtualizarLogica()
    {
        Itens.Clear();
        foreach (ItemCena i in Atual?.Itens ?? []) Itens.Add(RotuloItem(i));
        ItemIndex = Itens.Count > 0 ? 0 : -1;
        Gatilhos.Clear();
        foreach (GatilhoCena g in Atual?.Gatilhos ?? []) Gatilhos.Add(RotuloGatilho(g));
        GatIndex = Gatilhos.Count > 0 ? 0 : -1;
    }

    /// <summary>As marcas dos itens (uma esfera pequena com o raio de pegar) e as caixas dos gatilhos, nos eixos do Studio.</summary>
    public IEnumerable<(Vector3 Min, Vector3 Max, string Rotulo)> CaixasLogica()
    {
        foreach (ItemCena i in Atual?.Itens ?? [])
        {
            var c = new Vector3(i.X, -i.Y, i.Z);
            yield return (c - new Vector3(i.Raio, 0.1f, i.Raio), c + new Vector3(i.Raio, 0.1f, i.Raio), $"🔑 item {i.Item}");
        }
        foreach (GatilhoCena g in Atual?.Gatilhos ?? [])
            yield return (new Vector3(g.X - g.L / 2, -(g.Y + g.A), g.Z - g.P / 2), new Vector3(g.X + g.L / 2, -g.Y, g.Z + g.P / 2), "⚡ " + g.Acao);
    }

    partial void OnItemIndexChanged(int value)
    {
        if (_trocandoRotulo) return;
        ItemCena? i = Atual is { } s && value >= 0 && value < s.Itens.Count ? s.Itens[value] : null;
        _carregandoPorta = true;
        ItemModelo = i?.Modelo ?? "";
        ItemX = i?.X ?? 0;
        ItemY = i?.Y ?? 0;
        ItemZ = i?.Z ?? 0;
        ItemNumero = i?.Item ?? 1;
        ItemQuantidade = i?.Quantidade ?? 1;
        ItemMarca = i?.Marca ?? 0;
        ItemRaio = i?.Raio ?? 1.2;
        ItemBotao = i?.Botao ?? "x";
        ItemMensagem = i?.Mensagem ?? "";
        _carregandoPorta = false;
    }

    private void GuardarItem()
    {
        if (_carregandoPorta || _trocandoRotulo || Atual is not { } s || ItemIndex < 0 || ItemIndex >= s.Itens.Count) return;
        ItemCena i = s.Itens[ItemIndex];
        i.Modelo = (ItemModelo ?? "").Trim();
        i.X = (float)ItemX;
        i.Y = (float)ItemY;
        i.Z = (float)ItemZ;
        i.Item = (int)ItemNumero;
        i.Quantidade = (int)ItemQuantidade;
        i.Marca = (int)ItemMarca;
        i.Raio = (float)ItemRaio;
        i.Botao = ItemBotao ?? "x";
        i.Mensagem = ItemMensagem ?? "";
        TrocarRotulo(Itens, ItemIndex, RotuloItem(i), n => ItemIndex = n);
        PortasMudaram?.Invoke();
        Validar();
    }

    partial void OnGatIndexChanged(int value)
    {
        if (_trocandoRotulo) return;
        GatilhoCena? g = Atual is { } s && value >= 0 && value < s.Gatilhos.Count ? s.Gatilhos[value] : null;
        _carregandoPorta = true;
        GatAcao = g?.Acao ?? "mensagem";
        GatValor = g?.Valor ?? "";
        GatX = g?.X ?? 0;
        GatY = g?.Y ?? 0;
        GatZ = g?.Z ?? 0;
        GatL = g?.L ?? 2;
        GatA = g?.A ?? 2;
        GatP = g?.P ?? 2;
        GatMarca = g?.Marca ?? 0;
        GatRequer = g?.Requer ?? 0;
        GatChegadaX = g is { Chegada.Length: 4 } ? g.Chegada[0] : 0;
        GatChegadaY = g is { Chegada.Length: 4 } ? g.Chegada[1] : 0;
        GatChegadaZ = g is { Chegada.Length: 4 } ? g.Chegada[2] : 0;
        GatBotao = g?.Botao ?? "";
        GatAviso = g?.Aviso ?? "";
        GatChaves = g is null ? "" : string.Join(", ", g.Chaves);
        GatGastaChaves = g?.GastaChaves ?? false;
        GatAbriu = g?.Abriu ?? "";
        _carregandoPorta = false;
    }

    private void GuardarGatilho()
    {
        if (_carregandoPorta || _trocandoRotulo || Atual is not { } s || GatIndex < 0 || GatIndex >= s.Gatilhos.Count) return;
        GatilhoCena g = s.Gatilhos[GatIndex];
        g.Acao = GatAcao ?? "mensagem";
        g.Valor = GatValor ?? "";
        g.X = (float)GatX;
        g.Y = (float)GatY;
        g.Z = (float)GatZ;
        g.L = (float)GatL;
        g.A = (float)GatA;
        g.P = (float)GatP;
        g.Marca = (int)GatMarca;
        g.Requer = (int)GatRequer;
        float giro = g.Chegada.Length == 4 ? g.Chegada[3] : 0;
        g.Chegada = [(float)GatChegadaX, (float)GatChegadaY, (float)GatChegadaZ, giro];
        g.Botao = GatBotao ?? "";
        g.Aviso = (GatAviso ?? "").Trim();
        g.Chaves = ChavesDoTexto(GatChaves);
        g.GastaChaves = GatGastaChaves;
        g.Abriu = GatAbriu ?? "";
        TrocarRotulo(Gatilhos, GatIndex, RotuloGatilho(g), n => GatIndex = n);
        PortasMudaram?.Invoke();
        Validar();
    }

    /// <summary>Troca o texto da linha da lista sem perder a escolha (trocar o item tira a seleção por um instante).</summary>
    private void TrocarRotulo(ObservableCollection<string> lista, int i, string rotulo, Action<int> escolher)
    {
        if (i >= lista.Count || lista[i] == rotulo) return;
        _trocandoRotulo = true;
        lista[i] = rotulo;
        escolher(i);
        _trocandoRotulo = false;
    }

    /// <summary>Um item novo no meio da sala, com a próxima marca livre e o objeto escolhido na lista (se houver).</summary>
    [RelayCommand]
    public void NovoItem()
    {
        if (Atual is not { } s)
        {
            Status = "Crie ou escolha uma sala antes de pôr o item no chão.";
            return;
        }
        if (s.Itens.Count >= Ps2Cena.ItensPorSala)
        {
            Status = $"✖ A sala já tem {Ps2Cena.ItensPorSala} itens no chão (o limite).";
            return;
        }
        string modelo = ModeloIndex >= 0 && ModeloIndex < Modelos.Count ? Modelos[ModeloIndex] : "";
        int proximoItem = _salas.SelectMany(x => x.Itens).Select(x => x.Item).DefaultIfEmpty(0).Max() + 1;
        s.Itens.Add(new ItemCena { Modelo = modelo, Item = proximoItem, Marca = ProximaMarca() });
        AtualizarLogica();
        ItemIndex = s.Itens.Count - 1;
        PortasMudaram?.Invoke();
        Status = $"🔑 Item {proximoItem} no meio da sala: ajuste a posição. No jogo, o jogador chega perto e aperta o botão; o item vai para o inventário e não volta.";
        Validar();
    }

    [RelayCommand]
    public void ApagarItem()
    {
        if (Atual is not { } s || ItemIndex < 0 || ItemIndex >= s.Itens.Count) return;
        s.Itens.RemoveAt(ItemIndex);
        AtualizarLogica();
        PortasMudaram?.Invoke();
        Validar();
    }

    /// <summary>Um gatilho novo de 2 x 2 x 2 m no meio da sala (uma mensagem que aparece uma vez).</summary>
    [RelayCommand]
    public void NovoGatilho()
    {
        if (Atual is not { } s)
        {
            Status = "Crie ou escolha uma sala antes de pôr o gatilho de área.";
            return;
        }
        if (s.Gatilhos.Count >= Ps2Cena.GatilhosPorSala)
        {
            Status = $"✖ A sala já tem {Ps2Cena.GatilhosPorSala} gatilhos (o limite).";
            return;
        }
        s.Gatilhos.Add(new GatilhoCena { Valor = "Algo se mexeu no escuro.", Marca = ProximaMarca() });
        AtualizarLogica();
        GatIndex = s.Gatilhos.Count - 1;
        PortasMudaram?.Invoke();
        Status = "⚡ Gatilho na sala: ao entrar na caixa, faz a ação. Com marca, só uma vez; com a marca 0, a cada entrada.";
        Validar();
    }

    [RelayCommand]
    public void ApagarGatilho()
    {
        if (Atual is not { } s || GatIndex < 0 || GatIndex >= s.Gatilhos.Count) return;
        s.Gatilhos.RemoveAt(GatIndex);
        AtualizarLogica();
        PortasMudaram?.Invoke();
        Validar();
    }

    /// <summary>Tranca a porta escolhida com uma chave: a próxima marca livre e o último item do chão (ou o 1).</summary>
    [RelayCommand]
    public void TrancarComChave()
    {
        if (Atual is not { } s || PortaIndex < 0 || PortaIndex >= s.Portas.Count)
        {
            Status = "Escolha na lista a porta que a chave vai trancar.";
            return;
        }
        if (PortaMarca <= 0) PortaMarca = ProximaMarca();
        if (PortaChave <= 0) PortaChave = _salas.SelectMany(x => x.Itens).Select(x => x.Item).DefaultIfEmpty(1).Max();
        if (PortaMsgTrancada.Length == 0) PortaMsgTrancada = "Está trancada.";
        if (PortaMsgAbriu.Length == 0) PortaMsgAbriu = "A chave serviu.";
        Status = string.Create(CultureInfo.InvariantCulture, $"🔒 A porta abre com o item {PortaChave} (a marca {PortaMarca}). Ponha o item no chão de alguma sala com 🔑 Novo item.");
    }

    /// <summary>
    /// M7 (o porte do PS1): o objeto escolhido na lista de cima vira a folha da porta escolhida, de pé no meio do chão da
    /// caixa dela. Na troca de sala por essa porta, a folha gira 90 graus em volta da dobradiça enquanto a tela escurece.
    /// </summary>
    [RelayCommand]
    public void PorFolhaNaPorta()
    {
        if (Atual is not { } s || PortaIndex < 0 || PortaIndex >= s.Portas.Count)
        {
            Status = "Escolha na lista a porta que vai ganhar a folha.";
            return;
        }
        if (ModeloIndex < 0 || ModeloIndex >= Modelos.Count)
        {
            Status = "Escolha na lista de objetos o modelo da folha da porta.";
            return;
        }
        PortaCena p = s.Portas[PortaIndex];
        PortaFolha = Modelos[ModeloIndex];
        PortaFolhaX = (p.Min[0] + p.Max[0]) / 2;
        PortaFolhaY = p.Min[1];
        PortaFolhaZ = (p.Min[2] + p.Max[2]) / 2;
        Status = $"🚪 \"{PortaFolha}\" é a folha da porta para \"{p.Destino}\": ajuste o lugar e o giro; ela gira 90 graus em volta da dobradiça na troca de sala.";
    }

    /// <summary>
    /// M7: um cadeado na porta escolhida: um gatilho no meio da caixa dela, com o botão X, a marca da porta (uma nova, que
    /// passa a trancar a porta, se ela não tem) e a chave do último item do chão. Abre com as chaves e destranca a porta.
    /// </summary>
    [RelayCommand]
    public void NovoCadeado()
    {
        if (Atual is not { } s || PortaIndex < 0 || PortaIndex >= s.Portas.Count)
        {
            Status = "Escolha na lista a porta que o cadeado vai trancar.";
            return;
        }
        if (s.Gatilhos.Count >= Ps2Cena.GatilhosPorSala)
        {
            Status = $"✖ A sala já tem {Ps2Cena.GatilhosPorSala} gatilhos (o limite).";
            return;
        }
        PortaCena p = s.Portas[PortaIndex];
        if (PortaMarca <= 0) PortaMarca = ProximaMarca();
        int chave = _salas.SelectMany(x => x.Itens).Select(x => x.Item).DefaultIfEmpty(1).Max();
        s.Gatilhos.Add(new GatilhoCena
        {
            Acao = "cadeado", Botao = "x", Marca = p.Marca, Chaves = [chave], Valor = "Um cadeado. Falta a chave.", Abriu = "O cadeado abriu.",
            X = (p.Min[0] + p.Max[0]) / 2, Y = p.Min[1], Z = (p.Min[2] + p.Max[2]) / 2,
            L = p.Max[0] - p.Min[0] + 1, A = p.Max[1] - p.Min[1], P = p.Max[2] - p.Min[2] + 1,
        });
        AtualizarLogica();
        GatIndex = s.Gatilhos.Count - 1;
        PortasMudaram?.Invoke();
        Status = string.Create(CultureInfo.InvariantCulture, $"🔐 Cadeado na porta para \"{p.Destino}\": abre com o item {chave} no X e liga a marca {p.Marca}, que destranca a porta.");
        Validar();
    }
}
