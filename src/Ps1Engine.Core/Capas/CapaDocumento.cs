using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using SkiaSharp;

namespace Ps1Engine.Core.Capas;

/// <summary>Uma área do modelo da capa em milímetros: o nome e o retângulo; reservada = a área que o usuário preenche (as marcas).</summary>
public sealed record CapaArea(string Nome, float X, float Y, float L, float A, bool Reservada = false);

/// <summary>
/// Um modelo de capa ou de manual (item 40a): o tamanho da página em milímetros e as áreas. Os tamanhos das páginas são os
/// padrão das caixas (o encarte de 120 x 120 mm e o verso de 151 x 118 mm com as lombadas de 6,5 mm da caixa de CD do PS1;
/// a capa de 273 x 183 mm da caixa de DVD Amaray do PS2, com a lombada de 14 mm); confira com a gráfica antes de imprimir.
/// As faixas, as tarjas e as áreas dos selos são sugestões de layout (não são medidas oficiais) e servem só de guia.
/// As áreas "reservadas" são onde iriam o logo do console e o selo de classificação: marcas registradas e selos que só
/// valem com a classificação de verdade, que o usuário preenche se tiver o direito de usar.
/// </summary>
public sealed record CapaModelo(string Id, string Nome, string Console, float Largura, float Altura, IReadOnlyList<CapaArea> Areas, bool Paginas = false)
{
    public static readonly IReadOnlyList<CapaModelo> Todos =
    [
        new("ps1-frente", "PS1: capa da frente (encarte 120 x 120 mm)", "ps1", 120, 120,
        [
            new("faixa da esquerda (o logo do console)", 0, 0, 14, 120, true),
            new("arte", 14, 0, 106, 120),
            new("selo de classificação", 94, 98, 22, 18, true),
        ]),
        new("ps1-verso", "PS1: verso da caixa com as lombadas (151 x 118 mm)", "ps1", 151, 118,
        [
            new("lombada da esquerda", 0, 0, 6.5f, 118),
            new("verso", 6.5f, 0, 138, 118),
            new("lombada da direita", 144.5f, 0, 6.5f, 118),
            new("selo de classificação", 112, 92, 24, 20, true),
        ]),
        new("ps2-capa", "PS2: capa inteira da caixa Amaray (273 x 183 mm)", "ps2", 273, 183,
        [
            new("verso", 0, 0, 129.5f, 183),
            new("lombada", 129.5f, 0, 14, 183),
            new("tarja de cima da lombada (o logo do console)", 129.5f, 0, 14, 24, true),
            new("frente", 143.5f, 0, 129.5f, 183),
            new("tarja de cima da frente (o logo do console)", 143.5f, 0, 129.5f, 18, true),
            new("selo de classificação", 249, 158, 20, 22, true),
        ]),
        new("ps1-manual", "PS1: manual (páginas de 120 x 120 mm)", "ps1", 120, 120, [new("margem", 6, 6, 108, 108)], true),
        new("ps2-manual", "PS2: manual (páginas do tamanho da frente da caixa: 129,5 x 183 mm)", "ps2", 129.5f, 183, [new("margem", 8, 8, 113.5f, 167)], true),
    ];

    public static CapaModelo? Achar(string id) => Todos.FirstOrDefault(m => m.Id == id);
}

/// <summary>Um elemento da página: imagem (o arquivo), texto ou retângulo de cor, em milímetros.</summary>
public sealed class CapaElemento
{
    public string Tipo { get; set; } = "texto";
    public float X { get; set; }
    public float Y { get; set; }
    public float L { get; set; } = 40;
    public float A { get; set; } = 10;
    /// <summary>A imagem, relativa à pasta do documento.</summary>
    public string Arquivo { get; set; } = "";
    public string Texto { get; set; } = "";
    /// <summary>O tamanho da letra em pontos (1 pt = 1/72 de polegada, como nos editores de texto).</summary>
    public float Fonte { get; set; } = 12;
    public bool Negrito { get; set; }
    /// <summary>A cor em "#RRGGBB" (o texto e o retângulo).</summary>
    public string Cor { get; set; } = "#FFFFFF";
    /// <summary>"esquerda", "centro" ou "direita".</summary>
    public string Alinhar { get; set; } = "esquerda";
}

