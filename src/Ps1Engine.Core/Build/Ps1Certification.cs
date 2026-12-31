using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ps1Engine.Core.Scene;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Core.Textures;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Build;

/// <summary>Perfil do build: o que acontece quando um recurso passa do limite.</summary>
public enum BuildProfile
{
    /// <summary>Desenvolvimento: passou do limite = AVISO (o build segue).</summary>
    Desenvolvimento,

    /// <summary>Certificação: passou do limite = ERRO (o disco é gerado, mas o build sai reprovado).</summary>
    Certificacao,

    /// <summary>Distribuição: passou do limite = BUILD FALHOU (a auditoria roda antes de compilar e para o build).</summary>
    Distribuicao,
}

public enum AuditSeverity
{
    Ok,
    Aviso,
    Erro,
    BuildFalhou,
}

/// <summary>Uma linha da auditoria: recurso, tipo, se passou do limite, o valor atual, o permitido e o que fazer.</summary>
public sealed record AuditEntry(string Resource, string Type, bool Exceeded, string Current, string Allowed, AuditSeverity Severity, string Advice);

/// <summary>
/// <c>certificacao.json</c> do projeto (opcional): o perfil e os orçamentos declarados. <c>Objetos</c>: nome do objeto
/// da cena → triângulos permitidos. <c>Subsistemas</c>: <c>ram_kb</c>, <c>vram_kb</c>, <c>spu_kb</c>, <c>tri_sala</c>
/// (triângulos por sala), <c>cd_mb</c> (tamanho do disco). O que não for declarado usa o limite do hardware.
/// </summary>
public sealed class CertificationFile
{
    public const string FileName = "certificacao.json";

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public BuildProfile Profile { get; set; } = BuildProfile.Desenvolvimento;

    public Dictionary<string, int> Objetos { get; set; } = [];

    public Dictionary<string, long> Subsistemas { get; set; } = [];

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static CertificationFile LoadOrDefault(string projectDir)
    {
        string p = Path.Combine(projectDir, FileName);
        if (!File.Exists(p)) return new CertificationFile();
        return JsonSerializer.Deserialize<CertificationFile>(File.ReadAllText(p), Options) ?? new CertificationFile();
    }

    public void Save(string projectDir) => File.WriteAllText(Path.Combine(projectDir, FileName), JsonSerializer.Serialize(this, Options));
}

/// <summary>O relatório de certificação: todas as auditorias numa tabela só.</summary>
public sealed record CertificationReport(BuildProfile Profile, List<AuditEntry> Entries)
{
    public bool BuildFailed => Entries.Any(e => e.Severity == AuditSeverity.BuildFalhou);

    public bool HasErrors => Entries.Any(e => e.Severity >= AuditSeverity.Erro);

    public int Exceeded => Entries.Count(e => e.Exceeded);

    public static string Mark(AuditSeverity s) => s switch
    {
        AuditSeverity.Ok => "OK",
        AuditSeverity.Aviso => "AVISO",
        AuditSeverity.Erro => "ERRO",
        _ => "BUILD FALHOU",
    };

    /// <summary>Tabela de texto (Recurso | Tipo | Excedeu | Atual | Permitido | Nível).</summary>
    public string ToText()
    {
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"Certificação PS1 — perfil {Profile}: {Entries.Count} auditorias, {Exceeded} passaram do limite.");
        int w0 = Math.Max(7, Entries.Select(e => e.Resource.Length).DefaultIfEmpty(0).Max()), w1 = Math.Max(4, Entries.Select(e => e.Type.Length).DefaultIfEmpty(0).Max());
        int w3 = Math.Min(60, Math.Max(5, Entries.Select(e => e.Current.Length).DefaultIfEmpty(0).Max()));
        sb.AppendLine(CultureInfo.InvariantCulture, $"{"Recurso".PadRight(w0)} | {"Tipo".PadRight(w1)} | Excedeu | {"Atual".PadRight(w3)} | Permitido | Nível");
        foreach (AuditEntry e in Entries)
        {
            string cur = e.Current.Length > w3 ? e.Current[..(w3 - 1)] + "…" : e.Current;
            sb.AppendLine(CultureInfo.InvariantCulture, $"{e.Resource.PadRight(w0)} | {e.Type.PadRight(w1)} | {(e.Exceeded ? "SIM" : "não").PadRight(7)} | {cur.PadRight(w3)} | {e.Allowed} | {Mark(e.Severity)}");
        }
        foreach (AuditEntry e in Entries.Where(e => e.Severity != AuditSeverity.Ok)) sb.AppendLine(CultureInfo.InvariantCulture, $"  {Mark(e.Severity)} {e.Resource}: {e.Advice}");
        return sb.ToString();
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
}

