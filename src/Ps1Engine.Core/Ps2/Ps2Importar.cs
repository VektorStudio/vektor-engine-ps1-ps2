using System.Numerics;
using System.Text.Json.Nodes;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;
using SkiaSharp;

namespace Ps1Engine.Core.Ps2;

/// <summary>O resultado de importar um modelo para um projeto de PS2.</summary>
public sealed record Ps2Importacao(string Pasta, IaObjeto Objeto, int Triangulos, int Texturas, List<string> Avisos);

/// <summary>
/// Importa modelos de fora (RenderWare <c>.dff</c>) para um projeto de PS2, como um objeto em <c>assets/ia/&lt;nome&gt;/</c>
/// que o build já leva para o jogo: a malha com UV e cor por triângulo vai para <see cref="ArquivoModelo"/> (cena do
/// Studio, que guarda a UV) e as texturas viram uma <c>textura.png</c> de até 256 px (uma só, ou um atlas quando o
/// modelo usa várias). A textura de cada material é procurada pelo nome nas pastas <c>textures</c> e ao lado do modelo
/// (PNG, BMP, JPG ou TGA não compactado) e, se não houver, dentro dos dicionários .txd de PC dessas pastas.
/// </summary>
public static class Ps2Importar
{
    /// <summary>O arquivo da malha importada dentro da pasta do objeto (lido por <see cref="Ps2Projeto.MalhaDoObjeto"/>).</summary>
    public const string ArquivoModelo = "modelo_importado.json";

    public static Ps2Importacao Dff(string projectDir, string arquivo, string? nome = null, float alturaMetros = 1f)
    {
        if (!Ps2Projeto.EhPs2(projectDir)) throw new ArgumentException("Não é um projeto de PS2 (falta ps2projeto.json).", nameof(projectDir));
        if (alturaMetros is <= 0.01f or > 50f) throw new ArgumentOutOfRangeException(nameof(alturaMetros), "A altura tem de ficar entre 0,01 e 50 m.");
        List<RwGeometria> geos = RwDff.Ler(arquivo);
        var avisos = new List<string>();
        nome ??= Path.GetFileNameWithoutExtension(arquivo);

        // as texturas usadas, achadas pelo nome do material
        var nomes = geos.SelectMany(g => g.Materiais).Select(m => m.Textura).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var imagens = new Dictionary<string, SKBitmap>(StringComparer.OrdinalIgnoreCase);
        foreach (string t in nomes)
        {
            if (AcharTextura(Path.GetDirectoryName(Path.GetFullPath(arquivo))!, t) is { } bmp) imagens[t] = bmp;
            else avisos.Add($"A textura '{t}' não foi achada (pastas textures/ e a do modelo): os triângulos dela ficam só com a cor.");
        }
        // o atlas: n x n células iguais num quadrado de 256 (n = 1 com uma textura só)
        int celulas = imagens.Count <= 1 ? 1 : imagens.Count <= 4 ? 2 : imagens.Count <= 16 ? 4 : 8;
        if (imagens.Count > 64) throw new InvalidDataException($"O modelo usa {imagens.Count} texturas; o importador junta até 64.");
        var celula = new Dictionary<string, (int X, int Y)>(StringComparer.OrdinalIgnoreCase);
        int k = 0;
        foreach (string t in imagens.Keys) celula[t] = (k % celulas, k++ / celulas);

        // a malha no espaço do Studio (Y para baixo): RenderWare tem Y para cima
        var mesh = new SceneMesh { Name = nome };
        bool foraDe01 = false;
        foreach (RwGeometria g in geos)
        {
            int baseIdx = mesh.Positions.Count;
            foreach (Vector3 p in g.Posicoes) mesh.Positions.Add(new Vector3(p.X, -p.Y, p.Z));
            foreach (var (a, b, c, mat) in g.Triangulos)
            {
                RwMaterial m = g.Materiais[mat];
                (byte R, byte G, byte B) cor = (m.R, m.G, m.B);
                if (g.Cores.Count == g.Posicoes.Count)
                {
                    // prelit: a cor média dos 3 cantos, vezes a do material
                    byte Med(Func<(byte R, byte G, byte B, byte A), byte> ch, byte mc) =>
                        (byte)((ch(g.Cores[a]) + ch(g.Cores[b]) + ch(g.Cores[c])) / 3 * mc / 255);
                    cor = (Med(x => x.R, m.R), Med(x => x.G, m.G), Med(x => x.B, m.B));
                }
                TriangleUv? uv = null;
                if (m.Textura.Length > 0 && celula.TryGetValue(m.Textura, out var cel) && g.Uv.Count == g.Posicoes.Count)
                {
                    Vector2 Na(Vector2 q)
                    {
                        if (celulas > 1 && (q.X < -0.001f || q.X > 1.001f || q.Y < -0.001f || q.Y > 1.001f)) foraDe01 = true;
                        if (celulas == 1) return q; // uma textura só: o GS repete, a UV pode passar de 1
                        Vector2 c01 = Vector2.Clamp(q, Vector2.Zero, Vector2.One);
                        return new Vector2((cel.X + c01.X) / celulas, (cel.Y + c01.Y) / celulas);
                    }
                    uv = new TriangleUv(Na(g.Uv[a]), Na(g.Uv[b]), Na(g.Uv[c]));
                    if (celulas == 1) uv = Enrolar(uv.Value);
                }
                else if (imagens.Count > 0)
                {
                    // sem textura num objeto com textura: aponta para um canto branco do atlas (célula vazia) ou, sem
                    // célula livre, fica com a cor sobre a textura
                    uv = celulas * celulas > imagens.Count ? new TriangleUv(new Vector2(0.999f), new Vector2(0.999f), new Vector2(0.999f)) : null;
                }
                mesh.Triangles.Add(new MeshTriangle(baseIdx + a, baseIdx + b, baseIdx + c, cor.R, cor.G, cor.B) { Uv = uv });
            }
        }
        if (mesh.Triangles.Count == 0) throw new InvalidDataException("O modelo não tem triângulos.");
        if (foraDe01) avisos.Add("Algumas UV passam de 0..1 e foram presas na borda (no atlas a textura não repete).");
        return Gravar(projectDir, arquivo, nome, mesh, imagens, celula, celulas, alturaMetros, avisos);
    }

