using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Luz;
using Ps1Engine.Core.World;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// DS12 (20/11/2026, docs/STUDIO_LACUNAS_PS1.md): a sub-aba 🌄 Céu, mar e luz do 🗺 Mundo do PS1. Dá tela ao que o build e
/// o runtime já liam do rooms.json e só se mudava à mão:
/// <list type="bullet">
/// <item>por sala: o céu (<see cref="WorldSkyDef"/>), o mar (<see cref="WorldSeaDef"/>), os limites da subdivisão
/// (luzExtraMax, arestaTextura) e o terreno, mostrado com a conferência da regra 19;</item>
/// <item>no jogo todo: a luz assada completa (<see cref="LuzAssadaOpcao"/>), a oclusão, a suavização e os quads.</item>
/// </list>
/// Grava direto no rooms.json só esses campos; o 🗺 Grafo de Salas guarda os dele e preserva estes do disco
/// (WorldFile.PreservarDoDisco). As validações são as do Core.
/// </summary>
public sealed class Ps1SalaAvancadaPanel : UserControl
{
    private readonly Func<string> _pasta;
    private WorldFile? _w;
    private int _sala = -1;
    private bool _carregando;

    private readonly ComboBox _salas = new() { Name = "SalaAvSalasCombo", MinWidth = 260 };
    private readonly CheckBox _ceu = Caixa("SalaAvCeuBox", "Céu nesta sala");
    private readonly NumericUpDown[] _topo = Cor("SalaAvCeuTopo"), _meio = Cor("SalaAvCeuMeio");
    private readonly CheckBox _meioAuto = Caixa("SalaAvCeuMeioAuto", "Meio automático (a média do alto e do horizonte)");
    private readonly NumericUpDown _estrelas = N("SalaAvEstrelas", 0, WorldSkyDef.MaxEstrelas, 1, "0"), _brilho = N("SalaAvBrilho", 1, 255, 5, "0"), _semente = N("SalaAvSemente", 0, 65535, 1, "0");
    private readonly CheckBox _mar = Caixa("SalaAvMarBox", "Mar nesta sala");
    private readonly NumericUpDown[] _area = [N("SalaAvMarX0", -31, 31, 0.5m, "0.#"), N("SalaAvMarZ0", -31, 31, 0.5m, "0.#"), N("SalaAvMarX1", -31, 31, 0.5m, "0.#"), N("SalaAvMarZ1", -31, 31, 0.5m, "0.#")];
    private readonly NumericUpDown _nivel = N("SalaAvMarNivel", -16, 16, 0.1m, "0.##");
    private readonly ComboBox _paleta = new() { Name = "SalaAvMarPaleta", ItemsSource = new[] { "escuro", "ciano" }, MinWidth = 110 };
    private readonly CheckBox _espuma = Caixa("SalaAvMarEspuma", "Espuma por cima");
    private readonly NumericUpDown _corrX = N("SalaAvMarCorrX", -4, 4, 0.1m, "0.##"), _corrZ = N("SalaAvMarCorrZ", -4, 4, 0.1m, "0.##");
    private readonly NumericUpDown _extraMax = N("SalaAvExtraMax", -1, 1000, 5, "0"), _aresta = N("SalaAvAresta", 0, 32, 0.5m, "0.##");
    private readonly TextBlock _terreno = new() { Name = "SalaAvTerrenoText", TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    // GP11 (20/11/2026): o terreno por regra (WorldTerrenoGerador)
    private readonly NumericUpDown _terSemente = N("SalaAvTerSemente", 0, 2000000000, 1, "0"), _terMorros = N("SalaAvTerMorros", 0, 7, 0.1m, "0.0#"),
        _terEscala = N("SalaAvTerEscala", 2, 100, 1, "0"), _terBarranco = N("SalaAvTerBarranco", 0, 5, 0.1m, "0.0#"), _terLargBarranco = N("SalaAvTerLargBarranco", 0, 30, 1, "0"),
        _terLargEstrada = N("SalaAvTerLargEstrada", 1, 20, 0.5m, "0.#");
    private readonly TextBox _terEstrada = new() { Name = "SalaAvTerEstrada", Watermark = "-20,0; 0,4; 20,0", MinWidth = 300 };

    private readonly CheckBox _luz = Caixa("MundoLuzAssadaBox", "Luz assada (sombras e rebatimento calculados no PC)");
    private readonly NumericUpDown _luzRaios = N("MundoLuzRaios", 16, 1024, 16, "0"), _luzReb = N("MundoLuzRebatimentos", 0, 4, 1, "0"), _luzAlcance = N("MundoLuzAlcance", 0.5m, 32, 0.5m, "0.#");
    private readonly NumericUpDown _luzRaioOc = N("MundoLuzRaioOclusao", 0.05m, 10, 0.05m, "0.##"), _luzForcaOc = N("MundoLuzForcaOclusao", 0, 1, 0.05m, "0.##"), _luzForcaReb = N("MundoLuzForcaRebote", 0, 2, 0.05m, "0.##");
    private readonly CheckBox _luzSub = Caixa("MundoLuzSubdividir", "Dividir os triângulos onde a luz muda depressa");
    private readonly NumericUpDown _luzTol = N("MundoLuzTolerancia", 0.01m, 1, 0.01m, "0.##"), _luzArestaMin = N("MundoLuzArestaMin", 0.05m, 4, 0.05m, "0.##"), _luzNiveis = N("MundoLuzNiveis", 1, 4, 1, "0"), _luzExtra = N("MundoLuzExtraMax", 0, 200, 5, "0");
    private readonly CheckBox _oc = Caixa("MundoOclusaoBox", "Oclusão de ambiente (sem a luz assada, que já a inclui)");
    private readonly NumericUpDown _ocRaio = N("MundoOcRaio", 0.05m, 10, 0.05m, "0.##"), _ocRaios = N("MundoOcRaios", 8, 1024, 8, "0"), _ocForca = N("MundoOcForca", 0, 1, 0.05m, "0.##"), _ocRebote = N("MundoOcRebote", 0, 1, 0.05m, "0.##");
    private readonly CheckBox _suave = Caixa("MundoSuavizacaoBox", "Suavizar a luz entre as faces");
    private readonly NumericUpDown _suaveAng = N("MundoSuavizacaoAngulo", 1, 180, 5, "0");
    private readonly CheckBox _quads = Caixa("MundoQuadsBox", "Juntar os triângulos do mesmo plano em quads (LC2)");
    private readonly TextBlock _problemas = new() { Name = "SalaAvProblemasText", TextWrapping = TextWrapping.Wrap, FontSize = 12 };

    /// <summary>A última mensagem (vai para o rodapé da janela).</summary>
    public event Action<string>? StatusMudou;

    /// <summary>O mundo como está na tela (os testes conferem por aqui).</summary>
    public WorldFile? Mundo
    {
        get
        {
            Guardar();
            return _w;
        }
    }

    public Ps1SalaAvancadaPanel(Func<string> pasta)
    {
        _pasta = pasta;
        Name = "Ps1SalaAvancadaRaiz";
        var p = new StackPanel { Margin = new Thickness(8), Spacing = 6, MaxWidth = 1000, HorizontalAlignment = HorizontalAlignment.Left };
        p.Children.Add(Dica("O que o build já lê do rooms.json e antes só mudava à mão. Grava só estes campos; o 🗺 Grafo de Salas guarda os dele e preserva estes."));
        p.Children.Add(Linha("Sala:", _salas));

        p.Children.Add(Titulo("🌌 O céu"));
        p.Children.Add(_ceu);
        p.Children.Add(Linha("Cor do alto (R G B, 0 a 255):", _topo));
        p.Children.Add(_meioAuto);
        p.Children.Add(Linha("Cor do meio (a nuvem acesa):", _meio));
        p.Children.Add(Linha("Estrelas, brilho e semente:", _estrelas, _brilho, _semente));
        p.Children.Add(Dica("O horizonte é sempre a cor da neblina da sala. Com chuva ou neve, as estrelas não aparecem. Regra 19: a sala com céu é de fora e precisa de terreno com relevo."));

        p.Children.Add(Titulo("🌊 O mar"));
        p.Children.Add(_mar);
        p.Children.Add(Linha("Área x0 z0 x1 z1 (m, até 31 do centro):", _area));
        p.Children.Add(Linha("Nível (m) e paleta:", _nivel, _paleta));
        p.Children.Add(_espuma);
        p.Children.Add(Linha("Correnteza x z (m/s):", _corrX, _corrZ));
        p.Children.Add(Dica("A água do PS1 é opaca, com a textura de 32x32 refeita a cada quadro pela engine."));

        p.Children.Add(Titulo("🔺 A subdivisão desta sala"));
        p.Children.Add(Linha("Teto de triângulos a mais (%; -1 = o do jogo):", _extraMax));
        p.Children.Add(Linha("Aresta máxima com textura (m; 0 = não divide):", _aresta));

        p.Children.Add(Titulo("⛰ O terreno desta sala"));
        p.Children.Add(_terreno);
        p.Children.Add(Dica("🎲 Gerar por regra (GP11): os morros, o barranco junto do limite da sala, a estrada e o chão no nível das portas. Gera junto o terreno dos pés e a malha do chão (\"Chao (gerado)\" na cena da sala), com o mesmo corte: o chão que se vê é o chão em que se pisa. A mesma semente dá o mesmo terreno."));
        p.Children.Add(Linha("Semente, morros (m), largura dos morros (m):", _terSemente, _terMorros, _terEscala));
        p.Children.Add(Linha("Barranco no limite (m) e a faixa dele (m):", _terBarranco, _terLargBarranco));
        p.Children.Add(Linha("Estrada (\"x,z; x,z\" em m) e a largura (m):", _terEstrada, _terLargEstrada));
        var gerar = new Button { Name = "SalaAvGerarTerrenoBotao", Content = "🎲 Gerar o terreno desta sala" };
        gerar.Classes.Add("acao");
        gerar.Click += (_, _) => GerarTerreno();
        p.Children.Add(gerar);

        p.Children.Add(Titulo("💡 A luz do jogo todo"));
        p.Children.Add(_luz);
        p.Children.Add(Linha("Raios, rebatimentos, alcance (m):", _luzRaios, _luzReb, _luzAlcance));
        p.Children.Add(Linha("Sombra de contato: raio, força; força do rebatimento:", _luzRaioOc, _luzForcaOc, _luzForcaReb));
        p.Children.Add(_luzSub);
        p.Children.Add(Linha("Tolerância, aresta mínima (m), níveis, teto (%):", _luzTol, _luzArestaMin, _luzNiveis, _luzExtra));
        p.Children.Add(_oc);
        p.Children.Add(Linha("Raio (m), raios, força, rebote:", _ocRaio, _ocRaios, _ocForca, _ocRebote));
        p.Children.Add(_suave);
        p.Children.Add(Linha("Ângulo de corte (graus):", _suaveAng));
        p.Children.Add(_quads);
        p.Children.Add(Dica("Os quads ficam desligados até o PS1 desenhar o quad e o gate de sala mostrar o ganho (LC2)."));

        p.Children.Add(_problemas);
        var gravar = new Button { Name = "SalaAvGravarBotao", Content = "💾 Gravar no rooms.json", Background = Tema.Pincel(Tema.Azul), Foreground = Tema.Pincel(Tema.Fundo0) };
        gravar.Classes.Add("acao");
        gravar.Click += (_, _) => Gravar();
        p.Children.Add(gravar);
        Content = new ScrollViewer { Content = p };
        _salas.SelectionChanged += (_, _) => TrocarSala();
        _ceu.IsCheckedChanged += (_, _) => MostrarTerreno();
        var padrao = new WorldTerrenoReceita();
        _terSemente.Value = padrao.Semente;
        _terMorros.Value = (decimal)padrao.Morros;
        _terEscala.Value = (decimal)padrao.EscalaMorros;
        _terBarranco.Value = (decimal)padrao.Barranco;
        _terLargBarranco.Value = (decimal)padrao.LarguraBarranco;
        _terLargEstrada.Value = (decimal)padrao.LarguraEstrada;
        Ler();
    }

    /// <summary>GP11: a receita da tela (a estrada em texto, como a do PS2: "x,z; x,z").</summary>
    public WorldTerrenoReceita ReceitaTerreno() => new()
    {
        Semente = (int)(_terSemente.Value ?? 1), Morros = F(_terMorros), EscalaMorros = F(_terEscala), Barranco = F(_terBarranco),
        LarguraBarranco = F(_terLargBarranco), LarguraEstrada = F(_terLargEstrada),
        Estrada = WorldTerrenoGerador.EstradaDeTexto(_terEstrada.Text ?? ""),
    };

    /// <summary>
    /// GP11: gera o terreno da sala escolhida pelos limites dela (o BoundsMin/Max em x e z) e pelas portas (os portais),
    /// grava o terreno no rooms.json e o chão na cena da sala, e mostra o resultado com a regra 19. Devolve o que foi feito.
    /// </summary>
    public WorldTerrenoGerado? GerarTerreno()
    {
        Guardar();
        if (_w == null || _sala < 0 || _sala >= _w.Rooms.Count) { Avisar("✕ Escolha a sala."); return null; }
        WorldRoomDef r = _w.Rooms[_sala];
        WorldTerrenoReceita rec;
        try { rec = ReceitaTerreno(); }
        catch (FormatException e) { Avisar("✕ Estrada: " + e.Message); return null; }
        WorldTerrenoGerado g;
        try
        {
            g = WorldTerrenoGerador.Gerar(rec, r.BoundsMin[0], r.BoundsMin[2], r.BoundsMax[0], r.BoundsMax[2], WorldTerrenoGerador.PortasDaSala(_w, r.Id));
            WorldTerrenoGerador.Gravar(_pasta(), r.Id, g);
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Avisar("✕ O terreno não foi gerado: " + e.Message);
            return null;
        }
        r.Terreno = g.Terreno;
        MostrarTerreno();
        Avisar($"✓ Terreno da sala {r.Id}: {g.Terreno.Nx} x {g.Terreno.Nz} placas, {g.Desnivel:0.00} m de desnível, encosta de {g.Inclinacao:0} graus; o chão foi para a cena da sala "
            + "(reabra a sala no 🎮 Viewport 3D para ver; o alinhador assenta o resto)." + string.Concat(g.Avisos.Select(a => " ⚠ " + a)));
        return g;
    }

    private static CheckBox Caixa(string nome, string texto) => new() { Name = nome, Content = texto };

    private static NumericUpDown N(string nome, decimal min, decimal max, decimal passo, string f) =>
        new() { Name = nome, Minimum = min, Maximum = max, Increment = passo, FormatString = f, Width = 100 };

    private static NumericUpDown[] Cor(string nome) => [N(nome + "R", 0, 255, 1, "0"), N(nome + "G", 0, 255, 1, "0"), N(nome + "B", 0, 255, 1, "0")];

    private static TextBlock Titulo(string t) => new() { Text = t, FontWeight = FontWeight.Bold, FontSize = 15, Foreground = Tema.Pincel(Tema.Azul), Margin = new Thickness(0, 8, 0, 0) };

    private static TextBlock Dica(string t)
    {
        var d = new TextBlock { Text = t };
        d.Classes.Add("dica");
        return d;
    }

    private static StackPanel Linha(string rotulo, params Control[] c)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        s.Children.Add(new TextBlock { Text = rotulo, VerticalAlignment = VerticalAlignment.Center, MinWidth = 300 });
        foreach (Control x in c) s.Children.Add(x);
        return s;
    }

