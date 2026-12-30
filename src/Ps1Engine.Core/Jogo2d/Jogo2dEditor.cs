using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Sprites;
using SkiaSharp;

namespace Ps1Engine.Core.Jogo2d;

/// <summary>
/// A regra do editor de mapa do Studio (item 51d/51e, a mesma tela para o PS1 e o PS2): pintar e apagar blocos numa
/// camada, encher uma área, pôr e tirar objetos, e desfazer. A janela só chama isto e grava o mapa.
/// </summary>
public sealed class Mapa2dEditor
{
    private readonly Stack<string> _desfazer = new();

    public Mapa2d Mapa { get; private set; }

    public Mapa2dEditor(Mapa2d mapa) => Mapa = mapa;

    /// <summary>Quantos passos dá para desfazer.</summary>
    public int Passos => _desfazer.Count;

    private void Guardar()
    {
        _desfazer.Push(System.Text.Json.JsonSerializer.Serialize(Mapa, Jogo2dJson.Opcoes));
        while (_desfazer.Count > 100)
        {
            var l = _desfazer.ToList();
            l.RemoveAt(l.Count - 1);
            _desfazer.Clear();
            for (int i = l.Count - 1; i >= 0; i--) _desfazer.Push(l[i]);
        }
    }

    /// <summary>Volta o mapa para antes da última mudança. false = não há o que desfazer.</summary>
    public bool Desfazer()
    {
        if (_desfazer.Count == 0) return false;
        Mapa = System.Text.Json.JsonSerializer.Deserialize<Mapa2d>(_desfazer.Pop(), Jogo2dJson.Opcoes)!;
        return true;
    }

    /// <summary>O bloco (tx, ty) da camada vira "bloco" (0 apaga). false = fora do mapa ou já era esse.</summary>
    public bool Pintar(int camada, int tx, int ty, int bloco)
    {
        if (camada < 0 || camada >= Mapa.Camadas.Count || tx < 0 || ty < 0 || tx >= Mapa.Largura || ty >= Mapa.Altura) return false;
        int i = ty * Mapa.Largura + tx;
        if (Mapa.Camadas[camada].Dados[i] == bloco) return false;
        Guardar();
        Mapa.Camadas[camada].Dados[i] = bloco;
        return true;
    }

    /// <summary>Enche o retângulo (os dois cantos inclusive) com o bloco. Devolve quantos mudaram.</summary>
    public int Encher(int camada, int x0, int y0, int x1, int y1, int bloco)
    {
        if (camada < 0 || camada >= Mapa.Camadas.Count) return 0;
        (x0, x1) = (Math.Max(0, Math.Min(x0, x1)), Math.Min(Mapa.Largura - 1, Math.Max(x0, x1)));
        (y0, y1) = (Math.Max(0, Math.Min(y0, y1)), Math.Min(Mapa.Altura - 1, Math.Max(y0, y1)));
        Guardar();
        int n = 0;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
                if (Mapa.Camadas[camada].Dados[y * Mapa.Largura + x] != bloco)
                {
                    Mapa.Camadas[camada].Dados[y * Mapa.Largura + x] = bloco;
                    n++;
                }
        if (n == 0) _desfazer.Pop();
        return n;
    }

    /// <summary>Põe um objeto com o pé em (x, y) pixels. O jogador e o rival são únicos: o que existia muda de lugar.</summary>
    public Objeto2d PorObjeto(string tipo, string sprite, int x, int y)
    {
        Guardar();
        if (tipo is "jogador" or "rival" && Mapa.Objetos.FirstOrDefault(o => o.Tipo == tipo) is { } existente)
        {
            existente.X = x;
            existente.Y = y;
            existente.Sprite = sprite;
            return existente;
        }
        var novo = new Objeto2d { Tipo = tipo, Sprite = sprite, X = x, Y = y };
        Mapa.Objetos.Add(novo);
        return novo;
    }