    /// <summary>A malha no espaço do Studio de pé no chão, a pasta do objeto, o modelo e a textura (uma só ou o atlas).</summary>
    /// <summary>Tira a parte inteira comum do triângulo (a regra 25 da conferência): a textura repete igual e o GS não
    /// perde precisão com a UV grande.</summary>
    public static TriangleUv Enrolar(TriangleUv t)
    {
        float du = MathF.Floor(MathF.Min(t.A.X, MathF.Min(t.B.X, t.C.X)));
        float dv = MathF.Floor(MathF.Min(t.A.Y, MathF.Min(t.B.Y, t.C.Y)));
        if (du == 0 && dv == 0) return t;
        var d = new Vector2(du, dv);
        return new TriangleUv(t.A - d, t.B - d, t.C - d);
    }

    private static Ps2Importacao Gravar(string projectDir, string arquivo, string nome, SceneMesh mesh, Dictionary<string, SKBitmap> imagens,
        Dictionary<string, (int X, int Y)> celula, int celulas, float alturaMetros, List<string> avisos)
    {
        // de pé no chão, centrado em X/Z, na altura pedida
        var (min, max) = mesh.Bounds();
        float altura = max.Y - min.Y, escala = altura > 1e-6f ? alturaMetros / altura : 1f;
        Vector3 pe = new((min.X + max.X) / 2, max.Y, (min.Z + max.Z) / 2);
        for (int i = 0; i < mesh.Positions.Count; i++) mesh.Positions[i] = (mesh.Positions[i] - pe) * escala;

        // a pasta do objeto e os arquivos
        string pasta = IaOrquestrador.Slug(nome);
        string dir = Path.Combine(IaOrquestrador.PastaIa(projectDir), pasta);
        if (Directory.Exists(dir)) throw new IOException($"Já existe o objeto assets/ia/{pasta}.");
        Directory.CreateDirectory(dir);
        SceneFile.SaveObjects([new SceneObject { Name = nome, Mesh = mesh }], Path.Combine(dir, ArquivoModelo));
        var o = new IaObjeto { Pasta = pasta, Nome = nome, Pedido = "importado de " + Path.GetFileName(arquivo), Malha = ArquivoModelo, Faces = mesh.Triangles.Count, AlturaMetros = alturaMetros };
        if (imagens.Count > 0)
        {
            int lado = 256;
            if (celulas == 1)
            {
                SKBitmap so = imagens.Values.First();
                lado = 8;
                while (lado < 256 && lado < Math.Max(so.Width, so.Height)) lado *= 2;
            }
            using var atlas = new SKBitmap(lado, lado);
            using (var canvas = new SKCanvas(atlas))
            using (var pintura = new SKPaint { FilterQuality = SKFilterQuality.Medium })
            {
                canvas.Clear(SKColors.White);
                int c = lado / celulas;
                foreach (var (t, (cx, cy)) in celula)
                {
                    canvas.DrawBitmap(imagens[t], new SKRect(cx * c, cy * c, (cx + 1) * c, (cy + 1) * c), pintura);
                }
            }
            using SKData png = atlas.Encode(SKEncodedImageFormat.Png, 100);
            // até 256 cores (a textura de 8 bits do GS), na mesma pixelização da esteira
            File.WriteAllBytes(Path.Combine(dir, "textura.png"), IaPosProcesso.ToPng(IaPosProcesso.Pixelate(png.ToArray(), lado, 256)));
            o.Textura = "textura.png";
        }
        o.Marcar(IaEtapa.Modelagem);
        o.Save(dir);
        foreach (SKBitmap b in imagens.Values) b.Dispose();
        return new Ps2Importacao(dir, o, mesh.Triangles.Count, imagens.Count, avisos);
    }

