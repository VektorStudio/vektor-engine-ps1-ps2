using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Jogo2d;
using Ps1Engine.Core.Ps2;
using SkiaSharp;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// O editor do jogo 2D (item 51d/51e e item 46): abre um projeto com o <c>jogo2d.json</c>, de PS1 ou de PS2 (o build e o
/// emulador são os de cada console, nunca um no lugar do outro). A regra fica no Core: <see cref="Mapa2dEditor"/>,
/// <see cref="Jogo2dPrevia"/> e <see cref="Jogo2dGerador"/>.
/// </summary>
public partial class Editor2dWindow : Window
{
    private readonly string _pasta = "", _root = "";
    private readonly bool _ps2;
    private Jogo2dInfo _info = new();
    private readonly Dictionary<string, Mapa2dEditor> _mapas = new(StringComparer.Ordinal);
    private string? _fase;
    private int _camada, _bloco = 1, _zoom = 2, _quadro;
    private bool _pintando, _sincronizando;
    private (int X, int Y)? _inicioRet;
    private string? _sprite;
    private Sprite2dInfo _spriteInfo = new();
    private Motor2dFile _motor2d = new();
    private int _lutaGolpeIdx;
    private readonly DispatcherTimer _animTimer = new();
    private int _animQuadro;

    public Editor2dWindow()
    {
        InitializeComponent();
    }

    public Editor2dWindow(string pasta, bool ps2, string root) : this()
    {
        _pasta = Path.GetFullPath(pasta);
        _ps2 = ps2;
        _root = root;
        TituloText.Text = $"Editor 2D — {Path.GetFileName(_pasta)} ({(ps2 ? "PS2" : "PS1")})";
        Title = $"Editor 2D — {Path.GetFileName(_pasta)} ({(ps2 ? "PS2" : "PS1")})";
        Motor2dBotao.IsVisible = !ps2;
        AbaLuta2d.IsVisible = !ps2;
        _animTimer.Tick += (_, _) => PassoAnim();
        Carregar();
    }

    /// <summary>A pasta do projeto aberto (para os testes).</summary>
    public string Pasta => _pasta;

    /// <summary>O editor do mapa da fase escolhida (para os testes).</summary>
    public Mapa2dEditor? MapaAtual => _fase != null && _mapas.TryGetValue(_fase, out Mapa2dEditor? m) ? m : null;

    private void Status(string s) => StatusText.Text = s;

    // ------------------------------------------------------------ carregar e gravar

    private void Carregar()
    {
        _info = Jogo2dInfo.Ler(_pasta) ?? new Jogo2dInfo();
        TituloJogoBox.Text = _info.Titulo;
        _mapas.Clear();
        foreach (string f in _info.Fases)
        {
            string arq = Mapa2d.Caminho(_pasta, f);
            if (File.Exists(arq)) _mapas[f] = new Mapa2dEditor(Mapa2d.Ler(arq));
        }
        string blocos = Path.Combine(_pasta, "assets", "blocos");
        TilesetBox.ItemsSource = Directory.Exists(blocos) ? Directory.GetFiles(blocos, "*.png").Select(Path.GetFileNameWithoutExtension).Order().ToList() : new List<string?>();
        AtualizarSprites();
        AtualizarFases();
        if (_info.Fases.Count > 0) FasesLista.SelectedIndex = 0;
        _motor2d = Motor2dFile.TryLoad(_pasta) ?? new Motor2dFile();
        if (_motor2d.Moves.Length < 3) _motor2d.Moves = new Motor2dFile().Moves;
        _lutaGolpeIdx = Math.Clamp(LutaGolpeBox.SelectedIndex, 0, 2);
        CarregarGolpeLuta();
        Status($"{_info.Fases.Count} fase(s), {Jogo2dGerador.PastasSprites(_pasta).Count} sprite(s). Botão esquerdo pinta, o direito apaga.");
    }

    private void AtualizarFases()
    {
        _sincronizando = true;
        int sel = FasesLista.SelectedIndex;
        FasesLista.ItemsSource = _info.Fases.Select(f => _mapas.TryGetValue(f, out var m) ? $"{f} ({m.Mapa.Genero})" : $"{f} (sem mapa)").ToList();
        FasesLista.SelectedIndex = Math.Min(sel, _info.Fases.Count - 1);
        _sincronizando = false;
    }

    private void AtualizarSprites()
    {
        List<string> nomes = [.. Jogo2dGerador.PastasSprites(_pasta).Select(Path.GetFileName).OfType<string>()];
        SpritesLista.ItemsSource = nomes;
        SpriteObjetoBox.ItemsSource = nomes;
        if (nomes.Count > 0 && SpriteObjetoBox.SelectedIndex < 0) SpriteObjetoBox.SelectedIndex = 0;
    }