    private static void Por(NumericUpDown[] n, IReadOnlyList<int>? v)
    {
        for (int i = 0; i < 3; i++) n[i].Value = v != null && i < v.Count ? v[i] : 0;
    }

    private static int[] Tirar(NumericUpDown[] n) => [.. n.Select(x => (int)(x.Value ?? 0))];

    private static float F(NumericUpDown n) => (float)(n.Value ?? 0);

    private string Arquivo => Path.Combine(_pasta(), WorldFile.FileName);

    /// <summary>Relê o rooms.json do projeto aberto.</summary>
    public void Ler()
    {
        _carregando = true;
        try
        {
            _w = File.Exists(Arquivo) ? WorldFile.Load(Arquivo) : null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            _w = null;
            Avisar("✕ O rooms.json não abriu: " + e.Message);
        }
        _sala = -1;
        _salas.ItemsSource = _w?.Rooms.Select(r => $"{r.Id}: {r.Name}").ToList() ?? [];
        // a luz do jogo vai para a tela antes da sala: escolher a sala guarda a tela, e com os campos vazios o arquivo
        // perderia a luz (o defeito achado no teste)
        if (_w != null) MostrarMundo(_w);
        _carregando = false;
        _salas.SelectedIndex = _w is { Rooms.Count: > 0 } ? 0 : -1;
        IsEnabled = _w != null;
    }

