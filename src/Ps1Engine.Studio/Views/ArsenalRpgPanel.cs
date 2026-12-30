using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Gameplay;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// Editor universal de Armas (fogo/melee/projetil), Itens, Receitas de combinacao, Lojas e RPG/Magias (<c>arsenal.json</c>).
/// </summary>
public sealed class ArsenalRpgPanel : UserControl
{
    public ArsenalFile Dados { get; private set; } = new();
    public Action<ArsenalFile>? AoSalvar { get; set; }

    private readonly ListBox _listaArmas = new();
    private readonly TextBox _wId = new();
    private readonly TextBox _wNome = new();
    private readonly ComboBox _wTipo = new() { ItemsSource = Enum.GetValues<WeaponKindDef>() };
    private readonly NumericUpDown _wDano = new() { Minimum = 1, Maximum = 5000, Value = 28 };
    private readonly NumericUpDown _wPente = new() { Minimum = 0, Maximum = 255, Value = 12 };
    private readonly NumericUpDown _wAlcance = new() { Minimum = 256, Maximum = 60000, Increment = 256, Value = 20480 };
    private readonly NumericUpDown _wArco = new() { Minimum = -2000, Maximum = 2000, Value = 70 };

    private readonly ListBox _listaItens = new();
    private readonly TextBox _iNome = new();
    private readonly TextBox _iDesc = new();
    private readonly ComboBox _iTipo = new() { ItemsSource = Enum.GetValues<ItemKindDef>() };
    private readonly NumericUpDown _iCura = new() { Minimum = 0, Maximum = 255, Value = 0 };
    private readonly NumericUpDown _iPreco = new() { Minimum = 0, Maximum = 50000, Value = 40 };

    private readonly ListBox _listaLojas = new();
    private readonly TextBox _lTitulo = new();
    private readonly TextBox _lItens = new();
    private readonly TextBox _lPrecos = new();

    private readonly NumericUpDown _rOuro = new() { Minimum = 0, Maximum = 999999, Value = 120 };
    private readonly NumericUpDown _rMp = new() { Minimum = 1, Maximum = 9999, Value = 24 };
    private readonly NumericUpDown _rAtk = new() { Minimum = 1, Maximum = 9999, Value = 14 };
    private readonly NumericUpDown _rDef = new() { Minimum = 0, Maximum = 9999, Value = 6 };
    private readonly TextBox _receitasTxt = new() { AcceptsReturn = true, Height = 120 };
    private readonly TextBox _magiasTxt = new() { AcceptsReturn = true, Height = 120 };
    private readonly TextBlock _status = new() { Foreground = Tema.Pincel("#A6E3A1"), FontSize = 11 };

    public ArsenalRpgPanel()
    {
        var salvarBtn = new Button
        {
            Content = "💾 Salvar arsenal.json + Gerar src/arsenal_data.c",
            Background = Tema.Pincel("#A6E3A1"),
            Foreground = Tema.Pincel("#11111B"),
            FontWeight = FontWeight.Bold,
            Padding = new Thickness(12, 5),
        };
        salvarBtn.Click += (_, _) =>
        {
            AplicarCamposComuns();
            AoSalvar?.Invoke(Dados);
        };

        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(8, 8, 8, 4), Children = { salvarBtn, _status } };

