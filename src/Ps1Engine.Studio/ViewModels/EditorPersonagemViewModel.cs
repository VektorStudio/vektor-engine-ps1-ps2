using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Producao.Editor;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>O que a aba do editor de personagem pede para a janela (os testes trocam por falsos).</summary>
public sealed class EditorPersonagemActions
{
    /// <summary>A pasta do projeto aberto (null = nenhum).</summary>
    public required Func<string?> Projeto { get; init; }

    /// <summary>A janela do PS2 (os destinos são o jogador e os atores do PS2) ou a do PS1 (o personagem de peças rígidas).</summary>
    public required bool Ps2 { get; init; }

    /// <summary>A conversa com as IAs locais (o Qwen e o FLUX/SD; nos testes, o executor falso).</summary>
    public required Func<ConversaEditor> Conversa { get; init; }

    public Action<string>? AbrirPasta { get; init; }

    /// <summary>PA1: leva para a aba 📦 Modelos (o arquivo sem esqueleto entra lá como objeto parado).</summary>
    public Action? IrParaModelos { get; init; }
}

/// <summary>Uma linha da lista de peças presas.</summary>
public sealed record PecaItem(string Nome, string Encaixe, int Triangulos)
{
    public override string ToString() => $"{Nome} ({Encaixe}, {Triangulos} triângulos)";
}

/// <summary>
/// A aba 🧍 Editor de personagem (item 53, MVVM): abre um personagem (um pronto do Studio ou um personagem por IA),
/// mostra o esqueleto de edição, as regiões e os encaixes; tocar numa parte a escolhe; a conversa muda só a malha (a
/// lista de operações do Qwen, conferida e mostrada antes de aplicar) ou só a textura da parte (o FLUX/SD com a máscara);
/// prende objetos nos encaixes; a aparência (cabelo, barba, sobrancelhas, rosto, idade, cores por faixa); expressões,
/// variações de NPC e a biblioteca de partes; o histórico com desfazer e o antes/depois; e grava para o console da
/// janela (o PS2: o jogador ou um ator; o PS1: as peças rígidas em characters/). A regra é o Core
/// (<c>Ps1Engine.Core.Producao.Editor</c>).
/// </summary>
public sealed partial class EditorPersonagemViewModel : ObservableObject
{
    private readonly EditorPersonagemActions _a;
    private Historico? _h;
    private List<OperacaoMalha>? _opsPendentes;
    private RepinturaResultado? _repinturaPendente;
    private string? _pastaAtual;

    public ObservableCollection<string> Personagens { get; } = [];
    public ObservableCollection<string> Alvos { get; } = [];
    public ObservableCollection<string> OpsPropostas { get; } = [];
    public ObservableCollection<string> Encaixes { get; } = [];
    public ObservableCollection<string> Objetos { get; } = [];
    public ObservableCollection<PecaItem> Pecas { get; } = [];
    public ObservableCollection<string> Passos { get; } = [];
    public ObservableCollection<string> Destinos { get; } = [];
    public ObservableCollection<string> PecasBiblioteca { get; } = [];

    public IReadOnlyList<string> EstilosCabelo { get; } = Aparencia.EstilosCabelo;
    public IReadOnlyList<string> EstilosBarba { get; } = Aparencia.EstilosBarba;
    public IReadOnlyList<string> EstilosSobrancelha { get; } = Aparencia.Sobrancelhas;
    public IReadOnlyList<string> ControlesRosto { get; } = [.. Aparencia.ControlesRosto.Keys];
    public IReadOnlyList<string> ExpressoesProntas { get; } = [.. Expressoes.Prontas.Keys];
    public IReadOnlyList<string> Faixas { get; } = ["Pele", "Olhos", "Cabelo", "Roupa1", "Roupa2"];