/// <summary>
/// Certificação do build (BuildPS1): junta numa tabela as auditorias de peso de cada sala (processador, pior caso,
/// buffer, personagens, peso por categoria), os orçamentos declarados por objeto e por subsistema, as regras de cada
/// textura, a RAM (do mapa do linker), a VRAM, a Sound RAM e o tamanho do disco. O perfil decide a gravidade do que
/// passa do limite: AVISO (desenvolvimento), ERRO (certificação) ou BUILD FALHOU (distribuição).
/// </summary>
public static class Ps1Certification
{
    public const string ReportText = "certificacao.txt", ReportJson = "certificacao.json";

    /// <summary>Perfil efetivo: o pedido (CLI), a variável PS1_BUILD_PROFILE ou o do certificacao.json.</summary>
    public static BuildProfile ProfileFor(string projectDir, BuildProfile? requested = null)
    {
        if (requested is { } r) return r;
        if (Environment.GetEnvironmentVariable("PS1_BUILD_PROFILE") is { Length: > 0 } env && TryParse(env, out BuildProfile e)) return e;
        return CertificationFile.LoadOrDefault(projectDir).Profile;
    }

    /// <summary>Lê o nome de um perfil ("dev", "certificacao", "distribuicao", "shipping"...).</summary>
    public static bool TryParse(string s, out BuildProfile p)
    {
        string k = s.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        k = new string(k.Where(ch => ch is >= 'a' and <= 'z').ToArray());
        p = k switch
        {
            "dev" or "desenvolvimento" or "development" => BuildProfile.Desenvolvimento,
            "cert" or "certificacao" or "certification" => BuildProfile.Certificacao,
            "dist" or "distribuicao" or "shipping" or "ship" or "release" => BuildProfile.Distribuicao,
            _ => (BuildProfile)(-1),
        };
        return (int)p >= 0;
    }

    private static AuditSeverity SeverityFor(BudgetLevel level, BuildProfile profile) => level switch
    {
        BudgetLevel.Ok => AuditSeverity.Ok,
        BudgetLevel.Aviso => AuditSeverity.Aviso,
        _ => profile switch
        {
            BuildProfile.Desenvolvimento => AuditSeverity.Aviso,
            BuildProfile.Certificacao => AuditSeverity.Erro,
            _ => AuditSeverity.BuildFalhou,
        },
    };