/// <summary>Uma página (a capa tem uma; o manual, várias).</summary>
public sealed class CapaPagina
{
    public string Fundo { get; set; } = "#101018";
    public List<CapaElemento> Elementos { get; set; } = [];
}

/// <summary>
/// O documento da capa ou do manual (item 40a): o modelo, as páginas e os elementos, gravado em
/// <c>capas/&lt;nome&gt;.capa.json</c> do projeto (as imagens ficam na mesma pasta). Exporta em PNG (300 dpi, a página
/// 1, ou uma por página) e em PDF (as páginas no tamanho certo, o texto como texto).
/// </summary>
public sealed class CapaDocumento
{
    public const string Extensao = ".capa.json";
    public const int DpiPng = 300;

    public string Modelo { get; set; } = "ps2-capa";
    public List<CapaPagina> Paginas { get; set; } = [new()];

    [JsonIgnore]
    public CapaModelo ModeloAtual => CapaModelo.Achar(Modelo) ?? CapaModelo.Todos[0];

    private static readonly JsonSerializerOptions Opcoes = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    public static CapaDocumento Ler(string arquivo)
    {
        CapaDocumento d = JsonSerializer.Deserialize<CapaDocumento>(File.ReadAllText(arquivo), Opcoes) ?? new CapaDocumento();
        if (d.Paginas.Count == 0) d.Paginas.Add(new CapaPagina());
        return d;
    }

