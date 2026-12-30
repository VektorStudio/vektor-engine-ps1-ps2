using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Ps1Engine.Core.Textures;
using SkiaSharp;

namespace Ps1Engine.Core.Scene;

/// <summary>Um modelo da biblioteca: o pacote, o nome, o arquivo do prefab, os triângulos e o tamanho (metros).</summary>
public sealed record ModeloBiblioteca(string Pacote, string Nome, string Arquivo, int Triangulos, Vector3 Tamanho)
{
    public string Id => Pacote + "/" + Nome;
}

/// <summary>
/// 30/10: a biblioteca de modelos da engine (<c>biblioteca/pacotes/&lt;pacote&gt;/</c>, fora do git como os samplers): os
/// modelos dos pacotes de artista (PSX Starter Kit, Retro Tree, Kitchen Props...) já cortados para o PS1, cada um um
/// prefab (<see cref="Prefabs"/>, o mesmo formato das cenas) com a textura ao lado em <c>texturas/</c> (no máximo
/// <see cref="ModelTextureImport.MaxSide"/> px) e o <c>LICENCA.txt</c> do pacote. Qualquer jogo põe um modelo numa cena
/// (<see cref="Por"/>): a textura vira uma TIM de 64 px e 4 bits da biblioteca do projeto (a mesma imagem uma vez só) e o objeto leva a UV
/// do artista. O original do pacote não entra no projeto nem no disco.
/// <list type="bullet">
/// <item>o modelo fica em pé na origem: o centro em X e Z no 0 e a base no chão (y = 0; no PS1 o Y cresce para baixo);</item>
/// <item>a UV que passa de 0..1 (a textura repetida) volta para dentro quando o triângulo cabe numa repetição; o que não
/// cabe é contado no aviso (o PS1 não repete a textura sozinho num triângulo com UV);</item>
/// <item>os triângulos são cortados pelo QEM (<see cref="MeshQem"/>, guarda a UV) até o máximo pedido.</item>
/// </list>
/// </summary>
public static class BibliotecaModelos
{
    public const string TexturasFolder = "texturas";
    public const string TexturasSufixo = ".texturas.json";
    public const string LicencaArquivo = "LICENCA.txt";
    public const int TriangulosPadrao = 400;

