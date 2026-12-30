using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ps1Engine.Core.Fonts;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Studio.ViewModels;

/// <summary>
/// A aba 🔤 Fontes do PS2 (o par da "Fontes e títulos" do PS1): escolhe a fonte do texto do jogo e o tamanho, e mostra
/// a prévia com o atlas de verdade, o mesmo que o build grava em <c>src/fonte_ps2.c</c> (<see cref="Ps2Projeto.GerarFonte"/>):
/// o <see cref="FontAtlas"/> sem contorno e sem borda suave, desenhado como o <c>texto.c</c> desenha na tela de 640x448.
/// Grava nos campos <see cref="Ps2ProjetoInfo.Fonte"/> e <see cref="Ps2ProjetoInfo.FonteTamanho"/> do ps2projeto.json, os
/// mesmos da aba ⚙ Projeto da janela do PS2 (as duas leem o mesmo arquivo).
/// </summary>
public sealed partial class Ps2FontesViewModel : ObservableObject
{
    /// <summary>A tela do PS2 em que o texto é desenhado (o modelo3d desenha em 640x448).</summary>
    public const int TelaLargura = 640, TelaAltura = 448;

    /// <summary>A faixa do tamanho (a mesma do GerarFonte e da aba ⚙ Projeto).</summary>
    public const int TamanhoMin = 6, TamanhoMax = 40;

    /// <summary>A paleta do atlas no jogo: 256 cores de 32 bits (g_FonteClut do fonte_ps2.c).</summary>
    public const int PaletaBytes = 256 * 4;

    /// <summary>O maior atlas: o FontAtlas não passa de 256x256 (MaxSize), em 8 bits, mais a paleta.</summary>
    public const int AtlasBytesMax = FontAtlas.MaxSize * FontAtlas.MaxSize + PaletaBytes;

    /// <summary>Bytes de uma linha do HUD no ps2.texto (MUNDO_TEXTO_MAX do mundo.h é 96, com o \0).</summary>
    public const int LinhaHudBytes = 95;

    private readonly List<string> _fontesFonte = [];
    private bool _lendo;

    public string Pasta { get; }

    /// <summary>Os nomes das fontes para a lista (a mesma lista da aba ⚙ Projeto: as do pacote tools/fonts e a do projeto).</summary>
    public ObservableCollection<string> Fontes { get; } = [];

    [ObservableProperty] private int _fonteIndex = -1;
    [ObservableProperty] private int _tamanho = 16;
    [ObservableProperty] private string _texto = Ps2Projeto.TextoTeste;
    [ObservableProperty] private int _x = 32;
    [ObservableProperty] private int _y = 32;
    [ObservableProperty] private int _corR = 128;
    [ObservableProperty] private int _corG = 128;
    [ObservableProperty] private int _corB = 128;
    [ObservableProperty] private WriteableBitmap? _previa;
    [ObservableProperty] private string _atlasInfo = "";
    [ObservableProperty] private string _exemploLua = "";
    [ObservableProperty] private string _status = "";

    /// <summary>O atlas da última prévia (null se a fonte não abriu ou não coube).</summary>
    public FontAtlas? Atlas { get; private set; }

    /// <summary>Bytes que o atlas ocupa no jogo: a textura de 8 bits em lados potência de 2 e a paleta (0 sem atlas).</summary>
    public int AtlasBytes { get; private set; }

    /// <summary>A fonte escolhida ("pacote:..." ou o arquivo do projeto); null sem escolha.</summary>
    public string? FonteEscolhida => FonteIndex >= 0 && FonteIndex < _fontesFonte.Count ? _fontesFonte[FonteIndex] : null;

    public Ps2FontesViewModel(string pasta)
    {
        Pasta = Path.GetFullPath(pasta);
        Ler();
    }

    /// <summary>Lê a fonte e o tamanho do ps2projeto.json e refaz a prévia.</summary>
    [RelayCommand]
    public void Ler()
    {
        Ps2ProjetoInfo? info = LerInfo();
        _lendo = true;
        try
        {
            Fontes.Clear();
            _fontesFonte.Clear();
            foreach (var (fonte, nome) in FontAtlas.Bundled(Pasta))
            {
                _fontesFonte.Add(fonte);
                Fontes.Add(nome);
            }
            string atual = info?.Fonte ?? new Ps2ProjetoInfo().Fonte;
            if (!_fontesFonte.Contains(atual))
            {
                _fontesFonte.Add(atual); // um TTF/OTF do projeto
                Fontes.Add(atual);
            }
            FonteIndex = _fontesFonte.IndexOf(atual);
            Tamanho = Math.Clamp(info?.FonteTamanho ?? 16, TamanhoMin, TamanhoMax);
        }
        finally
        {
            _lendo = false;
        }
        Atualizar();
        if (info != null) Status = $"Fonte do projeto: {Fontes[FonteIndex]}, {Tamanho} pixels.";
    }

