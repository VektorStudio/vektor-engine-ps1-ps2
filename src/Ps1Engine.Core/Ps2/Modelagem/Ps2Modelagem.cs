using System.Text.Json;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.Ps2.Modelagem;

/// <summary>A origem e a licença de um asset gerado pela aba Modelagem 3D (<c>assets/ia/&lt;asset&gt;.origem.json</c>).</summary>
public sealed class OrigemAsset
{
    public string Fonte { get; set; } = "";
    public string Licenca { get; set; } = "";
    /// <summary>A linha que tem de aparecer nos créditos e no AVISOS.TXT (vazia = nenhuma).</summary>
    public string Atribuicao { get; set; } = "";
    public string Arquivo { get; set; } = "";
    public DateTime Quando { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// A aba 🧱 Modelagem 3D do PS2 (item 38): junta as ferramentas e termina sempre num asset que o build já leva para o
/// jogo (<c>assets/ia/&lt;asset&gt;/</c>, o mesmo formato do <see cref="Ps2Importar"/>), dentro dos limites do PS2 (a
/// redução de polígonos até o limite de faces do <see cref="IaPerfil"/>), com a origem e a licença gravadas ao lado.
/// </summary>
public static class Ps2Modelagem
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    /// <summary>O limite de faces de um objeto de cenário no PS2 (o do tipo Objeto no IaPerfil.Ps2).</summary>
    public static int LimiteFaces => IaPerfil.Ps2.Limites.TryGetValue(IaTipo.Objeto, out var l) ? l.MaxFaces : 2000;

    public static string ArquivoOrigem(string projectDir, string pasta) => Path.Combine(IaOrquestrador.PastaIa(projectDir), pasta + ".origem.json");

    /// <summary>
    /// Grava a malha como um objeto do projeto (reduzida até <paramref name="maxFaces"/>, 0 = o limite do PS2), com a
    /// origem. Devolve a pasta, os triângulos e a memória estimada.
    /// </summary>
    public static (string Pasta, int Triangulos, MemoriaModelo Memoria) CriarAsset(string projectDir, string nome, SceneMesh malha, OrigemAsset origem, int maxFaces = 0)
    {
        if (malha.Triangles.Count == 0) throw new InvalidDataException("a malha saiu vazia");
        int alvo = maxFaces > 0 ? maxFaces : LimiteFaces;
        SceneMesh m = malha.Triangles.Count > alvo ? Otimizacao.Reduzir(malha, alvo) : Otimizacao.Soldar(malha);
        m.Name = nome;
        string pasta = IaOrquestrador.Slug(nome);
        string dir = Path.Combine(IaOrquestrador.PastaIa(projectDir), pasta);
        if (Directory.Exists(dir)) throw new IOException($"Já existe o objeto assets/ia/{pasta}: escolha outro nome.");
        Directory.CreateDirectory(dir);
        SceneFile.SaveObjects([new SceneObject { Name = nome, Mesh = m }], Path.Combine(dir, Ps2Importar.ArquivoModelo));
        var (min, max) = m.Bounds();
        var o = new IaObjeto
        {
            Pasta = pasta, Nome = nome, Pedido = origem.Fonte, Malha = Ps2Importar.ArquivoModelo, Faces = m.Triangles.Count,
            AlturaMetros = MathF.Max(0.01f, max.Y - min.Y),
        };
        o.Marcar(IaEtapa.Modelagem);
        o.Save(dir);
        File.WriteAllText(ArquivoOrigem(projectDir, pasta), JsonSerializer.Serialize(origem, Json));
        return (dir, m.Triangles.Count, Otimizacao.Memoria(m));
    }

    /// <summary>
    /// O tufo de folhagem como objeto do projeto (item 8 das ferramentas estilo Blender): a malha de
    /// <see cref="Folhagem.Tufo"/> em <c>assets/ia/&lt;pasta&gt;/modelo.json</c>, com a textura da folha copiada como
    /// <c>textura.png</c> (ou sem textura). O nome não repete o de outro objeto ("Folhagem", "Folhagem 2"...). Devolve a
    /// pasta e o nome (o que a cena usa).
    /// </summary>
    public static (string Pasta, string Nome) CriarTufo(string projectDir, FolhagemOpcoes opcoes, string? texturaPng, string nomeBase = "Folhagem") =>
        CriarObjeto(projectDir, nomeBase, Folhagem.Tufo(opcoes), texturaPng, "Gerador de folhagem do Studio", "Gerador de folhagem do Studio (cartões cruzados)", opcoes.Altura);

    /// <summary>
    /// Um objeto novo do projeto feito no Studio (a folhagem do item 8, a parte separada do item 2): a malha no
    /// modelo.json, a textura copiada (se houver), o objeto.json e a origem. O nome não repete ("X", "X 2"...).
    /// </summary>
    public static (string Pasta, string Nome) CriarObjeto(string projectDir, string nomeBase, SceneMesh m, string? texturaPng, string pedido, string fonte, float alturaMetros)
    {
        string ia = IaOrquestrador.PastaIa(projectDir);
        Directory.CreateDirectory(ia);
        string nome = nomeBase, pasta = IaOrquestrador.Slug(nome);
        for (int i = 2; Directory.Exists(Path.Combine(ia, pasta)) || File.Exists(ArquivoOrigem(projectDir, pasta)); i++)
        {
            nome = $"{nomeBase} {i}";
            pasta = IaOrquestrador.Slug(nome);
        }
        string dir = Path.Combine(ia, pasta);
        Directory.CreateDirectory(dir);
        m.Name = nome;
        SceneFile.SaveObjects([new SceneObject { Name = nome, Mesh = m }], Path.Combine(dir, Ps2Importar.ArquivoModelo));
        var o = new IaObjeto
        {
            Pasta = pasta, Nome = nome, Pedido = pedido, Malha = Ps2Importar.ArquivoModelo, Faces = m.Triangles.Count,
            AlturaMetros = MathF.Max(0.01f, alturaMetros),
        };
        if (texturaPng != null && File.Exists(texturaPng))
        {
            using SkiaSharp.SKBitmap? b = SkiaSharp.SKBitmap.Decode(texturaPng) ?? throw new InvalidDataException("a textura não abre: " + texturaPng);
            using SkiaSharp.SKData png = b.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(dir, "textura.png"), png.ToArray());
            if (b.Pixels.Any(px => px.Alpha < 128))
                o.Transparencia = "recorte";
            o.Textura = "textura.png";
        }
        o.Marcar(IaEtapa.Modelagem);
        o.Save(dir);
        var origem = new OrigemAsset { Fonte = fonte, Licenca = "própria (gerada no projeto)", Arquivo = texturaPng ?? "" };
        File.WriteAllText(ArquivoOrigem(projectDir, pasta), JsonSerializer.Serialize(origem, Json));
        return (dir, nome);
    }

