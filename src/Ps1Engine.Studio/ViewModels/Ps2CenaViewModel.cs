using System.Collections.ObjectModel;
using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// A aba 🏠 Cena da janela do PS2 (item 49b): cada sala montada vendo, com os objetos do projeto (a Produção IA e a
/// Modelagem 3D) no viewport 3D do Studio (o gizmo, G/R/S, o encaixe e as guias) e as portas. Grava o <c>cena.json</c>
/// (<see cref="Ps2Cena"/>), que vira a <c>cena_sala</c> do jogo. O viewport usa os eixos do Studio (Y para baixo); o jogo,
/// Y para cima: a cena troca o sinal do Y na ida e na volta (como o <c>Ps2Projeto.MalhaDoObjeto</c>).
/// </summary>
public sealed partial class Ps2CenaViewModel : ObservableObject
{
    public string Pasta { get; }
    public ObservableCollection<string> Salas { get; } = [];
    public ObservableCollection<string> Modelos { get; } = [];
    public ObservableCollection<string> Portas { get; } = [];
    public ObservableCollection<string> Luzes { get; } = [];
    /// <summary>Os sons de ambiente da sala (item 49j) e os sons do projeto para escolher.</summary>
    public ObservableCollection<string> Ambientes { get; } = [];
    public ObservableCollection<string> SonsDoProjeto { get; } = [];
    public ObservableCollection<string> Prefabs { get; } = [];
    public static IReadOnlyList<string> TiposAmbiente { get; } = ["zona", "ponto"];
    public static IReadOnlyList<string> ReverbsAmbiente => Ps2Cena.Reverbs;

    /// <summary>A sala aberta no viewport (troca a cada sala escolhida).</summary>
    public SceneDocument Documento { get; private set; } = new();

    /// <summary>O viewport precisa da cena nova (outra sala) ou de redesenhar as portas.</summary>
    public event Action? DocumentoTrocou;
    public event Action? PortasMudaram;