    [ObservableProperty] private int _personagemIndex = -1;
    [ObservableProperty] private int _alvoIndex = -1;
    [ObservableProperty] private string _pedido = "";
    [ObservableProperty] private string _status = "Abra um personagem (um pronto do Studio ou um personagem por IA).";
    [ObservableProperty] private string _resumo = "";
    [ObservableProperty] private string _orcamento = "";
    [ObservableProperty] private bool _ocupado;
    [ObservableProperty] private bool _temProposta;
    [ObservableProperty] private bool _mostrarAntes;
    [ObservableProperty] private SceneDocument _previa = new();
    [ObservableProperty] private List<(Vector3 Pos, string Nome)> _marcasEncaixe = [];
    [ObservableProperty] private int _encaixeIndex = -1;
    [ObservableProperty] private int _objetoIndex = -1;
    [ObservableProperty] private int _cabeloIndex = 2;
    [ObservableProperty] private double _comprimento = 0.15;
    [ObservableProperty] private double _volume = 1;
    [ObservableProperty] private string _corCabelo = "38210F";
    [ObservableProperty] private int _barbaIndex;
    [ObservableProperty] private int _sobrancelhaIndex = 2;
    [ObservableProperty] private int _rostoIndex;
    [ObservableProperty] private double _valorRosto = 0.5;
    [ObservableProperty] private double _idade;
    [ObservableProperty] private double _alturaMetros = 1.75;
    [ObservableProperty] private int _faixaIndex;
    [ObservableProperty] private string _corFaixa = "A06E50";
    [ObservableProperty] private int _expressaoIndex;
    [ObservableProperty] private int _variacoesN = 4;
    [ObservableProperty] private int _destinoIndex;
    [ObservableProperty] private string _nomeAtor = "npc";
    [ObservableProperty] private int _coresN = 3;

    /// <summary>Os dedos animados no console (DT-236): no PS2 +6 ossos (polegar, indicador e os 3 de trás), no PS1 +2 peças.</summary>
    [ObservableProperty] private bool _comDedos = true;

    /// <summary>O rosto do PS1 com textura (DT-233): uma célula por expressão na TIM do rosto.</summary>
    [ObservableProperty] private bool _comRosto = true;
    [ObservableProperty] private double _forcaTextura = 0.75;
    [ObservableProperty] private int _bibliotecaIndex = -1;

    public EditorPersonagemViewModel(EditorPersonagemActions a)
    {
        _a = a;
        ComDedos = a.Ps2; // no PS1 os dedos são 2 peças a mais na mistura de animações (o orçamento do BLENDTEST): ligue à mão
        if (a.Ps2)
        {
            Destinos.Add("Jogador do PS2");
            Destinos.Add("Ator do PS2 (inimigo ou NPC)");
        }
        else Destinos.Add("Personagem do PS1 (peças rígidas)");
        Recarregar();
    }

    /// <summary>O personagem aberto (null = nenhum).</summary>
    public PersonagemEditavel? Atual => _h?.Atual;

    public bool PodeDesfazer => _h?.PodeDesfazer ?? false;
    public bool PodeRefazer => _h?.PodeRefazer ?? false;

    private DestinoPersonagem Destino => _a.Ps2 ? (DestinoIndex == 1 ? DestinoPersonagem.Ps2Ator : DestinoPersonagem.Ps2Jogador) : DestinoPersonagem.Ps1;

    private string? PastaIa => _a.Projeto() is { } p ? IaOrquestrador.PastaIa(p) : null;

    private string? PastaEditor => _a.Projeto() is { } p ? Path.Combine(p, "assets", "editor") : null;

    private BibliotecaPartes? Biblioteca => _a.Projeto() is { } p ? new BibliotecaPartes(Path.Combine(p, "assets", "biblioteca_partes")) : null;

    /// <summary>Refaz as listas (os personagens que dá para abrir, os objetos para prender, a biblioteca).</summary>
    [RelayCommand]
    public void Recarregar()
    {
        Personagens.Clear();
        foreach (string n in CharacterPresets.Names) Personagens.Add("pronto: " + n);
        Objetos.Clear();
        if (PastaIa is { } ia && Directory.Exists(ia))
        {
            foreach (string d in Directory.GetDirectories(ia).Order())
            {
                IaObjeto? o = null;
                try { o = IaObjeto.Load(d); }
                catch (Exception e) when (e is IOException or System.Text.Json.JsonException or InvalidDataException) { Status = $"{Path.GetFileName(d)}: {e.Message}"; }
                if (o == null) continue;
                if (o.Regra.Modelagem == IaModelagem.IaEsqueleto || File.Exists(Path.Combine(d, PersonagemEditavel.Arquivo))) Personagens.Add("IA: " + Path.GetFileName(d));
                else if (o.Malha.Length > 0 && File.Exists(Path.Combine(d, o.Malha))) Objetos.Add(Path.GetFileName(d));
            }
        }
        if (PastaEditor is { } ed && Directory.Exists(ed))
            foreach (string d in Directory.GetDirectories(ed).Order().Where(d => File.Exists(Path.Combine(d, PersonagemEditavel.Arquivo))))
                Personagens.Add("editado: " + Path.GetFileName(d));
        PecasBiblioteca.Clear();
        foreach (string n in Biblioteca?.Nomes() ?? []) PecasBiblioteca.Add(n);
    }