    /// <summary>Grava o jogo2d.json e os mapas abertos.</summary>
    public void Salvar()
    {
        _info.Titulo = string.IsNullOrWhiteSpace(TituloJogoBox.Text) ? _info.Titulo : TituloJogoBox.Text.Trim();
        _info.Gravar(_pasta);
        foreach (var (f, m) in _mapas) m.Mapa.Gravar(Mapa2d.Caminho(_pasta, f));
        Status($"✔ Gravado: o jogo2d.json e {_mapas.Count} mapa(s).");
    }

    private void OnSalvarClick(object? sender, RoutedEventArgs e) => Salvar();

    private void OnExportarMotor2dClick(object? sender, RoutedEventArgs e)
    {
        Salvar();
        AplicarGolpeLuta();
        if (MapaAtual is not { } ed)
        {
            Status("✖ Nenhuma fase selecionada para exportar ao Motor 2D PS1.");
            return;
        }
        var cfg = Motor2dFile.FromMapa2d(ed.Mapa);
        cfg.Moves = _motor2d.Moves;
        _motor2d = cfg;
        _motor2d.Save(_pasta);
        Motor2dCodegen.WriteToProject(_pasta, _motor2d);
        Status($"🎮 Exportado para Motor 2D PS1: motor2d.json + {Motor2dCodegen.RelPath} (use 'modo_2d 1' ou 'modo_2d 2' no eventos.ps1s).");
    }

    private void CarregarGolpeLuta()
    {
        if (LutaStartupBox == null || _motor2d.Moves.Length < 3) return;
        _sincronizando = true;
        try
        {
            Motor2dFightMove m = _motor2d.Moves[Math.Clamp(_lutaGolpeIdx, 0, 2)];
            LutaStartupBox.Value = m.Startup;
            LutaActiveBox.Value = m.Active;
            LutaRecoveryBox.Value = m.Recovery;
            LutaDamageBox.Value = m.Damage;
            LutaChipBox.Value = m.Chip;
            LutaStunBox.Value = m.StunFrames;
            LutaKnockBox.Value = m.Knockback;
            LutaHitDxBox.Value = m.HitDx;
            LutaHitDyBox.Value = m.HitDy;
            LutaHitWBox.Value = m.HitW;
            LutaHitHBox.Value = m.HitH;
            int total = m.Startup + m.Active + m.Recovery;
            LutaResumoText.Text = string.Create(CultureInfo.InvariantCulture,
                $"Total: {total} quadros ({m.Startup}+{m.Active}+{m.Recovery}) | Dano {m.Damage} (chip {m.Chip}) | Hitbox ({m.HitDx}, {m.HitDy}) {m.HitW}x{m.HitH} px");
        }
        finally
        {
            _sincronizando = false;
        }
    }

    private void AplicarGolpeLuta()
    {
        if (_sincronizando || LutaStartupBox == null || _motor2d.Moves.Length < 3) return;
        Motor2dFightMove m = _motor2d.Moves[Math.Clamp(_lutaGolpeIdx, 0, 2)];
        m.Startup = (byte)Math.Clamp((int)(LutaStartupBox.Value ?? m.Startup), 1, 60);
        m.Active = (byte)Math.Clamp((int)(LutaActiveBox.Value ?? m.Active), 1, 60);
        m.Recovery = (byte)Math.Clamp((int)(LutaRecoveryBox.Value ?? m.Recovery), 1, 90);
        m.Damage = (byte)Math.Clamp((int)(LutaDamageBox.Value ?? m.Damage), 1, 100);
        m.Chip = (byte)Math.Clamp((int)(LutaChipBox.Value ?? m.Chip), 0, 50);
        m.StunFrames = (byte)Math.Clamp((int)(LutaStunBox.Value ?? m.StunFrames), 1, 90);
        m.Knockback = (short)Math.Clamp((int)(LutaKnockBox.Value ?? m.Knockback), 0, 40);
        m.HitDx = (short)Math.Clamp((int)(LutaHitDxBox.Value ?? m.HitDx), -80, 120);
        m.HitDy = (short)Math.Clamp((int)(LutaHitDyBox.Value ?? m.HitDy), -100, 40);
        m.HitW = (short)Math.Clamp((int)(LutaHitWBox.Value ?? m.HitW), 4, 120);
        m.HitH = (short)Math.Clamp((int)(LutaHitHBox.Value ?? m.HitH), 4, 100);
    }

    private void OnLutaGolpeMudou(object? sender, SelectionChangedEventArgs e)
    {
        if (_sincronizando || LutaGolpeBox == null || LutaGolpeBox.SelectedIndex < 0) return;
        AplicarGolpeLuta();
        _lutaGolpeIdx = Math.Clamp(LutaGolpeBox.SelectedIndex, 0, 2);
        CarregarGolpeLuta();
    }