    private void TrocarSala()
    {
        if (_carregando) return;
        Guardar();
        _sala = _salas.SelectedIndex;
        if (_w == null || _sala < 0 || _sala >= _w.Rooms.Count) return;
        _carregando = true;
        WorldRoomDef r = _w.Rooms[_sala];
        WorldSkyDef c = r.Ceu ?? new WorldSkyDef();
        _ceu.IsChecked = r.Ceu != null;
        Por(_topo, c.Topo);
        _meioAuto.IsChecked = c.Meio == null;
        Por(_meio, c.Meio ?? [0, 0, 0]);
        _estrelas.Value = c.Estrelas;
        _brilho.Value = c.Brilho;
        _semente.Value = c.Semente;
        WorldSeaDef m = r.Mar ?? new WorldSeaDef();
        _mar.IsChecked = r.Mar != null;
        for (int i = 0; i < 4; i++) _area[i].Value = (decimal)m.Area.ElementAtOrDefault(i);
        _nivel.Value = (decimal)m.Nivel;
        _paleta.SelectedItem = m.Paleta;
        _espuma.IsChecked = m.Espuma;
        _corrX.Value = (decimal)m.Correnteza.ElementAtOrDefault(0);
        _corrZ.Value = (decimal)m.Correnteza.ElementAtOrDefault(1);
        _extraMax.Value = r.LuzExtraMax;
        _aresta.Value = (decimal)r.ArestaTextura;
        _carregando = false;
        MostrarTerreno();
    }

