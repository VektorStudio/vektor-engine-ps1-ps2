using System.Text.Json;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Core.Sprites;

/// <summary>Um quadro dentro do atlas: o retângulo em texels.</summary>
public sealed record SpriteQuadro(int X, int Y, int Largura, int Altura);

/// <summary>
/// O <c>sprite.json</c> ao lado dos quadros (opcional): a altura no mundo em metros, a velocidade da animação (quadros por
/// segundo; 0 = parado) e o modo ("cilindrico": gira só em volta do eixo Y; "esferico": de frente para a tela). Com
/// <see cref="Direcoes"/> 8 (ou 2), os quadros são os de cada direção um depois do outro (DT-340) e o jogo escolhe a
/// direção pelo ângulo entre a câmera e a frente do sprite.
/// </summary>
public sealed class SpriteInfo
{
    public float Altura { get; set; } = 1.0f;
    public int Fps { get; set; } = 8;
    public string Modo { get; set; } = "cilindrico";

    /// <summary>1 = um desenho só; 8 = d0 (de frente) a d7, de 45 em 45 graus; 2 = direita e esquerda (DT-340).</summary>
    public int Direcoes { get; set; } = 1;

    public const string Arquivo = "sprite.json";

    private static readonly JsonSerializerOptions Opcoes = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    /// <summary>O sprite.json da pasta (sem ele, os padrões); os valores fora da faixa voltam para o padrão, com o aviso.</summary>
    public static SpriteInfo Ler(string pasta, List<string> problemas)
    {
        string arq = Path.Combine(pasta, Arquivo);
        SpriteInfo i = new();
        if (File.Exists(arq))
        {
            try
            {
                i = JsonSerializer.Deserialize<SpriteInfo>(File.ReadAllText(arq), Opcoes) ?? new SpriteInfo();
            }
            catch (JsonException e)
            {
                problemas.Add($"'{Path.GetFileName(pasta)}': o {Arquivo} não abre ({e.Message}); ficam os padrões.");
                i = new SpriteInfo();
            }
        }
        if (!(i.Altura > 0 && i.Altura <= 100))
        {
            problemas.Add($"'{Path.GetFileName(pasta)}': a altura {i.Altura} m não vale (de 0 a 100); fica 1 m.");
            i.Altura = 1.0f;
        }
        if (i.Fps is < 0 or > 60)
        {
            problemas.Add($"'{Path.GetFileName(pasta)}': {i.Fps} quadros por segundo não vale (de 0 a 60); fica 8.");
            i.Fps = 8;
        }
        i.Modo = (i.Modo ?? "").Trim().ToLowerInvariant();
        if (i.Modo is not ("cilindrico" or "esferico"))
        {
            problemas.Add($"'{Path.GetFileName(pasta)}': o modo \"{i.Modo}\" não existe (cilindrico ou esferico); fica cilindrico.");
            i.Modo = "cilindrico";
        }
        if (i.Direcoes is not (1 or 2 or 8))
        {
            problemas.Add($"'{Path.GetFileName(pasta)}': {i.Direcoes} direções não vale (1, 2 ou 8); fica 1.");
            i.Direcoes = 1;
        }
        return i;
    }

    public void Gravar(string pasta) => File.WriteAllText(Path.Combine(pasta, Arquivo), JsonSerializer.Serialize(this, Opcoes));
}

/// <summary>
/// O atlas dos sprites 2D (item 45a, o mesmo para o PS1 e o PS2): os quadros de uma animação (os PNG de uma pasta, em ordem
/// de nome) postos numa textura quadrada de lado potência de 2, de <see cref="LadoMin"/> a <see cref="LadoMax"/>, em
/// prateleiras (o mais alto primeiro), com 1 texel transparente entre os quadros (o pixel do vizinho não vaza na borda).
/// O alfa abaixo de 128 vira transparente (o PS1 só tem o transparente da cor 0x0000 e o PS2 corta pelo teste de alfa).
/// </summary>
public sealed class SpriteAtlas
{
    public const int LadoMin = 16, LadoMax = 256;

    public int Lado { get; }
    /// <summary>Lado × Lado, linha a linha de cima para baixo; o transparente tem A = 0.</summary>
    public RgbaColor[] Pixels { get; }
    public IReadOnlyList<SpriteQuadro> Quadros { get; }

    private SpriteAtlas(int lado, RgbaColor[] px, List<SpriteQuadro> quadros)
    {
        Lado = lado;
        Pixels = px;
        Quadros = quadros;
    }