    /// <summary>Grava a fonte e o tamanho no ps2projeto.json (os outros campos ficam como estão).</summary>
    [RelayCommand]
    public void Gravar()
    {
        Ps2ProjetoInfo? info = LerInfo();
        if (info == null) return;
        if (FonteEscolhida is not { } fonte)
        {
            Status = "Escolha uma fonte na lista primeiro.";
            return;
        }
        info.Fonte = fonte;
        info.FonteTamanho = Math.Clamp(Tamanho, TamanhoMin, TamanhoMax);
        try
        {
            Ps2Projeto.Salvar(Pasta, info);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = "✖ Não deu para gravar o ps2projeto.json: " + e.Message;
            return;
        }
        Status = Atlas == null
            ? "⚠ Fonte gravada, mas o atlas não saiu (veja o aviso acima): o jogo fica sem texto até trocar a fonte ou o tamanho."
            : "✔ Fonte gravada; vale no próximo 🔨 Compilar ou ▶ Jogar.";
    }

    partial void OnFonteIndexChanged(int value)
    {
        if (!_lendo) Atualizar();
    }

    partial void OnTamanhoChanged(int value)
    {
        int certo = Math.Clamp(value, TamanhoMin, TamanhoMax);
        if (certo != value)
        {
            Tamanho = certo; // volta aqui com o valor certo
            return;
        }
        if (!_lendo) Atualizar();
    }

    partial void OnTextoChanged(string value) => AtualizarPrevia();

    partial void OnXChanged(int value) => AtualizarPrevia();

    partial void OnYChanged(int value) => AtualizarPrevia();

    partial void OnCorRChanged(int value) => AtualizarPrevia();

    partial void OnCorGChanged(int value) => AtualizarPrevia();

    partial void OnCorBChanged(int value) => AtualizarPrevia();

    private Ps2ProjetoInfo? LerInfo()
    {
        try
        {
            Ps2ProjetoInfo? info = Ps2Projeto.Info(Pasta);
            if (info == null) Status = "✖ Esta pasta não tem o ps2projeto.json (não é um projeto de PS2).";
            return info;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Status = "✖ O ps2projeto.json não abre: " + e.Message;
            return null;
        }
    }

    /// <summary>Refaz o atlas (com a fonte e o tamanho de agora) e a prévia.</summary>
    private void Atualizar()
    {
        Atlas = null;
        AtlasBytes = 0;
        if (FonteEscolhida is not { } fonte)
        {
            AtlasInfo = "Escolha uma fonte na lista.";
            AtualizarPrevia();
            return;
        }
        string? arq = FontAtlas.ResolveSource(Pasta, fonte);
        if (arq == null)
        {
            AtlasInfo = $"✖ A fonte '{fonte}' não foi achada (tools/fonts ou a pasta do projeto): o jogo ficaria sem texto.";
            AtualizarPrevia();
            return;
        }
        try
        {
            // o mesmo pedido do Ps2Projeto.GerarFonte: sem borda suave e sem contorno
            Atlas = FontAtlas.Build(arq, new GameFontDef { Size = Tamanho, Smooth = false, Outline = 0 });
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or IOException)
        {
            AtlasInfo = $"✖ Não cabe ou não abre: {e.Message}. O limite é o atlas de {FontAtlas.MaxSize}x{FontAtlas.MaxSize}; diminua o tamanho.";
            AtualizarPrevia();
            return;
        }
        var (w, h) = LadosNoJogo(Atlas);
        AtlasBytes = w * h + PaletaBytes;
        AtlasInfo = string.Create(CultureInfo.InvariantCulture,
            $"Atlas {Atlas.Width}x{Atlas.Height} ({Atlas.Glyphs.Count} letras); no jogo, {w}x{h} em 8 bits + a paleta de {PaletaBytes} bytes = {AtlasBytes} bytes. " +
            $"✔ Cabe no limite de {FontAtlas.MaxSize}x{FontAtlas.MaxSize} ({AtlasBytesMax} bytes). Altura da linha: {Atlas.LineHeight} pixels.");
        AtualizarPrevia();
    }

