using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scripting;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// Painel unificado dos Sistemas Universais do PS2: Céu 24h, Partículas Flipbook, Tentáculos Morpha,
/// Física Interativa, 7 Enigmas, Arsenal/Loja/RPG, HUD/Minimapa e Árvore de Diálogos.
/// </summary>
public partial class Ps2SistemasPanel : UserControl
{
    private string _pasta = "";
    private Ps2SistemasDoc _doc = new();

    public Ps2SistemasPanel()
    {
        InitializeComponent();
    }

    public void Carregar(string pasta)
    {
        _pasta = Path.GetFullPath(pasta);
        _doc = Ps2SistemasUniversais.Carregar(_pasta);

        CeuAtivoBox.IsChecked = _doc.Ceu24h.Ativo;
        CeuHoraBox.Value = (decimal)_doc.Ceu24h.HoraInicial;
        CeuDuracaoBox.Value = (decimal)_doc.Ceu24h.DuracaoDiaSegundos;

        FlipAtivoBox.IsChecked = _doc.Flipbook.Ativo;
        FlipAtlasBox.Value = _doc.Flipbook.Atlas;
        FlipColsBox.Value = Math.Max(1, _doc.Flipbook.Colunas);
        FlipRowsBox.Value = Math.Max(1, _doc.Flipbook.Linhas);
        FlipIniBox.Value = _doc.Flipbook.QuadroInicial;
        FlipTotalBox.Value = Math.Max(1, _doc.Flipbook.TotalQuadros);

        HudVidaXBox.Value = _doc.Hud.VidaX;
        HudVidaYBox.Value = _doc.Hud.VidaY;
        HudEstiloBox.SelectedIndex = Math.Clamp(_doc.Hud.Estilo, 0, 3);
        HudMinimapBox.IsChecked = _doc.Hud.MostrarMinimapa;
        HudMapXBox.Value = _doc.Hud.MinimapX;
        HudMapYBox.Value = _doc.Hud.MinimapY;
        HudMapTamBox.Value = _doc.Hud.MinimapTam;
        HudRpgBox.IsChecked = _doc.Hud.MostrarRpg;
        HudO2Box.IsChecked = _doc.Hud.MostrarO2;
        HudRelogioBox.IsChecked = _doc.Hud.MostrarRelogio;

        AtualizarListas();
    }

    private void LerCamposPrincipais()
    {
        _doc.Ceu24h.Ativo = CeuAtivoBox.IsChecked == true;
        _doc.Ceu24h.HoraInicial = (double)(CeuHoraBox.Value ?? 6m);
        _doc.Ceu24h.DuracaoDiaSegundos = (double)(CeuDuracaoBox.Value ?? 180m);

        _doc.Flipbook.Ativo = FlipAtivoBox.IsChecked == true;
        _doc.Flipbook.Atlas = (int)(FlipAtlasBox.Value ?? 0m);
        _doc.Flipbook.Colunas = Math.Max(1, (int)(FlipColsBox.Value ?? 4m));
        _doc.Flipbook.Linhas = Math.Max(1, (int)(FlipRowsBox.Value ?? 2m));
        _doc.Flipbook.QuadroInicial = (int)(FlipIniBox.Value ?? 1m);
        _doc.Flipbook.TotalQuadros = Math.Max(1, (int)(FlipTotalBox.Value ?? 8m));

        _doc.Hud.VidaX = (int)(HudVidaXBox.Value ?? 24m);
        _doc.Hud.VidaY = (int)(HudVidaYBox.Value ?? 24m);
        _doc.Hud.Estilo = Math.Clamp(HudEstiloBox.SelectedIndex, 0, 3);
        _doc.Hud.MostrarMinimapa = HudMinimapBox.IsChecked == true;
        _doc.Hud.MinimapX = (int)(HudMapXBox.Value ?? 524m);
        _doc.Hud.MinimapY = (int)(HudMapYBox.Value ?? 20m);
        _doc.Hud.MinimapTam = (int)(HudMapTamBox.Value ?? 96m);
        _doc.Hud.MostrarRpg = HudRpgBox.IsChecked == true;
        _doc.Hud.MostrarO2 = HudO2Box.IsChecked == true;
        _doc.Hud.MostrarRelogio = HudRelogioBox.IsChecked == true;
    }

    public void Salvar()
    {
        if (string.IsNullOrWhiteSpace(_pasta)) return;
        LerCamposPrincipais();
        (_, string lua) = Ps2SistemasUniversais.Salvar(_pasta, _doc);
        SistemasStatusText.Text = $"✔ Salvo: sistemas_ps2.json e {Path.GetRelativePath(_pasta, lua).Replace('\\', '/')}";
    }

