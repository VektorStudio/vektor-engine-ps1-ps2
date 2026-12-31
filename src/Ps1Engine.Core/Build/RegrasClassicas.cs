using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ps1Engine.Core.Jogo2d;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Sprites;
using Ps1Engine.Core.Textures;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Build;

/// <summary>Info = só compara com o teto do desafio; Aviso = um asset que dá para melhorar; Erro = passou de uma regra declarada.</summary>
public enum NivelRegra
{
    Info,
    Aviso,
    Erro,
}

/// <summary>Um achado do verificador: a regra, em quê, o valor medido, o limite e o que fazer.</summary>
public sealed record AchadoRegra(string Regra, string Alvo, NivelRegra Nivel, string Atual, string Limite, string Conselho);

/// <summary>
/// O teto de um jogo clássico numa resolução, pelas fórmulas do "Graphics Challenge for Classic-Style Games" (Peter Occil,
/// CC0): primitivas = L×A/24; vértices = L×A/8; textura até 256 e até o maior lado da tela; sprite até o maior lado/4
/// arredondado para cima à potência de 2; sprites na tela = L×A/256 arredondado para cima.
/// </summary>
public sealed record LimitesClassicos(int Largura, int Altura, int Primitivas, int Vertices, int TexturaLado, int SpriteLado, int Sprites)
{
    public const int PixelsMax = 307_200, CamadasMax = 4, BlocoMax = 32, TexturaMax = 256;

    public bool TelaCabe => Largura * Altura <= PixelsMax;

    public static LimitesClassicos De(int largura, int altura)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(largura);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(altura);
        int pixels = largura * altura, maior = Math.Max(largura, altura);
        return new LimitesClassicos(largura, altura, pixels / 24, pixels / 8, Math.Min(TexturaMax, maior),
            (int)BitOperations.RoundUpToPowerOf2((uint)Math.Ceiling(maior / 4.0)), (pixels + 255) / 256);
    }
}

/// <summary>
/// As regras que o próprio jogo se impõe, em <c>regras_classicas.json</c> na pasta do projeto (opcional). Sem o arquivo, o teto
/// do desafio só aparece como informação: o PS1 tem os limites medidos do <see cref="Ps1Budget"/> e o PS2 é de 2000, fora do
/// escopo do desafio. RAM, VRAM, Sound RAM e CD do PS1 continuam no <see cref="CertificationFile"/>.
/// </summary>
public sealed class RegrasDeclaradas
{
    public const string Arquivo = "regras_classicas.json";

    /// <summary>true = o teto do desafio vale como regra: o que passar dele é erro.</summary>
    public bool TetoClassico { get; set; }
    public int? PrimitivasQuadro { get; set; }
    public int? TexturaLado { get; set; }
    public int? SpriteLado { get; set; }
    public int? SpritesTela { get; set; }
    /// <summary>As cores distintas por imagem (16, por exemplo, para um visual de 4 bits).</summary>
    public int? CoresImagem { get; set; }
    /// <summary>Nenhum sprite ou bloco com pixel semitransparente.</summary>
    public bool SemTranslucidez { get; set; }
    /// <summary>O maior tamanho do disco (.bin ou .iso em output/ ou build/).</summary>
    public long? PacoteBytes { get; set; }

    private static readonly JsonSerializerOptions Opcoes = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static RegrasDeclaradas Ler(string projectDir)
    {
        string p = Path.Combine(projectDir, Arquivo);
        return File.Exists(p) ? JsonSerializer.Deserialize<RegrasDeclaradas>(File.ReadAllText(p), Opcoes) ?? new RegrasDeclaradas() : new RegrasDeclaradas();
    }
}

/// <summary>O resultado do verificador de um projeto.</summary>
public sealed record RelatorioRegras(string Console, LimitesClassicos Limites, bool Declarou, int Imagens, List<AchadoRegra> Achados)
{
    [JsonIgnore]
    public int Erros => Achados.Count(a => a.Nivel == NivelRegra.Erro);

    [JsonIgnore]
    public int Avisos => Achados.Count(a => a.Nivel == NivelRegra.Aviso);