    [ObservableProperty] private int _salaIndex = -1;
    [ObservableProperty] private int _modeloIndex = -1;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemPortaEscolhida))]
    private int _portaIndex = -1;
    [ObservableProperty] private string _nomeSala = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _validacao = "";
    /// <summary>O orçamento da sala aberta contra os limites da engine (item 49e).</summary>
    [ObservableProperty] private string _orcamento = "";
    [ObservableProperty] private string _portaDestino = "";
    [ObservableProperty] private double _portaMinX, _portaMinY, _portaMinZ, _portaMaxX = 1, _portaMaxY = 2, _portaMaxZ = 1;
    [ObservableProperty] private double _chegadaX, _chegadaY, _chegadaZ, _chegadaGiroGraus;
    [ObservableProperty] private double _portaMarca;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemLuzEscolhida))]
    private int _luzIndex = -1;
    [ObservableProperty] private double _luzX, _luzY = 2.5, _luzZ, _luzR = 1, _luzG = 0.9, _luzB = 0.75, _luzAlcance = 6;
    [ObservableProperty] private bool _luzSombra = true;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemAmbienteEscolhido))]
    private int _ambIndex = -1;
    [ObservableProperty] private string _ambTipo = "zona";
    [ObservableProperty] private string _ambSom = "";
    [ObservableProperty] private double _ambX, _ambY, _ambZ, _ambL = 6, _ambA = 3, _ambP = 6, _ambVolume = 80, _ambBorda = 3, _ambAlcance = 12;
    [ObservableProperty] private string _ambReverb = "";
    /// <summary>O viewport mostra a luz pré-calculada como o jogo (com as lâmpadas da sala).</summary>
    [ObservableProperty] private bool _previaLuz = true;

    private readonly List<SalaCena> _salas;
    private List<GastoModelo>? _gastos;
    private readonly Dictionary<string, SceneMesh?> _malhas = new(StringComparer.Ordinal);
    private readonly Dictionary<SceneMesh, string> _modeloDaMalha = new(ReferenceEqualityComparer.Instance);
    private int _aberta = -1;
    private bool _carregandoPorta, _trocandoRotulo;

    public Ps2CenaViewModel(string pasta)
    {
        Pasta = Path.GetFullPath(pasta);
        // 07/11 (A18): o objeto importado ou feito em outra aba aparece na lista sem precisar reabrir
        Ps2Conteudo.Mudou += (p, oque) =>
        {
            if (oque == Ps2Conteudo.Modelos && Ps2Conteudo.Mesma(p, Pasta)) AtualizarModelos();
        };
        foreach (string m in Ps2Projeto.NomesModelos(Pasta)) Modelos.Add(m);
        if (Modelos.Count > 0) ModeloIndex = 0;
        try
        {
            _salas = Ps2Cena.Ler(Pasta);
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
        {
            _salas = [];
            Status = $"✖ O {Ps2Cena.Arquivo} não abre: {e.Message}";
        }
        foreach (SalaCena s in _salas) Salas.Add(s.Nome);
        if (Salas.Count > 0) SalaIndex = 0;
        else Status = Modelos.Count == 0
            ? "O projeto ainda não tem objetos: importe ou faça na aba 🧱 Modelos 3D. Depois, ➕ Nova sala."
            : "Sem salas ainda: ➕ Nova sala.";
        Validar();
        AtualizarPrefabs();
        _fotoGravada = Foto();
    }

    /// <summary>A malha do objeto (eixos do Studio), lida uma vez; null = o objeto não tem malha que dê para mostrar.</summary>
    public SceneMesh? Malha(string modelo)
    {
        if (_malhas.TryGetValue(modelo, out SceneMesh? m)) return m;
        m = CarregarMalha(Pasta, modelo, out string? erro);
        if (erro != null) Status = $"✖ {modelo}: {erro}";
        _malhas[modelo] = m;
        if (m != null) _modeloDaMalha[m] = modelo;
        return m;
    }

    /// <summary>A malha do objeto <paramref name="modelo"/> do projeto (a pasta dele em assets/ia), ou null; erro = o arquivo
    /// que não abriu. A 🏠 Cena e o mapa da aba 👾 Spawns usam.</summary>
    public static SceneMesh? CarregarMalha(string pasta, string modelo, out string? erro)
    {
        erro = null;
        SceneMesh? m = null;
        string ia = IaOrquestrador.PastaIa(pasta);
        if (Directory.Exists(ia))
            foreach (string dir in Directory.GetDirectories(ia).Order(StringComparer.Ordinal))
            {
                try
                {
                    if (!File.Exists(Path.Combine(dir, IaObjeto.FileName)) || IaObjeto.Load(dir) is not { } o || o.Nome != modelo) continue;
                    string arq = Path.Combine(dir, o.Malha);
                    if (o.Malha.Length == 0 || !File.Exists(arq) || o.Malha == IaOrquestrador.ArquivoPersonagem) break;
                    if (o.Malha == Ps2Importar.ArquivoModelo)
                    {
                        var objs = SceneFile.Load(arq);
                        m = objs.Count == 1 ? objs[0].Mesh : null;
                    }
                    else m = IaOrquestrador.LerMalhaDoObjeto(arq, o);
                }
                catch (Exception e) when (e is IOException or System.Text.Json.JsonException or InvalidDataException or FormatException)
                {
                    erro = e.Message;
                }
                break;
            }
        return m;
    }

    private SalaCena? Atual => _aberta >= 0 && _aberta < _salas.Count ? _salas[_aberta] : null;

    partial void OnSalaIndexChanged(int value)
    {
        if (_trocandoRotulo) return;
        GuardarSala();
        AbrirSala(value);
    }

    /// <summary>Monta a sala no viewport: cada objeto com a posição (o Y trocado de sinal), o giro e a escala.</summary>
    private void AbrirSala(int i)
    {
        _aberta = i;
        Documento = new SceneDocument();
        _extrasObj.Clear();
        SalaCena? s = Atual;
        NomeSala = s?.Nome ?? "";
        CarregarAtmosfera(s); // 07/11: a neblina e a lanterna da sala
        int faltou = 0;
        foreach (ObjetoCena o in s?.Objetos ?? [])
        {
            if (Malha(o.Modelo) is not { } m)
            {
                faltou++;
                continue;
            }
            SceneObject so = Documento.Add(m, o.Modelo, new Vector3(o.X, -o.Y, o.Z));
            so.RotationDegrees = new Vector3(0, o.Giro * 180f / MathF.PI, 0);
            so.Scale = new Vector3(o.Escala);
            so.Collision = o.Colide ? CollisionMode.Solido : CollisionMode.Atravessavel;
            if (o.Espalhado) _espalhados.Add(so.Id);
            CarregarExtraObjeto(so, o);
        }
        Documento.DeselectAll();
        if (faltou > 0) Status = $"⚠ {faltou} objeto(s) da sala não têm malha no projeto e não aparecem (continuam no cena.json até você salvar).";
        AtualizarPortas();
        AtualizarLuzes();
        AtualizarSondas();
        AtualizarCameras();
        AtualizarAmbientes();
        AtualizarLogica();
        Documento.Changed += () =>
        {
            _cachePrevia = null; // um objeto mudou: as caixas da sombra também
            _aoPrevia = null;
            AtualizarOrcamento();
        };
        Documento.Changed += AtualizarInstancias; // 07/11 (V4): a lista dos objetos e os campos em números
        Documento.Changed += AplicarTexturas;     // 07/11 (V3): o objeto novo também aparece com a textura
        AplicarTexturas();
        AtualizarInstancias();
        AtualizarOrcamento();
        DocumentoTrocou?.Invoke();
    }

    /// <summary>A sala do viewport de volta para o cena.json (na memória): o Y trocado de sinal, o giro em radianos.</summary>
    private void GuardarSala()
    {
        if (Atual is not { } s) return;
        var objs = new List<ObjetoCena>();
        int torto = 0;
        foreach (SceneObject so in Documento.Objects)
        {
            if (!_modeloDaMalha.TryGetValue(so.Mesh, out string? modelo)) continue;
            Matrix4x4 w = Documento.WorldMatrix(so);
            if (MathF.Abs(so.RotationDegrees.X) > 0.01f || MathF.Abs(so.RotationDegrees.Z) > 0.01f ||
                MathF.Abs(so.Scale.X - so.Scale.Y) > 0.001f || MathF.Abs(so.Scale.X - so.Scale.Z) > 0.001f) torto++;
            ExtraObjetoCena ex = ExtraDoObjeto(so);
            objs.Add(new ObjetoCena
            {
                Modelo = modelo,
                X = w.M41,
                Y = -w.M42,
                Z = w.M43,
                // o giro em volta do eixo vertical e o tamanho, tirados da matriz de mundo (vale também com pai)
                Giro = MathF.Atan2(-w.M13, w.M11),
                Escala = new Vector3(w.M11, w.M12, w.M13).Length(),
                Colide = so.Collision != CollisionMode.Atravessavel,
                Espalhado = EhEspalhado(so),
                RecebeGi = ex.RecebeGi,
                BloqueiaRaio = ex.BloqueiaRaio,
                AbafaSom = ex.AbafaSom,
                AbafaPeso = ex.AbafaPeso,
                MaterialGs = ex.MaterialGs,
                BlinnForca = ex.BlinnForca,
                BlinnBrilho = ex.BlinnBrilho,
                BumpForca = ex.BumpForca,
            });
        }
        s.Objetos = objs;
        if (torto > 0) Status = $"⚠ {torto} objeto(s) girados fora do eixo vertical ou com tamanhos diferentes por eixo: o PS2 só gira em volta do eixo vertical e usa a média do tamanho.";
    }

    [RelayCommand]
    public void NovaSala()
    {
        GuardarSala();
        string nome = $"sala{_salas.Count + 1}";
        while (_salas.Any(s => s.Nome == nome)) nome += "_";
        _salas.Add(new SalaCena { Nome = nome });
        Salas.Add(nome);
        SalaIndex = Salas.Count - 1;
        Validar();
    }

    [RelayCommand]
    public void RenomearSala()
    {
        if (Atual is not { } s) return;
        string novo = NomeSala.Trim();
        if (novo.Length == 0 || _salas.Any(x => x != s && x.Nome == novo))
        {
            Status = "✖ O nome está vazio ou já é de outra sala.";
            return;
        }
        string antigo = s.Nome;
        s.Nome = novo;
        foreach (PortaCena p in _salas.SelectMany(x => x.Portas).Where(p => p.Destino == antigo)) p.Destino = novo; // as portas acompanham
        int i = _aberta;
        _trocandoRotulo = true; // trocar o item tira a seleção da lista por um instante: a sala aberta continua a mesma
        Salas[i] = novo;
        SalaIndex = i;
        _trocandoRotulo = false;
        NomeSala = novo;
        Validar();
    }

    [RelayCommand]
    public void ApagarSala()
    {
        if (Atual is null) return;
        int i = _aberta;
        _salas.RemoveAt(i);
        _aberta = -1; // nada para guardar
        Salas.RemoveAt(i);
        SalaIndex = Salas.Count > 0 ? Math.Min(i, Salas.Count - 1) : -1;
        if (Salas.Count == 0) AbrirSala(-1);
        Validar();
    }

    /// <summary>Põe o objeto escolhido no meio da sala (o jogador o arrasta depois).</summary>
    [RelayCommand]
    public void PorModelo()
    {
        if (Atual is null)
        {
            Status = "✖ Crie uma sala antes (➕ Nova sala).";
            return;
        }
        if (ModeloIndex < 0 || ModeloIndex >= Modelos.Count || Malha(Modelos[ModeloIndex]) is not { } m)
        {
            Status = "✖ Escolha um objeto que tenha malha.";
            return;
        }
        if (Documento.Objects.Count >= Ps2Cena.ObjetosPorSala)
        {
            Status = $"✖ A sala já tem {Ps2Cena.ObjetosPorSala} objetos (o limite da engine).";
            return;
        }
        SceneObject so = Documento.Add(m, Modelos[ModeloIndex], Vector3.Zero);
        so.Collision = CollisionMode.Solido;
        Status = $"{so.Name} na sala: arraste pelo gizmo (ou G para mover, R para girar, S para o tamanho; Shift+Tab liga e desliga o encaixe).";
        Validar();
    }

    /// <summary>
    /// A folhagem (item 8 das ferramentas estilo Blender): grava um tufo de cartões cruzados como objeto do projeto
    /// (<see cref="Ps1Engine.Core.Ps2.Modelagem.Ps2Modelagem.CriarTufo"/>) e o põe na sala uma vez por tufo, no meio da sala,
    /// com o giro e o tamanho de cada um, sem colidir. Devolve null (deu certo) ou o erro.
    /// </summary>
    public string? PorFolhagem(FolhagemOpcoes o, Ps1Engine.Core.Textures.TextureEntry? textura)
    {
        if (Atual is null) return Status = "✖ Crie uma sala antes (➕ Nova sala).";
        List<TufoFolhagem> tufos = Folhagem.Pontos(o);
        int livres = Ps2Cena.ObjetosPorSala - Documento.Objects.Count;
        if (tufos.Count == 0) return Status = "✖ Nenhum tufo.";
        if (tufos.Count > livres)
            return Status = $"✖ Cada tufo é um objeto: a sala tem {Documento.Objects.Count} de {Ps2Cena.ObjetosPorSala} e cabem só mais {livres} tufos.";
        string nome;
        try
        {
            nome = Ps1Engine.Core.Ps2.Modelagem.Ps2Modelagem.CriarTufo(Pasta, o, textura?.Path).Nome;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return Status = "✖ O tufo não foi gravado: " + e.Message;
        }
        if (!Modelos.Contains(nome)) Modelos.Add(nome);
        if (Malha(nome) is not { } m) return Status = $"✖ O tufo {nome} foi gravado mas não abre.";
        foreach (TufoFolhagem t in tufos)
        {
            SceneObject so = Documento.Add(m, nome, new Vector3(t.Pe.X, 0, t.Pe.Z));
            float e = Folhagem.Escala(t, o);
            so.RotationDegrees = new Vector3(0, t.GiroGraus, 0);
            so.Scale = new Vector3(e, e, e);
            so.Collision = CollisionMode.Atravessavel;
        }
        Validar();
        Status = $"🌿 {tufos.Count} tufos de \"{nome}\" na sala ({Folhagem.TriangulosPorTufo(o)} triângulos cada, o jogador passa por eles). Grave a cena para ir ao jogo.";
        return null;
    }

    [RelayCommand]
    public void Duplicar()
    {
        var originais = Documento.SelectedObjects.Select(o => (o.Id, Extra: ExtraDoObjeto(o))).ToList();
        Documento.DuplicateSelected();
        var novos = Documento.SelectedObjects.ToList();
        if (originais.Count > 0 && novos.Count == originais.Count)
        {
            for (int i = 0; i < novos.Count; i++)
                _extrasObj[novos[i].Id] = originais[i].Extra;
        }
    }

    [RelayCommand]
    public void ApagarSelecionados() => Documento.DeleteSelected();

    /// <summary>O selecionado deixa ou não o jogador passar (um tapete, uma luminária no teto).</summary>
    [RelayCommand]
    public void TrocarColisao()
    {
        var sel = Documento.SelectedObjects.ToList();
        if (sel.Count == 0)
        {
            Status = "Para trocar a colisão, clique antes num objeto no viewport.";
            return;
        }
        CollisionMode novo = sel[0].Collision == CollisionMode.Atravessavel ? CollisionMode.Solido : CollisionMode.Atravessavel;
        Documento.SetCollision(sel.Select(o => o.Id), novo);
        Status = novo == CollisionMode.Atravessavel ? "O jogador passa pelo(s) selecionado(s)." : "O(s) selecionado(s) bloqueiam o jogador.";
    }

    // ------------------------------------------------------------------ os prefabs (reescritos em 08/11, DT-452)

    [ObservableProperty] private string _nomePrefab = "";
    [ObservableProperty] private int _prefabIndex = -1;

    /// <summary>Relê os prefabs de prefabs/ do projeto, mantendo o escolhido quando ele continua lá.</summary>
    public void AtualizarPrefabs()
    {
        string? antes = PrefabIndex >= 0 && PrefabIndex < Prefabs.Count ? Prefabs[PrefabIndex] : null;
        Prefabs.Clear();
        foreach (string p in Ps2Prefabs.Listar(Pasta)) Prefabs.Add(p);
        PrefabIndex = antes != null ? Prefabs.IndexOf(antes) : -1;
    }

    /// <summary>O objeto do viewport no espaço do jogo (o mesmo que o GuardarSala grava); null se a malha não é de um objeto do projeto.</summary>
    private ObjetoCena? ObjetoDoJogo(SceneObject so)
    {
        if (!_modeloDaMalha.TryGetValue(so.Mesh, out string? modelo)) return null;
        Matrix4x4 w = Documento.WorldMatrix(so);
        return new ObjetoCena
        {
            Modelo = modelo,
            X = w.M41,
            Y = -w.M42,
            Z = w.M43,
            Giro = MathF.Atan2(-w.M13, w.M11),
            Escala = new Vector3(w.M11, w.M12, w.M13).Length(),
            Colide = so.Collision != CollisionMode.Atravessavel,
        };
    }

    /// <summary>Guarda os objetos escolhidos no viewport como o prefab <paramref name="nome"/> (troca o que já existe com o nome).</summary>
    public bool SalvarPrefab(string? nome)
    {
        string n = (nome ?? "").Trim().ToLowerInvariant();
        if (!Ps2Prefabs.NomeValido(n))
        {
            Status = "✖ Dê um nome ao prefab: de 1 a 31 letras minúsculas, números, _ ou -.";
            return false;
        }
        List<ObjetoCena> grupo = [.. Documento.SelectedObjects.Select(ObjetoDoJogo).OfType<ObjetoCena>()];
        if (grupo.Count == 0)
        {
            Status = "✖ Escolha no viewport os objetos do prefab (Shift+clique junta mais de um).";
            return false;
        }
        try
        {
            Ps2Prefabs.Gravar(Pasta, n, grupo);
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Status = "✖ O prefab não foi gravado: " + e.Message;
            return false;
        }
        AtualizarPrefabs();
        PrefabIndex = Prefabs.IndexOf(n);
        Status = $"📦 Prefab \"{n}\" gravado com {grupo.Count} objeto(s) em {Ps2Prefabs.Pasta}/. Escolha na lista e 📥 Inserir para pôr de novo.";
        return true;
    }

    /// <summary>Põe o prefab na sala aberta com o apoio do grupo no ponto dado (metros, Y para cima), num passo só do Ctrl+Z.</summary>
    public bool InserirPrefab(string nome, double x, double y, double z)
    {
        if (Atual == null)
        {
            Status = "✖ Abra uma sala antes de inserir o prefab.";
            return false;
        }
        List<ObjetoCena> prefab;
        try
        {
            prefab = Ps2Prefabs.Ler(Pasta, nome);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status = "✖ " + e.Message;
            return false;
        }
        int livres = Ps2Cena.ObjetosPorSala - Documento.Objects.Count;
        if (prefab.Count > livres)
        {
            Status = $"✖ O prefab \"{nome}\" tem {prefab.Count} objeto(s) e a sala só tem lugar para mais {Math.Max(0, livres)} (o limite da engine é {Ps2Cena.ObjetosPorSala} por sala).";
            return false;
        }
        var novos = new List<SceneObject>();
        var semMalha = new SortedSet<string>(StringComparer.Ordinal);
        foreach (ObjetoCena o in Ps2Prefabs.Colocar(prefab, (float)x, (float)y, (float)z))
        {
            if (Malha(o.Modelo) is not { } m)
            {
                semMalha.Add(o.Modelo);
                continue;
            }
            novos.Add(new SceneObject
            {
                Name = o.Modelo,
                Mesh = m,
                Position = new Vector3(o.X, -o.Y, o.Z),
                RotationDegrees = new Vector3(0, o.Giro * 180f / MathF.PI, 0),
                Scale = new Vector3(o.Escala),
                Collision = o.Colide ? CollisionMode.Solido : CollisionMode.Atravessavel,
            });
        }
        if (novos.Count == 0)
        {
            Status = $"✖ Nenhum objeto do prefab \"{nome}\" existe mais no projeto ({string.Join(", ", semMalha)}).";
            return false;
        }
        Documento.AddGroup(novos, $"Inserir o prefab {nome}");
        Status = $"📥 Prefab \"{nome}\" posto com {novos.Count} objeto(s)."
            + (semMalha.Count > 0 ? $" ⚠ Sem malha no projeto, ficaram de fora: {string.Join(", ", semMalha)}." : "")
            + " Grave a cena para ir ao jogo.";
        return true;
    }

    [RelayCommand]
    private void SalvarPrefabEscolhido() => SalvarPrefab(NomePrefab);

    /// <summary>Insere o prefab escolhido na lista, com o apoio no meio da sala (0, 0, 0); depois é só mover com G.</summary>
    [RelayCommand]
    private void InserirPrefabEscolhido()
    {
        if (PrefabIndex < 0 || PrefabIndex >= Prefabs.Count)
        {
            Status = Prefabs.Count == 0 ? "✖ O projeto ainda não tem prefab: escolha objetos e 📦 Salvar prefab." : "✖ Escolha um prefab na lista para inserir.";
            return;
        }
        InserirPrefab(Prefabs[PrefabIndex], 0, 0, 0);
    }

    // ------------------------------------------------------------------ as portas

    private void AtualizarPortas()
    {
        Portas.Clear();
        foreach (PortaCena p in Atual?.Portas ?? []) Portas.Add($"→ {p.Destino}{(p.Marca > 0 ? $" (trancada pela marca {p.Marca})" : "")}");
        PortaIndex = Portas.Count > 0 ? 0 : -1;
        PortasMudaram?.Invoke();
    }

    /// <summary>As caixas das portas para o viewport (eixos do Studio: o Y trocado de sinal) e o ponto de chegada.</summary>
    public IEnumerable<(Vector3 Min, Vector3 Max, string Rotulo, Vector3? Chegada)> CaixasPortas()
    {
        foreach (PortaCena p in Atual?.Portas ?? [])
        {
            if (p.Min.Length != 3 || p.Max.Length != 3) continue;
            // a chegada é numa outra sala: aqui só a caixa (o marcador vai no meio do chão dela)
            yield return (new Vector3(p.Min[0], -p.Max[1], p.Min[2]), new Vector3(p.Max[0], -p.Min[1], p.Max[2]), "porta → " + p.Destino, null);
        }
    }

    partial void OnPortaIndexChanged(int value)
    {
        if (_trocandoRotulo) return;
        PortaCena? p = Atual is { } s && value >= 0 && value < s.Portas.Count ? s.Portas[value] : null;
        _carregandoPorta = true;
        PortaDestino = p?.Destino ?? "";
        PortaMinX = p?.Min[0] ?? 0;
        PortaMinY = p?.Min[1] ?? 0;
        PortaMinZ = p?.Min[2] ?? 0;
        PortaMaxX = p?.Max[0] ?? 1;
        PortaMaxY = p?.Max[1] ?? 2;
        PortaMaxZ = p?.Max[2] ?? 1;
        ChegadaX = p?.X ?? 0;
        ChegadaY = p?.Y ?? 0;
        ChegadaZ = p?.Z ?? 0;
        ChegadaGiroGraus = (p?.Giro ?? 0) * 180 / Math.PI;
        PortaMarca = p?.Marca ?? 0;
        PortaChave = p?.Chave ?? 0;
        PortaGastaChave = p?.GastaChave ?? false;
        PortaMsgTrancada = p?.MensagemTrancada ?? "";
        PortaMsgAbriu = p?.MensagemAbriu ?? "";
        PortaFolha = p?.Folha ?? "";
        float[] fl = p is { FolhaLugar.Length: 4 } ? p.FolhaLugar : [0, 0, 0, 0];
        PortaFolhaX = fl[0];
        PortaFolhaY = fl[1];
        PortaFolhaZ = fl[2];
        PortaFolhaGiroGraus = fl[3] * 180 / Math.PI;
        PortaFolhaEscala = p?.FolhaEscala ?? 1;
        PortaDobradicaNoFim = p?.Dobradica == 1;
        PortaAbreAoContrario = p?.Abre == -1;
        _carregandoPorta = false;
    }

    /// <summary>Os campos da porta só ficam ligados com uma porta escolhida na lista (sem ela, mudar não teria onde gravar).</summary>
    public bool TemPortaEscolhida => PortaIndex is >= 0;

    /// <summary>Os campos da porta escolhida de volta para ela (a cada mudança).</summary>
    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        // os campos do item e do gatilho escolhidos voltam para eles (Ps2CenaViewModel.Logica.cs)
        if (e.PropertyName is { } nome && nome != nameof(ItemIndex) && nome != nameof(GatIndex))
        {
            if (nome.StartsWith("Item", StringComparison.Ordinal)) GuardarItem();
            else if (nome.StartsWith("Gat", StringComparison.Ordinal)) GuardarGatilho();
        }
        if (_carregandoPorta || e.PropertyName is null || !e.PropertyName.StartsWith("Porta", StringComparison.Ordinal) && !e.PropertyName.StartsWith("Chegada", StringComparison.Ordinal)) return;
        if (_trocandoRotulo || e.PropertyName == nameof(PortaIndex) || Atual is not { } s || PortaIndex < 0 || PortaIndex >= s.Portas.Count) return;
        PortaCena p = s.Portas[PortaIndex];
        p.Destino = PortaDestino.Trim();
        p.Min = [(float)PortaMinX, (float)PortaMinY, (float)PortaMinZ];
        p.Max = [(float)PortaMaxX, (float)PortaMaxY, (float)PortaMaxZ];
        p.X = (float)ChegadaX;
        p.Y = (float)ChegadaY;
        p.Z = (float)ChegadaZ;
        p.Giro = (float)(ChegadaGiroGraus * Math.PI / 180);
        p.Marca = (int)PortaMarca;
        p.Chave = (int)PortaChave;
        p.GastaChave = PortaGastaChave;
        p.MensagemTrancada = PortaMsgTrancada ?? "";
        p.MensagemAbriu = PortaMsgAbriu ?? "";
        p.Folha = (PortaFolha ?? "").Trim();
        p.FolhaLugar = [(float)PortaFolhaX, (float)PortaFolhaY, (float)PortaFolhaZ, (float)(PortaFolhaGiroGraus * Math.PI / 180)];
        p.FolhaEscala = (float)PortaFolhaEscala;
        p.Dobradica = PortaDobradicaNoFim ? 1 : -1;
        p.Abre = PortaAbreAoContrario ? -1 : 1;
        string rotulo = $"→ {p.Destino}{(p.Marca > 0 ? $" (trancada pela marca {p.Marca})" : "")}{(p.Folha.Length > 0 ? " 🚪" : "")}";
        if (PortaIndex < Portas.Count && Portas[PortaIndex] != rotulo)
        {
            // trocar o item tira a seleção da lista por um instante: a porta continua a mesma e os campos não recarregam
            int i = PortaIndex;
            _trocandoRotulo = true;
            Portas[i] = rotulo;
            PortaIndex = i;
            _trocandoRotulo = false;
        }
        PortasMudaram?.Invoke();
        Validar();
    }

    /// <summary>O objeto é uma porta: o modelo é do tipo Porta ou Portão da Produção IA, ou o nome começa com "porta".</summary>
    private bool EhPorta(SceneObject so)
    {
        if (PortaNaParede.EhPorta(so)) return true;
        if (!_modeloDaMalha.TryGetValue(so.Mesh, out string? modelo) || Ps2PortaRecortada.MalhaDoModelo(Pasta, modelo, out string dir) == null && dir.Length == 0) return false;
        string tipo = Ps1Engine.Core.Producao.IaObjeto.Load(dir).Tipo;
        return tipo is nameof(Ps1Engine.Core.Producao.IaTipo.Porta) or nameof(Ps1Engine.Core.Producao.IaTipo.Portao);
    }

    /// <summary>
    /// A porta que recorta a parede (item 52c, 2.4): a porta escolhida, solta sobre uma parede alinhada, tira o vão da
    /// parede (um modelo novo, só deste objeto, com as caixas de colisão sem o vão), fica no vão atravessável e a sala
    /// ganha a porta para a sala do campo "destino" (ou a primeira outra sala). Um Ctrl+Z volta a parede e a porta da sala
    /// e tira a pasta do modelo novo para a lixeira do projeto (assets/ia_fora), se nenhuma sala nem script usa (DT-211);
    /// o Ctrl+Y traz a mesma pasta de volta.
    /// </summary>
    public bool CortarPortaNaParede()
    {
        if (Atual is not { } s || Documento.Active is not { } porta || !EhPorta(porta)) return false;
        Documento.ExitEditMode();
        SceneObject? parede = PortaNaParede.ParedeSob(Documento, porta);
        if (parede == null || EhPorta(parede) || !_modeloDaMalha.TryGetValue(parede.Mesh, out string? modelo)) return false;
        CorteDaParede? c = PortaNaParede.Cortar(Documento, parede, porta, out string erro);
        if (c == null)
        {
            Status = $"✖ A porta não recortou \"{modelo}\": {erro}.";
            return false;
        }
        string destino = PortaDestino.Trim().Length > 0 && PortaDestino.Trim() != s.Nome ? PortaDestino.Trim() : _salas.FirstOrDefault(x => x != s)?.Nome ?? "";
        string novo, pastaNova;
        try
        {
            (Vector3 lmin, Vector3 lmax) = Ps2PortaRecortada.NoObjeto(c.Vao, Documento.WorldMatrix(parede));
            novo = Ps2PortaRecortada.GravarModelo(Pasta, modelo, parede.Mesh, c.Malha, lmin, lmax, Ps2PortaRecortada.EixoComprimentoLocal(parede.Mesh), out pastaNova);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            Status = "✖ A porta não recortou: " + e.Message;
            return false;
        }
        _malhas[novo] = c.Malha;
        _modeloDaMalha[c.Malha] = novo;
        if (!Modelos.Contains(novo)) Modelos.Add(novo);
        _gastos = null;
        PortaCena? p = destino.Length > 0 ? Ps2PortaRecortada.Porta(c.Vao, destino) : null;
        void Portas_(bool por)
        {
            if (p == null) return;
            if (por && !s.Portas.Contains(p)) s.Portas.Add(p);
            if (!por) s.Portas.Remove(p);
            AtualizarPortas();
            Validar();
        }
        // DT-211: o desfazer tira a pasta do modelo novo (se ninguém usa) e o refazer traz de volta
        var corte = new ModeloDoCorte(novo, pastaNova, c.Malha);
        _cortes.Add(corte);
        Documento.Checkpoint("Porta na parede", new PassoExtra(() =>
        {
            Portas_(false);
            corte.Desfeito = true;
            TirarModeloDoCorte(corte);
        }, () =>
        {
            corte.Desfeito = false;
            VoltarModeloDoCorte(corte);
            Portas_(true);
        }));
        parede.Mesh = c.Malha;
        PortaNaParede.EncaixarPorta(Documento, porta, c.Vao);
        Portas_(true);
        if (p != null) PortaIndex = s.Portas.IndexOf(p);
        Documento.NotifyChanged();
        Status = p == null
            ? $"✔ A porta recortou \"{modelo}\" (o modelo novo \"{novo}\"); sem outra sala, nenhuma porta de troca foi feita."
            : $"✔ A porta recortou \"{modelo}\" (o modelo novo \"{novo}\", com as caixas sem o vão) e a sala ganhou a porta → {p.Destino}. Ctrl+Z desfaz.";
        return true;
    }

    /// <summary>O modelo que um corte de porta gravou (DT-211): o nome, a pasta em assets/ia e, se saiu, o nome na lixeira.</summary>
    private sealed class ModeloDoCorte(string modelo, string pasta, SceneMesh malha)
    {
        public string Modelo { get; } = modelo;
        public string Pasta { get; } = pasta;
        public SceneMesh Malha { get; } = malha;

        /// <summary>O corte está desfeito (o Ctrl+Z voltou a parede inteira).</summary>
        public bool Desfeito { get; set; }

        /// <summary>A pasta foi para assets/ia_fora com este nome (null = continua em assets/ia).</summary>
        public string? NaLixeira { get; set; }
    }

    private readonly List<ModeloDoCorte> _cortes = [];

    /// <summary>O modelo está numa sala do editor: a aberta (pelo viewport) ou outra (pela lista na memória).</summary>
    private bool UsadoNaMemoria(string modelo) =>
        Documento.Objects.Any(o => _modeloDaMalha.TryGetValue(o.Mesh, out string? m) && m == modelo) ||
        _salas.Where(x => x != Atual).Any(x => x.Objetos.Any(o => o.Modelo == modelo));

    /// <summary>Desfeito o corte: a pasta do modelo novo vai para a lixeira do projeto se nenhuma sala nem script usa; se
    /// alguém usa, fica (e o 💾 Salvar confere de novo).</summary>
    private void TirarModeloDoCorte(ModeloDoCorte c)
    {
        if (!c.Desfeito || c.NaLixeira != null || UsadoNaMemoria(c.Modelo) || Ps2PortaRecortada.ModeloUsadoNoDisco(Pasta, c.Modelo)) return;
        try
        {
            c.NaLixeira = Ps2PortaRecortada.TirarModelo(Pasta, c.Pasta);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"⚠ O corte foi desfeito, mas a pasta do modelo \"{c.Modelo}\" não saiu de assets/ia: {e.Message}";
            return;
        }
        Modelos.Remove(c.Modelo);
        _malhas.Remove(c.Modelo);
        _gastos = null;
        Validar();
    }

    /// <summary>Refeito o corte: a pasta do modelo novo volta da lixeira, igual.</summary>
    private void VoltarModeloDoCorte(ModeloDoCorte c)
    {
        if (c.NaLixeira != null)
        {
            try
            {
                Ps2PortaRecortada.VoltarModelo(Pasta, c.NaLixeira, c.Pasta);
                c.NaLixeira = null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Status = $"✖ A pasta do modelo \"{c.Modelo}\" não voltou de assets/{Ps2Previa.PastaFora}: {e.Message}";
                return;
            }
        }
        _malhas[c.Modelo] = c.Malha;
        _modeloDaMalha[c.Malha] = c.Modelo;
        if (!Modelos.Contains(c.Modelo)) Modelos.Add(c.Modelo);
        _gastos = null;
        Validar();
    }

    [RelayCommand]
    public void NovaPorta()
    {
        if (Atual is not { } s)
        {
            Status = "Crie ou escolha uma sala antes de pôr a porta.";
            return;
        }
        string destino = _salas.FirstOrDefault(x => x != s)?.Nome ?? "";
        s.Portas.Add(new PortaCena { Destino = destino, Min = [-0.5f, 0, 4], Max = [0.5f, 2, 4.5f] });
        AtualizarPortas();
        PortaIndex = s.Portas.Count - 1;
        Validar();
    }

    [RelayCommand]
    public void ApagarPorta()
    {
        if (Atual is not { } s || PortaIndex < 0 || PortaIndex >= s.Portas.Count) return;
        s.Portas.RemoveAt(PortaIndex);
        AtualizarPortas();
        Validar();
    }

    // ------------------------------------------------------------------ os sons de ambiente (item 49j)

    private void AtualizarAmbientes()
    {
        // 07/11 (C1): limpar a lista de sons põe nulo no combo do som, e o OnAmbSomChanged gravava o ambiente da sala
        // anterior (o índice ainda antigo) por cima do ambiente de mesmo índice da sala nova; enquanto relê, nada é gravado
        bool antes = _carregandoPorta;
        _carregandoPorta = true;
        try
        {
            AtualizarAmbientesSemGravar();
        }
        finally
        {
            _carregandoPorta = antes;
        }
        PortasMudaram?.Invoke();
    }

    private void AtualizarAmbientesSemGravar()
    {
        SonsDoProjeto.Clear();
        foreach (string s in Ps2Projeto.ListarSons(Pasta)) SonsDoProjeto.Add("sons/" + s);
        Ambientes.Clear();
        foreach (AmbienteCena a in Atual?.Ambientes ?? []) Ambientes.Add(RotuloAmbiente(a));
        AmbIndex = Ambientes.Count > 0 ? 0 : -1;
    }

    private static string RotuloAmbiente(AmbienteCena a) => a.Tipo == "ponto"
        ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"🔊 {a.Som} no ponto ({a.X:0.#}, {a.Y:0.#}, {a.Z:0.#}) até {a.Alcance:0.#} m, volume {a.Volume}")
        : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"🌧 {a.Som} na zona ({a.X:0.#}, {a.Z:0.#}) de {a.L:0.#} x {a.P:0.#} m, volume {a.Volume}{(a.Reverb.Length > 0 ? ", reverb " + a.Reverb : "")}");

    /// <summary>As caixas dos sons de ambiente para o viewport (eixos do Studio: o Y para baixo).</summary>
    public IEnumerable<(Vector3 Min, Vector3 Max, string Rotulo)> CaixasAmbientes()
    {
        foreach (AmbienteCena a in Atual?.Ambientes ?? [])
        {
            if (a.Tipo == "ponto")
            {
                var c = new Vector3(a.X, -a.Y, a.Z);
                yield return (c - new Vector3(0.2f), c + new Vector3(0.2f), "🔊");
            }
            else yield return (new Vector3(a.X - a.L / 2, -(a.Y + a.A), a.Z - a.P / 2), new Vector3(a.X + a.L / 2, -a.Y, a.Z + a.P / 2), "🌧 " + a.Som);
        }
    }

    partial void OnAmbIndexChanged(int value)
    {
        if (_trocandoRotulo) return;
        AmbienteCena? a = Atual is { } s && value >= 0 && value < s.Ambientes.Count ? s.Ambientes[value] : null;
        _carregandoPorta = true;
        AmbTipo = a?.Tipo ?? "zona";
        AmbSom = a?.Som ?? "";
        AmbX = a?.X ?? 0;
        AmbY = a?.Y ?? 0;
        AmbZ = a?.Z ?? 0;
        AmbL = a?.L ?? 6;
        AmbA = a?.A ?? 3;
        AmbP = a?.P ?? 6;
        AmbVolume = a?.Volume ?? 80;
        AmbBorda = a?.Borda ?? 3;
        AmbAlcance = a?.Alcance ?? 12;
        AmbReverb = a?.Reverb ?? "";
        _carregandoPorta = false;
    }

    /// <summary>Os campos da zona de ambiente só ficam ligados com uma zona escolhida na lista.</summary>
    public bool TemAmbienteEscolhido => AmbIndex is >= 0;

    private void GuardarAmbiente()
    {
        if (_carregandoPorta || _trocandoRotulo || Atual is not { } s || AmbIndex < 0 || AmbIndex >= s.Ambientes.Count) return;
        AmbienteCena a = s.Ambientes[AmbIndex];
        a.Tipo = AmbTipo;
        a.Som = (AmbSom ?? "").Trim();
        a.X = (float)AmbX;
        a.Y = (float)AmbY;
        a.Z = (float)AmbZ;
        a.L = (float)AmbL;
        a.A = (float)AmbA;
        a.P = (float)AmbP;
        a.Volume = (int)AmbVolume;
        a.Borda = (float)AmbBorda;
        a.Alcance = (float)AmbAlcance;
        a.Reverb = AmbReverb ?? "";
        string rotulo = RotuloAmbiente(a);
        if (AmbIndex < Ambientes.Count && Ambientes[AmbIndex] != rotulo)
        {
            int i = AmbIndex;
            _trocandoRotulo = true;
            Ambientes[i] = rotulo;
            AmbIndex = i;
            _trocandoRotulo = false;
        }
        PortasMudaram?.Invoke();
        Validar();
    }

    partial void OnAmbTipoChanged(string value) => GuardarAmbiente();
    partial void OnAmbSomChanged(string value) => GuardarAmbiente();
    partial void OnAmbXChanged(double value) => GuardarAmbiente();
    partial void OnAmbYChanged(double value) => GuardarAmbiente();
    partial void OnAmbZChanged(double value) => GuardarAmbiente();
    partial void OnAmbLChanged(double value) => GuardarAmbiente();
    partial void OnAmbAChanged(double value) => GuardarAmbiente();
    partial void OnAmbPChanged(double value) => GuardarAmbiente();
    partial void OnAmbVolumeChanged(double value) => GuardarAmbiente();
    partial void OnAmbBordaChanged(double value) => GuardarAmbiente();
    partial void OnAmbAlcanceChanged(double value) => GuardarAmbiente();
    partial void OnAmbReverbChanged(string value) => GuardarAmbiente();

    /// <summary>Um som de ambiente novo no meio da sala (a zona de 6 x 6 m com o 1º som do projeto).</summary>
    [RelayCommand]
    public void NovoAmbiente()
    {
        if (Atual is not { } s)
        {
            Status = "Crie ou escolha uma sala antes de pôr a zona de ambiente.";
            return;
        }
        if (s.Ambientes.Count >= Ps2Cena.AmbientesPorSala)
        {
            Status = $"✖ A sala já tem {Ps2Cena.AmbientesPorSala} sons de ambiente (o limite da engine).";
            return;
        }
        string som = SonsDoProjeto.FirstOrDefault(x => x.StartsWith("sons/amb_", StringComparison.Ordinal)) ?? SonsDoProjeto.FirstOrDefault() ?? "";
        s.Ambientes.Add(new AmbienteCena { Som = som });
        AtualizarAmbientes();
        AmbIndex = s.Ambientes.Count - 1;
        Status = som.Length == 0
            ? "⚠ O projeto ainda não tem sons: ponha um laço de ambiente em 🔊 Som → 💥 Efeitos e ambiente (🌧 Pôr o laço de ambiente)."
            : "🌧 Som de ambiente na sala: ajuste a zona (o centro, o tamanho e a borda) ou troque para ponto.";
        Validar();
    }

    [RelayCommand]
    public void ApagarAmbiente()
    {
        if (Atual is not { } s || AmbIndex < 0 || AmbIndex >= s.Ambientes.Count) return;
        s.Ambientes.RemoveAt(AmbIndex);
        AtualizarAmbientes();
        Validar();
    }

    // ------------------------------------------------------------------ as lâmpadas (a luz pré-calculada, item 49c)

    private void AtualizarLuzes()
    {
        Luzes.Clear();
        foreach (LuzCena l in Atual?.Luzes ?? []) Luzes.Add(RotuloLuz(l));
        LuzIndex = Luzes.Count > 0 ? 0 : -1;
        _cachePrevia = null;
        _aoPrevia = null;
        PortasMudaram?.Invoke();
    }

    private static string RotuloLuz(LuzCena l) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"💡 ({l.X:0.#}, {l.Y:0.#}, {l.Z:0.#}) alcance {l.Alcance:0.#} m{(l.Sombra ? ", com sombra" : "")}");

    /// <summary>As caixinhas das lâmpadas para o viewport (eixos do Studio).</summary>
    public IEnumerable<(Vector3 Min, Vector3 Max, string Rotulo)> CaixasLuzes()
    {
        foreach (LuzCena l in Atual?.Luzes ?? [])
        {
            var c = new Vector3(l.X, -l.Y, l.Z);
            yield return (c - new Vector3(0.15f), c + new Vector3(0.15f), "💡");
        }
    }

    partial void OnLuzIndexChanged(int value)
    {
        if (_trocandoRotulo) return;
        LuzCena? l = Atual is { } s && value >= 0 && value < s.Luzes.Count ? s.Luzes[value] : null;
        _carregandoPorta = true;
        LuzX = l?.X ?? 0;
        LuzY = l?.Y ?? 2.5;
        LuzZ = l?.Z ?? 0;
        LuzR = l?.R ?? 1;
        LuzG = l?.G ?? 0.9;
        LuzB = l?.B ?? 0.75;
        LuzAlcance = l?.Alcance ?? 6;
        LuzSombra = l?.Sombra ?? true;
        _carregandoPorta = false;
    }

    /// <summary>Os campos da lâmpada só ficam ligados com uma lâmpada escolhida na lista.</summary>
    public bool TemLuzEscolhida => LuzIndex is >= 0;

    private void GuardarLuz()
    {
        if (_carregandoPorta || _trocandoRotulo || Atual is not { } s || LuzIndex < 0 || LuzIndex >= s.Luzes.Count) return;
        LuzCena l = s.Luzes[LuzIndex];
        l.X = (float)LuzX;
        l.Y = (float)LuzY;
        l.Z = (float)LuzZ;
        l.R = (float)LuzR;
        l.G = (float)LuzG;
        l.B = (float)LuzB;
        l.Alcance = (float)LuzAlcance;
        l.Sombra = LuzSombra;
        string rotulo = RotuloLuz(l);
        if (LuzIndex < Luzes.Count && Luzes[LuzIndex] != rotulo)
        {
            int i = LuzIndex;
            _trocandoRotulo = true;
            Luzes[i] = rotulo;
            LuzIndex = i;
            _trocandoRotulo = false;
        }
        _cachePrevia = null;
        _aoPrevia = null;
        PortasMudaram?.Invoke();
        Validar();
    }

    partial void OnLuzXChanged(double value) => GuardarLuz();
    partial void OnLuzYChanged(double value) => GuardarLuz();
    partial void OnLuzZChanged(double value) => GuardarLuz();
    partial void OnLuzRChanged(double value) => GuardarLuz();
    partial void OnLuzGChanged(double value) => GuardarLuz();
    partial void OnLuzBChanged(double value) => GuardarLuz();
    partial void OnLuzAlcanceChanged(double value) => GuardarLuz();
    partial void OnLuzSombraChanged(bool value) => GuardarLuz();
    partial void OnPreviaLuzChanged(bool value) => PortasMudaram?.Invoke();

    /// <summary>Uma lâmpada nova no meio da sala, a 2,5 m do chão (a cor de lâmpada incandescente).</summary>
    [RelayCommand]
    public void NovaLuz()
    {
        if (Atual is not { } s)
        {
            Status = "Crie ou escolha uma sala antes de pôr a lâmpada.";
            return;
        }
        if (s.Luzes.Count >= Ps2LuzAssada.Max)
        {
            Status = $"✖ A sala já tem {Ps2LuzAssada.Max} lâmpadas (o limite da engine).";
            return;
        }
        s.Luzes.Add(new LuzCena());
        AtualizarLuzes();
        LuzIndex = s.Luzes.Count - 1;
        Status = "💡 Lâmpada na sala: ajuste a posição, a cor e o alcance. Com o ps2.luz_neutra() no jogo, fica só esta luz.";
        Validar();
    }

    [RelayCommand]
    public void ApagarLuz()
    {
        if (Atual is not { } s || LuzIndex < 0 || LuzIndex >= s.Luzes.Count) return;
        s.Luzes.RemoveAt(LuzIndex);
        AtualizarLuzes();
        Validar();
    }

    // MJ8 (28/11/2026): as zonas de câmera da sala (fixa ou trilho), escritas como "x y z" (o trilho: "x y z; x y z; ...")
    public ObservableCollection<string> Cameras { get; } = [];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemCameraEscolhida))]
    private int _cameraIndex = -1;
    [ObservableProperty] private int _cameraTipoIndex;
    [ObservableProperty] private string _cameraMin = "", _cameraMax = "", _cameraPontos = "";
    public bool TemCameraEscolhida => CameraIndex >= 0;
    private bool _carregandoCamera;

    private static string Xyz(IEnumerable<float> v) => string.Join(" ", v.Select(x => x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)));

    private static float[]? LerXyz(string texto)
    {
        var r = new List<float>();
        foreach (string p in texto.Replace(';', ' ').Replace(',', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!float.TryParse(p, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v)) return null;
            r.Add(v);
        }
        return [.. r];
    }

    private static string RotuloCamera(CameraCena c) => $"🎥 {c.Tipo}: de {Xyz(c.Min)} até {Xyz(c.Max)}";

    private void AtualizarCameras()
    {
        Cameras.Clear();
        foreach (CameraCena c in Atual?.Cameras ?? []) Cameras.Add(RotuloCamera(c));
        CameraIndex = Cameras.Count > 0 ? 0 : -1;
    }

    partial void OnCameraIndexChanged(int value)
    {
        CameraCena? c = Atual is { } s && value >= 0 && value < s.Cameras.Count ? s.Cameras[value] : null;
        _carregandoCamera = true;
        CameraTipoIndex = c?.Tipo == "trilho" ? 1 : 0;
        CameraMin = c != null ? Xyz(c.Min) : "";
        CameraMax = c != null ? Xyz(c.Max) : "";
        CameraPontos = c == null ? "" : string.Join("; ", c.Pontos.Chunk(3).Select(Xyz));
        _carregandoCamera = false;
    }

    partial void OnCameraTipoIndexChanged(int value) => GuardarCamera();
    partial void OnCameraMinChanged(string value) => GuardarCamera();
    partial void OnCameraMaxChanged(string value) => GuardarCamera();
    partial void OnCameraPontosChanged(string value) => GuardarCamera();

    /// <summary>Grava os campos na zona escolhida; o que não for número fica como estava (a validação diz o resto).</summary>
    private void GuardarCamera()
    {
        if (_carregandoCamera || Atual is not { } s || CameraIndex < 0 || CameraIndex >= s.Cameras.Count) return;
        CameraCena c = s.Cameras[CameraIndex];
        c.Tipo = CameraTipoIndex == 1 ? "trilho" : "fixa";
        if (LerXyz(CameraMin) is { Length: 3 } mn) c.Min = mn;
        if (LerXyz(CameraMax) is { Length: 3 } mx) c.Max = mx;
        if (LerXyz(CameraPontos) is { Length: > 0 } p) c.Pontos = p;
        int i = CameraIndex;
        if (i < Cameras.Count && Cameras[i] != RotuloCamera(c))
        {
            _carregandoCamera = true;
            Cameras[i] = RotuloCamera(c);
            CameraIndex = i;
            _carregandoCamera = false;
        }
        Validar();
    }

    /// <summary>Uma zona de câmera nova: a caixa de 4 x 3 x 4 m no meio da sala e a câmera fixa atrás e acima dela.</summary>
    [RelayCommand]
    public void NovaCamera()
    {
        if (Atual is not { } s)
        {
            Status = "Crie ou escolha uma sala antes de pôr a câmera.";
            return;
        }
        if (s.Cameras.Count >= Ps2Cena.CamerasPorSala)
        {
            Status = $"✖ A sala já tem {Ps2Cena.CamerasPorSala} zonas de câmera (o limite da engine).";
            return;
        }
        s.Cameras.Add(new CameraCena());
        AtualizarCameras();
        CameraIndex = s.Cameras.Count - 1;
        Status = "🎥 Zona de câmera na sala: com o jogador dentro da caixa, a câmera fica no ponto (ou corre pelo trilho).";
        Validar();
    }

    [RelayCommand]
    public void ApagarCamera()
    {
        if (Atual is not { } s || CameraIndex < 0 || CameraIndex >= s.Cameras.Count) return;
        s.Cameras.RemoveAt(CameraIndex);
        AtualizarCameras();
        Validar();
    }

    /// <summary>A prévia está ligada e a sala tem lâmpada (ou o projeto tem a oclusão ligada): o viewport pinta pela conta do jogo.</summary>
    public bool UsaPreviaLuz => PreviaLuz && Atual is { } s && (s.Luzes.Count > 0 || OclusaoLigada);

    /// <summary>A oclusão de ambiente do projeto (item 52a, o "oclusao" do ps2projeto.json).</summary>
    public bool OclusaoLigada => Ps2Projeto.Info(Pasta)?.Oclusao is { Ligada: true };

    // a oclusão de ambiente da prévia (item 52a): os triângulos da sala aberta (no espaço do Studio) e os fatores já feitos
    private Ps1Engine.Core.Luz.OclusaoAmbiente? _aoPrevia;
    private Ps1Engine.Core.Luz.OclusaoParametros _aoPar = Ps1Engine.Core.Luz.OclusaoParametros.Padrao;
    private readonly Dictionary<(Vector3, Vector3), Vector3> _aoFatores = [];

    /// <summary>
    /// O fator da oclusão de ambiente num vértice da prévia (a mesma conta do build, <see cref="Ps2Oclusao"/>, com menos
    /// raios): os triângulos de todos os objetos da sala aberta tapam a luz, com a cor de cada triângulo no rebote.
    /// </summary>
    private Vector3 FatorOclusao(Vector3 w, Vector3 fora)
    {
        if (!OclusaoLigada) return Vector3.One;
        if (_aoPrevia is null)
        {
            _aoFatores.Clear();
            _aoPar = Ps2Projeto.Info(Pasta)?.Oclusao.Parametros() ?? Ps1Engine.Core.Luz.OclusaoParametros.Padrao;
            if (_aoPar.Validar().Count > 0) _aoPar = Ps1Engine.Core.Luz.OclusaoParametros.Padrao;
            // a prévia usa até 16 raios por vértice (o desenho da janela não trava numa sala grande); o build usa os do projeto
            _aoPar = _aoPar with { Raios = Math.Min(_aoPar.Raios, 16) };
            var tris = new List<Ps1Engine.Core.Luz.TrianguloOclusor>();
            foreach (SceneObject o in Documento.Objects)
            {
                if (o.Hidden || o.Mesh.Positions.Count == 0) continue;
                Matrix4x4 m = Documento.WorldMatrix(o);
                foreach (MeshTriangle t in o.Mesh.Triangles)
                    tris.Add(new(Vector3.Transform(o.Mesh.Positions[t.I0], m), Vector3.Transform(o.Mesh.Positions[t.I1], m), Vector3.Transform(o.Mesh.Positions[t.I2], m),
                        new Vector3(t.R, t.G, t.B) / 255f));
            }
            _aoPrevia = new Ps1Engine.Core.Luz.OclusaoAmbiente(tris);
        }
        if (!_aoFatores.TryGetValue((w, fora), out Vector3 f)) _aoFatores[(w, fora)] = f = _aoPrevia.Fator(w, fora, _aoPar);
        return f;
    }

    // as caixas que fazem sombra (no espaço do jogo) e de qual objeto é cada uma; refeitas quando a sala muda
    private (List<(Vector3 Min, Vector3 Max)> Caixas, Dictionary<Guid, int> DoObjeto, List<LampadaPs2> Lampadas, Vector3 Ambiente)? _cachePrevia;
    private readonly Dictionary<SceneMesh, bool> _virar = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// A cor de um vértice na prévia: a mesma conta da engine (<see cref="Ps2LuzAssada"/>) no ponto e na normal levados
    /// para o espaço do jogo (o Y trocado de sinal), com a normal para fora de cada malha escolhida como a engine escolhe
    /// (a maioria das faces).
    /// </summary>
    public Avalonia.Media.Color LuzVertice(ViewportItem item, Vector3 n, Vector3 w, Avalonia.Media.Color cor)
    {
        if (Atual is not { } s) return cor;
        if (_cachePrevia is null)
        {
            var caixas = new List<(Vector3, Vector3)>();
            var doObjeto = new Dictionary<Guid, int>();
            foreach (SceneObject o in Documento.Objects)
            {
                if (o.Hidden || o.Collision == CollisionMode.Atravessavel || o.Mesh.Positions.Count == 0) continue;
                Matrix4x4 m = Documento.WorldMatrix(o);
                Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
                foreach (Vector3 p in o.Mesh.Positions)
                {
                    Vector3 q = Vector3.Transform(p, m);
                    q = new Vector3(q.X, -q.Y, q.Z);
                    mn = Vector3.Min(mn, q);
                    mx = Vector3.Max(mx, q);
                }
                doObjeto[o.Id] = caixas.Count;
                caixas.Add((mn, mx));
            }
            var lamp = s.Luzes.Select(l => new LampadaPs2(new Vector3(l.X, l.Y, l.Z), new Vector3(l.R, l.G, l.B), l.Alcance, l.Sombra)).ToList();
            Vector3 amb = s.Ambiente.Length == 3 ? new Vector3(s.Ambiente[0], s.Ambiente[1], s.Ambiente[2]) : new Vector3(Ps2LuzAssada.AmbientePadrao);
            _cachePrevia = (caixas, doObjeto, lamp, amb);
        }
        var (cx, dono, lampadas, ambiente) = _cachePrevia.Value;
        if (!_virar.TryGetValue(item.Mesh, out bool virar)) _virar[item.Mesh] = virar = ParaDentro(item.Mesh);
        Vector3 fora = virar ? -n : n;
        // sem lâmpada a engine não pinta a luz assada (fica só a oclusão)
        Vector3 luz = lampadas.Count == 0 ? Vector3.One : Ps2LuzAssada.Luz(new Vector3(w.X, -w.Y, w.Z), new Vector3(fora.X, -fora.Y, fora.Z), lampadas, ambiente, cx,
            dono.TryGetValue(item.Id, out int propria) ? propria : -1);
        // a oclusão de ambiente (item 52a) multiplica a cor do vértice antes da luz assada, como o mundo.c
        Vector3 c = Ps2LuzAssada.Pintar(new Vector3(cor.R, cor.G, cor.B) / 255f * FatorOclusao(w, fora), luz);
        return Avalonia.Media.Color.FromRgb((byte)Math.Min(255f, c.X * 255f), (byte)Math.Min(255f, c.Y * 255f), (byte)Math.Min(255f, c.Z * 255f));
    }

    /// <summary>A maioria das faces aponta para dentro (a soma de n·(centro da face − centro da malha) negativa)? A mesma
    /// escolha do Luz_Normais da engine: aí todas viram.</summary>
    private static bool ParaDentro(SceneMesh m)
    {
        if (m.Positions.Count == 0) return false;
        Vector3 centro = Vector3.Zero;
        foreach (Vector3 p in m.Positions) centro += p;
        centro /= m.Positions.Count;
        float soma = 0;
        foreach (MeshTriangle t in m.Triangles)
        {
            Vector3 a = m.Positions[t.I0], b = m.Positions[t.I1], c = m.Positions[t.I2];
            soma += Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3 - centro);
        }
        return soma < 0;
    }

    // ------------------------------------------------------------------ gravar

    /// <summary>O orçamento da sala aberta (item 49e): o que ela usa contra os limites da engine.</summary>
    public List<LinhaOrcamento> LinhasOrcamento()
    {
        if (Atual is not { } s) return [];
        GuardarSala();
        _gastos ??= Ps2Orcamento.Modelos(Pasta);
        List<PontoSpawn> spawns;
        try
        {
            spawns = Ps2Spawns.Ler(Pasta);
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
        {
            spawns = [];
        }
        return Ps2Orcamento.Sala(s, _gastos, spawns, Ps2Projeto.Info(Pasta)?.Tela); // a VRAM pela tela do projeto (DT-113)
    }

    private void AtualizarOrcamento() => Orcamento = string.Join("\n", LinhasOrcamento());

    public void Validar()
    {
        AtualizarOrcamento();
        var (erros, avisos) = Ps2Cena.Validar(_salas, Modelos);
        // GP7 (20/11/2026): o assentamento no terreno e o que fica coberto (a mesma conferência do build)
        if (Pasta.Length > 0 && Directory.Exists(Pasta)) avisos.AddRange(Ps2Projeto.ConferirAssentamento(Pasta, _salas));
        Validacao = string.Join("\n", erros.Select(e => "✖ " + e).Concat(avisos.Select(a => "⚠ " + a)));
    }

    /// <summary>A lista das salas como vai para o cena.json (com a sala aberta do jeito que está no viewport).</summary>
    public List<SalaCena> Cena()
    {
        GuardarSala();
        return [.. _salas];
    }

    private string _fotoGravada = "";

    private string Foto() => System.Text.Json.JsonSerializer.Serialize(Cena());

    /// <summary>Tem mudança na tela que ainda não foi para o disco.</summary>
    public bool TemMudanca => Foto() != _fotoGravada;

    /// <summary>Grava só se mudou (nunca regrava um arquivo igual).</summary>
    public void SalvarSeMudou()
    {
        if (TemMudanca) Salvar();
    }

    /// <summary>As formas prontas (o "Adicionar" do Viewport do PS1): cubo, plano, esfera...</summary>
    public static IReadOnlyList<string> FormasProntas => Ps2Primitivas.Nomes;

    [ObservableProperty] private int _formaIndex;

    /// <summary>Cria a forma escolhida como objeto do projeto e a deixa escolhida na lista, pronta para ➕ Pôr na sala.</summary>
    [RelayCommand]
    private void AdicionarForma()
    {
        if (FormaIndex < 0 || FormaIndex >= FormasProntas.Count)
        {
            Status = "Escolha na lista qual forma pronta criar.";
            return;
        }
        string forma = FormasProntas[FormaIndex];
        string nome = forma;
        for (int i = 2; Modelos.Contains(nome); i++) nome = forma + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
        try
        {
            string criado = Ps2Primitivas.Criar(Pasta, forma, nome);
            AtualizarModelos();
            int i = Modelos.IndexOf(criado);
            if (i >= 0) ModeloIndex = i;
            Status = $"✔ {forma} criado como o objeto '{criado}': ➕ Pôr na sala para usar.";
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {
            Status = $"✖ A forma {forma} não foi criada: {e.Message}";
        }
    }

    /// <summary>Relê a lista de objetos do projeto: um objeto importado ou gerado noutra aba aparece aqui sem reabrir a janela (A7).</summary>
    public void AtualizarModelos()
    {
        var novos = Ps2Projeto.NomesModelos(Pasta).ToList();
        if (novos.SequenceEqual(Modelos)) return;
        string? antes = ModeloIndex >= 0 && ModeloIndex < Modelos.Count ? Modelos[ModeloIndex] : null;
        Modelos.Clear();
        foreach (string m in novos) Modelos.Add(m);
        ModeloIndex = antes != null && novos.Contains(antes) ? novos.IndexOf(antes) : (novos.Count > 0 ? 0 : -1);
        _gastos = null;
        Validar();
    }

    [RelayCommand]
    public void Salvar()
    {
        _fotoGravada = Foto();
        List<SalaCena> salas = Cena();
        var (erros, _) = Ps2Cena.Validar(salas, Modelos);
        Validar();
        try
        {
            Ps2Cena.Salvar(Pasta, salas);
            Ps2Conteudo.Avisar(Pasta, Ps2Conteudo.Salas); // 07/11 (A18): os Spawns e o Grafo veem as salas novas
            // DT-211: o modelo de um corte desfeito que ainda estava em uso sai agora, se ninguém mais usa
            foreach (ModeloDoCorte c in _cortes.Where(x => x.Desfeito && x.NaLixeira == null).ToList()) TirarModeloDoCorte(c);
            Status = erros.Count == 0
                ? $"✔ {salas.Count} sala(s) gravadas no {Ps2Cena.Arquivo}: entram no jogo na próxima compilação (a function cena_sala, antes do entrar_sala)."
                : $"⚠ Gravado, mas com {erros.Count} erro(s): enquanto houver erro, a cena não entra no jogo.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = "✖ Não gravou: " + e.Message;
        }
    }
}
