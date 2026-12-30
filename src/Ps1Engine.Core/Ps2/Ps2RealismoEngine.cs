using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using SkiaSharp;

namespace Ps1Engine.Core.Ps2;

public sealed record AnaliseRaytracingPs2(
    ResolucaoTelaPs2 LarguraAltura,
    long CiclosEePorQuadro60Fps,
    long CiclosRayBrutoEstimado,
    double MultiplicadorSobrecargaBruta,
    int RaiosCoerentesTempoRealMax,
    double CustoRaiosEsparsosPercentualEe,
    double MargemLivreConsolePercentual,
    string VereditoTecnico,
    IReadOnlyList<string> EstrategiaHibridaAprovada);

public readonly record struct ResolucaoTelaPs2(int Largura, int Altura)
{
    public int Pixels => Largura * Altura;
}

public sealed record SondaPrtAssada(
    string Sala,
    float X,
    float Y,
    float Z,
    float Raio,
    float AoMedio,
    float[] C0,
    float[] C1,
    float[] C2,
    float[] C3,
    string Nome = "",
    bool Manual = false);

public sealed record ResultadoBakePrtPs2(
    int SalasProcessadas,
    int SondasGeradas,
    int RaiosTracadosTotal,
    float AoMedioGlobal,
    string CaminhoJson,
    string CaminhoHeaderC99,
    int SondasManuais = 0,
    int SondasAuto = 0,
    int BloqueadoresUsados = 0);

public sealed record RegiaoVramGs(
    string Nome,
    string Categoria,
    int PaginaInicial,
    int Paginas8Kb,
    int BytesUteis,
    string CorHex);

public sealed record RelatorioVramGs4Mb(
    int BitsTela,
    int PaginasTotais,
    int PaginasUsadas,
    int PaginasLivres,
    int BytesLivresTexturas,
    int PageBreaksEstimados,
    bool UsaAnelStreaming,
    string Resumo,
    IReadOnlyList<RegiaoVramGs> Regioes);

public sealed record ResultadoVktPak(
    string CaminhoArquivo,
    int TotalBytes,
    uint Crc32,
    int Secoes,
    IReadOnlyList<string> DetalhesSecoes);

public sealed record MaterialFalsaFisicaGs(
    string Id,
    int EnumC99,
    string Nome,
    string IntencaoArtista,
    int PassesGs,
    bool UsaFogGs,
    bool UsaDitherCrt,
    int FatiasNeblina,
    double MultiplicadorOverdraw,
    string ReceitaSilicio);

public sealed record Arena32MbParticao(
    string Nome,
    int CapacidadeBytes,
    int UsadoEstimadoBytes,
    string PoliticaReset,
    string Papel);

public sealed record AlertaBiomaPs2(
    string Frente,
    string MelhorAposta,
    string ArmadilhaDetectada,
    bool Critico);

public sealed record AuditoriaRealismoPs2(
    AnaliseRaytracingPs2 Raytracing,
    RelatorioVramGs4Mb VramGs,
    IReadOnlyList<Arena32MbParticao> Arenas32Mb,
    IReadOnlyList<AlertaBiomaPs2> Biomas,
    IReadOnlyList<MaterialFalsaFisicaGs> MateriaisDisponiveis,
    string MaterialAtivoId);

/// <summary>
/// Toolchain moderno de PC para o PlayStation 2 (Fases 1 a 5):
/// - Análise matemática real de viabilidade de Raytracing no EE/VU1/GS preservando >85% de margem livre;
/// - Baker real de Raytracing Hemisférico Offline (AO + 1-bounce Color Bleeding → Harmônicos Esféricos PRT/SH1 C0..C3);
/// - Bin-packer determinístico dos 4 MB da GS eDRAM (512 páginas de 8 KB) com cálculo de Page Breaks e mapa PNG SkiaSharp;
/// - Compilador e validador binário .vktpak ("VTPK") alinhado em 128B / 16B QWC com CRC32 IEEE idêntico ao C99;
/// - Compilador declarativo de materiais de "falsa física" do GS + auditoria das 5 Arenas nos 32 MB e dos 5 Biomas.
/// </summary>
public static class Ps2RealismoEngine
{
    public const uint MagicVtpk = 0x4B505456u; // "VTPK" little-endian
    public const int GsTotalBytes = 4 * 1024 * 1024; // 4.194.304 bytes
    public const int GsPageBytes = 8192; // 8 KB por página do GS
    public const int GsTotalPages = GsTotalBytes / GsPageBytes; // 512 páginas

    private static readonly uint[] s_crc32Nibble =
    [
        0x00000000u, 0x1DB71064u, 0x3B6E20C8u, 0x26D930ACu,
        0x76DC4190u, 0x6B6B51F4u, 0x4DB26158u, 0x5005713Cu,
        0xEDB88320u, 0xF00F9344u, 0xD6D6A3E8u, 0xCB61B38Cu,
        0x9B64C2B0u, 0x86D3D2D4u, 0xA00AE278u, 0xBDBDF21Cu
    ];

    private static readonly JsonSerializerOptions s_jsonOpts = new() { WriteIndented = true };

    /// <summary>CRC32 IEEE 802.3 idêntico byte a byte ao <c>Vkt_Crc32</c> em <c>realismo_ps2.c</c>.</summary>
    public static uint Crc32Vkt(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFFu;
        for (int i = 0; i < data.Length; i++)
        {
            byte b = data[i];
            crc = s_crc32Nibble[(int)((crc ^ b) & 0x0Fu)] ^ (crc >> 4);
            crc = s_crc32Nibble[(int)((crc ^ (b >> 4)) & 0x0Fu)] ^ (crc >> 4);
        }
        return ~crc;
    }