    private void OnLutaSalvarClick(object? sender, RoutedEventArgs e)
    {
        AplicarGolpeLuta();
        if (MapaAtual is { } ed)
        {
            var cfg = Motor2dFile.FromMapa2d(ed.Mapa);
            cfg.Moves = _motor2d.Moves;
            _motor2d = cfg;
        }
        _motor2d.Save(_pasta);
        Motor2dCodegen.WriteToProject(_pasta, _motor2d);
        CarregarGolpeLuta();
        Status($"🥊 Golpe #{_lutaGolpeIdx} salvo e exportado em motor2d.json + {Motor2dCodegen.RelPath}!");
    }

    private void OnConferirClick(object? sender, RoutedEventArgs e)
    {
        Salvar();
        var p = new List<string>();
        string tmp = Path.Combine(Path.GetTempPath(), "editor2d_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            foreach (string f in Directory.GetFiles(Path.Combine(_pasta, "assets"), "*", SearchOption.AllDirectories))
            {
                string d = Path.Combine(tmp, "assets", Path.GetRelativePath(Path.Combine(_pasta, "assets"), f));
                Directory.CreateDirectory(Path.GetDirectoryName(d)!);
                File.Copy(f, d);
            }
            File.Copy(Path.Combine(_pasta, Jogo2dInfo.Arquivo), Path.Combine(tmp, Jogo2dInfo.Arquivo));
            bool ok = Jogo2dGerador.Gerar(tmp, _ps2 ? Console2d.Ps2 : Console2d.Ps1, p);
            SaidaBox.Text = string.Join("\n", p.Prepend(ok ? "OK: o jogo monta." : "O jogo não monta:"));
            Status(ok ? $"✔ O jogo monta para o {(_ps2 ? "PS2" : "PS1")}{(p.Count > 0 ? $" ({p.Count} aviso(s), veja 📜 Build)" : "")}." : "✖ O jogo não monta: veja 📜 Build.");
            if (!ok) Abas.SelectedItem = AbaSaida;
        }
        finally
        {
            try
            {
                Directory.Delete(tmp, true);
            }
            catch (IOException)
            {
                // pasta temporária
            }
        }
    }

    private async void OnCompilarClick(object? sender, RoutedEventArgs e) => await Compilar();

    private async Task<bool> Compilar()
    {
        Salvar();
        CompilarBotao.IsEnabled = JogarBotao.IsEnabled = false;
        SaidaBox.Text = "";
        Abas.SelectedItem = AbaSaida;
        Status("Compilando...");
        bool ok;
        try
        {
            if (_ps2)
            {
                Ps2Build b = await Task.Run(() => Ps2Projeto.Compilar(new Ps2Ferramentas(_root), _pasta));
                SaidaBox.Text = string.Join("\n", b.Log.TakeLast(40).Concat(b.Problemas.Select(p => "✖ " + p)));
                ok = b.Ok;
            }
            else
            {
                var linhas = new List<string>();
                Ps1BuildResult r = await Task.Run(() => Ps1ProjectBuilder.BuildProject(_pasta, l => { lock (linhas) linhas.Add(l); }, new ToolchainManager(_root)));
                SaidaBox.Text = string.Join("\n", linhas.TakeLast(40).Concat(r.Errors.Select(p => "✖ " + p)));
                ok = r.Success;
            }
        }
        finally
        {
            CompilarBotao.IsEnabled = JogarBotao.IsEnabled = true;
        }
        Status(ok ? "✔ Compilado." : "✖ O build falhou: veja 📜 Build.");
        return ok;
    }

