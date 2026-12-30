using System.Globalization;
using System.Numerics;
using System.Text;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// O ícone 3D do save no navegador do cartão de memória da BIOS do PS2 (7.8 do documento mestre): o arquivo
/// <c>JOGO.ICN</c> e o título do <c>icon.sys</c>, que a engine grava na pasta do save (<c>cartao.c</c>). O formato do
/// <c>.icn</c> foi lido do exportador de ícones da Sony da pasta 3 do usuário (só como referência; o código é próprio):
/// <list type="bullet">
/// <item>cabeçalho de 20 bytes: 0x00010000, o número de formas (1), os atributos (1 = Gouraud, 2 = suavizado,
/// 4 = textura, 8 = textura comprimida), 1.0f (o recorte das faces de trás) e o número de vértices (3 por triângulo);</item>
/// <item>por vértice: a posição em cada forma (x, y, z em ponto fixo 6:10, int16, e o w em 0), a normal (4:12, w em 0),
/// o S,T (4:12) e a cor (R, G, B, A em bytes, de 0 a 128);</item>
/// <item>a animação: um cabeçalho de 20 bytes (1, o tamanho em quadros, a velocidade, o deslocamento e o número de
/// blocos) e, por forma, um bloco com o número dela, o número de chaves e as chaves (quadro, peso);</item>
/// <item>a textura de 128x128 em 16 bits sem compressão (ABGR1555: o bit 15 ligado, B &lt;&lt; 10 | G &lt;&lt; 5 | R).</item>
/// </list>
/// Os detalhes (o w em 0, a cor até 128 com o alfa 128, o bit 15 da textura, o tamanho 99 da animação com a chave no
/// quadro 0 e ~16 unidades de altura) seguem um ícone de verdade da Sony (o <c>Sys_net.ico</c> do SDK da pasta 1, do
/// mesmo tamanho que o nosso cubo: 33.688 bytes), conferido com o formato descrito no psdevwiki (docs/ps2/PSDEVWIKI_NOTAS.md).
/// O espaço do ícone tem o Y para baixo: o personagem é medido, centrado e posto de pé (os pés em 0, a cabeça em -16).
/// Sem personagem, o ícone é um cubo colorido.
/// <para>O ícone animado (DT-108): várias formas (as posições de cada vértice em cada forma) e, por forma, as chaves do
/// peso dela no tempo. O arranjo dos bytes do bloco de cada forma (o número da forma, o número de chaves e as chaves, 8 + 8
/// por chave) é o que as fontes abertas leem e o que o ícone da Sony tem (docs/ps2/ICONE_ANIMADO.md); o significado (o
/// peso de cada forma interpolado entre as chaves, o tempo em quadros de 60 por segundo vezes a velocidade, voltando ao
/// início no fim) segue o leitor do Open PS2 Loader e foi conferido no navegador da BIOS pelo gate ps2.</para>
/// </summary>
public static class Ps2Icone
{
    public const int Textura = 128;
    public const int MaxVerts = 1800; // o exportador da Sony aceita até 600 triângulos
    /// <summary>O máximo de vértices do ícone animado (2 formas): o arquivo fica do tamanho do maior ícone de 1 forma
    /// (1800 x 24 bytes = 1350 x 32 bytes). Acima disso o ícone fica parado.</summary>
    public const int MaxVertsAnimado = MaxVerts * 24 / 32;
    public const int Atributos = 1 | 2 | 4;
    /// <summary>A altura do ícone em unidades (o ícone da Sony vai de y = 0 a -16).</summary>
    public const float Altura = 16f;

    /// <summary>O modelo do ícone: triângulos soltos no espaço do jogo (Y para cima), a cor (0..1), o S,T (0..1) e a
    /// textura (RGB de Textura x Textura, linha a linha de cima para baixo).</summary>
    /// <param name="Formas">As formas da animação (cada uma com uma posição por vértice; nulo = só <paramref name="Pos"/>).</param>
    /// <param name="Quadros">O tamanho da animação em quadros (60 por segundo); 99 = o do ícone da Sony.</param>
    /// <param name="Chaves">As chaves de cada forma (quadro, peso); nulo = a 1ª forma com peso 1 no quadro 0.</param>
    public sealed record Modelo(List<Vector3> Pos, List<Vector3> Cor, List<Vector2> St, uint[] Rgb, List<List<Vector3>>? Formas = null,
        int Quadros = 99, List<(float Quadro, float Peso)[]>? Chaves = null);