    /// <summary>
    /// Os lados da textura do atlas no jogo: a potência de 2 a partir de 8 que cobre o atlas (o GS pede potência de 2; a
    /// mesma conta do <see cref="Ps2Projeto.GerarFonte"/>).
    /// </summary>
    public static (int W, int H) LadosNoJogo(FontAtlas at)
    {
        int w = 8, h = 8;
        while (w < at.Width) w *= 2;
        while (h < at.Height) h *= 2;
        return (w, h);
    }

    private void AtualizarPrevia()
    {
        string t = Texto ?? "";
        int r = Math.Clamp(CorR, 0, 255), g = Math.Clamp(CorG, 0, 255), b = Math.Clamp(CorB, 0, 255);
        ExemploLua = string.Create(CultureInfo.InvariantCulture,
            $"ps2.texto(1, {X}, {Y}, \"{t.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal)}\", {r}, {g}, {b})");
        int bytes = Encoding.UTF8.GetByteCount(t);
        if (bytes > LinhaHudBytes)
            ExemploLua += $"\n-- ⚠ {bytes} bytes: cada linha do HUD guarda até {LinhaHudBytes} (o resto não aparece no jogo).";
        int[] tela = DesenharTela(Atlas, t, X, Y, r, g, b);
        try
        {
            Previa = Bitmap(tela);
        }
        catch (InvalidOperationException)
        {
            Previa = null; // sem a plataforma do Avalonia (não acontece na janela)
        }
    }

    /// <summary>
    /// A tela de 640x448 (ARGB, fundo preto) com o texto como o <c>texto.c</c> desenha: a letra em (caneta + xoff,
    /// linha + ascent + yoff), a caneta anda o avanço, o \n volta para o x e desce uma linha, a letra que a fonte não tem vira
    /// '?', até 512 letras (TEXTO_MAX_LETRAS). A cor de cada pixel é a do atlas (o índice k da paleta do GerarFonte: 1 preto,
    /// 15 branco) vezes a cor do texto / 128, no máximo 255 (128 = a cor da fonte; 255 = o dobro).
    /// </summary>
    public static int[] DesenharTela(FontAtlas? at, string texto, int x, int y, int r, int g, int b)
    {
        var tela = new int[TelaLargura * TelaAltura];
        Array.Fill(tela, unchecked((int)0xFF000000));
        if (at == null) return tela;
        int pen = x, linha = y, n = 0;
        foreach (int code in FontAtlas.Codes(texto))
        {
            if (n >= 512) break;
            if (code == '\n')
            {
                pen = x;
                linha += at.LineHeight;
                continue;
            }
            if ((at.Find(code) ?? at.Find('?')) is not { } l) continue;
            if (l.W > 0 && l.H > 0)
            {
                int gx = pen + l.XOff, gy = linha + at.Ascent + l.YOff;
                for (int yy = 0; yy < l.H; yy++)
                {
                    int ty = gy + yy;
                    if (ty < 0 || ty >= TelaAltura) continue;
                    for (int xx = 0; xx < l.W; xx++)
                    {
                        int tx = gx + xx;
                        int k = at.Pixels[(l.V + yy) * at.Width + l.U + xx];
                        if (k == 0 || tx < 0 || tx >= TelaLargura) continue; // o índice 0 é transparente (alfa 0)
                        int v = (int)Math.Round((k == 1 ? 0 : (k - 1) / 14f) * 255);
                        int cr = Math.Min(255, v * r / 128), cg = Math.Min(255, v * g / 128), cb = Math.Min(255, v * b / 128);
                        tela[ty * TelaLargura + tx] = unchecked((int)0xFF000000) | cr << 16 | cg << 8 | cb;
                    }
                }
                n++;
            }
            pen += l.Advance;
        }
        return tela;
    }

    private static WriteableBitmap Bitmap(int[] tela)
    {
        var bmp = new WriteableBitmap(new PixelSize(TelaLargura, TelaAltura), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using ILockedFramebuffer fb = bmp.Lock();
        for (int y = 0; y < TelaAltura; y++)
            System.Runtime.InteropServices.Marshal.Copy(tela, y * TelaLargura, fb.Address + y * fb.RowBytes, TelaLargura);
        return bmp;
    }
}