    private async void OnJogarClick(object? sender, RoutedEventArgs e)
    {
        if (!await Compilar()) return;
        try
        {
            if (_ps2)
            {
                string elf = Path.Combine(_pasta, "build", "jogo.elf");
                Ps2Execucao x = await Task.Run(() => Ps2Projeto.Rodar(new Ps2Ferramentas(_root), elf, TimeSpan.FromSeconds(5), "PS2ENGINE:RESUMO", fechar: false));
                Status(x.Abriu ? "▶ O jogo está no Play!" : "✖ " + x.Problema);
            }
            else
            {
                string cue = Path.Combine(_pasta, "output", "game.cue");
                string emu = EngineConfig.Load().DuckStationPath;
                if (!File.Exists(emu)) Status($"✖ O DuckStation não está em {emu} (a config.ini, duckstation_path).");
                else
                {
                    Process.Start(new ProcessStartInfo(emu) { ArgumentList = { "--", cue }, UseShellExecute = false });
                    Status("▶ O jogo está no DuckStation.");
                }
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Status("✖ " + ex.Message);
        }
    }

    private void OnPastaClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            Ps1Engine.Core.Common.SistemaOperacional.AbrirOuLancar(_pasta);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Status("✖ " + ex.Message);
        }
    }

    // ------------------------------------------------------------ as fases

    private void OnFaseEscolhida(object? sender, SelectionChangedEventArgs e)
    {
        if (_sincronizando) return;
        int i = FasesLista.SelectedIndex;
        _fase = i >= 0 && i < _info.Fases.Count ? _info.Fases[i] : null;
        _camada = 0;
        MostrarFase();
    }

    private void MostrarFase()
    {
        Mapa2dEditor? ed = MapaAtual;
        _sincronizando = true;
        if (ed != null)
        {
            Mapa2d m = ed.Mapa;
            NomeFaseBox.Text = m.Nome;
            GeneroBox.SelectedIndex = Genero2d.Numero(m.Genero);
            LarguraBox.Value = m.Largura;
            AlturaBox.Value = m.Altura;
            RolagemBox.Value = m.Rolagem;
            TilesetBox.SelectedItem = m.Blocos;
            CamadasLista.ItemsSource = m.Camadas.Select(c => $"{c.Nome} ({c.Paralaxe}%{(c.Colide ? ", sólida" : "")})").ToList();
            _camada = Math.Clamp(_camada, 0, Math.Max(0, m.Camadas.Count - 1));
            CamadasLista.SelectedIndex = m.Camadas.Count > 0 ? _camada : -1;
            if (m.Camadas.Count > 0)
            {
                ParalaxeBox.Value = m.Camadas[_camada].Paralaxe;
                ColideBox.IsChecked = m.Camadas[_camada].Colide;
            }
        }
        _sincronizando = false;
        DesenharTileset();
        DesenharMapa();
    }

    /// <summary>Uma fase nova do gênero, com o tileset e o sprite do jogador escolhidos (os primeiros do projeto).</summary>
    public string NovaFase(string genero)
    {
        int n = 1;
        while (_info.Fases.Contains($"fase{n}") || File.Exists(Mapa2d.Caminho(_pasta, $"fase{n}"))) n++;
        string nome = $"fase{n}";
        string blocos = (TilesetBox.ItemsSource as IEnumerable<string?>)?.FirstOrDefault() ?? "";
        Mapa2d m = Mapa2dEditor.Novo($"Fase {n}", genero, blocos, genero == "navinha" ? 120 : genero == "luta" ? 24 : 40, 15);
        string? spr = Jogo2dGerador.PastasSprites(_pasta).Select(Path.GetFileName).FirstOrDefault();
        if (spr != null)
        {
            m.Objetos.Add(new Objeto2d { Tipo = "jogador", Sprite = spr, X = 40, Y = genero == "navinha" ? 120 : 14 * m.Bloco });
            if (genero == "luta") m.Objetos.Add(new Objeto2d { Tipo = "rival", Sprite = spr, X = 250, Y = 14 * m.Bloco });
        }
        _mapas[nome] = new Mapa2dEditor(m);
        _info.Fases.Add(nome);
        AtualizarFases();
        FasesLista.SelectedIndex = _info.Fases.Count - 1;
        return nome;
    }

    private void OnNovaFaseClick(object? sender, RoutedEventArgs e)
    {
        string g = Genero2d.Nomes[Math.Clamp(NovaFaseGenero.SelectedIndex, 0, 3)];
        string f = NovaFase(g);
        Status($"✔ A fase {f} ({g}) entrou no fim do jogo. Pinte o mapa e grave.");
    }

    private void Mover(int d)
    {
        int i = FasesLista.SelectedIndex, j = i + d;
        if (i < 0 || j < 0 || j >= _info.Fases.Count) return;
        (_info.Fases[i], _info.Fases[j]) = (_info.Fases[j], _info.Fases[i]);
        AtualizarFases();
        FasesLista.SelectedIndex = j;
    }

    private void OnSubirFaseClick(object? sender, RoutedEventArgs e) => Mover(-1);
    private void OnDescerFaseClick(object? sender, RoutedEventArgs e) => Mover(1);

    private void OnApagarFaseClick(object? sender, RoutedEventArgs e)
    {
        if (_fase == null) return;
        _info.Fases.Remove(_fase);
        Status($"A fase {_fase} saiu do jogo (o mapa fica em {Mapa2d.Pasta}/{_fase}.json).");
        _mapas.Remove(_fase);
        _fase = null;
        AtualizarFases();
        if (_info.Fases.Count > 0) FasesLista.SelectedIndex = 0;
    }

    private void OnPropriedadeFase(object? sender, RoutedEventArgs e)
    {
        if (_sincronizando || MapaAtual is not { } ed) return;
        ed.Mapa.Nome = string.IsNullOrWhiteSpace(NomeFaseBox.Text) ? ed.Mapa.Nome : NomeFaseBox.Text.Trim();
        ed.Mapa.Rolagem = (int)(RolagemBox.Value ?? 0);
        AtualizarFases();
    }

    private void OnGeneroMudou(object? sender, SelectionChangedEventArgs e)
    {
        if (_sincronizando || MapaAtual is not { } ed || GeneroBox.SelectedIndex < 0) return;
        ed.Mapa.Genero = Genero2d.Nomes[GeneroBox.SelectedIndex];
        AtualizarFases();
    }

    private void OnTilesetMudou(object? sender, SelectionChangedEventArgs e)
    {
        if (_sincronizando || MapaAtual is not { } ed || TilesetBox.SelectedItem is not string t) return;
        ed.Mapa.Blocos = t;
        DesenharTileset();
        DesenharMapa();
    }

    private void OnTamanhoClick(object? sender, RoutedEventArgs e)
    {
        if (MapaAtual is not { } ed) return;
        ed.MudarTamanho((int)(LarguraBox.Value ?? ed.Mapa.Largura), (int)(AlturaBox.Value ?? ed.Mapa.Altura));
        MostrarFase();
    }

    private void OnCamadaEscolhida(object? sender, SelectionChangedEventArgs e)
    {
        if (_sincronizando || MapaAtual is not { } ed || CamadasLista.SelectedIndex < 0) return;
        _camada = CamadasLista.SelectedIndex;
        _sincronizando = true;
        ParalaxeBox.Value = ed.Mapa.Camadas[_camada].Paralaxe;
        ColideBox.IsChecked = ed.Mapa.Camadas[_camada].Colide;
        _sincronizando = false;
        DesenharMapa();
    }

    private void OnNovaCamadaClick(object? sender, RoutedEventArgs e)
    {
        if (MapaAtual is not { } ed) return;
        if (ed.Mapa.Camadas.Count >= 4)
        {
            Status("✖ Até 4 camadas por fase.");
            return;
        }
        ed.Mapa.NovaCamada($"camada{ed.Mapa.Camadas.Count + 1}", 100, false);
        _camada = ed.Mapa.Camadas.Count - 1;
        MostrarFase();
    }

    private void OnApagarCamadaClick(object? sender, RoutedEventArgs e)
    {
        if (MapaAtual is not { } ed || ed.Mapa.Camadas.Count <= 1) return;
        ed.Mapa.Camadas.RemoveAt(_camada);
        _camada = 0;
        MostrarFase();
    }

    private void OnPropriedadeCamada(object? sender, RoutedEventArgs e)
    {
        if (_sincronizando || MapaAtual is not { } ed || _camada >= ed.Mapa.Camadas.Count) return;
        ed.Mapa.Camadas[_camada].Paralaxe = (int)(ParalaxeBox.Value ?? 100);
        ed.Mapa.Camadas[_camada].Colide = ColideBox.IsChecked == true;
        MostrarFase();
    }

    // ------------------------------------------------------------ o desenho do mapa

    /// <summary>Um SKBitmap na tela do Avalonia (BGRA, alfa pré-multiplicado).</summary>
    internal static WriteableBitmap ParaAvalonia(SKBitmap fonte)
    {
        using SKBitmap b = fonte.Copy(SKColorType.Bgra8888);
        var wb = new WriteableBitmap(new PixelSize(b.Width, b.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using ILockedFramebuffer fb = wb.Lock();
        byte[] px = b.Bytes;
        for (int y = 0; y < b.Height; y++) Marshal.Copy(px, y * b.RowBytes, fb.Address + y * fb.RowBytes, b.Width * 4);
        return wb;
    }

    private void DesenharMapa()
    {
        if (MapaAtual is not { } ed)
        {
            MapaImagem.Source = null;
            return;
        }
        using SKBitmap bmp = Jogo2dPrevia.Mapa(_pasta, ed.Mapa, _camada, GradeBox.IsChecked == true);
        MapaImagem.Source = ParaAvalonia(bmp);
        MapaImagem.Width = bmp.Width * _zoom;
        MapaImagem.Height = bmp.Height * _zoom;
    }

    private void DesenharTileset()
    {
        if (MapaAtual is not { } ed)
        {
            TilesetImagem.Source = null;
            return;
        }
        (SKBitmap? ts, int col, int lin) = Jogo2dPrevia.Tileset(_pasta, ed.Mapa.Blocos, ed.Mapa.Bloco);
        if (ts == null)
        {
            TilesetImagem.Source = null;
            BlocoText.Text = $"Falta assets/blocos/{ed.Mapa.Blocos}.png";
            return;
        }
        using (ts)
        {
            int b = ed.Mapa.Bloco;
            using var grande = new SKBitmap(ts.Width * 2, ts.Height * 2);
            using (var c = new SKCanvas(grande))
            {
                c.Clear(new SKColor(17, 17, 27));
                using var semFiltro = new SKPaint { FilterQuality = SKFilterQuality.None };
                c.DrawBitmap(ts, SKRect.Create(0, 0, grande.Width, grande.Height), semFiltro);
                int id = _bloco - 1;
                using var sel = new SKPaint { Color = SKColors.Yellow, Style = SKPaintStyle.Stroke, StrokeWidth = 2 };
                if (id >= 0) c.DrawRect(SKRect.Create(id % col * b * 2, id / col * b * 2, b * 2, b * 2), sel);
            }
            TilesetImagem.Source = ParaAvalonia(grande);
            BlocoText.Text = $"Bloco {_bloco} ({col}x{lin} no tileset)";
        }
    }

    private void OnTilesetClick(object? sender, PointerPressedEventArgs e)
    {
        if (MapaAtual is not { } ed) return;
        Point p = e.GetPosition(TilesetImagem);
        (SKBitmap? ts, int col, int lin) = Jogo2dPrevia.Tileset(_pasta, ed.Mapa.Blocos, ed.Mapa.Bloco);
        ts?.Dispose();
        int tx = (int)(p.X / 2) / ed.Mapa.Bloco, ty = (int)(p.Y / 2) / ed.Mapa.Bloco;
        if (tx < 0 || ty < 0 || tx >= col || ty >= lin) return;
        _bloco = ty * col + tx + 1;
        DesenharTileset();
    }

    private (int X, int Y) PixelDoMapa(PointerEventArgs e)
    {
        Point p = e.GetPosition(MapaImagem);
        return ((int)(p.X / _zoom), (int)(p.Y / _zoom));
    }

    /// <summary>A ação da ferramenta num ponto do mapa (em pixels do mapa); apagar = o botão direito.</summary>
    public void Aplicar(int px, int py, bool apagar)
    {
        if (MapaAtual is not { } ed) return;
        int tx = px / ed.Mapa.Bloco, ty = py / ed.Mapa.Bloco;
        if (FerrObjeto.IsChecked == true)
        {
            if (apagar) ed.TirarObjeto(px, py);
            else if (SpriteObjetoBox.SelectedItem is string spr && TipoObjetoBox.SelectedItem is ComboBoxItem { Content: string tipo })
            {
                Objeto2d o = ed.PorObjeto(tipo, spr, px, py);
                o.Comport = (int)(ComportBox.Value ?? 0);
                o.Extra = (int)(VidaBox.Value ?? 0);
            }
        }
        else ed.Pintar(_camada, tx, ty, apagar ? 0 : _bloco);
        DesenharMapa();
    }

    private void OnMapaApertou(object? sender, PointerPressedEventArgs e)
    {
        var (x, y) = PixelDoMapa(e);
        bool direito = e.GetCurrentPoint(MapaImagem).Properties.IsRightButtonPressed;
        if (FerrEncher.IsChecked == true && MapaAtual is { } ed)
        {
            _inicioRet = (x / ed.Mapa.Bloco, y / ed.Mapa.Bloco);
            return;
        }
        _pintando = FerrPintar.IsChecked == true;
        Aplicar(x, y, direito);
    }

    private void OnMapaMoveu(object? sender, PointerEventArgs e)
    {
        var (x, y) = PixelDoMapa(e);
        if (MapaAtual is { } ed) CursorText.Text = $"Bloco {x / ed.Mapa.Bloco}, {y / ed.Mapa.Bloco} (pixel {x}, {y})";
        if (!_pintando) return;
        PointerPointProperties pr = e.GetCurrentPoint(MapaImagem).Properties;
        if (pr.IsLeftButtonPressed || pr.IsRightButtonPressed) Aplicar(x, y, pr.IsRightButtonPressed);
    }

    private void OnMapaSoltou(object? sender, PointerReleasedEventArgs e)
    {
        _pintando = false;
        if (_inicioRet is not { } ini || MapaAtual is not { } ed) return;
        var (x, y) = PixelDoMapa(e);
        int n = ed.Encher(_camada, ini.X, ini.Y, x / ed.Mapa.Bloco, y / ed.Mapa.Bloco, e.InitialPressMouseButton == MouseButton.Right ? 0 : _bloco);
        _inicioRet = null;
        Status($"{n} bloco(s) mudaram.");
        DesenharMapa();
    }

    private void OnDesfazerClick(object? sender, RoutedEventArgs e)
    {
        if (MapaAtual is { } ed && ed.Desfazer()) MostrarFase();
    }

    private void OnGradeClick(object? sender, RoutedEventArgs e) => DesenharMapa();

    private void OnZoomMudou(object? sender, SelectionChangedEventArgs e)
    {
        if (ZoomBox == null || MapaImagem == null) return; // durante o InitializeComponent
        _zoom = Math.Clamp(ZoomBox.SelectedIndex + 1, 1, 3);
        DesenharMapa();
    }

    // ------------------------------------------------------------ os sprites

    private string? PastaSprite => _sprite == null ? null : Path.Combine(_pasta, "assets", "sprites", _sprite);

    private void OnSpriteEscolhido(object? sender, SelectionChangedEventArgs e)
    {
        _sprite = SpritesLista.SelectedItem as string;
        _quadro = 0;
        _spriteInfo = PastaSprite != null ? Sprite2dInfo.Ler(PastaSprite) : new Sprite2dInfo();
        AncoraXBox.Text = _spriteInfo.Ancora is { Length: 2 } a ? a[0].ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
        AncoraYBox.Text = _spriteInfo.Ancora is { Length: 2 } a2 ? a2[1].ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
        var at = PastaSprite != null ? Jogo2dPrevia.Atlas(PastaSprite) : null;
        AtlasText.Text = at == null ? "✖ Os quadros não cabem num atlas de 256x256 (ou um não abre)." : $"{at.Quadros.Count} quadro(s) num atlas de {at.Lado}x{at.Lado}" + (!_ps2 && at.Lado > Ps1Engine.Core.Sprites.Ps1Sprites.Lado8Bits ? " (no PS1 vai em 4 bits: 15 cores)" : "");
        MostrarSprite();
    }

    private int Quadros => PastaSprite == null ? 0 : Directory.GetFiles(PastaSprite, "*.png").Length;

    private void MostrarSprite()
    {
        if (PastaSprite == null)
        {
            QuadroImagem.Source = null;
            return;
        }
        _quadro = Math.Clamp(_quadro, 0, Math.Max(0, Quadros - 1));
        using SKBitmap bmp = Jogo2dPrevia.Quadro(PastaSprite, _quadro, 6);
        QuadroImagem.Source = ParaAvalonia(bmp);
        QuadroText.Text = $"Quadro {_quadro} de {Quadros}";
        AnimacoesLista.ItemsSource = _spriteInfo.Animacoes.Select(a => $"{a.Nome}: quadros {a.Ini} a {a.Ini + a.N - 1}, {a.Fps} fps{(a.Laco ? ", repete" : "")}").ToList();
        CaixasLista.ItemsSource = _spriteInfo.Caixas.Where(c => c.Quadro == _quadro).Select(c => $"{c.Tipo}: {c.X} {c.Y} {c.W} {c.H}").ToList();
    }

    private void OnQuadroAntesClick(object? sender, RoutedEventArgs e)
    {
        _quadro--;
        MostrarSprite();
    }

    private void OnQuadroDepoisClick(object? sender, RoutedEventArgs e)
    {
        _quadro++;
        MostrarSprite();
    }

    private void OnAnimEscolhida(object? sender, SelectionChangedEventArgs e)
    {
        int i = AnimacoesLista.SelectedIndex;
        _animTimer.Stop();
        if (i < 0 || i >= _spriteInfo.Animacoes.Count) return;
        Anim2d a = _spriteInfo.Animacoes[i];
        AnimNomeBox.Text = a.Nome;
        AnimIniBox.Value = a.Ini;
        AnimNBox.Value = a.N;
        AnimFpsBox.Value = a.Fps;
        AnimLacoBox.IsChecked = a.Laco;
        _animQuadro = 0;
        _animTimer.Interval = TimeSpan.FromSeconds(1.0 / Math.Clamp(a.Fps, 1, 60));
        _animTimer.Start();
    }

    private void PassoAnim()
    {
        int i = AnimacoesLista.SelectedIndex;
        if (PastaSprite == null || i < 0 || i >= _spriteInfo.Animacoes.Count)
        {
            _animTimer.Stop();
            return;
        }
        Anim2d a = _spriteInfo.Animacoes[i];
        int q = a.Ini + (_animQuadro % Math.Max(1, a.N));
        _animQuadro = a.Laco || _animQuadro < a.N - 1 ? _animQuadro + 1 : _animQuadro;
        using SKBitmap bmp = Jogo2dPrevia.Quadro(PastaSprite, q, 3);
        AnimImagem.Source = ParaAvalonia(bmp);
    }

    private void OnAnimGravarClick(object? sender, RoutedEventArgs e)
    {
        string nome = (AnimNomeBox.Text ?? "").Trim().ToLowerInvariant();
        if (nome.Length == 0) return;
        Anim2d a = _spriteInfo.Animacoes.FirstOrDefault(x => x.Nome == nome) ?? new Anim2d { Nome = nome };
        if (!_spriteInfo.Animacoes.Contains(a)) _spriteInfo.Animacoes.Add(a);
        a.Ini = (int)(AnimIniBox.Value ?? 0);
        a.N = (int)(AnimNBox.Value ?? 1);
        a.Fps = (int)(AnimFpsBox.Value ?? 8);
        a.Laco = AnimLacoBox.IsChecked == true;
        MostrarSprite();
    }

    private void OnAnimApagarClick(object? sender, RoutedEventArgs e)
    {
        int i = AnimacoesLista.SelectedIndex;
        if (i >= 0 && i < _spriteInfo.Animacoes.Count) _spriteInfo.Animacoes.RemoveAt(i);
        MostrarSprite();
    }

    private Caixa2d? CaixaDigitada(int quadro)
    {
        string[] n = (CaixaBox.Text ?? "").Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
        if (n.Length != 4 || !n.All(x => int.TryParse(x, out _))) return null;
        int[] v = [.. n.Select(x => int.Parse(x, System.Globalization.CultureInfo.InvariantCulture))];
        return new Caixa2d { Quadro = quadro, Tipo = CaixaTipoBox.SelectedIndex == 1 ? "golpe" : "corpo", X = v[0], Y = v[1], W = v[2], H = v[3] };
    }

    private void OnCaixaAdicionarClick(object? sender, RoutedEventArgs e)
    {
        if (CaixaDigitada(_quadro) is not { } c)
        {
            Status("✖ A caixa: quatro números, x y largura altura (o pé é 0,0; y negativo é para cima).");
            return;
        }
        _spriteInfo.Caixas.Add(c);
        MostrarSprite();
    }

    private void OnCaixaTodosClick(object? sender, RoutedEventArgs e)
    {
        for (int q = 0; q < Quadros; q++)
            if (CaixaDigitada(q) is { } c && c.Tipo == "corpo")
            {
                _spriteInfo.Caixas.RemoveAll(x => x.Quadro == q && x.Tipo == "corpo");
                _spriteInfo.Caixas.Add(c);
            }
        MostrarSprite();
    }

    private void OnCaixaApagarClick(object? sender, RoutedEventArgs e)
    {
        var doQuadro = _spriteInfo.Caixas.Where(c => c.Quadro == _quadro).ToList();
        int i = CaixasLista.SelectedIndex;
        if (i >= 0 && i < doQuadro.Count) _spriteInfo.Caixas.Remove(doQuadro[i]);
        MostrarSprite();
    }

    private void OnSalvarSpriteClick(object? sender, RoutedEventArgs e)
    {
        if (PastaSprite == null) return;
        _spriteInfo.Ancora = int.TryParse(AncoraXBox.Text, out int ax) && int.TryParse(AncoraYBox.Text, out int ay) ? [ax, ay] : null;
        _spriteInfo.Gravar(PastaSprite);
        Status($"✔ {_sprite}/sprite.json gravado.");
        MostrarSprite();
    }

    private async void OnImportarQuadrosClick(object? sender, RoutedEventArgs e)
    {
        var arquivos = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Os quadros do sprite (PNG, em ordem de nome)",
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType("PNG") { Patterns = ["*.png"] }],
        });
        var caminhos = arquivos.Select(a => a.TryGetLocalPath()).OfType<string>().Order(StringComparer.Ordinal).ToList();
        if (caminhos.Count == 0) return;
        string nome = new([.. Path.GetFileNameWithoutExtension(caminhos[0]).ToLowerInvariant().TakeWhile(c => !char.IsDigit(c)).Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_')]);
        nome = nome.Trim('_');
        if (nome.Length == 0) nome = "sprite";
        string pasta = Path.Combine(_pasta, "assets", "sprites", nome);
        int n = 1;
        while (Directory.Exists(pasta)) pasta = Path.Combine(_pasta, "assets", "sprites", $"{nome}{++n}");
        Directory.CreateDirectory(pasta);
        for (int i = 0; i < caminhos.Count; i++) File.Copy(caminhos[i], Path.Combine(pasta, $"q{i:00}.png"));
        AtualizarSprites();
        SpritesLista.SelectedItem = Path.GetFileName(pasta);
        Status($"✔ O sprite {Path.GetFileName(pasta)} com {caminhos.Count} quadro(s). Faça as animações e as caixas e grave o sprite.json.");
    }
}
