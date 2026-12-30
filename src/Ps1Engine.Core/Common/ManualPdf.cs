using System.Text;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace Ps1Engine.Core.Common;

/// <summary>
/// O manual principal da engine em PDF (item 51f): os documentos do projeto (Markdown) num PDF de páginas A4, com o texto
/// como texto (dá para buscar e copiar). Entende o que os documentos usam: os títulos (#, ##, ###), os parágrafos, as
/// listas, as tabelas e os blocos de código; os links e as marcas de negrito e de código viram o texto deles. O texto é o
/// dos documentos (próprio do projeto); nada dos manuais do fabricante é copiado.
/// </summary>
public static partial class ManualPdf
{
    /// <summary>Os documentos do manual principal, em ordem (o 1º é o corpo; os outros, os apêndices).</summary>
    public static readonly string[] Documentos = ["docs/MANUAL_PRINCIPAL.md", "docs/ENGINE_2D.md", "docs/ps2/TIM2.md"];

    /// <summary>Manuais ilustrados separados para PS1 e PS2 (Hardware e Uso).</summary>
    public static readonly (string Doc, string Saida, string Titulo)[] ManuaisSeparados =
    [
        ("docs/manuais/MANUAL_HARDWARE_PS1.md", "docs/ps2/manuais/Manual_Hardware_PS1.pdf", "Vektor Engine — Manual de Hardware (PlayStation 1)"),
        ("docs/manuais/MANUAL_USO_PS1.md", "docs/ps2/manuais/Manual_Uso_PS1.pdf", "Vektor Engine — Manual de Uso (PlayStation 1)"),
        ("docs/manuais/MANUAL_HARDWARE_PS2.md", "docs/ps2/manuais/Manual_Hardware_PS2.pdf", "Vektor Engine — Manual de Hardware (PlayStation 2)"),
        ("docs/manuais/MANUAL_USO_PS2.md", "docs/ps2/manuais/Manual_Uso_PS2.pdf", "Vektor Engine — Manual de Uso (PlayStation 2)"),
    ];

    /// <summary>Onde o PDF fica (a aba ❓ Manuais do Studio lista esta pasta).</summary>
    public const string Saida = "docs/ps2/manuais/Manual_Principal_PS1_e_PS2.pdf";