    /// <summary>Os formatos que viram objeto (o .dff pelo leitor do RenderWare; os outros pelo <see cref="ModelLoader"/> do Studio).</summary>
    public static readonly string[] ExtensoesModelo = [".dff", ".obj", ".gltf", ".glb", ".fbx", ".ply"];

    public const string PastaAtores = "assets/atores";

    /// <summary>
    /// Um modelo de fora como objeto do jogo (parado). O .dff vai pelo <see cref="Dff"/>; .obj, .gltf, .glb, .fbx e .ply
    /// pelo leitor do Studio, com a textura que vem dentro do arquivo ou ao lado dele (uma por material, juntas no atlas
    /// como no .dff). Um modelo com esqueleto entra parado, com um aviso: para andar, ele vai pelo jogador ou por um ator.
    /// </summary>
    public static Ps2Importacao Modelo(string projectDir, string arquivo, string? nome = null, float alturaMetros = 1f)
    {
        string ext = Path.GetExtension(arquivo).ToLowerInvariant();
        if (ext == ".dff") return Dff(projectDir, arquivo, nome, alturaMetros);
        if (!ExtensoesModelo.Contains(ext)) throw new ArgumentException($"O PS2 importa como objeto: {string.Join(", ", ExtensoesModelo)}.", nameof(arquivo));
        if (!Ps2Projeto.EhPs2(projectDir)) throw new ArgumentException("Não é um projeto de PS2 (falta ps2projeto.json).", nameof(projectDir));
        if (alturaMetros is <= 0.01f or > 50f) throw new ArgumentOutOfRangeException(nameof(alturaMetros), "A altura tem de ficar entre 0,01 e 50 m.");
        LoadedModel lido = ModelLoader.Load(arquivo);
        return DeMalhas(projectDir, Path.GetFileName(arquivo), nome ?? Path.GetFileNameWithoutExtension(arquivo), lido.Meshes,
            new List<string>(lido.Warnings), alturaMetros, TemEsqueleto(arquivo));
    }

    /// <summary>
    /// S3 (11/11/2026): um modelo da biblioteca de modelos (<c>biblioteca/pacotes</c>, a mesma do PS1) como objeto do projeto
    /// de PS2: as malhas do prefab com as texturas originais do pacote (sem o corte para 64 px do PS1), no tamanho que têm na
    /// biblioteca. Confere a licença do pacote (<see cref="BibliotecaModelos.ConferirUso"/>: o crédito vai para o
    /// <c>creditos_biblioteca.json</c> do projeto; sem licença comercial, só com <paramref name="permitirSemLicenca"/>).
    /// </summary>
    public static Ps2Importacao DaBiblioteca(string projectDir, ModeloBiblioteca modelo, bool permitirSemLicenca = false)
    {
        if (!Ps2Projeto.EhPs2(projectDir)) throw new ArgumentException("Não é um projeto de PS2 (falta ps2projeto.json).", nameof(projectDir));
        if (BibliotecaModelos.ConferirUso(projectDir, modelo, permitirSemLicenca) is { } erro) throw new InvalidOperationException(erro);
        List<SceneMesh> malhas = BibliotecaModelos.Malhas(modelo);
        float altura = Math.Clamp(modelo.Tamanho.Y, 0.02f, 50f);
        return DeMalhas(projectDir, $"a biblioteca ({modelo.Id})", modelo.Nome, malhas, [], altura, false);
    }

