using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// Cockpit unificado de produção (Manual + Assistido por IA) para PS1 e PS2, e Estúdio de Realismo,
/// Iluminação Indireta Raytraced (PRT/SH1), Materiais GS, Bin-Packing 4 MB eDRAM e Arenas 32 MB no PS2.
/// </summary>
public sealed class CockpitConsolePanel : UserControl
{
    private readonly PlataformaConsole _plataforma;
    private readonly Func<string> _obterPastaProjeto;
    private readonly Func<string?> _obterRaizWorkspace;
    private readonly Action<string> _irParaAba;
    private readonly Action? _aoAplicarMudancaProjeto;

    private readonly TextBlock _tituloConsole = new() { FontSize = 17, FontWeight = FontWeight.Bold, Foreground = Tema.Pincel(Tema.Azul), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 14, 0) };
    private readonly TextBlock _vereditoText = new() { FontSize = 13, Foreground = Tema.Pincel(Tema.Texto2), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _pontuacaoText = new() { FontSize = 16, FontWeight = FontWeight.Bold, FontFamily = Tema.FonteMono, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _pontuacaoSelo = new() { CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 6), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _feedbackText = new() { Name = "CockpitFeedbackText", FontSize = 12, Foreground = Tema.Pincel(Tema.Verde), TextWrapping = TextWrapping.Wrap, IsVisible = false };

    private readonly UniformGrid _gradeMetricas = new() { Columns = 2 };
    private readonly StackPanel _listaPresets = new() { Spacing = 8 };
    private readonly StackPanel _listaAcoes = new() { Spacing = 6 };
    private readonly TextBox _briefingBox = new()
    {
        Name = "CockpitBriefingBox",
        IsReadOnly = true,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        FontFamily = Tema.FonteMono,
        FontSize = 11.5,
        MinHeight = 160,
        MaxHeight = 260,
        Background = Tema.Pincel(Tema.Fundo0),
        Foreground = Tema.Pincel(Tema.Texto)
    };

    // Controles exclusivos da seção PS2 (Realismo, Raytracing Híbrido, Arenas 32 MB e Mapa 4 MB GS)
    private readonly StackPanel _secaoPs2Realismo = new() { Spacing = 14 };
    private readonly TextBlock _rtVereditoText = new() { FontSize = 12.5, Foreground = Tema.Pincel(Tema.Texto), TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _rtEstrategiaLista = new() { Spacing = 4 };
    private readonly ComboBox _materiaisCombo = new() { Name = "CockpitPs2MaterialCombo", MinWidth = 340 };
    private readonly Slider _materialForcaSlider = new() { Minimum = 0.15, Maximum = 1.0, Value = 0.65, Width = 160, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _materialReceitaText = new() { FontSize = 12, Foreground = Tema.Pincel(Tema.Texto2), TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _arenasLista = new() { Spacing = 6 };
    private readonly StackPanel _biomasLista = new() { Spacing = 6 };
    private readonly Image _mapaVramImage = new() { MaxHeight = 280, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, IsVisible = false };
    private readonly TextBlock _vramResumoText = new() { FontSize = 12, FontFamily = Tema.FonteMono, Foreground = Tema.Pincel(Tema.Ceu), TextWrapping = TextWrapping.Wrap };

    private RelatorioCockpitConsole? _ultimoRelatorio;
    private IReadOnlyList<MaterialFalsaFisicaGs> _catalogoMateriais = [];

    public RelatorioCockpitConsole? UltimoRelatorio => _ultimoRelatorio;
    public ScrollViewer ScrollPrincipal { get; }
    public StackPanel SecaoRealismoPs2 => _secaoPs2Realismo;

    public CockpitConsolePanel(
        PlataformaConsole plataforma,
        Func<string> obterPastaProjeto,
        Func<string?> obterRaizWorkspace,
        Action<string> irParaAba,
        Action? aoAplicarMudancaProjeto = null)
    {
        _plataforma = plataforma;
        _obterPastaProjeto = obterPastaProjeto;
        _obterRaizWorkspace = obterRaizWorkspace;
        _irParaAba = irParaAba;
        _aoAplicarMudancaProjeto = aoAplicarMudancaProjeto;

        Name = plataforma == PlataformaConsole.Ps1 ? "CockpitPs1Raiz" : "CockpitPs2Raiz";

        var raiz = new StackPanel
        {
            Margin = new Thickness(12),
            Spacing = 18,
            MaxWidth = 1180,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        raiz.Children.Add(MontarCabecalho());
        raiz.Children.Add(_feedbackText);

        raiz.Children.Add(SecaoTitulo("Orçamento de Silício Medido no Projeto"));
        raiz.Children.Add(_gradeMetricas);

        raiz.Children.Add(SecaoTitulo("Perfis Prontos de Hardware (Aplicação em 1 Clique)"));
        raiz.Children.Add(_listaPresets);

        if (_plataforma == PlataformaConsole.Ps2)
        {
            MontarEstudioRealismoPs2();
            raiz.Children.Add(_secaoPs2Realismo);
        }

        raiz.Children.Add(SecaoTitulo("Próximos Passos & Navegação Rápida"));
        raiz.Children.Add(_listaAcoes);

        var expanderBriefing = new Expander
        {
            Header = "Briefing Técnico de Silício pronto para IA e Equipe (Markdown)",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            IsExpanded = false,
            Content = _briefingBox
        };
        raiz.Children.Add(expanderBriefing);

        ScrollPrincipal = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = raiz
        };
        Content = ScrollPrincipal;

        Atualizar();
    }

    public void Atualizar()
    {
        string pasta = _obterPastaProjeto();
        if (string.IsNullOrWhiteSpace(pasta)) return;

        string? raiz = _obterRaizWorkspace();
        _ultimoRelatorio = _plataforma == PlataformaConsole.Ps1
            ? CockpitProducaoConsole.AnalisarPs1(pasta, raiz)
            : CockpitProducaoConsole.AnalisarPs2(pasta, raiz);

        _tituloConsole.Text = _plataforma == PlataformaConsole.Ps1
            ? $"Cockpit PlayStation 1 — {_ultimoRelatorio.NomeProjeto} (R3000A · 2 MB RAM · 1 MB VRAM · SPU 512 KB)"
            : $"Cockpit PlayStation 2 — {_ultimoRelatorio.NomeProjeto} (EE 32 MB · VU1 16 KB · GS 4 MB · SPU2 2 MB)";

        _vereditoText.Text = _ultimoRelatorio.Veredito;
        _pontuacaoText.Text = string.Create(CultureInfo.InvariantCulture, $"{_ultimoRelatorio.PontuacaoProntidao}% PRONTO");

        string corScore = _ultimoRelatorio.PontuacaoProntidao >= 85
            ? Tema.Verde
            : _ultimoRelatorio.PontuacaoProntidao >= 60
                ? Tema.Amarelo
                : Tema.Vermelho;
        _pontuacaoText.Foreground = Tema.Pincel(Tema.Fundo0);
        _pontuacaoSelo.Background = Tema.Pincel(corScore);

        PreencherMetricas(_ultimoRelatorio.Metricas);
        PreencherPresets(_ultimoRelatorio.Presets, pasta);
        PreencherAcoes(_ultimoRelatorio.Acoes);
        _briefingBox.Text = _ultimoRelatorio.BriefingIaMarkdown;

        if (_plataforma == PlataformaConsole.Ps2)
        {
            AtualizarSecaoRealismoPs2(pasta);
        }
    }

    private Border MontarCabecalho()
    {
        var btnReanalisar = BotaoAcao("Reanalisar hardware", "CockpitBtnReanalisar");
        btnReanalisar.Click += (_, _) =>
        {
            Atualizar();
            MostrarFeedback("Orçamento de silício e diagnóstico reanalisados a partir dos arquivos em disco.", erro: false);
        };

        var btnCopiarIa = BotaoAcao("Copiar e salvar briefing IA", "CockpitBtnBriefingIa", destaque: true);
        btnCopiarIa.Click += async (_, _) =>
        {
            if (_ultimoRelatorio == null) Atualizar();
            if (_ultimoRelatorio == null) return;
            string arq = CockpitProducaoConsole.SalvarBriefingIaNoProjeto(_ultimoRelatorio);
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clip)
            {
                await clip.SetTextAsync(_ultimoRelatorio.BriefingIaMarkdown);
            }
            MostrarFeedback($"Briefing de silício copiado para a área de transferência e salvo em: {arq}", erro: false);
        };

        var btnAbrirMd = BotaoAcao("Abrir briefing (.md)", "CockpitBtnAbrirMd");
        btnAbrirMd.Click += (_, _) =>
        {
            if (_ultimoRelatorio == null) Atualizar();
            if (_ultimoRelatorio == null) return;
            string arq = CockpitProducaoConsole.SalvarBriefingIaNoProjeto(_ultimoRelatorio);
            if (!SistemaOperacional.AbrirNoSistema(arq, out string? erro))
                MostrarFeedback($"Briefing gravado em {arq} (aviso ao abrir editor externo: {erro})", erro: true);
        };

        var barraBotoes = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        barraBotoes.Children.Add(ComMargem(btnReanalisar));
        barraBotoes.Children.Add(ComMargem(btnCopiarIa));
        barraBotoes.Children.Add(ComMargem(btnAbrirMd));

        _pontuacaoSelo.Child = _pontuacaoText;

        var topoGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var esq = new StackPanel { Spacing = 4 };
        esq.Children.Add(_tituloConsole);
        esq.Children.Add(_vereditoText);
        esq.Children.Add(barraBotoes);
        Grid.SetColumn(esq, 0);
        Grid.SetColumn(_pontuacaoSelo, 1);
        topoGrid.Children.Add(esq);
        topoGrid.Children.Add(_pontuacaoSelo);

        return new Border
        {
            Background = Tema.Pincel(Tema.Fundo1),
            BorderBrush = Tema.Pincel(Tema.Sup0),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 12),
            Child = topoGrid
        };
    }

    private void PreencherMetricas(IReadOnlyList<MetricaSilicio> metricas)
    {
        _gradeMetricas.Children.Clear();
        var ci = CultureInfo.InvariantCulture;
        foreach (MetricaSilicio m in metricas)
        {
            string cor = CorSaude(m.Nivel);
            double pct = m.Limite > 0 ? Math.Clamp(m.Usado * 100.0 / m.Limite, 0.0, 100.0) : 0.0;

            var cab = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            cab.Children.Add(new TextBlock
            {
                Text = m.Nome,
                FontWeight = FontWeight.SemiBold,
                FontSize = 13,
                Foreground = Tema.Pincel(Tema.Texto),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 12, 0)
            });
            var medicao = new TextBlock
            {
                Text = string.Create(ci, $"{m.Usado:0.#} / {m.Limite:0.#} {m.Unidade}"),
                FontFamily = Tema.FonteMono,
                FontSize = 12,
                FontWeight = FontWeight.Bold,
                Foreground = Tema.Pincel(cor)
            };
            Grid.SetColumn(medicao, 1);
            cab.Children.Add(medicao);

            var barra = new ProgressBar
            {
                Minimum = 0,
                Maximum = 100,
                Value = pct,
                Height = 7,
                Foreground = Tema.Pincel(cor),
                Background = Tema.Pincel(Tema.Fundo0)
            };

            var rodape = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            rodape.Children.Add(new TextBlock
            {
                Text = $"{m.Resumo} {m.DicaHardware}",
                FontSize = 11.5,
                Foreground = Tema.Pincel(Tema.Texto2),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            });
            string destino = m.AbaDestino;
            var btnIr = BotaoAcao("Abrir aba", null);
            btnIr.Margin = new Thickness(10, 0, 0, 0);
            btnIr.Click += (_, _) => _irParaAba(destino);
            Grid.SetColumn(btnIr, 1);
            rodape.Children.Add(btnIr);

            var miolo = new StackPanel { Spacing = 7 };
            miolo.Children.Add(cab);
            miolo.Children.Add(barra);
            miolo.Children.Add(rodape);

            _gradeMetricas.Children.Add(new Border
            {
                Background = Tema.Pincel(Tema.Fundo1),
                BorderBrush = Tema.Pincel(Tema.Sup0),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 10),
                Margin = new Thickness(0, 0, 8, 8),
                Child = miolo
            });
        }
    }

    private void PreencherPresets(IReadOnlyList<PresetHardwareConsole> presets, string pasta)
    {
        _listaPresets.Children.Clear();
        foreach (PresetHardwareConsole p in presets)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var textos = new StackPanel { Spacing = 3 };
            textos.Children.Add(new TextBlock { Text = p.Nome, FontWeight = FontWeight.SemiBold, FontSize = 13, Foreground = Tema.Pincel(Tema.Texto) });
            textos.Children.Add(new TextBlock { Text = p.Resumo, FontSize = 12, Foreground = Tema.Pincel(Tema.Texto2), TextWrapping = TextWrapping.Wrap });
            textos.Children.Add(new TextBlock { Text = p.DetalhesTecnicos, FontSize = 11, FontFamily = Tema.FonteMono, Foreground = Tema.Pincel(Tema.Texto3), TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(textos, 0);

            string id = p.Id;
            var btn = BotaoAcao("Aplicar perfil", $"PresetBtn_{id}");
            btn.VerticalAlignment = VerticalAlignment.Center;
            btn.Margin = new Thickness(12, 0, 0, 0);
            btn.Click += (_, _) =>
            {
                (bool ok, string msg) = CockpitProducaoConsole.AplicarPreset(pasta, _plataforma, id);
                if (ok) _aoAplicarMudancaProjeto?.Invoke();
                Atualizar();
                MostrarFeedback(msg, erro: !ok);
            };
            Grid.SetColumn(btn, 1);

            g.Children.Add(textos);
            g.Children.Add(btn);

            _listaPresets.Children.Add(new Border
            {
                Background = Tema.Pincel(Tema.Fundo1),
                BorderBrush = Tema.Pincel(Tema.Sup0),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 9),
                Child = g
            });
        }
    }

    private void PreencherAcoes(IReadOnlyList<AcaoRapidaCockpit> acoes)
    {
        _listaAcoes.Children.Clear();
        foreach (AcaoRapidaCockpit a in acoes)
        {
            string cor = CorSaude(a.Nivel);
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            g.Children.Add(new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = Tema.Pincel(cor),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });

            var txt = new StackPanel { Spacing = 2 };
            txt.Children.Add(new TextBlock { Text = a.Titulo, FontWeight = FontWeight.SemiBold, FontSize = 12.5, Foreground = Tema.Pincel(Tema.Texto) });
            txt.Children.Add(new TextBlock { Text = a.Descricao, FontSize = 11.5, Foreground = Tema.Pincel(Tema.Texto2), TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(txt, 1);
            g.Children.Add(txt);

            string aba = a.AbaDestino;
            var btn = BotaoAcao("Ir para etapa", null);
            btn.Margin = new Thickness(10, 0, 0, 0);
            btn.Click += (_, _) => _irParaAba(aba);
            Grid.SetColumn(btn, 2);
            g.Children.Add(btn);

            _listaAcoes.Children.Add(new Border
            {
                Background = Tema.Pincel(Tema.Fundo1),
                BorderBrush = Tema.Pincel(Tema.Sup0),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 8),
                Child = g
            });
        }
    }

    private void MontarEstudioRealismoPs2()
    {
        _secaoPs2Realismo.Children.Clear();
        _secaoPs2Realismo.Children.Add(SecaoTitulo("Estúdio PS2: Raytracing Híbrido (PRT/SH1), Materiais GS, VTPK DMA & Arenas 32 MB"));

        var btnBakeGi = BotaoAcao("Assar GI Raytracing (PRT/SH1)", "Ps2BtnBakePrt", destaque: true);
        btnBakeGi.Click += (_, _) =>
        {
            string pasta = _obterPastaProjeto();
            if (string.IsNullOrWhiteSpace(pasta)) return;
            ResultadoBakePrtPs2 res = Ps2RealismoEngine.AssarIluminacaoPrtRaytracing(pasta, raiosHemisferio: 32);
            MostrarFeedback(
                string.Create(CultureInfo.InvariantCulture, $"GI Raytracing assado com sucesso: {res.SondasGeradas} sonda(s) SH1 em {res.SalasProcessadas} sala(s), {res.RaiosTracadosTotal} raios traçados (AO médio={res.AoMedioGlobal:0.000}, 0 raios/quadro na VU1) → {res.CaminhoHeaderC99}"),
                erro: false);
        };

        var btnVktPak = BotaoAcao("Compilar Cena DMA (.vktpak)", "Ps2BtnCompilarVktPak");
        btnVktPak.Click += (_, _) =>
        {
            string pasta = _obterPastaProjeto();
            if (string.IsNullOrWhiteSpace(pasta)) return;
            ResultadoVktPak pak = Ps2RealismoEngine.CompilarVktPak(pasta);
            (bool ok, string diag) = Ps2RealismoEngine.ValidarVktPak(File.ReadAllBytes(pak.CaminhoArquivo));
            MostrarFeedback(ok ? $"{diag} Gravado em {pak.CaminhoArquivo}" : diag, erro: !ok);
        };

        var btnMapaVram = BotaoAcao("Gerar Mapa Visual 4 MB GS (.png)", "Ps2BtnMapaVramGs");
        btnMapaVram.Click += (_, _) =>
        {
            string pasta = _obterPastaProjeto();
            if (string.IsNullOrWhiteSpace(pasta)) return;
            RelatorioVramGs4Mb rel = Ps2RealismoEngine.EmpacotarVramGs4Mb(pasta);
            string png = Ps2RealismoEngine.RenderizarMapaVramPng(rel, Path.Combine(pasta, "build", "mapa_vram_gs_4mb.png"));
            CarregarImagemMapaVram(png);
            MostrarFeedback($"Mapa de 512 páginas dos 4 MB da GS eDRAM gerado em: {png}", erro: false);
        };

        var acoesPs2 = new WrapPanel { Orientation = Orientation.Horizontal };
        acoesPs2.Children.Add(ComMargem(btnBakeGi));
        acoesPs2.Children.Add(ComMargem(btnVktPak));
        acoesPs2.Children.Add(ComMargem(btnMapaVram));

        var blocoRt = new StackPanel { Spacing = 8 };
        blocoRt.Children.Add(_rtVereditoText);
        blocoRt.Children.Add(_rtEstrategiaLista);
        blocoRt.Children.Add(acoesPs2);
        blocoRt.Children.Add(_vramResumoText);
        blocoRt.Children.Add(_mapaVramImage);

        _secaoPs2Realismo.Children.Add(new Border
        {
            Background = Tema.Pincel(Tema.Fundo1),
            BorderBrush = Tema.Pincel(Tema.Sup0),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 12),
            Child = blocoRt
        });

        // Compilador Declarativo de Materiais de Falsa Física do GS
        _materiaisCombo.SelectionChanged += (_, _) => AtualizarReceitaMaterialSelecionado();
        var btnAplicarMat = BotaoAcao("Compilar material GS no projeto", "Ps2BtnCompilarMaterialGs");
        btnAplicarMat.Click += (_, _) =>
        {
            string pasta = _obterPastaProjeto();
            int idx = _materiaisCombo.SelectedIndex;
            if (string.IsNullOrWhiteSpace(pasta) || idx < 0 || idx >= _catalogoMateriais.Count) return;
            MaterialFalsaFisicaGs mat = _catalogoMateriais[idx];
            (bool ok, string msg, string hdr) = Ps2RealismoEngine.AplicarMaterialCena(pasta, mat.Id, (float)_materialForcaSlider.Value);
            MostrarFeedback(ok ? $"{msg} Header C99: {hdr}" : msg, erro: !ok);
        };

        var linhaMat = new WrapPanel { Orientation = Orientation.Horizontal };
        linhaMat.Children.Add(ComMargem(_materiaisCombo));
        linhaMat.Children.Add(ComMargem(new TextBlock { Text = "Intensidade:", VerticalAlignment = VerticalAlignment.Center, Foreground = Tema.Pincel(Tema.Texto2) }));
        linhaMat.Children.Add(ComMargem(_materialForcaSlider));
        linhaMat.Children.Add(ComMargem(btnAplicarMat));

        var blocoMat = new StackPanel { Spacing = 8 };
        blocoMat.Children.Add(new TextBlock
        {
            Text = "Compilador Declarativo de Materiais & Neblina CRT ('Falsa Física' para o Graphics Synthesizer)",
            FontWeight = FontWeight.SemiBold,
            FontSize = 13.5,
            Foreground = Tema.Pincel(Tema.Texto)
        });
        blocoMat.Children.Add(linhaMat);
        blocoMat.Children.Add(_materialReceitaText);

        _secaoPs2Realismo.Children.Add(new Border
        {
            Background = Tema.Pincel(Tema.Fundo1),
            BorderBrush = Tema.Pincel(Tema.Sup0),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(14, 12),
            Child = blocoMat
        });

        // Arenas 32 MB + 5 Biomas lado a lado
        var gradeArenasBiomas = new UniformGrid { Columns = 2 };
        var colArenas = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 8, 0) };
        colArenas.Children.Add(new TextBlock { Text = "Particionamento Determinístico dos 32 MB (Zero malloc)", FontWeight = FontWeight.SemiBold, FontSize = 13, Foreground = Tema.Pincel(Tema.Texto) });
        colArenas.Children.Add(_arenasLista);

        var colBiomas = new StackPanel { Spacing = 8 };
        colBiomas.Children.Add(new TextBlock { Text = "Auditoria de Biomas & Prevenção de Overdraw no GS", FontWeight = FontWeight.SemiBold, FontSize = 13, Foreground = Tema.Pincel(Tema.Texto) });
        colBiomas.Children.Add(_biomasLista);

        gradeArenasBiomas.Children.Add(colArenas);
        gradeArenasBiomas.Children.Add(colBiomas);
        _secaoPs2Realismo.Children.Add(gradeArenasBiomas);
    }

    private void AtualizarSecaoRealismoPs2(string pasta)
    {
        AuditoriaRealismoPs2 aud = Ps2RealismoEngine.AuditarBiomasEArenas32Mb(pasta);
        _rtVereditoText.Text = aud.Raytracing.VereditoTecnico;
        _vramResumoText.Text = aud.VramGs.Resumo;

        _rtEstrategiaLista.Children.Clear();
        foreach (string linha in aud.Raytracing.EstrategiaHibridaAprovada)
        {
            _rtEstrategiaLista.Children.Add(new TextBlock
            {
                Text = "• " + linha,
                FontSize = 11.5,
                Foreground = Tema.Pincel(Tema.Texto2),
                TextWrapping = TextWrapping.Wrap
            });
        }

        _catalogoMateriais = aud.MateriaisDisponiveis;
        _materiaisCombo.ItemsSource = _catalogoMateriais.Select(m => $"{m.Nome} ({m.PassesGs} passe GS · {m.MultiplicadorOverdraw.ToString("0.00", CultureInfo.InvariantCulture)}×)").ToList();
        int idxAtivo = 0;
        for (int i = 0; i < _catalogoMateriais.Count; i++)
        {
            if (_catalogoMateriais[i].Id == aud.MaterialAtivoId)
            {
                idxAtivo = i;
                break;
            }
        }
        _materiaisCombo.SelectedIndex = idxAtivo;
        AtualizarReceitaMaterialSelecionado();

        var ci = CultureInfo.InvariantCulture;
        _arenasLista.Children.Clear();
        foreach (Arena32MbParticao ar in aud.Arenas32Mb)
        {
            double mbCap = ar.CapacidadeBytes / (1024.0 * 1024.0);
            double mbUso = ar.UsadoEstimadoBytes / (1024.0 * 1024.0);
            double pct = ar.CapacidadeBytes > 0 ? Math.Clamp(ar.UsadoEstimadoBytes * 100.0 / ar.CapacidadeBytes, 0, 100) : 0;

            var st = new StackPanel { Spacing = 3 };
            st.Children.Add(new TextBlock
            {
                Text = string.Create(ci, $"{ar.Nome} — {mbUso:0.00} / {mbCap:0.00} MiB ({ar.PoliticaReset})"),
                FontSize = 11.5,
                FontFamily = Tema.FonteMono,
                Foreground = Tema.Pincel(Tema.Texto)
            });
            st.Children.Add(new ProgressBar { Minimum = 0, Maximum = 100, Value = pct, Height = 5, Foreground = Tema.Pincel(Tema.Azul), Background = Tema.Pincel(Tema.Fundo0) });
            st.Children.Add(new TextBlock { Text = ar.Papel, FontSize = 11, Foreground = Tema.Pincel(Tema.Texto3), TextWrapping = TextWrapping.Wrap });

            _arenasLista.Children.Add(new Border
            {
                Background = Tema.Pincel(Tema.Fundo1),
                BorderBrush = Tema.Pincel(Tema.Sup0),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(10, 7),
                Child = st
            });
        }

        _biomasLista.Children.Clear();
        foreach (AlertaBiomaPs2 b in aud.Biomas)
        {
            var st = new StackPanel { Spacing = 2 };
            st.Children.Add(new TextBlock
            {
                Text = b.Frente,
                FontWeight = FontWeight.SemiBold,
                FontSize = 12,
                Foreground = Tema.Pincel(b.Critico ? Tema.Vermelho : Tema.Verde)
            });
            st.Children.Add(new TextBlock { Text = "Aposta ideal: " + b.MelhorAposta, FontSize = 11, Foreground = Tema.Pincel(Tema.Texto2), TextWrapping = TextWrapping.Wrap });
            st.Children.Add(new TextBlock { Text = b.ArmadilhaDetectada, FontSize = 11, Foreground = Tema.Pincel(Tema.Texto3), TextWrapping = TextWrapping.Wrap });

            _biomasLista.Children.Add(new Border
            {
                Background = Tema.Pincel(Tema.Fundo1),
                BorderBrush = Tema.Pincel(Tema.Sup0),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(10, 7),
                Child = st
            });
        }

        string pngExistente = Path.Combine(pasta, "build", "mapa_vram_gs_4mb.png");
        if (File.Exists(pngExistente))
        {
            CarregarImagemMapaVram(pngExistente);
        }
    }

    private void AtualizarReceitaMaterialSelecionado()
    {
        int idx = _materiaisCombo.SelectedIndex;
        if (idx < 0 || idx >= _catalogoMateriais.Count) return;
        MaterialFalsaFisicaGs m = _catalogoMateriais[idx];
        _materialReceitaText.Text = $"{m.IntencaoArtista} — Receita GS/VU1: {m.ReceitaSilicio}";
    }

    private void CarregarImagemMapaVram(string pngPath)
    {
        try
        {
            using FileStream fs = File.OpenRead(pngPath);
            _mapaVramImage.Source = new Bitmap(fs);
            _mapaVramImage.IsVisible = true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
            System.Diagnostics.Trace.TraceWarning($"[Cockpit] Falha ao carregar PNG da VRAM: {ex.Message}");
        }
    }

    private void MostrarFeedback(string mensagem, bool erro)
    {
        _feedbackText.Text = mensagem;
        _feedbackText.Foreground = Tema.Pincel(erro ? Tema.Vermelho : Tema.Verde);
        _feedbackText.IsVisible = true;
    }

    private static string CorSaude(NivelSaude n) => n switch
    {
        NivelSaude.Critico => Tema.Vermelho,
        NivelSaude.Alerta => Tema.Amarelo,
        _ => Tema.Verde
    };

    private static TextBlock SecaoTitulo(string texto) => new()
    {
        Text = texto,
        FontSize = 15,
        FontWeight = FontWeight.Bold,
        Foreground = Tema.Pincel(Tema.Texto),
        Margin = new Thickness(0, 6, 0, 0)
    };

    private static Button BotaoAcao(string texto, string? nome, bool destaque = false)
    {
        var b = new Button
        {
            Content = texto,
            Padding = new Thickness(12, 6),
            CornerRadius = new CornerRadius(4),
            FontWeight = destaque ? FontWeight.Bold : FontWeight.SemiBold,
            Background = Tema.Pincel(destaque ? Tema.Azul : Tema.Sup0),
            Foreground = Tema.Pincel(destaque ? Tema.Fundo0 : Tema.Texto)
        };
        if (!string.IsNullOrWhiteSpace(nome)) b.Name = nome;
        return b;
    }

    private static Control ComMargem(Control c)
    {
        c.Margin = new Thickness(0, 0, 8, 6);
        return c;
    }
}