    /// <summary>
    /// As chaves de uma troca de formas em laço: a forma <i>i</i> chega ao peso 1 no seu trecho e volta a 0 no trecho
    /// seguinte (a última volta para a 1ª), em <paramref name="quadros"/> quadros de 60 por segundo.
    /// </summary>
    public static List<(float Quadro, float Peso)[]> ChavesEmLaco(int formas, int quadros)
    {
        var r = new List<(float, float)[]>();
        float trecho = (float)quadros / formas;
        for (int f = 0; f < formas; f++)
        {
            var k = new List<(float, float)>();
            for (int j = 0; j <= formas; j++) k.Add((j * trecho, j % formas == f ? 1f : 0f));
            r.Add([.. k]);
        }
        return r;
    }

    /// <summary>O cubo padrão (um lado de cada cor, como o cubo da cena da engine), com a textura branca.</summary>
    public static Modelo Cubo()
    {
        var pos = new List<Vector3>();
        var cor = new List<Vector3>();
        var st = new List<Vector2>();
        Vector3[] cores = [new(0.9f, 0.2f, 0.2f), new(0.2f, 0.8f, 0.3f), new(0.2f, 0.4f, 0.9f), new(0.9f, 0.8f, 0.2f), new(0.8f, 0.3f, 0.8f), new(0.3f, 0.8f, 0.8f)];
        Vector3[][] faces =
        [
            [new(-1, 0, 1), new(1, 0, 1), new(1, 2, 1), new(-1, 2, 1)], [new(1, 0, -1), new(-1, 0, -1), new(-1, 2, -1), new(1, 2, -1)],
            [new(-1, 0, -1), new(-1, 0, 1), new(-1, 2, 1), new(-1, 2, -1)], [new(1, 0, 1), new(1, 0, -1), new(1, 2, -1), new(1, 2, 1)],
            [new(-1, 2, 1), new(1, 2, 1), new(1, 2, -1), new(-1, 2, -1)], [new(-1, 0, -1), new(1, 0, -1), new(1, 0, 1), new(-1, 0, 1)],
        ];
        Vector2[] uv = [new(0, 1), new(1, 1), new(1, 0), new(0, 0)];
        for (int f = 0; f < 6; f++)
            foreach (int k in new[] { 0, 1, 2, 0, 2, 3 })
            {
                pos.Add(faces[f][k]);
                cor.Add(cores[f]);
                st.Add(uv[k]);
            }
        return new Modelo(pos, cor, st, Enumerable.Repeat(0xFFFFFFu, Textura * Textura).ToArray());
    }

    /// <summary>
    /// O personagem do projeto na pose do 1º quadro do clipe parado. Acima de <see cref="MaxVerts"/> vértices, uma cópia
    /// reduzida só para o ícone (DT-128, <see cref="Ps2IconeReducao"/>); null se nem a redução couber.
    /// </summary>
    public static Modelo? DoPersonagem(Ps2PersonagemDados d, List<string> problemas)
    {
        if (d.Pos.Count > MaxVerts)
        {
            Ps2PersonagemDados? r = Ps2IconeReducao.Reduzir(d, MaxVerts / 3);
            if (r == null || r.Pos.Count < 3)
            {
                problemas.Add($"O personagem tem {d.Pos.Count / 3} triângulos: o ícone do cartão aceita até {MaxVerts / 3} e a malha não deu para reduzir; o ícone fica sendo o cubo.");
                return null;
            }
            problemas.Add($"O personagem tem {d.Pos.Count / 3} triângulos: o ícone do cartão usa uma cópia reduzida a {r.Pos.Count / 3} (o personagem do jogo não muda).");
            d = r;
        }
        int c = Math.Max(0, Ps2Personagem.Escolher(d.Clipes.Select(x => x.Nome).ToList(), "parado"));
        var pos = new List<Vector3>();
        for (int v = 0; v < d.Pos.Count; v++) pos.Add(Ps2Personagem.PosicaoNoJogo(d, c, 0, v));
        var st = d.St ?? Enumerable.Repeat(Vector2.Zero, d.Pos.Count).ToList();
        var rgb = new uint[Textura * Textura];
        if (d.Textura is { } t)
        {
            for (int y = 0; y < Textura; y++)
                for (int x = 0; x < Textura; x++)
                {
                    int i = t.Indice(x * t.Lado / Textura, y * t.Lado / Textura);
                    uint k = t.Bits == 4 ? t.Clut[i] : t.Clut[Ps2Projeto.PosicaoClut(i)];
                    rgb[y * Textura + x] = k & 0xFFFFFF;
                }
        }
        else Array.Fill(rgb, 0xFFFFFFu);
        return new Modelo(pos, d.Cor, st, rgb);
    }

