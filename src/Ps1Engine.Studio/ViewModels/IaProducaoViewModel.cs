using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>O que a aba 🤖 Produção IA pede para a janela (os testes trocam por falsos).</summary>
public sealed class IaProducaoActions
{
    /// <summary>O orquestrador do projeto aberto (com o executor de verdade, ou um falso nos testes).</summary>
    public required Func<IaOrquestrador> Orquestrador { get; init; }

    /// <summary>O que falta para cada etapa neste computador.</summary>
    public required Func<IReadOnlyList<IaEtapaStatus>> Status { get; init; }

    /// <summary>Os tempos desta máquina (o cronômetro).</summary>
    public required Func<IaTempos> Tempos { get; init; }

    /// <summary>Põe os objetos montados na cena aberta (o primeiro é a raiz) e seleciona.</summary>
    public required Action<List<SceneObject>> AdicionarNaCena { get; init; }

    /// <summary>Põe a arma na mão do personagem selecionado no Viewport. Devolve a mensagem.</summary>
    public required Func<SceneObject, string> PorNaMao { get; init; }

    /// <summary>Toca um WAV (a voz) no alto-falante do computador.</summary>
    public required Action<string> Tocar { get; init; }

    public required Action<string> AbrirPasta { get; init; }

    /// <summary>O motor de modelagem escolhido ("triposr", "sf3d" ou null = o automático).</summary>
    public Action<string?>? EscolherMotorModelagem { get; init; }

    /// <summary>O índice do motor ao abrir a aba (o que ficou gravado no config.ini; 0 = o automático).</summary>
    public int MotorInicial { get; init; }

    /// <summary>Item 60b: abre o seletor de imagem e devolve o caminho da foto escolhida (null = cancelou).</summary>
    public Func<Task<string?>>? EscolherFoto { get; init; }
}

/// <summary>Uma fala na lista da etapa Áudio (com o arquivo para ouvir).</summary>
public sealed record IaFalaItem(string Id, string Texto, string Info, string? Wav);

/// <summary>
/// Aba 🤖 Produção IA (MVVM): a esteira de produção de assets por IA, uma sub-aba por etapa (Ideação, Imagens,
/// Modelagem, Áudio, Montagem). O tipo (chave, item, arma, objeto, porta, portão, personagem, monstro) decide a medida,
/// as faces, a textura e o jeito de modelar (<see cref="IaTipos"/>). Cada etapa roda sozinha (e pode ser refeita) ou a
/// esteira inteira de uma vez, com o cronômetro do tempo que falta. Tudo vai para <c>assets/ia/&lt;objeto&gt;/</c>, já
/// nos limites do PS1. A regra é o <see cref="IaOrquestrador"/> do Core. Ver docs/PRODUCAO_IA.md.
/// </summary>
public sealed partial class IaProducaoViewModel : ObservableObject, IDisposable
{
    private readonly IaProducaoActions _a;
    private CancellationTokenSource? _cancel;

    public ObservableCollection<string> Etapas { get; } = [];
    public ObservableCollection<string> Log { get; } = [];
    public ObservableCollection<IaObjeto> Objetos { get; } = [];
    public ObservableCollection<IaFalaItem> Falas { get; } = [];
    public ObservableCollection<string> Esqueletos { get; } = [];
    public ObservableCollection<string> Animacoes { get; } = [];
    public IReadOnlyList<string> Vozes { get; } = [.. IaOrquestrador.Vozes.Select(v => v.Rotulo)];
    /// <summary>Os tipos do console do projeto: o personagem e o monstro por IA (com esqueleto) só aparecem no PS2 (eles vêm
    /// por último na tabela, então o índice continua sendo o do <see cref="IaTipo"/>).</summary>
    public IReadOnlyList<string> Tipos { get; }

    /// <summary>Os motores de modelagem (o índice 0 é o automático).</summary>
    public IReadOnlyList<string> MotoresModelagem { get; } = ["Automático", "TripoSR (cor por face)", "Stable Fast 3D (UV + textura)", "Hunyuan3D-2mini (forma; cor da imagem)"];

