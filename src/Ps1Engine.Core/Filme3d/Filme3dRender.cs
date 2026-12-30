using System.Numerics;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Core.Filme3d;

/// <summary>O jeito da imagem do vídeo: a do PS1 (320x240, cor de 15 bits), a do PS2 (640x448) ou a do MP4 (o tamanho dado).</summary>
public enum OlharVideo
{
    Ps1,
    Ps2,
    Mp4,
}

/// <summary>
/// O desenho do filme fora do console (item 54d, os modos 2 e 3 da exportação): o personagem com a pose de cada quadro,
/// a câmera do filme, um chão quadriculado de 1 m e o céu em degradê. Não é o mundo do jogo (esse fica no modo 1, em tempo
/// real; a DT-332 trata do vídeo com o mundo): é o ator na sala vazia, para o vídeo STR/MPEG e o MP4 da tomada.
/// <para>
/// O campo de visão vem das engines: no PS1 o <c>ATMO_DEFAULT_H</c> 256 (atmosphere.h) com 240 linhas, 2·atan(120/256)
/// na vertical; no PS2 o <c>create_view_screen</c> do mundo.c (o lado −3..3 com o perto em 1) dá vs[5]·2048 = 2048/3
/// pixels por metro a 1 m, que é a escala que o camera.c usa com a meia altura de 224 pixels: 2·atan(224·3/2048). O
/// desenho tem z-buffer e textura com perspectiva (no PS1 a cor fica em 15 bits, sem o pontilhado).
/// </para>
/// </summary>
public sealed class Filme3dRender
{
    public int Largura { get; }
    public int Altura { get; }
    public OlharVideo Olhar { get; }

    /// <summary>O campo de visão vertical (radianos).</summary>
    public float CampoVertical { get; }

    /// <summary>A proporção da tela em que a imagem é vista (4:3 nos consoles; no MP4, a dos pixels).</summary>
    public float Proporcao { get; }

    private readonly int[] _px;
    private readonly float[] _z;
    private readonly int[]? _tex;
    private readonly int _texLado;
    private readonly Ps2PersonagemDados _p;

    /// <summary>(05/11/2026) O fundo: o céu de antes, uma cor, uma imagem (ARGB já no tamanho da tela) ou o verde de recorte.</summary>
    public string Fundo { get; set; } = "ceu";

    public Vector3 FundoCor { get; set; } = new(0.16f, 0.16f, 0.19f);

    private int[]? _fundoImagem;

    /// <summary>O chão quadriculado (o fundo "verde" nunca desenha o chão).</summary>
    public bool Chao { get; set; } = true;

    /// <summary>A neblina: a cor e a faixa em metros (null = sem neblina).</summary>
    public Vector3? NeblinaCor { get; set; }

    public float NeblinaPerto { get; set; } = 3f;
    public float NeblinaLonge { get; set; } = 14f;

    /// <summary>O verde de recorte (o padrão do chroma key: 0, 177, 64).</summary>
    public static readonly Vector3 VerdeRecorte = new(0f, 177f / 255f, 64f / 255f);

    /// <summary>
    /// O fundo e a atmosfera do filme <paramref name="f"/>. A imagem é procurada a partir de <paramref name="projectDir"/>;
    /// se faltar ou não abrir, fica o céu e o motivo volta (para o aviso).
    /// </summary>
    public string? Ambiente(Filme3dDef f, string? projectDir)
    {
        string? aviso = null;
        Fundo = Filme3dDef.Fundos.Contains(f.Fundo) ? f.Fundo : "ceu";
        FundoCor = Cor(f.FundoCor, FundoCor);
        Chao = f.Chao && Fundo != "verde";
        NeblinaCor = f.Neblina && Fundo != "verde" ? Cor(f.NeblinaCor, new Vector3(0.6f)) : null;
        NeblinaPerto = Math.Max(0f, f.NeblinaPerto);
        NeblinaLonge = Math.Max(NeblinaPerto + 0.1f, f.NeblinaLonge);
        _fundoImagem = null;
        if (Fundo == "imagem")
        {
            string caminho = Path.IsPathRooted(f.FundoImagem) || projectDir == null ? f.FundoImagem : Path.Combine(projectDir, f.FundoImagem);
            _fundoImagem = f.FundoImagem.Length > 0 && File.Exists(caminho) ? Cobrir(caminho, Largura, Altura) : null;
            if (_fundoImagem == null)
            {
                aviso = $"a imagem do fundo \"{f.FundoImagem}\" não foi achada ou não abriu: ficou o céu";
                Fundo = "ceu";
            }
        }
        return aviso;
    }