    private static Ps2Importacao DeMalhas(string projectDir, string origem, string nome, IReadOnlyList<SceneMesh> malhas, List<string> avisos,
                                          float alturaMetros, bool esqueleto)
    {
        var imagens = new Dictionary<string, SKBitmap>(StringComparer.OrdinalIgnoreCase);
        foreach (SceneMesh m in malhas)
        {
            if (m.SourceImage is not { } im || imagens.ContainsKey(im.Name)) continue;
            SKBitmap? bmp = SKBitmap.Decode(im.Data) ?? Tga(im.Data);
            if (bmp != null) imagens[im.Name] = bmp;
            else avisos.Add($"A textura '{im.Name}' não pôde ser lida: os triângulos dela ficam só com a cor.");
        }
        int celulas = imagens.Count <= 1 ? 1 : imagens.Count <= 4 ? 2 : imagens.Count <= 16 ? 4 : 8;
        if (imagens.Count > 64) throw new InvalidDataException($"O modelo usa {imagens.Count} texturas; o importador junta até 64.");
        var celula = new Dictionary<string, (int X, int Y)>(StringComparer.OrdinalIgnoreCase);
        int k = 0;
        foreach (string t in imagens.Keys) celula[t] = (k % celulas, k++ / celulas);
        var mesh = new SceneMesh { Name = nome };
        foreach (SceneMesh m in malhas)
        {
            int baseIdx = mesh.Positions.Count;
            mesh.Positions.AddRange(m.Positions); // o leitor já entrega no espaço do Studio (Y para baixo)
            bool comCelula = m.SourceImage != null && celula.ContainsKey(m.SourceImage.Name);
            var cel = comCelula ? celula[m.SourceImage!.Name] : (X: 0, Y: 0);
            Vector2 Na(Vector2 q) => celulas == 1 ? q : new Vector2((cel.X + Math.Clamp(q.X, 0, 1)) / celulas, (cel.Y + Math.Clamp(q.Y, 0, 1)) / celulas);
            foreach (MeshTriangle t in m.Triangles)
            {
                TriangleUv? uv = comCelula && t.Uv is { } u ? (celulas == 1 ? Enrolar(u) : new TriangleUv(Na(u.A), Na(u.B), Na(u.C)))
                    : imagens.Count > 0 && celulas * celulas > imagens.Count ? new TriangleUv(new Vector2(0.999f), new Vector2(0.999f), new Vector2(0.999f))
                    : null; // sem textura num objeto com textura: o canto branco do atlas
                mesh.Triangles.Add(t with { I0 = baseIdx + t.I0, I1 = baseIdx + t.I1, I2 = baseIdx + t.I2, Uv = uv });
            }
        }
        if (mesh.Triangles.Count == 0) throw new InvalidDataException("O modelo não tem triângulos.");
        if (esqueleto) avisos.Add("O modelo tem esqueleto: entrou parado, como objeto. Para andar e animar, importe-o como o jogador ou como um ator.");
        return Gravar(projectDir, origem, nome, mesh, imagens, celula, celulas, alturaMetros, avisos);
    }

    /// <summary>
    /// Se o arquivo tem esqueleto (skin): no glTF/GLB, a lista "skins" do JSON; no FBX, um Deformer Skin com um Cluster
    /// ligado a um osso (<see cref="Ps2Fbx.TemEsqueleto"/>). Os outros formatos não têm.
    /// </summary>
    public static bool TemEsqueleto(string arquivo)
    {
        string ext = Path.GetExtension(arquivo).ToLowerInvariant();
        try
        {
            if (ext is ".glb" or ".gltf")
            {
                byte[] d = File.ReadAllBytes(arquivo);
                string json;
                if (ext == ".glb")
                {
                    if (d.Length < 20 || BitConverter.ToUInt32(d, 0) != 0x46546C67) return false; // "glTF"
                    int tam = BitConverter.ToInt32(d, 12);
                    if (tam <= 0 || 20 + tam > d.Length) return false;
                    json = System.Text.Encoding.UTF8.GetString(d, 20, tam);
                }
                else json = System.Text.Encoding.UTF8.GetString(d);
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                return doc.RootElement.TryGetProperty("skins", out var sk) && sk.ValueKind == System.Text.Json.JsonValueKind.Array && sk.GetArrayLength() > 0;
            }
            if (ext == ".fbx") return Ps2Fbx.TemEsqueleto(arquivo);
            // o .dff com skin e hierarquia (o personagem RenderWare, DT-109); sem skin é um objeto parado
            if (ext == ".dff") return Ps2Personagem.Ler(Path.GetFullPath(arquivo), []) != null;
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or ArgumentException)
        {
            return false;
        }
        return false;
    }

