using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.Views;

/// <summary>
/// A aba 📊 Hardware e VRAM do PS2 (07/11/2026), o par do Visualizador VRAM e das abas de capacidades e limites do PS1. Os
/// limites vêm das constantes que o build usa (nada escrito à mão aqui). O mapa é da memória do GS: 4 MB em páginas de 8 KB,
/// com as telas e o zbuffer pela tela do projeto e as texturas pelo gasto medido de cada modelo. O que o console gasta de
/// verdade continua sendo medido no jogo pelo inspetor e pelo gate.
/// </summary>
public sealed class Ps2HardwarePanel : UserControl
{
    /// <summary>Uma faixa do mapa de VRAM.</summary>
    public sealed record FaixaVram(string Nome, int Bytes, string Cor);

    public const int VramBytes = 4 * 1024 * 1024;
    public const int PaginaBytes = 8192;
    public const int Paginas = VramBytes / PaginaBytes;

    private const int PaginasPorLinha = 32;
    private const int LadoPagina = 14;

    private readonly Func<string> _pasta;
    private readonly StackPanel _mapa = new() { Spacing = 8 };
    private readonly TextBlock _texto = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Tema.Pincel(Tema.Texto) };
    private readonly TextBlock _pilha = new() { Name = "Ps2PilhaText", TextWrapping = TextWrapping.Wrap, FontSize = 12, FontFamily = Tema.FonteMono, Foreground = Tema.Pincel(Tema.Texto2) };

    public Ps2HardwarePanel(Func<string> pasta)
    {
        _pasta = pasta;
        Name = "Ps2HardwareRaiz";
        var pilha = new StackPanel { Margin = new Thickness(8), Spacing = 10 };
        pilha.Children.Add(Titulo("🗺 Mapa da memória de vídeo (4 MB do GS)"));
        pilha.Children.Add(_mapa);
        pilha.Children.Add(Titulo("📊 O hardware do PS2"));
        pilha.Children.Add(Bloco(Hardware()));
        pilha.Children.Add(Titulo("✅ O que a engine faz neste console"));
        pilha.Children.Add(Bloco(Capacidades()));
        pilha.Children.Add(Titulo("⛔ Os limites que o build confere"));
        pilha.Children.Add(Bloco(Limites()));
        pilha.Children.Add(Titulo("📦 O gasto deste projeto"));
        pilha.Children.Add(_texto);
        pilha.Children.Add(Titulo("📚 A pilha do jogo (o último build)"));
        pilha.Children.Add(_pilha);
        Content = new ScrollViewer { Content = pilha };
    }

    private static TextBlock Titulo(string t) => Pecas.Titulo(t);

    private static TextBlock Bloco(string t) => Pecas.Bloco(t);

    /// <summary>Os números do console (hardware público do PS2).</summary>
    public static string Hardware() => string.Join("\n",
        "• Emotion Engine (EE, MIPS R5900) a 294 MHz, com as unidades vetoriais VU0 e VU1",
        "• 32 MB de RAM principal",
        "• Graphics Synthesizer (GS) a 147 MHz, com 4 MB de memória de vídeo",
        "• SPU2 com 2 MB de memória de som, 48 vozes ADPCM",
        "• IOP (R3000A) a 37,5 MHz, com 2 MB: cuida do CD/DVD, do som, do controle e do cartão",
        "• IPU: decodifica MPEG-2 por hardware",
        "• Vídeo NTSC 640x448 entrelaçado ou 480p, PAL 640x512");

    private static string Capacidades() => string.Join("\n",
        "• 3D pela VU1 (microprograma próprio), pelo EE ou pelo ps2gl, com skin, recorte e luzes",
        "• Telas de 32 ou 16 bits, zbuffer, neblina, pontilhado do GS e tela larga",
        "• Script em Lua, salas, spawns, cinemáticas, sprites 2D e terreno",
        "• Música por MIDI + SoundFont, efeitos ADPCM, vozes e som abafado por sala",
        "• Vídeo MPEG-2 pela IPU ou Theora, cartão de memória, multitap, rede e jogo online");

    /// <summary>Os limites, das constantes do build.</summary>
    public static string Limites() => string.Join("\n",
        $"• Até {Ps2Projeto.MaxVertsModelos:N0} vértices nos objetos de uma sala e {Ps2Cena.ObjetosPorSala} objetos por sala",
        $"• Texturas: {Ps2Projeto.TexturasBytesMax / 1024:N0} KB no jogo inteiro; o que passar da VRAM livre vai pelo anel de texturas (mais lento)",
        $"• VRAM livre depois das telas: {Ps2Orcamento.VramLivre("32") / 1024:N0} KB na tela de 32 bits, {Ps2Orcamento.VramLivre("16") / 1024:N0} KB na de 16",
        $"• Sprites: até {Ps2Sprites.MaxAtlas} atlas de 8 bits, até 256x256",
        $"• Pacote do quadro: mínimo de {Ps2ProjetoInfo.PacoteKbMinimo} KB quando definido à mão",
        "• Regra do FPS: cada ponto do percurso mantém 58 fps ou mais, sem quadro acima de 20 ms");

    /// <summary>As faixas da VRAM pela ordem em que o jogo reserva (main.c): 2 telas, zbuffer e o resto para as texturas.</summary>
    public static List<FaixaVram> Faixas(string? tela, int bytesTexturas)
    {
        int porPixel = string.Equals(tela?.Trim(), "16", StringComparison.Ordinal) ? 2 : 4;
        int umaTela = 640 * 448 * porPixel;
        int livre = Ps2Orcamento.VramLivre(tela);
        int texturas = Math.Min(bytesTexturas, livre);
        return
        [
            new("Tela 1", umaTela, Tema.Azul),
            new("Tela 2", umaTela, Tema.Ceu),
            new("Zbuffer", umaTela, Tema.Roxo),
            new("Texturas de uma vez", texturas, Tema.Verde),
            new("Livre (fonte, efeitos, anel)", livre - texturas, Tema.Sup1),
        ];
    }

    /// <summary>Lê o projeto e desenha o mapa. O gasto dos modelos pode demorar: sai fora da interface.</summary>
    public async void Atualizar()
    {
        string pasta = _pasta();
        Ps2ProjetoInfo? info = Ps2Projeto.Info(pasta);
        _texto.Text = "⏳ Medindo os modelos do projeto...";
        List<GastoModelo> modelos;
        try
        {
            modelos = await Task.Run(() => Ps2Orcamento.Modelos(pasta));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or ArgumentException or InvalidOperationException)
        {
            _texto.Text = "✖ Não deu para medir os modelos: " + e.Message;
            Desenhar(info?.Tela, 0);
            return;
        }
        int bytes = modelos.Sum(m => m.BytesVram);
        Desenhar(info?.Tela, bytes);
        int livre = Ps2Orcamento.VramLivre(info?.Tela);
        _texto.Text = $"{modelos.Count} modelo(s), {modelos.Sum(m => m.Vertices):N0} vértices, {bytes / 1024:N0} KB de textura; "
            + (bytes > livre ? $"⚠ passa dos {livre / 1024:N0} KB livres: o que sobrar vai pelo anel de texturas (a tela de 16 bits abre mais espaço)." : $"cabem nos {livre / 1024:N0} KB livres.");
        _pilha.Text = await Task.Run(() => TextoDaPilha(pasta));
    }

    /// <summary>
    /// DS11 i (20/11/2026): a pilha do jogo (o ps1cli pilha --ps2, Ps2Pilha): o pior caminho de chamadas do último build
    /// (os build/*.ci que o compilador grava) contra o _stack_size do linkfile.
    /// </summary>
    public static string TextoDaPilha(string pasta)
    {
        Ps1Engine.Core.Build.StackReport? r;
        try
        {
            r = Ps2Pilha.Analisar(pasta);
        }
        catch (Exception e) when (e is IOException or FormatException or UnauthorizedAccessException)
        {
            return "✕ Não deu para ler a pilha: " + e.Message;
        }
        if (r == null) return "Sem o último build: compile o jogo (▶ Testar e lançar → 🔨 Compilar) e volte aqui.";
        var sb = new System.Text.StringBuilder((r.Ok ? "✓ " : "✕ ") + Ps1Engine.Core.Build.StackCheck.Describe(r));
        foreach ((string f, int b) in r.Path.Take(12)) sb.Append(System.Globalization.CultureInfo.InvariantCulture, $"\n   {b,6} bytes  {f}");
        if (r.Recursion.Count > 0) sb.Append("\n   recursão (o grafo não tem fim): " + string.Join(", ", r.Recursion));
        return sb.ToString();
    }

    private void Desenhar(string? tela, int bytesTexturas)
    {
        _mapa.Children.Clear();
        List<FaixaVram> faixas = Faixas(tela, bytesTexturas);
        var grade = new WrapPanel { Orientation = Orientation.Horizontal, Width = PaginasPorLinha * (LadoPagina + 1), HorizontalAlignment = HorizontalAlignment.Left };
        foreach (FaixaVram f in faixas)
        {
            int paginas = (int)Math.Ceiling(f.Bytes / (double)PaginaBytes);
            for (int i = 0; i < paginas && grade.Children.Count < Paginas; i++)
            {
                var celula = new Border { Width = LadoPagina, Height = LadoPagina, Margin = new Thickness(0, 0, 1, 1), Background = Tema.Pincel(f.Cor) };
                ToolTip.SetTip(celula, f.Nome);
                grade.Children.Add(celula);
            }
        }
        _mapa.Children.Add(grade);
        var legenda = new StackPanel { Spacing = 2 };
        foreach (FaixaVram f in faixas)
        {
            var linha = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            linha.Children.Add(new Border { Width = 12, Height = 12, Background = Tema.Pincel(f.Cor) });
            linha.Children.Add(new TextBlock { Text = $"{f.Nome}: {f.Bytes / 1024:N0} KB", FontSize = 12, Foreground = Tema.Pincel(Tema.Texto) });
            legenda.Children.Add(linha);
        }
        _mapa.Children.Add(legenda);
    }
}
