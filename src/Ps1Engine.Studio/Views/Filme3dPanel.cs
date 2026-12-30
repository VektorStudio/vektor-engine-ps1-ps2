using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ps1Engine.Core.Filme3d;
using Ps1Engine.Core.Ps2.Captura;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// A linha do tempo do Filme 3D (item 54c): as 5 pistas da tomada (corpo, rosto, mãos, câmera e áudio) e a pista do flash
/// (item 57: o único efeito da linha do tempo) no tempo do filme, o corte (o trecho apagado fica de fora) e o quadro de
/// agora; um clique leva o quadro para lá.
/// </summary>
public sealed class Filme3dLinhaDoTempo : Control
{
    public static readonly string[] Pistas = ["Corpo", "Rosto", "Mãos", "Câmera", "Áudio", "Flash"];
    private Psmov3d? _t;
    private double[] _env = [];
    private double _ini, _fim, _agora;
    private IReadOnlyList<FlashFilme> _flashes = [];

    /// <summary>Os flashes do filme (o tempo deles conta do começo do corte).</summary>
    public IReadOnlyList<FlashFilme> Flashes
    {
        get => _flashes;
        set
        {
            _flashes = value;
            InvalidateVisual();
        }
    }

    /// <summary>O tempo (s da tomada) que o clique escolheu.</summary>
    public event Action<double>? Escolheu;

    public void Mostrar(Psmov3d? t, double[] envelope, double ini, double fim, double agora)
    {
        (_t, _env, _ini, _fim, _agora) = (t, envelope, ini, fim, agora);
        InvalidateVisual();
    }

    private double Duracao => Math.Max(_t?.Segundos ?? 0, 1e-6);

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height, rot = 62, faixa = (h - 4) / Pistas.Length;
        context.FillRectangle(new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x2E)), new Rect(0, 0, w, h));
        if (_t == null || w <= rot) return;
        double X(double s) => rot + (w - rot) * s / Duracao;
        var cores = new[] { Color.FromRgb(0xA6, 0xE3, 0xA1), Color.FromRgb(0xF5, 0xC2, 0xE7), Color.FromRgb(0xF9, 0xE2, 0xAF), Color.FromRgb(0x89, 0xB4, 0xFA), Color.FromRgb(0xFA, 0xB3, 0x87),
            Color.FromRgb(0xFF, 0xFF, 0xFF) };
        var texto = new SolidColorBrush(Color.FromRgb(0xCD, 0xD6, 0xF4));
        long a0 = _t.Quadros.Count > 0 ? _t.Quadros[0].Amostra : 0;
        int iJaw = _t.Nomes.ToList().IndexOf("jawOpen");
        for (int p = 0; p < Pistas.Length; p++)
        {
            double y = 2 + p * faixa;
            context.DrawText(new FormattedText(Pistas[p], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 11, texto), new Point(4, y + 2));
            var pincel = new SolidColorBrush(cores[p]);
            if (p == 5)
            {
                // o flash: o branco cheio no começo, sumindo até o fim dele (a força é a altura)
                foreach (FlashFilme f in _flashes)
                {
                    double x0 = X(_ini + f.T), x1 = Math.Max(x0 + 2, X(_ini + f.T + f.Segundos)), hh = Math.Clamp(f.Forca, 0, 1) * (faixa - 4);
                    var g = new StreamGeometry();
                    using (StreamGeometryContext c = g.Open())
                    {
                        c.BeginFigure(new Point(x0, y + faixa - 2), true);
                        c.LineTo(new Point(x0, y + faixa - 2 - hh));
                        c.LineTo(new Point(x1, y + faixa - 2));
                        c.EndFigure(true);
                    }
                    context.DrawGeometry(pincel, null, g);
                }
                continue;
            }
            if (p == 4)
            {
                for (int k = 0; k < _env.Length; k++)
                {
                    double hh = Math.Clamp(_env[k], 0, 1) * (faixa - 4);
                    context.FillRectangle(pincel, new Rect(X(k / 15.0), y + faixa - 2 - hh, Math.Max(1, X(1 / 15.0) - X(0)), hh));
                }
                continue;
            }
            foreach (QuadroFilme3d q in _t.Quadros)
            {
                double s = (double)(q.Amostra - a0) / _t.TaxaAudio, x = X(s);
                bool tem = p switch { 0 => q.Corpo != null, 1 => q.Feicoes != null, 2 => q.MaoEsquerda != null || q.MaoDireita != null, _ => q.Camera != null };
                if (!tem) continue;
                double alto = p == 1 && iJaw >= 0 && q.Feicoes != null && !float.IsNaN(q.Feicoes[iJaw]) ? Math.Clamp(0.25 + q.Feicoes[iJaw], 0, 1) : 1;
                context.FillRectangle(pincel, new Rect(x, y + (faixa - 4) * (1 - alto) + 2, Math.Max(1, (w - rot) / Math.Max(1, _t.Quadros.Count)), (faixa - 4) * alto));
            }
        }
        // fora do corte, apagado; o quadro de agora, uma linha
        var sombra = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0));
        context.FillRectangle(sombra, new Rect(rot, 0, Math.Max(0, X(_ini) - rot), h));
        context.FillRectangle(sombra, new Rect(X(_fim), 0, Math.Max(0, w - X(_fim)), h));
        context.DrawLine(new Pen(Brushes.White, 2), new Point(X(_agora), 0), new Point(X(_agora), h));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        double x = e.GetPosition(this).X, rot = 62;
        if (_t != null && x >= rot) Escolheu?.Invoke(Math.Clamp((x - rot) / (Bounds.Width - rot) * Duracao, 0, Duracao));
    }
}