    /// <summary>
    /// Um .glb (ou .gltf com o .bin ao lado, ou .fbx binário) com esqueleto como ator (inimigo ou NPC animado): vai para
    /// <see cref="PastaAtores"/> como .glb e entra no atores.json (no Lua, <c>ps2.entidade_ator(n, nome)</c>). Confere
    /// antes que o leitor do personagem do PS2 aceita.
    /// </summary>
    public static string Ator(string projectDir, string arquivo, string? nome = null)
    {
        if (!Ps2Projeto.EhPs2(projectDir)) throw new ArgumentException("Não é um projeto de PS2 (falta ps2projeto.json).", nameof(projectDir));
        if (Path.GetExtension(arquivo).Equals(".dff", StringComparison.OrdinalIgnoreCase)) return AtorRw(projectDir, arquivo, nome);
        byte[] glb = GlbComEsqueleto(arquivo, "ator");
        string slug = IaOrquestrador.Slug(nome ?? Path.GetFileNameWithoutExtension(arquivo));
        List<AtorDef> atores = Ps2Atores.Ler(projectDir);
        if (atores.Any(a => a.Nome == slug)) throw new IOException($"Já existe o ator \"{slug}\".");
        if (atores.Count >= Ps2Atores.Max) throw new IOException($"O jogo aceita até {Ps2Atores.Max} tipos de ator.");
        string rel = PastaAtores + "/" + slug + ".glb";
        string dest = Path.Combine(projectDir, PastaAtores, slug + ".glb");
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        File.WriteAllBytes(dest, glb);
        atores.Add(new AtorDef { Nome = slug, Fonte = rel });
        Ps2Atores.Salvar(projectDir, atores);
        return slug;
    }

