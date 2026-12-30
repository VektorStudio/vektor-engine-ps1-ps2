using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Sprites;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>Um quadro do sprite na tela (a miniatura e o número).</summary>
public sealed record SpriteQuadroItem(int Index, Bitmap Miniatura, string Legenda);

/// <summary>
/// A aba 🎭 Sprites do PS1 (22/10, o 2º item de "tudo dentro da engine"): a tela do <c>ps1cli sprite</c>. Lista os sprites
/// do projeto (<c>assets/sprites/&lt;nome&gt;/</c>, um atlas cada, até <see cref="Ps1Sprites.MaxAtlas"/>), mostra os quadros e a
/// animação, e monta os quadros sem programa de fora: quadro vazio para desenhar no editor de pixel art, imagens do PC
/// (recortar o fundo, encaixar ou pixelar numa paleta, contorno), fatiar uma folha, a animação simples de um quadro, a
/// ordem e o <c>sprite.json</c> (altura, quadros por segundo, modo). A regra é a do Core (<see cref="SpriteFerramentas"/>,
/// <see cref="SpriteAtlas"/>), a mesma da linha de comando. A tela é Views/SpritesPanel.axaml.
/// </summary>
public sealed partial class SpritesViewModel : ObservableObject
{
    private readonly Func<string> _projectDir;
    private List<ImagemRgba> _quadros = [];

    /// <summary>
    /// A aba aberta pela janela do PS2: os limites e os textos são os do PS2 (até <see cref="Ps2Sprites.MaxAtlas"/> atlas,
    /// sempre de 8 bits) e o sprite entra no mundo pelo script (ps2.sprite), não pelas salas do rooms.json.
    /// </summary>
    public bool Ps2 { get; init; }
    public bool MostraSalas => !Ps2;
    private string NomeConsole => Ps2 ? "PS2" : "PS1";
    private int MaxAtlas => Ps2 ? Ps2Sprites.MaxAtlas : Ps1Sprites.MaxAtlas;
    /// <summary>No PS2 todo atlas vira 8 bits (paleta de 256 cores, Ps2Sprites); no PS1, só até o lado de 8 bits.</summary>
    private bool OitoBits(int lado) => Ps2 || lado <= Ps1Sprites.Lado8Bits;
    public string DicaPs2 { get; } = $"No PS2 o sprite entra no mundo pelo script: ps2.sprite(\"nome\", x, y, z [, altura]), com o pé no ponto dado; some na troca de sala. Cada pasta vira um atlas de 8 bits (paleta de 256 cores); o jogo leva até {Ps2Sprites.MaxAtlas} atlas.";

    public ObservableCollection<string> Sprites { get; } = [];
    public ObservableCollection<SpriteQuadroItem> Quadros { get; } = [];

    public string[] Modos { get; } = ["cilindrico", "esferico"];
    public string[] Ancoras { get; } = ["baixo", "centro", "cima"];
    public string[] Animacoes { get; } = ["sobe", "amassa", "pisca"];

    [ObservableProperty] private string? _escolhido;
    [ObservableProperty] private int _quadroEscolhido = -1;
    [ObservableProperty] private string _novoNome = "";
    // o sprite.json
    [ObservableProperty] private double _alturaMetros = 1;
    [ObservableProperty] private double _fps = 8;
    [ObservableProperty] private string _modo = "cilindrico";
    // as imagens que entram
    [ObservableProperty] private double _largura = 32;
    [ObservableProperty] private double _altura = 32;
    [ObservableProperty] private bool _recortarFundo = true;
    [ObservableProperty] private double _tolerancia = 28;
    [ObservableProperty] private bool _pixelar = true;
    [ObservableProperty] private double _cores = 15;
    [ObservableProperty] private bool _contorno;
    [ObservableProperty] private string _ancora = "baixo";
    [ObservableProperty] private string _animacao = "sobe";
    // de um modelo 3D (.glb): as direções e os quadros por animação
    [ObservableProperty] private bool _oitoDirecoes = true;
    [ObservableProperty] private double _quadros3d = 4;

    [ObservableProperty] private string _info = "";
    [ObservableProperty] private string _status = "";