    public static IReadOnlyList<MaterialFalsaFisicaGs> CatalogoMateriaisGs() =>
    [
        new(
            "opaco_prt",
            0,
            "Concreto / Arquitetura PRT + Vertex AO",
            "Superfície fosca realista com oclusão de cavidades e rebote difuso colorido interpolado na VU1.",
            PassesGs: 1,
            UsaFogGs: true,
            UsaDitherCrt: true,
            FatiasNeblina: 0,
            MultiplicadorOverdraw: 1.00,
            ReceitaSilicio: "1 passe VU1 SH1 (endereços 1016..1019) + textura 4/8bpp swizzled + Z-Write ligado."),
        new(
            "parede_umida_noir",
            1,
            "Parede Úmida / Asfalto Molhado Noir",
            "Superfície escura úmida com brilho especular rasante convincente e contraste cinematográfico.",
            PassesGs: 2,
            UsaFogGs: true,
            UsaDitherCrt: true,
            FatiasNeblina: 0,
            MultiplicadorOverdraw: 1.35,
            ReceitaSilicio: "Passe 1: Albedo PRT opaco · Passe 2: VU1Motor_Reflexo GEQUAL somado (Cd + Cs*44/128) sem gravar Z."),
        new(
            "metal_matcap",
            2,
            "Metal Escovado / Armadura Matcap Esférico",
            "Reflexo metálico anisotrópico falso sem custo de raytracing nem cubemap pesado.",
            PassesGs: 2,
            UsaFogGs: true,
            UsaDitherCrt: false,
            FatiasNeblina: 0,
            MultiplicadorOverdraw: 1.25,
            ReceitaSilicio: "Normal transformada na VU1 → UV esférico (S=0.5+0.5*nx, T=0.5-0.5*ny) em matcap 64×64 residente."),
        new(
            "folhagem_podada",
            3,
            "Mata / Floresta Podada Anti-Overdraw",
            "Troncos sólidos com Vertex AO + copa em cards cruzados com alpha-test estrito e anéis de HLOD.",
            PassesGs: 1,
            UsaFogGs: true,
            UsaDitherCrt: true,
            FatiasNeblina: 0,
            MultiplicadorOverdraw: 1.15,
            ReceitaSilicio: "ATST=GEQUAL (128) + Z-Write sólido no miolo + transição para billboard assado a 35–60 m."),
        new(
            "espelho_stencil",
            4,
            "Piso Espelhado / Poça Reflexiva Planar",
            "Reflexo planar nítido limitado a áreas de piso via máscara de alfa do FRAME (FBMSK).",
            PassesGs: 2,
            UsaFogGs: true,
            UsaDitherCrt: true,
            FatiasNeblina: 0,
            MultiplicadorOverdraw: 1.45,
            ReceitaSilicio: "Piso grava máscara no bit de alfa + geometria espelhada clipada com mistura FIX=56/128."),
        new(
            "neblina_fatias_crt",
            5,
            "Neblina Volumétrica em Fatias + Dither CRT 4×4",
            "Atmosfera densa de terror/vale sem empilhar dezenas de partículas transparentes nem criar faixas (banding).",
            PassesGs: 1,
            UsaFogGs: true,
            UsaDitherCrt: true,
            FatiasNeblina: 3,
            MultiplicadorOverdraw: 1.27,
            ReceitaSilicio: "Fog linear nativo do GS no horizonte + 3 fatias espaçadas de alfa baixo (FIX=28/128) + matriz DIMX Bayer 4×4.")
    ];

    /// <summary>
    /// Analisa matematicamente a viabilidade de Raytracing na arquitetura real do PlayStation 2
    /// (EE 294,912 MHz, VU1 16 KB, GS 2,4 Gpixels/s 4 MB eDRAM) e define o orçamento híbrido ideal.
    /// </summary>
    public static AnaliseRaytracingPs2 AnalisarRaytracingPs2(string? projectDir = null)
    {
        const long EeClockHz = 294_912_000L;
        const long CiclosQuadro60 = EeClockHz / 60L; // 4.915.200 ciclos/quadro
        var res = new ResolucaoTelaPs2(640, 448);

        // Raytracing bruto por pixel (1 primário + 1 sombra + 1 rebote = 860.160 raios/quadro × ~210 ciclos BVH+tri+cache miss)
        long ciclosBrutos = (long)res.Pixels * 3L * 210L;
        double sobrecarga = Math.Round((double)ciclosBrutos / CiclosQuadro60, 1);

        int caixasCena = 24;
        if (!string.IsNullOrWhiteSpace(projectDir) && Directory.Exists(projectDir) && Ps2Projeto.EhPs2(projectDir))
        {
            List<SalaCena> salas = Ps2Cena.Ler(projectDir);
            if (salas.Count > 0)
                caixasCena = Math.Max(8, salas.Max(s => s.Objetos.Count));
        }

        // Lote esparso coerente (Vkt_RaycastBatch): 48 raios/quadro × caixas filtradas (~36 ciclos/caixa slab sem branch)
        const int RaiosTempoReal = 48;
        int caixasTestadas = Math.Min(caixasCena, 48);
        long ciclosEsparsos = (long)RaiosTempoReal * caixasTestadas * 38L;
        double pctEeRaios = Math.Round(ciclosEsparsos * 100.0 / CiclosQuadro60, 2);

        // Margem livre preservada para geometria detalhada, IA, Lua, física e streaming
        double margemLivre = Math.Round(Math.Clamp(100.0 - (12.5 + pctEeRaios), 75.0, 92.0), 1);

        string veredito =
            $"Raytracing bruto por pixel em 640×448 exigiria ~{sobrecarga.ToString("0.0", CultureInfo.InvariantCulture)}× toda a CPU do EE (inviável a 60 FPS e desperdiça o rasterizador de 2,4 Gpixels/s do GS). " +
            $"A solução híbrida implementada entrega iluminação indireta realista com 0 raios/quadro na VU1 (Bake Raytraced PRT/SH1 + Vertex AO no PC) + " +
            $"até {RaiosTempoReal} raios coerentes/quadro em tempo real no EE ({pctEeRaios.ToString("0.##", CultureInfo.InvariantCulture)}% da CPU), deixando {margemLivre.ToString("0.#", CultureInfo.InvariantCulture)}% de margem livre no hardware para cenários ultra detalhados!";

        string[] estrategia =
        [
            "1. GI & Rebote Difuso Offline (0 ciclos de raio na VU1): Path-tracing hemisférico no PC destilado em sondas SH1 (C0..C3 nos registradores 1016..1019 da VU1) e Vertex AO.",
            "2. Raycast Coerente Esparso em Tempo Real (< 3% do EE): até 48–64 raios slab-AABB alinhados a 16B por quadro para oclusão de lanterna/sol, abafamento acústico da SPU2 e recorte de reflexos.",
            "3. Sub-passes de 'Falsa Física' no GS: reflexos molhados rasantes, matcaps esféricos 64×64 e neblina volumétrica em 2–4 fatias com Dither CRT Bayer 4×4.",
            "4. Arenas Determinísticas de 32 MB + .vktpak 128B/16B: zero malloc em runtime e streaming DMA/VIF em double-buffer com corte preventivo de HLOD distante."
        ];

        return new AnaliseRaytracingPs2(
            res,
            CiclosQuadro60,
            ciclosBrutos,
            sobrecarga,
            RaiosTempoReal,
            pctEeRaios,
            margemLivre,
            veredito,
            estrategia);
    }

    /// <summary>Lê as sondas PRT/SH1 previamente assadas em <c>build/gi_prt_sondas.json</c> (vazio se não existir).</summary>
    public static List<SondaPrtAssada> LerSondasAssadas(string projectDir)
    {
        if (string.IsNullOrWhiteSpace(projectDir)) return [];
        string jsonPath = Path.Combine(projectDir, "build", "gi_prt_sondas.json");
        if (!File.Exists(jsonPath)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<SondaPrtAssada>>(File.ReadAllText(jsonPath), s_jsonOpts) ?? [];
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return [];
        }
    }

