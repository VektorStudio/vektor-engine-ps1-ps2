using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Temas;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// O 🔬 Laboratório do PS2 (o par do Laboratório do PS1): calculadoras do hardware com a fórmula escrita ao lado do
/// resultado. As contas são as de <see cref="Ps2Laboratorio"/> (funções puras, testadas), com os números do console e as
/// constantes da engine: a VRAM do GS, a RAM de som do SPU2, os macroblocos do vídeo e o pacote do quadro.
/// </summary>
public sealed class Ps2LaboratorioWindow : Window
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private readonly TextBlock _status = new() { Name = "LabStatus", FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 4) };

    private readonly TextBox _vramLargura = Campo("LabVramLargura", "256"), _vramAltura = Campo("LabVramAltura", "256");
    private readonly ComboBox _vramFormato = new() { Name = "LabVramFormato", FontSize = 11, MinWidth = 120, ItemsSource = new[] { "PSMCT32", "PSMCT16", "PSMT8", "PSMT4" }, SelectedIndex = 2 };
    private readonly TextBlock _vramResultado = Resultado("LabVramResultado");

    private readonly TextBox _somValor = Campo("LabSomValor", "2"), _somTaxa = Campo("LabSomTaxa", Ps2Projeto.TaxaEfeitos.ToString(CultureInfo.InvariantCulture));
    private readonly ComboBox _somUnidade = new() { Name = "LabSomUnidade", FontSize = 11, MinWidth = 120, ItemsSource = new[] { "segundos", "amostras" }, SelectedIndex = 0 };
    private readonly TextBlock _somResultado = Resultado("LabSomResultado");

    private readonly TextBox _videoLargura = Campo("LabVideoLargura", "640"), _videoAltura = Campo("LabVideoAltura", "448");
    private readonly TextBlock _videoResultado = Resultado("LabVideoResultado");

    private readonly TextBox _pacoteVertices = Campo("LabPacoteVertices", "10000");
    private readonly CheckBox _pacoteTextura = new() { Name = "LabPacoteTextura", Content = "com textura", FontSize = 11, IsChecked = true };
    private readonly TextBlock _pacoteResultado = Resultado("LabPacoteResultado");

    public Ps2LaboratorioWindow()
    {
        Title = "🔬 Laboratório do PS2";
        Width = 760;
        Height = 720;
        Background = Tema.Pincel(Tema.Fundo2);
        _status.Foreground = Tema.Pincel(Tema.Texto2);

        var pilha = new StackPanel { Spacing = 10, Margin = new Thickness(10) };
        pilha.Children.Add(new TextBlock
        {
            Text = "Calculadoras do hardware do PS2. Cada resultado vem com a fórmula; os números são os do console e as constantes da engine.",
            FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Tema.Pincel(Tema.Texto),
        });

        pilha.Children.Add(Cartao("🧱 VRAM do GS (4 MB)",
            Linha(Rotulo("Largura"), _vramLargura, Rotulo("Altura"), _vramAltura, Rotulo("Formato"), _vramFormato),
            Botao("LabVramCalcular", CalcularVram),
            _vramResultado,
            Formula("bytes = largura × altura × bits ÷ 8 (32, 16, 8 ou 4 bits). Bloco de 256 bytes: arredonda os bytes para cima. " +
                    "Página de 8 KB (64x32 no PSMCT32, 64x64 no PSMCT16, 128x64 no PSMT8, 128x128 no PSMT4): páginas = ⌈largura ÷ página⌉ × ⌈altura ÷ página⌉; " +
                    "ocupa páginas × 8.192 bytes. A tela de 640x448 em 32 bits são 10 × 14 = 140 páginas; 2 telas e o zbuffer deixam o resto da VRAM para as texturas.")));

        pilha.Children.Add(Cartao("🔊 RAM de som do SPU2 (2 MB)",
            Linha(Rotulo("Duração"), _somValor, _somUnidade, Rotulo("Taxa (Hz)"), _somTaxa),
            Botao("LabSomCalcular", CalcularSom),
            _somResultado,
            Formula($"amostras = segundos × taxa. ADPCM: blocos = ⌈amostras ÷ 28⌉; bytes = blocos × 16. " +
                    $"Porcentagem dos 2.097.152 bytes do SPU2 e do limite dos sons da engine ({Ps2Projeto.SonsBytesMax.ToString("N0", Br)} bytes, o resto fica para o próprio SPU2 e o audsrv).")));

        pilha.Children.Add(Cartao("🎞 Vídeo (o IPU)",
            Linha(Rotulo("Largura"), _videoLargura, Rotulo("Altura"), _videoAltura),
            Botao("LabVideoCalcular", CalcularVideo),
            _videoResultado,
            Formula($"macroblocos = (largura ÷ 16) × (altura ÷ 16), os lados múltiplos de 16; a engine aceita até {Ps2Laboratorio.MacroblocosMax.ToString("N0", Br)} (640x448). " +
                    "Quadro em RGBA = largura × altura × 4 bytes.")));

        pilha.Children.Add(Cartao("📦 Pacote do quadro e RAM dos vértices",
            Linha(Rotulo("Vértices"), _pacoteVertices, _pacoteTextura),
            Botao("LabPacoteCalcular", CalcularPacote),
            _pacoteResultado,
            Formula($"RAM do EE = vértices × {Ps2Orcamento.BytesPorVertice} bytes (limite: {Ps2Projeto.MaxVertsModelos.ToString("N0", Br)} vértices). " +
                    $"Pacote = vértices × 2 (o recorte pode dobrar) × 1 qword sem textura ou 2 com, × 16 bytes; comparado com o menor pacoteKb aceito ({Ps2ProjetoInfo.PacoteKbMinimo} KB, que também leva a parte fixa: o texto, os efeitos, os cabeçalhos). " +
                    "Sem pacoteKb no projeto, a engine usa o pior caso de todos os limites (~5,3 MB, o MUNDO_QWORDS do mundo.h).")));

        var raiz = new DockPanel();
        var rodape = new Border { Background = Tema.Pincel(Tema.Fundo1), Child = _status };
        DockPanel.SetDock(rodape, Dock.Bottom);
        raiz.Children.Add(rodape);
        raiz.Children.Add(new ScrollViewer { Content = pilha });
        Content = raiz;

        CalcularVram();
        CalcularSom();
        CalcularVideo();
        CalcularPacote();
        _status.Text = "Mude os campos e clique em Calcular.";
    }

    private static TextBox Campo(string nome, string valor) => new() { Name = nome, Text = valor, FontSize = 11, Width = 90 };

    private static TextBlock Resultado(string nome) => new() { Name = nome, FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Tema.Pincel(Tema.Verde) };

    private static TextBlock Rotulo(string texto) => new() { Text = texto, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Foreground = Tema.Pincel(Tema.Texto2) };

    private static TextBlock Formula(string texto) => new() { Text = "Fórmula: " + texto, FontSize = 10, TextWrapping = TextWrapping.Wrap, Foreground = Tema.Pincel(Tema.Texto3) };

    private static StackPanel Linha(params Control[] itens)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        foreach (Control c in itens) p.Children.Add(c);
        return p;
    }

    private static Button Botao(string nome, Action acao) => Pecas.Botao("Calcular", acao, nome);

    private static Border Cartao(string titulo, params Control[] itens) => Pecas.Cartao(titulo, null, itens);

    private static bool Inteiro(TextBox t, out int v) => int.TryParse(t.Text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v);

    private void Erro(TextBlock alvo, string msg)
    {
        alvo.Foreground = Tema.Pincel(Tema.Vermelho);
        alvo.Text = "✖ " + msg;
        _status.Text = msg;
    }

    private static void Certo(TextBlock alvo, string texto)
    {
        alvo.Foreground = Tema.Pincel(Tema.Verde);
        alvo.Text = texto;
    }

    /// <summary>A VRAM de uma área (os campos de largura, altura e formato).</summary>
    public void CalcularVram()
    {
        if (!Inteiro(_vramLargura, out int l) || !Inteiro(_vramAltura, out int a))
        {
            Erro(_vramResultado, "Escreva a largura e a altura em números inteiros.");
            return;
        }
        try
        {
            var f = (Ps2FormatoGs)Math.Max(0, _vramFormato.SelectedIndex);
            Ps2VramConta c = Ps2Laboratorio.Vram(l, a, f);
            Certo(_vramResultado,
                $"{c.Bytes.ToString("N0", Br)} bytes pelos pixels; {c.BytesBlocos.ToString("N0", Br)} em blocos de 256; " +
                $"{c.PaginasLargura} × {c.PaginasAltura} páginas = {c.BytesPaginas.ToString("N0", Br)} bytes ({c.PorcentoVram.ToString("0.0", Br)}% dos 4 MB).");
            _status.Text = $"VRAM: {l}x{a} em {_vramFormato.SelectedItem} calculada.";
        }
        catch (ArgumentOutOfRangeException e)
        {
            Erro(_vramResultado, e.Message);
        }
    }

    /// <summary>Os bytes de um som no SPU2 (duração em segundos ou amostras, e a taxa).</summary>
    public void CalcularSom()
    {
        if (!Inteiro(_somTaxa, out int taxa))
        {
            Erro(_somResultado, "Escreva a taxa em Hz (um número inteiro, como 22050).");
            return;
        }
        string texto = (_somValor.Text ?? "").Trim().Replace(',', '.');
        if (!double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
        {
            Erro(_somResultado, "Escreva a duração em número (segundos, como 2,5, ou amostras).");
            return;
        }
        try
        {
            Ps2SomConta c = _somUnidade.SelectedIndex == 1 ? Ps2Laboratorio.Som((long)v, taxa) : Ps2Laboratorio.SomSegundos(v, taxa);
            Certo(_somResultado,
                $"{c.Amostras.ToString("N0", Br)} amostras → {c.Blocos.ToString("N0", Br)} bloco(s) ADPCM = {c.Bytes.ToString("N0", Br)} bytes: " +
                $"{c.PorcentoSpu2.ToString("0.00", Br)}% do SPU2 e {c.PorcentoLimite.ToString("0.00", Br)}% do limite dos sons" +
                (c.CabeNoLimite ? "." : " (não cabe: passa do limite dos sons da engine)."));
            _status.Text = "Som calculado.";
        }
        catch (ArgumentOutOfRangeException e)
        {
            Erro(_somResultado, e.Message);
        }
    }

    /// <summary>Os macroblocos e os bytes de um quadro de vídeo.</summary>
    public void CalcularVideo()
    {
        if (!Inteiro(_videoLargura, out int l) || !Inteiro(_videoAltura, out int a))
        {
            Erro(_videoResultado, "Escreva a largura e a altura em números inteiros.");
            return;
        }
        try
        {
            Ps2VideoConta c = Ps2Laboratorio.Video(l, a);
            Certo(_videoResultado,
                $"{c.Macroblocos.ToString("N0", Br)} macroblocos " +
                (c.CabeNoLimite ? $"(cabe nos {Ps2Laboratorio.MacroblocosMax.ToString("N0", Br)} da engine)" : $"(passa dos {Ps2Laboratorio.MacroblocosMax.ToString("N0", Br)} da engine: não toca)") +
                $"; o quadro em RGBA tem {c.BytesQuadroRgba.ToString("N0", Br)} bytes.");
            _status.Text = $"Vídeo de {l}x{a} calculado.";
        }
        catch (ArgumentException e)
        {
            Erro(_videoResultado, e.Message);
        }
    }

    /// <summary>A RAM e o pacote do quadro de um número de vértices.</summary>
    public void CalcularPacote()
    {
        if (!Inteiro(_pacoteVertices, out int n))
        {
            Erro(_pacoteResultado, "Escreva os vértices em número inteiro.");
            return;
        }
        try
        {
            Ps2PacoteConta c = Ps2Laboratorio.Pacote(n, _pacoteTextura.IsChecked == true);
            Certo(_pacoteResultado,
                $"RAM do EE: {c.BytesRam.ToString("N0", Br)} de {c.BytesRamLimite.ToString("N0", Br)} bytes. " +
                $"Pacote: {c.QwordsPacote.ToString("N0", Br)} qwords = {c.BytesPacote.ToString("N0", Br)} bytes " +
                (c.CabeNoMinimo ? $"(cabe nos {c.BytesPacoteMinimo.ToString("N0", Br)} do pacote mínimo, sem contar a parte fixa)." : $"(passa dos {c.BytesPacoteMinimo.ToString("N0", Br)} do pacote mínimo: o pacoteKb do projeto tem de ser maior)."));
            _status.Text = $"Pacote de {n.ToString("N0", Br)} vértices calculado.";
        }
        catch (ArgumentOutOfRangeException e)
        {
            Erro(_pacoteResultado, e.Message);
        }
    }
}