    /// <summary>A textura do modelo no jogo: 64 px e 16 cores (a TIM de 4 bits, 2 KB da VRAM), o tamanho de um objeto de PS1.</summary>
    public const int TexturaNoJogo = 64;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>A pasta da biblioteca: a variável PS1_BIBLIOTECA_MODELOS, ou biblioteca/pacotes subindo das pastas.</summary>
    public static string? Raiz(string? startDir = null)
    {
        string? env = Environment.GetEnvironmentVariable("PS1_BIBLIOTECA_MODELOS");
        if (!string.IsNullOrEmpty(env) && Directory.Exists(env)) return env;
        foreach (string? start in new[] { startDir, AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (DirectoryInfo? d = start != null ? new DirectoryInfo(start) : null; d != null; d = d.Parent)
            {
                string c = Path.Combine(d.FullName, "biblioteca", "pacotes");
                if (Directory.Exists(c)) return c;
            }
        }
        return null;
    }

    /// <summary>Os modelos da biblioteca (pacote e nome em ordem).</summary>
    public static List<ModeloBiblioteca> Listar(string raiz)
    {
        var r = new List<ModeloBiblioteca>();
        if (!Directory.Exists(raiz)) return r;
        foreach (string p in Directory.GetDirectories(raiz).Order(StringComparer.OrdinalIgnoreCase))
        {
            foreach (string f in Directory.GetFiles(p, "*" + Prefabs.Extension).Order(StringComparer.OrdinalIgnoreCase))
            {
                List<SceneObject> objs = SceneFile.Load(f);
                var (min, max) = Caixa(objs);
                r.Add(new ModeloBiblioteca(Path.GetFileName(p), Path.GetFileName(f)[..^Prefabs.Extension.Length], f,
                    objs.Sum(o => o.Mesh.Triangles.Count), max - min));
            }
        }
        return r;
    }

    /// <summary>Acha um modelo por "pacote/nome" (sem diferença de maiúsculas).</summary>
    public static ModeloBiblioteca? Achar(string raiz, string id) =>
        Listar(raiz).FirstOrDefault(m => string.Equals(m.Id, id.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Lê o modelo do artista (GLB, glTF, OBJ, PLY; o FBX passa pelo conversor do FBX para GLB, que lê a UV e a textura),
    /// corta e grava como o prefab NOME no pacote. A altura (metros), se dada, muda a escala. Devolve o modelo gravado.
    /// </summary>
    public static ModeloBiblioteca Importar(string arquivo, string pacoteDir, string nome, int maxTriangulos = TriangulosPadrao,
                                           float? altura = null, List<string>? avisos = null)
    {
        avisos ??= [];
        LoadedModel model = Carregar(arquivo, avisos);
        var malhas = model.Meshes.Where(m => m.Triangles.Count > 0).ToList();
        if (malhas.Count == 0) throw new InvalidDataException($"'{Path.GetFileName(arquivo)}' não tem triângulos.");
        return ImportarMalhas(malhas, pacoteDir, nome, maxTriangulos, altura, avisos);
    }

    /// <summary>
    /// 10/11/2026 (o bloco J): um modelo por objeto do arquivo (o pacote que traz as pedras, as árvores ou a comida lado a
    /// lado numa cena só). As partes de um objeto com imagens diferentes ficam juntas (o nome antes do " (imagem)"); cada
    /// modelo sai com o nome do objeto e o seu limite de triângulos.
    /// </summary>
    public static List<ModeloBiblioteca> ImportarSeparado(string arquivo, string pacoteDir, int maxTriangulos = TriangulosPadrao,
                                                          float? altura = null, List<string>? avisos = null, HashSet<string>? nomesDoPacote = null)
    {
        avisos ??= [];
        LoadedModel model = Carregar(arquivo, avisos);
        var grupos = model.Meshes.Where(m => m.Triangles.Count > 0)
            .GroupBy(m => { int i = m.Name.IndexOf(" (", StringComparison.Ordinal); return i > 0 ? m.Name[..i] : m.Name; }, StringComparer.Ordinal)
            .ToList();
        if (grupos.Count == 0) throw new InvalidDataException($"'{Path.GetFileName(arquivo)}' não tem triângulos.");
        // a altura pedida vale para o objeto mais alto do arquivo; os outros (o cano ao lado dos personagens) na mesma escala
        float fator = 1f;
        if (altura is > 0)
        {
            float maior = grupos.Max(g => { var (a0, b0) = Caixa([.. g]); return b0.Y - a0.Y; });
            if (maior > 1e-6f) fator = altura.Value / maior;
        }
        var r = new List<ModeloBiblioteca>();
        // os nomes já usados no pacote (vários arquivos com o mesmo objeto "Characters" não se sobrescrevem)
        var usados = nomesDoPacote ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        int copias = 0;
        foreach (var g in grupos)
        {
            // a cópia do mesmo objeto (o "Cookies_004" do "Cookies"): os mesmos triângulos, o mesmo tamanho (cm) e as mesmas
            // imagens; fica só a 1ª (o pacote de cena do mercado trazia 1.770 peças, a maioria cópias)
            var (bmin, bmax) = Caixa([.. g]);
            Vector3 tam = bmax - bmin;
            string assinatura = string.Create(CultureInfo.InvariantCulture,
                $"{g.Sum(m => m.Triangles.Count)}|{MathF.Round(tam.X * 100)}|{MathF.Round(tam.Y * 100)}|{MathF.Round(tam.Z * 100)}|") +
                string.Join(",", g.Select(m => m.SourceImage?.Name ?? "").Order(StringComparer.Ordinal));
            if (!vistos.Add(assinatura))
            {
                copias++;
                continue;
            }
            string chave = System.Text.RegularExpressions.Regex.Replace(g.Key, @"[._]\d{3}$", "");
            string nome = Prefabs.NomeDe(string.IsNullOrWhiteSpace(chave) ? Path.GetFileNameWithoutExtension(arquivo) : chave);
            string unico = nome;
            for (int k = 2; !usados.Add(unico); k++) unico = nome + "_" + k;
            float? alt = altura is > 0 ? (bmax.Y - bmin.Y) * fator : null;
            r.Add(ImportarMalhas([.. g], pacoteDir, unico, maxTriangulos, alt is > 1e-6f ? alt : null, avisos));
        }
        if (copias > 0) avisos.Add($"{copias} cópia(s) do mesmo objeto deixada(s) de fora (a mesma malha, o mesmo tamanho e a mesma imagem).");
        return r;
    }

    private static ModeloBiblioteca ImportarMalhas(List<SceneMesh> malhas, string pacoteDir, string nome, int maxTriangulos, float? altura,
                                                   List<string> avisos)
    {
        nome = Prefabs.NomeDe(nome);

        // a escala pela altura pedida e o modelo em pé na origem (o centro em X/Z, a base em y = 0)
        var (min, max) = Caixa(malhas);
        float escala = altura is > 0 && max.Y - min.Y > 1e-6f ? altura.Value / (max.Y - min.Y) : 1f;
        Vector3 desloca = new((min.X + max.X) / 2, max.Y, (min.Z + max.Z) / 2);

        int total = malhas.Sum(m => m.Triangles.Count);
        Directory.CreateDirectory(Path.Combine(pacoteDir, TexturasFolder));
        var objetos = new List<SceneObject>();
        var texturas = new Dictionary<string, string>(StringComparer.Ordinal);
        var porImagem = new Dictionary<string, string>(StringComparer.Ordinal);
        int foraDaUv = 0;
        foreach (SceneMesh m0 in malhas)
        {
            SceneMesh m = m0.Clone();
            for (int i = 0; i < m.Positions.Count; i++) m.Positions[i] = (m.Positions[i] - desloca) * escala;
            foraDaUv += DobrarUv(m);
            int alvo = Math.Max(4, (int)Math.Round((double)maxTriangulos * m0.Triangles.Count / total));
            if (m.Triangles.Count > alvo) m = MeshQem.Simplify(m, alvo);
            var (a, b) = m.Bounds();
            Vector3 centro = (a + b) / 2;
            for (int i = 0; i < m.Positions.Count; i++) m.Positions[i] -= centro;
            m.SourceImage = null;
            var o = new SceneObject { Name = string.IsNullOrWhiteSpace(m0.Name) ? nome : m0.Name, Mesh = m, Position = centro };
            objetos.Add(o);
            if (m0.SourceImage is { } img && m.Triangles.Any(t => t.Uv != null))
            {
                string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(img.Data))[..12];
                if (!porImagem.TryGetValue(hash, out string? png))
                {
                    png = GravarTextura(img, Path.Combine(pacoteDir, TexturasFolder), avisos);
                    if (png != null) porImagem[hash] = png;
                }
                if (png != null) texturas[o.Id.ToString()] = TexturasFolder + "/" + png;
            }
        }
        if (foraDaUv > 0) avisos.Add($"{nome}: {foraDaUv} triângulo(s) com a textura repetida mais de uma vez (a UV fica presa na borda).");
        // os filhos seguem o 1º objeto, para o grupo andar junto no Studio
        for (int i = 1; i < objetos.Count; i++)
        {
            objetos[i].ParentId = objetos[0].Id;
            objetos[i].Position -= objetos[0].Position;
        }
        string arq = Path.Combine(pacoteDir, nome + Prefabs.Extension);
        SceneFile.SaveObjects(objetos, arq);
        File.WriteAllText(Path.Combine(pacoteDir, nome + TexturasSufixo), JsonSerializer.Serialize(texturas, Json));
        var (cmin, cmax) = Caixa(SceneFile.Load(arq));
        return new ModeloBiblioteca(Path.GetFileName(pacoteDir), nome, arq, objetos.Sum(o => o.Mesh.Triangles.Count), cmax - cmin);
    }

    /// <summary>
    /// As cópias do modelo para uma cena do projeto: Ids novos, o grupo em "em" (metros), girado em Y (graus) e na escala;
    /// as texturas viram TIM do projeto (<see cref="ModelTextureImport"/>; a mesma imagem vira uma só).
    /// </summary>
    /// <remarks>Com <paramref name="semente"/> (31/10), os Ids saem dela e do Id original (o mesmo resultado a cada rodada de um
    /// gerador: o git não vê a cena inteira mudada); sem ela, sorteados (o Studio, que pode pôr o mesmo modelo no mesmo lugar).</remarks>
    public static List<SceneObject> Por(string projectDir, ModeloBiblioteca modelo, Vector3 em, float giroY = 0, float escala = 1,
                                        Dictionary<string, string>? porHash = null, string? semente = null)
    {
        List<SceneObject> lidos = SceneFile.Load(modelo.Arquivo);
        string side = modelo.Arquivo[..^Prefabs.Extension.Length] + TexturasSufixo;
        Dictionary<string, string> tex = File.Exists(side)
            ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(side)) ?? []
            : [];
        string pacoteDir = Path.GetDirectoryName(modelo.Arquivo)!;
        var mapa = lidos.ToDictionary(o => o.Id, o => semente == null ? Guid.NewGuid()
            : new Guid(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(semente + "|" + o.Id.ToString("N"))).AsSpan(0, 16)));
        var giro = Matrix4x4.CreateRotationY(giroY * MathF.PI / 180f);
        var r = new List<SceneObject>();
        foreach (SceneObject o in lidos)
        {
            SceneObject c = o.CloneWithId(mapa[o.Id]);
            if (o.ParentId is { } p && mapa.TryGetValue(p, out Guid np))
            {
                c.ParentId = np; // o filho fica no espaço do pai: só o pai gira e muda de escala
            }
            else
            {
                c.ParentId = null;
                c.Position = em + Vector3.Transform(o.Position * escala, giro);
                c.RotationDegrees = o.RotationDegrees + new Vector3(0, giroY, 0);
                c.Scale = o.Scale * escala;
            }
            if (tex.TryGetValue(o.Id.ToString(), out string? rel) && File.Exists(Path.Combine(pacoteDir, rel)))
            {
                // o rótulo diz de onde veio: pôr o mesmo modelo de novo (o mundo gerado outra vez) usa a mesma TIM
                var img = new ImportedImage($"{Path.GetFileNameWithoutExtension(rel)} ({modelo.Pacote})", File.ReadAllBytes(Path.Combine(pacoteDir, rel)));
                string? nome = TexturePacks.Labels(projectDir)
                    .FirstOrDefault(kv => kv.Value == "Modelo: " + img.Name && File.Exists(TextureLibrary.PathFor(projectDir, kv.Key))).Key
                    ?? ModelTextureImport.Import(projectDir, img, porHash, TexturaNoJogo, fourBit: true);
                if (nome != null) c.Texture = new ObjectTexture(nome);
            }
            r.Add(c);
        }
        return r;
    }