/// <summary>
/// A aba 🎬 Filme 3D (item 54c), a mesma nas duas janelas: os filmes do projeto (o <c>filme3d.json</c>), importar a
/// tomada do app (.PSMOV3D) ou gravar a de exemplo, o corte, as pistas, a câmera, a âncora, o foley e o ducking; a linha do
/// tempo com as 5 pistas, a prévia do personagem do projeto no quadro escolhido (o desenho do vídeo) e a exportação nos 3
/// modos (54d): em tempo real no jogo (as cenas que já existem), em vídeo do console (STR/MPEG) e em MP4.
/// </summary>
public sealed class Filme3dPanel : UserControl
{
    private readonly Func<string?> _pasta;
    private readonly ListBox _lista = new() { Name = "Filme3dLista", Height = 110 };
    private readonly TextBox _nome = new() { Name = "Filme3dNome", Width = 150 };
    /* 29/10 (PS1): o filme como clipe de outro personagem (o inimigo das cenas) e com o nome do clipe que ele troca */
    private readonly TextBox _quem = new() { Name = "Filme3dPersonagem", Width = 130, Watermark = "o jogador" };
    private readonly TextBox _clipe = new() { Name = "Filme3dClipe", Width = 150, Watermark = "f3d_nome" };
    private readonly NumericUpDown _ini = new() { Name = "Filme3dInicio", Minimum = 0, Maximum = 600, Increment = 0.1m, FormatString = "0.00", Width = 110 };
    private readonly NumericUpDown _fim = new() { Name = "Filme3dFim", Minimum = 0, Maximum = 600, Increment = 0.1m, FormatString = "0.00", Width = 110 };
    private readonly NumericUpDown _dist = new() { Name = "Filme3dDistancia", Minimum = 0, Maximum = 50, Increment = 0.05m, FormatString = "0.00", Width = 110 };
    private readonly ComboBox _camera = new() { Name = "Filme3dCamera", ItemsSource = new[] { "Celular (ARCore)", "Fixa", "Jogo (sem câmera)" }, Width = 170 };
    private readonly NumericUpDown _ax = new() { Name = "Filme3dAncoraX", Minimum = -500, Maximum = 500, Increment = 0.5m, FormatString = "0.00", Width = 100 };
    private readonly NumericUpDown _az = new() { Name = "Filme3dAncoraZ", Minimum = -500, Maximum = 500, Increment = 0.5m, FormatString = "0.00", Width = 100 };
    private readonly NumericUpDown _ag = new() { Name = "Filme3dAncoraGraus", Minimum = -360, Maximum = 360, Increment = 15, FormatString = "0", Width = 90 };
    private readonly NumericUpDown _resp = new() { Name = "Filme3dRespiracao", Minimum = 0, Maximum = 1, Increment = 0.1m, FormatString = "0.0", Width = 80 };
    private readonly CheckBox _corpo = new() { Name = "Filme3dCorpo", Content = "Corpo" }, _rosto = new() { Name = "Filme3dRosto", Content = "Rosto" },
        _maos = new() { Name = "Filme3dMaos", Content = "Mãos" }, _audio = new() { Name = "Filme3dAudio", Content = "Áudio" },
        _suave = new() { Name = "Filme3dSuavizar", Content = "Filtro 1€" }, _foley = new() { Name = "Filme3dFoley", Content = "Passos (foley)" },
        _duck = new() { Name = "Filme3dDucking", Content = "Música baixa na fala" },
        _anda = new() { Name = "Filme3dAtorAnda", Content = "O ator anda" };
    /* 05/11/2026: o fundo do vídeo (o céu, uma cor, uma imagem de outro ambiente ou o verde de recorte) e a atmosfera */
    private readonly ComboBox _fundo = new() { Name = "Filme3dFundo", ItemsSource = new[] { "Céu (o de sempre)", "Uma cor", "Uma imagem (outro ambiente)", "Verde de recorte" }, Width = 220 };
    private readonly TextBox _fundoCor = new() { Name = "Filme3dFundoCor", Width = 90, Watermark = "#28283A" };
    private readonly TextBox _fundoImagem = new() { Name = "Filme3dFundoImagem", Width = 260, Watermark = "a imagem (relativa ao projeto)" };
    private readonly Button _fundoEscolher = new() { Name = "Filme3dFundoEscolher", Content = "🖼 Escolher a imagem..." };
    private readonly CheckBox _chao = new() { Name = "Filme3dChao", Content = "Chão quadriculado" },
        _neblina = new() { Name = "Filme3dNeblina", Content = "Neblina (atmosfera)" };
    private readonly TextBox _neblinaCor = new() { Name = "Filme3dNeblinaCor", Width = 90, Watermark = "#96A0AF" };
    private readonly NumericUpDown _neblinaPerto = new() { Name = "Filme3dNeblinaPerto", Minimum = 0, Maximum = 100, Increment = 0.5m, FormatString = "0.0", Width = 90 },
        _neblinaLonge = new() { Name = "Filme3dNeblinaLonge", Minimum = 0.5m, Maximum = 200, Increment = 1, FormatString = "0.0", Width = 90 };
    private readonly Filme3dLinhaDoTempo _linha = new() { Name = "Filme3dLinha", Height = 130 };
    private readonly Image _previa = new() { Name = "Filme3dPrevia", Width = 480, Height = 270, Stretch = Stretch.Uniform };
    private readonly Slider _quadro = new() { Name = "Filme3dQuadro", Minimum = 0, Maximum = 1, Width = 480 };
    /* 31/10 (item A da captura): a análise do movimento (o esqueleto de frente e de lado, os pés e os ângulos) */
    private readonly AnaliseMovimentoView _analise = new() { Name = "Filme3dAnalise", Height = 260 };
    private readonly TextBlock _analiseTexto = new() { Name = "Filme3dAnaliseTexto", TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0xBA, 0xC2, 0xDE)) };
    private List<QuadroAnalise> _analiseQ = [];
    private readonly TextBlock _status = new() { Name = "Filme3dStatus", TextWrapping = TextWrapping.Wrap, Foreground = Ps1Engine.Studio.Temas.Tema.Pincel(Ps1Engine.Studio.Temas.Tema.Texto) };
    private readonly TextBlock _avisos = new() { Name = "Filme3dAvisos", TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0xF9, 0xE2, 0xAF)) };
    private readonly Button _importar = new() { Name = "Filme3dImportar", Content = "📥 Importar tomada (.psmov3d ou .skel32)..." },
        _exemplo = new() { Name = "Filme3dExemplo", Content = "🧪 Tomada de exemplo" },
        _salvar = new() { Name = "Filme3dSalvar", Content = "💾 Salvar" },
        _tocar = new() { Name = "Filme3dTocar", Content = "▶ Tocar" },
        _expJogo = new() { Name = "Filme3dExportarJogo", Content = "🎮 Em tempo real no jogo" },
        _expVideo = new() { Name = "Filme3dExportarVideo", Content = "📼 Vídeo do console (STR / MPEG)" },
        _expMp4 = new() { Name = "Filme3dExportarMp4", Content = "🎞 MP4" };
    private readonly Button _flashAqui = new() { Name = "Filme3dFlashAqui", Content = "⚡ Flash aqui" },
        _flashTirar = new() { Name = "Filme3dFlashTirar", Content = "✖ Tirar o flash" };
    private readonly NumericUpDown _flashSeg = new() { Name = "Filme3dFlashSegundos", Minimum = 0.05m, Maximum = (decimal)Filme3dArquivo.FlashSegundosMax, Increment = 0.05m, Value = 0.25m, FormatString = "0.00", Width = 100 },
        _flashForca = new() { Name = "Filme3dFlashForca", Minimum = 0.1m, Maximum = 1, Increment = 0.1m, Value = 1, FormatString = "0.0", Width = 80 };
    private readonly TextBlock _flashLista = new() { Name = "Filme3dFlashLista", VerticalAlignment = VerticalAlignment.Center, Foreground = Ps1Engine.Studio.Temas.Tema.Pincel(Ps1Engine.Studio.Temas.Tema.Texto) };
    private Filme3dArquivo _arq = new();
    private Filme3dDef? _f;
    private Filme3dEstudio.Montado? _m;
    private bool _carregando;
    private Psmov3d? _tomada;
    private double[] _env = [];
    private readonly DispatcherTimer _relogio = new() { Interval = TimeSpan.FromMilliseconds(1001.0 / 30.0) };

    /// <summary>O console do projeto (o que a exportação faz depende dele).</summary>
    public ConsoleFilme Console => _pasta() is { } p ? Filme3dEstudio.ConsoleDo(p) : ConsoleFilme.Ps1;

    public Filme3dPanel(Func<string?> pasta)
    {
        _pasta = pasta;
        Name = "Filme3dPainel";
        StackPanel Linha(params Control[] c)
        {
            var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            foreach (Control x in c) s.Children.Add(x);
            return s;
        }
        // pelo tema (DS3, 17/11): o branco fixo sumia nos temas claros
        TextBlock R(string t) => new() { Text = t, VerticalAlignment = VerticalAlignment.Center, Foreground = Ps1Engine.Studio.Temas.Tema.Pincel(Ps1Engine.Studio.Temas.Tema.Texto) };
        var raiz = new StackPanel { Spacing = 8, Margin = new Thickness(8) };
        raiz.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0xBA, 0xC2, 0xDE)),
            Text = "🎬 Filme 3D: a tomada do app de captura (o modo Filme 3D: corpo, mãos, as 52 feições do rosto, a câmera do ARCore e o som) no personagem do projeto. " +
                   "O tempo é o do console (29,97 quadros por segundo no NTSC, pelo relógio do áudio). Exporte em tempo real (a cena do jogo), em vídeo do console ou em MP4.",
        });
        raiz.Children.Add(Linha(_importar, _exemplo, _salvar));
        raiz.Children.Add(_lista);
        raiz.Children.Add(Linha(R("Nome"), _nome, R("Corte de"), _ini, R("até"), _fim, R("s (0 = o fim)")));
        raiz.Children.Add(Linha(R("Câmera"), _camera, R("Distância do celular ao ator no começo (m)"), _dist));
        ToolTip.SetTip(_quem, "PS1: o personagem que recebe o clipe (vazio = o jogador; ex.: Otis, um inimigo das salas). Com outro personagem ou com o nome do clipe, o filme é só o clipe dele: sem cena nem câmera");
        ToolTip.SetTip(_clipe, "PS1: o nome do clipe (vazio = f3d_nome). Um nome que o personagem já tem troca o clipe: morrer, ser atingido, queimar, de joelhos, ser atingido cabeca/tronco/braco/perna");
        raiz.Children.Add(Linha(R("Clipe de"), _quem, R("com o nome"), _clipe, R("(PS1: troca o clipe com esse nome no próximo build)")));
        raiz.Children.Add(Linha(R("Âncora: x"), _ax, R("z"), _az, R("graus"), _ag, R("Respiração"), _resp));
        ToolTip.SetTip(_duck, "Ligado: a música abaixa sozinha nas falas da tomada (no PS1, as chaves da trilha 🔉 Música da cena). Desligado: a trilha 🔉 Música que você puser à mão na aba Cenas (regravar o filme não apaga)");
        ToolTip.SetTip(_anda, "DT-334: com os pontos na imagem e a lente do ARCore (o app novo), o quadril sai de onde o ator estava em cada quadro e a distância do celular fica medida. Desligado (ou na tomada antiga), o ator fica na âncora. O clipe de personagem fica sempre no lugar");
        raiz.Children.Add(Linha(_corpo, _rosto, _maos, _audio, _suave, _foley, _duck, _anda));
        ToolTip.SetTip(_fundo, "O fundo do vídeo (STR do PS1, MPEG do PS2 e MP4): o céu de sempre, uma cor, uma imagem de outro ambiente ou lugar, ou o verde de recorte (sem o chão) para juntar com outro vídeo depois. Em tempo real, o fundo é a sala do jogo");
        ToolTip.SetTip(_neblina, "A neblina cobre o que está longe com a cor dela (de 'perto' a 'longe', em metros); o fundo fica com 35% dela");
        raiz.Children.Add(Linha(R("Fundo do vídeo"), _fundo, R("cor"), _fundoCor, _fundoImagem, _fundoEscolher, _chao));
        raiz.Children.Add(Linha(_neblina, R("cor"), _neblinaCor, R("de"), _neblinaPerto, R("até"), _neblinaLonge, R("m")));
        raiz.Children.Add(_linha);
        raiz.Children.Add(Linha(R("Flash (o único efeito da linha do tempo; tremor, filtros e partículas são do jogo):"), _flashAqui, R("some em"), _flashSeg, R("s, força"), _flashForca, _flashTirar, _flashLista));
        raiz.Children.Add(Linha(_tocar, _quadro));
        raiz.Children.Add(_previa);
        raiz.Children.Add(new Expander
        {
            Header = "📈 Análise do movimento (os ângulos, os pés no chão, a passada: veja se a tomada presta antes do build)",
            Content = new StackPanel { Spacing = 4, Children = { _analise, _analiseTexto } },
        });
        raiz.Children.Add(Linha(_expJogo, _expVideo, _expMp4));
        raiz.Children.Add(_status);
        raiz.Children.Add(_avisos);
        Content = new ScrollViewer { Content = raiz };
        _lista.SelectionChanged += (_, _) => Escolher(_lista.SelectedIndex);
        _importar.Click += async (_, _) => await Importar();
        _exemplo.Click += (_, _) => Exemplo();
        _salvar.Click += (_, _) => Salvar();
        _quadro.PropertyChanged += (_, e) =>
        {
            if (e.Property == Avalonia.Controls.Primitives.RangeBase.ValueProperty) MostrarQuadro();
        };
        _linha.Escolheu += s =>
        {
            if (_f == null || _m == null) return;
            double rel = s - _f.Inicio;
            _quadro.Value = Math.Clamp(Math.Round(rel * _m.Assado.QuadrosPorSegundo), 0, _quadro.Maximum);
        };
        _tocar.Click += (_, _) =>
        {
            if (_relogio.IsEnabled) _relogio.Stop();
            else _relogio.Start();
            _tocar.Content = _relogio.IsEnabled ? "⏸ Parar" : "▶ Tocar";
        };
        _relogio.Tick += (_, _) => _quadro.Value = _quadro.Value + 1 > _quadro.Maximum ? 0 : _quadro.Value + 1;
        _flashAqui.Click += (_, _) => PorFlash();
        _flashTirar.Click += (_, _) => TirarFlash();
        _expJogo.Click += async (_, _) => await Exportar(ModoExportacao.TempoReal);
        _expVideo.Click += async (_, _) => await Exportar(ModoExportacao.VideoConsole);
        _expMp4.Click += async (_, _) => await Exportar(ModoExportacao.Mp4);
        foreach (Control c in new Control[] { _ini, _fim, _dist, _ax, _az, _ag, _resp, _neblinaPerto, _neblinaLonge })
            ((NumericUpDown)c).ValueChanged += (_, _) => Mudou();
        foreach (CheckBox c in new[] { _corpo, _rosto, _maos, _audio, _suave, _foley, _duck, _anda, _chao, _neblina })
            c.IsCheckedChanged += (_, _) => Mudou();
        _fundo.SelectionChanged += (_, _) => Mudou();
        _fundoCor.LostFocus += (_, _) => Mudou();
        _fundoImagem.LostFocus += (_, _) => Mudou();
        _neblinaCor.LostFocus += (_, _) => Mudou();
        _fundoEscolher.Click += async (_, _) => await EscolherFundo();
        _camera.SelectionChanged += (_, _) => Mudou();
        _nome.LostFocus += (_, _) => Mudou();
        _quem.LostFocus += (_, _) => Mudou();
        _clipe.LostFocus += (_, _) => Mudou();
    }

    /// <summary>Lê o filme3d.json do projeto (ao abrir a aba ou trocar de projeto).</summary>
    public void Recarregar()
    {
        string? p = _pasta();
        _arq = p != null ? Filme3dArquivo.Ler(p) : new Filme3dArquivo();
        AtualizarLista(0);
    }

    private void AtualizarLista(int escolher)
    {
        _lista.ItemsSource = _arq.Filmes.Select(f => $"{f.Nome}  ({f.Tomada})").ToList();
        _lista.SelectedIndex = _arq.Filmes.Count == 0 ? -1 : Math.Clamp(escolher, 0, _arq.Filmes.Count - 1);
        if (_arq.Filmes.Count == 0)
        {
            _f = null;
            _m = null;
            _status.Text = "Nenhum filme: importe a tomada do app (.psmov3d) ou grave a de exemplo.";
        }
    }

    private void Escolher(int i)
    {
        _f = i >= 0 && i < _arq.Filmes.Count ? _arq.Filmes[i] : null;
        if (_f == null) return;
        _carregando = true;
        _nome.Text = _f.Nome;
        _quem.Text = _f.Personagem;
        _clipe.Text = _f.ClipeNome;
        _ini.Value = (decimal)_f.Inicio;
        _fim.Value = (decimal)_f.Fim;
        _dist.Value = (decimal)(_f.DistanciaM ?? 0);
        _camera.SelectedIndex = (int)_f.Camera;
        _ax.Value = (decimal)_f.AncoraX;
        _az.Value = (decimal)_f.AncoraZ;
        _ag.Value = (decimal)_f.AncoraYaw;
        _resp.Value = (decimal)_f.Respiracao;
        _corpo.IsChecked = _f.Corpo;
        _rosto.IsChecked = _f.Rosto;
        _maos.IsChecked = _f.Maos;
        _audio.IsChecked = _f.Audio;
        _suave.IsChecked = _f.Suavizar;
        _foley.IsChecked = _f.Foley;
        _duck.IsChecked = _f.Ducking;
        _anda.IsChecked = _f.AtorAnda;
        _fundo.SelectedIndex = Math.Max(0, Array.IndexOf(Filme3dDef.Fundos, _f.Fundo));
        _fundoCor.Text = Hex(_f.FundoCor);
        _fundoImagem.Text = _f.FundoImagem;
        _chao.IsChecked = _f.Chao;
        _neblina.IsChecked = _f.Neblina;
        _neblinaCor.Text = Hex(_f.NeblinaCor);
        _neblinaPerto.Value = (decimal)_f.NeblinaPerto;
        _neblinaLonge.Value = (decimal)_f.NeblinaLonge;
        _carregando = false;
        Remontar();
    }

    private void Mudou()
    {
        if (_carregando || _f == null) return;
        if (Filme3dArquivo.NomeValidoPublico(_nome.Text ?? "")) _f.Nome = _nome.Text!;
        _f.Personagem = (_quem.Text ?? "").Trim();
        _f.ClipeNome = (_clipe.Text ?? "").Trim();
        _f.Inicio = (double)(_ini.Value ?? 0);
        _f.Fim = (double)(_fim.Value ?? 0);
        _f.DistanciaM = _dist.Value is > 0 ? (float)_dist.Value.Value : null;
        _f.Camera = (CameraFilme)Math.Max(0, _camera.SelectedIndex);
        _f.AncoraX = (float)(_ax.Value ?? 0);
        _f.AncoraZ = (float)(_az.Value ?? 0);
        _f.AncoraYaw = (float)(_ag.Value ?? 0);
        _f.Respiracao = (float)(_resp.Value ?? 0);
        _f.Corpo = _corpo.IsChecked == true;
        _f.Rosto = _rosto.IsChecked == true;
        _f.Maos = _maos.IsChecked == true;
        _f.Audio = _audio.IsChecked == true;
        _f.Suavizar = _suave.IsChecked == true;
        _f.Foley = _foley.IsChecked == true;
        _f.Ducking = _duck.IsChecked == true;
        _f.AtorAnda = _anda.IsChecked == true;
        _f.Fundo = Filme3dDef.Fundos[Math.Clamp(_fundo.SelectedIndex, 0, Filme3dDef.Fundos.Length - 1)];
        _f.FundoCor = DeHex(_fundoCor.Text, _f.FundoCor);
        _f.FundoImagem = (_fundoImagem.Text ?? "").Trim();
        _f.Chao = _chao.IsChecked == true;
        _f.Neblina = _neblina.IsChecked == true;
        _f.NeblinaCor = DeHex(_neblinaCor.Text, _f.NeblinaCor);
        _f.NeblinaPerto = (float)(_neblinaPerto.Value ?? 3);
        _f.NeblinaLonge = (float)(_neblinaLonge.Value ?? 14);
        Remontar();
    }

    /// <summary>(05/11/2026) A cor em "#RRGGBB" para a tela.</summary>
    internal static string Hex(int[] c) => c is { Length: 3 } ? $"#{c[0]:X2}{c[1]:X2}{c[2]:X2}" : "";

    /// <summary>A cor de "#RRGGBB" (ou "RRGGBB"); se não for uma cor, fica a de antes.</summary>
    internal static int[] DeHex(string? t, int[] antes)
    {
        string h = (t ?? "").Trim().TrimStart('#');
        if (h.Length != 6 || !int.TryParse(h, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out int v)) return antes;
        return [(v >> 16) & 255, (v >> 8) & 255, v & 255];
    }

    /// <summary>Escolhe a imagem do fundo; dentro do projeto fica o caminho relativo, fora dele é copiada para filme3d/fundos.</summary>
    private async Task EscolherFundo()
    {
        string? p = _pasta();
        if (p == null || _f == null || TopLevel.GetTopLevel(this) is not { } top) return;
        var r = await top.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "A imagem do fundo do filme",
            FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType("Imagens") { Patterns = ["*.png", "*.jpg", "*.jpeg"] }],
        });
        if (r.Count == 0 || r[0].TryGetLocalPath() is not { } arq) return;
        string rel = Path.GetRelativePath(p, arq);
        if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel))
        {
            string dest = Path.Combine(p, "filme3d", "fundos", Path.GetFileName(arq));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(arq, dest, true);
            rel = Path.GetRelativePath(p, dest);
        }
        _fundoImagem.Text = rel.Replace('\\', '/');
        _fundo.SelectedIndex = 2;
        Mudou();
    }

    /// <summary>Monta o filme no personagem (a prévia e a linha do tempo) com o que está na tela.</summary>
    public void Remontar()
    {
        string? p = _pasta();
        _m = null;
        if (p == null || _f == null) return;
        var (erros, avisos) = _arq.Validar(p);
        var problemas = new List<string>();
        if (!erros.Any(e => e.Contains($"\"{_f.Nome}\"", StringComparison.Ordinal))) _m = Filme3dEstudio.Montar(p, _f, problemas);
        Psmov3d? t = null;
        double[] env = [];
        try
        {
            t = Psmov3d.Ler(Filme3dArquivo.Tomada(p, _f));
            if (t.AudioBytes > 0)
            {
                using var ms = new MemoryStream();
                t.CopiarAudio(ms);
                var (pcm, taxa) = Core.Assets.Audio.WavReader.Decode(ms.ToArray());
                env = Core.Audio.LipSync.Envelope(pcm, (int)taxa);
                double max = env.Length > 0 ? env.Max() : 0;
                if (max > 0) env = [.. env.Select(x => x / max)];
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            problemas.Add(ex.Message);
        }
        double fim = _f.Fim > 0 ? _f.Fim : t?.Segundos ?? 0;
        _quadro.Maximum = Math.Max(0, (_m?.Assado.Quadros.Count ?? 1) - 1);
        _tomada = t;
        _env = env;
        _linha.Flashes = _f.Flashes;
        _flashLista.Text = _f.Flashes.Count == 0 ? "nenhum" : string.Join("  ", _f.Flashes.Select(x => x.T.ToString("0.00", CultureInfo.InvariantCulture) + " s"));
        _linha.Mostrar(t, env, _f.Inicio, fim, _f.Inicio + (_m != null ? _m.Assado.TempoDoQuadro((int)_quadro.Value) : 0));
        var ci = CultureInfo.InvariantCulture;
        _status.Text = _m != null
            ? string.Create(ci, $"{Filme3dEstudio.ConsoleDo(p)}: {_m.Assado.Quadros.Count} quadros a {_m.Assado.QuadrosPorSegundo:0.##} por segundo ({_m.Assado.Segundos:0.##} s), {_m.Malha.NOssos} ossos, {_m.Morphs.Count} alvos de morph do rosto; passos em {string.Join(" ", Filme3dExportar.Passos(_m.Assado).Select(x => x.ToString("0.0", ci)))} s.")
            : "O filme não monta: " + string.Join(" ", erros.Where(e => e.Contains($"\"{_f.Nome}\"", StringComparison.Ordinal)).Concat(problemas.Where(x => !x.StartsWith("aviso: ", StringComparison.Ordinal))));
        _avisos.Text = string.Join("\n", avisos.Where(a => a.Contains($"\"{_f.Nome}\"", StringComparison.Ordinal)).Concat(problemas.Where(x => x.StartsWith("aviso: ", StringComparison.Ordinal)).Select(x => x[7..]))
            .Concat(_m?.Assado.Avisos ?? []).Select(a => "⚠ " + a));
        if (_m != null)
        {
            var (qa, resumo) = AnaliseMovimento.Analisar(_m.Assado);
            _analiseQ = qa;
            _analiseTexto.Text = resumo.Texto();
        }
        else
        {
            _analiseQ = [];
            _analiseTexto.Text = "";
        }
        MostrarQuadro();
    }

    private void MostrarQuadro()
    {
        if (_m == null || _f == null)
        {
            _previa.Source = null;
            _analise.Mostrar(null, [], 0);
            return;
        }
        int k = (int)Math.Round(_quadro.Value);
        _analise.Mostrar(_m.Assado, _analiseQ, k);
        int[] px = Filme3dEstudio.Previa(_m, _f, k, 480, 270, _pasta());
        var bmp = new WriteableBitmap(new PixelSize(480, 270), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (ILockedFramebuffer fb = bmp.Lock())
            for (int y = 0; y < 270; y++) System.Runtime.InteropServices.Marshal.Copy(px, y * 480, fb.Address + y * fb.RowBytes, 480);
        _previa.Source = bmp;
        _linha.Mostrar(_tomada, _env, _f.Inicio, _f.Fim > 0 ? _f.Fim : _tomada?.Segundos ?? 0, _f.Inicio + _m.Assado.TempoDoQuadro(k));
    }

    /// <summary>O tempo (s do filme, desde o começo do corte) do quadro escolhido.</summary>
    private double Agora() => _m != null ? _m.Assado.TempoDoQuadro((int)Math.Round(_quadro.Value)) : 0;

    /// <summary>Um flash no quadro escolhido, com a duração e a força dos campos (a aba e o teste chamam).</summary>
    public void PorFlash()
    {
        if (_f == null) return;
        if (_f.Flashes.Count >= Filme3dArquivo.FlashesMax)
        {
            _status.Text = $"O filme já tem {Filme3dArquivo.FlashesMax} flashes (o máximo: a cena do PS1 leva 8 fades).";
            return;
        }
        double t = Agora();
        _f.Flashes.RemoveAll(x => Math.Abs(x.T - t) < 1e-3);
        _f.Flashes.Add(new FlashFilme { T = Math.Round(t, 3), Segundos = (double)(_flashSeg.Value ?? 0.25m), Forca = (float)(_flashForca.Value ?? 1) });
        _f.Flashes.Sort((a, b) => a.T.CompareTo(b.T));
        Remontar();
    }

    /// <summary>Tira o flash mais perto do quadro escolhido (a aba e o teste chamam).</summary>
    public void TirarFlash()
    {
        if (_f == null || _f.Flashes.Count == 0) return;
        double t = Agora();
        _f.Flashes.Remove(_f.Flashes.MinBy(x => Math.Abs(x.T - t))!);
        Remontar();
    }

    private void Salvar()
    {
        if (_pasta() is not { } p) return;
        _arq.Salvar(p);
        var (erros, _) = _arq.Validar(p);
        _status.Text = erros.Count == 0 ? $"Gravado o {Filme3dArquivo.Arquivo} ({_arq.Filmes.Count} filme(s))." : "Gravado, mas com erros: " + string.Join(" ", erros);
    }

    /// <summary>Importa uma tomada (a aba e o teste chamam).</summary>
    public void ImportarArquivo(string psmov3d)
    {
        if (_pasta() is not { } p) return;
        try
        {
            Filme3dDef f = _arq.Importar(p, psmov3d);
            _arq.Salvar(p);
            AtualizarLista(_arq.Filmes.IndexOf(f));
            if (f.Camera == CameraFilme.Celular && f.DistanciaM == null) _status.Text = $"Importado \"{f.Nome}\". Falta a distância do celular ao ator no começo (o celular não mede a profundidade).";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _status.Text = "A tomada não abre: " + ex.Message;
        }
    }

    private async Task Importar()
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        IReadOnlyList<IStorageFile> arqs = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "A tomada do Filme 3D (.psmov3d) ou o esqueleto do Modelo 3D / FreeMoCap (.skel32)", AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Tomada do Filme 3D ou esqueleto capturado") { Patterns = ["*.psmov3d", "*.skel32"] }],
        });
        if (arqs.Count > 0 && arqs[0].TryGetLocalPath() is { } caminho) ImportarArquivo(caminho);
    }

    /// <summary>Grava a tomada sintética (sem o celular) e importa, já com a distância do celular dela.</summary>
    public void Exemplo()
    {
        if (_pasta() is not { } p) return;
        string tmp = Path.Combine(Path.GetTempPath(), "exemplo_" + Guid.NewGuid().ToString("N")[..6] + ".psmov3d");
        Filme3dExemplo.Gravar(tmp, 4.0);
        ImportarArquivo(tmp);
        File.Delete(tmp);
        if (_f != null)
        {
            _f.DistanciaM = System.Numerics.Vector3.Distance(Filme3dExemplo.Camera(0, 4).Pos, new System.Numerics.Vector3(0, Filme3dExemplo.AlturaQuadril, 0));
            _arq.Salvar(p);
            Escolher(_lista.SelectedIndex);
        }
    }

    /// <summary>Uma exportação terminou: quem mostra as cinemáticas relê o arquivo.</summary>
    public event Action? Exportou;

    /// <summary>Exporta o filme escolhido (grava o filme3d.json antes). A aba e o teste chamam.</summary>
    public async Task<ResultadoFilme3d?> Exportar(ModoExportacao modo)
    {
        if (_pasta() is not { } p || _f == null) return null;
        _arq.Salvar(p);
        string nome = _f.Nome;
        _status.Text = modo == ModoExportacao.TempoReal ? "Exportando..." : "Desenhando os quadros e chamando o FFmpeg...";
        ResultadoFilme3d r = await Task.Run(() => Filme3dEstudio.Exportar(p, nome, modo));
        Exportou?.Invoke();
        _status.Text = (r.Ok ? "✅ " : "❌ ") + r.Mensagem;
        _avisos.Text = string.Join("\n", r.Avisos.Select(a => "⚠ " + a));
        return r;
    }
}