    public string ParaTexto()
    {
        var sb = new StringBuilder();
        LimitesClassicos l = Limites;
        sb.AppendLine(CultureInfo.InvariantCulture, $"Regras clássicas: {Console}, tela de {l.Largura}×{l.Altura}, {Imagens} imagens conferidas.");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Teto do desafio nessa tela: {l.Primitivas} primitivas e {l.Vertices} vértices por quadro; textura até {l.TexturaLado}; sprite até {l.SpriteLado}; {l.Sprites} sprites na tela; bloco até {LimitesClassicos.BlocoMax}; {LimitesClassicos.CamadasMax} camadas.");
        sb.AppendLine(Declarou ? $"O jogo declara regras em {RegrasDeclaradas.Arquivo}." : $"Sem {RegrasDeclaradas.Arquivo}: o teto é só informação (o que manda são os limites medidos da engine).");
        foreach (AchadoRegra a in Achados.OrderByDescending(a => a.Nivel))
        {
            string marca = a.Nivel switch { NivelRegra.Erro => "ERRO", NivelRegra.Aviso => "AVISO", _ => "INFO" };
            sb.AppendLine(CultureInfo.InvariantCulture, $"{marca} [{a.Regra}] {a.Alvo}: {a.Atual} (limite: {a.Limite}). {a.Conselho}");
        }
        sb.AppendLine(CultureInfo.InvariantCulture, $"[REGRAS] {Erros} erros, {Avisos} avisos, {Achados.Count(a => a.Nivel == NivelRegra.Info)} informações.");
        return sb.ToString();
    }

    public string ParaJson() => JsonSerializer.Serialize(this, Json);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
}

/// <summary>
/// O verificador de regras para assets e jogos (<c>ps1cli regras</c>, PS1 e PS2; no PS1 também na certificação do build). Não
/// repete o que já existe (o <see cref="Ps1Budget"/>, o <see cref="TextureRules"/> e o <see cref="Ps2Orcamento"/> medem o
/// console): acrescenta a imagem pré-pixelada, a borda semitransparente de sprite, o teto clássico por resolução e as
/// regras que o jogo declara para si.
/// </summary>
public static class RegrasClassicas
{
    /// <summary>A regra de TIM que o <see cref="TextureRules"/> já confere na certificação (lá não entra de novo).</summary>
    public const string RegraTim = "TIM";
    public const string RegraPrePixelada = "Pré-pixelada", RegraTranslucida = "Translúcido";

    /// <summary>A tela do jogo 3D de PS2 (mundo.c, <see cref="Ps2Orcamento.VramLivre"/>) e a do 2D (tela2d.h: T2_TELA_W e T2_TELA_H).</summary>
    public const int Ps2Largura = 640, Ps2Altura = 448, Ps2Largura2d = 320, Ps2Altura2d = 224;

    /// <summary>Quantos dos pixels visíveis podem ser semitransparentes antes do aviso (antes disso é só o miolo de uma borda).</summary>
    public const double TranslucidoAviso = 0.01;

    /// <summary>A diferença por canal entre duas linhas ainda iguais num PNG (a compressão e o redimensionamento deixam ruído).</summary>
    public const int ToleranciaPng = 2;

    /// <summary>
    /// De quantas vezes a imagem foi ampliada pelo vizinho mais perto: (gx, gy), o máximo divisor comum dos lugares onde as
    /// colunas e as linhas mudam. (1, 1) = não está ampliada. Um eixo com menos de 3 mudanças não conta: uma imagem de duas
    /// faixas não prova nada. Pixels transparentes são iguais entre si, seja qual for a cor escondida.
    /// </summary>
    public static (int Gx, int Gy) FatorDePrePixel(int w, int h, int[] argb, int tolerancia = 0)
    {
        ArgumentNullException.ThrowIfNull(argb);
        if (w <= 0 || h <= 0 || argb.Length < w * h) return (1, 1);
        return (FatorDoEixo(w, h, (a, b) => argb[b + a * w]), FatorDoEixo(h, w, (a, b) => argb[a + b * w]));

        int FatorDoEixo(int n, int m, Func<int, int, int> leitura)
        {
            int g = n, mudancas = 0;
            for (int i = 1; i < n; i++)
            {
                bool mudou = false;
                for (int k = 0; k < m && !mudou; k++) mudou = !Iguais(leitura(k, i - 1), leitura(k, i), tolerancia);
                if (!mudou) continue;
                mudancas++;
                g = (int)BigInteger.GreatestCommonDivisor(g, i);
                if (g == 1) return 1;
            }
            return mudancas >= 3 ? g : 1;
        }
    }