        // Aba Armas
        _listaArmas.SelectionChanged += (_, _) => CarregarArma(_listaArmas.SelectedIndex);
        var addArma = Btn("➕ Nova arma", () =>
        {
            if (Dados.Weapons.Count >= 8) return;
            Dados.Weapons.Add(new WeaponDefItem { Id = $"arma{Dados.Weapons.Count + 1}", Name = "NOVA ARMA" });
            AtualizarListas();
            _listaArmas.SelectedIndex = Dados.Weapons.Count - 1;
        });
        var apArma = Btn("💾 Aplicar arma", AplicarArma);
        var armasTab = new Grid { ColumnDefinitions = new ColumnDefinitions("240, *"), Margin = new Thickness(8) };
        armasTab.Children.Add(_listaArmas);
        armasTab.Children.Add(new StackPanel
        {
            [Grid.ColumnProperty] = 1,
            Spacing = 6,
            Children =
            {
                Lbl("ID:"), _wId, Lbl("Nome exibido:"), _wNome, Lbl("Categoria (Fogo / Melee / Projetil):"), _wTipo,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Lbl("Dano:"), _wDano, Lbl("Pente (0=inf):"), _wPente, Lbl("Alcance (1024=1m):"), _wAlcance, Lbl("Arco/VelY:"), _wArco } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { addArma, apArma } },
            },
        });

        // Aba Itens & Receitas
        _listaItens.SelectionChanged += (_, _) => CarregarItem(_listaItens.SelectedIndex);
        var addItem = Btn("➕ Novo item", () =>
        {
            int nextId = Dados.Items.Count == 0 ? 1 : Math.Min(32, Dados.Items.Max(i => i.Id) + 1);
            Dados.Items.Add(new ItemMetaItem { Id = nextId, Name = $"ITEM {nextId}" });
            AtualizarListas();
            _listaItens.SelectedIndex = Dados.Items.Count - 1;
        });
        var apItem = Btn("💾 Aplicar item", AplicarItem);
        var itensTab = new Grid { ColumnDefinitions = new ColumnDefinitions("240, *, 280"), Margin = new Thickness(8) };
        itensTab.Children.Add(_listaItens);
        itensTab.Children.Add(new StackPanel
        {
            [Grid.ColumnProperty] = 1,
            Spacing = 6,
            Children =
            {
                Lbl("Nome:"), _iNome, Lbl("Descrição:"), _iDesc, Lbl("Tipo:"), _iTipo,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Lbl("Cura HP:"), _iCura, Lbl("Preço (G):"), _iPreco } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { addItem, apItem } },
            },
        });
        itensTab.Children.Add(new StackPanel
        {
            [Grid.ColumnProperty] = 2,
            Spacing = 6,
            Children = { Lbl("Receitas (1 por linha: idA,idB->idRes,qtdRes):"), _receitasTxt },
        });

        // Aba Lojas & RPG
        _listaLojas.SelectionChanged += (_, _) => CarregarLoja(_listaLojas.SelectedIndex);
        var addLoja = Btn("➕ Nova loja", () =>
        {
            if (Dados.Shops.Count >= 4) return;
            Dados.Shops.Add(new ShopDefItem { Title = $"LOJA {Dados.Shops.Count + 1}" });
            AtualizarListas();
            _listaLojas.SelectedIndex = Dados.Shops.Count - 1;
        });
        var apLoja = Btn("💾 Aplicar loja", AplicarLoja);
        var rpgTab = new Grid { ColumnDefinitions = new ColumnDefinitions("220, *, *"), Margin = new Thickness(8) };
        rpgTab.Children.Add(_listaLojas);
        rpgTab.Children.Add(new StackPanel
        {
            [Grid.ColumnProperty] = 1,
            Spacing = 6,
            Children =
            {
                Lbl("Título da loja:"), _lTitulo,
                Lbl("IDs dos itens (ex: 2, 3, 4, 7):"), _lItens,
                Lbl("Preços (ex: 40, 120, 35, 50):"), _lPrecos,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { addLoja, apLoja } },
            },
        });
        rpgTab.Children.Add(new StackPanel
        {
            [Grid.ColumnProperty] = 2,
            Spacing = 6,
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { Lbl("Ouro ini:"), _rOuro, Lbl("MP ini:"), _rMp, Lbl("ATK:"), _rAtk, Lbl("DEF:"), _rDef } },
                Lbl("Magias RPG (Nome,MP,Poder; poder negativo=cura):"), _magiasTxt,
            },
        });

        var tabs = new TabControl
        {
            Items =
            {
                new TabItem { Header = "🔫⚔ Armas (Fogo / Melee / Projétil)", Content = armasTab },
                new TabItem { Header = "🧪 Itens & Combinações", Content = itensTab },
                new TabItem { Header = "🪙 Lojas & RPG / Magias", Content = rpgTab },
            },
        };

        var dock = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        dock.Children.Add(top);
        dock.Children.Add(tabs);
        Content = dock;
        Carregar(ArsenalFile.Defaults());
    }

    public void Carregar(ArsenalFile f)
    {
        Dados = f ?? ArsenalFile.Defaults();
        _rOuro.Value = Dados.RpgInitial.InitialGold;
        _rMp.Value = Dados.RpgInitial.InitialMp;
        _rAtk.Value = Dados.RpgInitial.InitialAtk;
        _rDef.Value = Dados.RpgInitial.InitialDef;
        _receitasTxt.Text = string.Join(Environment.NewLine, Dados.Recipes.Select(r => $"{r.ItemA},{r.ItemB}->{r.ResultItem},{r.ResultQty}"));
        _magiasTxt.Text = string.Join(Environment.NewLine, Dados.Spells.Select(s => $"{s.Name},{s.MpCost},{s.Power}"));
        AtualizarListas();
        if (Dados.Weapons.Count > 0) _listaArmas.SelectedIndex = 0;
        if (Dados.Items.Count > 0) _listaItens.SelectedIndex = 0;
        if (Dados.Shops.Count > 0) _listaLojas.SelectedIndex = 0;
    }

    public void MostrarStatus(string txt) => _status.Text = txt;

    private void AtualizarListas()
    {
        _listaArmas.ItemsSource = Dados.Weapons.Select(w => $"{w.Name} [{w.Kind}] ({w.Damage} dmg)").ToList();
        _listaItens.ItemsSource = Dados.Items.Select(i => $"#{i.Id:00} {i.Name} [{i.Kind}]").ToList();
        _listaLojas.ItemsSource = Dados.Shops.Select((s, idx) => $"Loja #{idx}: {s.Title}").ToList();
    }

    private void CarregarArma(int idx)
    {
        if (idx < 0 || idx >= Dados.Weapons.Count) return;
        WeaponDefItem w = Dados.Weapons[idx];
        _wId.Text = w.Id; _wNome.Text = w.Name; _wTipo.SelectedItem = w.Kind;
        _wDano.Value = w.Damage; _wPente.Value = w.MagSize; _wAlcance.Value = w.RangeUnits; _wArco.Value = w.ArcDeg;
    }

    private void AplicarArma()
    {
        int idx = _listaArmas.SelectedIndex;
        if (idx < 0 || idx >= Dados.Weapons.Count) return;
        WeaponDefItem w = Dados.Weapons[idx];
        w.Id = _wId.Text ?? "arma"; w.Name = _wNome.Text ?? "ARMA";
        if (_wTipo.SelectedItem is WeaponKindDef k) w.Kind = k;
        w.Damage = (int)(_wDano.Value ?? 25); w.MagSize = (int)(_wPente.Value ?? 0);
        w.RangeUnits = (int)(_wAlcance.Value ?? 10240); w.ArcDeg = (int)(_wArco.Value ?? 70);
        AtualizarListas();
    }

    private void CarregarItem(int idx)
    {
        if (idx < 0 || idx >= Dados.Items.Count) return;
        ItemMetaItem it = Dados.Items[idx];
        _iNome.Text = it.Name; _iDesc.Text = it.Desc; _iTipo.SelectedItem = it.Kind;
        _iCura.Value = it.HealHp; _iPreco.Value = it.PriceGold;
    }

    private void AplicarItem()
    {
        int idx = _listaItens.SelectedIndex;
        if (idx < 0 || idx >= Dados.Items.Count) return;
        ItemMetaItem it = Dados.Items[idx];
        it.Name = _iNome.Text ?? "ITEM"; it.Desc = _iDesc.Text ?? "";
        if (_iTipo.SelectedItem is ItemKindDef k) it.Kind = k;
        it.HealHp = (int)(_iCura.Value ?? 0); it.PriceGold = (int)(_iPreco.Value ?? 0);
        AtualizarListas();
    }

    private void CarregarLoja(int idx)
    {
        if (idx < 0 || idx >= Dados.Shops.Count) return;
        ShopDefItem sh = Dados.Shops[idx];
        _lTitulo.Text = sh.Title;
        _lItens.Text = string.Join(", ", sh.ItemIds);
        _lPrecos.Text = string.Join(", ", sh.Prices);
    }

    private void AplicarLoja()
    {
        int idx = _listaLojas.SelectedIndex;
        if (idx < 0 || idx >= Dados.Shops.Count) return;
        ShopDefItem sh = Dados.Shops[idx];
        sh.Title = _lTitulo.Text ?? "LOJA";
        sh.ItemIds = (_lItens.Text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out int v) ? v : 1).Take(6).ToList();
        sh.Prices = (_lPrecos.Text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out int v) ? v : 10).Take(6).ToList();
        AtualizarListas();
    }

    private void AplicarCamposComuns()
    {
        AplicarArma(); AplicarItem(); AplicarLoja();
        Dados.RpgInitial.InitialGold = (int)(_rOuro.Value ?? 120);
        Dados.RpgInitial.InitialMp = (int)(_rMp.Value ?? 24);
        Dados.RpgInitial.InitialAtk = (int)(_rAtk.Value ?? 14);
        Dados.RpgInitial.InitialDef = (int)(_rDef.Value ?? 6);
        Dados.Recipes = [];
        foreach (string line in (_receitasTxt.Text ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string[] lr = line.Split("->");
            if (lr.Length != 2) continue;
            string[] a = lr[0].Split(','), b = lr[1].Split(',');
            if (a.Length == 2 && b.Length == 2 && int.TryParse(a[0], out int ia) && int.TryParse(a[1], out int ib) && int.TryParse(b[0], out int ir) && int.TryParse(b[1], out int qr))
                Dados.Recipes.Add(new RecipeDefItem { ItemA = ia, ItemB = ib, ResultItem = ir, ResultQty = qr });
        }
        Dados.Spells = [];
        foreach (string line in (_magiasTxt.Text ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string[] p = line.Split(',', StringSplitOptions.TrimEntries);
            if (p.Length >= 3 && int.TryParse(p[1], out int mp) && int.TryParse(p[2], out int pw))
                Dados.Spells.Add(new SpellDefItem { Name = p[0], MpCost = mp, Power = pw });
        }
    }

    private static TextBlock Lbl(string t) => new() { Text = t, Foreground = Tema.Pincel("#A6ADC8"), FontSize = 11 };
    private static Button Btn(string t, Action click)
    {
        var b = new Button { Content = t, Background = Tema.Pincel("#313244"), Foreground = Tema.Pincel("#CDD6F4"), Padding = new Thickness(10, 4) };
        b.Click += (_, _) => click();
        return b;
    }
}