    /// <summary>Monta o atlas; <see cref="InvalidDataException"/> se um quadro passa de 256 ou se não cabem em 256x256.</summary>
    public static SpriteAtlas Montar(IReadOnlyList<(int W, int H, RgbaColor[] Px)> quadros)
    {
        if (quadros.Count == 0) throw new InvalidDataException("nenhum quadro");
        foreach (var (w, h, px) in quadros)
        {
            if (w <= 0 || h <= 0 || w > LadoMax || h > LadoMax) throw new InvalidDataException($"um quadro de {w}x{h} (o máximo é {LadoMax}x{LadoMax})");
            if (px.Length != w * h) throw new InvalidDataException("os pixels não batem com o tamanho do quadro");
        }
        var ordem = Enumerable.Range(0, quadros.Count).OrderByDescending(i => quadros[i].H).ThenBy(i => i).ToArray();
        for (int lado = LadoMin; lado <= LadoMax; lado *= 2)
        {
            var pos = new SpriteQuadro[quadros.Count];
            int x = 0, y = 0, prateleira = 0;
            bool coube = true;
            foreach (int i in ordem)
            {
                var (w, h, _) = quadros[i];
                if (x + w > lado)
                {
                    x = 0;
                    y += prateleira + 1;
                    prateleira = 0;
                }
                if (x + w > lado || y + h > lado)
                {
                    coube = false;
                    break;
                }
                pos[i] = new SpriteQuadro(x, y, w, h);
                x += w + 1;
                prateleira = Math.Max(prateleira, h);
            }
            if (!coube) continue;
            var px = new RgbaColor[lado * lado];
            for (int k = 0; k < px.Length; k++) px[k] = new RgbaColor(0, 0, 0, 0);
            for (int i = 0; i < quadros.Count; i++)
            {
                var (w, h, fonte) = quadros[i];
                for (int yy = 0; yy < h; yy++)
                {
                    for (int xx = 0; xx < w; xx++)
                    {
                        RgbaColor c = fonte[yy * w + xx];
                        px[(pos[i].Y + yy) * lado + pos[i].X + xx] = c.A < 128 ? new RgbaColor(0, 0, 0, 0) : new RgbaColor(c.R, c.G, c.B, 255);
                    }
                }
            }
            return new SpriteAtlas(lado, px, [.. pos]);
        }
        throw new InvalidDataException($"os {quadros.Count} quadros não cabem num atlas de {LadoMax}x{LadoMax}: use quadros menores ou menos quadros");
    }

    /// <summary>Os PNG da pasta (em ordem de nome) como quadros. Lança <see cref="InvalidDataException"/> se um não abre.</summary>
    public static SpriteAtlas DaPasta(string pasta)
    {
        var lista = new List<(int, int, RgbaColor[])>();
        foreach (string arq in Directory.GetFiles(pasta, "*.png").Order(StringComparer.Ordinal))
        {
            using SkiaSharp.SKBitmap? bmp = SkiaSharp.SKBitmap.Decode(arq) ?? throw new InvalidDataException($"{Path.GetFileName(arq)} não abre");
            lista.Add((bmp.Width, bmp.Height, [.. bmp.Pixels.Select(c => new RgbaColor(c.Red, c.Green, c.Blue, c.Alpha))]));
        }
        return Montar(lista);
    }

    /// <summary>
    /// Os índices (1 por texel) e a paleta: a cor 0 é a transparente; as opacas ficam nas cores 1 a <paramref name="cores"/>-1
    /// (exatas quando cabem; senão, pelas k-médias no CIELAB, sem pontilhado: o recorte do sprite fica limpo).
    /// </summary>
    public (byte[] Indices, RgbaColor[] Paleta) Indexar(int cores = 256)
    {
        var opacas = Pixels.Where(p => p.A != 0).ToArray();
        var unicas = opacas.Select(p => (p.R, p.G, p.B)).Distinct().ToList();
        RgbaColor[] pal = unicas.Count <= cores - 1
            ? [.. unicas.Select(u => new RgbaColor(u.R, u.G, u.B, 255))]
            : Ps2Paleta.PaletaLab(Pixels, cores - 1);
        RgbaColor[] mapeados = unicas.Count <= cores - 1 ? Pixels : Ps2Paleta.Aplicar(Pixels, Lado, Lado, pal, floyd: false);
        var indiceDe = new Dictionary<(byte, byte, byte), int>();
        for (int i = 0; i < pal.Length; i++) indiceDe.TryAdd((pal[i].R, pal[i].G, pal[i].B), i + 1);
        var idx = new byte[Pixels.Length];
        for (int i = 0; i < idx.Length; i++)
        {
            if (Pixels[i].A == 0) continue;
            RgbaColor c = mapeados[i];
            idx[i] = (byte)indiceDe[(c.R, c.G, c.B)];
        }
        return (idx, [new RgbaColor(0, 0, 0, 0), .. pal]);
    }
}