    /// <summary>Abre o personagem escolhido na lista.</summary>
    [RelayCommand]
    public void Abrir()
    {
        if (PersonagemIndex < 0 || PersonagemIndex >= Personagens.Count) return;
        string item = Personagens[PersonagemIndex];
        try
        {
            PersonagemEditavel p;
            if (item.StartsWith("pronto: ", StringComparison.Ordinal))
            {
                string preset = item["pronto: ".Length..];
                p = PersonagemEditavel.DePronto(preset);
                _pastaAtual = PastaEditor is { } ed ? Path.Combine(ed, IaOrquestrador.Slug(preset)) : null;
            }
            else if (item.StartsWith("IA: ", StringComparison.Ordinal))
            {
                _pastaAtual = Path.Combine(PastaIa!, item["IA: ".Length..]);
                p = PersonagemEditavel.DaPastaIa(_pastaAtual);
            }
            else
            {
                _pastaAtual = Path.Combine(PastaEditor!, item["editado: ".Length..]);
                p = PersonagemEditavel.Ler(_pastaAtual) ?? throw new IaException("O edicao.json sumiu.");
            }
            AbrirPersonagem(p, _pastaAtual);
        }
        catch (IaException e)
        {
            Status = e.Message;
        }
    }

    /// <summary>A janela do PS2 (o "📂 Abrir arquivo…" só aparece nela).</summary>
    public bool Ps2 => _a.Ps2;

    /// <summary>
    /// PA1: abre um .glb, .gltf, .fbx ou .dff com esqueleto para editar (<see cref="PersonagemEditavel.DeArquivo"/>; salva em
    /// assets/editor/&lt;nome&gt;). Sem esqueleto, avisa e leva para a aba 📦 Modelos. Devolve se abriu.
    /// </summary>
    public bool AbrirArquivo(string caminho)
    {
        if (!Ps1Engine.Core.Ps2.Ps2Importar.TemEsqueleto(caminho))
        {
            Status = $"{Path.GetFileName(caminho)} não tem esqueleto: o editor abre o personagem com ossos. Ele entra como objeto parado pela aba 📦 Modelos (aberta agora).";
            _a.IrParaModelos?.Invoke();
            return false;
        }
        try
        {
            PersonagemEditavel p = PersonagemEditavel.DeArquivo(caminho);
            AbrirPersonagem(p, PastaEditor is { } ed ? Path.Combine(ed, IaOrquestrador.Slug(p.Nome)) : null);
            Status = $"Aberto: {p.Nome} ({p.Tris.Count} triângulos, {p.Rig.Ossos.Length} ossos, {p.Rig.Clipes.Count} clipes)."
                + (p.Rig.Ossos.Length > ReducaoConsole.MaxOssosPs2 ? $" Para gravar no PS2 o esqueleto tem de caber em {ReducaoConsole.MaxOssosPs2} ossos." : "");
            return true;
        }
        catch (Exception e) when (e is IaException or IOException or InvalidDataException or ArgumentException)
        {
            Status = e.Message;
            return false;
        }
    }

    /// <summary>Abre um personagem já carregado (os testes e o "demo").</summary>
    public void AbrirPersonagem(PersonagemEditavel p, string? pasta)
    {
        _pastaAtual = pasta;
        _h = new Historico(p);
        _opsPendentes = null;
        _repinturaPendente = null;
        TemProposta = false;
        OpsPropostas.Clear();
        Alvos.Clear();
        foreach (OssoEditado o in p.Edicao.Ossos) Alvos.Add(o.Nome);
        foreach (RegiaoEditada r in p.Edicao.Regioes) Alvos.Add("região " + r.Nome);
        AlvoIndex = Alvos.Count > 0 ? 0 : -1;
        Status = p.AvisoRig ?? $"Aberto: {p.Nome}. Toque numa parte no Viewport (ou escolha na lista) e escreva o pedido.";
        AlturaMetros = Math.Round(p.Altura, 2);
        Atualizar();
    }

    /// <summary>O personagem de demonstração (o Humano editado por todas as partes do 53).</summary>
    [RelayCommand]
    public void Demo() => AbrirPersonagem(EditorDemo.Heroi(), PastaEditor is { } ed ? Path.Combine(ed, "heroi_editado") : null);

    /// <summary>O nome do alvo escolhido (o osso ou a região, sem o "região ").</summary>
    public string? Alvo => AlvoIndex >= 0 && AlvoIndex < Alvos.Count ? Alvos[AlvoIndex].Replace("região ", "", StringComparison.Ordinal) : null;