    /// <summary>
    /// O personagem animado no ícone (DT-108): 2 formas do clipe parado (o 1º quadro e o do meio; sem diferença entre
    /// elas, o andar), trocando em laço no tempo do clipe. Com mais de <see cref="MaxVertsAnimado"/> vértices, a cópia do
    /// ícone é reduzida até lá (DT-128) para continuar animando; sem clipe que mexa, o ícone fica com uma forma só (até
    /// <see cref="MaxVerts"/> vértices).
    /// </summary>
    public static Modelo? DoPersonagemAnimado(Ps2PersonagemDados d, List<string> problemas)
    {
        if (d.Pos.Count > MaxVertsAnimado && Ps2IconeReducao.Reduzir(d, MaxVertsAnimado / 3) is { Pos.Count: >= 3 } r
            && DoPersonagem(r, []) is { } pequeno && Animar(r, pequeno) is { } anim)
        {
            problemas.Add($"O personagem tem {d.Pos.Count / 3} triângulos: o ícone animado do cartão usa uma cópia reduzida a {r.Pos.Count / 3} (o personagem do jogo não muda).");
            return anim;
        }
        Modelo? m = DoPersonagem(d, problemas);
        return m == null || m.Pos.Count > MaxVertsAnimado ? m : Animar(d, m) ?? m;
    }

    /// <summary>As 2 formas do ícone animado a partir de <paramref name="d"/> (a malha do modelo <paramref name="m"/>);
    /// null se nenhum clipe mexe o bastante.</summary>
    private static Modelo? Animar(Ps2PersonagemDados d, Modelo m)
    {
        var nomes = d.Clipes.Select(x => x.Nome).ToList();
        foreach (string papel in new[] { "parado", "andar" })
        {
            int c = Ps2Personagem.Escolher(nomes, papel);
            if (c < 0 || d.Clipes[c].Quadros.Count < 3) continue;
            int meio = d.Clipes[c].Quadros.Count / 2;
            var outra = new List<Vector3>();
            for (int v = 0; v < d.Pos.Count; v++) outra.Add(Ps2Personagem.PosicaoNoJogo(d, c, meio, v));
            // a diferença tem de aparecer no ícone (1% da altura do personagem)
            float altura = m.Pos.Max(p => p.Y) - m.Pos.Min(p => p.Y);
            if (outra.Zip(m.Pos).Max(x => Vector3.Distance(x.First, x.Second)) < 0.01f * Math.Max(altura, 1e-3f)) continue;
            // o clipe tem 30 quadros por segundo; o ícone conta 60
            int quadros = Math.Max(2, d.Clipes[c].Quadros.Count * 60 / Ps2Personagem.Fps);
            return m with { Formas = [m.Pos, outra], Quadros = quadros, Chaves = ChavesEmLaco(2, quadros) };
        }
        return null;
    }

    /// <summary>
    /// O modelo do ícone de apagar (item 40d), que o navegador da BIOS mostra enquanto apaga o save: o mesmo modelo, em
    /// cinza e mais escuro (o item "triste"). Vai no APAGAR.ICN, no mesmo formato do JOGO.ICN.
    /// </summary>
    public static Modelo Triste(Modelo m)
    {
        static float Cinza(Vector3 c) => (0.299f * c.X + 0.587f * c.Y + 0.114f * c.Z) * 0.6f;
        var cor = m.Cor.Select(c => new Vector3(Cinza(c))).ToList();
        var rgb = m.Rgb.Select(k =>
        {
            float r = k & 0xFF, g = (k >> 8) & 0xFF, b = (k >> 16) & 0xFF;
            uint v = (uint)Math.Clamp(MathF.Round((0.299f * r + 0.587f * g + 0.114f * b) * 0.6f), 0, 255);
            return v | (v << 8) | (v << 16);
        }).ToArray();
        return m with { Cor = cor, Rgb = rgb };
    }