    /// <summary>
    /// Um .glb (ou .gltf com o .bin ao lado, ou .fbx binário) com esqueleto como o jogador: troca o <c>assets/personagem/personagem.glb</c>
    /// (o jogo usa um só). Confere antes que o leitor do personagem do PS2 aceita. Devolve o caminho gravado.
    /// </summary>
    public static string Jogador(string projectDir, string arquivo)
    {
        if (!Ps2Projeto.EhPs2(projectDir)) throw new ArgumentException("Não é um projeto de PS2 (falta ps2projeto.json).", nameof(projectDir));
        string dir = Path.Combine(projectDir, Ps2Personagem.PastaPersonagem);
        if (Path.GetExtension(arquivo).Equals(".dff", StringComparison.OrdinalIgnoreCase))
        {
            List<string> arquivos = ArquivosRw(arquivo, "jogador");
            Directory.CreateDirectory(dir);
            // o .glb ganha do .dff na pasta (Ps2Personagem.Fonte): o personagem anterior sai, de qualquer formato
            foreach (string velho in Directory.EnumerateFiles(dir).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".glb" or ".dff" or ".anm" or ".txd"))
                File.Delete(velho);
            foreach (string a in arquivos) File.Copy(a, Path.Combine(dir, Path.GetFileName(a)), true);
            return Path.Combine(dir, Path.GetFileName(arquivo));
        }
        byte[] glb = GlbComEsqueleto(arquivo, "jogador");
        Directory.CreateDirectory(dir);
        foreach (string velho in Directory.EnumerateFiles(dir).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".glb" or ".dff" or ".anm" or ".txd"))
            File.Delete(velho);
        string dest = Path.Combine(dir, "personagem.glb");
        File.WriteAllBytes(dest, glb);
        return dest;
    }

    /// <summary>
    /// MJ4: o aviso do humano padrão para o jogador e os atores (vazio = completo, ou o .dff, que tem o próprio leitor): os
    /// ossos que faltam pelo nome, com o que deixa de funcionar.
    /// </summary>
    public static string AvisoHumano(string arquivo)
    {
        if (Path.GetExtension(arquivo).Equals(".dff", StringComparison.OrdinalIgnoreCase)) return "";
        List<string> faltas = Modelagem.Retarget.FaltasDoHumano(Modelagem.Retarget.Ler(arquivo).Nomes);
        return faltas.Count == 0 ? ""
            : $"O esqueleto não tem pelo nome: {string.Join(", ", faltas)}. O passar animação e a camada (só o tronco ou só as pernas) não acham esses ossos; renomeie no Blender (o padrão: hips, spine, head, upper_arm.L, forearm.L, thigh.L, shin.L e os .R).";
    }

    /// <summary>As extensões que viram o jogador ou um ator (com esqueleto). O .dff só quando tem o skin (<see cref="TemEsqueleto"/>).</summary>
    public static readonly string[] ExtensoesAnimadas = [".glb", ".gltf", ".fbx", ".dff"];

    /// <summary>
    /// O personagem RenderWare como ator (item 37.5 do pacote ps2e): o .dff com skin, os .anm e as texturas dele vão para
    /// <c>assets/atores/&lt;nome&gt;/</c> sem conversão (o build lê o .dff pelo <see cref="Ps2Personagem.LerAtor"/>, como o
    /// jogador) e o atores.json aponta o .dff.
    /// </summary>
    private static string AtorRw(string projectDir, string dff, string? nome)
    {
        List<string> arquivos = ArquivosRw(dff, "ator");
        string slug = IaOrquestrador.Slug(nome ?? Path.GetFileNameWithoutExtension(dff));
        List<AtorDef> atores = Ps2Atores.Ler(projectDir);
        if (atores.Any(a => a.Nome == slug)) throw new IOException($"Já existe o ator \"{slug}\".");
        if (atores.Count >= Ps2Atores.Max) throw new IOException($"O jogo aceita até {Ps2Atores.Max} tipos de ator.");
        string dir = Path.Combine(projectDir, PastaAtores, slug);
        if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any()) throw new IOException($"A pasta {PastaAtores}/{slug} já existe e não está vazia.");
        Directory.CreateDirectory(dir);
        foreach (string a in arquivos) File.Copy(a, Path.Combine(dir, Path.GetFileName(a)), true);
        atores.Add(new AtorDef { Nome = slug, Fonte = PastaAtores + "/" + slug + "/" + Path.GetFileName(dff) });
        Ps2Atores.Salvar(projectDir, atores);
        return slug;
    }

    /// <summary>
    /// Os arquivos de um personagem RenderWare, conferidos pelo leitor do PS2 antes de copiar: o .dff, os .anm da pasta
    /// dele (um clipe por arquivo), a imagem <c>&lt;textura&gt;.png</c> de cada material e os .txd da pasta.
    /// </summary>
    private static List<string> ArquivosRw(string dff, string papel)
    {
        if (!File.Exists(dff)) throw new FileNotFoundException($"{dff} não existe.");
        var problemas = new List<string>();
        Ps2PersonagemDados? d = Ps2Personagem.Ler(Path.GetFullPath(dff), problemas);
        if (d == null)
            throw new InvalidDataException($"{Path.GetFileName(dff)} não serve de {papel}: " + (problemas.Count > 0 ? string.Join(" ", problemas) : "sem o skin e a hierarquia dos ossos."));
        string pasta = Path.GetDirectoryName(Path.GetFullPath(dff))!;
        var lista = new List<string> { Path.GetFullPath(dff) };
        lista.AddRange(Directory.EnumerateFiles(pasta, "*.anm").Order(StringComparer.Ordinal));
        lista.AddRange(Directory.EnumerateFiles(pasta, "*.txd").Order(StringComparer.Ordinal));
        foreach (string t in RwDff.Ler(dff).SelectMany(g => g.Materiais).Select(m => m.Textura).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string png = Path.Combine(pasta, t + ".png");
            if (File.Exists(png)) lista.Add(png);
        }
        return lista;
    }

    /// <summary>O GLB de um .glb, .gltf ou .fbx, conferido pelo leitor do personagem (com esqueleto e triângulos).</summary>
    private static byte[] GlbComEsqueleto(string arquivo, string papel)
    {
        string ext = Path.GetExtension(arquivo).ToLowerInvariant();
        if (!ExtensoesAnimadas.Contains(ext))
            throw new ArgumentException($"O {papel} animado do PS2 vem de um .glb, .gltf ou .fbx com esqueleto.", nameof(arquivo));
        byte[] glb = ext switch
        {
            ".glb" => File.ReadAllBytes(arquivo),
            ".gltf" => GltfParaGlb(arquivo),
            _ => Ps2Fbx.ParaGlb(arquivo),
        };
        // o leitor lê do disco (as imagens de fora já estão dentro do GLB): um arquivo temporário só para conferir
        string tmp = Path.Combine(Path.GetTempPath(), "ps2_glb_" + Guid.NewGuid().ToString("N")[..8] + ".glb");
        try
        {
            File.WriteAllBytes(tmp, glb);
            var problemas = new List<string>();
            if (Ps2Personagem.Ler(tmp, problemas) == null)
                throw new InvalidDataException($"{Path.GetFileName(arquivo)} não serve de {papel}: "
                    + (problemas.Count > 0 ? string.Join(" ", problemas).Replace(Path.GetFileName(tmp), Path.GetFileName(arquivo)) : "sem esqueleto que o PS2 use."));
        }
        finally
        {
            File.Delete(tmp);
        }
        return glb;
    }

    /// <summary>
    /// Junta um .gltf (o JSON) com os buffers e as imagens que ele cita (arquivos ao lado ou <c>data:</c>) num GLB só
    /// (DT-118): os buffers viram o pedaço BIN (cada um alinhado a 4 bytes, com o deslocamento somado nos bufferViews) e
    /// as imagens de fora entram como bufferViews com o mimeType. Assim o jogador e os atores seguem o caminho do .glb.
    /// </summary>
    public static byte[] GltfParaGlb(string arquivo)
    {
        string pasta = Path.GetDirectoryName(Path.GetFullPath(arquivo)) ?? ".";
        if (JsonNode.Parse(File.ReadAllText(arquivo)) is not JsonObject raiz) throw new InvalidDataException("o .gltf não é um objeto JSON");
        using var bin = new MemoryStream();
        void Alinhar()
        {
            while (bin.Length % 4 != 0) bin.WriteByte(0);
        }
        byte[] DoUri(string uri, string oQue)
        {
            if (uri.StartsWith("data:", StringComparison.Ordinal)) return Convert.FromBase64String(uri[(uri.IndexOf(',') + 1)..]);
            string f = Path.Combine(pasta, Uri.UnescapeDataString(uri));
            if (!File.Exists(f)) throw new InvalidDataException($"{oQue} \"{uri}\" não está ao lado do .gltf");
            return File.ReadAllBytes(f);
        }
        var inicio = new List<long>();
        if (raiz["buffers"] is JsonArray bufs)
        {
            foreach (JsonNode? b in bufs)
            {
                string uri = b?["uri"]?.GetValue<string>() ?? throw new InvalidDataException("um buffer do .gltf não tem o \"uri\"");
                Alinhar();
                inicio.Add(bin.Length);
                bin.Write(DoUri(uri, "o buffer"));
            }
        }
        JsonArray views = raiz["bufferViews"] as JsonArray ?? [];
        foreach (JsonNode? v in views)
        {
            if (v is null) continue;
            int i = v["buffer"]?.GetValue<int>() ?? 0;
            if (i < 0 || i >= inicio.Count) throw new InvalidDataException($"um bufferView cita o buffer {i}, que não existe");
            v["buffer"] = 0;
            v["byteOffset"] = (v["byteOffset"]?.GetValue<long>() ?? 0) + inicio[i];
        }
        if (raiz["images"] is JsonArray imgs)
        {
            foreach (JsonNode? im in imgs)
            {
                if (im?["uri"]?.GetValue<string>() is not { } uri || uri.StartsWith("data:", StringComparison.Ordinal)) continue;
                byte[] d = DoUri(uri, "a imagem");
                Alinhar();
                long ini = bin.Length;
                bin.Write(d);
                views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = ini, ["byteLength"] = d.Length });
                im.AsObject().Remove("uri");
                im["bufferView"] = views.Count - 1;
                im["mimeType"] ??= Path.GetExtension(uri).ToLowerInvariant() is ".jpg" or ".jpeg" ? "image/jpeg" : "image/png";
            }
        }
        if (raiz["bufferViews"] is null && views.Count > 0) raiz["bufferViews"] = views;
        Alinhar();
        raiz.Remove("buffers");
        if (bin.Length > 0) raiz["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = bin.Length });
        return MontarGlb(raiz, bin.ToArray());
    }

    /// <summary>O arquivo GLB: o cabeçalho "glTF" 2, o pedaço JSON (completado com espaços até 4 bytes) e o BIN (já
    /// alinhado a 4 bytes pelo chamador; vazio = sem o pedaço).</summary>
    internal static byte[] MontarGlb(JsonObject raiz, byte[] bin)
    {
        byte[] json = System.Text.Encoding.UTF8.GetBytes(raiz.ToJsonString());
        int jsonTam = (json.Length + 3) & ~3;
        long total = 12 + 8 + jsonTam + (bin.Length > 0 ? 8 + bin.Length : 0);
        using var saida = new MemoryStream();
        using (var w = new BinaryWriter(saida, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write(0x46546C67u); // "glTF"
            w.Write(2u);
            w.Write((uint)total);
            w.Write((uint)jsonTam);
            w.Write(0x4E4F534Au); // "JSON"
            w.Write(json);
            for (int k = json.Length; k < jsonTam; k++) w.Write((byte)0x20);
            if (bin.Length > 0)
            {
                w.Write((uint)bin.Length);
                w.Write(0x004E4942u); // "BIN"
                w.Write(bin);
            }
        }
        return saida.ToArray();
    }

    private static SKBitmap? AcharTextura(string pastaModelo, string nome)
    {
        string[] pastas = [Path.Combine(pastaModelo, "textures"), pastaModelo, Path.Combine(pastaModelo, "..", "textures")];
        string[] ext = [".png", ".bmp", ".jpg", ".jpeg", ".tga"];
        foreach (string p in pastas.Where(Directory.Exists))
        {
            foreach (string f in Directory.EnumerateFiles(p))
            {
                if (!string.Equals(Path.GetFileNameWithoutExtension(f), nome, StringComparison.OrdinalIgnoreCase)) continue;
                if (!ext.Contains(Path.GetExtension(f).ToLowerInvariant())) continue;
                SKBitmap? b = Path.GetExtension(f).Equals(".tga", StringComparison.OrdinalIgnoreCase) ? Tga(File.ReadAllBytes(f)) : SKBitmap.Decode(f);
                if (b != null) return b;
            }
        }
        // sem arquivo de imagem: procura nos dicionários .txd das mesmas pastas (os de PS2 ainda não são lidos)
        foreach (string p in pastas.Where(Directory.Exists))
        {
            foreach (string f in Directory.EnumerateFiles(p, "*.txd").Order(StringComparer.OrdinalIgnoreCase))
            {
                List<RwTextura> txd;
                try
                {
                    txd = RwTxd.Ler(f);
                }
                catch (InvalidDataException)
                {
                    continue; // .txd de PS2 ou de outra plataforma: o aviso de textura não achada fica valendo
                }
                if (txd.FirstOrDefault(t => string.Equals(t.Nome, nome, StringComparison.OrdinalIgnoreCase)) is not { } a) continue;
                var bmp = new SKBitmap(new SKImageInfo(a.Largura, a.Altura, SKColorType.Rgba8888, SKAlphaType.Unpremul));
                System.Runtime.InteropServices.Marshal.Copy(a.Rgba, 0, bmp.GetPixels(), a.Rgba.Length);
                return bmp;
            }
        }
        return null;
    }

    /// <summary>TGA sem compressão de 24 ou 32 bits (o Skia não lê TGA). null para os outros tipos.</summary>
    public static SKBitmap? Tga(byte[] d)
    {
        if (d.Length < 18 || d[2] != 2 || (d[16] != 24 && d[16] != 32)) return null;
        int w = d[12] | (d[13] << 8), h = d[14] | (d[15] << 8), bpp = d[16] / 8, o = 18 + d[0];
        if (w <= 0 || h <= 0 || o + w * h * bpp > d.Length) return null;
        bool deCima = (d[17] & 0x20) != 0;
        var bmp = new SKBitmap(w, h);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++, o += bpp)
            {
                bmp.SetPixel(x, deCima ? y : h - 1 - y, new SKColor(d[o + 2], d[o + 1], d[o], bpp == 4 ? d[o + 3] : (byte)255));
            }
        }
        return bmp;
    }
}