    private static bool Iguais(int a, int b, int tolerancia)
    {
        if (a == b) return true;
        int aa = (a >> 24) & 255, ab = (b >> 24) & 255;
        if (aa == 0 && ab == 0) return true;
        if (Math.Abs(aa - ab) > tolerancia) return false;
        return Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255)) <= tolerancia &&
               Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) <= tolerancia &&
               Math.Abs((a & 255) - (b & 255)) <= tolerancia;
    }

    /// <summary>A imagem no tamanho de antes da ampliação (um pixel de cada bloco; nada se perde se os blocos são iguais).</summary>
    public static ImagemRgba Reduzir(ImagemRgba im, int gx, int gy)
    {
        ArgumentNullException.ThrowIfNull(im);
        if (gx < 1 || gy < 1 || im.Largura % gx != 0 || im.Altura % gy != 0) throw new ArgumentException($"{im.Largura}×{im.Altura} não divide por {gx}×{gy}.");
        int w = im.Largura / gx, h = im.Altura / gy;
        var px = new Assets.Textures.RgbaColor[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) px[y * w + x] = im[x * gx, y * gy];
        return new ImagemRgba(w, h, px);
    }

    private static int[] ParaArgb(ImagemRgba im) => [.. im.Px.Select(c => (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B)];

    /// <summary>A resolução do projeto, pelo console e pelo tipo de jogo.</summary>
    public static (int W, int H) Tela(string projectDir, bool ps2)
    {
        if (!ps2) return ScreenMode.Of(projectDir);
        return Jogo2dInfo.Eh2d(projectDir) ? (Ps2Largura2d, Ps2Altura2d) : (Ps2Largura, Ps2Altura);
    }

    /// <summary>Confere um projeto. O console vem do <see cref="Ps2Projeto.EhPs2"/>.</summary>
    public static RelatorioRegras Verificar(string projectDir)
    {
        bool ps2 = Ps2Projeto.EhPs2(projectDir);
        var (w, h) = Tela(projectDir, ps2);
        LimitesClassicos lim = LimitesClassicos.De(w, h);
        var r = new List<AchadoRegra>();
        RegrasDeclaradas dec;
        bool declarou = File.Exists(Path.Combine(projectDir, RegrasDeclaradas.Arquivo));
        try
        {
            dec = RegrasDeclaradas.Ler(projectDir);
        }
        catch (JsonException e)
        {
            dec = new RegrasDeclaradas();
            r.Add(new AchadoRegra("Arquivo", RegrasDeclaradas.Arquivo, NivelRegra.Erro, "não abre", "JSON válido", e.Message));
        }

        // o limite vale como regra se o jogo declarou o número, ou o teto; senão, o teto é só informação
        void Comparar(string regra, string alvo, long usado, long teto, int? declarado, string unidade, string conselho)
        {
            if (declarado is { } d && usado > d) r.Add(new AchadoRegra(regra, alvo, NivelRegra.Erro, $"{usado} {unidade}", $"{d} (declarado)", conselho));
            else if (usado > teto) r.Add(new AchadoRegra(regra, alvo, dec.TetoClassico ? NivelRegra.Erro : NivelRegra.Info, $"{usado} {unidade}", $"{teto} (teto clássico)", conselho));
        }

        if (!lim.TelaCabe) r.Add(new AchadoRegra("Tela", $"{w}×{h}", dec.TetoClassico ? NivelRegra.Erro : NivelRegra.Info, $"{w * h} pixels", $"{LimitesClassicos.PixelsMax} pixels", "Passa de 640×480."));

        foreach (var (sala, tris) in ps2 ? SalasPs2(projectDir, r) : SalasPs1(projectDir, r))
        {
            Comparar("Primitivas", sala, tris, lim.Primitivas, dec.PrimitivasQuadro, "triângulos na sala inteira", "É o pior caso (a sala toda na tela, sem os personagens): simplifique a sala ou divida em duas.");
        }

        ConferirMapas2d(projectDir, lim, dec, Comparar, r);

        int imagens = 0;
        foreach (var (tipo, arq) in Imagens(projectDir))
        {
            try
            {
                ConferirImagem(projectDir, tipo, arq, lim, dec, Comparar, r);
                imagens++;
            }
            catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException)
            {
                r.Add(new AchadoRegra("Arquivo", Relativo(projectDir, arq), NivelRegra.Aviso, "não abre", "imagem válida", e.Message));
            }
        }

        if (dec.PacoteBytes is { } max && MaiorDisco(projectDir) is { } disco && disco.Length > max)
        {
            r.Add(new AchadoRegra("Pacote", Relativo(projectDir, disco.FullName), NivelRegra.Erro, $"{disco.Length} bytes", $"{max} bytes (declarado)", "Diminua vídeos e músicas."));
        }
        return new RelatorioRegras(ps2 ? "PS2" : "PS1", lim, declarou, imagens, r);
    }

    private static readonly string[] PastasDoDisco = ["output", "build"];

    private static string Relativo(string dir, string arq) => Path.GetRelativePath(dir, arq).Replace('\\', '/');

    private static FileInfo? MaiorDisco(string dir) =>
        PastasDoDisco.Select(p => Path.Combine(dir, p)).Where(Directory.Exists)
            .SelectMany(p => new DirectoryInfo(p).EnumerateFiles().Where(f => f.Extension.ToLowerInvariant() is ".bin" or ".iso"))
            .OrderByDescending(f => f.Length).FirstOrDefault();

    private static IEnumerable<(string Sala, long Tris)> SalasPs1(string dir, List<AchadoRegra> r)
    {
        string mundo = WorldFile.PathIn(dir);
        if (!File.Exists(mundo)) yield break;
        foreach (WorldRoomDef sala in WorldFile.Load(mundo).Rooms)
        {
            string cena = Path.Combine(dir, sala.Scene.Replace('/', Path.DirectorySeparatorChar));
            if (sala.Scene.Length == 0 || !File.Exists(cena)) continue;
            long tris = -1;
            try
            {
                tris = SceneFile.Load(cena).Sum(o => (long)o.Mesh.Triangles.Count);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or JsonException)
            {
                r.Add(new AchadoRegra("Arquivo", sala.Scene, NivelRegra.Aviso, "não abre", "cena válida", e.Message));
            }
            if (tris >= 0) yield return ($"Sala {sala.Id}: {sala.Name}", tris);
        }
    }

    private static List<(string Sala, long Tris)> SalasPs2(string dir, List<AchadoRegra> r)
    {
        var saida = new List<(string, long)>();
        try
        {
            var porNome = Ps2Orcamento.Modelos(dir).GroupBy(m => m.Nome).ToDictionary(g => g.Key, g => g.First().Vertices, StringComparer.Ordinal);
            foreach (SalaCena s in Ps2Cena.Ler(dir))
                saida.Add(($"Sala {s.Nome}", s.Objetos.Sum(o => porNome.TryGetValue(o.Modelo, out int v) ? (long)v : 0) / 3));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException)
        {
            r.Add(new AchadoRegra("Arquivo", Ps2Cena.Arquivo, NivelRegra.Aviso, "não abre", "cena válida", e.Message));
        }
        return saida;
    }

    private static void ConferirMapas2d(string dir, LimitesClassicos lim, RegrasDeclaradas dec, Action<string, string, long, long, int?, string, string> comparar, List<AchadoRegra> r)
    {
        string pasta = Path.Combine(dir, "assets", "mapas2d");
        if (!Directory.Exists(pasta)) return;
        foreach (string arq in Directory.EnumerateFiles(pasta, "*.json").OrderBy(x => x, StringComparer.Ordinal))
        {
            try
            {
                Mapa2d m = Mapa2d.Ler(arq);
                string fase = Path.GetFileNameWithoutExtension(arq);
                comparar("Sprites", fase, m.Objetos.Count, lim.Sprites, dec.SpritesTela, "objetos no mapa", "A conta é do mapa inteiro, o pior caso; o que está fora da tela não é desenhado.");
                // o bloco e as camadas: Mapa2d.Conferir já recusa o que passa (8, 16 ou 32 pixels; até 4 camadas)
            }
            catch (Exception e) when (e is IOException or InvalidDataException or JsonException)
            {
                r.Add(new AchadoRegra("Arquivo", Relativo(dir, arq), NivelRegra.Aviso, "não abre", "mapa válido", e.Message));
            }
        }
    }

    private static IEnumerable<(string Tipo, string Arq)> Imagens(string dir)
    {
        IEnumerable<string> Em(string relativo, string padrao, bool fundo = false)
        {
            string p = Path.Combine(dir, relativo);
            return Directory.Exists(p)
                ? Directory.EnumerateFiles(p, padrao, fundo ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly).OrderBy(x => x, StringComparer.Ordinal)
                : [];
        }
        // só o que vai para o jogo: assets/source e assets/textures/originais são a matéria-prima. O spr_NN.tim é gerado dos sprites
        foreach (string a in Em("assets/textures", "*.tim").Where(a => !Path.GetFileName(a).StartsWith("spr_", StringComparison.OrdinalIgnoreCase))) yield return ("Textura", a);
        foreach (string a in Em("assets/textures", "*.png")) yield return ("Textura", a);
        foreach (string a in Em("assets/ia", "*.png", true)) yield return ("Fonte IA", a);
        foreach (string a in Em("assets/sprites", "*.png", true)) yield return ("Sprite", a);
        foreach (string a in Em("assets/blocos", "*.png")) yield return ("Blocos", a);
    }

    private static void ConferirImagem(string dir, string tipo, string arq, LimitesClassicos lim, RegrasDeclaradas dec, Action<string, string, long, long, int?, string, string> comparar, List<AchadoRegra> r)
    {
        string alvo = Relativo(dir, arq);
        bool tim = arq.EndsWith(".tim", StringComparison.OrdinalIgnoreCase);
        int w, h;
        int[] argb;
        if (tim)
        {
            int bpp;
            (w, h, bpp, argb) = TextureLibrary.Decode(File.ReadAllBytes(arq));
            foreach (TextureRuleResult t in TextureRules.CheckTexture(w, h, bpp).Where(t => t.Level != TextureRuleLevel.Ok))
                r.Add(new AchadoRegra(RegraTim, alvo, t.Level == TextureRuleLevel.Erro ? NivelRegra.Erro : NivelRegra.Aviso, $"{w}×{h} {bpp} bits", "≤256, 4/8 bits, potência de 2", t.Message));
        }
        else
        {
            ImagemRgba im = ImagemRgba.Abrir(arq);
            (w, h, argb) = (im.Largura, im.Altura, ParaArgb(im));
        }

        var (gx, gy) = FatorDePrePixel(w, h, argb, tim ? 0 : ToleranciaPng);
        if (gx > 1 || gy > 1)
        {
            int nw = w / gx, nh = h / gy;
            r.Add(new AchadoRegra(RegraPrePixelada, alvo, NivelRegra.Aviso, $"{w}×{h} é {nw}×{nh} ampliada {gx}×{gy} vezes", "1×1",
                $"Gasta {w * h / Math.Max(1, nw * nh)} vezes a memória sem nenhum detalhe a mais: ps1cli regras reduzir (PNG), ou importe a original."));
        }

        int lado = Math.Max(w, h);
        if (tipo == "Textura") comparar("Textura", alvo, lado, lim.TexturaLado, dec.TexturaLado, "pixels de lado", "Reduza a textura.");
        if (tipo == "Sprite") comparar("Sprite", alvo, lado, lim.SpriteLado, dec.SpriteLado, "pixels de lado", "Reduza o quadro.");

        if (dec.CoresImagem is { } cores && tipo != "Fonte IA")
        {
            int n = argb.Where(c => (c >>> 24) != 0).Distinct().Count();
            if (n > cores) r.Add(new AchadoRegra("Cores", alvo, NivelRegra.Erro, $"{n} cores", $"{cores} (declarado)", "ps1cli sprite pixelar, ou importe com menos cores."));
        }

        if (tipo is "Sprite" or "Blocos")
        {
            int visiveis = argb.Count(c => (c >>> 24) != 0), meio = argb.Count(c => (c >>> 24) is > 0 and < 255);
            if (meio > 0 && dec.SemTranslucidez) r.Add(new AchadoRegra(RegraTranslucida, alvo, NivelRegra.Erro, $"{meio} pixels semitransparentes", "nenhum (declarado)", "ps1cli sprite alfa-duro."));
            else if (visiveis > 0 && meio > visiveis * TranslucidoAviso)
                r.Add(new AchadoRegra(RegraTranslucida, alvo, NivelRegra.Aviso, $"{meio} de {visiveis} pixels semitransparentes", $"{TranslucidoAviso:P0}",
                    "No jogo o sprite tem transparência de 1 bit: a borda suave vira serrilhado num limiar que você não escolheu. Aplique o alfa duro antes."));
        }
    }
}