    /// <summary>Gera 3 sondas PRT/SH1 manuais iniciais editáveis em torno do centro geométrico da sala.</summary>
    public static List<SondaPrtCena> GerarSondasIniciais(SalaCena sala)
    {
        ArgumentNullException.ThrowIfNull(sala);
        Vector3 centro = sala.Objetos.Count > 0
            ? new Vector3(sala.Objetos.Average(o => o.X), 1.4f, sala.Objetos.Average(o => o.Z))
            : sala.Luzes.Count > 0
                ? new Vector3(sala.Luzes.Average(l => l.X), 1.4f, sala.Luzes.Average(l => l.Z))
                : new Vector3(0f, 1.4f, 0f);
        return
        [
            new SondaPrtCena { Nome = "centro", X = MathF.Round(centro.X, 2), Y = 1.4f, Z = MathF.Round(centro.Z, 2), Raio = 6.5f, UsaRebote = true, UsaAo = true },
            new SondaPrtCena { Nome = "leste", X = MathF.Round(centro.X + 3.0f, 2), Y = 1.4f, Z = MathF.Round(centro.Z, 2), Raio = 6.0f, UsaRebote = true, UsaAo = true },
            new SondaPrtCena { Nome = "oeste", X = MathF.Round(centro.X - 3.0f, 2), Y = 1.4f, Z = MathF.Round(centro.Z, 2), Raio = 6.0f, UsaRebote = true, UsaAo = true }
        ];
    }