    private static string Kb(long b) => (b / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB";

    /// <summary>
    /// Audita o projeto. <paramref name="ramBytes"/> null = ainda sem link (a RAM entra como "depois do link");
    /// <paramref name="discBytes"/> null = sem disco ainda.
    /// </summary>
    public static CertificationReport Audit(string projectDir, BuildProfile profile, long? ramBytes = null, long? discBytes = null)
    {
        CertificationFile cert = CertificationFile.LoadOrDefault(projectDir);
        var entries = new List<AuditEntry>();
        void Add(string resource, string type, BudgetLevel level, string current, string allowed, string advice) =>
            entries.Add(new AuditEntry(resource, type, level == BudgetLevel.Excesso, current, allowed, SeverityFor(level, profile), advice));
        long Budget(string key, long fallback) => cert.Subsistemas.TryGetValue(key, out long v) && v > 0 ? v : fallback;
        static BudgetLevel Share(long used, long total, double warn = 0.8) =>
            used <= total * warn ? BudgetLevel.Ok : used <= total ? BudgetLevel.Aviso : BudgetLevel.Excesso;

        // ---- salas: as regras de peso de cada uma (as globais entram uma vez só, abaixo)
        WorldFile? world = File.Exists(WorldFile.PathIn(projectDir)) ? WorldFile.Load(WorldFile.PathIn(projectDir)) : null;
        TexturePlan plan = TexturePlan.Build(projectDir);
        var sceneObjects = new List<(string Room, SceneObject Obj)>();
        string[] global = ["Memória principal (RAM)", "Texturas (VRAM)", "Sons (Sound RAM)"];
        long triPerRoom = Budget("tri_sala", 0);
        // QH5 (12/11/2026): o pior ponto medido no gate de sala, ao lado da estimativa, no FPS do jogo (regra 16)
        Dictionary<uint, OrcamentoMedido.Sala> medidas = OrcamentoMedido.Load(projectDir);
        int fpsJogo = GameFlowDef.Load(projectDir).FramesPerSecond;
        foreach (WorldRoomDef r in world?.Rooms ?? [])
        {
            if (medidas.TryGetValue(r.Id, out OrcamentoMedido.Sala? m) && m != null)
            {
                Add($"Sala {r.Id}: medido no gate de sala", "Sala", Ps1Budget.NivelMedido(m.ComLanterna, fpsJogo),
                    string.Create(CultureInfo.InvariantCulture, $"{m.ComLanterna} linhas com a lanterna ({m.SemLanterna} sem), o pior de {m.Pontos} pontos, em x={m.X:0.0} z={m.Z:0.0} ({m.Data})"),
                    Ps1Budget.LimiteMedido(fpsJogo), Ps1Budget.ConselhoMedido(m.ComLanterna, fpsJogo));
            }
            var doc = new SceneDocument();
            string scenePath = Path.Combine(projectDir, r.Scene.Replace('/', Path.DirectorySeparatorChar));
            if (r.Scene.Length == 0 || !File.Exists(scenePath)) continue;
            try
            {
                doc.ReplaceAll(SceneFile.Load(scenePath));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
            {
                Add($"Sala {r.Id}: {r.Name}", "Cena", BudgetLevel.Excesso, "ilegível", "cena válida", ex.Message);
                continue;
            }
            sceneObjects.AddRange(doc.Objects.Select(o => ($"Sala {r.Id}", o)));
            Ps1AtmospherePresets.Preset? atmo = Ps1AtmospherePresets.ForRoom(r.Atmosphere, r.FogNear, r.FogFar);
            int h = atmo != null ? Ps1AtmospherePresets.EffectiveH(atmo) : Ps1AtmospherePresets.DefaultH;
            BudgetInput input;
            try
            {
                input = Ps1Budget.FromScene(doc, h, 0, plan);
            }
            catch (ArgumentException ex)
            {
                Add($"Sala {r.Id}: {r.Name}", "Geometria", BudgetLevel.Excesso, ex.Message, "exportável", "Corrija a geometria (o build do mundo acusa).");
                continue;
            }
            input.LoadRadiusMeters = r.LoadRadius;
            input.FogFarMeters = atmo is { HasFog: true } ? atmo.FarZ / (float)Ps1AtmospherePresets.UnitsPerMeter : 0;
            (input.ScreenWidth, input.ScreenHeight) = ScreenMode.Of(projectDir);
            input.Flashlight = GameFlowDef.Load(projectDir).FlashlightEnabled;
            input.FramesPerSecond = GameFlowDef.Load(projectDir).FramesPerSecond; // QH5: o orçamento no FPS do jogo (regra 16)
            input.TextureCorrection = GameFlowDef.Load(projectDir).TextureCorrection;
            input.Brightness = GameFlowDef.Load(projectDir).OptionsScreen is { } os && (os.Show.Contains("brilho") || os.Brightness != 0);
            input.FogImage = r.FogImage is { Enabled: true };
            input.FollowCamera = r.CameraSeguir;
            input.WalkBounds = r.BoundsMin.Length == 3 && r.BoundsMax.Length == 3
                ? (new System.Numerics.Vector3(r.BoundsMin[0], r.BoundsMin[1], r.BoundsMin[2]), new System.Numerics.Vector3(r.BoundsMax[0], r.BoundsMax[1], r.BoundsMax[2])) : null;
            foreach (BudgetRule rule in Ps1Budget.Evaluate(input).Where(x => !global.Contains(x.Name)))
            {
                Add($"Sala {r.Id}: {rule.Name}", "Sala", rule.Level, rule.Value, rule.Limit, rule.Advice);
            }
            if (triPerRoom > 0)
            {
                int tris = input.RoomTriangles.Count;
                Add($"Sala {r.Id}: triângulos", "Orçamento", tris > triPerRoom ? BudgetLevel.Excesso : BudgetLevel.Ok,
                    $"{tris} tri", $"{triPerRoom} tri (tri_sala)", "Orçamento declarado no certificacao.json: simplifique a sala ou divida em duas.");
            }
        }

        // ---- orçamento declarado por objeto
        foreach (var (name, max) in cert.Objetos)
        {
            var found = sceneObjects.Where(x => x.Obj.Name == name).ToList();
            if (found.Count == 0)
            {
                Add(name, "Objeto", BudgetLevel.Aviso, "não está em nenhuma sala", $"{max} tri", "O certificacao.json cita um objeto que não existe: confira o nome.");
                continue;
            }
            int tris = found.Max(x => x.Obj.Mesh.Triangles.Count);
            Add(name, "Objeto", tris > max ? BudgetLevel.Excesso : tris > max * 0.9 ? BudgetLevel.Aviso : BudgetLevel.Ok,
                $"{tris} tri ({string.Join(", ", found.Select(x => x.Room).Distinct())})", $"{max} tri", "Orçamento declarado: simplifique o modelo ou use LOD.");
        }

        // ---- texturas: as regras do PS1 para cada uma
        foreach (TextureEntry t in TextureLibrary.Scan(projectDir))
        {
            if (t.Width == 0)
            {
                Add($"tex_{t.Name}", "Textura", BudgetLevel.Excesso, "TIM inválida", "TIM 4/8 bits", "Importe a imagem de novo.");
                continue;
            }
            List<TextureRuleResult> rr = TextureRules.CheckTexture(t.Width, t.Height, t.Bpp);
            TextureRuleLevel worst = rr.Max(x => x.Level);
            BudgetLevel lv = worst == TextureRuleLevel.Erro ? BudgetLevel.Excesso : worst == TextureRuleLevel.Aviso ? BudgetLevel.Aviso : BudgetLevel.Ok;
            Add($"tex_{t.Name}", "Textura", lv, $"{t.Width}×{t.Height} {t.Bpp} bits", "≤256 (aviso >128), 4/8 bits, potência de 2",
                rr.Where(x => x.Level != TextureRuleLevel.Ok).Select(x => x.Message).DefaultIfEmpty("Ok.").Aggregate((a, b) => a + " " + b));
        }

        // ---- as regras clássicas (RegrasClassicas): só o que a auditoria acima não mede; a informação fica no ps1cli regras
        foreach (AchadoRegra a in RegrasClassicas.Verificar(projectDir).Achados.Where(a => a.Nivel != NivelRegra.Info && a.Regra != RegrasClassicas.RegraTim))
        {
            Add(a.Alvo, $"Regra: {a.Regra}", a.Nivel == NivelRegra.Erro ? BudgetLevel.Excesso : BudgetLevel.Aviso, a.Atual, a.Limite, a.Conselho);
        }

        // ---- subsistemas (hardware ou o declarado)
        long ramAllowed = Budget("ram_kb", Ps1Budget.RamBytesTotal / 1024) * 1024;
        if (ramBytes is { } ram)
        {
            Add("Memória principal (RAM)", "Subsistema", Share(ram, ramAllowed, 0.75), Kb(ram), Kb(ramAllowed),
                "Código, dados e áreas fixas (salas, primitivas): diminua animações, personagens ou vídeos.");
        }
        else
        {
            Add("Memória principal (RAM)", "Subsistema", BudgetLevel.Ok, "medida depois do link", Kb(ramAllowed), "A auditoria de depois do link confere.");
        }
        long vram = Ps1Budget.VramBytes(projectDir), vramAllowed = Budget("vram_kb", Ps1Budget.VramTextureAreaBytes / 1024) * 1024;
        Add("Texturas (VRAM)", "Subsistema", Share(vram, vramAllowed), Kb(vram), Kb(vramAllowed), "Use 4 bits por pixel, texturas menores ou tire as não usadas da pasta.");
        long spu = Ps1Budget.SoundBytes(projectDir), spuAllowed = Budget("spu_kb", (Audio.GameSounds.TetoDoProjeto(projectDir) - Audio.GameSounds.SpuStart) / 1024) * 1024;
        Add("Sons (Sound RAM)", "Subsistema", Share(spu, spuAllowed, 0.9), Kb(spu), Kb(spuAllowed), "Diminua a duração ou a taxa dos sons.");
        if (discBytes is { } disc)
        {
            long cdAllowed = Budget("cd_mb", 650) * 1024 * 1024;
            Add("Disco (CD)", "Subsistema", Share(disc, cdAllowed, 0.95), $"{disc / 1024.0 / 1024.0:0.0} MB".Replace(',', '.'), $"{cdAllowed / 1024 / 1024} MB",
                "Diminua vídeos (FMV) e músicas de CD-DA, ou use XA.");
        }
        return new CertificationReport(profile, entries);
    }

    /// <summary>Grava build/certificacao.txt e build/certificacao.json.</summary>
    public static void Write(string projectDir, CertificationReport report)
    {
        string dir = Path.Combine(projectDir, "build");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, ReportText), report.ToText());
        File.WriteAllText(Path.Combine(dir, ReportJson), report.ToJson());
    }
}