    /// <summary>
    /// Tocar numa parte: o triângulo do corpo vira a região mais justa que o cobre (o rosto, o bíceps...) ou, sem região,
    /// o osso de edição de maior peso.
    /// </summary>
    public void TocarTriangulo(int tri)
    {
        PersonagemEditavel? p = Atual;
        if (p == null || tri < 0 || tri >= p.Tris.Count) return;
        EsqueletoEditado e = p.Edicao;
        var (a, b, c) = p.Tris[tri];
        string? melhor = null;
        float raio = float.MaxValue;
        for (int i = 0; i < e.Regioes.Length; i++)
        {
            float[] w = e.PesoRegiao(i, p.Pos);
            if ((w[a] + w[b] + w[c]) / 3 > 0.3f && e.Regioes[i].Raio < raio)
            {
                raio = e.Regioes[i].Raio;
                melhor = "região " + e.Regioes[i].Nome;
            }
        }
        melhor ??= e.Ossos[p.DonoTri(tri)].Nome;
        AlvoIndex = Alvos.IndexOf(melhor);
        Status = $"Parte escolhida: {Alvo}.";
    }

    partial void OnAlvoIndexChanged(int value) => Atualizar();

    partial void OnMostrarAntesChanged(bool value) => Atualizar();

    partial void OnDestinoIndexChanged(int value) => Atualizar();

    /// <summary>Refaz a prévia, o resumo, o orçamento, as peças e o histórico.</summary>
    private void Atualizar()
    {
        PersonagemEditavel? p = MostrarAntes && _h?.AntesDepois is { } ad ? ad.Antes : Atual;
        OnPropertyChanged(nameof(PodeDesfazer));
        OnPropertyChanged(nameof(PodeRefazer));
        if (p == null)
        {
            Previa = new SceneDocument();
            return;
        }
        Resumo = p.Resumo();
        Orcamento = MalhaOps.PassaDoOrcamento(p, Destino) is { } o ? "⚠ " + o : $"Cabe: {p.Triangulos} de {MalhaOps.Limite(Destino)} triângulos.";
        Pecas.Clear();
        foreach (PecaPresa pc in p.Pecas) Pecas.Add(new PecaItem(pc.Nome, pc.Encaixe, pc.Tris.Count));
        Passos.Clear();
        foreach (string s in _h?.Passos ?? []) Passos.Add(s);
        Encaixes.Clear();
        var encs = Ps1Engine.Core.Producao.Editor.Encaixes.Ajustar(p.Edicao);
        foreach (EncaixeEditado x in encs) Encaixes.Add(x.Nome);
        if (EncaixeIndex < 0 && Encaixes.Count > 0) EncaixeIndex = Math.Max(0, Encaixes.IndexOf("MãoD"));
        MarcasEncaixe = [.. encs.Select(x => (Ps1(x.Espaco.Translation), x.Nome))];
        Previa = MontarPrevia(p, Alvo);
    }

    /// <summary>Do espaço do editor (o do PS2: Y para cima) para o do Studio (o do PS1: Y para baixo, a esquerda em -X).</summary>
    private static Vector3 Ps1(Vector3 v) => new(-v.X, -v.Y, v.Z);

    /// <summary>
    /// A prévia: o corpo (com as cores das faixas e a parte escolhida em amarelo) e cada peça como um objeto (dá para
    /// arrastar até outro encaixe), nos eixos do Studio.
    /// </summary>
    public static SceneDocument MontarPrevia(PersonagemEditavel origem, string? alvo)
    {
        PersonagemEditavel p = PaletaFaixas.Aplicar(origem);
        var doc = new SceneDocument();
        float[]? w = null;
        EsqueletoEditado e = p.Edicao;
        if (alvo != null)
            w = e.Regiao(alvo) is int r and >= 0 ? e.PesoRegiao(r, p.Pos) : e.Osso(alvo) is int b and >= 0 ? e.PesoParte(b, p.Pos.Count) : null;
        var corpo = new SceneMesh { Name = "Corpo" };
        corpo.Positions.AddRange(p.Pos.Select(Ps1));
        for (int t = 0; t < p.Tris.Count; t++)
        {
            var (a, b, c) = p.Tris[t];
            Vector3 cor = p.CorDoTri(t);
            if (w != null)
            {
                float k = Math.Clamp((w[a] + w[b] + w[c]) / 3, 0, 1) * 0.6f;
                cor = Vector3.Lerp(cor, new Vector3(1f, 0.85f, 0.1f), k);
            }
            Vector3 c255 = Vector3.Clamp(cor, Vector3.Zero, Vector3.One) * 255;
            corpo.Triangles.Add(new MeshTriangle(a, b, c, (byte)c255.X, (byte)c255.Y, (byte)c255.Z));
        }
        doc.Add(corpo, "Corpo", Vector3.Zero, ObjectKind.Entity);
        foreach (PecaPresa pc in p.Pecas)
        {
            Matrix4x4 m = Ps1Engine.Core.Producao.Editor.Encaixes.Mundo(p, pc);
            var mp = new SceneMesh { Name = pc.Nome };
            mp.Positions.AddRange(pc.Pos.Select(v => Ps1(Vector3.Transform(v, m))));
            for (int t = 0; t < pc.Tris.Count; t++)
            {
                Vector3 c255 = Vector3.Clamp(pc.CorTri[t], Vector3.Zero, Vector3.One) * 255;
                mp.Triangles.Add(new MeshTriangle(pc.Tris[t].A, pc.Tris[t].B, pc.Tris[t].C, (byte)c255.X, (byte)c255.Y, (byte)c255.Z));
            }
            doc.Add(mp, "peça: " + pc.Nome, Vector3.Zero, ObjectKind.Entity);
        }
        return doc;
    }