    private void MostrarMundo(WorldFile w)
    {
        LuzAssadaOpcao l = w.LuzAssada;
        _luz.IsChecked = l.Ligada;
        _luzRaios.Value = l.Raios;
        _luzReb.Value = l.Rebatimentos;
        _luzAlcance.Value = (decimal)l.Alcance;
        _luzRaioOc.Value = (decimal)l.RaioOclusao;
        _luzForcaOc.Value = (decimal)l.ForcaOclusao;
        _luzForcaReb.Value = (decimal)l.ForcaRebote;
        _luzSub.IsChecked = l.Subdividir;
        _luzTol.Value = (decimal)l.Tolerancia;
        _luzArestaMin.Value = (decimal)l.ArestaMin;
        _luzNiveis.Value = l.Niveis;
        _luzExtra.Value = l.ExtraMax;
        _oc.IsChecked = w.Oclusao.Ligada;
        _ocRaio.Value = (decimal)w.Oclusao.Raio;
        _ocRaios.Value = w.Oclusao.Raios;
        _ocForca.Value = (decimal)w.Oclusao.Forca;
        _ocRebote.Value = (decimal)w.Oclusao.Rebote;
        _suave.IsChecked = w.Suavizacao.Ligada;
        _suaveAng.Value = (decimal)w.Suavizacao.Angulo;
        _quads.IsChecked = w.Quads;
    }

