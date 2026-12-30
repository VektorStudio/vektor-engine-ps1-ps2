using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// Os itens B e D da depuração pela rede (18/11/2026, o usuário: "Sim os 4"), na aba ▶ Testar e lançar › 📡 Console do
/// PS2: com o jogo mandado ao console pelo cabo, o que ele grava no host: (a pasta build do projeto no PC) aparece aqui,
/// sozinho, a cada segundo: a última foto da tela (L1+R1+L2+R2 no controle, na versão de teste) no tamanho do jogo e os
/// gráficos do console de verdade (o FPS de cada resumo de sala contra os 58 da regra 5, o pior quadro contra os 20 ms e
/// o tempo do EE na lógica do quadro). Nada disso muda a engine: são as linhas que ela já manda (<see cref="Ps2ConsoleAoVivo"/>).
/// </summary>
public sealed class Ps2ConsoleAoVivoPanel : UserControl
{
    /// <summary>Quantos resumos de sala os gráficos mostram (os últimos).</summary>
    public const int Historico = 20;

    private readonly Func<string> _pasta;
    private readonly Image _foto = new() { Name = "ConsoleFoto", Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _fotoTexto = new() { Classes = { "rotulo" }, TextWrapping = TextWrapping.Wrap, Text = "Nenhuma foto ainda." };
    private readonly GraficoOrcamento _fps = new() { Name = "ConsoleGraficoFps", CorHex = Tema.Azul };
    private readonly GraficoOrcamento _pior = new() { Name = "ConsoleGraficoPior", CorHex = Tema.Laranja };
    private readonly GraficoOrcamento _ee = new() { Name = "ConsoleGraficoEe", CorHex = Tema.Roxo };
    /// <summary>03/12: o orçamento do quadro no console, a peça mais lenta (EE, DMA, VU1 ou GS) de cada RELAT:TEMPOS.</summary>
    private readonly GraficoOrcamento _gargalo = new() { Name = "ConsoleGraficoGargalo", CorHex = Tema.Ceu };
    private readonly TextBlock _tempos = new() { Classes = { "rotulo" }, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _resumo = new() { Classes = { "rotulo" }, TextWrapping = TextWrapping.Wrap };
    private readonly DispatcherTimer _relogio = new() { Interval = TimeSpan.FromSeconds(1) };
    private string? _fotoMostrada;
    private DateTime _fotoData;

    public Ps2ConsoleAoVivoPanel(Func<string> pasta)
    {
        _pasta = pasta;
        Name = "Ps2ConsoleAoVivoRaiz";
        static Border Cartao(string titulo, string cor, Control filho)
        {
            Border c = Pecas.Cartao(titulo, cor, filho);
            c.Width = 220; // os gráficos lado a lado
            c.Margin = new Thickness(3);
            return c;
        }
        var graficos = new WrapPanel
        {
            Children =
            {
                Cartao("FPS no console", Tema.Azul, _fps),
                Cartao("Pior quadro", Tema.Laranja, _pior),
                Cartao("EE na lógica do quadro", Tema.Roxo, _ee),
                Cartao("Gargalo do quadro (EE, DMA, VU1, GS)", Tema.Ceu, _gargalo),
            },
        };
        var fotoBorda = new Border
        {
            BorderBrush = Tema.Pincel(Tema.Sup0),
            BorderThickness = new Thickness(1),
            Background = Tema.Pincel(Tema.Fundo0),
            HorizontalAlignment = HorizontalAlignment.Left,
            MinHeight = 60,
            Child = _foto,
        };
        Content = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new TextBlock
                {
                    Classes = { "rotulo" }, TextWrapping = TextWrapping.Wrap,
                    Text = "📈 O console ao vivo: com o jogo mandado ao PS2 pelo cabo, os números e as fotos que ele grava chegam na pasta build do PC e aparecem aqui. As fotos e o FPS por sala vêm da versão de teste (marque \"com o relatório\" antes de mandar); no controle, L1+R1+L2+R2 tira uma foto.",
                },
                graficos,
                _resumo,
                _tempos,
                new TextBlock { Text = "📷 A última foto da tela do console (no tamanho do jogo)", FontWeight = FontWeight.Bold, FontSize = 12, Foreground = Tema.Pincel(Tema.Texto) },
                _fotoTexto,
                new ScrollViewer { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Content = fotoBorda },
            },
        };
        _relogio.Tick += (_, _) => Atualizar();
        AttachedToVisualTree += (_, _) =>
        {
            Atualizar();
            _relogio.Start();
        };
        DetachedFromVisualTree += (_, _) => _relogio.Stop(); // só lê com a aba na tela
        SemDados();
    }

    private void SemDados()
    {
        _fps.SemMedida("mande o jogo ao console", 58, "mínimo 58");
        _pior.SemMedida("mande o jogo ao console", 20, "20 ms");
        _ee.SemMedida("mande o jogo ao console", 16667, "1 quadro (16,7 ms)");
        _resumo.Text = "";
        _gargalo.SemMedida("mande o jogo ao console", 16667, "1 quadro (16,7 ms)");
        _tempos.Text = "";
    }

    /// <summary>Lê a pasta build de novo e mostra (os testes chamam direto).</summary>
    public void Atualizar()
    {
        string build = Path.Combine(_pasta(), "build");
        if (!Directory.Exists(build))
        {
            SemDados();
            return;
        }
        List<string> linhas = Ps2ConsoleAoVivo.LerLinhas(build);
        Mostrar(linhas);
        MostrarFoto(build, linhas);
    }

