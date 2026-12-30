using System.Globalization;
using System.Text;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Sprites;

namespace Ps1Engine.Core.Jogo2d;

/// <summary>Para qual console o C é gerado (a regra é a mesma; muda só o formato das texturas e dos sons).</summary>
public enum Console2d
{
    Ps1,
    Ps2,
}

/// <summary>Um atlas pronto para o console: os índices (já no formato da GPU/GS) e a paleta.</summary>
public sealed record Atlas2d(string Nome, int W, int H, int Bits, byte[] Tex, ushort[]? Clut16, uint[]? Clut32);

/// <summary>
/// Gera o <c>src/jogo2d_dados.c</c> do jogo 2D (item 51d/51e): as fases, os sprites (quadros, âncoras, caixas e
/// animações), os atlas das texturas e os sons, nas estruturas do <c>nucleo2d.h</c> e do <c>tela2d.h</c> do console.
/// <list type="bullet">
/// <item>PS1: atlas de 8 bits até 128 de lado e de 4 bits até 256 (a página de textura, como os sprites do 3D,
/// <see cref="Ps1Sprites.Lado8Bits"/>), a paleta em BGR555 com a cor 0 = 0x0000 (o transparente da GPU) e o preto opaco
/// 0x8000; os sons em ADPCM do SPU (o VAG sem o cabeçalho).</item>
/// <item>PS2: atlas de 8 bits até 256, a paleta de 256 cores de 32 bits na ordem CSM1 (a cor 0 com o alfa 0, as outras
/// 0x80); os sons no formato APCM do audsrv.</item>
/// </list>
/// Os atlas: primeiro um por tileset usado pelas fases, depois um por sprite de <c>assets/sprites</c>.
/// </summary>
public static class Jogo2dGerador
{
    public const string ArquivoC = "jogo2d_dados.c";
    public const int MaxSprites = 32;   /* N2_SPR_MAX */
    public const int MaxAtlasPs1 = 16;  /* T2_ATLAS_MAX do tela2d.h do PS1 */
    public const int MaxAtlasPs2 = 24;  /* T2_ATLAS_MAX do tela2d.h do PS2 */
    public const int MaxObjetos = 160;  /* N2_OBJ_MAX */

    /// <summary>Os sons do núcleo (N2S_*), na ordem, com o efeito do sintetizador usado quando o projeto não tem o seu.</summary>
    public static readonly (string Nome, string Preset)[] Sons =
    [
        ("pulo", "pulo"), ("tiro", "laser"), ("golpe", "impacto"), ("item", "moeda"), ("dano", "dano"), ("menu", "blip"), ("vitoria", "confirmar"),
    ];

    public const string PastaSons = "assets/sons2d";
    public const string PastaBlocos = "assets/blocos";

    /// <summary>As pastas de sprite do projeto (as que têm PNG), em ordem de nome.</summary>
    public static List<string> PastasSprites(string projectDir)
    {
        string d = Path.Combine(projectDir, "assets", "sprites");
        return Directory.Exists(d)
            ? [.. Directory.GetDirectories(d).Where(p => Directory.GetFiles(p, "*.png").Length > 0).Order(StringComparer.Ordinal)]
            : [];
    }

