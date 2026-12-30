using System.Text.Json;
using Ps1Engine.Core.Audio;
using Ps1Engine.Cli.Contracts;
using Ps1Engine.Core.Assets.Audio;
using Ps1Engine.Core.Assets.Compilers;
using Ps1Engine.Core.Assets.Model;
using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;

namespace Ps1Engine.Cli;

public static partial class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static int Main(string[] args)
    {
        bool isJson = args.Any(a => a.Equals("--json", StringComparison.OrdinalIgnoreCase));
        if (isJson) Console.OutputEncoding = new System.Text.UTF8Encoding(false); // JSON para outro programa ler: sempre UTF-8
        List<string> filteredArgs = args.Where(a => !a.Equals("--json", StringComparison.OrdinalIgnoreCase)).ToList();

        if (filteredArgs.Count == 0 || filteredArgs[0].Equals("help", StringComparison.OrdinalIgnoreCase))
        {
            return ExecuteHelp(isJson);
        }

        string command = filteredArgs[0].ToLowerInvariant();
        return command switch
        {
            "version" => ExecuteVersion(isJson),
            "status" => ExecuteStatus(isJson),
            "toolchain" => ExecuteToolchain(filteredArgs.Skip(1).ToArray(), isJson),
            "convert" => ExecuteConvert(filteredArgs.Skip(1).ToArray(), isJson),
            "build" => ExecuteBuild(filteredArgs.Skip(1).ToArray(), isJson),
            "assets" => ExecuteAssets(filteredArgs.Skip(1).ToArray(), isJson),
            "alinhar" => ExecuteAlinhar(filteredArgs.Skip(1).ToArray()),
            "new" => ExecuteNew(filteredArgs.Skip(1).ToArray()),
            "samplers" => ExecuteSamplers(filteredArgs.Skip(1).ToArray()),
            "texturas" => ExecuteTexturePacks(filteredArgs.Skip(1).ToArray()),
            "luz" => ExecuteLuz(filteredArgs.Skip(1).ToArray()),
            "volume" => ExecuteVolume(filteredArgs.Skip(1).ToArray()),
            "idioma" => ExecuteIdioma(filteredArgs.Skip(1).ToArray()),
            "run" => ExecuteRun(filteredArgs.Skip(1).ToArray(), isJson),
            "describe" => ExecuteDescribe(filteredArgs.Skip(1).ToArray(), isJson),
            "vivo" => ExecuteLive(filteredArgs.Skip(1).ToArray(), isJson),
            "pilha" => ExecuteStack(filteredArgs.Skip(1).ToArray(), isJson),
            "ram" => ExecuteRam(filteredArgs.Skip(1).ToArray()),
            "console-teste" => ExecuteConsoleTeste(filteredArgs.Skip(1).ToArray()),
            "animacoes" => ExecuteUpdateClips(filteredArgs.Skip(1).ToArray(), isJson),
            "fita" => ExecuteTape(filteredArgs.Skip(1).ToArray(), isJson),
            "ps2" => ExecutePs2(filteredArgs.Skip(1).ToArray(), isJson),
            "ia" => ExecuteIa(filteredArgs.Skip(1).ToArray()),
            "editor" => ExecuteEditor(filteredArgs.Skip(1).ToArray()),
            "nos" => ExecuteNos(filteredArgs.Skip(1).ToArray()),
            "porta" => ExecutePorta(filteredArgs.Skip(1).ToArray()),
            "prova" => ExecuteProva(filteredArgs.Skip(1).ToArray()),
            "simular" => ExecuteSimular(filteredArgs.Skip(1).ToArray()),
            "icone" => ExecuteIcone(filteredArgs.Skip(1).ToArray()),
            "sprite" => ExecuteSprite(filteredArgs.Skip(1).ToArray()),
            "regras" => ExecuteRegras(filteredArgs.Skip(1).ToArray(), isJson),
            "orcamento" => ExecuteOrcamento(filteredArgs.Skip(1).ToArray()),
            "linguagens" => ExecuteLinguagens(filteredArgs.Skip(1).ToArray()),
            "codigo" => ExecuteCodigo(filteredArgs.Skip(1).ToArray()),
            "pista" => ExecutePista(filteredArgs.Skip(1).ToArray()),
            "biblioteca" => ExecuteBiblioteca(filteredArgs.Skip(1).ToArray()),
            "jogo2d" => ExecuteJogo2d(filteredArgs.Skip(1).ToArray()),
            "manual" => ExecuteManual(filteredArgs.Skip(1).ToArray()),
            "vitrine" => ExecuteVitrine(filteredArgs.Skip(1).ToArray()),
            "filme3d" => ExecuteFilme3d(filteredArgs.Skip(1).ToArray()),
            "discos" => ExecuteDiscos(filteredArgs.Skip(1).ToArray()),
            "popstarter" => ExecutePopstarter(filteredArgs.Skip(1).ToArray()),
            "atualizar-engine" => ExecuteAtualizarEngine(filteredArgs.Skip(1).ToArray(), ps2: false),
            _ => ExecuteUnknown(command, isJson)
        };
    }

    /// <summary>ps1cli new &lt;nome&gt; [--modelo referencia|casa|2d]: projeto novo em projects/&lt;nome&gt; (nunca sobrescreve).</summary>
    private static int ExecuteNew(string[] args)
    {
        string? name = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        int mi = Array.FindIndex(args, a => a.Equals("--modelo", StringComparison.OrdinalIgnoreCase));
        string model = mi >= 0 && mi + 1 < args.Length ? args[mi + 1].ToLowerInvariant() : "referencia";
        if (name == null || (mi >= 0 && mi + 1 < args.Length && name == args[mi + 1]))
        {
            Console.Error.WriteLine("Uso: ps1cli new <nome> [--modelo referencia|casa|2d]");
            return 2;
        }
        Ps1Engine.Core.Build.ProjectStarter starter = model switch
        {
            "casa" => Ps1Engine.Core.Build.ProjectStarter.CasaFechada,
            "2d" => Ps1Engine.Core.Build.ProjectStarter.Jogo2d,
            "referencia" => Ps1Engine.Core.Build.ProjectStarter.Referencia,
            _ => (Ps1Engine.Core.Build.ProjectStarter)(-1),
        };
        if ((int)starter < 0)
        {
            Console.Error.WriteLine($"Modelo desconhecido: {model} (use referencia, casa ou 2d).");
            return 2;
        }
        string? root = FindWorkspaceRoot(Directory.GetCurrentDirectory());
        if (root == null)
        {
            Console.Error.WriteLine("Rode dentro do repositório (a pasta com projects/ e sdk/).");
            return 2;
        }
        try
        {
            string dir = Ps1Engine.Core.Build.ProjectTemplate.Create(root, name, starter);
            Console.WriteLine($"[NOVO OK] {dir} (modelo: {model}). Próximos passos: ps1cli build {Path.GetRelativePath(root, dir)}");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }

    /// <summary>
    /// ps1cli samplers simular|organizar|desfazer|listar [--origem pasta] [--destino pasta]: a biblioteca de samplers
    /// (padrão: DocumentaçãoExterna/sounds/samples → biblioteca/samplers, fora do git).
    /// </summary>
    private static int ExecuteSamplers(string[] args)
    {
        string? Opt(string name)
        {
            int i = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        string action = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal))?.ToLowerInvariant() ?? "listar";
        string? root = FindWorkspaceRoot(Directory.GetCurrentDirectory());
        if (root == null)
        {
            Console.Error.WriteLine("Rode dentro do repositório (a pasta com projects/ e sdk/).");
            return 2;
        }
        string source = Opt("--origem") ?? SamplerLibrary.FindSource(root) ?? Path.Combine(root, "DocumentaçãoExterna", "sounds", "samples");
        string dest = Opt("--destino") ?? Path.Combine(root, "biblioteca", "samplers");
        try
        {
            switch (action)
            {
                case "simular":
                {
                    if (!Directory.Exists(source))
                    {
                        Console.Error.WriteLine($"Origem não encontrada: {source}");
                        return 1;
                    }
                    var plan = SamplerLibrary.Plan(source);
                    Console.WriteLine($"[SIMULAR] {plan.Count} arquivos iriam de {source} para {dest}:");
                    foreach (var g in plan.GroupBy(p => p.ToRelative.Split('/')[0]).OrderByDescending(g => g.Count()))
                    {
                        Console.WriteLine($"  {g.Key}: {g.Count(p => p.ToRelative.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))} WAV");
                    }
                    foreach (var p in plan.Where((_, i) => i % Math.Max(1, plan.Count / 25) == 0).Take(25)) Console.WriteLine($"    {p.ToRelative}");
                    return 0;
                }
                case "organizar":
                {
                    if (!Directory.Exists(source))
                    {
                        Console.Error.WriteLine($"Origem não encontrada: {source}");
                        return 1;
                    }
                    SamplerOrganizeResult r = SamplerLibrary.Organize(source, dest);
                    foreach (string l in r.Log) Console.WriteLine(l);
                    Console.WriteLine($"[SAMPLERS OK] {r.Catalog.Count} amostras no catálogo ({Path.Combine(dest, SamplerLibrary.CatalogName)}). Desfazer: ps1cli samplers desfazer");
                    return 0;
                }
                case "desfazer":
                {
                    int n = SamplerLibrary.Undo(dest);
                    Console.WriteLine($"[DESFEITO] {n} arquivos voltaram para a origem.");
                    return 0;
                }
                case "listar":
                {
                    List<SamplerSample> cat = SamplerLibrary.Scan(dest);
                    if (cat.Count == 0)
                    {
                        Console.WriteLine($"Nenhuma amostra em {dest}. Organize antes: ps1cli samplers organizar");
                        return 1;
                    }
                    Console.WriteLine($"{cat.Count} amostras em {dest}:");
                    foreach (var g in cat.GroupBy(s => s.Category).OrderByDescending(g => g.Count()))
                    {
                        Console.WriteLine($"  {g.Key}: {g.Count()} ({string.Join(", ", g.GroupBy(s => s.Sampler).Select(x => $"{x.Key} {x.Count()}"))})");
                    }
                    foreach (var g in cat.GroupBy(s => s.Usage).OrderByDescending(g => g.Count())) Console.WriteLine($"  uso: {g.Key}: {g.Count()}");
                    foreach (var g in cat.GroupBy(s => s.Style).OrderByDescending(g => g.Count())) Console.WriteLine($"  estilo: {g.Key}: {g.Count()}");
                    return 0;
                }
                default:
                    Console.Error.WriteLine("Uso: ps1cli samplers simular|organizar|desfazer|listar [--origem pasta] [--destino pasta]");
                    return 2;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }

    /// <summary>ps1cli texturas pacotes|gerar-pacotes: os pacotes de texturas livres (CC0) em tools/texture_packs.</summary>
    /// <summary>
    /// A5: ps1cli luz &lt;projeto&gt; [ligar|desligar] [--raios N] [--rebatimentos N] [--extra N]: liga ou desliga a luz
    /// assada no rooms.json ("luzAssada", só esse campo muda) e refaz o mundo, mostrando o relatório de cada sala.
    /// </summary>
    /// <summary>F8: <c>ps1cli volume &lt;projeto&gt;</c>: o pico e o RMS de cada som (PS1 ou PS2) e os avisos; sai com 0 sempre (só aviso).</summary>
    private static int ExecuteVolume(string[] args)
    {
        if (args.Length == 0 || !Directory.Exists(args[0]))
        {
            Console.Error.WriteLine("Uso: ps1cli volume <pasta do projeto>");
            return 2;
        }
        List<VolumeSom> sons = ConferenciaVolume.Conferir(Path.GetFullPath(args[0]));
        foreach (VolumeSom s in sons)
            Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"  {(s.Aviso == null ? "ok" : "!!")} {s.Arquivo}: pico {s.PicoDb:0.0} dB, RMS {s.RmsDb:0.0} dB{(s.Aviso == null ? "" : " - " + s.Aviso)}"));
        int avisos = sons.Count(s => s.Aviso != null);
        Console.WriteLine($"[VOLUME] {sons.Count} sons, {avisos} com aviso (pico até -1 dB, RMS perto de -16 dB; nada foi mudado)");
        return 0;
    }

    private static int ExecuteLuz(string[] args)
    {
        if (args.Length < 1)
        {
            Console.Error.WriteLine("Uso: ps1cli luz <projeto> [ligar|desligar] [--raios N] [--rebatimentos N] [--extra N]");
            return 2;
        }
        string proj = Path.GetFullPath(args[0]);
        string mundo = Path.Combine(proj, Ps1Engine.Core.World.WorldFile.FileName);
        if (!File.Exists(mundo))
        {
            Console.Error.WriteLine($"{mundo} não existe.");
            return 1;
        }
        var raiz = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(mundo))!.AsObject();
        var la = raiz["luzAssada"] as System.Text.Json.Nodes.JsonObject ?? new System.Text.Json.Nodes.JsonObject();
        raiz["luzAssada"] = la;
        string? Opt(string n) => Array.IndexOf(args, n) is int i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        if (args.Contains("ligar")) la["ligada"] = true;
        if (args.Contains("desligar")) la["ligada"] = false;
        if (Opt("--raios") is { } r) la["raios"] = int.Parse(r, System.Globalization.CultureInfo.InvariantCulture);
        if (Opt("--rebatimentos") is { } b) la["rebatimentos"] = int.Parse(b, System.Globalization.CultureInfo.InvariantCulture);
        if (Opt("--extra") is { } x) la["extraMax"] = int.Parse(x, System.Globalization.CultureInfo.InvariantCulture);
        File.WriteAllText(mundo, raiz.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
        bool ligada = la["ligada"]?.GetValue<bool>() ?? false;
        Console.WriteLine($"[LUZ] luz assada {(ligada ? "ligada" : "desligada")} em {Path.GetFileName(proj)}; refazendo o mundo...");
        Ps1Engine.Core.World.WorldBuildResult? res = Ps1Engine.Core.World.WorldBuilder.BuildIfPresent(proj);
        if (res == null) return 1;
        foreach (string l in res.Log.Where(l => l.Contains("luz", StringComparison.OrdinalIgnoreCase) || l.Contains("subdivis", StringComparison.OrdinalIgnoreCase)))
            Console.WriteLine("  " + l);
        foreach (string p in res.Problems) Console.WriteLine("  [PROBLEMA] " + p);
        return res.Ok ? 0 : 1;
    }

    private static int ExecuteTexturePacks(string[] args)
    {
        string action = args.FirstOrDefault()?.ToLowerInvariant() ?? "pacotes";
        string? root = FindWorkspaceRoot(Directory.GetCurrentDirectory());
        if (root == null)
        {
            Console.Error.WriteLine("Rode dentro do repositório (a pasta com projects/ e sdk/).");
            return 2;
        }
        try
        {
            if (action == "gerar-pacotes")
            {
                string docs = Path.Combine(root, "DocumentaçãoExterna");
                foreach (Ps1Engine.Core.Textures.TexturePackSpec spec in Ps1Engine.Core.Textures.TexturePacks.Specs)
                {
                    Ps1Engine.Core.Textures.TexturePack p = Ps1Engine.Core.Textures.TexturePacks.Build(spec, docs, root);
                    Console.WriteLine($"[PACOTE] {p.Title}: {p.Textures.Count} texturas ({p.VramBytes / 1024.0:0.0} KB de VRAM se usar todas) em tools/texture_packs/{p.Id}");
                }
                return 0;
            }
            if (action == "gerar-pacotes-d")
            {
                // S4 (11/11/2026): os Tiny Texture Packs 1 e 2 da pasta "<LOCAL_TEXTURES_DIR>" (Screaming Brain
                // Studios, CC0: o License.txt de cada pasta) como pacotes de texturas da engine, em 64 px de 8 bits
                string pasta = args.Length > 1 ? args[1] : "";
                foreach (var (id, titulo, sub, prefixo) in new[]
                         {
                             ("tiny1", "Tiny Texture Pack 1", "Tiny Texture Pack 1/Texturas_128x128", "ja"),
                             ("tiny2", "Tiny Texture Pack 2", "Tiny Texture Pack 2/Texturas_128x128", "kb"),
                         })
                {
                    var spec = new Ps1Engine.Core.Textures.TexturePackSpec(id, titulo, "Screaming Brain Studios", sub, "License.txt", prefixo, 64, true,
                        f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase),
                        f => (Path.GetFileName(Path.GetDirectoryName(f)) + " " + Path.GetFileNameWithoutExtension(f)).Replace('_', ' ').ToLowerInvariant());
                    Ps1Engine.Core.Textures.TexturePack p = Ps1Engine.Core.Textures.TexturePacks.Build(spec, pasta, root);
                    Console.WriteLine($"[PACOTE] {p.Title}: {p.Textures.Count} texturas ({p.VramBytes / 1024.0:0.0} KB de VRAM se usar todas) em tools/texture_packs/{p.Id}");
                }
                return 0;
            }
            if (action == "gerar-padrao")
            {
                // item 9 do pedido 2: as texturas padrão do Studio, feitas por código próprio (ruído periódico)
                Ps1Engine.Core.Textures.TexturePack p = Ps1Engine.Core.Textures.TexturasPadrao.GerarPacote(root);
                foreach (Ps1Engine.Core.Textures.TexturaPadraoDef d in Ps1Engine.Core.Textures.TexturasPadrao.Todas)
                {
                    float emenda = Ps1Engine.Core.Textures.TexturasPadrao.Emenda(Ps1Engine.Core.Textures.TexturasPadrao.Gerar(d), d.Lado);
                    Console.WriteLine(System.FormattableString.Invariant($"[TEXTURA] {d.Nome} {d.Rotulo}: {d.Lado}x{d.Lado}, {d.Bits} bits, emenda {emenda:0.00}"));
                }
                Console.WriteLine($"[PACOTE] {p.Title}: {p.Textures.Count} texturas ({p.VramBytes / 1024.0:0.0} KB de VRAM se usar todas) em tools/texture_packs/{p.Id}");
                return 0;
            }
            if (action == "pacotes")
            {
                foreach (Ps1Engine.Core.Textures.TexturePack p in Ps1Engine.Core.Textures.TexturePacks.List(root))
                {
                    Console.WriteLine($"{p.Id}: {p.Title} ({p.Author}, {p.License}) — {p.Textures.Count} texturas, {p.VramBytes / 1024.0:0.0} KB de VRAM se usar todas");
                }
                return 0;
            }
            if (action == "paleta-sala")
            {
                // B1: ps1cli texturas paleta-sala <projeto> [nome tex1 tex2 ... [--cores 16|256] [--dither fs|ordenado|nenhum]]
                // sem nomes: refaz os grupos do paletas.json; com nomes: cria/troca o grupo e aplica
                if (args.Length < 2)
                {
                    Console.Error.WriteLine("Uso: ps1cli texturas paleta-sala <projeto> [grupo tex1 tex2 ... [--cores 16|256] [--dither fs|ordenado|nenhum]]");
                    return 2;
                }
                string proj = Path.GetFullPath(args[1]);
                var grupos = Ps1Engine.Core.Textures.PaletaDaSala.Ler(proj);
                var livres = args.Skip(2).ToList();
                string? Opt(string n)
                {
                    int i = livres.IndexOf(n);
                    if (i < 0 || i + 1 >= livres.Count) return null;
                    string v = livres[i + 1];
                    livres.RemoveRange(i, 2);
                    return v;
                }
                string? cores = Opt("--cores"), dither = Opt("--dither"), relevo = Opt("--relevo");
                if (livres.Count > 0)
                {
                    if (livres.Count < 2)
                    {
                        Console.Error.WriteLine("Dê o nome do grupo e pelo menos uma textura.");
                        return 2;
                    }
                    var g = new Ps1Engine.Core.Textures.PaletaGrupo
                    {
                        Nome = livres[0], Texturas = livres.Skip(1).ToList(),
                        Cores = cores != null ? int.Parse(cores, System.Globalization.CultureInfo.InvariantCulture) : 256, Dither = dither ?? "fs",
                        Relevo = relevo != null ? float.Parse(relevo, System.Globalization.CultureInfo.InvariantCulture) : 0f
                    };
                    grupos.RemoveAll(x => x.Nome == g.Nome);
                    foreach (var outro in grupos)
                    {
                        if (outro.Texturas.Intersect(g.Texturas).FirstOrDefault() is { } repetida)
                        {
                            Console.Error.WriteLine($"A textura {repetida} já está no grupo {outro.Nome} (uma textura, uma paleta).");
                            return 2;
                        }
                    }
                    grupos.Add(g);
                    Ps1Engine.Core.Textures.PaletaDaSala.Gravar(proj, grupos);
                }
                if (grupos.Count == 0)
                {
                    Console.Error.WriteLine("O projeto não tem grupos de paleta (assets/textures/paletas.json).");
                    return 1;
                }
                foreach (var g in grupos)
                {
                    foreach (string l in Ps1Engine.Core.Textures.PaletaDaSala.Aplicar(proj, g)) Console.WriteLine(l);
                }
                return 0;
            }
            if (action == "variantes")
            {
                // B3: ps1cli texturas variantes <projeto> [textura regra1 regra2 ...] — sem textura: refaz todas do variantes.json
                if (args.Length < 2)
                {
                    Console.Error.WriteLine("Uso: ps1cli texturas variantes <projeto> [textura regra1 regra2 ...]  (regras: " +
                        string.Join(", ", Ps1Engine.Core.Textures.VariantesDePaleta.Regras.Select(r => r.Nome)) + ")");
                    return 2;
                }
                string proj = Path.GetFullPath(args[1]);
                var tabela = Ps1Engine.Core.Textures.VariantesDePaleta.Ler(proj);
                if (args.Length >= 3)
                {
                    tabela[args[2]] = args.Skip(3).ToList();
                    if (tabela[args[2]].Count == 0) tabela.Remove(args[2]);
                    // sem regras: a textura volta a ter só a paleta original (a 1ª linha)
                    if (!tabela.ContainsKey(args[2])) Ps1Engine.Core.Textures.VariantesDePaleta.AplicarNaTextura(proj, args[2], []);
                    Ps1Engine.Core.Textures.VariantesDePaleta.Gravar(proj, tabela);
                }
                Console.WriteLine($"[VARIANTES] {tabela.Count} textura(s) com variantes de paleta");
                foreach (string l in Ps1Engine.Core.Textures.VariantesDePaleta.AplicarTodas(proj)) Console.WriteLine(l);
                return 0;
            }
            if (action == "relevo")
            {
                // B6: ps1cli texturas relevo <projeto> <textura> [--forca 0.4] (a textura num grupo de paleta: use o
                // --relevo do paleta-sala, que aplica antes da paleta comum)
                if (args.Length < 3)
                {
                    Console.Error.WriteLine("Uso: ps1cli texturas relevo <projeto> <textura> [--forca 0.4]");
                    return 2;
                }
                string proj = Path.GetFullPath(args[1]);
                int fi = Array.IndexOf(args, "--forca");
                float forca = fi >= 0 && fi + 1 < args.Length ? float.Parse(args[fi + 1], System.Globalization.CultureInfo.InvariantCulture) : 0.4f;
                if (Ps1Engine.Core.Textures.PaletaDaSala.Ler(proj).FirstOrDefault(g => g.Texturas.Contains(args[2])) is { } grupo)
                {
                    Console.Error.WriteLine($"A textura {args[2]} está no grupo de paleta {grupo.Nome}: use ps1cli texturas paleta-sala {args[1]} {grupo.Nome} {string.Join(' ', grupo.Texturas)} --relevo {forca.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
                    return 2;
                }
                Console.WriteLine(Ps1Engine.Core.Textures.RelevoPintado.AplicarNaTextura(proj, args[2], forca));
                return 0;
            }
            if (action == "faixas")
            {
                // B4/B6: ps1cli texturas faixas <projeto> <nome> img1.png:altura img2.png:altura ... [--largura 128]
                if (args.Length < 4)
                {
                    Console.Error.WriteLine("Uso: ps1cli texturas faixas <projeto> <nome> imagem.png:altura ... [--largura 128]");
                    return 2;
                }
                string proj = Path.GetFullPath(args[1]);
                int li = Array.IndexOf(args, "--largura");
                int largura = li >= 0 && li + 1 < args.Length ? int.Parse(args[li + 1], System.Globalization.CultureInfo.InvariantCulture) : 128;
                var tiras = new List<(string, Ps1Engine.Core.Assets.Textures.RgbaColor[], int, int, int)>();
                for (int i = 3; i < args.Length; i++)
                {
                    if (args[i] == "--largura") { i++; continue; }
                    int dp = args[i].LastIndexOf(':');
                    if (dp <= 1) throw new ArgumentException($"'{args[i]}': use imagem.png:altura (a altura da faixa em pixels).");
                    string img = args[i][..dp];
                    int alt = int.Parse(args[i][(dp + 1)..], System.Globalization.CultureInfo.InvariantCulture);
                    using var bmp = SkiaSharp.SKBitmap.Decode(img) ?? throw new ArgumentException($"'{img}' não abre como imagem.");
                    var px = new Ps1Engine.Core.Assets.Textures.RgbaColor[bmp.Width * bmp.Height];
                    for (int y = 0; y < bmp.Height; y++)
                        for (int x = 0; x < bmp.Width; x++)
                        {
                            SkiaSharp.SKColor c = bmp.GetPixel(x, y);
                            px[y * bmp.Width + x] = new Ps1Engine.Core.Assets.Textures.RgbaColor(c.Red, c.Green, c.Blue);
                        }
                    tiras.Add((Path.GetFileNameWithoutExtension(img), px, bmp.Width, bmp.Height, alt));
                }
                var faixas = Ps1Engine.Core.Textures.FaixasDeAcabamento.Montar(proj, args[2], largura, tiras);
                Console.WriteLine($"[FAIXAS] tex_{args[2]}.tim {largura}x{faixas[^1].Y1}: " + string.Join(", ", faixas.Select((f, i) => $"{i + 1} = {f.Nome} ({f.Y1 - f.Y0} px)")));
                return 0;
            }
            Console.Error.WriteLine("Uso: ps1cli texturas pacotes|gerar-pacotes|paleta-sala|variantes|faixas");
            return 2;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }

    /// <summary><c>ps1cli icone &lt;imagem&gt;</c> (item 47): grava o .ico do Studio; vale no próximo build.</summary>
    private static int ExecuteIcone(string[] args)
    {
        string? root = FindWorkspaceRoot(Directory.GetCurrentDirectory());
        if (args.Length < 1 || root == null)
        {
            Console.Error.WriteLine(root == null ? "ERRO: rode dentro da pasta do projeto do Studio." : "Uso: ps1cli icone <imagem.png> [--sem-fundo]");
            return 2;
        }
        try
        {
            byte[] ico = IconeApp.Gerar(File.ReadAllBytes(args[0]), args.Contains("--sem-fundo"));
            string destino = IconeApp.Destino(root);
            Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
            File.WriteAllBytes(destino, ico);
            Console.WriteLine($"[ICONE OK] {destino} ({ico.Length} bytes, {string.Join(", ", IconeApp.Tamanhos)} px): vale no próximo build do Studio.");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }

    private static string? FindWorkspaceRoot(string start)
    {
        for (DirectoryInfo? d = new(start); d != null; d = d.Parent)
        {
            if (Directory.Exists(Path.Combine(d.FullName, "projects")) && Directory.Exists(Path.Combine(d.FullName, "sdk"))) return d.FullName;
        }
        return null;
    }

    private static int ExecuteHelp(bool isJson)
    {
        if (isJson)
        {
            CliResponse<string[]> response = new()
            {
                Command = "help",
                Success = true,
                ExitCode = 0,
                Data = ["version", "status", "toolchain", "convert texture|audio|mesh", "assets [projeto]", "luz <projeto> [ligar|desligar]", "build [projeto]", "new <nome> [--modelo referencia|casa]", "samplers simular|organizar|desfazer|listar", "texturas pacotes|gerar-pacotes", "run [projeto] [--seconds N] [--until MARCADOR] [--sem-build]", "describe [projeto]", "vivo iniciar|atualizar|parar [projeto]", "pilha [projeto]", "animacoes [projeto]", "fita gravar|parar|repetir [projeto] [--fita arquivo]", "ps2 status|novo|build|run|realismo|blinn|modelos-padrao|lowpoly|world-bake|controles", "icone <imagem>", "discos [projeto]", "atualizar-engine <projeto> [--aplicar]", "help"]
            };
            Console.WriteLine(JsonSerializer.Serialize(response, JsonOptions));
            return 0;
        }

        Console.WriteLine("Vektor Engine CLI (ps1cli) - v3.0.0-dev");
        Console.WriteLine("Uso: ps1cli <comando> [opções] [--json]");
        Console.WriteLine("\nComandos disponíveis:");
        Console.WriteLine("  version          Exibe a versão e metadados da engine");
        Console.WriteLine("  status           Verifica integridade do workspace e orçamentos");
        Console.WriteLine("  toolchain check  Verifica disponibilidade dos compiladores MIPS");
        Console.WriteLine("  convert texture <in.bmp> <out.tim> [--bpp 4|8] [--dither fs|ordenado|nenhum]");
        Console.WriteLine("  convert audio <in.wav> <out.vag> [--laco <início> <fim>]   (amostras; o laço vai para múltiplos de 28)");
        Console.WriteLine("  convert mesh <in.obj> <out.tmd> [--scale 1024]");
        Console.WriteLine("  assets [projeto] Valida os assets e copia para cd/ASSETS (gera include/assets_cd_paths.h)");
        Console.WriteLine("  alinhar [projeto] [--aplicar]  Confere cada objeto e sprite das salas contra o chão (o terreno) e o apoio: o que flutua ou está enterrado; --aplicar assenta");
        Console.WriteLine("  build [projeto]  Compila de verdade (make all iso) e valida MAIN.EXE e a imagem de CD");
        Console.WriteLine("  new <nome> [--modelo referencia|casa]  Projeto novo em projects/<nome> (casa = jogo pronto: casa fechada)");
        Console.WriteLine("  run [projeto] [--seconds N] [--until MARCADOR] [--sem-build]  Compila, roda no DuckStation e lê os autotestes do TTY");
        Console.WriteLine("  describe [projeto] --json  Limites do PS1, formatos, arquivos, linguagens e a API C do jogo (para agentes de IA)");
        Console.WriteLine("  vivo iniciar|atualizar|parar [projeto]  Atualização ao vivo: o jogo no emulador recarrega a sala sem reiniciar");
        Console.WriteLine("  pilha [projeto]                         Pior caminho de pilha do último build (grafo do GCC) e a RAM livre");
        Console.WriteLine("  animacoes [projeto]                     Acrescenta aos personagens as animações novas do personagem pronto de que vieram (ex.: pular)");
        Console.WriteLine("  ps2 status|novo <nome>|build|run|realismo|blinn|modelos-padrao|lowpoly|world-bake|controles [projeto]  Engine de PS2: build, cockpit/PRT, Blinn+Bump, catálogo padrão (27 modelos), low-poly, chunks/PVS/HLOD e paridade controls.json");
        Console.WriteLine("  fita gravar|parar|repetir [projeto] [--fita arquivo]  Grava uma partida no DuckStation, repete sem janela e gera o gráfico por quadro");
        Console.WriteLine("  icone <imagem>   O ícone do Studio (PS1 e PS2; --sem-fundo tira o fundo liso de fora): a imagem vira src/Ps1Engine.Studio/Assets/app.ico (16, 32, 48 e 256 px)");
        Console.WriteLine("  discos [projeto]                        Multi-CD: um .bin/.cue por disco e o game.m3u (as salas dizem o disco no rooms.json)");
        Console.WriteLine("  atualizar-engine <projeto> [--aplicar]  Mostra (e com --aplicar copia) o código da engine de referência no projeto, sem tocar no que o build gera nem nos assets (ps2 atualizar-engine: o mesmo no PS2)");
        Console.WriteLine("  help             Exibe esta mensagem de ajuda");
        return 0;
    }

    private static int ExecuteVersion(bool isJson)
    {
        var versionData = new
        {
            Version = "3.0.0-dev",
            Engine = "Vektor Engine",
            TargetPlatforms = new[] { "PlayStation1" },
            Architecture = "MIPS R3000A",
            Arithmetic = "Q16.16 Fixed Point Deterministic"
        };

        if (isJson)
        {
            CliResponse<object> response = new()
            {
                Command = "version",
                Success = true,
                ExitCode = 0,
                Data = versionData
            };
            Console.WriteLine(JsonSerializer.Serialize(response, JsonOptions));
            return 0;
        }

        Console.WriteLine($"Versão: {versionData.Version}");
        Console.WriteLine($"Engine: {versionData.Engine}");
        Console.WriteLine($"Aritmética: {versionData.Arithmetic}");
        return 0;
    }

    private static int ExecuteStatus(bool isJson)
    {
        HardwareTelemetry telemetry = new()
        {
            RamUsedBytes = 0,
            RamMaxBytes = EngineConstants.Ps1RamMaxBytes,
            VramTexturesUsedBytes = 0,
            VramMaxBytes = EngineConstants.Ps1VramMaxBytes,
            ActivePolyCount = 0,
            MaxRecommendedPolys = 1800
        };

        if (isJson)
        {
            CliResponse<string> response = new()
            {
                Command = "status",
                Success = true,
                Target = "PlayStation1",
                ExitCode = 0,
                Data = "Workspace inicializado com sucesso. Fase 1 ativa.",
                Telemetry = telemetry
            };
            Console.WriteLine(JsonSerializer.Serialize(response, JsonOptions));
            return 0;
        }

        Console.WriteLine("[STATUS DO PROJETO] - Vektor Engine");
        Console.WriteLine($"PS1 RAM Max: {EngineConstants.Ps1RamMaxBytes / 1024} KB");
        Console.WriteLine($"PS1 VRAM Max: {EngineConstants.Ps1VramMaxBytes / 1024} KB");
        return 0;
    }

    private static int ExecuteToolchain(string[] subArgs, bool isJson)
    {
        _ = subArgs;
        Ps1ToolchainReport report = new ToolchainManager().CheckPs1();
        var tools = report.All.Select(t => new { t.Name, t.Path, t.Version, t.Problem, t.Ok }).ToList();

        if (isJson)
        {
            CliResponse<object> response = new()
            {
                Command = "toolchain",
                Success = report.Ready,
                Target = "PlayStation1",
                ExitCode = report.Ready ? 0 : 1,
                Data = new { Ready = report.Ready, Tools = tools },
                Errors = report.All.Where(t => !t.Ok).Select(t => new CliDiagnosticError
                {
                    Code = "ERR_TOOLCHAIN_MISSING",
                    Message = $"{t.Name}: {t.Problem}",
                    Severity = "error",
                    FixSuggestion = "Instale a ferramenta ou ajuste o PATH (veja tools/env.ps1 e docs/MANUAL_DE_USO.md)."
                }).ToList()
            };
            Console.WriteLine(JsonSerializer.Serialize(response, JsonOptions));
            return report.Ready ? 0 : 1;
        }

        Console.WriteLine("[TOOLCHAIN PS1]");
        foreach (ToolInfo t in report.All)
        {
            Console.WriteLine(t.Ok ? $"  OK   {t.Name} {t.Version} ({t.Path})" : $"  FALTA {t.Name}: {t.Problem}");
        }
        Console.WriteLine("PS2: engine separada; veja: ps1cli ps2 status");
        return report.Ready ? 0 : 1;
    }

    private sealed record ConvertResult(string Kind, string Input, string Output, int OutputBytes, string Details);

    private static int ExecuteConvert(string[] subArgs, bool isJson)
    {
        const string usage = "Uso: ps1cli convert texture <in.bmp> <out.tim> [--bpp 4|8|16|24] [--dither fs|ordenado|nenhum] | tim2png <in.tim> <out.png> | audio <in.wav> <out.vag> | mesh <in.obj> <out.tmd> [--scale 1024]";
        if (subArgs.Length < 3)
        {
            return ConvertFailure(subArgs.Length > 0 ? subArgs[0] : "", "ERR_CONVERT_USAGE", "Argumentos insuficientes.", usage, isJson);
        }

        string kind = subArgs[0].ToLowerInvariant();
        string input = subArgs[1];
        string output = subArgs[2];
        string? Option(string name)
        {
            int i = Array.FindIndex(subArgs, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < subArgs.Length ? subArgs[i + 1] : null;
        }

        if (!File.Exists(input))
        {
            return ConvertFailure(kind, "ERR_CONVERT_INPUT_NOT_FOUND", $"Arquivo de entrada não encontrado: '{input}'.", "Verifique o caminho.", isJson);
        }

        try
        {
            byte[] bytes;
            string details;
            switch (kind)
            {
                case "texture":
                {
                    string bpp = Option("--bpp") ?? "4";
                    if (bpp is "16" or "24")
                    {
                        var (dw, dh, dpx) = BmpReader.Read(input);
                        bytes = TimTextureCompiler.CompileDirect(dw, dh, dpx, bpp == "24");
                        details = $"{dw}x{dh}, {bpp} bpp (cor direta, sem paleta)";
                        break;
                    }
                    TimBppMode mode = bpp switch
                    {
                        "4" => TimBppMode.Bpp4,
                        "8" => TimBppMode.Bpp8,
                        _ => throw new ArgumentException($"--bpp {bpp} inválido (use 4, 8, 16 ou 24).")
                    };
                    // --dither fs|ordenado|nenhum (B2): as cores fora da paleta espalhadas (fs, o padrão) ou em padrão fixo
                    string dt = Option("--dither") ?? "fs";
                    TimDither dither = dt switch
                    {
                        "fs" => TimDither.FloydSteinberg,
                        "ordenado" => TimDither.Ordenado,
                        "nenhum" => TimDither.Nenhum,
                        _ => throw new ArgumentException($"--dither {dt} inválido (use fs, ordenado ou nenhum).")
                    };
                    var (w, h, px) = BmpReader.Read(input);
                    bytes = TimTextureCompiler.Compile(w, h, px, mode, dither);
                    details = $"{w}x{h}, {bpp} bpp, dithering {dt}";
                    break;
                }
                case "audio":
                {
                    var (samples, rate) = WavReader.Read(input);
                    string nome = Path.GetFileNameWithoutExtension(output).ToUpperInvariant();
                    // --laco <início> <fim> em amostras: o som repete (os pontos vão para o múltiplo de 28 mais perto)
                    int li = Array.FindIndex(subArgs, a => a == "--laco");
                    if (li >= 0 && li + 2 < subArgs.Length)
                    {
                        var (vag, ini, fim) = VagAdpcmEncoder.EncodeLooped(samples, int.Parse(subArgs[li + 1], System.Globalization.CultureInfo.InvariantCulture),
                            int.Parse(subArgs[li + 2], System.Globalization.CultureInfo.InvariantCulture), rate, nome);
                        bytes = vag;
                        details = $"{samples.Length} amostras, {rate} Hz, laço {ini}..{fim} (múltiplos de 28, a emenda com rampa de 2 ms)";
                    }
                    else
                    {
                        bytes = VagAdpcmEncoder.Encode(VagAdpcmEncoder.WithEdgeRamps(samples, rate), rate, nome);
                        details = $"{samples.Length} amostras, {rate} Hz (rampa de 2 ms no começo e no fim)";
                    }
                    break;
                }
                case "mesh":
                {
                    int scale = int.Parse(Option("--scale") ?? "1024", System.Globalization.CultureInfo.InvariantCulture);
                    // OBJ, glTF/GLB, PLY ou TMD; eixos convertidos para o PS1 (Y para baixo), cor por face
                    bytes = MeshImporter.ToTmd(input, scale);
                    var info = TmdInfo.Read(bytes);
                    details = $"{info.Vertices} vértices, {info.Primitives} triângulos, escala {scale}";
                    break;
                }
                case "tim2png":
                {
                    // O caminho de volta (TIM -> PNG) e a ficha da TIM: posição na VRAM, TPAGE e CLUT ID como o runtime calcula
                    byte[] tim = File.ReadAllBytes(input);
                    var (tw, th, tb, argb) = Ps1Engine.Core.Textures.TextureLibrary.Decode(tim);
                    using var bmp = new SkiaSharp.SKBitmap(tw, th, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Unpremul);
                    for (int i = 0; i < argb.Length; i++) bmp.SetPixel(i % tw, i / tw, (SkiaSharp.SKColor)(uint)argb[i]);
                    using SkiaSharp.SKData png = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                    bytes = png.ToArray();
                    uint fl = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(tim.AsSpan(4));
                    int po = 8, cx = -1, cy = -1;
                    if ((fl & 8) != 0)
                    {
                        cx = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(tim.AsSpan(12));
                        cy = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(tim.AsSpan(14));
                        po += (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(tim.AsSpan(8));
                    }
                    int px = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(tim.AsSpan(po + 4));
                    int py = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(tim.AsSpan(po + 6));
                    int tp = tb switch { 4 => 0, 8 => 1, _ => 2 };
                    int tpage = (tp << 7) | ((py & 256) >> 4) | ((px & 1023) >> 6);
                    details = $"{tw}x{th}, {tb} bpp, imagem em VRAM ({px},{py}), TPAGE 0x{tpage:X4}" +
                              (cx >= 0 ? $", CLUT em ({cx},{cy}) id 0x{(cy << 6) | (cx >> 4):X4}" : ", sem CLUT");
                    break;
                }
                default:
                    return ConvertFailure(kind, "ERR_CONVERT_KIND", $"Tipo de conversão desconhecido: '{kind}'.", usage, isJson);
            }

            string? dir = Path.GetDirectoryName(Path.GetFullPath(output));
            if (dir != null)
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllBytes(output, bytes);
            var result = new ConvertResult(kind, input, output, bytes.Length, details);
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new CliResponse<ConvertResult>
                {
                    Command = $"convert {kind}", Success = true, Target = "PlayStation1", ExitCode = 0, Data = result
                }, JsonOptions));
            }
            else
            {
                Console.WriteLine($"[CONVERT {kind}] {input} -> {output} ({bytes.Length} bytes; {details})");
            }
            return 0;
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or ArgumentException or IOException)
        {
            return ConvertFailure(kind, "ERR_CONVERT_FAILED", ex.Message, usage, isJson);
        }
    }

    private static int ConvertFailure(string kind, string code, string message, string fix, bool isJson)
    {
        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new CliResponse<string>
            {
                Command = $"convert {kind}".TrimEnd(), Success = false, ExitCode = 2,
                Errors = [new CliDiagnosticError { Code = code, Message = message, Severity = "error", FixSuggestion = fix }]
            }, JsonOptions));
        }
        else
        {
            Console.Error.WriteLine($"ERRO ({code}): {message}");
            Console.Error.WriteLine(fix);
        }
        return 2;
    }

    private static int ExecuteBuild(string[] subArgs, bool isJson)
    {
        // --perfil desenvolvimento|certificacao|distribuicao: o que acontece quando um recurso passa do limite
        int pi = Array.FindIndex(subArgs, a => a.Equals("--perfil", StringComparison.OrdinalIgnoreCase));
        if (pi >= 0)
        {
            if (pi + 1 >= subArgs.Length || !Ps1Certification.TryParse(subArgs[pi + 1], out BuildProfile prof))
            {
                Console.Error.WriteLine("Uso: ps1cli build [projeto] [--perfil desenvolvimento|certificacao|distribuicao] [--final|--teste]");
                return 2;
            }
            Environment.SetEnvironmentVariable("PS1_BUILD_PROFILE", prof.ToString());
            subArgs = subArgs.Where((_, i) => i != pi && i != pi + 1).ToArray();
        }
        // --final: o disco do jogador, sem os autotestes (output/game_final.cue); --teste: o disco de análise, o mesmo jogo
        // final com o diário no cartão de memória (output/game_analise.cue)
        bool final = subArgs.Contains("--final", StringComparer.OrdinalIgnoreCase);
        bool teste = !final && subArgs.Contains("--teste", StringComparer.OrdinalIgnoreCase);
        subArgs = subArgs.Where(a => !a.Equals("--teste", StringComparison.OrdinalIgnoreCase) && !a.Equals("--final", StringComparison.OrdinalIgnoreCase)).ToArray();
        string? targetDir = subArgs.Length > 0 ? subArgs[0] : null;
        string? fitaAntes = Environment.GetEnvironmentVariable(Ps1ProjectBuilder.TapeModeVariable);
        if (teste || final) Environment.SetEnvironmentVariable(Ps1ProjectBuilder.TapeModeVariable, final ? "final" : "diario");
        Ps1BuildResult result;
        try
        {
            result = Ps1ProjectBuilder.BuildProject(targetDir, isJson ? null : Console.WriteLine);
        }
        finally
        {
            if (teste || final) Environment.SetEnvironmentVariable(Ps1ProjectBuilder.TapeModeVariable, fitaAntes);
        }

        HardwareTelemetry telemetry = new()
        {
            RamUsedBytes = result.TotalRamUsedBytes,
            RamMaxBytes = EngineConstants.Ps1RamMaxBytes,
            VramTexturesUsedBytes = 0,
            VramMaxBytes = EngineConstants.Ps1VramMaxBytes,
            ActivePolyCount = 0, // não medido no build (só em execução)
            MaxRecommendedPolys = 1800
        };

        if (isJson)
        {
            List<CliDiagnosticError> errors = result.Diagnostics.Where(d => d.Severity == "error")
                .Select(d => new CliDiagnosticError
                {
                    Code = "ERR_COMPILE",
                    File = d.File,
                    Line = d.Line,
                    Column = d.Column,
                    Message = d.Message,
                    Severity = "error",
                    FixSuggestion = "Corrija o erro indicado pelo GCC e rode o build de novo."
                }).ToList();
            if (errors.Count == 0)
            {
                errors.AddRange(result.Errors.Select(e => new CliDiagnosticError { Code = "ERR_BUILD", Message = e, Severity = "error" }));
            }

            CliResponse<Ps1BuildResult> response = new()
            {
                Command = "build",
                Success = result.Success,
                Target = "PlayStation1",
                ExitCode = result.Success ? 0 : 1,
                Data = result,
                Errors = result.Success ? [] : errors,
                Telemetry = telemetry
            };
            Console.WriteLine(JsonSerializer.Serialize(response, JsonOptions));
            return result.Success ? 0 : 1;
        }

        if (result.Success)
        {
            Console.WriteLine($"[BUILD OK] {result.ProjectPath} em {result.DurationMs} ms");
            Console.WriteLine($"  Executável: {result.ExePath} ({result.ExeSizeBytes} bytes)");
            Console.WriteLine($"  Imagem de CD: {result.BinPath} ({result.BinSizeBytes} bytes) / {result.CuePath}");
            Console.WriteLine($"  RAM do programa: {result.TotalRamUsedBytes / 1024} KB (do output.map)");
            Console.WriteLine($"  Avisos do compilador: {result.Diagnostics.Count(d => d.Severity == "warning")}");
            return 0;
        }

        Console.Error.WriteLine($"[BUILD FALHOU] {result.ProjectPath}");
        foreach (string err in result.Errors)
        {
            Console.Error.WriteLine($"  ✖ {err}");
        }
        return 1;
    }

    /// <summary>10/11/2026: o alinhador (World.Alinhador): lista o que flutua ou está enterrado nas salas; 1 se achou algo
    /// (sem --aplicar), 0 se está tudo apoiado ou se corrigiu.</summary>
    private static int ExecuteAlinhar(string[] subArgs)
    {
        bool aplicar = subArgs.Contains("--aplicar");
        string? alvo = subArgs.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        string dir;
        try
        {
            dir = Ps1ProjectBuilder.ResolveProjectDirectory(alvo);
        }
        catch (InvalidOperationException ex)
        {
            Console.Error.WriteLine($"ERRO: {ex.Message}");
            return 2;
        }
        List<Ps1Engine.Core.World.Alinhador.Achado> achados;
        try
        {
            achados = Ps1Engine.Core.World.Alinhador.Conferir(dir, aplicar);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine($"ERRO: {ex.Message}");
            return 2;
        }
        foreach (var a in achados) Console.WriteLine(a);
        int abertos = achados.Count(a => !a.Corrigido);
        Console.WriteLine(achados.Count == 0 ? "[ALINHAR OK] tudo apoiado no chão ou no apoio"
            : $"[ALINHAR] {achados.Count} achado(s), {achados.Count - abertos} corrigido(s), {abertos} aberto(s)");
        return abertos > 0 ? 1 : 0;
    }

    /// <summary>
    /// QH5 (12/11/2026): o orçamento por sala do jogo de PS1 numa tabela: por sala, a estimativa do processador e da placa
    /// de vídeo e o pior ponto medido no gate de sala (o <c>orcamento_medido.json</c>), no FPS do jogo; no jogo, a RAM (pelo
    /// mapa do link), a VRAM, a SPU e o disco. Sai com 1 quando uma medida ou um subsistema passa do limite (as
    /// estimativas só informam: a conta do PC não é o console).
    /// </summary>
    /// <summary>CP6: <c>ps1cli linguagens [--ps2]</c>, o relatório das linguagens do console (o C++ com a prova do g++).</summary>
    private static int ExecuteLinguagens(string[] subArgs)
    {
        string? root = RepoRoot();
        if (root == null)
        {
            Console.Error.WriteLine("ERRO: não achei a pasta do repositório.");
            return 2;
        }
        bool ps2 = subArgs.Contains("--ps2", StringComparer.OrdinalIgnoreCase);
        foreach (LinguagemDoConsole l in LinguagensDoConsole.Conferir(root, ps2))
            Console.WriteLine($"[{(l.Disponivel ? "SIM" : "NÃO")}] {l.Nome}: {l.Detalhe}");
        return 0;
    }

    /// <summary>KC2: <c>ps1cli pista &lt;projeto&gt;</c>, gera a pista do pista.json (sem ele, a oval de partida).</summary>
    private static int ExecutePista(string[] subArgs)
    {
        string? proj = subArgs.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        if (proj == null)
        {
            Console.Error.WriteLine("Uso: ps1cli pista <projeto>");
            return 2;
        }
        proj = Path.GetFullPath(proj);
        Ps1Engine.Core.World.PistaCurva p = File.Exists(Path.Combine(proj, Ps1Engine.Core.World.PistaCurva.Arquivo))
            ? Ps1Engine.Core.World.PistaCurva.Carregar(proj) : Ps1Engine.Core.World.PistaCurva.Oval();
        try
        {
            var feitos = p.Gerar(proj);
            p.Gravar(proj);
            Console.WriteLine($"[PISTA OK] {p.Amostrar().Count} pontos: {string.Join(", ", feitos)}");
            return 0;
        }
        catch (InvalidDataException ex)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }

    /// <summary>CP7: <c>ps1cli codigo &lt;projeto&gt; [--ps2]</c>, a conferência do código do jogo (codigo/); sai com 1 se há erro.</summary>
    private static int ExecuteCodigo(string[] subArgs)
    {
        string? root = RepoRoot();
        string? proj = subArgs.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        if (root == null || proj == null)
        {
            Console.Error.WriteLine("Uso: ps1cli codigo <projeto> [--ps2]");
            return 2;
        }
        bool ps2 = subArgs.Contains("--ps2", StringComparer.OrdinalIgnoreCase);
        int gi = Array.FindIndex(subArgs, a => a.Equals("--gerar", StringComparison.OrdinalIgnoreCase));
        if (gi >= 0 && gi + 2 < subArgs.Length)
        {
            // CP8: ps1cli codigo <projeto> --gerar c|roteiro|ia "pedido" [--nome N]: a IA local escreve e o CP7 confere
            int ni = Array.FindIndex(subArgs, a => a.Equals("--nome", StringComparison.OrdinalIgnoreCase));
            var modelo = new Ps1Engine.Core.Ps2.Ps2ScriptIa(root, new Ps1Engine.Core.Producao.IaExecutorProcesso());
            var sw = System.Diagnostics.Stopwatch.StartNew();
            CodigoGerado g = new CodigoIa(root, modelo).Gerar(Path.GetFullPath(proj), subArgs[gi + 1], ps2, ni >= 0 && ni + 1 < subArgs.Length ? subArgs[ni + 1] : "gerado",
                subArgs[gi + 2], Console.WriteLine).GetAwaiter().GetResult();
            Console.WriteLine(g.Texto);
            Console.WriteLine($"{(g.Ok ? "[IA CODIGO OK]" : "[IA CODIGO REPROVADO]")} {g.Arquivo} em {g.Tentativas} tentativa(s), {sw.Elapsed.TotalSeconds:0} s ({modelo.NomeModelo}); nada foi gravado no projeto");
            return g.Ok ? 0 : 1;
        }
        RelatorioDeCodigo r = ConferenciaDeCodigo.Conferir(root, Path.GetFullPath(proj), ps2);
        foreach (ErroDeCodigo e in r.Erros) Console.WriteLine("ERRO " + e);
        foreach (string a in r.Avisos) Console.WriteLine("AVISO " + a);
        Console.WriteLine($"ganchos: {string.Join(", ", r.GanchosUsados)}");
        Console.WriteLine($"RAM: .text {r.Texto}, .data {r.Dados}, .bss {r.Bss} bytes; {r.Orcamento}");
        Console.WriteLine(r.Ok ? "[CODIGO OK]" : $"[CODIGO REPROVADO] {r.Erros.Count} erro(s)");
        return r.Ok ? 0 : 1;
    }

    private static int ExecuteOrcamento(string[] subArgs)
    {
        string dir;
        try
        {
            dir = Ps1ProjectBuilder.ResolveProjectDirectory(subArgs.Length > 0 ? subArgs[0] : null);
        }
        catch (InvalidOperationException ex)
        {
            Console.Error.WriteLine($"ERRO: {ex.Message}");
            return 2;
        }
        string bin = Path.Combine(dir, "output", "game.bin");
        long? disco = File.Exists(bin) ? new FileInfo(bin).Length : null;
        Console.OutputEncoding = new System.Text.UTF8Encoding(false); // o gate orcamento lê a tabela em UTF-8
        CertificationReport rep = Ps1Certification.Audit(dir, BuildProfile.Desenvolvimento, Ps1Engine.Core.World.Ps1Budget.RamFromMap(dir), disco);
        string[] subsistemas = ["Memória principal (RAM)", "Texturas (VRAM)", "Sons (Sound RAM)", "Disco (CD)"];
        bool Conta(AuditEntry e) => e.Resource.EndsWith(": Processador (vista do jogo)", StringComparison.Ordinal) ||
                                    e.Resource.EndsWith(": Placa de vídeo (GPU)", StringComparison.Ordinal) ||
                                    e.Resource.EndsWith(": medido no gate de sala", StringComparison.Ordinal) || subsistemas.Contains(e.Resource);
        bool Barra(AuditEntry e) => e.Exceeded && (e.Resource.EndsWith(": medido no gate de sala", StringComparison.Ordinal) || subsistemas.Contains(e.Resource));
        var linhas = rep.Entries.Where(Conta).ToList();
        int medidas = linhas.Count(e => e.Resource.EndsWith(": medido no gate de sala", StringComparison.Ordinal));
        Console.WriteLine($"Orçamento por sala ({Path.GetFileName(dir)}): {medidas} sala(s) medida(s) no gate de sala");
        foreach (AuditEntry e in linhas)
        {
            string marca = Barra(e) ? "ESTOURA" : e.Exceeded || e.Severity != AuditSeverity.Ok ? "aviso" : "ok";
            Console.WriteLine($"  [{marca}] {e.Resource}: {e.Current} | limite {e.Allowed}");
        }
        var estouros = linhas.Where(Barra).ToList();
        foreach (AuditEntry e in estouros) Console.Error.WriteLine($"ESTOURA: {e.Resource}: {e.Current}, limite {e.Allowed}. {e.Advice}");
        if (subArgs.Contains("--perfil", StringComparer.OrdinalIgnoreCase))
        {
            // E2: o perfil do console medido no MAPA_DO_JOGO.md (só com --perfil: o gate orcamento não escreve no projeto)
            foreach (var (item, valor, fonte) in PerfilMedido.Ps1(dir)) Console.WriteLine($"  perfil: {item}: {valor} ({fonte})");
            Console.WriteLine($"[ORCAMENTO PERFIL] {PerfilMedido.Preencher(dir, ps2: false)} linha(s) no {GddInicial.Mapa}");
        }
        return estouros.Count > 0 ? 1 : 0;
    }

    private static int ExecuteAssets(string[] subArgs, bool isJson)
    {
        string dir;
        try
        {
            dir = Ps1ProjectBuilder.ResolveProjectDirectory(subArgs.Length > 0 ? subArgs[0] : null);
        }
        catch (InvalidOperationException ex)
        {
            Console.Error.WriteLine($"ERRO: {ex.Message}");
            return 2;
        }
        // o jogo 2D (item 51d): só o jogo2d_dados.c (os geradores do 3D não valem para ele)
        if (Ps1Engine.Core.Jogo2d.Jogo2dInfo.Eh2d(dir))
        {
            var p2d = new List<string>();
            bool ok2d = Ps1Engine.Core.Jogo2d.Ps1Jogo2d.Preparar(dir, p2d);
            foreach (string p in p2d) Console.Error.WriteLine((ok2d ? "" : "ERRO: ") + p);
            if (ok2d) Console.WriteLine("Jogo 2D: src/jogo2d_dados.c gerado.");
            return ok2d ? 0 : 1;
        }
        // mundo (rooms.json + cenas do viewport) -> world_rooms_data.c e TMD das salas
        var world = Ps1Engine.Core.World.WorldBuilder.BuildIfPresent(dir);
        if (world != null && !isJson)
        {
            foreach (string line in world.Log) Console.WriteLine("Mundo: " + line);
        }
        if (world is { Ok: false })
        {
            foreach (string p in world.Problems) Console.Error.WriteLine("ERRO (mundo): " + p);
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new CliResponse<object>
                {
                    Command = "assets", Success = false, Target = "PlayStation1", ExitCode = 1,
                    Errors = world.Problems.Select(e => new CliDiagnosticError { Code = "ERR_WORLD_INVALID", Message = e, Severity = "error" }).ToList(),
                }, JsonOptions));
            }
            return 1;
        }
        // personagens (characters/*.ps1char.json) -> src/characters_data.c
        var chars = Ps1Engine.Core.World.CharacterBuilder.Build(dir);
        if (!isJson)
        {
            foreach (string line in chars.Log) Console.WriteLine(line);
        }
        if (!chars.Ok)
        {
            foreach (string p in chars.Problems) Console.Error.WriteLine("ERRO (personagens): " + p);
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new CliResponse<object>
                {
                    Command = "assets", Success = false, Target = "PlayStation1", ExitCode = 1,
                    Errors = chars.Problems.Select(e => new CliDiagnosticError { Code = "ERR_CHARACTER_INVALID", Message = e, Severity = "error" }).ToList(),
                }, JsonOptions));
            }
            return 1;
        }
        // scripts de eventos (eventos.ps1s) -> src/scripts_data.c, depois do mundo (esconder/girar conferem os nomes nas salas).
        // Como a IA: antes só o build gerava e o gate testava o scripts_data.c que estivesse no projeto (22/10)
        var scripts = Ps1Engine.Core.Scripting.ScriptCompiler.BuildProject(dir);
        if (!scripts.Ok)
        {
            foreach (string p in scripts.Errors) Console.Error.WriteLine("ERRO (scripts): " + p);
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new CliResponse<object>
                {
                    Command = "assets", Success = false, Target = "PlayStation1", ExitCode = 1,
                    Errors = scripts.Errors.Select(e => new CliDiagnosticError { Code = "ERR_SCRIPT_INVALID", Message = e, Severity = "error" }).ToList(),
                }, JsonOptions));
            }
            return 1;
        }
        // IA dos personagens (ia/*.ps1ia) -> src/ai_data.c, depois dos personagens (o script cita o nome deles). Antes só
        // o build gerava: o gate (que roda o assets numa cópia) testava o ai_data.c que estivesse no projeto (DT-405)
        List<string> aiErrors = Ps1Engine.Core.Scripting.AiCompiler.BuildProject(dir);
        if (aiErrors.Count > 0)
        {
            foreach (string p in aiErrors) Console.Error.WriteLine("ERRO (IA): " + p);
            if (isJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new CliResponse<object>
                {
                    Command = "assets", Success = false, Target = "PlayStation1", ExitCode = 1,
                    Errors = aiErrors.Select(e => new CliDiagnosticError { Code = "ERR_AI_INVALID", Message = e, Severity = "error" }).ToList(),
                }, JsonOptions));
            }
            return 1;
        }
        // barra de vida (hud.json) -> src/hud_data.c e o retrato provisório
        var hud = Ps1Engine.Core.Hud.GameHud.Build(dir);
        if (!isJson)
        {
            foreach (string line in hud.Log) Console.WriteLine(line);
        }
        if (!hud.Ok)
        {
            foreach (string p in hud.Problems) Console.Error.WriteLine("ERRO (barra de vida): " + p);
            return 1;
        }
        // controles (controls.json) -> src/controls_data.c
        var controls = Ps1Engine.Core.Input.GameControls.Build(dir);
        if (!isJson)
        {
            foreach (string w in controls.Warnings) Console.WriteLine("Aviso (controles): " + w);
        }
        if (!controls.Ok)
        {
            foreach (string p in controls.Problems) Console.Error.WriteLine("ERRO (controles): " + p);
            return 1;
        }
        // sons do jogo (sounds.json + biblioteca local) -> assets/audio/m_*.vag e src/sound_bank_data.c
        var sounds = Ps1Engine.Core.Audio.GameSounds.Build(dir);
        if (!isJson)
        {
            foreach (string line in sounds.Log) Console.WriteLine(line);
        }
        if (!sounds.Ok)
        {
            foreach (string p in sounds.Problems) Console.Error.WriteLine("ERRO (sons): " + p);
            return 1;
        }
        // fontes (fonts.json) -> assets/fonts/*.tim e src/font_data.c
        var fonts = Ps1Engine.Core.Fonts.FontBuilder.Build(dir);
        if (!isJson)
        {
            foreach (string line in fonts.Log) Console.WriteLine(line);
        }
        if (!fonts.Ok)
        {
            foreach (string p in fonts.Problems) Console.Error.WriteLine("ERRO (fontes): " + p);
            return 1;
        }
        // músicas (music.json + FFmpeg) -> music/NN_*.wav (faixas do CD) e src/music_data.c
        var music = Ps1Engine.Core.Audio.MusicBuilder.Build(dir, isJson ? null : Console.WriteLine);
        if (!isJson)
        {
            foreach (string line in music.Log) Console.WriteLine(line);
        }
        if (!music.Ok)
        {
            foreach (string p in music.Problems) Console.Error.WriteLine("ERRO (músicas): " + p);
            return 1;
        }
        // vídeos (videos.json + psxavenc) -> assets/video/*.str e src/video_data.c
        var videos = Ps1Engine.Core.Video.GameVideos.Build(dir);
        if (!isJson)
        {
            foreach (string line in videos.Log) Console.WriteLine(line);
        }
        if (!videos.Ok)
        {
            foreach (string p in videos.Problems) Console.Error.WriteLine("ERRO (vídeos): " + p);
            return 1;
        }
        // os sprites 2D (assets/sprites) -> assets/textures/spr_NN.tim e src/sprites_data.c (antes da cópia para o CD)
        if (AtualizarEngine.TemModuloPs1(dir, "sprite3d.c")) // P07: no projeto ou na engine única
        {
            var avisos = new List<string>();
            int sprites = Ps1Engine.Core.Sprites.Ps1Sprites.Gerar(dir, avisos);
            if (!isJson)
            {
                foreach (string a in avisos) Console.WriteLine("Sprites: " + a);
                Console.WriteLine($"Sprites 2D: {sprites} atlas.");
            }
        }
        var result = Ps1Engine.Core.Assets.AssetCdStager.Stage(dir);
        if (isJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new CliResponse<object>
            {
                Command = "assets",
                Success = result.Success,
                Target = "PlayStation1",
                ExitCode = result.Success ? 0 : 1,
                Data = new { Project = dir, result.Staged },
                Errors = result.Errors.Select(e => new CliDiagnosticError { Code = "ERR_ASSET_INVALID", Message = e, Severity = "error" }).ToList()
            }, JsonOptions));
            return result.Success ? 0 : 1;
        }
        foreach (string w in result.Warnings) Console.WriteLine("AVISO: " + w);
        foreach (var a in result.Staged)
        {
            Console.WriteLine($"  {a.Source} -> {a.CdPath} ({a.Bytes} B) [{a.Macro}]");
        }
        foreach (string e in result.Errors)
        {
            Console.Error.WriteLine($"  ✖ {e}");
        }
        Console.WriteLine(result.Success ? $"[ASSETS OK] {result.Staged.Count} asset(s) em cd/ASSETS" : $"[ASSETS FALHOU] {result.Errors.Count} erro(s)");
        return result.Success ? 0 : 1;
    }

    private static int ExecutePopstarter(string[] args)
    {
        string proj = args.Length > 0 && !args[0].StartsWith("--", StringComparison.Ordinal)
            ? Path.GetFullPath(args[0])
            : Path.GetFullPath(Path.Combine("projects", "MeuJogoPS1"));
        string cue = Path.Combine(proj, "output", "game.cue");
        if (!File.Exists(cue))
        {
            Console.Error.WriteLine($"✖ Imagem do disco não encontrada em {cue}. Compile o projeto primeiro.");
            return 1;
        }
        int si = Array.FindIndex(args, a => a.Equals("--saida", StringComparison.OrdinalIgnoreCase) || a.Equals("--out", StringComparison.OrdinalIgnoreCase));
        string nome = new DirectoryInfo(proj).Name.ToUpperInvariant();
        string outVcd = si >= 0 && si + 1 < args.Length
            ? Path.GetFullPath(args[si + 1])
            : Path.Combine(proj, "output", "POPSTARTER", "POPS", nome + ".VCD");
        var res = Ps1Engine.Core.CdRom.PopstarterVcd.ConverterCueParaVcd(cue, outVcd);
        Console.WriteLine($"✔ VCD gerado: {res.CaminhoVcd} ({res.TotalSetores} setores, {res.TotalFaixas} faixa(s), {res.TamanhoBytes / 1048576.0:0.1} MB)");
        Console.WriteLine($"✔ Guia PS2/OPL: {res.GuiaPs2}");
        return 0;
    }

    private static int ExecuteUnknown(string command, bool isJson)
    {
        if (isJson)
        {
            CliResponse<string> response = new()
            {
                Command = command,
                Success = false,
                ExitCode = 1,
                Errors =
                [
                    new CliDiagnosticError
                    {
                        Code = "ERR_UNKNOWN_COMMAND",
                        Message = $"Comando desconhecido: '{command}'.",
                        FixSuggestion = "Utilize 'ps1cli help --json' para consultar os comandos suportados."
                    }
                ]
            };
            Console.WriteLine(JsonSerializer.Serialize(response, JsonOptions));
            return 1;
        }

        Console.Error.WriteLine($"Erro: Comando desconhecido '{command}'. Utilize 'ps1cli help' para auxílio.");
        return 1;
    }
}