    /// <summary>Tira o objeto mais perto de (x, y) a até "raio" pixels. false = nenhum ali.</summary>
    public bool TirarObjeto(int x, int y, int raio = 16)
    {
        Objeto2d? o = Mapa.Objetos.Where(o => Math.Abs(o.X - x) <= raio && Math.Abs(o.Y - y) <= raio * 2)
            .OrderBy(o => (o.X - x) * (o.X - x) + (o.Y - y) * (o.Y - y)).FirstOrDefault();
        if (o == null) return false;
        Guardar();
        Mapa.Objetos.Remove(o);
        return true;
    }

    /// <summary>Muda o tamanho (desfazível).</summary>
    public void MudarTamanho(int largura, int altura)
    {
        Guardar();
        Mapa.MudarTamanho(Math.Clamp(largura, 1, 1024), Math.Clamp(altura, 1, 256));
    }

    /// <summary>Um mapa novo do gênero, com as camadas de começo (o fundo e o chão) e o jogador.</summary>
    public static Mapa2d Novo(string nome, string genero, string blocos, int largura = 40, int altura = 15)
    {
        var m = new Mapa2d { Nome = nome, Genero = genero, Blocos = blocos, Largura = largura, Altura = altura, Rolagem = genero == "navinha" ? 16 : 0 };
        m.NovaCamada("fundo", genero == "cima" ? 100 : 50, false);
        Camada2d chao = m.NovaCamada(genero == "cima" ? "paredes" : "chao", 100, true);
        if (genero is "plataforma" or "luta")
            for (int x = 0; x < largura; x++) chao.Dados[(altura - 1) * largura + x] = 1;
        return m;
    }
}