    /// <summary>
    /// Uma peça foi arrastada no Viewport e solta: ela vai para o encaixe mais perto do lugar onde caiu (o ajuste fino
    /// volta a zero). <paramref name="nome"/> é o nome da peça; <paramref name="ondeStudio"/>, o meio dela no Studio.
    /// </summary>
    public void PecaSolta(string nome, Vector3 ondeStudio)
    {
        if (Atual is not { } p || p.Pecas.All(x => x.Nome != nome)) return;
        EncaixeEditado? enc = Ps1Engine.Core.Producao.Editor.Encaixes.MaisPerto(p.Edicao, Ps1(ondeStudio));
        if (enc == null)
        {
            Status = $"A peça {nome} ficou longe de todos os encaixes: ela volta para o lugar dela.";
            Atualizar();
            return;
        }
        Mudar($"{nome} no encaixe {enc.Nome}", q =>
        {
            PecaPresa pc = q.Pecas.Single(x => x.Nome == nome);
            pc.Encaixe = enc.Nome;
            pc.Posicao = Vector3.Zero;
            pc.GiroGraus = Vector3.Zero;
        });
    }

    private void Mudar(string texto, Action<PersonagemEditavel> mudar)
    {
        if (_h == null)
        {
            Status = "Abra um personagem primeiro.";
            return;
        }
        try
        {
            _h.Mudar(texto, mudar);
            Status = "Feito: " + texto + ".";
        }
        catch (IaException e)
        {
            Status = e.Message;
        }
        Atualizar();
    }

    // ------------------------------------------------------------------ a conversa