    private static Vector3 Cor(int[]? c, Vector3 padrao) => c is { Length: 3 } ? new Vector3(c[0], c[1], c[2]) / 255f : padrao;

    /// <summary>A imagem cobrindo a tela inteira (a escala que enche, cortando as bordas que sobram), em ARGB.</summary>
    private static int[]? Cobrir(string caminho, int largura, int altura)
    {
        using var b = SkiaSharp.SKBitmap.Decode(caminho);
        if (b == null || b.Width <= 0 || b.Height <= 0) return null;
        float k = Math.Max((float)largura / b.Width, (float)altura / b.Height);
        int w = (int)MathF.Ceiling(b.Width * k), h = (int)MathF.Ceiling(b.Height * k);
        using var r = b.Resize(new SkiaSharp.SKImageInfo(w, h), SkiaSharp.SKFilterQuality.High);
        if (r == null) return null;
        int ox = (w - largura) / 2, oy = (h - altura) / 2;
        var px = new int[largura * altura];
        for (int y = 0; y < altura; y++)
            for (int x = 0; x < largura; x++)
            {
                SkiaSharp.SKColor c = r.GetPixel(Math.Min(w - 1, x + ox), Math.Min(h - 1, y + oy));
                px[y * largura + x] = unchecked((int)0xFF000000) | (c.Red << 16) | (c.Green << 8) | c.Blue;
            }
        return px;
    }

    public static float CampoPs1 => 2 * MathF.Atan(120f / 256f);

    public static float CampoPs2 => 2 * MathF.Atan(224f * 3f / 2048f);

    public Filme3dRender(Ps2PersonagemDados personagem, OlharVideo olhar, int largura = 0, int altura = 0, float? campoVertical = null)
    {
        _p = personagem;
        Olhar = olhar;
        (Largura, Altura) = olhar switch
        {
            OlharVideo.Ps1 => (320, 240),
            OlharVideo.Ps2 => (640, 448),
            _ => (largura > 0 ? largura : 640, altura > 0 ? altura : 480),
        };
        CampoVertical = campoVertical is > 0.05f and < 3.0f ? campoVertical.Value : olhar == OlharVideo.Ps1 ? CampoPs1 : CampoPs2;
        Proporcao = olhar == OlharVideo.Mp4 ? (float)Largura / Altura : 4f / 3f;
        _px = new int[Largura * Altura];
        _z = new float[Largura * Altura];
        if (personagem.Textura != null && personagem.St != null)
        {
            _tex = personagem.Textura.Argb();
            _texLado = personagem.Textura.Lado;
        }
    }

    /// <summary>A imagem do último quadro (0xAARRGGBB, linha a linha).</summary>
    public int[] Pixels => _px;

    private struct V
    {
        public Vector4 C; // no espaço da câmera (x, y, z, 1)
        public float U, Vt;
        public Vector3 Cor;
    }