    /// <summary>
    /// Executa raytracing hemisférico real no PC sobre as salas, caixas bloqueadoras e lâmpadas do projeto PS2,
    /// respeitando sondas manuais (<see cref="SalaCena.Sondas"/>) e a flag <see cref="ObjetoCena.BloqueiaRaio"/>.
    /// Quando a sala não possui sondas manuais, usa uma grade automática inicial de 3 pontos.
    /// </summary>
    public static ResultadoBakePrtPs2 AssarIluminacaoPrtRaytracing(string projectDir, int raiosHemisferio = 24)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDir);
        raiosHemisferio = Math.Clamp(raiosHemisferio, 8, 128);

        List<SalaCena> salas = Ps2Projeto.EhPs2(projectDir) ? Ps2Cena.Ler(projectDir) : [];
        if (salas.Count == 0)
        {
            salas =
            [
                new SalaCena
                {
                    Nome = "sala_principal",
                    Luzes = [new LuzCena { X = 0f, Y = 2.8f, Z = 0f, R = 1.0f, G = 0.92f, B = 0.78f, Alcance = 9f, Sombra = true }]
                }
            ];
        }

        Vector3[] dirs = GerarEsferaFibonacci(raiosHemisferio);
        var sondas = new List<SondaPrtAssada>();
        int totalRaios = 0;
        int sondasManuais = 0;
        int sondasAuto = 0;
        int bloqueadoresUsados = 0;
        float somaAo = 0f;

        foreach (SalaCena sala in salas)
        {
            var caixas = new List<(Vector3 Min, Vector3 Max, Vector3 Albedo)>();
            foreach (ObjetoCena obj in sala.Objetos)
            {
                if (!obj.BloqueiaRaio) continue;
                float s = Math.Max(0.25f, obj.Escala);
                var centro = new Vector3(obj.X, obj.Y + s * 0.5f, obj.Z);
                var meio = new Vector3(s * 0.6f, s * 0.6f, s * 0.6f);
                uint h = Fnv1aSimples(obj.Modelo);
                var albedo = new Vector3(
                    0.35f + ((h & 0xFFu) / 255f) * 0.45f,
                    0.35f + (((h >> 8) & 0xFFu) / 255f) * 0.45f,
                    0.35f + (((h >> 16) & 0xFFu) / 255f) * 0.45f);
                caixas.Add((centro - meio, centro + meio, albedo));
            }
            bloqueadoresUsados += caixas.Count;

            List<(SondaPrtCena Spec, bool Manual)> pontosSonda;
            if (sala.Sondas.Count > 0)
            {
                pontosSonda = [.. sala.Sondas.Select(sp => (sp, true))];
                sondasManuais += pontosSonda.Count;
            }
            else
            {
                pontosSonda = [.. GerarSondasIniciais(sala).Select(sp => (sp, false))];
                sondasAuto += pontosSonda.Count;
            }

            foreach (var (spec, ehManual) in pontosSonda)
            {
                var pt = new Vector3(spec.X, spec.Y, spec.Z);
                float raioSonda = Math.Clamp(spec.Raio, 0.25f, 64f);
                Vector3 sh0 = Vector3.Zero; // X
                Vector3 sh1 = Vector3.Zero; // Y
                Vector3 sh2 = Vector3.Zero; // Z
                Vector3 sh3 = new(0.18f, 0.19f, 0.22f); // Ambiente base noturna limpa

                // 1. Luz direta com raio de sombra dura/contato
                foreach (LuzCena luz in sala.Luzes)
                {
                    var lPos = new Vector3(luz.X, luz.Y, luz.Z);
                    Vector3 delta = lPos - pt;
                    float dist = delta.Length();
                    float alc = Math.Max(0.5f, luz.Alcance);
                    if (dist >= alc) continue;

                    Vector3 dirLuz = dist > 1e-4f ? delta / dist : Vector3.UnitY;
                    totalRaios++;
                    bool bloqueado = luz.Sombra && RaioCruzaAlgumaCaixa(pt, dirLuz, dist, caixas, out _, out _);
                    if (bloqueado) continue;

                    float att = 1f - dist / alc;
                    att *= att;
                    var corLuz = new Vector3(luz.R, luz.G, luz.B) * att;
                    sh0 += corLuz * (0.5f * dirLuz.X);
                    sh1 += corLuz * (0.5f * dirLuz.Y);
                    sh2 += corLuz * (0.5f * dirLuz.Z);
                    sh3 += corLuz * 0.28f;
                }

                // 2. Raios hemisféricos/esféricos para AO + 1 rebote difuso (color bleeding)
                int livres = 0;
                Vector3 acumuladorRebote = Vector3.Zero;
                if (spec.UsaAo || spec.UsaRebote)
                {
                    foreach (Vector3 d in dirs)
                    {
                        totalRaios++;
                        if (RaioCruzaAlgumaCaixa(pt, d, Math.Min(raioSonda, 6.0f), caixas, out float tHit, out Vector3 albedoHit))
                        {
                            if (spec.UsaRebote)
                            {
                                Vector3 pontoHit = pt + d * (tHit * 0.98f);
                                Vector3 luzNoHit = new(0.12f, 0.12f, 0.14f);
                                foreach (LuzCena luz in sala.Luzes)
                                {
                                    var lPos = new Vector3(luz.X, luz.Y, luz.Z);
                                    Vector3 dl = lPos - pontoHit;
                                    float distL = dl.Length();
                                    if (distL < luz.Alcance && distL > 1e-4f)
                                    {
                                        totalRaios++;
                                        if (!RaioCruzaAlgumaCaixa(pontoHit, dl / distL, distL, caixas, out _, out _))
                                        {
                                            float a = 1f - distL / luz.Alcance;
                                            luzNoHit += new Vector3(luz.R, luz.G, luz.B) * (a * a * 0.55f);
                                        }
                                    }
                                }
                                Vector3 bounce = albedoHit * luzNoHit * (1f / (1f + tHit * 0.35f));
                                acumuladorRebote += bounce;
                                sh0 += bounce * (0.35f * d.X / dirs.Length);
                                sh1 += bounce * (0.35f * d.Y / dirs.Length);
                                sh2 += bounce * (0.35f * d.Z / dirs.Length);
                            }
                        }
                        else
                        {
                            livres++;
                        }
                    }
                }

                float ao = spec.UsaAo ? (float)livres / dirs.Length : 1.0f;
                somaAo += ao;
                Vector3 reboteMedio = spec.UsaRebote ? acumuladorRebote / dirs.Length : Vector3.Zero;
                sh3 = sh3 * (0.45f + 0.55f * ao) + reboteMedio * 0.65f;

                sondas.Add(new SondaPrtAssada(
                    sala.Nome,
                    pt.X,
                    pt.Y,
                    pt.Z,
                    Raio: raioSonda,
                    AoMedio: MathF.Round(ao, 3),
                    C0: [MathF.Round(sh0.X, 4), MathF.Round(sh0.Y, 4), MathF.Round(sh0.Z, 4), 0f],
                    C1: [MathF.Round(sh1.X, 4), MathF.Round(sh1.Y, 4), MathF.Round(sh1.Z, 4), 0f],
                    C2: [MathF.Round(sh2.X, 4), MathF.Round(sh2.Y, 4), MathF.Round(sh2.Z, 4), 0f],
                    C3: [MathF.Round(sh3.X, 4), MathF.Round(sh3.Y, 4), MathF.Round(sh3.Z, 4), 0f],
                    Nome: spec.Nome,
                    Manual: ehManual));
            }
        }

        string buildDir = Path.Combine(projectDir, "build");
        Directory.CreateDirectory(buildDir);
        string jsonPath = Path.Combine(buildDir, "gi_prt_sondas.json");
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(sondas, s_jsonOpts), new UTF8Encoding(false));

        string headerPath = Path.Combine(buildDir, "gi_prt_ia.h");
        File.WriteAllText(headerPath, GerarHeaderSondasC99(sondas), new UTF8Encoding(false));

        float aoGlobal = sondas.Count > 0 ? MathF.Round(somaAo / sondas.Count, 3) : 1f;
        return new ResultadoBakePrtPs2(salas.Count, sondas.Count, totalRaios, aoGlobal, jsonPath, headerPath, sondasManuais, sondasAuto, bloqueadoresUsados);
    }

    /// <summary>
    /// Executa o bin-packing determinístico das 512 páginas de 8 KB (4 MiB) do Graphics Synthesizer,
    /// separando FB0, FB1, Z-Buffer (16-bit vs 32-bit), Fontes/HUD, Atlas Residentes (maiores primeiro) e CLUTs.
    /// </summary>
    public static RelatorioVramGs4Mb EmpacotarVramGs4Mb(string projectDir, string? forcarTelaBits = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDir);
        Ps2ProjetoInfo? info = Ps2Projeto.EhPs2(projectDir) ? Ps2Projeto.Info(projectDir) : null;
        string telaStr = forcarTelaBits ?? info?.Tela ?? "32";
        int bits = string.Equals(telaStr.Trim(), "16", StringComparison.Ordinal) ? 16 : 32;
        int bytesPorPixel = bits == 16 ? 2 : 4;

        int bytesBufferTela = 640 * 448 * bytesPorPixel; // 573.440 B (16-bit) ou 1.146.880 B (32-bit)
        int pagsBuffer = (bytesBufferTela + GsPageBytes - 1) / GsPageBytes; // 70 págs (16-bit) ou 140 págs (32-bit)

        var regioes = new List<RegiaoVramGs>();
        int cursor = 0;

        regioes.Add(new RegiaoVramGs("Framebuffer 0 (640×448)", "Display", cursor, pagsBuffer, bytesBufferTela, "#3B82F6"));
        cursor += pagsBuffer;

        regioes.Add(new RegiaoVramGs("Framebuffer 1 (Double Buffer)", "Display", cursor, pagsBuffer, bytesBufferTela, "#2563EB"));
        cursor += pagsBuffer;

        regioes.Add(new RegiaoVramGs($"Z-Buffer ({bits}-bit)", "Depth", cursor, pagsBuffer, bytesBufferTela, "#6366F1"));
        cursor += pagsBuffer;

        // Reserva fixa enxuta para fonte do sistema, matcap 64x64 e sombra blob (6 páginas = 48 KB)
        const int PagsSistema = 6;
        regioes.Add(new RegiaoVramGs("Fonte + Matcap 64×64 + Sombra", "Sistema", cursor, PagsSistema, PagsSistema * GsPageBytes, "#8B5CF6"));
        cursor += PagsSistema;

        List<GastoModelo> modelos = Directory.Exists(projectDir) && Ps2Projeto.EhPs2(projectDir)
            ? Ps2Orcamento.Modelos(projectDir)
            : [];

        // Ordenação determinística First-Fit Decreasing (maior textura primeiro -> minimiza page breaks!)
        List<GastoModelo> comTex = [.. modelos.Where(m => m.BytesVram > 0).OrderByDescending(m => m.BytesVram).ThenBy(m => m.Nome, StringComparer.Ordinal)];

        int pagsClut = Math.Max(1, (comTex.Count * 1024 + GsPageBytes - 1) / GsPageBytes);
        int limitePaginasResidentes = GsTotalPages - pagsClut - 4; // deixa 4 páginas finais p/ LUT/post-fx
        bool usouAnel = false;
        int pageBreaks = 0;

        foreach (GastoModelo m in comTex)
        {
            int pagsTex = Math.Max(1, (m.BytesVram + GsPageBytes - 1) / GsPageBytes);
            if (cursor + pagsTex <= limitePaginasResidentes)
            {
                regioes.Add(new RegiaoVramGs($"Tex: {m.Nome}", "Textura", cursor, pagsTex, m.BytesVram, "#10B981"));
                cursor += pagsTex;
                pageBreaks++;
            }
            else
            {
                usouAnel = true;
                pageBreaks += 3; // anel dinâmico troca página com mais frequência
            }
        }

        if (cursor < GsTotalPages)
        {
            int posClut = Math.Min(cursor, GsTotalPages - pagsClut);
            regioes.Add(new RegiaoVramGs("Banco CLUT (Paletas 16/256 cores)", "CLUT", posClut, pagsClut, comTex.Count * 1024, "#F59E0B"));
            cursor = posClut + pagsClut;
        }

        int pagsLivres = Math.Max(0, GsTotalPages - cursor);
        int bytesLivres = pagsLivres * GsPageBytes;
        string resumo = string.Create(
            CultureInfo.InvariantCulture,
            $"Tela {bits}-bit: {cursor}/{GsTotalPages} páginas GS usadas ({pagsLivres * 8} KB livres) · Page breaks estimados/quadro: {pageBreaks} · {(usouAnel ? "Anel de streaming ativo" : "100% residente sem thrashing")}.");

        return new RelatorioVramGs4Mb(
            bits,
            GsTotalPages,
            cursor,
            pagsLivres,
            bytesLivres,
            pageBreaks,
            usouAnel,
            resumo,
            regioes);
    }

    /// <summary>Desenha um mapa visual PNG de alta nitidez das 512 páginas (32×16 células de 8 KB) dos 4 MB da GS eDRAM.</summary>
    public static string RenderizarMapaVramPng(RelatorioVramGs4Mb relatorio, string caminhoPng)
    {
        ArgumentNullException.ThrowIfNull(relatorio);
        ArgumentException.ThrowIfNullOrWhiteSpace(caminhoPng);

        string? pasta = Path.GetDirectoryName(Path.GetFullPath(caminhoPng));
        if (!string.IsNullOrWhiteSpace(pasta)) Directory.CreateDirectory(pasta);

        const int W = 760;
        const int H = 400;
        using var bmp = new SKBitmap(W, H, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColor.Parse("#11111B"));

        using var titlePaint = new SKPaint { Color = SKColor.Parse("#CDD6F4"), TextSize = 18, IsAntialias = true, FakeBoldText = true };
        using var subPaint = new SKPaint { Color = SKColor.Parse("#A6ADC8"), TextSize = 12, IsAntialias = true };
        using var cellPaint = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = false };
        using var gridBorder = new SKPaint { Color = SKColor.Parse("#1E1E2E"), Style = SKPaintStyle.Stroke, StrokeWidth = 1 };

        canvas.DrawText($"Mapa Visual 4 MB GS eDRAM — Modo {relatorio.BitsTela}-bit (512 páginas × 8 KB)", 20, 30, titlePaint);
        canvas.DrawText(relatorio.Resumo, 20, 50, subPaint);

        // Mapa de cor por página (0..511)
        var coresPagina = new SKColor[GsTotalPages];
        SKColor corLivre = SKColor.Parse("#1E293B");
        Array.Fill(coresPagina, corLivre);

        foreach (RegiaoVramGs reg in relatorio.Regioes)
        {
            SKColor c = SKColor.Parse(reg.CorHex);
            for (int p = reg.PaginaInicial; p < Math.Min(GsTotalPages, reg.PaginaInicial + reg.Paginas8Kb); p++)
                coresPagina[p] = c;
        }

        // Grade 32 colunas × 16 linhas = 512 páginas
        const int Cols = 32;
        const int Rows = 16;
        const int CellW = 22;
        const int CellH = 16;
        const int StartX = 20;
        const int StartY = 68;

        for (int r = 0; r < Rows; r++)
        {
            for (int col = 0; col < Cols; col++)
            {
                int idx = r * Cols + col;
                var rect = new SKRect(StartX + col * CellW, StartY + r * CellH, StartX + (col + 1) * CellW - 1, StartY + (r + 1) * CellH - 1);
                cellPaint.Color = coresPagina[idx];
                canvas.DrawRect(rect, cellPaint);
                canvas.DrawRect(rect, gridBorder);
            }
        }

        // Legenda limpa na base
        (string Rotulo, string Hex)[] legenda =
        [
            ("FB0 / FB1", "#3B82F6"),
            ("Z-Buffer", "#6366F1"),
            ("Sistema / Matcap", "#8B5CF6"),
            ("Atlas Texturas", "#10B981"),
            ("Banco CLUT", "#F59E0B"),
            ("Livre / Pós-FX", "#1E293B")
        ];
        int lx = 20;
        int ly = StartY + Rows * CellH + 28;
        foreach ((string rotulo, string hex) in legenda)
        {
            cellPaint.Color = SKColor.Parse(hex);
            canvas.DrawRect(new SKRect(lx, ly - 11, lx + 14, ly + 3), cellPaint);
            canvas.DrawText(rotulo, lx + 20, ly, subPaint);
            lx += 118;
        }

        using SKImage img = SKImage.FromBitmap(bmp);
        using SKData data = img.Encode(SKEncodedImageFormat.Png, 95);
        using FileStream fs = File.Open(caminhoPng, FileMode.Create, FileAccess.Write);
        data.SaveTo(fs);
        return Path.GetFullPath(caminhoPng);
    }

    /// <summary>
    /// Compila os assets reais do projeto PS2 para o contêiner binário alinhado para DMA/VIF (<c>.vktpak</c>,
    /// magic <c>VTPK</c>, cabeçalho de 32B, seções alinhadas em 128B e payloads em múltiplos de 16B QWC com CRC32).
    /// </summary>
    public static ResultadoVktPak CompilarVktPak(string projectDir, string? caminhoSaida = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDir);
        string outFile = caminhoSaida ?? Path.Combine(projectDir, "build", "cena.vktpak");
        string? outDir = Path.GetDirectoryName(Path.GetFullPath(outFile));
        if (!string.IsNullOrWhiteSpace(outDir)) Directory.CreateDirectory(outDir);

        List<Ps2Projeto.Ps2ModeloColetado> modelos = Directory.Exists(projectDir) && Ps2Projeto.EhPs2(projectDir)
            ? Ps2Projeto.ColetarModelos(projectDir, [])
            : [];
        List<SalaCena> salas = Directory.Exists(projectDir) && Ps2Projeto.EhPs2(projectDir)
            ? Ps2Cena.Ler(projectDir)
            : [];
        List<Ps2Projeto.Ps2SomColetado> sons = Directory.Exists(projectDir) && Ps2Projeto.EhPs2(projectDir)
            ? Ps2Projeto.ColetarSons(projectDir, [])
            : [];

        // 1. SEC_MESH_VU1 (tipo 1): pacotes de vértices alinhados a 16B
        byte[] secMesh = SerializarSecaoMalhasVu1(modelos);
        // 2. SEC_TEX_CLUT (tipo 2): pixels indexados + CLUT alinhado a 16B
        byte[] secTex = SerializarSecaoTexturas(modelos);
        // 3. SEC_COLLISION (tipo 3): caixas AABB alinhadas a 16B (VktRayBox16)
        byte[] secCol = SerializarSecaoColisao(salas);
        // 4. SEC_ENTITIES (tipo 4): spawns + luzes/sondas
        byte[] secEnt = SerializarSecaoEntidades(salas);
        // 5. SEC_AUDIO_META (tipo 5): metadados ADPCM SPU2
        byte[] secAud = SerializarSecaoAudioMeta(sons);

        (uint Tipo, uint Flags, byte[] Dados, string Nome)[] secoes =
        [
            (1u, 0x02u, secMesh, "SEC_MESH_VU1"),
            (2u, 0x01u, secTex, "SEC_TEX_CLUT"),
            (3u, 0x00u, secCol, "SEC_COLLISION"),
            (4u, 0x00u, secEnt, "SEC_ENTITIES"),
            (5u, 0x00u, secAud, "SEC_AUDIO_META")
        ];

        int headerAndTable = 32 + secoes.Length * 32;
        int cursor = Alinhar(headerAndTable, 128);
        var offsets = new int[secoes.Length];
        var paddedSizes = new int[secoes.Length];
        var detalhes = new List<string>();

        for (int i = 0; i < secoes.Length; i++)
        {
            cursor = Alinhar(cursor, 128);
            offsets[i] = cursor;
            paddedSizes[i] = Math.Max(16, Alinhar(secoes[i].Dados.Length, 16));
            detalhes.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{secoes[i].Nome}: offset={offsets[i]} (128B-align), útil={secoes[i].Dados.Length} B, DMA={paddedSizes[i]} B ({paddedSizes[i] / 16} QWC)"));
            cursor += paddedSizes[i];
        }

        int totalBytes = Alinhar(cursor, 128);
        var pak = new byte[totalBytes];

        // Escreve entradas da tabela de seções (offset 32)
        for (int i = 0; i < secoes.Length; i++)
        {
            Span<byte> ent = pak.AsSpan(32 + i * 32, 32);
            BinaryPrimitives.WriteUInt32LittleEndian(ent[0..4], secoes[i].Tipo);
            BinaryPrimitives.WriteUInt32LittleEndian(ent[4..8], secoes[i].Flags);
            BinaryPrimitives.WriteUInt32LittleEndian(ent[8..12], (uint)offsets[i]);
            BinaryPrimitives.WriteUInt32LittleEndian(ent[12..16], (uint)secoes[i].Dados.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(ent[16..20], (uint)paddedSizes[i]);
            BinaryPrimitives.WriteUInt32LittleEndian(ent[20..24], 0u);
            secoes[i].Dados.CopyTo(pak.AsSpan(offsets[i], secoes[i].Dados.Length));
        }

        uint crc = Crc32Vkt(pak.AsSpan(32));
        Span<byte> hdr = pak.AsSpan(0, 32);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr[0..4], MagicVtpk);
        BinaryPrimitives.WriteUInt16LittleEndian(hdr[4..6], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(hdr[6..8], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr[8..12], (uint)secoes.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr[12..16], (uint)totalBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr[16..20], crc);

        File.WriteAllBytes(outFile, pak);
        return new ResultadoVktPak(Path.GetFullPath(outFile), totalBytes, crc, secoes.Length, detalhes);
    }

    public static (bool Valido, string Diagnostico) ValidarVktPak(ReadOnlySpan<byte> pak)
    {
        if (pak.Length < 32) return (false, "Arquivo menor que o cabeçalho VktPakHeader (32 bytes).");
        if ((pak.Length & 127) != 0) return (false, $"Tamanho total ({pak.Length}) não é múltiplo de 128 bytes.");

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(pak[0..4]);
        if (magic != MagicVtpk) return (false, $"Magic bytes inválidos: 0x{magic:X8} (esperado 0x{MagicVtpk:X8} 'VTPK').");

        ushort verMaj = BinaryPrimitives.ReadUInt16LittleEndian(pak[4..6]);
        if (verMaj != 1) return (false, $"Versão principal incompatível: {verMaj}.");

        uint secCount = BinaryPrimitives.ReadUInt32LittleEndian(pak[8..12]);
        uint totalBytes = BinaryPrimitives.ReadUInt32LittleEndian(pak[12..16]);
        uint crcGravado = BinaryPrimitives.ReadUInt32LittleEndian(pak[16..20]);

        if (totalBytes != (uint)pak.Length) return (false, $"total_bytes ({totalBytes}) difere do arquivo ({pak.Length}).");
        if (32 + secCount * 32 > totalBytes) return (false, "Tabela de seções ultrapassa o arquivo.");

        uint crcCalc = Crc32Vkt(pak[32..]);
        if (crcCalc != crcGravado) return (false, $"CRC32 divergente: gravado 0x{crcGravado:X8} != calculado 0x{crcCalc:X8}.");

        for (int i = 0; i < secCount; i++)
        {
            ReadOnlySpan<byte> s = pak.Slice(32 + i * 32, 32);
            uint off = BinaryPrimitives.ReadUInt32LittleEndian(s[8..12]);
            uint sz = BinaryPrimitives.ReadUInt32LittleEndian(s[12..16]);
            uint pad = BinaryPrimitives.ReadUInt32LittleEndian(s[16..20]);
            if ((off & 127u) != 0u) return (false, $"Seção {i} desalinhada: offset {off} não é múltiplo de 128.");
            if ((pad & 15u) != 0u || pad < sz) return (false, $"Seção {i} com padded_size inválido ({pad} < {sz} ou não múltiplo de 16).");
            if (off + pad > totalBytes) return (false, $"Seção {i} estoura o fim do contêiner.");
        }

        return (true, string.Create(CultureInfo.InvariantCulture, $"VTPK íntegro: {totalBytes} bytes (128B-align), {secCount} seções QWC-16B, CRC32=0x{crcCalc:X8}."));
    }

    public static (bool Ok, string Mensagem, string HeaderPath) AplicarMaterialCena(string projectDir, string materialId, float intensidade = 0.65f)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDir);
        MaterialFalsaFisicaGs? mat = CatalogoMateriaisGs().FirstOrDefault(m => m.Id == materialId);
        if (mat == null)
            return (false, $"Material GS desconhecido: {materialId}", "");

        intensidade = Math.Clamp(intensidade, 0f, 1f);
        Directory.CreateDirectory(projectDir);
        string jsonPath = Path.Combine(projectDir, "ps2_materiais.json");
        var cfg = new
        {
            materialAtivo = mat.Id,
            nome = mat.Nome,
            intensidade,
            passesGs = mat.PassesGs,
            usaFogGs = mat.UsaFogGs,
            usaDitherCrt = mat.UsaDitherCrt,
            fatiasNeblina = mat.FatiasNeblina,
            overdraw = mat.MultiplicadorOverdraw,
            atualizadoEmUtc = DateTimeOffset.UtcNow
        };
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(cfg, s_jsonOpts), new UTF8Encoding(false));

        string buildDir = Path.Combine(projectDir, "build");
        Directory.CreateDirectory(buildDir);
        string hdrPath = Path.Combine(buildDir, "materiais_gs_ia.h");
        var ci = CultureInfo.InvariantCulture;
        string c99 = string.Create(
            ci,
            $"/* Gerado automaticamente pelo Compilador Declarativo de Materiais GS */\n" +
            $"#ifndef PS2_MATERIAIS_GS_IA_H\n#define PS2_MATERIAIS_GS_IA_H\n" +
            $"#include \"realismo_ps2.h\"\n\n" +
            $"#define PS2_MAT_PADRAO_TIPO ((VktMaterialTipo){mat.EnumC99})\n" +
            $"#define PS2_MAT_PADRAO_INTENSIDADE {intensidade:0.000}f\n" +
            $"#endif\n");
        File.WriteAllText(hdrPath, c99, new UTF8Encoding(false));

        return (true, $"Material '{mat.Nome}' compilado ({mat.PassesGs} passe(s) GS, overdraw {mat.MultiplicadorOverdraw.ToString("0.00", ci)}×).", hdrPath);
    }

    public static AuditoriaRealismoPs2 AuditarBiomasEArenas32Mb(string projectDir)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDir);
        AnaliseRaytracingPs2 rt = AnalisarRaytracingPs2(projectDir);
        RelatorioVramGs4Mb vram = EmpacotarVramGs4Mb(projectDir);

        List<GastoModelo> modelos = Directory.Exists(projectDir) && Ps2Projeto.EhPs2(projectDir)
            ? Ps2Orcamento.Modelos(projectDir)
            : [];
        List<SalaCena> salas = Directory.Exists(projectDir) && Ps2Projeto.EhPs2(projectDir)
            ? Ps2Cena.Ler(projectDir)
            : [];
        int sonsBytes = Directory.Exists(projectDir) && Ps2Projeto.EhPs2(projectDir)
            ? Ps2Projeto.ColetarSons(projectDir, []).Sum(s => s.Apcm.Length)
            : 0;

        int streamUsado = modelos.Sum(m => m.Vertices * 80 + m.BytesVram);
        int piorLuzes = salas.Count > 0 ? salas.Max(s => s.Luzes.Count) : 0;
        int piorSpawnsEspalhados = salas.Count > 0 ? salas.Max(s => s.Objetos.Count(o => o.Espalhado)) : 0;
        int maxVertsUmModelo = modelos.Count > 0 ? modelos.Max(m => m.Vertices) : 0;

        Arena32MbParticao[] arenas =
        [
            new("ARENA_KERNEL (Core & SIF/RPC)", 2 * 1024 * 1024, 1_420_000, "Nunca reseta", "Código EE, tabelas fixas, stubs IRX e fontes."),
            new("ARENA_PERSISTENT (Save & Áudio Meta)", 2_621_440, Math.Min(2_500_000, 262_144 + sonsBytes), "Por campanha/save", "Inventário, estado global e índices ADPCM SPU2."),
            new("ARENA_STREAMING (Chunks / PVS / VTPK)", 18 * 1024 * 1024, Math.Min(18 * 1024 * 1024, Math.Max(131_072, streamUsado)), "Por célula LRU/PVS", "Ring buffer alinhado a 128B de malhas, sondas PRT e CLUTs."),
            new("ARENA_DMA_CHAIN (Double Buffer VIF/GIF)", 6_815_744, 1_572_864, "A cada frame (N & 1)", "Pacotes VIF1/GIF pré-montados com reserva anti-stall."),
            new("ARENA_DEBUG & Reserva Pilha", 2_621_440, 393_216, "Circular / Contenção", "Telemetria PRDS, hot-reload e stack de 128 KB.")
        ];

        AlertaBiomaPs2[] biomas =
        [
            new(
                "3D / Personagens & Props",
                "Vertex AO + CLUT limpo 4/8bpp + 1–2 ossos/vértice + morphs pontuais",
                maxVertsUmModelo > 6000
                    ? $"Modelo com {maxVertsUmModelo} vértices detectado: simplifique por crease/silhueta para evitar gargalo de skinning."
                    : "Topologia dentro da faixa limpa para VU1 sem subdivisão cega.",
                Critico: maxVertsUmModelo > 9000),
            new(
                "Mapas Abertos (Terrenos & Cidades)",
                "Chunks CDLOD com skirts + PVS + HLOD em trim sheets compartilhados",
                vram.PageBreaksEstimados > 24
                    ? $"Alto número de trocas de textura ({vram.PageBreaksEstimados} page breaks): agrupe fachadas em atlas compartilhado."
                    : "Trocas de página GS sob controle; colisão separada da malha visual.",
                Critico: vram.UsaAnelStreaming && vram.BitsTela == 32),
            new(
                "Interiores (Corredores & Terror/Noir)",
                "Portais selados + Bake PRT/rebote colorido + micro-clusters estáticos",
                piorLuzes > 4
                    ? $"Sala com {piorLuzes} lâmpadas: asse em sondas PRT/Vertex Radiance para custo zero por quadro na VU1."
                    : "Contagem de luzes enxuta; portais isolam salas fechadas da cadeia DMA.",
                Critico: piorLuzes > Ps2LuzAssada.Max),
            new(
                "Matas & Florestas (Vilão de Overdraw)",
                "Troncos sólidos c/ Vertex AO + cards podados ATST=GEQUAL + anéis de impostors (30–60 m)",
                piorSpawnsEspalhados > 45
                    ? $"{piorSpawnsEspalhados} objetos espalhados numa sala: converta vegetação distante em cluster HLOD."
                    : "Densidade radial de vegetação segura para o fillrate do GS.",
                Critico: piorSpawnsEspalhados > 80),
            new(
                "Neblinas & Atmosfera CRT",
                "Fog nativo do GS + 2 a 4 fatias volumétricas de alfa baixo + Dither Bayer 4×4",
                "Evite dezenas de partículas transparentes no centro da tela; o material 'neblina_fatias_crt' mantém overdraw ≤ 1,27×.",
                Critico: false)
        ];

        string ativo = "opaco_prt";
        string matJson = Path.Combine(projectDir, "ps2_materiais.json");
        if (File.Exists(matJson))
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(matJson));
                if (doc.RootElement.TryGetProperty("materialAtivo", out JsonElement el) && el.GetString() is { Length: > 0 } id)
                    ativo = id;
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                System.Diagnostics.Trace.TraceWarning($"[Ps2Realismo] ps2_materiais.json ignorado: {ex.Message}");
            }
        }

        return new AuditoriaRealismoPs2(rt, vram, arenas, biomas, CatalogoMateriaisGs(), ativo);
    }

    private static int Alinhar(int valor, int alinhamento) =>
        (valor + alinhamento - 1) & ~(alinhamento - 1);

    private static uint Fnv1aSimples(string texto)
    {
        uint h = 2166136261u;
        foreach (char c in texto)
        {
            h ^= (byte)c;
            h *= 16777619u;
        }
        return h;
    }

    private static Vector3[] GerarEsferaFibonacci(int n)
    {
        var pts = new Vector3[n];
        float phi = MathF.PI * (3f - MathF.Sqrt(5f));
        for (int i = 0; i < n; i++)
        {
            float y = 1f - (i / (float)Math.Max(1, n - 1)) * 1.8f; // prioriza hemisfério superior e lateral
            float r = MathF.Sqrt(MathF.Max(0f, 1f - y * y));
            float theta = phi * i;
            pts[i] = Vector3.Normalize(new Vector3(MathF.Cos(theta) * r, y, MathF.Sin(theta) * r));
        }
        return pts;
    }

    private static bool RaioCruzaAlgumaCaixa(
        Vector3 origem,
        Vector3 dir,
        float maxDist,
        List<(Vector3 Min, Vector3 Max, Vector3 Albedo)> caixas,
        out float menorT,
        out Vector3 albedoHit)
    {
        menorT = maxDist;
        albedoHit = Vector3.Zero;
        bool achou = false;

        float invX = MathF.Abs(dir.X) > 1e-6f ? 1f / dir.X : 1e6f;
        float invY = MathF.Abs(dir.Y) > 1e-6f ? 1f / dir.Y : 1e6f;
        float invZ = MathF.Abs(dir.Z) > 1e-6f ? 1f / dir.Z : 1e6f;

        foreach ((Vector3 mn, Vector3 mx, Vector3 alb) in caixas)
        {
            float tx1 = (mn.X - origem.X) * invX, tx2 = (mx.X - origem.X) * invX;
            float tmin = MathF.Min(tx1, tx2), tmax = MathF.Max(tx1, tx2);

            float ty1 = (mn.Y - origem.Y) * invY, ty2 = (mx.Y - origem.Y) * invY;
            tmin = MathF.Max(tmin, MathF.Min(ty1, ty2));
            tmax = MathF.Min(tmax, MathF.Max(ty1, ty2));

            float tz1 = (mn.Z - origem.Z) * invZ, tz2 = (mx.Z - origem.Z) * invZ;
            tmin = MathF.Max(tmin, MathF.Min(tz1, tz2));
            tmax = MathF.Min(tmax, MathF.Max(tz1, tz2));

            if (tmax >= MathF.Max(0.02f, tmin) && tmin < menorT)
            {
                float th = MathF.Max(0.02f, tmin);
                if (th < menorT)
                {
                    menorT = th;
                    albedoHit = alb;
                    achou = true;
                }
            }
        }
        return achou;
    }

    private static string GerarHeaderSondasC99(List<SondaPrtAssada> sondas)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("/* Sondas de Iluminação Indireta PRT / SH1 assadas por Raytracing no PC (0 raios/quadro na VU1) */");
        sb.AppendLine("#ifndef PS2_GI_PRT_IA_H");
        sb.AppendLine("#define PS2_GI_PRT_IA_H");
        sb.AppendLine("#include \"realismo_ps2.h\"");
        sb.AppendLine();
        sb.AppendLine(ci, $"#define GI_PRT_SONDAS_COUNT {sondas.Count}");
        sb.AppendLine("static const VktPrtProbe g_GiPrtSondas[GI_PRT_SONDAS_COUNT] = {");
        foreach (SondaPrtAssada s in sondas)
        {
            sb.AppendLine(ci, $"    {{ /* {s.Sala} (AO={s.AoMedio:0.000}) */");
            sb.AppendLine(ci, $"        {{ {s.X:0.000}f, {s.Y:0.000}f, {s.Z:0.000}f }}, {s.Raio:0.000}f,");
            sb.AppendLine(ci, $"        {{ {s.C0[0]:0.0000}f, {s.C0[1]:0.0000}f, {s.C0[2]:0.0000}f, 0.0f }},");
            sb.AppendLine(ci, $"        {{ {s.C1[0]:0.0000}f, {s.C1[1]:0.0000}f, {s.C1[2]:0.0000}f, 0.0f }},");
            sb.AppendLine(ci, $"        {{ {s.C2[0]:0.0000}f, {s.C2[1]:0.0000}f, {s.C2[2]:0.0000}f, 0.0f }},");
            sb.AppendLine(ci, $"        {{ {s.C3[0]:0.0000}f, {s.C3[1]:0.0000}f, {s.C3[2]:0.0000}f, 0.0f }}");
            sb.AppendLine("    },");
        }
        sb.AppendLine("};");
        sb.AppendLine("#endif");
        return sb.ToString();
    }

    private static byte[] SerializarSecaoMalhasVu1(List<Ps2Projeto.Ps2ModeloColetado> modelos)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write(modelos.Count);
        bw.Write(0);
        bw.Write(0);
        bw.Write(0);
        foreach (Ps2Projeto.Ps2ModeloColetado m in modelos)
        {
            bw.Write(m.Malha.Pos.Count);
            bw.Write(m.Textura?.Lado ?? 0);
            bw.Write(m.Textura?.Bits ?? 0);
            bw.Write(0);
            for (int i = 0; i < m.Malha.Pos.Count; i++)
            {
                Vector3 p = m.Malha.Pos[i];
                bw.Write(p.X);
                bw.Write(p.Y);
                bw.Write(p.Z);
                bw.Write(1.0f);
            }
        }
        while (ms.Length % 16 != 0) bw.Write((byte)0);
        return ms.ToArray();
    }

    private static byte[] SerializarSecaoTexturas(List<Ps2Projeto.Ps2ModeloColetado> modelos)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        int comTex = modelos.Count(m => m.Textura != null);
        bw.Write(comTex);
        bw.Write(0);
        bw.Write(0);
        bw.Write(0);
        foreach (Ps2Projeto.Ps2ModeloColetado m in modelos)
        {
            if (m.Textura is not { } tx) continue;
            bw.Write(tx.Lado);
            bw.Write(tx.Bits);
            bw.Write(tx.Indices.Length);
            bw.Write(tx.Clut.Length);
            bw.Write(tx.Indices);
            while (ms.Length % 16 != 0) bw.Write((byte)0);
            foreach (uint c in tx.Clut) bw.Write(c);
            while (ms.Length % 16 != 0) bw.Write((byte)0);
        }
        while (ms.Length % 16 != 0) bw.Write((byte)0);
        return ms.ToArray();
    }

    private static byte[] SerializarSecaoColisao(List<SalaCena> salas)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        uint id = 1u;
        foreach (SalaCena s in salas)
        {
            foreach (ObjetoCena o in s.Objetos.Where(x => x.Colide))
            {
                float r = Math.Max(0.25f, o.Escala * 0.5f);
                // VktRayBox16 (32 bytes = 2 qwords alinhados a 16B)
                bw.Write(o.X - r);
                bw.Write(o.Y);
                bw.Write(o.Z - r);
                bw.Write(3u); // bloqueia luz e som
                bw.Write(o.X + r);
                bw.Write(o.Y + r * 2f);
                bw.Write(o.Z + r);
                bw.Write(id++);
            }
        }
        if (ms.Length == 0)
        {
            for (int i = 0; i < 4; i++) bw.Write(0);
        }
        while (ms.Length % 16 != 0) bw.Write((byte)0);
        return ms.ToArray();
    }

    private static byte[] SerializarSecaoEntidades(List<SalaCena> salas)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write(salas.Count);
        bw.Write(salas.Sum(s => s.Luzes.Count));
        bw.Write(salas.Sum(s => s.Portas.Count));
        bw.Write(0);
        foreach (SalaCena s in salas)
        {
            foreach (LuzCena l in s.Luzes)
            {
                bw.Write(l.X);
                bw.Write(l.Y);
                bw.Write(l.Z);
                bw.Write(l.Alcance);
            }
        }
        while (ms.Length % 16 != 0) bw.Write((byte)0);
        return ms.ToArray();
    }

    private static byte[] SerializarSecaoAudioMeta(List<Ps2Projeto.Ps2SomColetado> sons)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write(sons.Count);
        bw.Write(sons.Sum(s => s.Apcm.Length));
        bw.Write(0);
        bw.Write(0);
        int offsetSpu = 0x5010; // área livre após buffers do sistema na SPU2
        foreach (Ps2Projeto.Ps2SomColetado s in sons)
        {
            bw.Write(offsetSpu);
            bw.Write(s.Apcm.Length);
            bw.Write(s.Taxa);
            bw.Write(s.Amostras);
            offsetSpu = Alinhar(offsetSpu + s.Apcm.Length, 16);
        }
        while (ms.Length % 16 != 0) bw.Write((byte)0);
        return ms.ToArray();
    }
}