    private void AtualizarListas()
    {
        var ci = CultureInfo.InvariantCulture;
        TentaculosList.ItemsSource = _doc.Tentaculos.Select(t => string.Create(ci, $"🐙 {t.Nome} ({t.X:0.#}, {t.Y:0.#}, {t.Z:0.#}) modo={t.Modo}")).ToList();

        var fis = new List<string>();
        foreach (Ps2CaixaEmpurravelDef c in _doc.FisicaMundo.Caixas)
            fis.Add(string.Create(ci, $"📦 Caixa ({c.X:0.#},{c.Y:0.#},{c.Z:0.#}) -> Placa ({c.PlacaX:0.#},{c.PlacaZ:0.#}) sinal={c.Sinal}"));
        foreach (Ps2PlataformaMovelDef p in _doc.FisicaMundo.Plataformas)
            fis.Add(string.Create(ci, $"🛗 Plataforma ({p.X0:0.#},{p.Y0:0.#},{p.Z0:0.#}) -> ({p.X1:0.#},{p.Y1:0.#},{p.Z1:0.#})"));
        foreach (Ps2EscadaDef e in _doc.FisicaMundo.Escadas)
            fis.Add(string.Create(ci, $"🪜 Escada ({e.X:0.#},{e.Z:0.#}) Y=[{e.YBase:0.#}..{e.YTopo:0.#}]"));
        foreach (Ps2AguaNadoDef a in _doc.FisicaMundo.Aguas)
            fis.Add(string.Create(ci, $"💧 Água [{a.MinX:0.#}..{a.MaxX:0.#}] x [{a.MinZ:0.#}..{a.MaxZ:0.#}] sup={a.SuperficieY:0.#}"));
        FisicaList.ItemsSource = fis;

        EnigmasList.ItemsSource = _doc.Enigmas.Select(e => string.Create(ci, $"🔐 [{e.Id}] tipo={e.Tipo} {e.Titulo} ({e.Dados})")).ToList();
        ArsenalList.ItemsSource = _doc.Arsenal.Select(a => string.Create(ci, $"⚔️ {a.Nome} tipo={a.Tipo} dano={a.Dano}")).ToList();
        LojaList.ItemsSource = _doc.Loja.Select(l => string.Create(ci, $"🛒 {l.Nome} item#{l.ItemId} = {l.Preco}G")).ToList();
        BatalhasList.ItemsSource = _doc.Batalhas.Select(b => string.Create(ci, $"🛡 [{b.Id}] {b.Inimigo} HP={b.Hp} ATK={b.Ataque}")).ToList();
        DialogosList.ItemsSource = _doc.Dialogos.Select(d => string.Create(ci, $"💬 #{d.Id} {d.Falante}: {string.Join(" ", d.Linhas)} [{d.Opcoes.Count} opções]")).ToList();
    }

    private void OnSalvarClick(object? sender, RoutedEventArgs e) => Salvar();

    private void OnAddTentaculoClick(object? sender, RoutedEventArgs e)
    {
        _doc.Tentaculos.Add(new Ps2TentaculoDef
        {
            Nome = string.IsNullOrWhiteSpace(TentNomeBox.Text) ? $"tentaculo_{_doc.Tentaculos.Count + 1}" : TentNomeBox.Text.Trim(),
            X = (double)(TentXBox.Value ?? 0m),
            Y = (double)(TentYBox.Value ?? 0m),
            Z = (double)(TentZBox.Value ?? 0m),
            Modo = Math.Clamp(TentModoBox.SelectedIndex, 0, 4),
        });
        AtualizarListas();
    }

    private void OnDelTentaculoClick(object? sender, RoutedEventArgs e)
    {
        int i = TentaculosList.SelectedIndex;
        if (i >= 0 && i < _doc.Tentaculos.Count) { _doc.Tentaculos.RemoveAt(i); AtualizarListas(); }
    }

    private void OnAddCaixaClick(object? sender, RoutedEventArgs e) { _doc.FisicaMundo.Caixas.Add(new Ps2CaixaEmpurravelDef { Sinal = _doc.FisicaMundo.Caixas.Count + 1 }); AtualizarListas(); }
    private void OnAddPlataformaClick(object? sender, RoutedEventArgs e) { _doc.FisicaMundo.Plataformas.Add(new Ps2PlataformaMovelDef()); AtualizarListas(); }
    private void OnAddEscadaClick(object? sender, RoutedEventArgs e) { _doc.FisicaMundo.Escadas.Add(new Ps2EscadaDef()); AtualizarListas(); }
    private void OnAddAguaClick(object? sender, RoutedEventArgs e) { _doc.FisicaMundo.Aguas.Add(new Ps2AguaNadoDef()); AtualizarListas(); }