    /// <summary>Desenha um quadro: o personagem com as matrizes dos ossos (<paramref name="ossos"/>) e a câmera.</summary>
    public int[] Quadro(Matrix4x4[] ossos, Vector3 camPos, Vector3 camAlvo)
    {
        Vector3 up = Vector3.UnitY;
        Vector3 dir = camAlvo - camPos;
        if (dir.LengthSquared() < 1e-10f) dir = -Vector3.UnitZ;
        if (MathF.Abs(Vector3.Dot(Vector3.Normalize(dir), up)) > 0.999f) up = Vector3.UnitZ;
        Matrix4x4 vista = Matrix4x4.CreateLookAt(camPos, camPos + dir, up);
        // o fundo (05/11/2026): o céu em degradê (o de antes), uma cor, a imagem ou o verde de recorte
        if (Fundo == "imagem" && _fundoImagem != null) Array.Copy(_fundoImagem, _px, _px.Length);
        else if (Fundo is "cor" or "verde")
        {
            Vector3 f = Fundo == "verde" ? VerdeRecorte : FundoCor;
            Array.Fill(_px, Rgb(f.X, f.Y, f.Z));
        }
        else
            for (int y = 0; y < Altura; y++)
            {
                float t = (float)y / Math.Max(1, Altura - 1);
                int c = Rgb(0.42f + 0.33f * t, 0.50f + 0.28f * t, 0.62f + 0.18f * t);
                Array.Fill(_px, c, y * Largura, Largura);
            }
        Array.Fill(_z, float.MaxValue);
        // o chão: quadrados de 1 m num tabuleiro de 12 x 12 m em volta da âncora
        for (int gx = -6; gx < 6 && Chao; gx++)
            for (int gz = -6; gz < 6; gz++)
            {
                float k = ((gx + gz) & 1) == 0 ? 0.46f : 0.38f;
                var cor = new Vector3(k, k * 0.98f, k * 0.92f);
                Vector3 a = new(gx, 0, gz), b = new(gx + 1, 0, gz), c = new(gx + 1, 0, gz + 1), d = new(gx, 0, gz + 1);
                Tri(vista, a, b, c, cor, cor, cor, default, default, default, false);
                Tri(vista, a, c, d, cor, cor, cor, default, default, default, false);
            }
        // o personagem (até 2 ossos por vértice, os pesos em 255 avos, como o personagem.c)
        int n = _p.Pos.Count;
        var pos = new Vector3[n];
        for (int v = 0; v < n; v++)
        {
            Vector3 r = Vector3.Zero;
            for (int i = 0; i < 4; i++)
            {
                if (_p.Pesos[v][i] == 0) continue;
                int o = _p.Ossos[v][i];
                if (o < ossos.Length) r += Vector3.Transform(_p.Pos[v], ossos[o]) * (_p.Pesos[v][i] / 255f);
            }
            pos[v] = r;
        }
        Vector3 luz = Vector3.Normalize(new Vector3(0.35f, 0.8f, 0.5f));
        for (int v = 0; v + 2 < n; v += 3)
        {
            Vector3 nrm = Vector3.Cross(pos[v + 1] - pos[v], pos[v + 2] - pos[v]);
            float l = nrm.LengthSquared() > 1e-14f ? 0.62f + 0.38f * MathF.Abs(Vector3.Dot(Vector3.Normalize(nrm), luz)) : 1f;
            Vector2 s0 = _p.St?[v] ?? default, s1 = _p.St?[v + 1] ?? default, s2 = _p.St?[v + 2] ?? default;
            Tri(vista, pos[v], pos[v + 1], pos[v + 2], _p.Cor[v] * l, _p.Cor[v + 1] * l, _p.Cor[v + 2] * l, s0, s1, s2, _tex != null);
        }
        // a neblina (05/11/2026): o que está longe vai para a cor dela; o fundo fica com 35% (o ambiente continua visível)
        if (NeblinaCor is Vector3 nc)
        {
            float faixa = Math.Max(0.1f, NeblinaLonge - NeblinaPerto);
            for (int i = 0; i < _px.Length; i++)
            {
                float t = _z[i] == float.MaxValue ? 0.35f : Math.Clamp((_z[i] - NeblinaPerto) / faixa, 0f, 1f);
                if (t <= 0) continue;
                int p = _px[i];
                float r = ((p >> 16) & 255) / 255f, g = ((p >> 8) & 255) / 255f, b = (p & 255) / 255f;
                _px[i] = Rgb(r + (nc.X - r) * t, g + (nc.Y - g) * t, b + (nc.Z - b) * t);
            }
        }
        if (Olhar == OlharVideo.Ps1)
            for (int i = 0; i < _px.Length; i++) _px[i] = unchecked((int)0xFF000000) | (_px[i] & 0xF8F8F8); // 5 bits por canal (15 bits)
        return _px;
    }

    private static int Rgb(float r, float g, float b) =>
        unchecked((int)0xFF000000) | ((int)(Math.Clamp(r, 0, 1) * 255) << 16) | ((int)(Math.Clamp(g, 0, 1) * 255) << 8) | (int)(Math.Clamp(b, 0, 1) * 255);

    private const float Perto = 0.05f;