    public void Gravar(string arquivo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(arquivo))!);
        File.WriteAllText(arquivo, JsonSerializer.Serialize(this, Opcoes));
    }

    public static SKColor Cor(string hex, SKColor padrao)
    {
        string h = (hex ?? "").Trim().TrimStart('#');
        return h.Length == 6 && uint.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v)
            ? new SKColor((byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : padrao;
    }

    /// <summary>
    /// Desenha a página <paramref name="pagina"/> num canvas em que 1 mm = <paramref name="pxPorMm"/> unidades. Com
    /// <paramref name="guias"/>, as áreas do modelo (tracejadas; as reservadas com a hachura vermelha) por cima, só para
    /// a prévia: a exportação nunca leva as guias.
    /// </summary>
    public void Desenhar(SKCanvas c, int pagina, float pxPorMm, string pastaImagens, bool guias)
    {
        CapaModelo m = ModeloAtual;
        CapaPagina p = Paginas[Math.Clamp(pagina, 0, Paginas.Count - 1)];
        c.Save();
        c.Scale(pxPorMm);
        using (var fundo = new SKPaint { Color = Cor(p.Fundo, SKColors.Black) })
            c.DrawRect(0, 0, m.Largura, m.Altura, fundo);
        foreach (CapaElemento e in p.Elementos)
        {
            var r = SKRect.Create(e.X, e.Y, e.L, e.A);
            switch (e.Tipo)
            {
                case "retangulo":
                    using (var tinta = new SKPaint { Color = Cor(e.Cor, SKColors.White) }) c.DrawRect(r, tinta);
                    break;
                case "imagem":
                    string arq = Path.Combine(pastaImagens, e.Arquivo);
                    if (e.Arquivo.Length > 0 && File.Exists(arq))
                    {
                        using SKBitmap? bmp = SKBitmap.Decode(arq);
                        if (bmp != null)
                        {
                            using var img = SKImage.FromBitmap(bmp);
                            using var suave = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
                            c.DrawImage(img, r, suave);
                        }
                    }
                    break;
                default:
                    DesenharTexto(c, e, r);
                    break;
            }
        }
        if (guias)
        {
            using var traco = new SKPaint { Color = new SKColor(0xF9, 0xE2, 0xAF), Style = SKPaintStyle.Stroke, StrokeWidth = 0.3f, PathEffect = SKPathEffect.CreateDash([1.5f, 1f], 0) };
            using var reserva = new SKPaint { Color = new SKColor(0xF3, 0x8B, 0xA8, 0x60), Style = SKPaintStyle.Fill };
            foreach (CapaArea a in m.Areas)
            {
                var r = SKRect.Create(a.X, a.Y, a.L, a.A);
                if (a.Reservada) c.DrawRect(r, reserva);
                c.DrawRect(r, traco);
            }
        }
        c.Restore();
    }

    private static void DesenharTexto(SKCanvas c, CapaElemento e, SKRect r)
    {
        // o tamanho em pontos para milímetros (1 pt = 25,4 / 72 mm); quebra as linhas na largura da caixa
        float tamMm = e.Fonte * 25.4f / 72f;
        using var face = SKTypeface.FromFamilyName("Arial", e.Negrito ? SKFontStyle.Bold : SKFontStyle.Normal);
        using var tinta = new SKPaint { Color = Cor(e.Cor, SKColors.White), IsAntialias = true, Typeface = face, TextSize = tamMm };
        float y = r.Top + tamMm;
        foreach (string linha in Quebrar(e.Texto, tinta, r.Width))
        {
            if (y > r.Bottom + 0.01f) break;
            float w = tinta.MeasureText(linha);
            float x = e.Alinhar == "centro" ? r.MidX - w / 2 : e.Alinhar == "direita" ? r.Right - w : r.Left;
            c.DrawText(linha, x, y, tinta);
            y += tamMm * 1.25f;
        }
    }

    /// <summary>As linhas do texto que cabem na largura (as quebras do texto valem; as palavras não são cortadas).</summary>
    public static List<string> Quebrar(string texto, SKPaint fonte, float largura)
    {
        var linhas = new List<string>();
        foreach (string par in (texto ?? "").Replace("\r", "", StringComparison.Ordinal).Split('\n'))
        {
            string atual = "";
            foreach (string palavra in par.Split(' '))
            {
                string tenta = atual.Length == 0 ? palavra : atual + " " + palavra;
                if (atual.Length > 0 && fonte.MeasureText(tenta) > largura)
                {
                    linhas.Add(atual);
                    atual = palavra;
                }
                else atual = tenta;
            }
            linhas.Add(atual);
        }
        return linhas;
    }

    /// <summary>A página em PNG a <see cref="DpiPng"/> pontos por polegada (sem as guias).</summary>
    public byte[] Png(int pagina, string pastaImagens, int dpi = DpiPng)
    {
        CapaModelo m = ModeloAtual;
        float pxPorMm = dpi / 25.4f;
        using var bmp = new SKBitmap((int)MathF.Round(m.Largura * pxPorMm), (int)MathF.Round(m.Altura * pxPorMm));
        using (var c = new SKCanvas(bmp)) Desenhar(c, pagina, pxPorMm, pastaImagens, false);
        using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    /// <summary>Todas as páginas num PDF, cada uma no tamanho do modelo (o texto vai como texto).</summary>
    public byte[] Pdf(string pastaImagens)
    {
        CapaModelo m = ModeloAtual;
        const float ptPorMm = 72f / 25.4f;
        using var ms = new MemoryStream();
        using (var doc = SKDocument.CreatePdf(ms))
        {
            for (int i = 0; i < Paginas.Count; i++)
            {
                using SKCanvas c = doc.BeginPage(m.Largura * ptPorMm, m.Altura * ptPorMm);
                Desenhar(c, i, ptPorMm, pastaImagens, false);
                doc.EndPage();
            }
            doc.Close();
        }
        return ms.ToArray();
    }
}