    [ObservableProperty] private int _motorModelagemIndex;

    [ObservableProperty] private string _pedido = "";
    [ObservableProperty] private string _semente = "7";
    [ObservableProperty] private int _vozIndex;
    [ObservableProperty] private int _tipoIndex = (int)IaTipo.Objeto;
    [ObservableProperty] private string _medida = "1";
    [ObservableProperty] private int _esqueletoIndex;
    [ObservableProperty] private bool _pontilhado;
    [ObservableProperty] private bool _textura128;
    [ObservableProperty] private string _nomeAtor = "";
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private string _status = "Escolha o tipo, escreva o que quer criar e aperte ▶ Rodar a esteira (ou uma etapa por vez).";
    [ObservableProperty] private string _cronometro = "";
    [ObservableProperty] private IaObjeto? _atual;

    // campos da Ideação (editáveis antes das próximas etapas)
    [ObservableProperty] private string _nome = "";
    [ObservableProperty] private string _descricao = "";
    [ObservableProperty] private string _promptImagem = "";
    [ObservableProperty] private string _material = "";
    [ObservableProperty] private string _falasTexto = "";

    // resultados
    [ObservableProperty] private string? _imagemPath;
    [ObservableProperty] private string? _iconePath;
    [ObservableProperty] private string? _texturaPath;
    [ObservableProperty] private string _modelagemTexto = "Ainda sem malha.";
    [ObservableProperty] private string _audioTexto = "Ainda sem vozes.";
    [ObservableProperty] private string _montagemTexto = "Monte o objeto depois da Modelagem.";
    [ObservableProperty] private string _regraTexto = "";

    /// <summary>A prévia 3D da Modelagem (o objeto, ou o personagem com as peças): a tela a desenha num Viewport.</summary>
    [ObservableProperty] private SceneDocument? _previa;
    [ObservableProperty] private int _animacaoIndex = -1;
    private float _animFrame;

    // cronômetro
    private readonly Stopwatch _relogio = new();
    private readonly Stopwatch _naEtapa = new();
    private List<IaEtapa> _plano = [];
    private IaProgresso _progresso = new(IaEtapa.Ideacao, 0, "");
    private IaTempos? _tempos;

    public IaProducaoViewModel(IaProducaoActions actions)
    {
        _a = actions ?? throw new ArgumentNullException(nameof(actions));
        Tipos = [.. _a.Orquestrador().Perfil.Tipos.Select(t => t.Rotulo)];
        EhPs2 = _a.Orquestrador().Perfil.EhPs2;
        _motorModelagemIndex = Math.Clamp(_a.MotorInicial, 0, MotoresModelagem.Count - 1);
        RefreshStatus();
        RefreshObjetos();
        AtualizarRegra();
    }

    public IaTipo Tipo => (IaTipo)Math.Clamp(TipoIndex, 0, IaTipos.Todos.Length - 1);

    public bool Livre => !Busy;

    public bool EhPersonagem => IaTipos.Regra(Tipo).Modelagem is IaModelagem.Esqueleto or IaModelagem.IaEsqueleto;

    /// <summary>O personagem por IA do PS2 (a malha da IA com o esqueleto): vira o jogador ou um ator.</summary>
    /// <summary>O projeto é de PS2 (a caixa da textura de 128 px é só do PS1: o PS2 já usa 128 ou 256).</summary>
    public bool EhPs2 { get; }

    public bool EhPersonagemIa => IaTipos.Regra(Tipo).Modelagem == IaModelagem.IaEsqueleto;

    /// <summary>O personagem pronto (as peças): a prévia toca as animações.</summary>
    public bool EhPersonagemPronto => IaTipos.Regra(Tipo).Modelagem == IaModelagem.Esqueleto;

    /// <summary>A escolha do motor de modelagem (o personagem pronto não usa a IA de modelagem).</summary>
    public bool MostraMotor => !EhPersonagemPronto;

    public bool EhArma => Tipo == IaTipo.Arma;

    public void Dispose() => _cancel?.Dispose();