    private void Tri(Matrix4x4 vista, Vector3 a, Vector3 b, Vector3 c, Vector3 ca, Vector3 cb, Vector3 cc, Vector2 ta, Vector2 tb, Vector2 tc, bool textura)
    {
        Span<V> ent = stackalloc V[3];
        ent[0] = new V { C = Vector4.Transform(new Vector4(a, 1), vista), U = ta.X, Vt = ta.Y, Cor = ca };
        ent[1] = new V { C = Vector4.Transform(new Vector4(b, 1), vista), U = tb.X, Vt = tb.Y, Cor = cb };
        ent[2] = new V { C = Vector4.Transform(new Vector4(c, 1), vista), U = tc.X, Vt = tc.Y, Cor = cc };
        // o recorte no plano de perto (a câmera olha para −Z): o triângulo vira até 4 pontos
        Span<V> sai = stackalloc V[4];
        int ns = 0;
        for (int i = 0; i < 3; i++)
        {
            V p = ent[i], q = ent[(i + 1) % 3];
            bool pd = p.C.Z <= -Perto, qd = q.C.Z <= -Perto;
            if (pd) sai[ns++] = p;
            if (pd != qd && ns < 4)
            {
                float t = (-Perto - p.C.Z) / (q.C.Z - p.C.Z);
                sai[ns++] = new V { C = Vector4.Lerp(p.C, q.C, t), U = p.U + (q.U - p.U) * t, Vt = p.Vt + (q.Vt - p.Vt) * t, Cor = Vector3.Lerp(p.Cor, q.Cor, t) };
            }
        }
        for (int k = 1; k + 1 < ns; k++) Raster(sai[0], sai[k], sai[k + 1], textura);
    }

    private void Raster(V a, V b, V c, bool textura)
    {
        float f = 1f / MathF.Tan(CampoVertical / 2);
        (float X, float Y, float W) P(V v)
        {
            float w = -v.C.Z;
            float x = v.C.X * f / Proporcao / w, y = v.C.Y * f / w;
            return ((x * 0.5f + 0.5f) * Largura, (0.5f - y * 0.5f) * Altura, 1f / w);
        }
        var (x0, y0, w0) = P(a);
        var (x1, y1, w1) = P(b);
        var (x2, y2, w2) = P(c);
        float area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
        if (MathF.Abs(area) < 1e-6f) return;
        int minX = Math.Max(0, (int)MathF.Floor(MathF.Min(x0, MathF.Min(x1, x2)))), maxX = Math.Min(Largura - 1, (int)MathF.Ceiling(MathF.Max(x0, MathF.Max(x1, x2))));
        int minY = Math.Max(0, (int)MathF.Floor(MathF.Min(y0, MathF.Min(y1, y2)))), maxY = Math.Min(Altura - 1, (int)MathF.Ceiling(MathF.Max(y0, MathF.Max(y1, y2))));
        for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float e0 = ((x1 - px) * (y2 - py) - (x2 - px) * (y1 - py)) / area;
                float e1 = ((x2 - px) * (y0 - py) - (x0 - px) * (y2 - py)) / area;
                float e2 = 1 - e0 - e1;
                if (e0 < 0 || e1 < 0 || e2 < 0) continue;
                float w = e0 * w0 + e1 * w1 + e2 * w2; // 1/z: varia em linha reta na tela
                float z = 1f / w;
                int i = y * Largura + x;
                if (z >= _z[i]) continue;
                _z[i] = z;
                float k0 = e0 * w0 * z, k1 = e1 * w1 * z, k2 = e2 * w2 * z; // os pesos com a perspectiva
                Vector3 cor = a.Cor * k0 + b.Cor * k1 + c.Cor * k2;
                if (textura && _tex != null)
                {
                    float u = a.U * k0 + b.U * k1 + c.U * k2, v = a.Vt * k0 + b.Vt * k1 + c.Vt * k2;
                    int tx = Math.Clamp((int)(u * _texLado), 0, _texLado - 1), ty = Math.Clamp((int)(v * _texLado), 0, _texLado - 1);
                    int t = _tex[ty * _texLado + tx];
                    // como o GS modula: a cor do vértice 1,0 (0x80) deixa a textura como está
                    cor = new Vector3(((t >> 16) & 255) / 255f * cor.X, ((t >> 8) & 255) / 255f * cor.Y, (t & 255) / 255f * cor.Z);
                }
                _px[i] = Rgb(cor.X, cor.Y, cor.Z);
            }
    }
}
