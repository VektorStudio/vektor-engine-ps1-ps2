using System.Globalization;
using System.Numerics;
using System.Text;
using Ps1Engine.Core.Scene;

namespace Ps1Engine.Core.Ps2.Modelagem;

public sealed record PerfilLowPolyPs2(
    string Id,
    string Nome,
    int TriangulosAlvo,
    float AlturaSugerida,
    int LadoTexturaSugerido,
    int BitsTexturaSugerido,
    string Descricao);

public sealed record OpcoesLowPolyPs2(
    int TriangulosAlvo = 450,
    float AlturaMetros = 1.0f,
    bool PreservarQuinas = true,
    bool PreservarUvSeams = true,
    float AnguloQuinaGraus = 50f,
    bool AssarAoVertice = true,
    bool GerarLods = false,
    int LadoTexturaEstimado = 64,
    int BitsTexturaEstimado = 4);

public sealed record RelatorioLowPolyPs2(
    string ArquivoEntrada,
    string ArquivoSaida,
    int TriangulosAntes,
    int TriangulosDepois,
    double ReducaoPercentual,
    int BytesRamAntes,
    int BytesRamDepois,
    int BytesVramEstimado,
    bool CabeNoLimitePs2,
    IReadOnlyList<string> LodsGerados,
    string Resumo);

/// <summary>
/// Conversor de modelos 3D (.obj, .fbx, .glb, .gltf, .ply, .dae) para low-poly otimizado ao hardware do PlayStation 2,
/// preservando silhueta, quinas vivas (creases), bordas abertas, costuras de UV e assando AO leve por vértice.
/// </summary>
public static class Ps2LowPolyConversor
{
    public const int LimiteVertsSegurosModelo = 9000; // <= 3000 tris por peça (~288 KB RAM EE no modelos_ia.c)

    public static IReadOnlyList<PerfilLowPolyPs2> Perfis { get; } =
    [
        new("arma", "Arma", 350, 0.45f, 64, 4, "Armas de mão e rifles (silhueta nítida, ≤ 350 tris, textura 64×64 4bpp)."),
        new("acessorio", "Acessório", 180, 0.16f, 64, 4, "Miras, silenciadores e itens pequenos (≤ 180 tris)."),
        new("prop", "Prop / Mobília", 450, 1.0f, 64, 8, "Bancos, mesas, caixas e objetos de sala (≤ 450 tris)."),
        new("personagem", "Personagem / NPC", 900, 1.75f, 128, 8, "Corpos articulados e criaturas (≤ 900 tris, 128×128 8bpp)."),
        new("predio", "Prédio / Arquitetura", 1200, 6.0f, 128, 4, "Fachadas, casas e estruturas modulares (≤ 1.200 tris)."),
        new("mapa", "Mapa / Cenário", 3200, 0f, 128, 8, "Grandes mapas externos e chunks (clustering + QEM, ≤ 3.200 tris).")
    ];