    const float Largura = 595, Altura = 842, Margem = 36;

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]*\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"^!\[([^\]]*)\]\(([^)]+)\)$")]
    private static partial Regex ImagemLinha();

    /// <summary>Gera o PDF dos documentos (caminhos relativos ao repositório). Devolve o número de páginas.</summary>
    public static int Gerar(string repoRoot, string saida, IReadOnlyList<string>? documentos = null, string? titulo = null)
    {
        documentos ??= Documentos;
        string tituloFinal = string.IsNullOrWhiteSpace(titulo) ? "Manual principal da engine (PS1 e PS2)" : titulo.Trim();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(saida))!);
        using var fs = File.Create(saida);
        var meta = new SKDocumentPdfMetadata(300f, 101)
        {
            Title = tituloFinal,
            Author = "Vektor Engine",
            Creation = DateTime.Now,
        };
        using SKDocument doc = SKDocument.CreatePdf(fs, meta);
        using var p = new Paginador(doc, tituloFinal);
        for (int i = 0; i < documentos.Count; i++)
        {
            string arq = Path.Combine(repoRoot, documentos[i]);
            if (!File.Exists(arq)) throw new FileNotFoundException($"falta o documento {documentos[i]}");
            if (i > 0) p.NovaPagina();
            if (i > 0) p.Faixa($"Apêndice {(char)('A' + i - 1)}");
            string baseDir = Path.GetDirectoryName(Path.GetFullPath(arq)) ?? Path.GetFullPath(repoRoot);
            Renderizar(p, File.ReadAllLines(arq), baseDir, repoRoot);
        }
        p.Fechar();
        doc.Close();
        return p.Paginas;
    }

    /// <summary>Gera o manual principal e os 4 manuais separados de PS1/PS2. Devolve páginas por arquivo.</summary>
    public static Dictionary<string, int> GerarTodos(string repoRoot)
    {
        var paginas = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            [Saida] = Gerar(repoRoot, Path.Combine(repoRoot, Saida)),
        };
        foreach (var (doc, saida, titulo) in ManuaisSeparados)
        {
            paginas[saida] = Gerar(repoRoot, Path.Combine(repoRoot, saida), [doc], titulo);
        }
        return paginas;
    }

    private sealed class Paginador : IDisposable
    {
        private readonly SKDocument _doc;
        private readonly string _tituloRodape;
        private SKCanvas? _c;
        private float _y;
        public int Paginas { get; private set; }
        public readonly SKTypeface Normal = SKTypeface.FromFamilyName("Segoe UI") ?? SKTypeface.Default;
        public readonly SKTypeface Negrito = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold) ?? SKTypeface.Default;
        public readonly SKTypeface Mono = SKTypeface.FromFamilyName("Consolas") ?? SKTypeface.Default;

        public Paginador(SKDocument doc, string tituloRodape)
        {
            _doc = doc;
            _tituloRodape = tituloRodape;
            NovaPagina();
        }

        public SKCanvas C => _c!;
        public float Y { get => _y; set => _y = value; }

        public void NovaPagina()
        {
            if (_c != null) Rodape();
            if (_c != null) _doc.EndPage();
            _c = _doc.BeginPage(Largura, Altura);
            Paginas++;
            _y = Margem;
        }

        private void Rodape()
        {
            using var linha = new SKPaint { Color = new SKColor(215, 218, 232), StrokeWidth = 0.5f };
            C.DrawLine(Margem, Altura - 36, Largura - Margem, Altura - 36, linha);
            using var t = Tinta(Normal, 8, new SKColor(120, 120, 130));
            C.DrawText($"{_tituloRodape} — página {Paginas}", Margem, Altura - 22, t);
        }

        public void Fechar()
        {
            Rodape();
            _doc.EndPage();
            _c = null;
        }

        /// <summary>Garante "h" pontos livres na página (senão, uma página nova).</summary>
        public void Espaco(float h)
        {
            if (_y + h > Altura - Margem) NovaPagina();
        }

        public void Faixa(string texto)
        {
            using var t = Tinta(Negrito, 11, new SKColor(90, 90, 160));
            C.DrawText(texto, Margem, _y + 11, t);
            _y += 22;
        }

        public void Dispose()
        {
            Normal.Dispose();
            Negrito.Dispose();
            Mono.Dispose();
        }
    }

    private static SKPaint Tinta(SKTypeface f, float tam, SKColor cor) => new() { Typeface = f, TextSize = tam, Color = cor, IsAntialias = true };

    /// <summary>O texto de uma linha sem as marcas do Markdown e sem os caracteres que a fonte não tem (os emojis).</summary>
    private static string Limpo(string s, SKTypeface fonte)
    {
        s = Link().Replace(s, "$1").Replace("**", "").Replace("`", "").Replace("\\|", "|");
        s = Regex.Replace(s, @"(?<![\w*])\*([^*\s][^*]*?)\*(?![\w*])", "$1"); // o itálico
        var sb = new StringBuilder();
        using var font = new SKFont(fonte);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (char.IsSurrogate(c) || c == '️' || c == '‍') continue;
            if (c > 0x2000 && font.GetGlyph(c) == 0) continue;
            sb.Append(c);
        }
        return Regex.Replace(sb.ToString(), "  +", " ").Trim();
    }

    /// <summary>Quebra o texto em linhas que cabem em "largura".</summary>
    private static List<string> Quebrar(string texto, SKPaint t, float largura)
    {
        var linhas = new List<string>();
        var atual = new StringBuilder();
        foreach (string palavra in texto.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string tentativa = atual.Length == 0 ? palavra : atual + " " + palavra;
            if (t.MeasureText(tentativa) <= largura || atual.Length == 0) atual.Clear().Append(tentativa);
            else
            {
                linhas.Add(atual.ToString());
                atual.Clear().Append(palavra);
            }
        }
        if (atual.Length > 0) linhas.Add(atual.ToString());
        if (linhas.Count == 0) linhas.Add("");
        return linhas;
    }

    private static void Paragrafo(Paginador p, string texto, SKTypeface f, float tam, float recuo = 0, string marca = "", SKColor? cor = null)
    {
        using var t = Tinta(f, tam, cor ?? new SKColor(30, 30, 40));
        float alt = tam * 1.4f;
        List<string> linhas = Quebrar(Limpo(texto, f), t, Largura - 2 * Margem - recuo);
        for (int i = 0; i < linhas.Count; i++)
        {
            p.Espaco(alt);
            if (i == 0 && marca.Length > 0) p.C.DrawText(marca, Margem + recuo - 12, p.Y + tam, t);
            p.C.DrawText(linhas[i], Margem + recuo, p.Y + tam, t);
            p.Y += alt;
        }
    }

    private static void Tabela(Paginador p, List<string[]> linhas)
    {
        int n = linhas.Max(l => l.Length);
        float total = Largura - 2 * Margem;
        // a largura de cada coluna pelo texto mais comprido dela (com um mínimo), somando a largura da página
        double[] peso = new double[n];
        for (int c = 0; c < n; c++) peso[c] = Math.Max(6, linhas.Max(l => c < l.Length ? Math.Min(60, l[c].Length) : 0));
        double soma = peso.Sum();
        float[] larg = [.. peso.Select(w => (float)(w / soma * total))];
        const float tam = 8.5f, pad = 3;
        for (int r = 0; r < linhas.Count; r++)
        {
            SKTypeface f = r == 0 ? p.Negrito : p.Normal;
            using var t = Tinta(f, tam, new SKColor(30, 30, 40));
            var celulas = new List<List<string>>();
            for (int c = 0; c < n; c++) celulas.Add(Quebrar(Limpo(c < linhas[r].Length ? linhas[r][c] : "", f), t, larg[c] - 2 * pad));
            float alt = celulas.Max(l => l.Count) * tam * 1.3f + 2 * pad;
            p.Espaco(alt);
            if (r == 0)
            {
                using var fundo = new SKPaint { Color = new SKColor(230, 232, 245) };
                p.C.DrawRect(Margem, p.Y, total, alt, fundo);
            }
            float x = Margem;
            for (int c = 0; c < n; c++)
            {
                for (int k = 0; k < celulas[c].Count; k++) p.C.DrawText(celulas[c][k], x + pad, p.Y + pad + tam + k * tam * 1.3f, t);
                x += larg[c];
            }
            using var linha = new SKPaint { Color = new SKColor(200, 200, 210), StrokeWidth = 0.5f };
            p.C.DrawLine(Margem, p.Y + alt, Margem + total, p.Y + alt, linha);
            p.Y += alt;
        }
        p.Y += 6;
    }

    private static void BlocoCodigoLinha(Paginador p, string texto)
    {
        using var t = Tinta(p.Mono, 8.2f, new SKColor(45, 50, 78));
        float alt = 8.2f * 1.4f;
        List<string> linhas = Quebrar(Limpo(texto, p.Mono), t, Largura - 2 * Margem - 16f);
        foreach (string ln in linhas)
        {
            p.Espaco(alt);
            using (var fundo = new SKPaint { Color = new SKColor(244, 245, 250) })
                p.C.DrawRect(Margem, p.Y, Largura - 2 * Margem, alt, fundo);
            using (var barra = new SKPaint { Color = new SKColor(154, 164, 200) })
                p.C.DrawRect(Margem, p.Y, 2.5f, alt, barra);
            p.C.DrawText(ln, Margem + 8f, p.Y + 8.5f, t);
            p.Y += alt;
        }
    }

    private static void BlocoCitacao(Paginador p, string texto)
    {
        using var t = Tinta(p.Normal, 9.5f, new SKColor(35, 48, 92));
        float alt = 9.5f * 1.42f;
        List<string> linhas = Quebrar(Limpo(texto, p.Normal), t, Largura - 2 * Margem - 22f);
        float totalAlt = linhas.Count * alt + 6f;
        p.Espaco(totalAlt);
        using (var fundo = new SKPaint { Color = new SKColor(240, 244, 255) })
            p.C.DrawRect(Margem, p.Y, Largura - 2 * Margem, totalAlt, fundo);
        using (var barra = new SKPaint { Color = new SKColor(59, 91, 219) })
            p.C.DrawRect(Margem, p.Y, 3f, totalAlt, barra);
        p.Y += 3f;
        foreach (string ln in linhas)
        {
            p.C.DrawText(ln, Margem + 11f, p.Y + 9.5f, t);
            p.Y += alt;
        }
        p.Y += 6f;
    }

    private static void Imagem(Paginador p, string legenda, string caminhoRel, string baseDir, string repoRoot)
    {
        string norm = caminhoRel.Trim().Replace('/', Path.DirectorySeparatorChar);
        string candidatoBase = Path.GetFullPath(Path.Combine(baseDir, norm));
        string candidatoRepo = Path.GetFullPath(Path.Combine(repoRoot, norm));
        string? arquivo = File.Exists(candidatoBase) ? candidatoBase
            : File.Exists(candidatoRepo) ? candidatoRepo
            : null;
        if (arquivo == null) return;

        using SKImage? img = SKImage.FromEncodedData(arquivo);
        if (img == null || img.Width <= 0 || img.Height <= 0) return;

        float maxW = Largura - 2 * Margem;
        const float maxH = 380f;
        float escala = Math.Min(maxW / img.Width, maxH / img.Height);
        if (escala > 1f) escala = 1f;
        float w = img.Width * escala;
        float h = img.Height * escala;

        List<string> capLinhas = [];
        if (!string.IsNullOrWhiteSpace(legenda))
        {
            using var tCap = Tinta(p.Normal, 8.5f, new SKColor(95, 100, 115));
            capLinhas = Quebrar("Figura: " + Limpo(legenda, p.Normal), tCap, maxW - 16f);
        }
        float capAltura = capLinhas.Count > 0 ? 6f + capLinhas.Count * 12f + 4f : 8f;

        p.Espaco(h + capAltura + 10f);
        p.Y += 4f;
        float x = Margem + (maxW - w) / 2f;
        var dest = new SKRect(x, p.Y, x + w, p.Y + h);

        using (var imgPaint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true })
            p.C.DrawImage(img, dest, imgPaint);

        using (var borda = new SKPaint { Color = new SKColor(190, 196, 214), Style = SKPaintStyle.Stroke, StrokeWidth = 0.7f })
            p.C.DrawRect(dest, borda);

        p.Y += h + 5f;
        if (capLinhas.Count > 0)
        {
            using var t = Tinta(p.Normal, 8.5f, new SKColor(85, 90, 108));
            foreach (string ln in capLinhas)
            {
                float tw = t.MeasureText(ln);
                float cx = Math.Max(Margem, Margem + (maxW - tw) / 2f);
                p.C.DrawText(ln, cx, p.Y + 8.5f, t);
                p.Y += 12f;
            }
        }
        p.Y += 6f;
    }

    private static void Renderizar(Paginador p, string[] md, string baseDir, string repoRoot)
    {
        var tabela = new List<string[]>();
        bool codigo = false;
        var paragrafo = new StringBuilder();

        void FecharParagrafo()
        {
            if (paragrafo.Length == 0) return;
            Paragrafo(p, paragrafo.ToString(), p.Normal, 10);
            p.Y += 4;
            paragrafo.Clear();
        }

        void FecharTabela()
        {
            if (tabela.Count == 0) return;
            Tabela(p, tabela);
            tabela.Clear();
        }

        foreach (string bruta in md)
        {
            string l = bruta.TrimEnd();
            if (l.StartsWith("```", StringComparison.Ordinal))
            {
                FecharParagrafo();
                FecharTabela();
                codigo = !codigo;
                p.Y += 2;
                continue;
            }
            if (codigo)
            {
                BlocoCodigoLinha(p, l.Length == 0 ? " " : l);
                continue;
            }
            Match imgMatch = ImagemLinha().Match(l.Trim());
            if (imgMatch.Success)
            {
                FecharParagrafo();
                FecharTabela();
                Imagem(p, imgMatch.Groups[1].Value, imgMatch.Groups[2].Value, baseDir, repoRoot);
                continue;
            }
            if (l.StartsWith("> ", StringComparison.Ordinal))
            {
                FecharParagrafo();
                FecharTabela();
                BlocoCitacao(p, l[2..]);
                continue;
            }
            if (l.StartsWith('|'))
            {
                FecharParagrafo();
                string[] cel = [.. Regex.Split(l.Trim('|'), @"(?<!\\)\|").Select(x => x.Trim())];
                if (cel.All(x => Regex.IsMatch(x, "^:?-{2,}:?$"))) continue; // a linha dos traços
                tabela.Add(cel);
                continue;
            }
            FecharTabela();
            if (l.Length == 0)
            {
                FecharParagrafo();
                continue;
            }
            Match h = Regex.Match(l, "^(#{1,4}) (.*)$");
            if (h.Success)
            {
                FecharParagrafo();
                int nivel = h.Groups[1].Length;
                float tam = nivel == 1 ? 19 : nivel == 2 ? 14 : 11.5f;
                p.Espaco(nivel == 2 ? 64f : tam * 3.2f);
                p.Y += nivel == 1 ? 4 : 8;
                Paragrafo(p, h.Groups[2].Value, p.Negrito, tam, cor: nivel == 1 ? new SKColor(30, 40, 110) : new SKColor(40, 50, 90));
                if (nivel == 1)
                {
                    using var traco = new SKPaint { Color = new SKColor(190, 200, 228), StrokeWidth = 1f };
                    p.C.DrawLine(Margem, p.Y + 1f, Largura - Margem, p.Y + 1f, traco);
                    p.Y += 5f;
                }
                p.Y += 3;
                continue;
            }
            Match item = Regex.Match(l, @"^(\s*)(-|\d+\.) (.*)$");
            if (item.Success)
            {
                FecharParagrafo();
                float recuo = 16 + item.Groups[1].Length * 4;
                Paragrafo(p, item.Groups[3].Value, p.Normal, 10, recuo, item.Groups[2].Value == "-" ? "•" : item.Groups[2].Value);
                p.Y += 1;
                continue;
            }
            if (paragrafo.Length > 0) paragrafo.Append(' ');
            paragrafo.Append(l.Trim());
        }
        FecharParagrafo();
        FecharTabela();
    }
}