    /// <summary>
    /// S3 (11/11/2026): as malhas do modelo no espaço do prefab (a posição, o giro e a escala de cada peça já aplicados, o pai
    /// antes do filho), cada uma com a textura original do pacote (a imagem da pasta texturas, sem o corte do PS1). Para o
    /// PS2, que leva o modelo inteiro (<see cref="Ps2.Ps2Importar.DaBiblioteca"/>).
    /// </summary>
    public static List<SceneMesh> Malhas(ModeloBiblioteca modelo)
    {
        List<SceneObject> objs = SceneFile.Load(modelo.Arquivo);
        string side = modelo.Arquivo[..^Prefabs.Extension.Length] + TexturasSufixo;
        Dictionary<string, string> tex = File.Exists(side) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(side)) ?? [] : [];
        string pacoteDir = Path.GetDirectoryName(modelo.Arquivo)!;
        var doc = new SceneDocument();
        doc.ReplaceAll(objs);
        var r = new List<SceneMesh>();
        foreach (SceneObject o in doc.Objects)
        {
            if (o.Mesh.Triangles.Count == 0) continue;
            SceneMesh m = o.Mesh.Clone();
            Matrix4x4 w = doc.WorldMatrix(o);
            for (int i = 0; i < m.Positions.Count; i++) m.Positions[i] = Vector3.Transform(m.Positions[i], w);
            m.Name = o.Name;
            if (tex.TryGetValue(o.Id.ToString(), out string? rel) && File.Exists(Path.Combine(pacoteDir, rel)))
                m.SourceImage = new ImportedImage(Path.GetFileNameWithoutExtension(rel), File.ReadAllBytes(Path.Combine(pacoteDir, rel)));
            r.Add(m);
        }
        return r;
    }

    /// <summary>
    /// 30/10: o pacote pode ir num jogo vendido? <c>pacote.json</c> ao lado do LICENCA.txt; sem ele, não (a licença não foi
    /// conferida). O crédito é o que a licença pede no LEIAME do jogo.
    /// </summary>
    public sealed record PacoteInfo(bool Comercial, string Credito = "");

    public const string PacoteArquivo = "pacote.json";
    public const string CreditosArquivo = "creditos_biblioteca.json";

    public static PacoteInfo LerPacote(string pacoteDir)
    {
        string f = Path.Combine(pacoteDir, PacoteArquivo);
        return File.Exists(f) ? JsonSerializer.Deserialize<PacoteInfo>(File.ReadAllText(f), Json) ?? new PacoteInfo(false) : new PacoteInfo(false);
    }

    public static void GravarPacote(string pacoteDir, PacoteInfo info)
    {
        Directory.CreateDirectory(pacoteDir);
        File.WriteAllText(Path.Combine(pacoteDir, PacoteArquivo), JsonSerializer.Serialize(info, Json));
    }

    /// <summary>
    /// Guarda no projeto (<c>creditos_biblioteca.json</c>) o pacote usado e o crédito dele, para o LEIAME. Devolve o erro
    /// (null = pode) quando o pacote não tem licença comercial e o projeto não aceitou isso.
    /// </summary>
    public static string? ConferirUso(string projectDir, ModeloBiblioteca modelo, bool permitirSemLicenca)
    {
        PacoteInfo info = LerPacote(Path.GetDirectoryName(modelo.Arquivo)!);
        if (!info.Comercial && !permitirSemLicenca)
        {
            return $"o pacote '{modelo.Pacote}' não tem licença comercial conferida (pacote.json): use um modelo próprio, ou aceite o risco de propósito";
        }
        string f = Path.Combine(projectDir, CreditosArquivo);
        var creditos = File.Exists(f) ? JsonSerializer.Deserialize<SortedDictionary<string, PacoteInfo>>(File.ReadAllText(f), Json) ?? [] : [];
        if (!creditos.TryGetValue(modelo.Pacote, out PacoteInfo? velho) || velho != info)
        {
            creditos[modelo.Pacote] = info;
            File.WriteAllText(f, JsonSerializer.Serialize(creditos, Json).ReplaceLineEndings("\r\n"));
        }
        return null;
    }

    /// <summary>
    /// A prévia de um modelo (lado x lado px): a vista de 3/4 de cima, com a textura e uma luz simples pela normal, os
    /// triângulos do fundo para a frente (o pintor). Para conferir a conversão antes de pôr no jogo.
    /// </summary>
    public static SKBitmap Previa(ModeloBiblioteca modelo, int lado = 160)
    {
        List<SceneObject> objs = SceneFile.Load(modelo.Arquivo);
        string side = modelo.Arquivo[..^Prefabs.Extension.Length] + TexturasSufixo;
        Dictionary<string, string> tex = File.Exists(side) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(side)) ?? [] : [];
        string pacoteDir = Path.GetDirectoryName(modelo.Arquivo)!;
        var porId = objs.ToDictionary(o => o.Id);
        // a vista: girada 35° em Y e 25° de cima (o Y do PS1 cresce para baixo: a tela usa -Y)
        Matrix4x4 vista = Matrix4x4.CreateRotationY(35 * MathF.PI / 180) * Matrix4x4.CreateRotationX(-25 * MathF.PI / 180);
        var tris = new List<(float Z, SKPoint[] P, SKPoint[] T, SKColor Cor, SKBitmap? Img)>();
        var imgs = new Dictionary<string, SKBitmap?>();
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        Vector3 luz = Vector3.Normalize(new Vector3(0.4f, -0.8f, -0.5f));
        foreach (SceneObject o in objs)
        {
            Vector3 pos = o.Position + (o.ParentId is { } p && porId.TryGetValue(p, out SceneObject? pai) ? pai.Position : Vector3.Zero);
            SKBitmap? img = null;
            if (tex.TryGetValue(o.Id.ToString(), out string? rel))
            {
                if (!imgs.TryGetValue(rel, out img)) imgs[rel] = img = SKBitmap.Decode(Path.Combine(pacoteDir, rel));
            }
            foreach (MeshTriangle t in o.Mesh.Triangles)
            {
                Vector3[] w = [o.Mesh.Positions[t.I0] + pos, o.Mesh.Positions[t.I1] + pos, o.Mesh.Positions[t.I2] + pos];
                Vector3[] v = [.. w.Select(q => Vector3.Transform(new Vector3(q.X, -q.Y, q.Z), vista))];
                foreach (Vector3 q in v)
                {
                    min = Vector3.Min(min, q);
                    max = Vector3.Max(max, q);
                }
                Vector3 n = Vector3.Cross(w[1] - w[0], w[2] - w[0]);
                float l = n.LengthSquared() > 1e-12f ? 0.45f + 0.55f * MathF.Abs(Vector3.Dot(Vector3.Normalize(n), luz)) : 1f;
                SKColor cor = img != null && t.Uv != null ? new SKColor((byte)(255 * l), (byte)(255 * l), (byte)(255 * l))
                    : new SKColor((byte)(t.R * l), (byte)(t.G * l), (byte)(t.B * l));
                SKPoint[] uv = img != null && t.Uv is { } u
                    ? [new(u.A.X * img.Width, u.A.Y * img.Height), new(u.B.X * img.Width, u.B.Y * img.Height), new(u.C.X * img.Width, u.C.Y * img.Height)]
                    : [];
                tris.Add(((v[0].Z + v[1].Z + v[2].Z) / 3, [new(v[0].X, -v[0].Y), new(v[1].X, -v[1].Y), new(v[2].X, -v[2].Y)], uv, cor, uv.Length > 0 ? img : null));
            }
        }
        var bmp = new SKBitmap(lado, lado);
        using var c = new SKCanvas(bmp);
        c.Clear(new SKColor(40, 40, 48));
        if (tris.Count == 0) return bmp;
        float tam = MathF.Max(max.X - min.X, max.Y - min.Y), esc = (lado - 12) / MathF.Max(tam, 1e-4f);
        c.Translate(lado / 2f, lado / 2f);
        c.Scale(esc);
        c.Translate(-(min.X + max.X) / 2, (min.Y + max.Y) / 2);
        foreach (var t in tris.OrderBy(t => t.Z)) // o mais longe (Z menor depois do giro) antes
        {
            using var paint = new SKPaint { IsAntialias = false };
            if (t.Img != null)
            {
                paint.Shader = SKShader.CreateBitmap(t.Img, SKShaderTileMode.Clamp, SKShaderTileMode.Clamp);
                c.DrawVertices(SKVertexMode.Triangles, t.P, t.T, [t.Cor, t.Cor, t.Cor], SKBlendMode.Modulate, null, paint);
            }
            else
            {
                paint.Color = t.Cor;
                c.DrawVertices(SKVertexMode.Triangles, t.P, null, null, paint);
            }
        }
        foreach (SKBitmap? i in imgs.Values) i?.Dispose();
        return bmp;
    }

    /// <summary>O LICENCA.txt do pacote (o texto da licença, de onde veio e a data).</summary>
    public static void GravarLicenca(string pacoteDir, string texto)
    {
        Directory.CreateDirectory(pacoteDir);
        File.WriteAllText(Path.Combine(pacoteDir, LicencaArquivo), texto.ReplaceLineEndings("\r\n"));
    }

    /// <summary>
    /// O modelo do arquivo nos eixos do PS1 (metros). O FBX vira GLB antes (o leitor de FBX do cenário não lê a UV): a
    /// textura ligada ao material vem junto.
    /// </summary>
    public static LoadedModel Carregar(string arquivo, List<string> avisos)
    {
        if (string.Equals(Path.GetExtension(arquivo), ".blend", StringComparison.OrdinalIgnoreCase)) return CarregarBlend(arquivo, avisos);
        if (!string.Equals(Path.GetExtension(arquivo), ".fbx", StringComparison.OrdinalIgnoreCase)) return ModelLoader.Load(arquivo);
        byte[] glb = Ps2.Ps2Fbx.ParaGlb(arquivo, avisos);
        string tmp = Path.Combine(Path.GetTempPath(), "bibmod_" + Guid.NewGuid().ToString("N") + ".glb");
        try
        {
            File.WriteAllBytes(tmp, glb);
            LoadedModel m = ModelLoader.Load(tmp);
            avisos.AddRange(m.Warnings);
            return m;
        }
        finally
        {
            File.Delete(tmp);
        }
    }

    /// <summary>
    /// 10/11/2026 (o bloco J): o .blend pelo Blender da máquina (<see cref="Sprites.SpriteRender3d.AcharBlender"/>), em
    /// segundo plano e sem rodar os scripts do arquivo (<c>--disable-autoexec</c>: o .blend baixado é dado, não programa):
    /// as malhas visíveis num GLB (com as texturas dentro) e o GLB lido como os outros.
    /// </summary>
    public static LoadedModel CarregarBlend(string arquivo, List<string> avisos)
    {
        string blender = Sprites.SpriteRender3d.AcharBlender() ?? throw new InvalidOperationException("o .blend precisa do Blender (a variável PS1_BLENDER ou o Blender 5.0 instalado)");
        string tmp = Path.Combine(Path.GetTempPath(), "bibblend_" + Guid.NewGuid().ToString("N") + ".glb");
        // as imagens que o .blend cita pelo caminho do autor: o Blender procura pelo nome na pasta do arquivo
        const string script = "import bpy,sys,os\n" +
                              "out=sys.argv[sys.argv.index('--')+1]\n" +
                              "bpy.ops.file.find_missing_files(directory=os.path.dirname(bpy.data.filepath))\n" +
                              "bpy.ops.export_scene.gltf(filepath=out,export_format='GLB',use_visible=True,export_apply=True,export_animations=False)\n";
        var psi = new System.Diagnostics.ProcessStartInfo(blender)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string a in new[] { "-b", "--disable-autoexec", Path.GetFullPath(arquivo), "--python-expr", script, "--", tmp }) psi.ArgumentList.Add(a);
        try
        {
            using var proc = System.Diagnostics.Process.Start(psi) ?? throw new InvalidOperationException("o Blender não abriu");
            System.Threading.Tasks.Task<string> so = proc.StandardOutput.ReadToEndAsync(), se = proc.StandardError.ReadToEndAsync();
            if (!proc.WaitForExit(180_000))
            {
                proc.Kill(true);
                throw new TimeoutException($"o Blender passou de 3 minutos em {Path.GetFileName(arquivo)}");
            }
            if (!File.Exists(tmp))
                throw new InvalidDataException($"o Blender não gravou o GLB de {Path.GetFileName(arquivo)}: {(se.Result + so.Result).Trim().Split('\n').LastOrDefault()}");
            LoadedModel m = ModelLoader.Load(tmp);
            avisos.AddRange(m.Warnings);
            return m;
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    /// <summary>Traz a UV de cada triângulo para 0..1 (pela parte inteira do menor U e V); devolve os que não cabem.</summary>
    internal static int DobrarUv(SceneMesh m)
    {
        int fora = 0;
        for (int i = 0; i < m.Triangles.Count; i++)
        {
            if (m.Triangles[i].Uv is not { } uv) continue;
            float u0 = MathF.Min(uv.A.X, MathF.Min(uv.B.X, uv.C.X)), v0 = MathF.Min(uv.A.Y, MathF.Min(uv.B.Y, uv.C.Y));
            float u1 = MathF.Max(uv.A.X, MathF.Max(uv.B.X, uv.C.X)), v1 = MathF.Max(uv.A.Y, MathF.Max(uv.B.Y, uv.C.Y));
            if (u0 >= -1e-4f && v0 >= -1e-4f && u1 <= 1 + 1e-4f && v1 <= 1 + 1e-4f) continue;
            var d = new Vector2(MathF.Floor(u0 + 1e-4f), MathF.Floor(v0 + 1e-4f));
            if (u1 - d.X > 1 + 1e-3f || v1 - d.Y > 1 + 1e-3f) fora++;
            m.Triangles[i] = m.Triangles[i] with { Uv = new TriangleUv(uv.A - d, uv.B - d, uv.C - d) };
        }
        return fora;
    }

    /// <summary>A imagem reduzida (lados em potência de 2, até o máximo do PS1) gravada como PNG; devolve o nome do arquivo.</summary>
    private static string? GravarTextura(ImportedImage img, string pasta, List<string> avisos)
    {
        using SKBitmap? bmp = SKBitmap.Decode(img.Data);
        if (bmp == null)
        {
            avisos.Add($"a imagem '{img.Name}' não abriu (use PNG ou JPG): o objeto fica com a cor.");
            return null;
        }
        static int Pow2(int v)
        {
            int p = 8;
            while (p * 2 <= Math.Min(v, ModelTextureImport.MaxSide)) p *= 2;
            return p;
        }
        int w = Pow2(bmp.Width), h = Pow2(bmp.Height);
        using SKBitmap red = bmp.Width != w || bmp.Height != h ? bmp.Resize(new SKImageInfo(w, h), SKFilterQuality.Medium) : bmp.Copy();
        string nome = Prefabs.NomeDe(img.Name) + ".png";
        for (int i = 2; File.Exists(Path.Combine(pasta, nome)) && !MesmaImagem(Path.Combine(pasta, nome), red); i++)
        {
            nome = Prefabs.NomeDe(img.Name) + "_" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".png";
        }
        using SKData png = red.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(pasta, nome), png.ToArray());
        return nome;
    }

    private static bool MesmaImagem(string arquivo, SKBitmap img)
    {
        using SKBitmap? b = SKBitmap.Decode(arquivo);
        return b != null && b.Width == img.Width && b.Height == img.Height && b.Bytes.AsSpan().SequenceEqual(img.Bytes);
    }

    private static (Vector3 Min, Vector3 Max) Caixa(IEnumerable<SceneMesh> malhas)
    {
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (SceneMesh m in malhas)
        {
            foreach (Vector3 p in m.Positions)
            {
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
        }
        return min.X > max.X ? (Vector3.Zero, Vector3.Zero) : (min, max);
    }

    /// <summary>A caixa do grupo (a posição dos filhos somada à do pai; sem giro nem escala, o jeito em que o prefab é gravado).</summary>
    private static (Vector3 Min, Vector3 Max) Caixa(List<SceneObject> objs)
    {
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        var porId = objs.ToDictionary(o => o.Id);
        foreach (SceneObject o in objs)
        {
            Vector3 pos = o.Position;
            if (o.ParentId is { } p && porId.TryGetValue(p, out SceneObject? pai)) pos += pai.Position;
            foreach (Vector3 q in o.Mesh.Positions)
            {
                min = Vector3.Min(min, q + pos);
                max = Vector3.Max(max, q + pos);
            }
        }
        return min.X > max.X ? (Vector3.Zero, Vector3.Zero) : (min, max);
    }
}