    partial void OnBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(Livre));
        foreach (IRelayCommand c in new IRelayCommand[] { EsteiraCommand, IdearCommand, ImagensCommand, MinhaFotoCommand, FotoPara3DCommand, ModelarCommand, ModelarSemIaCommand, AudioCommand, MontarCommand, PorNaMaoCommand, CancelarCommand, UsarComoJogadorCommand, UsarComoAtorCommand }) c.NotifyCanExecuteChanged();
    }

    partial void OnMotorModelagemIndexChanged(int value)
    {
        _a.EscolherMotorModelagem?.Invoke(value switch { 1 => "triposr", 2 => "sf3d", 3 => "hunyuan", _ => null });
        RefreshStatus();
    }

    partial void OnTipoIndexChanged(int value)
    {
        IaTipoRegra r = IaTipos.Regra(Tipo);
        Medida = r.Medida.ToString("0.###", CultureInfo.InvariantCulture);
        AtualizarRegra();
    }

    partial void OnAtualChanged(IaObjeto? value)
    {
        // a lista "objetos já criados" desmarca quando é refeita: no meio de uma etapa isso não apaga os campos
        if (value == null && Busy) return;
        Mostrar(value);
    }

    /// <summary>O objeto novo entra na lista e vira o atual (a instância da lista, para a lista não desmarcar).</summary>
    private IaObjeto Escolher(IaObjeto o)
    {
        RefreshObjetos();
        Atual = Objetos.FirstOrDefault(x => x.Pasta == o.Pasta) ?? o;
        return Atual;
    }

    private void AtualizarRegra()
    {
        IaTipoRegra r = IaTipos.Regra(Tipo);
        Esqueletos.Clear();
        foreach (string e in IaTipos.Esqueletos(Tipo)) Esqueletos.Add(e);
        EsqueletoIndex = Esqueletos.Count > 0 ? 0 : -1;
        string medida = r.PorMaiorLado ? "maior lado" : "altura";
        RegraTexto = r.Modelagem switch
        {
            IaModelagem.Esqueleto => $"{r.Rotulo}: {medida} {r.Medida:0.##} m; corpo de um personagem pronto (peças, com todas as animações), cores da imagem da IA. Ex.: {r.Exemplos}.",
            IaModelagem.PortaPronta => $"{r.Rotulo}: {medida} {r.Medida:0.##} m; a porta pronta (plana, que abre) com a textura {r.TexturaLado}×{r.TexturaLado} da IA. Ex.: {r.Exemplos}.",
            IaModelagem.IaEsqueleto => $"{r.Rotulo}: a vista da IA de imagem vira a malha da IA de modelagem, reduzida a até {r.MaxFaces} triângulos, com a textura {r.TexturaLado}×{r.TexturaLado} da vista, o esqueleto do personagem pronto escolhido em 'corpo' ajustado a ela (até 2 ossos por vértice) e todas as animações dele; sai o personagem.glb para o jogador ou um ator. Ex.: {r.Exemplos}.",
            _ => $"{r.Rotulo}: {medida} {r.Medida:0.##} m; até {r.MaxFaces} faces; textura {r.TexturaLado}×{r.TexturaLado} de 16 cores. Ex.: {r.Exemplos}.",
        };
        OnPropertyChanged(nameof(EhPersonagem));
        OnPropertyChanged(nameof(EhPersonagemIa));
        OnPropertyChanged(nameof(EhPersonagemPronto));
        OnPropertyChanged(nameof(MostraMotor));
        OnPropertyChanged(nameof(EhArma));
    }

    /// <summary>As etapas prontas (ou o que falta) neste computador.</summary>
    public void RefreshStatus()
    {
        Etapas.Clear();
        foreach (IaEtapaStatus s in _a.Status()) Etapas.Add($"{(s.Pronta ? "✔" : "✖")} {IaOrquestrador.Rotulo(s.Etapa)}: {s.Detalhe}");
    }

    public void RefreshObjetos()
    {
        string? keep = Atual?.Pasta;
        Objetos.Clear();
        foreach (IaObjeto o in _a.Orquestrador().Objetos()) Objetos.Add(o);
        if (keep != null) Atual = Objetos.FirstOrDefault(o => o.Pasta == keep) ?? Atual;
    }

    private void Mostrar(IaObjeto? o)
    {
        Nome = o?.Nome ?? "";
        Descricao = o?.Descricao ?? "";
        PromptImagem = o?.PromptImagem ?? "";
        Material = o?.Material ?? "";
        FalasTexto = o == null ? "" : string.Join(Environment.NewLine, o.Falas.Select(f => f.Texto));
        if (o != null)
        {
            VozIndex = Math.Max(0, Array.FindIndex(IaOrquestrador.Vozes, v => v.Id == o.Voz));
            if (Enum.TryParse(o.Tipo, out IaTipo t) && (int)t != TipoIndex) TipoIndex = (int)t;
            Medida = o.AlturaMetros.ToString("0.###", CultureInfo.InvariantCulture);
            int ei = Esqueletos.IndexOf(o.Esqueleto);
            if (ei >= 0) EsqueletoIndex = ei;
            Pontilhado = o.Pontilhado;
            Textura128 = o.Textura128;
        }
        string? dir = o == null ? null : _a.Orquestrador().PastaDo(o);
        string? P(string? rel) => dir != null && !string.IsNullOrEmpty(rel) && File.Exists(Path.Combine(dir, rel)) ? Path.Combine(dir, rel) : null;
        ImagemPath = IconePath = TexturaPath = null; // a etapa refeita grava no mesmo caminho: a tela relê
        ImagemPath = P(o?.Imagem);
        IconePath = P(o?.Icone);
        TexturaPath = P(o?.Textura);
        ModelagemTexto = o is { Faces: > 0 }
            ? o.Personagem.Length > 0
                ? $"✔ Personagem por IA: {o.Faces} triângulos, {o.Ossos} ossos do '{o.Esqueleto}', {o.Animacoes.Count} animações ({string.Join(", ", o.Animacoes)}); esqueleto ajustado {o.Ajuste}. Arquivo: {o.Personagem} (use como jogador ou ator abaixo)."
            : o.Malha == IaOrquestrador.ArquivoPersonagem
                ? $"✔ Personagem '{o.Esqueleto}' com {o.AlturaMetros:0.##} m, {o.Faces} faces nas peças, pintado pela imagem; todas as animações do modelo (veja na prévia)."
                : $"✔ Malha low-poly: {o.Faces} faces (limite {o.Regra.MaxFaces}), {(o.Regra.PorMaiorLado ? "maior lado" : "altura")} {o.AlturaMetros:0.##} m, de pé no chão, " +
                  (o.MotorModelagem switch
                  {
                      "sf3d" => "UV aberto e a textura assada do Stable Fast 3D (Powered by Stability AI).",
                      "hunyuan" => "a forma do Hunyuan3D-2mini (Tencent Hunyuan 3D 2.0 Community License) e a cor da imagem, por face.",
                      _ => "cor por face.",
                  })
            : "Ainda sem malha.";
        Falas.Clear();
        foreach (IaFala f in o?.Falas ?? [])
        {
            string? wav = P(f.Wav);
            Falas.Add(new IaFalaItem(f.Id, f.Texto, wav != null ? $"{f.Segundos:0.0} s, mono {IaPosProcesso.RetroRate} Hz → {f.Vag}" : "sem voz", wav));
        }
        AudioTexto = Falas.Any(f => f.Wav != null) ? "✔ Vozes prontas (▶ para ouvir)." : "Ainda sem vozes.";
        MontagemTexto = o == null ? "Monte o objeto depois da Modelagem."
            : o.TexturaNoProjeto.Length > 0 ? $"✔ Textura na biblioteca do projeto: tex_{o.TexturaNoProjeto}. Pasta: assets/ia/{o.Pasta}/"
            : $"Pasta: assets/ia/{o.Pasta}/ — etapas feitas: {string.Join(", ", o.Etapas.Select(e => IaOrquestrador.Rotulo(Enum.Parse<IaEtapa>(e))))}";
        MontarPrevia(o);
    }

    /// <summary>A prévia 3D: a malha do objeto, ou o personagem inteiro (com as animações para escolher).</summary>
    private void MontarPrevia(IaObjeto? o)
    {
        Animacoes.Clear();
        AnimacaoIndex = -1;
        if (o is not { Faces: > 0 })
        {
            Previa = null;
            return;
        }
        try
        {
            var doc = new SceneDocument();
            List<SceneObject> objs = _a.Orquestrador().Montar(o);
            doc.AddGroup(objs, "Prévia");
            foreach (AnimationClip c in objs[0].Clips ?? []) Animacoes.Add(c.Name);
            Previa = doc;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or IaException or System.Text.Json.JsonException or FormatException)
        {
            Previa = null;
            Log.Add("✖ Prévia: " + ex.Message);
        }
    }

    /// <summary>Guarda na ficha o que a pessoa mudou (os campos da Ideação, o tipo, a medida, a voz).</summary>
    private void SalvarCampos(IaObjeto o)
    {
        o.Nome = Nome.Trim().Length > 0 ? Nome.Trim() : o.Nome;
        o.Descricao = Descricao.Trim();
        o.PromptImagem = PromptImagem.Trim().Length > 0 ? PromptImagem.Trim() : o.PromptImagem;
        o.Material = Material.Trim();
        o.Voz = IaOrquestrador.Vozes[Math.Clamp(VozIndex, 0, IaOrquestrador.Vozes.Length - 1)].Id;
        o.Tipo = Tipo.ToString();
        if (float.TryParse(Medida.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float m)) o.AlturaMetros = m;
        o.Esqueleto = EsqueletoIndex >= 0 && EsqueletoIndex < Esqueletos.Count ? Esqueletos[EsqueletoIndex] : "";
        o.Pontilhado = Pontilhado;
        o.Textura128 = Textura128;
        string[] lines = [.. FalasTexto.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Take(3)];
        for (int i = 0; i < lines.Length; i++)
        {
            string id = "fala" + (i + 1).ToString(CultureInfo.InvariantCulture);
            IaFala? f = o.Falas.FirstOrDefault(x => x.Id == id);
            if (f == null) o.Falas.Add(new IaFala { Id = id, Texto = lines[i] });
            else if (f.Texto != lines[i])
            {
                f.Texto = lines[i];
                f.Vag = f.Wav = ""; // o texto mudou: a voz antiga não vale
            }
        }
        o.Falas.RemoveAll(f => int.Parse(f.Id[4..], CultureInfo.InvariantCulture) > lines.Length);
        o.Save(_a.Orquestrador().PastaDo(o));
    }

    private int Seed() => int.TryParse(Semente, NumberStyles.Integer, CultureInfo.InvariantCulture, out int s) ? s : 7;

    // ------------------------------------------------------------------ cronômetro

    private double Esperado(IaEtapa e)
    {
        IaTempos t = _tempos ??= _a.Tempos();
        int falas = Math.Max(1, Atual?.Falas.Count ?? 2);
        IaModelagem mod = IaTipos.Regra(Tipo).Modelagem;
        return e switch
        {
            IaEtapa.Modelagem when mod is IaModelagem.Esqueleto or IaModelagem.PortaPronta => 1,
            IaEtapa.Audio => t.Esperado(e) * falas,
            _ => t.Esperado(e),
        };
    }

    private void OnProgresso(IaProgresso p)
    {
        if (p.Etapa != _progresso.Etapa) _naEtapa.Restart();
        _progresso = p;
        Tick();
    }

    /// <summary>Atualiza o cronômetro (a janela chama a cada meio segundo; a etapa chama a cada progresso).</summary>
    public void Tick()
    {
        if (!Busy || _plano.Count == 0) return;
        int at = Math.Max(0, _plano.IndexOf(_progresso.Etapa));
        double depois = _plano.Skip(at + 1).Sum(Esperado);
        double falta = IaTempos.Restante(Esperado(_plano[at]), _naEtapa.Elapsed.TotalSeconds, _progresso.Fracao, depois);
        string onde = $"{IaOrquestrador.Rotulo(_plano[at])} ({at + 1}/{_plano.Count})" + (_progresso.Mensagem.Length > 0 ? ": " + _progresso.Mensagem : "");
        Cronometro = $"⏱ Faltam ~{IaTempos.Texto(falta)} — {onde} — passou {IaTempos.Texto(_relogio.Elapsed.TotalSeconds)}";
    }

    /// <summary>Avança a animação da prévia (a janela chama com o tempo que passou).</summary>
    public void AvancarAnimacao(double segundos)
    {
        if (Previa == null || AnimacaoIndex < 0 || Previa.Objects.Count == 0) return;
        SceneObject root = Previa.Objects[0];
        if (root.Clips is not { } clips || AnimacaoIndex >= clips.Count) return;
        AnimationClip c = clips[AnimacaoIndex];
        _animFrame = (_animFrame + (float)(segundos * AnimationClip.Fps)) % Math.Max(1, c.FrameCount);
        CharacterRig.ApplyPose(Previa, root, c, _animFrame);
    }

    // ------------------------------------------------------------------ etapas

    /// <summary>Roda uma etapa com o estado ocupado, o cronômetro, o cancelamento e a mensagem de erro (sem perder o que já foi feito).</summary>
    private async Task Etapa(string nome, IReadOnlyList<IaEtapa> plano, Func<IaOrquestrador, CancellationToken, Task> run)
    {
        Busy = true;
        _cancel = new CancellationTokenSource();
        _plano = [.. plano];
        _progresso = new IaProgresso(plano.Count > 0 ? plano[0] : IaEtapa.Ideacao, 0, "");
        _relogio.Restart();
        _naEtapa.Restart();
        _tempos = _a.Tempos();
        Status = $"⏳ {nome}…";
        Tick();
        try
        {
            IaOrquestrador orq = _a.Orquestrador();
            orq.Tempos = _tempos;
            orq.Progresso = new NaTela(OnProgresso);
            await run(orq, _cancel.Token);
            Status = $"✔ {nome}: pronto em {IaTempos.Texto(_relogio.Elapsed.TotalSeconds)}.";
            Log.Add(Status);
        }
        catch (IaException ex)
        {
            Status = $"✖ {nome}: {ex.Message}";
            Log.Add(Status);
        }
        catch (OperationCanceledException)
        {
            Status = $"⏹ {nome}: cancelado.";
            Log.Add(Status);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException or FormatException)
        {
            Status = $"✖ {nome}: {ex.Message}";
            Log.Add(Status);
        }
        finally
        {
            _relogio.Stop();
            Busy = false;
            Cronometro = "";
            _cancel.Dispose();
            _cancel = null;
            RefreshObjetos();
            Mostrar(Atual);
        }
    }

    /// <summary>Progresso entregue na tela: na hora, se já está nela; senão, posto na fila da tela.</summary>
    private sealed class NaTela(Action<IaProgresso> a) : IProgress<IaProgresso>
    {
        public void Report(IaProgresso value)
        {
            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) a(value);
            else Avalonia.Threading.Dispatcher.UIThread.Post(() => a(value));
        }
    }

    [RelayCommand(CanExecute = nameof(Livre))]
    private Task Idear() => Etapa("Ideação", [IaEtapa.Ideacao], async (orq, ct) => Escolher(await orq.IdearAsync(Pedido, Seed(), Tipo, ct)));

    [RelayCommand(CanExecute = nameof(Livre))]
    private Task Imagens() => Etapa("Imagens", [IaEtapa.Imagens], async (orq, ct) =>
    {
        IaObjeto o = Atual ?? throw new IaException("Faça a Ideação primeiro (ou escolha um objeto já criado).");
        SalvarCampos(o);
        await orq.ImagensAsync(o, ct);
    });

    /// <summary>
    /// Item 60b: a foto da pessoa no lugar das imagens geradas. Com um objeto escolhido, a foto entra nele; sem, vira um
    /// objeto novo (o nome é o pedido escrito ou o nome do arquivo), sem passar pela IA de texto.
    /// </summary>
    [RelayCommand(CanExecute = nameof(Livre))]
    private async Task MinhaFoto()
    {
        string? foto = _a.EscolherFoto == null ? null : await _a.EscolherFoto();
        if (string.IsNullOrEmpty(foto)) return;
        await Etapa("Minha foto", [IaEtapa.Imagens], (orq, ct) =>
        {
            if (Atual is { } o)
            {
                SalvarCampos(o);
                orq.UsarFoto(o, foto);
            }
            else Escolher(orq.DaFoto(foto, Pedido, Tipo));
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Item 60f (📸 Foto → 3D, Ctrl+G): a foto vira um objeto novo e vai direto para a cena aberta. A malha é a da IA de
    /// modelagem escolhida; se ela não está instalada (ou falha), sai o rascunho pela silhueta, avisado. No fim, o que
    /// o objeto custa: os triângulos e a VRAM da textura (4 bits: lado × lado / 2, mais os 32 bytes da paleta).
    /// </summary>
    [RelayCommand(CanExecute = nameof(Livre))]
    private async Task FotoPara3D()
    {
        string? foto = _a.EscolherFoto == null ? null : await _a.EscolherFoto();
        if (string.IsNullOrEmpty(foto)) return;
        await Etapa("Foto → 3D", [IaEtapa.Imagens, IaEtapa.Modelagem], async (orq, ct) =>
        {
            IaObjeto o = Escolher(orq.DaFoto(foto, Pedido, Tipo));
            SalvarCampos(o);
            try
            {
                await orq.ModelarAsync(o, ct);
            }
            catch (Exception ex) when (o.Regra.Modelagem == IaModelagem.Ia && ex is IaException or IOException or System.ComponentModel.Win32Exception)
            {
                Log.Add("⚠ A IA de modelagem não rodou (" + ex.Message + "): vai o rascunho pela silhueta da foto.");
                orq.ModelarSemIa(o);
            }
            List<SceneObject> objs = orq.Montar(o);
            _a.AdicionarNaCena(objs);
            int lado = orq.RegraDe(o).TexturaLado, tris = objs.Sum(x => x.Mesh.Triangles.Count);
            string vram = o.Textura.Length > 0 ? $"; textura {lado}×{lado} de 4 bits = {lado * lado / 2 + 32} bytes de VRAM" : "";
            Log.Add($"📸 {o.Nome} na cena: {tris} triângulos (limite do tipo {orq.RegraDe(o).MaxFaces}){vram}; malha por {(o.MotorModelagem.Length > 0 ? o.MotorModelagem : "modelagem do tipo")}.");
        });
    }

    /// <summary>Item 60b: a malha sem IA (o rascunho pela silhueta inflada da imagem, com a foto como textura).</summary>
    [RelayCommand(CanExecute = nameof(Livre))]
    private Task ModelarSemIa() => Etapa("Modelagem sem IA", [IaEtapa.Modelagem], (orq, ct) =>
    {
        IaObjeto o = Atual ?? throw new IaException("Escolha a foto (ou gere as imagens) primeiro.");
        SalvarCampos(o);
        orq.ModelarSemIa(o);
        Log.Add("⚠ Rascunho: a silhueta da foto inflada (frente e verso), sem a profundidade de verdade. Para a forma real, use 🧊 Gerar a malha (a IA de modelagem) com a mesma foto.");
        return Task.CompletedTask;
    });

    [RelayCommand(CanExecute = nameof(Livre))]
    private Task Modelar() => Etapa("Modelagem", [IaEtapa.Modelagem], async (orq, ct) =>
    {
        IaObjeto o = Atual ?? throw new IaException("Faça a Ideação e as Imagens primeiro.");
        SalvarCampos(o);
        await orq.ModelarAsync(o, ct);
    });

    [RelayCommand(CanExecute = nameof(Livre))]
    private Task Audio() => Etapa("Áudio", [IaEtapa.Audio], async (orq, ct) =>
    {
        IaObjeto o = Atual ?? throw new IaException("Faça a Ideação primeiro.");
        SalvarCampos(o);
        await orq.AudioAsync(o, ct);
    });

    [RelayCommand(CanExecute = nameof(Livre))]
    private Task Montar() => Etapa("Montagem", [], (orq, ct) =>
    {
        IaObjeto o = Atual ?? throw new IaException("Faça a Modelagem primeiro.");
        _a.AdicionarNaCena(orq.Montar(o));
        return Task.CompletedTask;
    });

    [RelayCommand(CanExecute = nameof(Livre))]
    private Task PorNaMao() => Etapa("Pôr na mão", [], (orq, ct) =>
    {
        IaObjeto o = Atual ?? throw new IaException("Faça a Modelagem da arma primeiro.");
        if (o.Regra.Tipo != IaTipo.Arma) throw new IaException("Só uma arma vai para a mão (escolha o tipo Arma).");
        Log.Add(_a.PorNaMao(orq.Montar(o)[0]));
        return Task.CompletedTask;
    });

    [RelayCommand(CanExecute = nameof(Livre))]
    private Task Esteira() => Etapa("Esteira", [IaEtapa.Ideacao, IaEtapa.Imagens, IaEtapa.Modelagem, IaEtapa.Audio], async (orq, ct) =>
    {
        // o que a pessoa escolheu antes de começar (a ficha nova traria os padrões do tipo)
        string medida = Medida;
        int esqueleto = EsqueletoIndex, voz = VozIndex;
        bool pontilhado = Pontilhado, t128 = Textura128;
        IaObjeto o = Escolher(await orq.IdearAsync(Pedido, Seed(), Tipo, ct));
        Medida = medida;
        EsqueletoIndex = esqueleto;
        VozIndex = voz;
        Pontilhado = pontilhado;
        Textura128 = t128;
        SalvarCampos(o);
        await orq.ImagensAsync(o, ct);
        Mostrar(o);
        await orq.ModelarAsync(o, ct);
        Mostrar(o);
        await orq.AudioAsync(o, ct);
    });

    [RelayCommand(CanExecute = nameof(Livre))]
    private Task UsarComoJogador() => Etapa("Usar como jogador", [], (orq, ct) =>
    {
        IaObjeto o = Atual is { Personagem.Length: > 0 } a ? a : throw new IaException("Faça a Modelagem de um personagem por IA primeiro.");
        Log.Add("🎮 O jogador agora é " + o.Nome + ": " + IaHumano.UsarComoJogador(orq.ProjectDir, Path.Combine(orq.PastaDo(o), o.Personagem)));
        return Task.CompletedTask;
    });

    [RelayCommand(CanExecute = nameof(Livre))]
    private Task UsarComoAtor() => Etapa("Usar como ator", [], (orq, ct) =>
    {
        IaObjeto o = Atual is { Personagem.Length: > 0 } a ? a : throw new IaException("Faça a Modelagem de um personagem por IA primeiro.");
        string nome = NomeAtor.Trim().Length > 0 ? NomeAtor.Trim() : o.Pasta;
        string slug = IaHumano.UsarComoAtor(orq.ProjectDir, orq.GlbDeAtor(o), nome);
        Log.Add($"👾 O ator '{slug}' do atores.json agora é {o.Nome} (no Lua: ps2.entidade_ator(n, '{slug}')).");
        return Task.CompletedTask;
    });

    [RelayCommand(CanExecute = nameof(Busy))]
    private void Cancelar() => _cancel?.Cancel();

    [RelayCommand]
    private void Tocar(IaFalaItem? f)
    {
        if (f?.Wav != null) _a.Tocar(f.Wav);
    }

    [RelayCommand]
    private void AbrirPasta()
    {
        if (Atual != null) _a.AbrirPasta(_a.Orquestrador().PastaDo(Atual));
    }

    [RelayCommand]
    private void AtualizarStatus() => RefreshStatus();
}