    private void MostrarTerreno()
    {
        if (_w == null || _sala < 0 || _sala >= _w.Rooms.Count) return;
        WorldTerrainDef? t = _w.Rooms[_sala].Terreno;
        string grade = t == null ? "Sem terreno: o chão é o das caixas de piso."
            : t.Validate() is { Count: > 0 } e ? "✕ O terreno está errado: " + string.Join("; ", e)
            : $"Grade de {t.Nx} x {t.Nz} placas, {t.Desnivel():0.00} m de desnível, a encosta mais forte com {t.MaiorInclinacao():0} graus.";
        // a regra 19 vale para a sala de céu aberto (com o céu ligado na tela)
        List<string> r19 = _ceu.IsChecked == true ? WorldTerrainDef.ValidarRelevo(t) : [];
        _terreno.Text = grade + (r19.Count == 0 ? (_ceu.IsChecked == true ? "\n✓ Regra 19: o relevo está certo." : "")
            : "\n✕ Regra 19: " + string.Join("; ", r19)) + "\nO terreno segue o corte da malha do chão da cena: vem com a cena ou com o 🎲 Gerar abaixo (que faz os dois juntos).";
        _terreno.Foreground = Tema.Pincel(r19.Count > 0 ? Tema.Vermelho : Tema.Texto2);
    }