    /// <summary>As atribuições de todos os assets do projeto (sem repetir), para os créditos e o AVISOS.TXT.</summary>
    public static List<string> Atribuicoes(string projectDir)
    {
        string ia = IaOrquestrador.PastaIa(projectDir);
        if (!Directory.Exists(ia)) return [];
        var r = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string f in Directory.GetFiles(ia, "*.origem.json"))
        {
            try
            {
                if (JsonSerializer.Deserialize<OrigemAsset>(File.ReadAllText(f), Json) is { Atribuicao.Length: > 0 } o) r.Add(o.Atribuicao);
            }
            catch (JsonException)
            {
                // um arquivo quebrado não derruba os créditos
            }
        }
        return [.. r];
    }

    /// <summary>Os programas externos para editar fora (só abrir o que o usuário instalou; nunca embutir): o caminho ou null.</summary>
    public static string? Programa(string nome)
    {
        string[] pastas = [Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)];
        foreach (string pf in pastas.Where(p => p.Length > 0 && Directory.Exists(p)))
        {
            IEnumerable<string> candidatos = nome switch
            {
                "blender" => Directory.Exists(Path.Combine(pf, "Blender Foundation"))
                    ? Directory.GetDirectories(Path.Combine(pf, "Blender Foundation")).OrderDescending(StringComparer.Ordinal).Select(d => Path.Combine(d, "blender.exe"))
                    : [],
                "meshlab" => [Path.Combine(pf, "VCG", "MeshLab", "meshlab.exe")],
                _ => [],
            };
            foreach (string c in candidatos)
                if (File.Exists(c)) return c;
        }
        return null;
    }

    /// <summary>As cópias do antes do UV (item 49g): a textura da projeção em caixa e o modelo, para voltar.</summary>
    public const string TexturaAntes = "textura_caixa.png", ModeloAntes = "modelo_antes_uv.json";

    /// <summary>
    /// Abre o objeto da IA em UV e pinta a textura (item 49g, <see cref="AtlasUv"/>): as cores do próprio modelo (as do
    /// TripoSR, por vértice) e o detalhe do material (a textura_original.png) na força <paramref name="detalhe"/>. Guarda
    /// o antes (<see cref="TexturaAntes"/>, a malha original fica) e troca o objeto para o modelo com UV e a textura nova.
    /// </summary>
    public static AtlasResultado UvEPintar(string projectDir, string pasta, float detalhe = 0.35f, int lado = 128)
    {
        string dir = Path.Combine(IaOrquestrador.PastaIa(projectDir), pasta);
        IaObjeto o = IaObjeto.Load(dir);
        if (o.Malha.Length == 0 || o.Malha == IaOrquestrador.ArquivoPersonagem) throw new InvalidDataException("só objetos com malha (o personagem tem o próprio caminho)");
        string arq = Path.Combine(dir, o.Malha);
        if (!File.Exists(arq)) throw new FileNotFoundException("a malha do objeto não está na pasta", arq);
        SceneMesh m;
        List<System.Numerics.Vector3>? cores = null;
        if (o.Malha == Ps2Importar.ArquivoModelo)
        {
            if (File.Exists(Path.Combine(dir, ModeloAntes))) m = SceneFile.Load(Path.Combine(dir, ModeloAntes))[0].Mesh; // de novo: parte do antes
            else m = SceneFile.Load(arq)[0].Mesh;
        }
        else
        {
            m = IaOrquestrador.LerMalhaDoObjeto(arq, o);
            cores = AtlasUv.CoresDoObj(arq);
        }
        string mat = Path.Combine(dir, "textura_original.png");
        AtlasResultado r = AtlasUv.Fazer(m, cores, File.Exists(mat) ? File.ReadAllBytes(mat) : null, lado, detalhe);
        // o antes: a textura da caixa e (se o modelo já era o .json) o modelo sem UV
        string tex = Path.Combine(dir, "textura.png");
        if (File.Exists(tex) && !File.Exists(Path.Combine(dir, TexturaAntes))) File.Copy(tex, Path.Combine(dir, TexturaAntes));
        if (o.Malha == Ps2Importar.ArquivoModelo && !File.Exists(Path.Combine(dir, ModeloAntes))) File.Copy(arq, Path.Combine(dir, ModeloAntes));
        File.WriteAllBytes(tex, r.Png);
        SceneFile.SaveObjects([new SceneObject { Name = o.Nome, Mesh = r.Malha }], Path.Combine(dir, Ps2Importar.ArquivoModelo));
        if (o.Malha != Ps2Importar.ArquivoModelo) o.MalhaOriginal = o.Malha;
        o.Malha = Ps2Importar.ArquivoModelo;
        o.Textura = "textura.png";
        o.Faces = r.Malha.Triangles.Count;
        o.Save(dir);
        return r;
    }

    /// <summary>
    /// Grava a UV editada no editor de UV (item 3 das ferramentas estilo Blender, 04/11/2026): a malha vai para o modelo do
    /// objeto (<see cref="Ps2Importar.ArquivoModelo"/>, que guarda a UV e a cor de cada face). Se o objeto usava o
    /// malha.obj, ele fica na pasta como a malha original (como no <see cref="UvEPintar"/>). A malha precisa ter os mesmos
    /// triângulos da de antes (o editor só muda a UV).
    /// </summary>
    public static void GravarUv(string projectDir, string pasta, SceneMesh malha)
    {
        string dir = Path.Combine(IaOrquestrador.PastaIa(projectDir), pasta);
        IaObjeto o = IaObjeto.Load(dir);
        SceneMesh antes = Ps2Previa.MalhaStudio(dir, o) ?? throw new InvalidDataException("o objeto não tem malha que o editor de UV abra");
        if (antes.Triangles.Count != malha.Triangles.Count || antes.Positions.Count != malha.Positions.Count)
            throw new InvalidDataException($"a malha mudou de tamanho ({antes.Triangles.Count} → {malha.Triangles.Count} triângulos): o editor de UV só muda a UV");
        SceneFile.SaveObjects([new SceneObject { Name = o.Nome, Mesh = malha }], Path.Combine(dir, Ps2Importar.ArquivoModelo));
        if (o.Malha != Ps2Importar.ArquivoModelo)
        {
            o.MalhaOriginal = o.Malha;
            o.Malha = Ps2Importar.ArquivoModelo;
        }
        o.Faces = malha.Triangles.Count;
        o.Save(dir);
    }

    /// <summary>
    /// Grava a malha editada no Modo Edição do PS2 (item 2 das ferramentas estilo Blender, 04/11/2026) como o modelo do
    /// objeto, mesmo com outro número de triângulos (o editor de UV não deixa: <see cref="GravarUv"/>).
    /// </summary>
    public static void GravarMalha(string projectDir, string pasta, SceneMesh malha)
    {
        if (malha.Triangles.Count == 0) throw new InvalidDataException("a malha ficou sem triângulos");
        string dir = Path.Combine(IaOrquestrador.PastaIa(projectDir), pasta);
        IaObjeto o = IaObjeto.Load(dir);
        SceneFile.SaveObjects([new SceneObject { Name = o.Nome, Mesh = malha }], Path.Combine(dir, Ps2Importar.ArquivoModelo));
        if (o.Malha != Ps2Importar.ArquivoModelo)
        {
            o.MalhaOriginal = o.Malha;
            o.Malha = Ps2Importar.ArquivoModelo;
        }
        o.Faces = malha.Triangles.Count;
        o.Save(dir);
    }

    /// <summary>A cópia da textura de antes da primeira pintura na malha.</summary>
    public const string TexturaAntesDaPintura = "textura_antes_pintura.png";

    /// <summary>
    /// Grava a textura pintada na malha (item 4 das ferramentas estilo Blender, 04/11/2026) como o PNG do objeto, no
    /// tamanho da textura do GS. Na primeira vez guarda a de antes em <see cref="TexturaAntesDaPintura"/>.
    /// </summary>
    public static string GravarTextura(string projectDir, string pasta, int largura, int altura, IReadOnlyList<Assets.Textures.RgbaColor> pixels)
    {
        if (pixels.Count != largura * altura) throw new ArgumentException($"{pixels.Count} pixels para {largura}x{altura}");
        string dir = Path.Combine(IaOrquestrador.PastaIa(projectDir), pasta);
        IaObjeto o = IaObjeto.Load(dir);
        if (o.Textura.Length == 0) o.Textura = "textura.png";
        string arq = Path.Combine(dir, o.Textura);
        string antes = Path.Combine(dir, TexturaAntesDaPintura);
        if (File.Exists(arq) && !File.Exists(antes)) File.Copy(arq, antes);
        using var bmp = new SkiaSharp.SKBitmap(largura, altura, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Unpremul);
        for (int i = 0; i < pixels.Count; i++) bmp.SetPixel(i % largura, i / largura, new SkiaSharp.SKColor(pixels[i].R, pixels[i].G, pixels[i].B, pixels[i].A));
        using SkiaSharp.SKData png = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(arq, png.ToArray());
        o.Save(dir);
        return arq;
    }

    /// <summary>Volta o objeto para antes do UV (a projeção em caixa). 1 = voltou; 0 = não havia o antes.</summary>
    public static bool VoltarDoUv(string projectDir, string pasta)
    {
        string dir = Path.Combine(IaOrquestrador.PastaIa(projectDir), pasta);
        IaObjeto o = IaObjeto.Load(dir);
        string antes = Path.Combine(dir, TexturaAntes);
        if (!File.Exists(antes)) return false;
        File.Copy(antes, Path.Combine(dir, "textura.png"), overwrite: true);
        File.Delete(antes);
        if (File.Exists(Path.Combine(dir, ModeloAntes)))
        {
            File.Copy(Path.Combine(dir, ModeloAntes), Path.Combine(dir, Ps2Importar.ArquivoModelo), overwrite: true);
            File.Delete(Path.Combine(dir, ModeloAntes));
        }
        else if (o.MalhaOriginal.Length > 0 && File.Exists(Path.Combine(dir, o.MalhaOriginal)))
        {
            o.Malha = o.MalhaOriginal;
            o.MalhaOriginal = "";
        }
        o.Save(dir);
        return true;
    }
}
