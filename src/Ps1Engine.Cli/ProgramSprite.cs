using System.Globalization;
using Ps1Engine.Core.Sprites;

namespace Ps1Engine.Cli;

public static partial class Program
{
    private const string UsoSprite = """
        Uso: ps1cli sprite <comando> ... (item 56b; os quadros prontos vão para assets/sprites/<nome>/, lidos pelo PS1 e pelo PS2)
          info <imagem>                                        tamanho, parte visível, alfa, cores, cor dos cantos
          recortar <entrada> <saida.png> [--tol 28] [--fundo RRGGBB] [--buracos]   tira o fundo liso e apara
          aparar <entrada> <saida.png> [--margem 0]
          encaixar <entrada> <saida.png> --tamanho LxA [--ancora centro|baixo|cima] [--suave]
          pixelar <entrada> <saida.png> --tamanho LxA [--cores 15] [--contorno]    pixel art numa paleta (15 = CLUT de 4 bits)
          paleta <entrada> <saida.png> --de <referencia.png> [--pontilhado]        usa só as cores da referência
          contorno <entrada> <saida.png>
          folha <saida.png> <quadro1> <quadro2> ... [--colunas N] [--espaco 0]
          fatiar <folha.png> <pasta> --quadro LxA [--espaco 0]
          animar <entrada> <pasta> [--n 4] [--tipo sobe|amassa|pisca]
          emendar <entrada> <saida.png> [--mistura 0.25]                          textura que repete sem costura
          repetir <entrada> <saida.png> [--n 3]
          previa <entrada> <saida.png> [--escala 4]
          projeto <pasta-do-projeto> <nome> <quadro1> ... [--tamanho LxA] [--cores 15] [--contorno] [--ancora baixo] [--fps 8] [--altura 1] [--modo cilindrico|esferico]
                    recorta, encaixa (ou pixela com --cores) e grava em assets/sprites/<nome>/ com o sprite.json
          render3d <modelo.glb> <pasta-do-projeto> <nome> [--direcoes 8|2] [--quadros 4] [--tamanho 32x48] [--cores 15|0] [--contorno]
                    [--anims parado,andar] [--elevacao 10] [--virar 0] [--fps 8] [--blender] [--separar]
                    item 56c: o Studio desenha o modelo em 8 direções (ou 2, de lado) com as animações dele, sem programa de
                    fora (com --blender, o Blender do PC desenha, como antes); grava
                    assets/sprites/<nome>_<animação>/ com as direções juntas (DT-340: d0 = de frente ... d7, ou direita e
                    esquerda; o jogo troca a direção pelo ângulo da câmera) e o <nome>_render3d.json; --separar grava uma
                    pasta por direção (<nome>_<animação>_<direção>), como antes
        """;