    private void Guardar()
    {
        if (_w == null || _carregando) return;
        if (_sala >= 0 && _sala < _w.Rooms.Count)
        {
            WorldRoomDef r = _w.Rooms[_sala];
            r.Ceu = _ceu.IsChecked != true ? null : new WorldSkyDef
            {
                Topo = Tirar(_topo), Meio = _meioAuto.IsChecked == true ? null : Tirar(_meio),
                Estrelas = (int)(_estrelas.Value ?? 0), Brilho = (int)(_brilho.Value ?? 200), Semente = (int)(_semente.Value ?? 1),
            };
            r.Mar = _mar.IsChecked != true ? null : new WorldSeaDef
            {
                Area = [.. _area.Select(F)], Nivel = F(_nivel), Paleta = _paleta.SelectedItem as string ?? "escuro",
                Espuma = _espuma.IsChecked == true, Correnteza = [F(_corrX), F(_corrZ)],
            };
            r.LuzExtraMax = (int)(_extraMax.Value ?? -1);
            r.ArestaTextura = F(_aresta);
        }
        _w.LuzAssada = new LuzAssadaOpcao
        {
            Ligada = _luz.IsChecked == true, Raios = (int)(_luzRaios.Value ?? 128), Rebatimentos = (int)(_luzReb.Value ?? 2), Alcance = F(_luzAlcance),
            RaioOclusao = F(_luzRaioOc), ForcaOclusao = F(_luzForcaOc), ForcaRebote = F(_luzForcaReb), Subdividir = _luzSub.IsChecked == true,
            Tolerancia = F(_luzTol), ArestaMin = F(_luzArestaMin), Niveis = (int)(_luzNiveis.Value ?? 2), ExtraMax = (int)(_luzExtra.Value ?? 20),
        };
        _w.Oclusao = new OclusaoOpcao { Ligada = _oc.IsChecked == true, Raio = F(_ocRaio), Raios = (int)(_ocRaios.Value ?? 64), Forca = F(_ocForca), Rebote = F(_ocRebote) };
        _w.Suavizacao = new SuavizacaoOpcao { Ligada = _suave.IsChecked == true, Angulo = F(_suaveAng) };
        _w.Quads = _quads.IsChecked == true;
    }

    /// <summary>Os problemas de todas as salas e do mundo pelas validações do Core (vazio = certo).</summary>
    public List<string> Conferir()
    {
        Guardar();
        var p = new List<string>();
        if (_w == null) return ["o projeto não tem o rooms.json"];
        foreach (WorldRoomDef r in _w.Rooms)
        {
            foreach (string e in r.Ceu?.Validate() ?? []) p.Add($"sala {r.Id}: {e}");
            // a regra 19: o build recusa a sala de céu aberto sem relevo; a tela avisa antes
            if (r.Ceu != null) foreach (string e in WorldTerrainDef.ValidarRelevo(r.Terreno)) p.Add($"sala {r.Id}: {e}");
            foreach (string e in r.Mar?.Validate() ?? []) p.Add($"sala {r.Id}: {e}");
        }
        p.AddRange(_w.LuzAssada.Parametros().Validar().Select(e => "luz assada: " + e));
        p.AddRange(_w.Oclusao.Parametros().Validar().Select(e => "oclusão: " + e));
        _problemas.Text = p.Count == 0 ? "✓ Tudo dentro do que o build aceita." : "✕ " + string.Join("\n✕ ", p);
        _problemas.Foreground = Tema.Pincel(p.Count == 0 ? Tema.Verde : Tema.Vermelho);
        return p;
    }

    /// <summary>Grava no rooms.json (recusa com problema). Só os campos desta tela mudam: o resto vem do disco agora.</summary>
    public bool Gravar()
    {
        List<string> p = Conferir();
        if (p.Count > 0 || _w == null)
        {
            Avisar("✕ Não gravado: " + (p.Count > 0 ? p[0] : "sem o rooms.json"));
            return false;
        }
        // relê o arquivo e põe só os campos desta tela, para não desfazer o que o Grafo de Salas gravou enquanto isso
        WorldFile disco = WorldFile.Load(Arquivo);
        foreach (WorldRoomDef r in disco.Rooms)
            if (_w.Rooms.FirstOrDefault(x => x.Id == r.Id) is { } t)
            {
                r.Ceu = t.Ceu;
                r.Mar = t.Mar;
                r.LuzExtraMax = t.LuzExtraMax;
                r.ArestaTextura = t.ArestaTextura;
            }
        disco.LuzAssada = _w.LuzAssada;
        disco.Oclusao = _w.Oclusao;
        disco.Suavizacao = _w.Suavizacao;
        disco.Quads = _w.Quads;
        disco.Save(Arquivo);
        Avisar("✓ rooms.json gravado: o céu, o mar, a subdivisão e a luz valem no próximo build (F5).");
        return true;
    }

    private void Avisar(string s) => StatusMudou?.Invoke(s);
}