    /// <summary>O quadro da animação na prévia (o temporizador da tela troca pelo <see cref="Fps"/>).</summary>
    [ObservableProperty] private Bitmap? _previa;

    private int _quadroPrevia;

    // ---- pôr na sala (o "sprites" das salas do rooms.json)
    public ObservableCollection<string> Salas { get; } = [];
    public ObservableCollection<string> NaSala { get; } = [];
    [ObservableProperty] private int _salaIndex = -1;
    [ObservableProperty] private int _naSalaIndex = -1;
    [ObservableProperty] private double _posX;
    [ObservableProperty] private double _posY;
    [ObservableProperty] private double _posZ;
    // FR3 (20/11/2026): o resto do sprite da sala (WorldSpriteDef): a altura (0 = a do atlas), o quadro inicial, o fps
    // (-1 = o do atlas, 0 = parado) e a frente (graus no chão; escolhe a direção num atlas de 8 direções)
    [ObservableProperty] private double _salaAltura;
    [ObservableProperty] private double _salaQuadro;
    [ObservableProperty] private double _salaFps = -1;
    [ObservableProperty] private double _salaFrente;

    /// <summary>
    /// As salas abertas no Studio (o grafo da janela, que regrava o rooms.json) e o aviso de que mudaram. Sem a janela
    /// (testes, a aba solta), o rooms.json do projeto é lido e gravado direto.
    /// </summary>
    public Func<IReadOnlyList<(uint Id, string Nome, List<WorldSpriteDef> Sprites)>>? SalasDoJogo { get; set; }
    public Action? SalasMudaram { get; set; }

    /// <summary>A tela abre o editor de pixel art com este quadro (a janela é da View).</summary>
    public event Action<PixelArtViewModel>? PedirPixelArt;

    public SpritesViewModel(Func<string> projectDir)
    {
        _projectDir = projectDir;
    }

    private string Pasta(string nome) => Path.Combine(_projectDir(), "assets", "sprites", nome);

    /// <summary>Relê a lista de sprites do projeto.</summary>
    [RelayCommand]
    public void Ler()
    {
        string raiz = Path.Combine(_projectDir(), "assets", "sprites");
        string? antes = Escolhido;
        Sprites.Clear();
        if (Directory.Exists(raiz))
        {
            foreach (string d in Directory.GetDirectories(raiz).Order(StringComparer.Ordinal)) Sprites.Add(Path.GetFileName(d));
        }
        Escolhido = antes != null && Sprites.Contains(antes) ? antes : Sprites.FirstOrDefault();
        if (Escolhido == null) Abrir(null);
    }

    partial void OnEscolhidoChanged(string? value) => Abrir(value);

    private void Abrir(string? nome)
    {
        _quadros = [];
        if (nome != null && Directory.Exists(Pasta(nome)))
        {
            try
            {
                _quadros = [.. Directory.GetFiles(Pasta(nome), "*.png").Order(StringComparer.Ordinal).Select(ImagemRgba.Abrir)];
            }
            catch (InvalidDataException e)
            {
                Status = "✖ " + e.Message;
            }
            var avisos = new List<string>();
            SpriteInfo i = SpriteInfo.Ler(Pasta(nome), avisos);
            AlturaMetros = i.Altura;
            Fps = i.Fps;
            Modo = i.Modo;
            if (avisos.Count > 0) Status = "⚠ " + string.Join(" ", avisos);
        }
        QuadroEscolhido = _quadros.Count > 0 ? 0 : -1;
        Atualizar();
    }

    /// <summary>Um sprite novo (a pasta vazia; os quadros entram pelos botões).</summary>
    [RelayCommand]
    private void NovoAcao() => Novo();