    /// <summary>ps1cli sprite ...: as ferramentas de sprite do item 56b (<see cref="SpriteFerramentas"/>).</summary>
    private static int ExecuteSprite(string[] args)
    {
        var flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "--buracos", "--suave", "--contorno", "--pontilhado", "--blender", "--separar" };
        var pos = new List<string>();
        var opt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var lig = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (flags.Contains(args[i])) lig.Add(args[i]);
            else if (args[i].StartsWith("--", StringComparison.Ordinal) && i + 1 < args.Length) opt[args[i]] = args[++i];
            else if (args[i].StartsWith("--", StringComparison.Ordinal))
            {
                Console.Error.WriteLine($"ERRO: falta o valor de {args[i]}");
                return 2;
            }
            else pos.Add(args[i]);
        }
        if (pos.Count == 0)
        {
            Console.Error.WriteLine(UsoSprite);
            return 2;
        }
        string cmd = pos[0].ToLowerInvariant();
        var a = pos.Skip(1).ToList();
        int Int(string nome, int padrao) => opt.TryGetValue(nome, out string? v) ? int.Parse(v, CultureInfo.InvariantCulture) : padrao;
        double Dbl(string nome, double padrao) => opt.TryGetValue(nome, out string? v) ? double.Parse(v, CultureInfo.InvariantCulture) : padrao;
        (int W, int H) Tam(string nome)
        {
            if (!opt.TryGetValue(nome, out string? v)) throw new ArgumentException($"falta {nome} LxA (ex.: {nome} 32x32)");
            string[] p = v.ToLowerInvariant().Split('x');
            if (p.Length != 2 || !int.TryParse(p[0], CultureInfo.InvariantCulture, out int w) || !int.TryParse(p[1], CultureInfo.InvariantCulture, out int h) || w <= 0 || h <= 0)
                throw new ArgumentException($"{nome} \"{v}\" não é LxA (ex.: 32x32)");
            return (w, h);
        }
        void Precisa(int n)
        {
            if (a.Count < n) throw new ArgumentException($"o comando {cmd} pede {n} caminho(s)");
        }
        void Gravou(ImagemRgba im, string arq) => Console.WriteLine($"[SPRITE OK] {arq} ({im.Largura}x{im.Altura})");
        try
        {
            switch (cmd)
            {
                case "info":
                    Precisa(1);
                    Console.WriteLine(SpriteFerramentas.Info(ImagemRgba.Abrir(a[0])));
                    return 0;
                case "recortar":
                {
                    Precisa(2);
                    (byte, byte, byte)? fundo = null;
                    if (opt.TryGetValue("--fundo", out string? hex))
                    {
                        hex = hex.TrimStart('#');
                        if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
                            throw new ArgumentException($"--fundo \"{hex}\" não é RRGGBB");
                        fundo = ((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
                    }
                    var r = SpriteFerramentas.Recortar(ImagemRgba.Abrir(a[0]), Int("--tol", 28), fundo, lig.Contains("--buracos"));
                    r.GravarPng(a[1]);
                    Gravou(r, a[1]);
                    return 0;
                }
                case "aparar":
                {
                    Precisa(2);
                    var r = SpriteFerramentas.Aparar(ImagemRgba.Abrir(a[0]), Int("--margem", 0));
                    r.GravarPng(a[1]);
                    Gravou(r, a[1]);
                    return 0;
                }
                case "encaixar":
                {
                    Precisa(2);
                    var (w, h) = Tam("--tamanho");
                    var r = SpriteFerramentas.Encaixar(ImagemRgba.Abrir(a[0]), w, h, opt.GetValueOrDefault("--ancora", "centro"), lig.Contains("--suave"));
                    r.GravarPng(a[1]);
                    Gravou(r, a[1]);
                    return 0;
                }
                case "pixelar":
                {
                    Precisa(2);
                    var (w, h) = Tam("--tamanho");
                    var r = SpriteFerramentas.Pixelar(ImagemRgba.Abrir(a[0]), w, h, Int("--cores", 15), lig.Contains("--contorno"));
                    r.GravarPng(a[1]);
                    Gravou(r, a[1]);
                    Console.WriteLine($"  {SpriteFerramentas.PaletaDe(r).Length} cores opacas");
                    return 0;
                }
                case "paleta":
                {
                    Precisa(2);
                    if (!opt.TryGetValue("--de", out string? refArq)) throw new ArgumentException("falta --de <referencia.png>");
                    var pal = SpriteFerramentas.PaletaDe(ImagemRgba.Abrir(refArq));
                    var r = SpriteFerramentas.AjustarPaleta(ImagemRgba.Abrir(a[0]), pal, lig.Contains("--pontilhado"));
                    r.GravarPng(a[1]);
                    Gravou(r, a[1]);
                    Console.WriteLine($"  paleta da referência: {pal.Length} cores");
                    return 0;
                }
                case "contorno":
                {
                    Precisa(2);
                    var r = SpriteFerramentas.Contorno(ImagemRgba.Abrir(a[0]));
                    r.GravarPng(a[1]);
                    Gravou(r, a[1]);
                    return 0;
                }
                case "folha":
                {
                    Precisa(2);
                    var quadros = a.Skip(1).Select(ImagemRgba.Abrir).ToList();
                    var r = SpriteFerramentas.Folha(quadros, opt.ContainsKey("--colunas") ? Int("--colunas", 0) : null, Int("--espaco", 0));
                    r.GravarPng(a[0]);
                    Gravou(r, a[0]);
                    return 0;
                }
                case "fatiar":
                {
                    Precisa(2);
                    var (w, h) = Tam("--quadro");
                    var quadros = SpriteFerramentas.Fatiar(ImagemRgba.Abrir(a[0]), w, h, Int("--espaco", 0));
                    for (int i = 0; i < quadros.Count; i++) quadros[i].GravarPng(Path.Combine(a[1], $"quadro_{i:00}.png"));
                    Console.WriteLine($"[SPRITE OK] {quadros.Count} quadro(s) de {w}x{h} em {a[1]}");
                    return 0;
                }
                case "animar":
                {
                    Precisa(2);
                    var quadros = SpriteFerramentas.QuadrosSimples(ImagemRgba.Abrir(a[0]), Int("--n", 4), opt.GetValueOrDefault("--tipo", "sobe"));
                    for (int i = 0; i < quadros.Count; i++) quadros[i].GravarPng(Path.Combine(a[1], $"quadro_{i:00}.png"));
                    Console.WriteLine($"[SPRITE OK] {quadros.Count} quadro(s) em {a[1]}");
                    return 0;
                }
                case "emendar":
                {
                    Precisa(2);
                    var r = SpriteFerramentas.Emendar(ImagemRgba.Abrir(a[0]), Dbl("--mistura", 0.25));
                    r.GravarPng(a[1]);
                    Gravou(r, a[1]);
                    return 0;
                }
                case "repetir":
                {
                    Precisa(2);
                    var r = SpriteFerramentas.Repetir(ImagemRgba.Abrir(a[0]), Int("--n", 3));
                    r.GravarPng(a[1]);
                    Gravou(r, a[1]);
                    return 0;
                }
                case "previa":
                {
                    Precisa(2);
                    var r = SpriteFerramentas.Previa(ImagemRgba.Abrir(a[0]), Int("--escala", 4));
                    r.GravarPng(a[1]);
                    Gravou(r, a[1]);
                    return 0;
                }
                case "projeto":
                {
                    Precisa(3);
                    string proj = a[0], nome = a[1];
                    if (!Directory.Exists(proj)) throw new ArgumentException($"a pasta do projeto não existe: {proj}");
                    var quadros = new List<ImagemRgba>();
                    foreach (string arq in a.Skip(2))
                    {
                        ImagemRgba q = SpriteFerramentas.Recortar(ImagemRgba.Abrir(arq), Int("--tol", 28));
                        if (opt.ContainsKey("--tamanho"))
                        {
                            var (w, h) = Tam("--tamanho");
                            q = opt.ContainsKey("--cores")
                                ? SpriteFerramentas.Pixelar(q, w, h, Int("--cores", 15), lig.Contains("--contorno"))
                                : SpriteFerramentas.Encaixar(q, w, h, opt.GetValueOrDefault("--ancora", "baixo"));
                        }
                        quadros.Add(q);
                    }
                    var info = new SpriteInfo
                    {
                        Fps = Int("--fps", 8),
                        Altura = (float)Dbl("--altura", 1.0),
                        Modo = opt.GetValueOrDefault("--modo", "cilindrico"),
                    };
                    var avisos = new List<string>();
                    string pasta = SpriteFerramentas.GravarNoProjeto(proj, nome, quadros, info);
                    SpriteInfo.Ler(pasta, avisos);
                    foreach (string av in avisos) Console.WriteLine("  ! " + av);
                    Console.WriteLine($"[SPRITE OK] {quadros.Count} quadro(s) em {pasta}; o próximo build do PS1 (ps1cli build) ou do PS2 (ps1cli ps2 build) monta o atlas");
                    return 0;
                }
                case "render3d":
                {
                    Precisa(3);
                    var (w, h) = opt.ContainsKey("--tamanho") ? Tam("--tamanho") : (32, 48);
                    int cores = Int("--cores", 15);
                    var o3 = new Render3dOpcoes(Int("--direcoes", 8), Int("--quadros", 4), w, h, cores > 0 ? cores : null, lig.Contains("--contorno"),
                        opt.TryGetValue("--anims", out string? an) ? an.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : null,
                        (float)Dbl("--elevacao", 10), (float)Dbl("--virar", 0), Int("--fps", 8), lig.Contains("--separar"));
                    // 22/10: o desenho é o do próprio Studio (SpriteDesenho3d, sem programa de fora); --blender usa o Blender
                    List<Render3dSprite> feitos;
                    try
                    {
                        if (lig.Contains("--blender"))
                        {
                            string raiz = RepoRoot() ?? throw new ArgumentException("rode dentro do repositório (o script do Blender fica em tools/sprites)");
                            Console.WriteLine("Desenhando pelo Blender (sem janela)...");
                            feitos = SpriteRender3d.Gerar(a[0], a[1], a[2], o3, raiz, l => Console.WriteLine("  " + l));
                        }
                        else
                        {
                            Console.WriteLine("Desenhando no Studio (sem o Blender)...");
                            feitos = SpriteDesenho3d.Gerar(a[0], a[1], a[2], o3, l => Console.WriteLine("  " + l));
                        }
                    }
                    catch (InvalidOperationException ex)
                    {
                        Console.Error.WriteLine("ERRO: " + ex.Message);
                        return 1;
                    }
                    foreach (Render3dSprite f in feitos) Console.WriteLine($"  {Path.GetFileName(f.Pasta)}: {f.Quadros} quadro(s), {(f.Direcao.Contains(',', StringComparison.Ordinal) ? "direções " + f.Direcao : $"câmera a {f.Angulo:0} graus")}");
                    int pastas = Directory.GetDirectories(Path.Combine(a[1], "assets", "sprites")).Count(d => Directory.GetFiles(d, "*.png").Length > 0);
                    if (pastas > Ps1Sprites.MaxAtlas)
                        Console.WriteLine($"  ! o projeto tem {pastas} sprites: o PS1 e o PS2 aceitam até {Ps1Sprites.MaxAtlas} atlas por jogo e os de sobra ficam de fora no build (DT-340); use menos animações (--anims)");
                    Console.WriteLine($"[SPRITE OK] {feitos.Count} sprite(s) em {Path.Combine(a[1], "assets", "sprites")}; o próximo build do PS1 ou do PS2 monta os atlas");
                    return 0;
                }
                default:
                    Console.Error.WriteLine($"Comando desconhecido: sprite {cmd}");
                    Console.Error.WriteLine(UsoSprite);
                    return 2;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or IOException or FormatException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }
}