    /// <summary>Os gráficos pelas linhas do console (os testes chamam direto).</summary>
    public void Mostrar(IReadOnlyList<string> linhas)
    {
        List<Ps2ResumoFps> r = Ps2ConsoleAoVivo.Resumos(linhas);
        List<(int Quadro, int Microssegundos)> ee = Ps2ConsoleAoVivo.LogicaEe(linhas);
        if (r.Count == 0) SemDados();
        else
        {
            var ultimos = r.TakeLast(Historico).ToList();
            Ps2ResumoFps u = ultimos[^1];
            _fps.Mostrar([.. ultimos.Select(x => x.Fps)], 58, "mínimo 58", "sala " + u.Sala, maiorMelhor: true);
            _pior.Mostrar([.. ultimos.Select(x => x.PiorMs)], 20, "20 ms", "sala " + u.Sala);
            _resumo.Text = $"Último resumo: sala {u.Sala} ({u.Porque}), {u.Quadros} quadros, média {u.Fps:0.0} fps, pior quadro {u.PiorMs:0.0} ms, {u.Lentos} lento(s) acima de 20 ms; heap {u.HeapKb} KB.";
        }
        if (ee.Count > 0) _ee.Mostrar([.. ee.TakeLast(Historico).Select(x => (double)x.Microssegundos)], 16667, "1 quadro (16,7 ms)", $"quadro {ee[^1].Quadro}");
        else _ee.SemMedida(r.Count == 0 ? "mande o jogo ao console" : "o build não mede o EE", 16667, "1 quadro (16,7 ms)");
        List<Ps2TemposQuadro> t = Ps2ConsoleAoVivo.Tempos(linhas);
        if (t.Count > 0)
        {
            Ps2TemposQuadro u = t[^1];
            (string peca, int us) = u.Gargalo;
            _gargalo.Mostrar([.. t.TakeLast(Historico).Select(x => (double)x.Gargalo.Microssegundos)], 16667, "1 quadro (16,7 ms)", $"sala {u.Sala}, quadro {u.Quadro}");
            _tempos.Text = $"Orçamento do quadro {u.Quadro} (sala {u.Sala}): EE {u.Ee / 1000.0:0.0} ms, DMA {u.Dma / 1000.0:0.0} ms, VU1 {u.Vu1 / 1000.0:0.0} ms, GS {u.Gs / 1000.0:0.0} ms; o gargalo é o {peca} ({us * 100 / 16667}% do quadro de 60 fps).";
        }
        else
        {
            _gargalo.SemMedida(r.Count == 0 ? "mande o jogo ao console" : "só a versão de teste mede", 16667, "1 quadro (16,7 ms)");
            _tempos.Text = "";
        }
    }

    private void MostrarFoto(string build, IReadOnlyList<string> linhas)
    {
        string? arq = Ps2ConsoleAoVivo.FotoMaisNova(build);
        if (arq == null)
        {
            _fotoTexto.Text = "Nenhuma foto ainda: na versão de teste, L1+R1+L2+R2 no controle tira uma (vai para build/RELATORIO).";
            return;
        }
        DateTime data = File.GetLastWriteTimeUtc(arq);
        if (arq == _fotoMostrada && data == _fotoData) return;
        try
        {
            (int w, int h, byte[] rgb) = Ps2ConsoleAoVivo.LerPpm(File.ReadAllBytes(arq));
            _foto.Source = Bitmap(w, h, rgb);
            _fotoMostrada = arq;
            _fotoData = data;
            string nome = Path.GetFileName(arq);
            Ps2FotoConsole? info = Ps2ConsoleAoVivo.Fotos(linhas).LastOrDefault(f => string.Equals(f.Arquivo, nome, StringComparison.OrdinalIgnoreCase));
            _fotoTexto.Text = info != null
                ? $"{nome}: sala {info.Sala}, quadro {info.Quadro} ({info.Porque}); {w}x{h}."
                : $"{nome}: {w}x{h}, {data.ToLocalTime():HH:mm:ss}.";
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            _fotoTexto.Text = $"⏳ {Path.GetFileName(arq)}: {e.Message}";
        }
    }

    /// <summary>A imagem RGB do PPM num bitmap do Avalonia (BGRA).</summary>
    public static WriteableBitmap Bitmap(int w, int h, byte[] rgb)
    {
        var bmp = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using ILockedFramebuffer fb = bmp.Lock();
        byte[] linha = new byte[w * 4];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int s = (y * w + x) * 3;
                linha[x * 4] = rgb[s + 2];
                linha[x * 4 + 1] = rgb[s + 1];
                linha[x * 4 + 2] = rgb[s];
                linha[x * 4 + 3] = 255;
            }
            System.Runtime.InteropServices.Marshal.Copy(linha, 0, fb.Address + y * fb.RowBytes, linha.Length);
        }
        return bmp;
    }

    /// <summary>A foto mostrada agora (os testes olham).</summary>
    public string? FotoMostrada => _fotoMostrada;

    /// <summary>Os gráficos (os testes olham).</summary>
    public (GraficoOrcamento Fps, GraficoOrcamento Pior, GraficoOrcamento Ee) Graficos => (_fps, _pior, _ee);

    /// <summary>O gráfico e a linha do orçamento do quadro (os testes olham).</summary>
    public (GraficoOrcamento Grafico, string? Texto) Orcamento => (_gargalo, _tempos.Text);
}