    private void OnDelFisicaClick(object? sender, RoutedEventArgs e)
    {
        if (_doc.FisicaMundo.Aguas.Count > 0) _doc.FisicaMundo.Aguas.RemoveAt(_doc.FisicaMundo.Aguas.Count - 1);
        else if (_doc.FisicaMundo.Escadas.Count > 0) _doc.FisicaMundo.Escadas.RemoveAt(_doc.FisicaMundo.Escadas.Count - 1);
        else if (_doc.FisicaMundo.Plataformas.Count > 0) _doc.FisicaMundo.Plataformas.RemoveAt(_doc.FisicaMundo.Plataformas.Count - 1);
        else if (_doc.FisicaMundo.Caixas.Count > 0) _doc.FisicaMundo.Caixas.RemoveAt(_doc.FisicaMundo.Caixas.Count - 1);
        AtualizarListas();
    }

    private void OnAddEnigmaClick(object? sender, RoutedEventArgs e)
    {
        _doc.Enigmas.Add(new Ps2EnigmaDef
        {
            Id = string.IsNullOrWhiteSpace(EnigIdBox.Text) ? $"enigma_{_doc.Enigmas.Count + 1}" : EnigIdBox.Text.Trim(),
            Tipo = Math.Clamp(EnigTipoBox.SelectedIndex, 0, 6),
            Titulo = EnigTituloBox.Text?.Trim() ?? "ENIGMA",
            Dados = EnigDadosBox.Text?.Trim() ?? "123",
            Dica = EnigDicaBox.Text?.Trim() ?? "",
        });
        AtualizarListas();
    }

    private void OnDelEnigmaClick(object? sender, RoutedEventArgs e)
    {
        int i = EnigmasList.SelectedIndex;
        if (i >= 0 && i < _doc.Enigmas.Count) { _doc.Enigmas.RemoveAt(i); AtualizarListas(); }
    }

    private void OnAddArmaClick(object? sender, RoutedEventArgs e)
    {
        _doc.Arsenal.Add(new Ps2ArmaDef
        {
            Nome = ArmaNomeBox.Text?.Trim() ?? "ESPADA",
            Tipo = Math.Clamp(ArmaTipoBox.SelectedIndex, 0, 4),
            Dano = Math.Max(1, (int)(ArmaDanoBox.Value ?? 25m)),
        });
        AtualizarListas();
    }

    private void OnDelArmaClick(object? sender, RoutedEventArgs e)
    {
        int i = ArsenalList.SelectedIndex;
        if (i >= 0 && i < _doc.Arsenal.Count) { _doc.Arsenal.RemoveAt(i); AtualizarListas(); }
    }

    private void OnAddLojaClick(object? sender, RoutedEventArgs e)
    {
        _doc.Loja.Add(new Ps2LojaItemDef
        {
            Nome = LojaNomeBox.Text?.Trim() ?? "ITEM",
            ItemId = Math.Max(0, (int)(LojaItemIdBox.Value ?? 1m)),
            Preco = Math.Max(1, (int)(LojaPrecoBox.Value ?? 40m)),
        });
        AtualizarListas();
    }

    private void OnDelLojaClick(object? sender, RoutedEventArgs e)
    {
        int i = LojaList.SelectedIndex;
        if (i >= 0 && i < _doc.Loja.Count) { _doc.Loja.RemoveAt(i); AtualizarListas(); }
    }

    private void OnAddBatalhaClick(object? sender, RoutedEventArgs e)
    {
        _doc.Batalhas.Add(new Ps2BatalhaTurnoDef
        {
            Id = string.IsNullOrWhiteSpace(BatIdBox.Text) ? $"luta_{_doc.Batalhas.Count + 1}" : BatIdBox.Text.Trim(),
            Inimigo = BatInimigoBox.Text?.Trim() ?? "GUARDIAO",
            Hp = Math.Max(1, (int)(BatHpBox.Value ?? 80m)),
            Ataque = Math.Max(1, (int)(BatAtkBox.Value ?? 12m)),
        });
        AtualizarListas();
    }

    private void OnDelBatalhaClick(object? sender, RoutedEventArgs e)
    {
        int i = BatalhasList.SelectedIndex;
        if (i >= 0 && i < _doc.Batalhas.Count) { _doc.Batalhas.RemoveAt(i); AtualizarListas(); }
    }

    private void OnAddDialogoClick(object? sender, RoutedEventArgs e)
    {
        var ops = (DlgOpcoesBox.Text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(o => new OpcaoDialogo { Texto = o }).ToList();
        _doc.Dialogos.Add(new NoDialogo
        {
            Id = Math.Max(1, (int)(DlgIdBox.Value ?? 1m)),
            Falante = DlgFalanteBox.Text?.Trim() ?? "NPC",
            SomId = DlgSomBox.Text?.Trim() ?? "",
            Linhas = [DlgFalaBox.Text?.Trim() ?? "..."],
            Opcoes = ops,
        });
        AtualizarListas();
    }

    private void OnDelDialogoClick(object? sender, RoutedEventArgs e)
    {
        int i = DialogosList.SelectedIndex;
        if (i >= 0 && i < _doc.Dialogos.Count) { _doc.Dialogos.RemoveAt(i); AtualizarListas(); }
    }
}