    public static PerfilLowPolyPs2 ObterPerfil(string? id) =>
        Perfis.FirstOrDefault(p => string.Equals(p.Id, (id ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ?? Perfis[2];

    public static OpcoesLowPolyPs2 OpcoesDoPerfil(string? perfilId, int? trisOverride = null, bool preservarQuinas = true, bool assarAo = true, bool gerarLods = false)
    {
        PerfilLowPolyPs2 p = ObterPerfil(perfilId);
        return new OpcoesLowPolyPs2(
            TriangulosAlvo: Math.Clamp(trisOverride ?? p.TriangulosAlvo, 8, 12000),
            AlturaMetros: p.AlturaSugerida,
            PreservarQuinas: preservarQuinas,
            PreservarUvSeams: true,
            AnguloQuinaGraus: 50f,
            AssarAoVertice: assarAo,
            GerarLods: gerarLods,
            LadoTexturaEstimado: p.LadoTexturaSugerido,
            BitsTexturaEstimado: p.BitsTexturaSugerido);
    }

    public static SceneMesh MesclarMalhas(IReadOnlyList<SceneMesh> malhas, string nome)
    {
        var unida = new SceneMesh { Name = nome, SourceImage = malhas.FirstOrDefault(m => m.SourceImage != null)?.SourceImage };
        foreach (SceneMesh m in malhas)
        {
            int off = unida.Positions.Count;
            unida.Positions.AddRange(m.Positions);
            foreach (MeshTriangle t in m.Triangles)
                unida.Triangles.Add(t with { I0 = t.I0 + off, I1 = t.I1 + off, I2 = t.I2 + off });
        }
        return unida;
    }

    /// <summary>Aplica AO leve de cavidade baseado na distância relativa vertical e na normal da face (sem custo em runtime no PS2).</summary>
    public static void AssarAoVerticeLeve(SceneMesh malha)
    {
        if (malha.Positions.Count == 0 || malha.Triangles.Count == 0) return;
        var (mn, mx) = malha.Bounds();
        float altura = MathF.Max(mx.Y - mn.Y, 1e-4f);
        for (int i = 0; i < malha.Triangles.Count; i++)
        {
            MeshTriangle t = malha.Triangles[i];
            Vector3 a = malha.Positions[t.I0], b = malha.Positions[t.I1], c = malha.Positions[t.I2];
            Vector3 n = Vector3.Cross(b - a, c - a);
            float ny = n.LengthSquared() > 1e-16f ? Vector3.Normalize(n).Y : 0f;
            float yMed = ((a.Y + b.Y + c.Y) / 3f - mn.Y) / altura;
            // Mantém silhueta clara em cima e escurece levemente a base/inferior para dar profundidade instantânea
            float fator = Math.Clamp(0.76f + 0.16f * yMed + 0.12f * ny, 0.62f, 1.04f);
            byte r = (byte)Math.Clamp(t.R * fator, 0f, 255f);
            byte g = (byte)Math.Clamp(t.G * fator, 0f, 255f);
            byte bl = (byte)Math.Clamp(t.B * fator, 0f, 255f);
            malha.Triangles[i] = t with { R = r, G = g, B = bl };
        }
    }

    public static void SalvarObj(SceneMesh m, string pathObj)
    {
        string? dir = Path.GetDirectoryName(pathObj);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("# Convertido pelo Vektor Engine PS2 Low-Poly Conversor (QEM + Quinas + UV Seams)");
        foreach (Vector3 p in m.Positions)
            sb.AppendLine(ci, $"v {p.X:0.######} {-p.Y:0.######} {-p.Z:0.######}");
        var uvs = new StringBuilder();
        var faces = new StringBuilder();
        int vt = 0;
        foreach (MeshTriangle t in m.Triangles)
        {
            if (t.Uv is { } uv)
            {
                uvs.AppendLine(ci, $"vt {uv.A.X:0.######} {1f - uv.A.Y:0.######}");
                uvs.AppendLine(ci, $"vt {uv.B.X:0.######} {1f - uv.B.Y:0.######}");
                uvs.AppendLine(ci, $"vt {uv.C.X:0.######} {1f - uv.C.Y:0.######}");
                faces.AppendLine(ci, $"f {t.I0 + 1}/{vt + 1} {t.I1 + 1}/{vt + 2} {t.I2 + 1}/{vt + 3}");
                vt += 3;
            }
            else
            {
                faces.AppendLine(ci, $"f {t.I0 + 1} {t.I1 + 1} {t.I2 + 1}");
            }
        }
        sb.Append(uvs);
        sb.Append(faces);
        File.WriteAllText(pathObj, sb.ToString(), new UTF8Encoding(false));
    }

    public static RelatorioLowPolyPs2 ConverterArquivo(string inputPath, string outputObjPath, OpcoesLowPolyPs2 opcoes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputObjPath);
        ArgumentNullException.ThrowIfNull(opcoes);
        if (!File.Exists(inputPath)) throw new FileNotFoundException($"Arquivo 3D não encontrado: {inputPath}", inputPath);

        LoadedModel carregado = ModelLoader.Load(inputPath);
        string nomeBase = Path.GetFileNameWithoutExtension(outputObjPath);
        SceneMesh original = MesclarMalhas(carregado.Meshes, nomeBase);
        int trisAntes = original.Triangles.Count;
        if (trisAntes == 0) throw new InvalidDataException($"O arquivo '{inputPath}' não possui triângulos válidos.");

        SceneMesh otimizada = Otimizacao.ReduzirQualidade(
            original,
            opcoes.TriangulosAlvo,
            opcoes.PreservarQuinas,
            opcoes.PreservarUvSeams,
            opcoes.AnguloQuinaGraus);
        if (opcoes.AssarAoVertice) AssarAoVerticeLeve(otimizada);

        SalvarObj(otimizada, outputObjPath);

        var lodsGerados = new List<string>();
        if (opcoes.GerarLods)
        {
            string dir = Path.GetDirectoryName(outputObjPath) ?? ".";
            string stem = Path.GetFileNameWithoutExtension(outputObjPath);
            int idx = 1;
            foreach (SceneMesh lod in Otimizacao.Lods(otimizada))
            {
                string pLod = Path.Combine(dir, $"{stem}_lod{idx++}.obj");
                SalvarObj(lod, pLod);
                lodsGerados.Add(pLod);
            }
        }

        int trisDepois = otimizada.Triangles.Count;
        double pct = trisAntes > 0 ? Math.Max(0.0, (1.0 - (double)trisDepois / trisAntes) * 100.0) : 0.0;
        MemoriaModelo memAntes = Otimizacao.Memoria(original, opcoes.LadoTexturaEstimado, opcoes.BitsTexturaEstimado);
        MemoriaModelo memDepois = Otimizacao.Memoria(otimizada, opcoes.LadoTexturaEstimado, opcoes.BitsTexturaEstimado);
        bool cabe = memDepois.Vertices <= LimiteVertsSegurosModelo;

        string resumo = string.Create(CultureInfo.InvariantCulture,
            $"{trisAntes:N0} → {trisDepois:N0} tris ({pct:0.0}% reduzido) · RAM EE: {memAntes.BytesRam / 1024.0:0.0} → {memDepois.BytesRam / 1024.0:0.0} KB · {(cabe ? "CABE COM FOLGA NO PS2" : "AINDA ALTO — reduza mais")}");

        return new RelatorioLowPolyPs2(
            inputPath,
            outputObjPath,
            trisAntes,
            trisDepois,
            Math.Round(pct, 2),
            memAntes.BytesRam,
            memDepois.BytesRam,
            memDepois.BytesVram,
            cabe,
            lodsGerados,
            resumo);
    }

    public static (RelatorioLowPolyPs2 Relatorio, Ps2Importacao Importacao) ConverterEImportarParaProjeto(
        string inputPath, string projectDir, string nomeObjeto, OpcoesLowPolyPs2 opcoes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDir);
        ArgumentException.ThrowIfNullOrWhiteSpace(nomeObjeto);
        if (!Ps2Projeto.EhPs2(projectDir)) throw new ArgumentException("Não é um projeto de PS2 (falta ps2projeto.json).", nameof(projectDir));

        string tempDir = Directory.CreateTempSubdirectory("ps2lowpoly_").FullName;
        try
        {
            string outObj = Path.Combine(tempDir, nomeObjeto + ".obj");
            RelatorioLowPolyPs2 rel = ConverterArquivo(inputPath, outObj, opcoes);
            float altura = opcoes.AlturaMetros >= 0.02f ? Math.Clamp(opcoes.AlturaMetros, 0.02f, 50f) : 1.0f;
            Ps2Importacao imp = Ps2Importar.Modelo(projectDir, outObj, nomeObjeto, altura);
            return (rel, imp);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }
}
