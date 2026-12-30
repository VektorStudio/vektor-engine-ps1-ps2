using Ps1Engine.Core.Capas;
using Ps1Engine.Core.Producao;
using SkiaSharp;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>O editor de capa e de manual (itens 40a e 40b): os modelos, o desenho, o PNG e o PDF, e a arte pela IA.</summary>
public sealed class CapaTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "capa_" + Guid.NewGuid().ToString("N"));

    public CapaTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static SKColor Pixel(byte[] png, int x, int y)
    {
        using SKBitmap b = SKBitmap.Decode(png);
        return b.GetPixel(x, y);
    }

    [Fact]
    public void ModelsHaveTheStandardBoxSizes()
    {
        Assert.Equal((273f, 183f), (CapaModelo.Achar("ps2-capa")!.Largura, CapaModelo.Achar("ps2-capa")!.Altura));
        Assert.Equal((120f, 120f), (CapaModelo.Achar("ps1-frente")!.Largura, CapaModelo.Achar("ps1-frente")!.Altura));
        Assert.Equal((151f, 118f), (CapaModelo.Achar("ps1-verso")!.Largura, CapaModelo.Achar("ps1-verso")!.Altura));
        // a lombada do PS2 entre o verso e a frente; as áreas dos logos e dos selos ficam reservadas para o usuário
        CapaModelo ps2 = CapaModelo.Achar("ps2-capa")!;
        Assert.Contains(ps2.Areas, a => a.Nome == "lombada" && a.X == 129.5f && a.L == 14);
        Assert.All(ps2.Areas.Where(a => a.Nome.Contains("logo", StringComparison.Ordinal) || a.Nome.Contains("selo", StringComparison.Ordinal)), a => Assert.True(a.Reservada));
    }

    [Fact]
    public void PngAt300DpiDrawsTheElementsAndNotTheGuides()
    {
        var d = new CapaDocumento { Modelo = "ps1-frente" };
        d.Paginas[0].Fundo = "#000000";
        d.Paginas[0].Elementos.Add(new CapaElemento { Tipo = "retangulo", X = 20, Y = 20, L = 40, A = 40, Cor = "#C82828" });
        // uma imagem azul de 8x8 esticada em 30x30 mm
        using (var bmp = new SKBitmap(8, 8))
        {
            bmp.Erase(new SKColor(0, 0, 200));
            File.WriteAllBytes(Path.Combine(_dir, "arte.png"), bmp.Encode(SKEncodedImageFormat.Png, 100).ToArray());
        }
        d.Paginas[0].Elementos.Add(new CapaElemento { Tipo = "imagem", X = 70, Y = 70, L = 30, A = 30, Arquivo = "arte.png" });
        d.Paginas[0].Elementos.Add(new CapaElemento { Tipo = "texto", X = 20, Y = 80, L = 45, A = 30, Texto = "MEU JOGO DE TESTE", Fonte = 24, Cor = "#FFFFFF" });
        byte[] png = d.Png(0, _dir);
        float p = 300 / 25.4f;
        using (SKBitmap b = SKBitmap.Decode(png)) Assert.Equal((1417, 1417), (b.Width, b.Height)); // 120 mm a 300 dpi
        Assert.Equal(new SKColor(0xC8, 0x28, 0x28), Pixel(png, (int)(40 * p), (int)(40 * p)));
        Assert.Equal(new SKColor(0, 0, 200), Pixel(png, (int)(85 * p), (int)(85 * p)));
        Assert.Equal(SKColors.Black, Pixel(png, (int)(5 * p), (int)(5 * p))); // a faixa reservada não vai para a exportação
        // o texto acende pixels claros na caixa dele
        using (SKBitmap b = SKBitmap.Decode(png))
        {
            int claros = 0;
            for (int y = (int)(80 * p); y < (int)(110 * p); y += 2)
                for (int x = (int)(20 * p); x < (int)(65 * p); x += 2)
                    if (b.GetPixel(x, y).Red > 200) claros++;
            Assert.True(claros > 100, $"{claros} pixels de texto");
        }
        // a prévia com as guias pinta a área reservada
        using var prev = new SKBitmap(240, 240);
        using (var c = new SKCanvas(prev)) d.Desenhar(c, 0, 2, _dir, guias: true);
        Assert.NotEqual(SKColors.Black, prev.GetPixel(10, 100));
    }

    [Fact]
    public void PdfHasOnePagePerManualPageAndSurvivesSaving()
    {
        var d = new CapaDocumento { Modelo = "ps2-manual" };
        d.Paginas[0].Elementos.Add(new CapaElemento { Texto = "Controles: X pula" });
        d.Paginas.Add(new CapaPagina { Fundo = "#FFFFFF" });
        string arq = Path.Combine(_dir, "manual" + CapaDocumento.Extensao);
        d.Gravar(arq);
        CapaDocumento lido = CapaDocumento.Ler(arq);
        Assert.Equal(2, lido.Paginas.Count);
        Assert.Equal("Controles: X pula", lido.Paginas[0].Elementos[0].Texto);
        byte[] pdf = lido.Pdf(_dir);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        string s = System.Text.Encoding.Latin1.GetString(pdf);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(s, @"/Type\s*/Page[^s]").Count);
    }

    [Fact]
    public void LongTextBreaksOnWords()
    {
        using var tinta = new SKPaint { TextSize = 10 };
        List<string> l = CapaDocumento.Quebrar("um dois tres quatro cinco seis sete", tinta, tinta.MeasureText("um dois tres"));
        Assert.True(l.Count >= 3);
        Assert.All(l, x => Assert.True(tinta.MeasureText(x) <= tinta.MeasureText("um dois tres") + 0.01f || !x.Contains(' ', StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ArtComesFromTheImageEngine()
    {
        var x = new IaExecutorFalso();
        var orq = new IaOrquestrador(_dir, IaFerramentas.DoRepositorio(WorldRoomsCodegenTests.RepoRoot()), x);
        string saida = Path.Combine(_dir, "capas", "arte_ia.png");
        await orq.GerarImagemAsync("capa de jogo de terror, casa abandonada", 7, saida);
        Assert.True(File.Exists(saida));
        Assert.Contains(x.Chamadas, c => c.Args.Contains("capa de jogo de terror, casa abandonada") || c.Args.Any(a => a.EndsWith("capa de jogo de terror, casa abandonada", StringComparison.Ordinal)));
    }

    [Fact]
    public void CommandsPageComesFromControlsJsonAndFitsTheManualMargin()
    {
        // 48b: o projeto de PS1 sem controls.json usa o mapa padrão do jogo; cada ação com botão vira uma linha
        List<LinhaComando> linhas = CapaComandos.DoProjeto(_dir);
        Assert.Contains(linhas, l => l.Acao == "Correr" && l.Botoes.Length > 0);
        Assert.Contains(linhas, l => l.Acao == "Salvar no memory card" && l.Botoes.Contains('+', StringComparison.Ordinal));
        CapaModelo manual = CapaModelo.Achar("ps1-manual")!;
        CapaPagina p = CapaComandos.Pagina(manual, linhas);
        Assert.Equal("COMANDOS", p.Elementos[0].Texto);
        Assert.Equal(1 + 2 * linhas.Count, p.Elementos.Count);
        CapaArea m = manual.Areas.Single(a => a.Nome == "margem");
        Assert.All(p.Elementos, e => Assert.True(e.X >= m.X - 0.01f && e.X + e.L <= m.X + m.L + 0.01f && e.Y + e.A <= m.Y + m.A + 0.01f));
        Assert.All(p.Elementos.Skip(1), e => Assert.InRange(e.Fonte, 6f, 11f));
        // 48a: a imagem do usuário no tamanho exato da área reservada e a região no pé da tarja
        CapaModelo frente = CapaModelo.Achar("ps1-frente")!;
        CapaArea faixa = CapaComandos.Reservadas(frente)[0];
        CapaElemento img = CapaComandos.ImagemNaArea(faixa, "tarja.png");
        Assert.Equal((faixa.X, faixa.Y, faixa.L, faixa.A, "tarja.png"), (img.X, img.Y, img.L, img.A, img.Arquivo));
        CapaElemento reg = CapaComandos.TextoRegiao(frente, "NTSC U/C");
        Assert.Equal("NTSC U/C", reg.Texto);
        Assert.True(reg.Y + reg.A <= faixa.Y + faixa.A + 0.01f && reg.X == faixa.X);
        Assert.Empty(CapaComandos.Reservadas(manual));
    }
}