    /// <summary>53d: o pedido vira a lista de operações (o Qwen), conferida e mostrada; aplicar é outro botão.</summary>
    [RelayCommand]
    public async Task PedirMalhaAsync()
    {
        if (Atual is not { } p || Alvo is not { } alvo) return;
        Ocupado = true;
        try
        {
            var (ops, probs) = await _a.Conversa().PedirOperacoesAsync(p, alvo, Pedido, Biblioteca);
            OpsPropostas.Clear();
            foreach (string l in MalhaOps.Descrever(ops)) OpsPropostas.Add("• " + l);
            foreach (string l in probs) OpsPropostas.Add("✗ " + l);
            _opsPendentes = probs.Count == 0 ? ops : null;
            _repinturaPendente = null;
            TemProposta = _opsPendentes != null;
            Status = probs.Count == 0 ? "Confira a lista e aperte Aplicar." : "A IA pediu o que o editor não faz: veja os ✗ e peça de novo.";
        }
        catch (IaException e)
        {
            Status = e.Message;
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>53c: a IA de imagem repinta só a textura da parte; o resultado fica para aplicar (ou o antes/depois).</summary>
    [RelayCommand]
    public async Task RepintarAsync()
    {
        if (Atual is not { } p || Alvo is not { } alvo) return;
        Ocupado = true;
        try
        {
            RepinturaResultado r = await _a.Conversa().RepintarAsync(p, alvo, Pedido, forca: (float)ForcaTextura);
            _repinturaPendente = r;
            _opsPendentes = null;
            OpsPropostas.Clear();
            OpsPropostas.Add($"• Repintar a textura de {alvo}: {r.TexelsMudados} texels (pedido de imagem: {r.PromptImagem})");
            TemProposta = true;
            Status = "Aperte Aplicar para ficar com a textura nova.";
        }
        catch (IaException e)
        {
            Status = e.Message;
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>Aplica a proposta (a lista de operações ou a textura repintada) e confere o orçamento do destino.</summary>
    [RelayCommand]
    public void Aplicar()
    {
        if (_opsPendentes is { } ops)
        {
            BibliotecaPartes? bib = Biblioteca;
            Mudar(string.Join("; ", MalhaOps.Descrever(ops)), q => MalhaOps.Aplicar(q, ops, bib));
        }
        else if (_repinturaPendente is { } r)
        {
            Mudar($"repintar {Alvo}", q =>
            {
                q.Textura = r.Textura;
                q.TexturaMudou();
            });
        }
        _opsPendentes = null;
        _repinturaPendente = null;
        TemProposta = false;
        if (Atual is { } p && MalhaOps.PassaDoOrcamento(p, Destino) is { } msg)
            Status = msg + ". Use \"Reduzir para caber\" ou desfaça a mudança.";
    }

    [RelayCommand]
    public void ReduzirParaCaber()
    {
        if (Atual is not { } p) return;
        int alvo = MalhaOps.Limite(Destino) - p.Pecas.Sum(x => x.Tris.Count);
        Mudar($"reduzir para {alvo} triângulos", q =>
        {
            PersonagemEditavel r = q.Reduzido(alvo);
            q.Pos = r.Pos;
            q.Tris = r.Tris;
            q.St = r.St;
            q.Cor = r.Cor;
            q.FaixaTri = r.FaixaTri;
            q.Rig = r.Rig;
            q.Expressoes = [];
        });
    }

    [RelayCommand]
    public void Desfazer()
    {
        _h?.Desfazer();
        Atualizar();
    }

    [RelayCommand]
    public void Refazer()
    {
        _h?.Refazer();
        Atualizar();
    }

    /// <summary>Espelhar: repete a última conversa no outro lado (a lista que a IA deu, com o alvo do outro lado).</summary>
    [RelayCommand]
    public void Espelhar()
    {
        if (Alvo is not { } alvo) return;
        string outro = MalhaOps.Espelho(alvo);
        int i = Alvos.IndexOf(Alvos[AlvoIndex].Replace(alvo, outro, StringComparison.Ordinal));
        if (i >= 0) AlvoIndex = i;
        Status = outro == alvo ? $"{alvo} não tem outro lado." : $"Agora a parte é {outro}: a mesma conversa vale para ela (ou use \"espelhar\" no pedido).";
    }

    // ------------------------------------------------------------------ peças, aparência, expressões, variações

    [RelayCommand]
    public void Prender()
    {
        if (ObjetoIndex < 0 || ObjetoIndex >= Objetos.Count || EncaixeIndex < 0 || EncaixeIndex >= Encaixes.Count) return;
        PrenderEm(Objetos[ObjetoIndex], Encaixes[EncaixeIndex]);
    }

    /// <summary>Prende o objeto da Produção IA (a pasta <paramref name="objeto"/> em assets/ia) no encaixe <paramref name="enc"/>.</summary>
    private void PrenderEm(string objeto, string enc)
    {
        if (PastaIa is not { } ia) return;
        string pasta = Path.Combine(ia, objeto);
        IaObjeto o = IaObjeto.Load(pasta);
        SceneMesh m = IaOrquestrador.LerMalhaDoObjeto(Path.Combine(pasta, o.Malha), o);
        // a malha do objeto está nos eixos do Studio (Y para baixo; o eixo do objeto.json já convertido): para os do editor
        var pos = m.Positions.Select(Ps1).ToList();
        string espera = EsperaIndex == 1 ? EsperaArma.Baixa : EsperaIndex == 2 ? EsperaArma.Pronta : "";
        Mudar($"prender {o.Nome} em {enc}" + (espera.Length > 0 && EsperaArma.LadoDaMao(enc) != ' ' ? $" (arma {espera})" : ""), q =>
        {
            PecaPresa pc = Ps1Engine.Core.Producao.Editor.Encaixes.Prender(q, o.Nome, enc, pos, [.. m.Triangles.Select(t => (t.I0, t.I1, t.I2))],
                [.. m.Triangles.Select(t => new Vector3(t.R, t.G, t.B) / 255f)]);
            // PA3: a espera com a arma (só na mão): os clipes parado_arma_* saem ao gravar para o PS2
            if (EsperaArma.LadoDaMao(enc) == ' ') return;
            pc.Espera = espera;
            pc.OlharLados = espera.Length > 0 && OlharLados;
            pc.DuasMaos = espera.Length > 0 && DuasMaos;
        });
    }

    /// <summary>PA3: a espera da arma ao prender na mão ("Arma: abaixada / pronta").</summary>
    public IReadOnlyList<string> Esperas { get; } = ["Arma: sem espera", "Arma: abaixada", "Arma: pronta"];

    [ObservableProperty] private int _esperaIndex;

    /// <summary>PA3: na espera, olhar para os lados.</summary>
    [ObservableProperty] private bool _olharLados = true;

    /// <summary>PA3: a arma de 2 mãos (a outra mão vai à arma).</summary>
    [ObservableProperty] private bool _duasMaos;

    /// <summary>
    /// Um objeto da Produção IA arrastado da lista e solto em cima do personagem no Viewport (DT-235): ele vai para o
    /// encaixe mais perto do ponto em que caiu (<paramref name="ondeStudio"/>, no espaço do Studio). Devolve o encaixe
    /// (null = longe de todos, ou o objeto não está na lista).
    /// </summary>
    public string? ObjetoSolto(string objeto, Vector3 ondeStudio)
    {
        if (Atual is not { } p || !Objetos.Contains(objeto)) return null;
        EncaixeEditado? enc = Ps1Engine.Core.Producao.Editor.Encaixes.MaisPerto(p.Edicao, Ps1(ondeStudio));
        if (enc == null)
        {
            Status = $"O objeto {objeto} caiu longe de todos os encaixes: solte perto de uma mão, das costas, da cabeça...";
            return null;
        }
        PrenderEm(objeto, enc.Nome);
        int i = Encaixes.IndexOf(enc.Nome);
        if (i >= 0) EncaixeIndex = i;
        return enc.Nome;
    }

    [RelayCommand]
    public void TirarPeca(PecaItem? peca)
    {
        if (peca == null) return;
        Mudar($"tirar {peca.Nome}", q => q.Pecas.RemoveAll(x => x.Nome == peca.Nome));
    }

    private static Vector3 Cor(string hex, Vector3 padrao) => hex.Trim().TrimStart('#') is { Length: 6 } h && uint.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint c)
        ? new Vector3((c >> 16) & 0xFF, (c >> 8) & 0xFF, c & 0xFF) / 255f
        : padrao;

    [RelayCommand]
    public void PorCabelo() => Mudar($"cabelo {EstilosCabelo[CabeloIndex]}", q => Aparencia.PorCabelo(q, EstilosCabelo[CabeloIndex], (float)Comprimento, (float)Volume, Cor(CorCabelo, EditorDemo.CorCabelo)));

    [RelayCommand]
    public void PorBarba() => Mudar($"barba {EstilosBarba[BarbaIndex]}", q => Aparencia.PorBarba(q, EstilosBarba[BarbaIndex], Cor(CorCabelo, EditorDemo.CorCabelo)));

    [RelayCommand]
    public void PorSobrancelhas() => Mudar($"sobrancelhas {EstilosSobrancelha[SobrancelhaIndex]}", q => Aparencia.PorSobrancelhas(q, EstilosSobrancelha[SobrancelhaIndex], Cor(CorCabelo, EditorDemo.CorCabelo)));

    [RelayCommand]
    public void AplicarRosto() => Mudar(string.Create(CultureInfo.InvariantCulture, $"rosto: {ControlesRosto[RostoIndex]} {ValorRosto:0.00}"), q => Aparencia.Rosto(q, ControlesRosto[RostoIndex], (float)ValorRosto));

    /// <summary>DT-126: a altura do personagem inteiro (a que vai para o .glb e, no PS2, a do ator no jogo).</summary>
    [RelayCommand]
    public void AplicarAltura() => Mudar(string.Create(CultureInfo.InvariantCulture, $"altura {AlturaMetros:0.00} m"), q => q.MudarAltura((float)AlturaMetros));

    [RelayCommand]
    public void AplicarIdade() => Mudar(string.Create(CultureInfo.InvariantCulture, $"idade {Idade:0.00}"), q => Aparencia.Idade(q, (float)Idade));

    [RelayCommand]
    public void TrocarCorFaixa()
    {
        FaixaCor f = Enum.Parse<FaixaCor>(Faixas[FaixaIndex]);
        Mudar($"a cor da faixa {Faixas[FaixaIndex]}", q => q.CoresFaixa[f] = Cor(CorFaixa, Vector3.One));
    }

    [RelayCommand]
    public void CriarExpressao()
    {
        string nome = ExpressoesProntas[ExpressaoIndex];
        Mudar($"a expressão {nome}", q => Expressoes.Criar(q, nome, Expressoes.Prontas[nome]));
    }

    [RelayCommand]
    public void GuardarParte()
    {
        if (Atual is not { } p || Alvo is not { } alvo || Biblioteca is not { } bib || EncaixeIndex < 0) return;
        try
        {
            bib.GuardarParte(p, alvo, Encaixes[EncaixeIndex], $"{p.Nome} {alvo}");
            Status = $"A parte {alvo} foi para a biblioteca (pelo encaixe {Encaixes[EncaixeIndex]}).";
            Recarregar();
        }
        catch (IaException e)
        {
            Status = e.Message;
        }
    }

    [RelayCommand]
    public void PorDaBiblioteca()
    {
        if (BibliotecaIndex < 0 || BibliotecaIndex >= PecasBiblioteca.Count || EncaixeIndex < 0) return;
        string peca = PecasBiblioteca[BibliotecaIndex], enc = Encaixes[EncaixeIndex];
        BibliotecaPartes? bib = Biblioteca;
        Mudar($"pôr {peca} em {enc}", q => MalhaOps.Aplicar(q, [new OperacaoMalha("por_peca", Peca: peca, Encaixe: enc)], bib));
    }

    /// <summary>53e: as variações de NPC, cada uma salva em assets/editor/&lt;nome&gt;_N (abrem na lista).</summary>
    [RelayCommand]
    public void GerarVariacoes()
    {
        if (Atual is not { } p || PastaEditor is not { } ed) return;
        try
        {
            List<VariacaoNpc> vs = Variacoes.Gerar(p, Math.Clamp(VariacoesN, 1, 32), Environment.TickCount & 0xFFFF, Destino, biblioteca: Biblioteca);
            foreach (VariacaoNpc v in vs) v.Personagem.Salvar(Path.Combine(ed, IaOrquestrador.Slug(v.Personagem.Nome)));
            Recarregar();
            Status = $"{vs.Count} variações salvas em assets/editor (abrem na lista).";
        }
        catch (IaException e)
        {
            Status = e.Message;
        }
    }

    [RelayCommand]
    public void Salvar()
    {
        if (Atual is not { } p || _pastaAtual == null) return;
        p.Salvar(_pastaAtual);
        Status = $"Salvo em {_pastaAtual}.";
        Recarregar();
    }

    /// <summary>Grava para o console da janela (PS2: o jogador ou um ator, com as paletas por faixa; PS1: as peças rígidas).</summary>
    [RelayCommand]
    public void Gravar()
    {
        if (Atual is not { } p || _a.Projeto() is not { } proj) return;
        try
        {
            List<IReadOnlyDictionary<FaixaCor, Vector3>> cores = [.. EditorDemo.Variacoes().Take(Math.Clamp(CoresN, 0, 7))];
            if (_a.Ps2)
            {
                bool jogador = Destino == DestinoPersonagem.Ps2Jogador;
                var (r, info) = ConstrucaoConsole.Ps2(p, MalhaOps.Limite(Destino), ComDedos ? null : ReducaoConsole.ExtrasBoca(p.Edicao), cores);
                string pasta = _pastaAtual ?? Path.Combine(PastaEditor!, IaOrquestrador.Slug(p.Nome));
                Directory.CreateDirectory(pasta);
                string glb = Path.Combine(pasta, jogador ? "jogador_ps2.glb" : $"ator_{IaOrquestrador.Slug(NomeAtor)}.glb");
                File.WriteAllBytes(glb, r.Glb);
                string onde = jogador ? IaHumano.UsarComoJogador(proj, glb) : "ator " + IaHumano.UsarComoAtor(proj, glb, NomeAtor);
                Status = $"No PS2: {info.Triangulos} triângulos, {info.Ossos} ossos, {1 + cores.Count} paletas; {onde}." + (info.Avisos.Count > 0 ? " " + string.Join(" ", info.Avisos) : "");
            }
            else
            {
                string arq = ConstrucaoConsole.SalvarPs1(proj, p, out ConstrucaoResultado info, cores, ComDedos, ComRosto);
                Status = $"No PS1: {info.Triangulos} triângulos, {info.Ossos} peças; {arq}." + (info.Avisos.Count > 0 ? " " + string.Join(" ", info.Avisos) : "");
            }
        }
        catch (IaException e)
        {
            Status = e.Message;
        }
    }
}