/// <summary>
/// A prévia do jogo 2D no Studio (e no <c>ps1cli jogo2d previa</c>): o mapa inteiro em uma imagem, com as camadas, os
/// objetos (o 1º quadro do sprite, pela âncora) e, se pedido, a grade e as caixas de colisão. Os blocos e os sprites são
/// os PNG do projeto, sem a conversão do console (a prévia mostra o que foi desenhado).
/// </summary>
public static class Jogo2dPrevia
{
    public static SKBitmap Mapa(string projectDir, Mapa2d m, int camadaDestacada = -1, bool grade = false)
    {
        int b = m.Bloco, w = m.Largura * b, h = m.Altura * b;
        var bmp = new SKBitmap(Math.Max(1, w), Math.Max(1, h), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var c = new SKCanvas(bmp);
        c.Clear(new SKColor((byte)m.Fundo[0], (byte)m.Fundo[1], (byte)m.Fundo[2]));
        using SKBitmap? ts = SKBitmap.Decode(Path.Combine(projectDir, "assets", "blocos", m.Blocos + ".png"));
        int colunas = ts == null ? 1 : Math.Max(1, ts.Width / b);
        for (int k = 0; k < m.Camadas.Count; k++)
        {
            Camada2d cam = m.Camadas[k];
            using var tinta = new SKPaint { Color = SKColors.White.WithAlpha((byte)(camadaDestacada < 0 || camadaDestacada == k ? 255 : 110)) };
            for (int ty = 0; ty < m.Altura; ty++)
                for (int tx = 0; tx < m.Largura; tx++)
                {
                    int id = ty * m.Largura + tx < cam.Dados.Count ? cam.Dados[ty * m.Largura + tx] : 0;
                    if (id == 0 || ts == null) continue;
                    id--;
                    var de = SKRect.Create(id % colunas * b, id / colunas * b, b, b);
                    c.DrawBitmap(ts, de, SKRect.Create(tx * b, ty * b, b, b), tinta);
                }
        }
        foreach (Objeto2d o in m.Objetos)
        {
            string pasta = Path.Combine(projectDir, "assets", "sprites", o.Sprite);
            string? q0 = Directory.Exists(pasta) ? Directory.GetFiles(pasta, "*.png").Order(StringComparer.Ordinal).FirstOrDefault() : null;
            using SKBitmap? spr = q0 != null ? SKBitmap.Decode(q0) : null;
            if (spr != null)
            {
                Sprite2dInfo si = Sprite2dInfo.Ler(pasta);
                int ax = si.Ancora is { Length: 2 } a ? a[0] : spr.Width / 2, ay = si.Ancora is { Length: 2 } a2 ? a2[1] : spr.Height;
                c.DrawBitmap(spr, o.X - ax, o.Y - ay);
            }
            using var marca = new SKPaint { Color = o.Tipo switch { "jogador" => SKColors.Lime, "rival" => SKColors.Orange, "saida" => SKColors.Gold, "item" => SKColors.Cyan, _ => SKColors.Red }, Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
            c.DrawCircle(o.X, o.Y, 3, marca);
        }
        if (grade)
        {
            using var g = new SKPaint { Color = new SKColor(255, 255, 255, 40), StrokeWidth = 1 };
            for (int x = 0; x <= w; x += b) c.DrawLine(x, 0, x, h, g);
            for (int y = 0; y <= h; y += b) c.DrawLine(0, y, w, y, g);
        }
        return bmp;
    }

    /// <summary>Um quadro do sprite ampliado, com as caixas dele (corpo em verde, golpe em vermelho) e a âncora.</summary>
    public static SKBitmap Quadro(string pastaSprite, int quadro, int escala = 4)
    {
        string[] pngs = [.. Directory.GetFiles(pastaSprite, "*.png").Order(StringComparer.Ordinal)];
        if (pngs.Length == 0) return new SKBitmap(1, 1);
        quadro = Math.Clamp(quadro, 0, pngs.Length - 1);
        using SKBitmap q = SKBitmap.Decode(pngs[quadro]) ?? new SKBitmap(1, 1);
        Sprite2dInfo si = Sprite2dInfo.Ler(pastaSprite);
        int ax = si.Ancora is { Length: 2 } a ? a[0] : q.Width / 2, ay = si.Ancora is { Length: 2 } a2 ? a2[1] : q.Height;
        var bmp = new SKBitmap(q.Width * escala, q.Height * escala, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var c = new SKCanvas(bmp);
        c.Clear(new SKColor(40, 40, 52));
        using (var semFiltro = new SKPaint { FilterQuality = SKFilterQuality.None })
            c.DrawBitmap(q, SKRect.Create(0, 0, q.Width * escala, q.Height * escala), semFiltro);
        foreach (Caixa2d cx in si.Caixas.Where(cx => cx.Quadro == quadro))
        {
            using var p = new SKPaint { Color = cx.Tipo == "golpe" ? SKColors.Red : SKColors.Lime, Style = SKPaintStyle.Stroke, StrokeWidth = 2 };
            c.DrawRect(SKRect.Create((ax + cx.X) * escala, (ay + cx.Y) * escala, cx.W * escala, cx.H * escala), p);
        }
        using var pe = new SKPaint { Color = SKColors.Yellow };
        c.DrawCircle(ax * escala, ay * escala, 3, pe);
        return bmp;
    }

    /// <summary>O tileset do mapa ampliado com a grade e os números dos blocos (para escolher o bloco que pinta).</summary>
    public static (SKBitmap? Imagem, int Colunas, int Linhas) Tileset(string projectDir, string blocos, int bloco)
    {
        SKBitmap? ts = SKBitmap.Decode(Path.Combine(projectDir, "assets", "blocos", blocos + ".png"));
        if (ts == null) return (null, 0, 0);
        return (ts, Math.Max(1, ts.Width / bloco), Math.Max(1, ts.Height / bloco));
    }

    /// <summary>Converte uma imagem RGBA do Core para SKBitmap (os pixels do atlas, para a prévia do que vai ao console).</summary>
    public static SKBitmap DeRgba(int w, int h, RgbaColor[] px)
    {
        var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        bmp.Pixels = [.. px.Select(p => new SKColor(p.R, p.G, p.B, p.A))];
        return bmp;
    }

    /// <summary>O atlas montado de um sprite (o mesmo que vai para o console), para conferir se cabe.</summary>
    public static SpriteAtlas? Atlas(string pastaSprite)
    {
        try
        {
            return SpriteAtlas.DaPasta(pastaSprite);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}