    public bool Novo()
    {
        string nome = NovoNome.Trim().ToLowerInvariant();
        if (nome.Length == 0 || nome.Length > 24 || !nome.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_'))
        {
            Status = "✖ Nome do sprite: letras minúsculas sem acento, números ou _ (até 24).";
            return false;
        }
        if (Directory.Exists(Pasta(nome)))
        {
            Status = $"✖ Já existe o sprite '{nome}'.";
            return false;
        }
        Directory.CreateDirectory(Pasta(nome));
        new SpriteInfo { Altura = (float)AlturaMetros, Fps = (int)Fps, Modo = Modo }.Gravar(Pasta(nome));
        NovoNome = "";
        Ler();
        Escolhido = nome;
        Status = $"✔ Sprite '{nome}' criado. Ponha quadros: um quadro vazio para desenhar, ou imagens do PC.";
        return true;
    }

    // ---------------------------------------------------------------- quadros

    /// <summary>Um quadro vazio do tamanho escolhido, aberto no editor de pixel art.</summary>
    [RelayCommand]
    public void QuadroVazio()
    {
        if (Escolhido == null) return;
        int w = Math.Clamp((int)Largura, 1, SpriteAtlas.LadoMax), h = Math.Clamp((int)Altura, 1, SpriteAtlas.LadoMax);
        var novos = new List<ImagemRgba>(_quadros) { ImagemRgba.Vazia(w, h) };
        if (!Gravar(novos)) return;
        QuadroEscolhido = _quadros.Count - 1;
        Desenhar();
    }

    /// <summary>Abre o quadro escolhido no editor de pixel art; ao salvar, a aba relê.</summary>
    [RelayCommand]
    public void Desenhar()
    {
        if (Escolhido == null || QuadroEscolhido < 0 || QuadroEscolhido >= _quadros.Count) return;
        string png = Path.Combine(Pasta(Escolhido), $"quadro_{QuadroEscolhido:00}.png");
        int q = QuadroEscolhido;
        // os PNG da pasta com outros nomes (feitos fora): regrava como quadro_NN.png, na mesma ordem e iguais
        if (!File.Exists(png) && !Gravar([.. _quadros])) return;
        var vm = PixelArtViewModel.DoQuadro(_projectDir(), png, _quadros[q].Largura, _quadros[q].Altura, _ =>
        {
            Abrir(Escolhido);
            QuadroEscolhido = Math.Min(q, _quadros.Count - 1);
        });
        PedirPixelArt?.Invoke(vm);
    }

    /// <summary>Imagens do PC no fim do sprite: recortar o fundo e encaixar (ou pixelar) no tamanho escolhido.</summary>
    public void AdicionarImagens(IEnumerable<string> arquivos)
    {
        if (Escolhido == null) return;
        try
        {
            var novos = new List<ImagemRgba>(_quadros);
            int n = 0;
            foreach (string arq in arquivos)
            {
                novos.Add(Preparar(ImagemRgba.Abrir(arq)));
                n++;
            }
            if (Gravar(novos)) Status = $"✔ {n} imagem(ns) entraram no sprite '{Escolhido}'.";
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or IOException)
        {
            Status = "✖ " + e.Message;
        }
    }

    /// <summary>Uma folha de sprites (vários quadros numa imagem) cortada em quadros do tamanho escolhido.</summary>
    public void FatiarFolha(string arquivo)
    {
        if (Escolhido == null) return;
        try
        {
            ImagemRgba folha = ImagemRgba.Abrir(arquivo);
            if (RecortarFundo) folha = SpriteFerramentas.Recortar(folha, (int)Tolerancia);
            List<ImagemRgba> partes = SpriteFerramentas.Fatiar(folha, (int)Largura, (int)Altura);
            if (partes.Count == 0)
            {
                Status = $"✖ Nenhum quadro de {(int)Largura}×{(int)Altura} com desenho na folha.";
                return;
            }
            if (Gravar([.. _quadros, .. partes])) Status = $"✔ A folha deu {partes.Count} quadro(s) de {(int)Largura}×{(int)Altura}.";
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or IOException)
        {
            Status = "✖ " + e.Message;
        }
    }

    /// <summary>
    /// Os sprites de um modelo 3D (.glb com esqueleto): o Studio desenha cada animação em 8 direções (ou 2, de lado) no
    /// tamanho do quadro de cima, com as cores e o contorno de cima (o <see cref="SpriteDesenho3d"/>, sem o Blender). Cada
    /// animação e direção vira um sprite (&lt;nome&gt;_&lt;animação&gt;_d0 ... d7). Devolve quantos sprites.
    /// </summary>
    public int GerarDeModelo(string glb)
    {
        string nome = NovoNome.Trim().ToLowerInvariant();
        if (nome.Length == 0) nome = new string([.. Path.GetFileNameWithoutExtension(glb).ToLowerInvariant().Where(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_')]);
        if (nome.Length == 0 || nome.Length > 24 || !nome.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_'))
        {
            Status = "✖ Nome do sprite: letras minúsculas sem acento, números ou _ (até 24).";
            return 0;
        }
        try
        {
            var o = new Render3dOpcoes(OitoDirecoes ? 8 : 2, Math.Clamp((int)Quadros3d, 1, 32), Math.Clamp((int)Largura, 4, 256), Math.Clamp((int)Altura, 4, 256),
                Pixelar ? Math.Clamp((int)Cores, 1, 255) : null, Contorno, Fps: Math.Clamp((int)Fps, 0, 60));
            List<Render3dSprite> feitos = SpriteDesenho3d.Gerar(glb, _projectDir(), nome, o);
            NovoNome = "";
            Ler();
            Escolhido = feitos.Count > 0 ? Path.GetFileName(feitos[0].Pasta) : Escolhido;
            int atlas = Sprites.Count(s => Directory.Exists(Pasta(s)) && Directory.GetFiles(Pasta(s), "*.png").Length > 0);
            Status = $"✔ {feitos.Count} sprite(s) de {Path.GetFileName(glb)} ({feitos.Select(f => f.Anim).Distinct().Count()} animação(ões) × {(OitoDirecoes ? 8 : 2)} direções), desenhados no Studio."
                + (atlas > MaxAtlas ? $" ⚠ O projeto tem {atlas} sprites: o {NomeConsole} aceita {MaxAtlas} atlas e os de sobra ficam de fora (use 2 direções ou menos animações)." : "");
            return feitos.Count;
        }
        catch (Exception e) when (e is ArgumentException or InvalidDataException or IOException)
        {
            Status = "✖ " + e.Message;
            return 0;
        }
    }

    /// <summary>A animação simples do quadro escolhido (sobe, amassa, pisca): ele vira 4 quadros, no mesmo lugar.</summary>
    [RelayCommand]
    public void Animar()
    {
        if (QuadroEscolhido < 0 || QuadroEscolhido >= _quadros.Count) return;
        int q = QuadroEscolhido;
        var novos = new List<ImagemRgba>(_quadros);
        novos.RemoveAt(q);
        novos.InsertRange(q, SpriteFerramentas.QuadrosSimples(_quadros[q], 4, Animacao));
        if (Gravar(novos)) Status = $"✔ O quadro {q} virou a animação \"{Animacao}\" de 4 quadros ({q} a {q + 3}).";
    }

    [RelayCommand]
    public void RemoverQuadro()
    {
        if (QuadroEscolhido < 0 || QuadroEscolhido >= _quadros.Count) return;
        int q = QuadroEscolhido;
        var novos = new List<ImagemRgba>(_quadros);
        novos.RemoveAt(q);
        if (novos.Count == 0)
        {
            foreach (string f in Directory.GetFiles(Pasta(Escolhido!), "*.png")) File.Delete(f);
            Abrir(Escolhido);
            Status = "O sprite ficou sem quadros (o build ignora a pasta vazia).";
            return;
        }
        if (Gravar(novos)) QuadroEscolhido = Math.Min(q, _quadros.Count - 1);
    }

    [RelayCommand]
    public void QuadroAntes() => Mover(-1);

    [RelayCommand]
    public void QuadroDepois() => Mover(1);

    private void Mover(int d)
    {
        int q = QuadroEscolhido, alvo = q + d;
        if (q < 0 || alvo < 0 || alvo >= _quadros.Count) return;
        var novos = new List<ImagemRgba>(_quadros);
        (novos[q], novos[alvo]) = (novos[alvo], novos[q]);
        if (Gravar(novos)) QuadroEscolhido = alvo;
    }

    /// <summary>Grava o sprite.json (altura, quadros por segundo, modo).</summary>
    [RelayCommand]
    public void SalvarAjustes()
    {
        if (Escolhido == null) return;
        new SpriteInfo { Altura = (float)AlturaMetros, Fps = (int)Fps, Modo = Modo }.Gravar(Pasta(Escolhido));
        var avisos = new List<string>();
        SpriteInfo.Ler(Pasta(Escolhido), avisos);
        Status = avisos.Count > 0 ? "⚠ " + string.Join(" ", avisos) : $"✔ {SpriteInfo.Arquivo} de '{Escolhido}' salvo.";
    }

    private ImagemRgba Preparar(ImagemRgba im)
    {
        if (RecortarFundo) im = SpriteFerramentas.Recortar(im, (int)Tolerancia);
        int w = (int)Largura, h = (int)Altura;
        return Pixelar ? SpriteFerramentas.Pixelar(im, w, h, (int)Cores is >= 1 and <= 255 ? (int)Cores : 15, Contorno)
            : SpriteFerramentas.Encaixar(im, w, h, Ancora);
    }

    /// <summary>Os quadros vão para a pasta (o Core confere antes se o atlas monta; se não monta, nada muda).</summary>
    private bool Gravar(List<ImagemRgba> quadros)
    {
        try
        {
            SpriteFerramentas.GravarNoProjeto(_projectDir(), Escolhido!, quadros);
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or IOException)
        {
            Status = "✖ Não mudou nada: " + e.Message;
            return false;
        }
        _quadros = quadros;
        Atualizar();
        return true;
    }

    // ---------------------------------------------------------------- pôr na sala

    private (IReadOnlyList<(uint Id, string Nome, List<WorldSpriteDef> Sprites)> Lista, Action Salvar)? Mundo()
    {
        if (SalasDoJogo != null) return (SalasDoJogo(), SalasMudaram ?? (() => { }));
        string arq = WorldFile.PathIn(_projectDir());
        if (!File.Exists(arq)) return null;
        WorldFile w = WorldFile.Load(arq);
        return ([.. w.Rooms.Select(r => (r.Id, r.Name, r.Sprites))], () => w.Save(arq));
    }

    /// <summary>Relê as salas do jogo e onde este sprite está posto.</summary>
    [RelayCommand]
    public void LerSalas()
    {
        int antes = SalaIndex;
        Salas.Clear();
        var m = Mundo();
        if (m == null) return;
        foreach (var (id, nome, _) in m.Value.Lista) Salas.Add($"Sala {id}: {nome}");
        SalaIndex = antes >= 0 && antes < Salas.Count ? antes : Salas.Count > 0 ? 0 : -1;
        LerNaSala();
    }

    partial void OnSalaIndexChanged(int value) => LerNaSala();

    private void LerNaSala()
    {
        NaSala.Clear();
        var m = Mundo();
        if (m == null || SalaIndex < 0 || SalaIndex >= m.Value.Lista.Count) return;
        foreach (WorldSpriteDef d in m.Value.Lista[SalaIndex].Sprites)
        {
            NaSala.Add(string.Create(CultureInfo.InvariantCulture, $"{d.Atlas} em ({d.Pos[0]:0.##}, {d.Pos[1]:0.##}, {d.Pos[2]:0.##}) m") + Detalhes(d));
        }
    }

    private static string Detalhes(WorldSpriteDef d)
    {
        var partes = new List<string>();
        if (d.Altura > 0) partes.Add(string.Create(CultureInfo.InvariantCulture, $"{d.Altura:0.##} m de altura"));
        if (d.Quadro != 0) partes.Add($"quadro {d.Quadro}");
        if (d.Fps >= 0) partes.Add(d.Fps == 0 ? "parado" : $"{d.Fps} fps");
        if (d.Frente != 0) partes.Add(string.Create(CultureInfo.InvariantCulture, $"frente {d.Frente:0.#}°"));
        return partes.Count == 0 ? "" : " (" + string.Join(", ", partes) + ")";
    }

    /// <summary>Escolher um sprite da lista "nesta sala" traz para os campos o que ele tem gravado.</summary>
    partial void OnNaSalaIndexChanged(int value)
    {
        var m = Mundo();
        if (m == null || SalaIndex < 0 || SalaIndex >= m.Value.Lista.Count) return;
        var lista = m.Value.Lista[SalaIndex].Sprites;
        if (value < 0 || value >= lista.Count) return;
        WorldSpriteDef d = lista[value];
        PosX = d.Pos[0];
        PosY = d.Pos[1];
        PosZ = d.Pos[2];
        SalaAltura = d.Altura;
        SalaQuadro = d.Quadro;
        SalaFps = d.Fps;
        SalaFrente = d.Frente;
    }

    private string? ConferirCampos()
    {
        if (!double.IsFinite(SalaAltura) || SalaAltura is < 0 or > 20) return "a altura vai de 0 (a do atlas) a 20 m";
        if (SalaQuadro < 0 || SalaQuadro != Math.Floor(SalaQuadro)) return "o quadro é um número inteiro a partir de 0";
        if (SalaFps < -1 || SalaFps > 60 || SalaFps != Math.Floor(SalaFps)) return "o fps vai de -1 (o do atlas) a 60; 0 = parado";
        if (!double.IsFinite(SalaFrente) || SalaFrente is < -360 or > 360) return "a frente vai de -360 a 360 graus";
        return null;
    }

    private void PreencherCampos(WorldSpriteDef d)
    {
        d.Pos = [(float)PosX, (float)PosY, (float)PosZ];
        d.Altura = (float)SalaAltura;
        d.Quadro = (int)SalaQuadro;
        d.Fps = (int)SalaFps;
        d.Frente = (float)SalaFrente;
    }

    /// <summary>Grava os campos (o pé, a altura, o quadro, o fps e a frente) no sprite escolhido na lista "nesta sala".</summary>
    [RelayCommand]
    private void MudarNaSalaAcao() => MudarNaSala();

    public bool MudarNaSala()
    {
        var m = Mundo();
        if (m == null || SalaIndex < 0 || SalaIndex >= m.Value.Lista.Count) return false;
        var lista = m.Value.Lista[SalaIndex].Sprites;
        if (NaSalaIndex < 0 || NaSalaIndex >= lista.Count)
        {
            Status = "✖ Escolha um sprite na lista \"Nesta sala\".";
            return false;
        }
        if (ConferirCampos() is string erro)
        {
            Status = "✖ Não mudou nada: " + erro + ".";
            return false;
        }
        int i = NaSalaIndex;
        PreencherCampos(lista[i]);
        m.Value.Salvar();
        LerNaSala();
        NaSalaIndex = i;
        Status = $"✔ '{lista[i].Atlas}' mudou na {Salas[SalaIndex]}. O próximo build (F5) leva para o jogo.";
        return true;
    }

    /// <summary>Põe o sprite escolhido na sala, com o pé no ponto dado (metros, o sistema dos portais).</summary>
    [RelayCommand]
    private void PorNaSalaAcao() => PorNaSala();

    public bool PorNaSala()
    {
        var m = Mundo();
        if (Escolhido == null || m == null || SalaIndex < 0 || SalaIndex >= m.Value.Lista.Count)
        {
            Status = "✖ Escolha um sprite e uma sala do jogo.";
            return false;
        }
        var lista = m.Value.Lista[SalaIndex].Sprites;
        if (lista.Count >= Ps1Sprites.MaxPorSala)
        {
            Status = $"✖ A sala já tem {Ps1Sprites.MaxPorSala} sprites (o máximo do PS1).";
            return false;
        }
        if (ConferirCampos() is string erro)
        {
            Status = "✖ Não mudou nada: " + erro + ".";
            return false;
        }
        var novo = new WorldSpriteDef { Atlas = Escolhido };
        PreencherCampos(novo);
        lista.Add(novo);
        m.Value.Salvar();
        LerNaSala();
        Status = string.Create(CultureInfo.InvariantCulture, $"✔ '{Escolhido}' posto na {Salas[SalaIndex]} em ({PosX:0.##}, {PosY:0.##}, {PosZ:0.##}) m. O próximo build (F5) leva para o jogo.");
        return true;
    }

    /// <summary>Tira da sala o sprite escolhido na lista "nesta sala".</summary>
    [RelayCommand]
    public void TirarDaSala()
    {
        var m = Mundo();
        if (m == null || SalaIndex < 0 || SalaIndex >= m.Value.Lista.Count) return;
        var lista = m.Value.Lista[SalaIndex].Sprites;
        if (NaSalaIndex < 0 || NaSalaIndex >= lista.Count) return;
        string nome = lista[NaSalaIndex].Atlas;
        lista.RemoveAt(NaSalaIndex);
        m.Value.Salvar();
        LerNaSala();
        Status = $"✔ '{nome}' saiu da {Salas[SalaIndex]}.";
    }

    // ---------------------------------------------------------------- tela

    private void Atualizar()
    {
        Quadros.Clear();
        for (int i = 0; i < _quadros.Count; i++)
        {
            Quadros.Add(new SpriteQuadroItem(i, Bitmap(_quadros[i], Math.Max(1, 64 / Math.Max(_quadros[i].Largura, _quadros[i].Altura))),
                $"{i}: {_quadros[i].Largura}×{_quadros[i].Altura}"));
        }
        if (QuadroEscolhido >= _quadros.Count) QuadroEscolhido = _quadros.Count - 1;
        _quadroPrevia = 0;
        Previa = _quadros.Count > 0 ? Bitmap(_quadros[0], 4) : null;
        Info = DescreverAtlas();
    }

    private string DescreverAtlas()
    {
        int total = Sprites.Count(s => Directory.Exists(Pasta(s)) && Directory.GetFiles(Pasta(s), "*.png").Length > 0);
        string conta = $"{total} de {MaxAtlas} sprites com quadros no projeto (cada um é um atlas).";
        if (_quadros.Count == 0) return conta + " Este ainda não tem quadros.";
        try
        {
            SpriteAtlas a = SpriteAtlas.Montar([.. _quadros.Select(q => (q.Largura, q.Altura, q.Px))]);
            bool oito = OitoBits(a.Lado);
            int cores = a.Pixels.Where(p => p.A != 0).Select(p => (p.R >> 3, p.G >> 3, p.B >> 3)).Distinct().Count();
            int max = oito ? 255 : 15;
            return string.Create(CultureInfo.InvariantCulture,
                $"{_quadros.Count} quadro(s) num atlas de {a.Lado}×{a.Lado}; no {NomeConsole} vai em {(oito ? 8 : 4)} bits (até {max} cores + o transparente). " +
                $"Cores no {NomeConsole}: {cores}{(cores > max ? $" (o build reduz para {max})" : "")}. {conta}");
        }
        catch (InvalidDataException e)
        {
            return "✖ O atlas não monta: " + e.Message;
        }
    }

    /// <summary>Avança a prévia um quadro (o temporizador da tela chama, a cada 1/Fps s).</summary>
    public void PassoPrevia()
    {
        if (_quadros.Count == 0) return;
        _quadroPrevia = (_quadroPrevia + 1) % _quadros.Count;
        Previa = Bitmap(_quadros[_quadroPrevia], 4);
    }

    /// <summary>O quadro ampliado (vizinho mais perto), com o transparente em xadrez.</summary>
    public static WriteableBitmap Bitmap(ImagemRgba im, int escala)
    {
        int w = im.Largura * escala, h = im.Altura * escala;
        var bmp = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using ILockedFramebuffer fb = bmp.Lock();
        var linha = new int[w];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                RgbaColor c = im[x / escala, y / escala];
                linha[x] = c.A < 128 ? (((x / 4 + y / 4) & 1) == 0 ? unchecked((int)0xFF45475A) : unchecked((int)0xFF313244))
                    : unchecked((int)0xFF000000) | c.R << 16 | c.G << 8 | c.B;
            }
            System.Runtime.InteropServices.Marshal.Copy(linha, 0, fb.Address + y * fb.RowBytes, w);
        }
        return bmp;
    }
}
