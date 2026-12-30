using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;

namespace Ps1Engine.Studio.Views;

/// <summary>A aba 🏠 Cena (ver <see cref="Ps2CenaViewModel"/>): o viewport 3D do Studio com a sala aberta e as portas por cima.</summary>
public partial class Ps2CenaPanel : UserControl
{
    private Ps2CenaViewModel? _vm;

    /// <summary>A tela em 4 vistas da sala (Topo, Frente, Direita e a livre).</summary>
    public QuatroVistas Quatro { get; }

    private void OnQuatroVistasClick(object? sender, RoutedEventArgs e) => Quatro.Alternar();

    private void OnFolhagemClick(object? sender, RoutedEventArgs e)
    {
        if (AbrirFolhagem() is not { } w) return;
        if (TopLevel.GetTopLevel(this) is Window dono) w.Show(dono);
        else w.Show();
    }

    /// <summary>
    /// A janela da folhagem (item 8) para a sala aberta: as texturas dos objetos do projeto (o textura.png de cada um) ou
    /// uma imagem aberta na hora; o Pôr na cena grava o tufo e o repete na sala. null sem projeto.
    /// </summary>
    public FolhagemWindow? AbrirFolhagem()
    {
        if (_vm is not { } vm) return null;
        var texturas = new List<Ps1Engine.Core.Textures.TextureEntry>();
        string ia = Ps1Engine.Core.Producao.IaOrquestrador.PastaIa(vm.Pasta);
        if (System.IO.Directory.Exists(ia))
            foreach (string png in System.IO.Directory.GetFiles(ia, "textura.png", System.IO.SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                if (FolhagemWindow.LerImagem(png) is { } t) texturas.Add(t with { Name = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(png)) ?? t.Name });
        return new FolhagemWindow(ps2: true, texturas, [], (o, t, _, _) => vm.PorFolhagem(o, t));
    }

    private void OnMaterialClick(object? sender, RoutedEventArgs e)
    {
        if (AbrirMaterial() is not { } w) return;
        if (TopLevel.GetTopLevel(this) is Window dono) w.Show(dono);
        else w.Show();
    }

    /// <summary>A janela do material (item 7) do objeto escolhido na lista; null sem projeto ou sem objeto.</summary>
    public Ps2MaterialWindow? AbrirMaterial()
    {
        if (_vm is not { } vm || vm.ModeloIndex < 0 || vm.ModeloIndex >= vm.Modelos.Count) return null;
        string modelo = vm.Modelos[vm.ModeloIndex];
        return Ps2MaterialWindow.Abrir(vm.Pasta, modelo, vm.Malha(modelo), () => vm.Status = $"🎨 A textura de '{modelo}' mudou: o próximo build leva a nova.");
    }

    public Ps2CenaPanel()
    {
        InitializeComponent();
        // o PS2 não desenha como o PS1 (sem o tremido nem o pontilhado do PS1): a prévia vai lisa
        Vista.Ps1Preview = false;
        Vista.Dithering = false;
        Vista.EixosPs2 = true;
        Vista.EdicaoMalhaLiberada = false; // 07/11 (C3): a malha do modelo se edita na janela própria, não na sala
        Vista.TextureLookup = n => _vm?.TexturaDe(n); // 07/11 (V3): a textura.png de cada objeto
        Quatro = new QuatroVistas(Vista); // Ctrl+Alt+Q ou o botão ▦ 4 vistas
        DataContextChanged += (_, _) => Ligar(DataContext as Ps2CenaViewModel);
        // a porta solta sobre uma parede alinhada recorta a parede (item 52c)
        Vista.ObjetoSolto += () => _vm?.CortarPortaNaParede();
        // 07/11 (V2): as mensagens do viewport (o desfazer, o encaixe, o aviso do Tab) e o Shift+A
        Vista.StatusMessage += m =>
        {
            if (_vm != null) _vm.Status = m;
        };
        Vista.AddMenuRequested += AbrirMenuAdicionar;
    }

    // ------------------------------------------------------------------ 07/11 (V1, V2): a barra e o Shift+A

    private void OnFerramentaClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string t } || !Enum.TryParse(t, out ViewportTool f)) return;
        Vista.Tool = f;
        Vista.InvalidateVisual();
        Vista.Focus();
        if (_vm != null) _vm.Status = f switch
        {
            ViewportTool.Move => "✥ Mover: arraste a seta do eixo (ou G).",
            ViewportTool.Rotate => "⟳ Girar: no PS2 o objeto gira só em volta do eixo vertical (ou R).",
            ViewportTool.Scale => "⤢ Escalar: o tamanho igual nos 3 eixos (ou S).",
            _ => "🖱 Selecionar: clique num objeto.",
        };
    }

    private void OnSombraClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string t } || !Enum.TryParse(t, out ViewportShading s)) return;
        Vista.Shading = s;
        Vista.InvalidateVisual();
    }

    private void OnVistaPresetClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Button { Tag: string t } && Enum.TryParse(t, out Ps1Engine.Core.Scene.ViewPreset v)) Vista.SetView(v);
    }

    private void OnOrtoClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Vista.ToggleOrthographic();

    private void OnEnquadrarClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Vista.FrameAll();

    private void OnDesfazerClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_vm == null) return;
        _vm.Status = _vm.Documento.Undo() is { } u ? $"Desfeito: {u}" : "Nada para desfazer na sala.";
        Vista.InvalidateVisual();
    }

    private void OnRefazerClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_vm == null) return;
        _vm.Status = _vm.Documento.Redo() is { } r ? $"Refeito: {r}" : "Nada para refazer na sala.";
        Vista.InvalidateVisual();
    }

    /// <summary>Shift+A no viewport: o menu com os objetos do projeto, as formas prontas e os prefabs (como o Blender).</summary>
    private void AbrirMenuAdicionar(Avalonia.Point onde)
    {
        if (_vm is not { } vm) return;
        var menu = new ContextMenu();
        var modelos = new MenuItem { Header = "📦 Objeto do projeto" };
        for (int i = 0; i < vm.Modelos.Count; i++)
        {
            int k = i;
            var mi = new MenuItem { Header = vm.Modelos[i] };
            mi.Click += (_, _) =>
            {
                vm.ModeloIndex = k;
                vm.PorModelo();
            };
            modelos.Items.Add(mi);
        }
        if (vm.Modelos.Count == 0) modelos.Items.Add(new MenuItem { Header = "(nenhum: importe na aba 🧱 Modelos 3D)", IsEnabled = false });
        var formas = new MenuItem { Header = "🔷 Forma pronta" };
        for (int i = 0; i < Ps2CenaViewModel.FormasProntas.Count; i++)
        {
            int k = i;
            var mi = new MenuItem { Header = Ps2CenaViewModel.FormasProntas[i] };
            mi.Click += (_, _) =>
            {
                vm.FormaIndex = k;
                vm.AdicionarFormaCommand.Execute(null);
            };
            formas.Items.Add(mi);
        }
        var prefabs = new MenuItem { Header = "📦 Prefab" };
        for (int i = 0; i < vm.Prefabs.Count; i++)
        {
            int k = i;
            var mi = new MenuItem { Header = vm.Prefabs[i] };
            mi.Click += (_, _) =>
            {
                vm.PrefabIndex = k;
                vm.InserirPrefabEscolhidoCommand.Execute(null);
            };
            prefabs.Items.Add(mi);
        }
        if (vm.Prefabs.Count == 0) prefabs.Items.Add(new MenuItem { Header = "(nenhum: 📦 Salvar prefab)", IsEnabled = false });
        menu.Items.Add(modelos);
        menu.Items.Add(formas);
        menu.Items.Add(prefabs);
        menu.Open(Vista);
    }

    private void Ligar(Ps2CenaViewModel? vm)
    {
        if (_vm != null)
        {
            _vm.DocumentoTrocou -= TrocarCena;
            _vm.PortasMudaram -= DesenharPortas;
            _vm.MundoTrocou -= TrocarCena;
            _vm.IrParaMundo -= IrParaMundo;
        }
        _vm = vm;
        if (vm == null) return;
        vm.DocumentoTrocou += TrocarCena;
        vm.PortasMudaram += DesenharPortas;
        vm.MundoTrocou += TrocarCena;
        vm.IrParaMundo += IrParaMundo;
        TrocarCena();
    }

    private void TrocarCena()
    {
        if (_vm == null) return;
        if (_vm.VerMundo)
        {
            // (DT-403) o mundo do jogo, só para ver: a sala que o script monta e as marcas por cima
            Vista.SomenteVer = true;
            Vista.Scene = _vm.DocumentoMundo;
            Vista.Overlays.Clear();
            Vista.Overlays.AddRange(_vm.MarcasMundo());
            Vista.VertexLight = null;
            if (_vm.DestinosMundo.FirstOrDefault() is { } d) Vista.FrameCaixa(d.Min, d.Max);
            else Vista.FrameAll();
            Vista.InvalidateVisual();
            return;
        }
        Vista.SomenteVer = false;
        Vista.Scene = _vm.Documento;
        DesenharPortas();
        if (_vm.Documento.Objects.Count > 0) Vista.FrameAll();
    }

    private void IrParaMundo(System.Numerics.Vector3 min, System.Numerics.Vector3 max)
    {
        Vista.FrameCaixa(min, max);
        Vista.InvalidateVisual();
    }

    private void DesenharPortas()
    {
        if (_vm == null || _vm.VerMundo) return; /* (no mundo do jogo, as marcas são as do script) */
        Vista.Overlays.Clear();
        foreach (var (min, max, rotulo, chegada) in _vm.CaixasPortas())
            Vista.Overlays.Add(new Studio.ViewportOverlay(min, max, Color.FromRgb(0xF9, 0xE2, 0xAF), rotulo, chegada));
        foreach (var (min, max, rotulo) in _vm.CaixasLuzes())
            Vista.Overlays.Add(new Studio.ViewportOverlay(min, max, Color.FromRgb(0xFA, 0xB3, 0x87), rotulo));
        foreach (var (min, max, rotulo) in _vm.CaixasSondas())
            Vista.Overlays.Add(new Studio.ViewportOverlay(min, max, Color.FromRgb(0xA6, 0xE3, 0xA1), rotulo));
        foreach (var (min, max, rotulo) in _vm.CaixasAmbientes())
            Vista.Overlays.Add(new Studio.ViewportOverlay(min, max, Color.FromRgb(0x89, 0xDC, 0xEB), rotulo));
        foreach (var (min, max, rotulo) in _vm.CaixasLogica())
            Vista.Overlays.Add(new Studio.ViewportOverlay(min, max, Color.FromRgb(0xCB, 0xA6, 0xF7), rotulo));
        // a prévia da luz pré-calculada (item 49c): a conta do jogo no viewport, quando a sala tem lâmpada
        Vista.VertexLight = _vm.UsaPreviaLuz ? _vm.LuzVertice : null;
        Vista.InvalidateVisual();
    }

    // ------------------------------------------------------------------ o mapa de calor do robô de QA (item 52a)

    private bool _roboTrocando;

    private void OnRoboClick(object? sender, RoutedEventArgs e) => DesenharRobo(true);

    private void OnRoboSalaMudou(object? sender, SelectionChangedEventArgs e)
    {
        if (!_roboTrocando) DesenharRobo(true);
    }

    /// <summary>
    /// Os pontos do robô (o cache/robo_qa.txt que o gate ps2 grava) da sala escolhida, como ladrilhos no chão do viewport.
    /// As salas montadas pelo Lua (o Farol) não estão no cena.json: aparecem só os ladrilhos, na posição do jogo.
    /// </summary>
    internal void DesenharRobo(bool enquadrar)
    {
        Vista.MapaCalor.Clear();
        if (_vm == null || RoboCheck.IsChecked != true)
        {
            RoboText.Text = "";
            Vista.InvalidateVisual();
            return;
        }
        List<RoboPonto> pontos = Ps2Robo.Ler(RoboQa.Linhas(_vm.Pasta));
        List<string> salas = [.. pontos.Select(p => p.Sala).Distinct()];
        _roboTrocando = true;
        try
        {
            string? antes = RoboSalaCombo.SelectedItem as string;
            if (!salas.SequenceEqual(RoboSalaCombo.Items.OfType<string>()))
            {
                RoboSalaCombo.Items.Clear();
                foreach (string s in salas) RoboSalaCombo.Items.Add(s);
            }
            string? aberta = _vm.SalaIndex >= 0 && _vm.SalaIndex < _vm.Salas.Count ? _vm.Salas[_vm.SalaIndex] : null;
            RoboSalaCombo.SelectedItem = antes != null && salas.Contains(antes) ? antes : aberta != null && salas.Contains(aberta) ? aberta : salas.FirstOrDefault();
        }
        finally
        {
            _roboTrocando = false;
        }
        if (RoboSalaCombo.SelectedItem is not string sala)
        {
            RoboText.Text = $"Nenhum ponto em {RoboQa.Caminho(_vm.Pasta)}: rode o gate (python tools/verify/verify.py ps2).";
            Vista.InvalidateVisual();
            return;
        }
        List<RoboPonto> daSala = [.. pontos.Where(p => p.Sala == sala)];
        Vista.MapaCalor.AddRange(Studio.Viewport3DControl.MarcasDoRobo(daSala, p => p.Falhas > 0 ? $"{p.Medida:0.0} ms {p.Motivos}" : ""));
        int verdes = daSala.Count(p => p.Nivel == CalorNivel.Verde), amarelos = daSala.Count(p => p.Nivel == CalorNivel.Amarelo);
        RoboText.Text = $"{sala}: {daSala.Count} ponto(s): {verdes} verde(s), {amarelos} amarelo(s), {daSala.Count - verdes - amarelos} vermelho(s); pior quadro {daSala.Max(p => p.Medida):0.0} ms.";
        if (enquadrar) Vista.FrameMapaCalor();
        Vista.InvalidateVisual();
    }

    /// <summary>ES8 (29/11): o registro com as linhas PRDS do projeto (o do ps2client ou o do pendrive); null = nenhum.</summary>
    internal static string? RegistroTelemetria(string pasta) =>
        new[] { Path.Combine(pasta, "build", "ps2engine.log"), Path.Combine(pasta, "build", "REGISTRO.TXT") }.FirstOrDefault(File.Exists);

    private List<RoboPonto> _telem = [];
    private bool _telemTrocando;

    private void OnTelemClick(object? sender, RoutedEventArgs e) => DesenharTelemetria();

    /// <summary>ES8: os pontos da telemetria da sala aberta na Cena no mapa de calor, e a lista dos eventos de todas as salas.</summary>
    internal void DesenharTelemetria()
    {
        if (_vm == null) return;
        if (TelemCheck.IsChecked != true)
        {
            TelemEventos.Items.Clear();
            TelemText.Text = "";
            Vista.MapaCalor.Clear();
            Vista.InvalidateVisual();
            return;
        }
        RoboCheck.IsChecked = false; // o mapa é um só
        string? reg = RegistroTelemetria(_vm.Pasta);
        _telem = reg == null ? [] : Ps2Robo.LerTelemetria(File.ReadLines(reg));
        _telemTrocando = true;
        try
        {
            TelemEventos.Items.Clear();
            foreach (RoboPonto p in _telem.Where(p => p.Falhas > 0))
                TelemEventos.Items.Add($"{p.Sala}: {p.Motivos} ({p.Lugar.X:0.0}; {p.Lugar.Z:0.0}){(p.Medida > 0 ? $" {p.Medida:0.0} ms" : "")}");
        }
        finally
        {
            _telemTrocando = false;
        }
        string? sala = _vm.SalaIndex >= 0 && _vm.SalaIndex < _vm.Salas.Count ? _vm.Salas[_vm.SalaIndex] : null;
        List<RoboPonto> daSala = [.. _telem.Where(p => p.Sala == sala)];
        Vista.MapaCalor.Clear();
        Vista.MapaCalor.AddRange(Studio.Viewport3DControl.MarcasDoRobo(daSala, p => p.Falhas > 0 ? p.Motivos : ""));
        int eventos = _telem.Count(p => p.Falhas > 0);
        TelemText.Text = reg == null
            ? "Sem registro com as linhas PRDS em build/ (rode a versão de teste do jogo com o ps2client ou copie o REGISTRO.TXT do pendrive)."
            : $"{Path.GetFileName(reg)}: {_telem.Count - eventos} posição(ões) e {eventos} evento(s); {daSala.Count} ponto(s) na sala {sala ?? "?"}.";
        if (daSala.Count > 0) Vista.FrameMapaCalor();
        Vista.InvalidateVisual();
    }

    /// <summary>ES8: o evento escolhido abre a sala dele na Cena e enquadra o ponto.</summary>
    private void OnTelemEvento(object? sender, SelectionChangedEventArgs e)
    {
        if (_telemTrocando || _vm == null || TelemEventos.SelectedIndex < 0) return;
        RoboPonto[] eventos = [.. _telem.Where(p => p.Falhas > 0)];
        if (TelemEventos.SelectedIndex >= eventos.Length) return;
        RoboPonto ev = eventos[TelemEventos.SelectedIndex];
        int k = _vm.Salas.IndexOf(ev.Sala);
        if (k >= 0 && k != _vm.SalaIndex)
        {
            int escolhido = TelemEventos.SelectedIndex;
            _vm.SalaIndex = k;
            DesenharTelemetria();
            _telemTrocando = true;
            TelemEventos.SelectedIndex = escolhido;
            _telemTrocando = false;
        }
        var meio = new System.Numerics.Vector3(1.5f, 1.5f, 1.5f);
        Vista.FrameCaixa(ev.Lugar - meio, ev.Lugar + meio);
        Vista.InvalidateVisual();
    }
}