    /// <summary>Os bytes do JOGO.ICN (uma forma ou várias, com as chaves de cada uma).</summary>
    public static byte[] Icn(Modelo m)
    {
        int nv = m.Pos.Count / 3 * 3;
        List<List<Vector3>> formas = m.Formas ?? [m.Pos];
        if (formas.Count == 0 || formas.Any(f => f.Count < nv)) throw new ArgumentException("toda forma do ícone precisa de uma posição por vértice");
        List<(float Quadro, float Peso)[]> chaves = m.Chaves ?? [.. formas.Select((_, i) => i == 0 ? new[] { (0f, 1f) } : new[] { (0f, 0f) })];
        if (chaves.Count != formas.Count || chaves.Any(c => c.Length == 0)) throw new ArgumentException("cada forma do ícone precisa de pelo menos uma chave");
        // a mesma medida para todas as formas (o ícone não muda de lugar entre elas)
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (List<Vector3> f in formas)
            for (int i = 0; i < nv; i++)
            {
                mn = Vector3.Min(mn, f[i]);
                mx = Vector3.Max(mx, f[i]);
            }
        Vector3 tam = mx - mn;
        float lado = Math.Max(tam.Y, Math.Max(tam.X, tam.Z));
        float s = lado > 1e-6f ? Altura / lado : 1f;
        float cx = (mn.X + mx.X) / 2, cz = (mn.Z + mx.Z) / 2;
        // o espaço do ícone: Y para baixo, os pés em 0 (girar 180 graus em X: y e z trocam de sinal, sem espelhar)
        Vector3 Icone(Vector3 p) => new((p.X - cx) * s, -(p.Y - mn.Y) * s, -(p.Z - cz) * s);
        static short Fixo(float v, float um) => (short)Math.Clamp(MathF.Round(v * um), short.MinValue, short.MaxValue);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(0x00010000);
        w.Write(formas.Count);
        w.Write(Atributos);
        w.Write(1.0f);
        w.Write(nv);
        for (int i = 0; i < nv; i++)
        {
            foreach (List<Vector3> f in formas)
            {
                Vector3 p = Icone(f[i]);
                w.Write(Fixo(p.X, 1024));
                w.Write(Fixo(p.Y, 1024));
                w.Write(Fixo(p.Z, 1024));
                w.Write((short)0);
            }
            // a normal do triângulo na 1ª forma (a mesma rotação: só os sinais)
            int t0 = i / 3 * 3;
            List<Vector3> f0 = formas[0];
            Vector3 n = Vector3.Cross(Icone(f0[t0 + 1]) - Icone(f0[t0]), Icone(f0[t0 + 2]) - Icone(f0[t0]));
            n = n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : -Vector3.UnitY;
            w.Write(Fixo(n.X, 4096));
            w.Write(Fixo(n.Y, 4096));
            w.Write(Fixo(n.Z, 4096));
            w.Write((short)0);
            Vector2 uv = i < m.St.Count ? m.St[i] : Vector2.Zero;
            w.Write(Fixo(Math.Clamp(uv.X, 0f, 1f), 4096));
            w.Write(Fixo(Math.Clamp(uv.Y, 0f, 1f), 4096));
            Vector3 c = i < m.Cor.Count ? m.Cor[i] : Vector3.One;
            uint r = (uint)Math.Clamp(MathF.Round(c.X * 128f), 0, 128), g = (uint)Math.Clamp(MathF.Round(c.Y * 128f), 0, 128), b = (uint)Math.Clamp(MathF.Round(c.Z * 128f), 0, 128);
            w.Write(r | (g << 8) | (b << 16) | (128u << 24));
        }
        // a animação: o cabeçalho (1, o tamanho, a velocidade 1, o deslocamento 0, um bloco por forma) e o bloco de cada
        // forma: o número dela, o número de chaves e as chaves (quadro, peso). Com 1 forma e 1 chave fica igual ao da Sony.
        w.Write(1);
        w.Write(m.Quadros);
        w.Write(1.0f);
        w.Write(0);
        w.Write(formas.Count);
        for (int f = 0; f < formas.Count; f++)
        {
            w.Write(f);
            w.Write(chaves[f].Length);
            foreach (var (quadro, peso) in chaves[f])
            {
                w.Write(quadro);
                w.Write(peso);
            }
        }
        // a textura de 128x128 em 16 bits
        foreach (uint k in m.Rgb)
        {
            uint r = (k & 0xFF) >> 3, g = ((k >> 8) & 0xFF) >> 3, b = ((k >> 16) & 0xFF) >> 3;
            w.Write((ushort)(0x8000 | (b << 10) | (g << 5) | r));
        }
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>
    /// O icon.sys (964 bytes, o mcIcon do libmc do ps2sdk): "PS2D", o tipo 0 (dados salvos), a quebra do título, a
    /// transparência 0x60, o fundo, as 3 luzes e o ambiente (os mesmos valores do <c>cartao.c</c> da engine), o título e os
    /// nomes dos 3 ícones (o da lista, o de copiar e o de apagar).
    /// </summary>
    public static byte[] IconSys(byte[] titulo, int quebra, string lista, string copiar, string apagar)
    {
        var b = new byte[964];
        "PS2D"u8.CopyTo(b);
        BitConverter.TryWriteBytes(b.AsSpan(6), (ushort)quebra);
        BitConverter.TryWriteBytes(b.AsSpan(12), 0x60);
        int[] fundo = [40, 40, 90, 0, 40, 40, 90, 0, 10, 10, 30, 0, 10, 10, 30, 0];
        float[] dir = [0.5f, 0.5f, 0.5f, 0, 0.0f, 0.4f, -1.0f, 0, -0.5f, -0.5f, 0.5f, 0];
        float[] cor = [0.48f, 0.48f, 0.43f, 0, 0.26f, 0.33f, 0.5f, 0, 0.14f, 0.14f, 0.38f, 0];
        for (int i = 0; i < 16; i++) BitConverter.TryWriteBytes(b.AsSpan(16 + 4 * i), fundo[i]);
        for (int i = 0; i < 12; i++) BitConverter.TryWriteBytes(b.AsSpan(80 + 4 * i), dir[i]);
        for (int i = 0; i < 12; i++) BitConverter.TryWriteBytes(b.AsSpan(128 + 4 * i), cor[i]);
        for (int i = 0; i < 3; i++) BitConverter.TryWriteBytes(b.AsSpan(176 + 4 * i), 0.24f);
        titulo.AsSpan(0, Math.Min(68, titulo.Length)).CopyTo(b.AsSpan(192));
        Encoding.ASCII.GetBytes(lista).AsSpan(0, Math.Min(63, lista.Length)).CopyTo(b.AsSpan(260));
        Encoding.ASCII.GetBytes(copiar).AsSpan(0, Math.Min(63, copiar.Length)).CopyTo(b.AsSpan(324));
        Encoding.ASCII.GetBytes(apagar).AsSpan(0, Math.Min(63, apagar.Length)).CopyTo(b.AsSpan(388));
        return b;
    }

    /// <summary>
    /// O título do icon.sys em Shift-JIS de largura cheia (como o dos jogos da Sony): 2 bytes por letra, a 1ª linha (o
    /// nome do jogo, até 16 letras) e a 2ª ("DADOS SALVOS"), num campo de 68 bytes com o fim em 0. Devolve os bytes e a
    /// posição da quebra (em bytes). As letras com acento vão sem ele; o que não tem par vira espaço.
    /// </summary>
    public static (byte[] Titulo, int Quebra) Titulo(string nome)
    {
        string limpo = new string(nome.Normalize(NormalizationForm.FormD).Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark).ToArray());
        string l1 = limpo.Trim().ToUpperInvariant();
        if (l1.Length == 0) l1 = "JOGO";
        if (l1.Length > 16) l1 = l1[..16];
        const string l2 = "DADOS SALVOS";
        var t = new byte[68];
        int o = 0;
        foreach (char ch in l1 + l2)
        {
            int k = Sjis(ch);
            t[o++] = (byte)(k >> 8);
            t[o++] = (byte)(k & 0xFF);
        }
        return (t, l1.Length * 2);
    }