    /// <summary>Gera o C. Devolve false (com os motivos em problemas) se o jogo não dá para montar.</summary>
    public static bool Gerar(string projectDir, Console2d console, List<string> problemas)
    {
        Jogo2dInfo? info = Jogo2dInfo.Ler(projectDir);
        if (info == null)
        {
            problemas.Add($"falta o {Jogo2dInfo.Arquivo}");
            return false;
        }
        if (info.Fases.Count == 0)
        {
            problemas.Add("o jogo não tem fases (o \"fases\" do jogo2d.json)");
            return false;
        }
        int antes = problemas.Count;
        var mapas = new List<(string Fase, Mapa2d Mapa)>();
        foreach (string fase in info.Fases)
        {
            string arq = Mapa2d.Caminho(projectDir, fase);
            if (!File.Exists(arq))
            {
                problemas.Add($"a fase {fase} não tem o mapa ({Mapa2d.Pasta}/{fase}.json)");
                continue;
            }
            try
            {
                Mapa2d m = Mapa2d.Ler(arq);
                problemas.AddRange(m.Conferir(fase));
                mapas.Add((fase, m));
            }
            catch (System.Text.Json.JsonException e)
            {
                problemas.Add($"{fase}.json não abre: {e.Message}");
            }
        }
        if (problemas.Count > antes) return false;

        // os atlas: os tilesets usados, depois os sprites
        var atlas = new List<Atlas2d>();
        var tilesetDe = new Dictionary<string, (int Atlas, int Colunas)>(StringComparer.Ordinal);
        foreach ((string fase, Mapa2d m) in mapas)
        {
            if (tilesetDe.ContainsKey(m.Blocos)) continue;
            string png = Path.Combine(projectDir, "assets", "blocos", m.Blocos + ".png");
            if (!File.Exists(png))
            {
                problemas.Add($"{fase}: falta o tileset {PastaBlocos}/{m.Blocos}.png");
                continue;
            }
            using SkiaSharp.SKBitmap? bmp = SkiaSharp.SKBitmap.Decode(png);
            if (bmp == null || bmp.Width % m.Bloco != 0 || bmp.Height % m.Bloco != 0 || bmp.Width > 256 || bmp.Height > 256)
            {
                problemas.Add($"{fase}: o tileset {m.Blocos}.png tem de abrir, ter os lados múltiplos de {m.Bloco} e até 256x256");
                continue;
            }
            int lado = Lado(Math.Max(bmp.Width, bmp.Height));
            var px = new RgbaColor[lado * lado];
            for (int i = 0; i < px.Length; i++) px[i] = new RgbaColor(0, 0, 0, 0);
            for (int y = 0; y < bmp.Height; y++)
                for (int x = 0; x < bmp.Width; x++)
                {
                    SkiaSharp.SKColor c = bmp.GetPixel(x, y);
                    px[y * lado + x] = new RgbaColor(c.Red, c.Green, c.Blue, c.Alpha);
                }
            tilesetDe[m.Blocos] = (atlas.Count, bmp.Width / m.Bloco);
            atlas.Add(Atlas(console, "blocos_" + m.Blocos, lado, px, problemas));
        }
        List<string> pastas = PastasSprites(projectDir);
        if (pastas.Count > MaxSprites)
        {
            problemas.Add($"o jogo aceita até {MaxSprites} sprites (tem {pastas.Count})");
            return false;
        }
        var sprites = new List<(string Nome, SpriteAtlas At, Sprite2dInfo Info, int Atlas)>();
        foreach (string pasta in pastas)
        {
            string nome = Path.GetFileName(pasta);
            try
            {
                SpriteAtlas at = SpriteAtlas.DaPasta(pasta);
                Sprite2dInfo si = Sprite2dInfo.Ler(pasta);
                foreach (Anim2d a in si.Animacoes.Where(a => a.Ini < 0 || a.N < 1 || a.Ini + a.N > at.Quadros.Count))
                    problemas.Add($"sprite {nome}: a animação {a.Nome} pede os quadros {a.Ini}..{a.Ini + a.N - 1} e o sprite tem {at.Quadros.Count}");
                foreach (Caixa2d c in si.Caixas.Where(c => c.Quadro < 0 || c.Quadro >= at.Quadros.Count || c.W <= 0 || c.H <= 0 || (c.Tipo != "corpo" && c.Tipo != "golpe")))
                    problemas.Add($"sprite {nome}: a caixa do quadro {c.Quadro} ({c.Tipo}) é inválida");
                sprites.Add((nome, at, si, atlas.Count));
                atlas.Add(Atlas(console, "spr_" + nome, at.Lado, at.Pixels, problemas));
            }
            catch (InvalidDataException e)
            {
                problemas.Add($"sprite {nome}: {e.Message}");
            }
        }
        int max = console == Console2d.Ps1 ? MaxAtlasPs1 : MaxAtlasPs2;
        if (atlas.Count > max) problemas.Add($"o jogo tem {atlas.Count} texturas (tilesets + sprites); o {console} aceita até {max}");
        var indiceSprite = sprites.Select((s, i) => (s.Nome, i)).ToDictionary(t => t.Nome, t => t.i, StringComparer.Ordinal);
        foreach ((string fase, Mapa2d m) in mapas)
        {
            foreach (Objeto2d o in m.Objetos.Where(o => !indiceSprite.ContainsKey(o.Sprite)))
                problemas.Add($"{fase}: o objeto {o.Tipo} em {o.X},{o.Y} usa o sprite \"{o.Sprite}\", que não existe em assets/sprites");
            if (m.Objetos.Count > MaxObjetos) problemas.Add($"{fase}: até {MaxObjetos} objetos no mapa");
        }
        if (problemas.Count > antes) return false;

        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("/* AUTO-GERADO pelo PS1 Engine Studio (Jogo2dGerador): as fases, os sprites, as texturas e os sons do jogo 2D. Não edite. */\n");
        sb.Append("#include \"nucleo2d.h\"\n#include \"tela2d.h\"\n\n");

        // os sprites
        for (int s = 0; s < sprites.Count; s++)
        {
            (string nome, SpriteAtlas at, Sprite2dInfo si, _) = sprites[s];
            int n = at.Quadros.Count;
            sb.Append(ci, $"static const N2Ret s_s{s}_ret[{n}] = {{ {string.Join(", ", at.Quadros.Select(q => $"{{ {q.X}, {q.Y}, {q.Largura}, {q.Altura} }}"))} }};\n");
            sb.Append(ci, $"static const short s_s{s}_anc[{n * 2}] = {{ {string.Join(", ", at.Quadros.Select(q => si.Ancora is { Length: 2 } a ? $"{a[0]}, {a[1]}" : $"{q.Largura / 2}, {q.Altura}"))} }};\n");
            var ini = new List<int>();
            var cx = new List<string>();
            for (int q = 0; q < n; q++)
            {
                ini.Add(cx.Count);
                foreach (Caixa2d c in si.Caixas.Where(c => c.Quadro == q))
                    cx.Add($"{{ {(c.Tipo == "golpe" ? "N2C_GOLPE" : "N2C_CORPO")}, {c.X}, {c.Y}, {c.W}, {c.H} }}");
            }
            ini.Add(cx.Count);
            sb.Append(ci, $"static const unsigned short s_s{s}_cini[{n + 1}] = {{ {string.Join(", ", ini)} }};\n");
            if (cx.Count > 0) sb.Append(ci, $"static const N2Caixa s_s{s}_cx[{cx.Count}] = {{ {string.Join(", ", cx)} }};\n");
            if (si.Animacoes.Count > 0)
                sb.Append(ci, $"static const N2Anim s_s{s}_an[{si.Animacoes.Count}] = {{ {string.Join(", ", si.Animacoes.Select(a => $"{{ \"{CTexto(a.Nome, maiusculas: false)}\", {a.Ini}, {a.N}, {Math.Clamp(a.Fps, 0, 60)}, {(a.Laco ? 1 : 0)} }}"))} }};\n");
        }
        sb.Append(ci, $"static const N2Sprite s_sprites[{Math.Max(1, sprites.Count)}] = {{\n");
        if (sprites.Count == 0) sb.Append("    { \"\", 0, 0, 0, 0, 0, 0, 0, 0 },\n");
        for (int s = 0; s < sprites.Count; s++)
        {
            (string nome, SpriteAtlas at, Sprite2dInfo si, int a) = sprites[s];
            bool temCx = si.Caixas.Count > 0;
            sb.Append(ci, $"    {{ \"{CTexto(nome)}\", {a}, {at.Quadros.Count}, s_s{s}_ret, s_s{s}_anc, s_s{s}_cini, {(temCx ? $"s_s{s}_cx" : "0")}, {si.Animacoes.Count}, {(si.Animacoes.Count > 0 ? $"s_s{s}_an" : "0")} }},\n");
        }
        sb.Append("};\n\n");

        // as fases
        for (int f = 0; f < mapas.Count; f++)
        {
            Mapa2d m = mapas[f].Mapa;
            for (int c = 0; c < m.Camadas.Count; c++)
            {
                sb.Append(ci, $"static const unsigned char s_f{f}_c{c}[{m.Largura * m.Altura}] = {{");
                Numeros(sb, m.Camadas[c].Dados.Select(d => (long)d), m.Largura);
                sb.Append("};\n");
            }
            sb.Append(ci, $"static const N2Camada s_f{f}_cam[{m.Camadas.Count}] = {{ {string.Join(", ", m.Camadas.Select((c, i) => $"{{ {c.Paralaxe}, {(c.Colide ? 1 : 0)}, s_f{f}_c{i} }}"))} }};\n");
            // na navinha os objetos vão em ordem de x (aparecem quando a tela chega neles)
            IEnumerable<Objeto2d> objs = m.Genero == "navinha" ? m.Objetos.OrderBy(o => o.X) : m.Objetos;
            List<Objeto2d> lista = [.. objs];
            if (lista.Count > 0)
                sb.Append(ci, $"static const N2ObjDef s_f{f}_obj[{lista.Count}] = {{ {string.Join(", ", lista.Select(o => $"{{ {Objeto2dTipo.Numero(o.Tipo)}, {indiceSprite[o.Sprite]}, {Math.Clamp(o.Comport, 0, 255)}, {Math.Clamp(o.Extra, 0, 255)}, {o.X}, {o.Y} }}"))} }};\n");
        }
        sb.Append(ci, $"static const N2Fase s_fases[{mapas.Count}] = {{\n");
        for (int f = 0; f < mapas.Count; f++)
        {
            Mapa2d m = mapas[f].Mapa;
            (int ta, int col) = tilesetDe[m.Blocos];
            sb.Append(ci, $"    {{ \"{CTexto(m.Nome)}\", {Genero2d.Numero(m.Genero)}, {m.Bloco}, {m.Largura}, {m.Altura}, {ta}, {col}, {m.Camadas.Count}, s_f{f}_cam, {Math.Max(0, m.Rolagem)}, {m.Objetos.Count}, {(m.Objetos.Count > 0 ? $"s_f{f}_obj" : "0")}, {m.Fundo[0]}, {m.Fundo[1]}, {m.Fundo[2]}, -1 }},\n");
        }
        sb.Append("};\n");
        sb.Append(ci, $"const N2Jogo g_Jogo2d = {{ \"{CTexto(info.Titulo)}\", {mapas.Count}, s_fases, {sprites.Count}, s_sprites }};\n\n");

        // as texturas
        string al = console == Console2d.Ps1 ? "4" : "16";
        for (int a = 0; a < atlas.Count; a++)
        {
            Atlas2d at = atlas[a];
            sb.Append(ci, $"/* {at.Nome}: {at.W}x{at.H}, {at.Bits} bits */\n");
            sb.Append(ci, $"static const unsigned char s_a{a}_tex[{at.Tex.Length}] __attribute__((aligned({al}))) = {{");
            Numeros(sb, at.Tex.Select(b => (long)b), 64);
            sb.Append("};\n");
            if (at.Clut16 != null)
            {
                sb.Append(ci, $"static const unsigned short s_a{a}_clut[{at.Clut16.Length}] __attribute__((aligned({al}))) = {{");
                Numeros(sb, at.Clut16.Select(v => (long)v), 32, hex: true);
            }
            else
            {
                sb.Append(ci, $"static const unsigned int s_a{a}_clut[{at.Clut32!.Length}] __attribute__((aligned({al}))) = {{");
                Numeros(sb, at.Clut32.Select(v => (long)v), 16, hex: true);
            }
            sb.Append("};\n");
        }
        sb.Append(ci, $"const T2Atlas g_Atlas2d[{Math.Max(1, atlas.Count)}] = {{\n");
        for (int a = 0; a < atlas.Count; a++) sb.Append(ci, $"    {{ {atlas[a].W}, {atlas[a].H}, {atlas[a].Bits}, s_a{a}_tex, s_a{a}_clut }},\n");
        if (atlas.Count == 0) sb.Append("    { 0, 0, 0, 0, 0 },\n");
        sb.Append(ci, $"}};\nconst int g_Atlas2dCount = {atlas.Count};\n\n");

        // os sons
        var sons = Enumerable.Range(0, Sons.Length).Select(s => Som(projectDir, console, s, problemas)).ToList();
        for (int s = 0; s < Sons.Length; s++)
        {
            (byte[] dados, int taxa) = sons[s];
            sb.Append(ci, $"static const unsigned char s_som{s}[{dados.Length}] __attribute__((aligned({al}))) = {{");
            Numeros(sb, dados.Select(b => (long)b), 64);
            sb.Append(ci, $"}}; /* {Sons[s].Nome}, {taxa} Hz */\n");
        }
        sb.Append("const T2Som g_Sons2d[N2S_N] = {\n");
        for (int s = 0; s < Sons.Length; s++)
        {
            sb.Append(ci, $"    {{ s_som{s}, {sons[s].Dados.Length}, {sons[s].Taxa} }},\n");
        }
        sb.Append("};\n");

        Directory.CreateDirectory(Path.Combine(projectDir, "src"));
        File.WriteAllText(Path.Combine(projectDir, "src", ArquivoC), sb.ToString());
        return true;
    }

    static int Lado(int v)
    {
        int l = 16;
        while (l < v) l *= 2;
        return l;
    }

    static string CTexto(string s, bool maiusculas = true)
    {
        var sb = new StringBuilder();
        foreach (char c in s.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (c is >= ' ' and < (char)127 and not '"' and not '\\') sb.Append(maiusculas ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    static void Numeros(StringBuilder sb, IEnumerable<long> v, int porLinha, bool hex = false)
    {
        int i = 0;
        foreach (long x in v)
        {
            if (i % porLinha == 0) sb.Append("\n    ");
            sb.Append(hex ? "0x" + x.ToString("X", CultureInfo.InvariantCulture) : x.ToString(CultureInfo.InvariantCulture)).Append(',');
            i++;
        }
        sb.Append('\n');
    }

    /// <summary>Os índices (a cor 0 sempre a transparente) e as cores opacas (até cores-1), exatas quando cabem.</summary>
    public static (byte[] Idx, RgbaColor[] Pal) Indexar(RgbaColor[] px, int w, int h, int cores)
    {
        var unicas = px.Where(p => p.A >= 128).Select(p => (p.R, p.G, p.B)).Distinct().ToList();
        RgbaColor[] pal;
        RgbaColor[] mapa;
        if (unicas.Count <= cores - 1)
        {
            pal = [.. unicas.Select(u => new RgbaColor(u.R, u.G, u.B))];
            mapa = px;
        }
        else
        {
            var opacos = px.Select(p => p.A >= 128 ? p : new RgbaColor(0, 0, 0, 0)).ToArray();
            pal = Ps2.Ps2Paleta.PaletaLab(opacos, cores - 1);
            mapa = Ps2.Ps2Paleta.Aplicar(opacos, w, h, pal, floyd: false);
        }
        var de = new Dictionary<(byte, byte, byte), int>();
        for (int i = 0; i < pal.Length; i++) de.TryAdd((pal[i].R, pal[i].G, pal[i].B), i + 1);
        var idx = new byte[px.Length];
        for (int i = 0; i < px.Length; i++)
            if (px[i].A >= 128) idx[i] = (byte)de[(mapa[i].R, mapa[i].G, mapa[i].B)];
        return (idx, pal);
    }

    /// <summary>Um atlas quadrado (lado x lado) no formato do console.</summary>
    public static Atlas2d Atlas(Console2d console, string nome, int lado, RgbaColor[] px, List<string> problemas)
    {
        if (console == Console2d.Ps2)
        {
            (byte[] idx, RgbaColor[] pal) = Indexar(px, lado, lado, 256);
            var clut = new uint[256];
            for (int i = 1; i <= pal.Length; i++)
                clut[Ps2.Ps2Projeto.PosicaoClut(i)] = pal[i - 1].R | (uint)pal[i - 1].G << 8 | (uint)pal[i - 1].B << 16 | 0x80u << 24;
            return new Atlas2d(nome, lado, lado, 8, idx, null, clut);
        }
        int bits = lado <= Ps1Sprites.Lado8Bits ? 8 : 4;
        int cores = bits == 8 ? 256 : 16;
        (byte[] i8, RgbaColor[] p) = Indexar(px, lado, lado, cores);
        if (bits == 4 && px.Where(c => c.A >= 128).Select(c => (c.R, c.G, c.B)).Distinct().Count() > 15)
            problemas.Add($"aviso: {nome} tem {lado}x{lado} e foi para 15 cores (no PS1 a textura maior que 128 vai em 4 bits)");
        var c16 = new ushort[cores];
        for (int i = 0; i < p.Length; i++) c16[i + 1] = TimTextureCompiler.ConvertToBgr555(p[i]);
        byte[] tex;
        if (bits == 8) tex = i8;
        else
        {
            tex = new byte[lado * lado / 2];
            for (int i = 0; i < i8.Length; i++) tex[i / 2] |= (byte)((i8[i] & 15) << ((i & 1) * 4));
        }
        return new Atlas2d(nome, lado, lado, bits, tex, c16, null);
    }

    /// <summary>O som s do núcleo: o do projeto (assets/sons2d/&lt;nome&gt;.wav ou .vag) ou o efeito do sintetizador.</summary>
    public static (byte[] Dados, int Taxa) Som(string projectDir, Console2d console, int s, List<string>? problemas)
    {
        const int Taxa = 22050;
        string dir = Path.Combine(projectDir, "assets", "sons2d");
        string nome = Sons[s].Nome;
        byte[]? vag = null;
        string wav = Path.Combine(dir, nome + ".wav"), vagArq = Path.Combine(dir, nome + ".vag");
        try
        {
            if (File.Exists(vagArq)) vag = File.ReadAllBytes(vagArq);
            else if (File.Exists(wav))
            {
                (short[] pcm, uint rate) = Assets.Audio.WavReader.Read(wav);
                vag = Assets.Audio.VagAdpcmEncoder.Encode(Audio.GameSounds.Resample(pcm, rate, Taxa), Taxa, nome.ToUpperInvariant());
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
        {
            problemas?.Add($"aviso: o som {nome} do projeto não abriu ({e.Message}); vai o do sintetizador");
            vag = null;
        }
        vag ??= Assets.Audio.VagAdpcmEncoder.Encode(Audio.GameSounds.Resample(Audio.SoundSynth.Generate(Sons[s].Preset), (uint)Audio.SoundSynth.Rate, Taxa), Taxa, nome.ToUpperInvariant());
        int taxa = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(vag.AsSpan(16));
        if (console == Console2d.Ps2)
        {
            var apcm = Ps2.Ps2Projeto.VagParaApcm(vag) ?? throw new InvalidDataException($"o som {nome} não é um VAG válido");
            return (apcm.Apcm, apcm.Taxa);
        }
        return (vag[48..], taxa);
    }
}