    /// <summary>A letra ASCII em Shift-JIS de largura cheia.</summary>
    public static int Sjis(char c) => c switch
    {
        >= 'A' and <= 'Z' => 0x8260 + (c - 'A'),
        >= 'a' and <= 'z' => 0x8281 + (c - 'a'),
        >= '0' and <= '9' => 0x824F + (c - '0'),
        '!' => 0x8149, '?' => 0x8148, '-' => 0x815D, '.' => 0x8144, ',' => 0x8143, ':' => 0x8146, '(' => 0x8169, ')' => 0x816A,
        '/' => 0x815E, '&' => 0x8195, '\'' => 0x8166, '_' => 0x8151, '+' => 0x817B,
        _ => 0x8140,
    };

    /// <summary>O C do ícone (o icone_ia.c); <paramref name="apagar"/> = o APAGAR.ICN (null: sem ele, o icon.sys usa o JOGO.ICN).</summary>
    public static string Codigo(byte[] icn, byte[] titulo, int quebra, byte[]? apagar = null, string tituloJogo = "MEU JOGO DE PS2")
    {
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Ps2Icone): o ícone 3D do save no navegador da BIOS. Não edite. */\n");
        sb.Append("#include \"icone_ia.h\"\n\n");
        sb.Append(CultureInfo.InvariantCulture, $"const int g_IconeIcnTam = {icn.Length};\n");
        sb.Append(CultureInfo.InvariantCulture, $"const unsigned char g_IconeIcn[{icn.Length}] __attribute__((aligned(64))) = {{");
        sb.Append(string.Join(",", icn.Select(b => b.ToString(CultureInfo.InvariantCulture))));
        sb.Append("};\n");
        sb.Append("const unsigned char g_IconeTitulo[68] = {").Append(string.Join(",", titulo.Select(b => b.ToString(CultureInfo.InvariantCulture)))).Append("};\n");
        sb.Append(CultureInfo.InvariantCulture, $"const int g_IconeQuebra = {quebra};\n");
        sb.Append("const char g_TituloJogo[] = \"").Append(TituloC(tituloJogo)).Append("\";\n");
        if (apagar is { Length: > 0 })
        {
            sb.Append(CultureInfo.InvariantCulture, $"const int g_IconeApagarTam = {apagar.Length};\n");
            sb.Append(CultureInfo.InvariantCulture, $"const unsigned char g_IconeApagar[{apagar.Length}] __attribute__((aligned(64))) = {{");
            sb.Append(string.Join(",", apagar.Select(b => b.ToString(CultureInfo.InvariantCulture))));
            sb.Append("};\n");
        }
        else sb.Append("const int g_IconeApagarTam = 0;\nconst unsigned char g_IconeApagar[1] = {0};\n");
        return sb.ToString();
    }

    /// <summary>O nome do jogo para a tela de título: em maiúsculas, até 32 letras, as aspas e as barras tiradas (vai num literal de C).</summary>
    public static string TituloC(string nome)
    {
        string t = new string(nome.Trim().ToUpperInvariant().Where(c => c is not ('"' or '\\') && !char.IsControl(c)).ToArray());
        if (t.Length == 0) t = "MEU JOGO DE PS2";
        return t.Length > 32 ? t[..32].TrimEnd() : t;
    }

    /// <summary>Gera o src/icone_ia.c do projeto: o personagem (animado, se o clipe parado ou o andar mexe; DT-108) ou o
    /// cubo, e o nome do jogo. Devolve os bytes do ícone.</summary>
    public static int Gerar(string projectDir, List<string> problemas)
    {
        Modelo m = Cubo();
        if (Ps2Personagem.Fonte(projectDir) is { } fonte && Ps2Personagem.Ler(fonte, []) is { } d && DoPersonagemAnimado(d, problemas) is { } p) m = p;
        string nome = Ps2Projeto.Info(projectDir)?.Nome is { Length: > 0 } n ? n : Path.GetFileName(Path.GetFullPath(projectDir));
        byte[] icn = Icn(m);
        var (titulo, quebra) = Titulo(nome);
        File.WriteAllText(Path.Combine(projectDir, "src", "icone_ia.c"), Codigo(icn, titulo, quebra, Icn(Triste(m)), nome));
        return icn.Length;
    }
}
