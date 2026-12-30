using System.Globalization;
using System.Text;

namespace Ps1Engine.Core.Assets;

/// <summary>Um asset copiado para o CD.</summary>
public sealed record StagedAsset(string Source, string CdPath, string Macro, int Bytes);

/// <summary>Resultado da preparação dos assets do CD.</summary>
public sealed class AssetStageResult
{
    public List<StagedAsset> Staged { get; } = [];
    public List<string> Errors { get; } = [];

    /// <summary>Avisos que não param o build (ex.: duas texturas com o mesmo nome curto no CD, DT-311).</summary>
    public List<string> Warnings { get; } = [];
    public Textures.VramLayout? Vram { get; set; }
    public bool Success => Errors.Count == 0;
}

/// <summary>
/// Prepara os assets do projeto para o CD (passo 3 do pipeline do Studio).
/// <para>
/// Para cada arquivo em <c>assets/textures</c> (.TIM), <c>assets/models</c> (.TMD) e <c>assets/audio</c> (.VAG):
/// valida a estrutura (<see cref="AssetValidator"/>), copia para <c>cd/ASSETS/TEXTURES|MODELS|AUDIO/</c> com nome
/// 8.3 em maiúsculas e gera <c>include/assets_cd_paths.h</c> com as macros dos caminhos no CD
/// (ex.: <c>#define CD_ASSET_TEXTURES_TEST_PAT "\\ASSETS\\TEXTURES\\TEST_PAT.TIM;1"</c>) para o código usar com
/// <c>CdSearchFile</c>.
/// </para>
/// <para>
/// Substitui o antigo gerador do Studio (bug R-32), que sobrescrevia o <c>src/assets.c</c> escrito à mão e
/// declarava arrays <c>extern</c> nunca definidos. Este estágio NÃO toca em <c>src/</c>.
/// </para>
/// </summary>
public static class AssetCdStager
{
    private static readonly (string Folder, string CdFolder, string[] Extensions)[] Categories =
    [
        ("textures", "TEXTURES", [".TIM"]),
        ("models", "MODELS", [".TMD"]),
        ("audio", "AUDIO", [".VAG"]),
        ("video", "VIDEO", [".STR"]), // vídeo (FMV) do psxavenc: setores de 2336 que o masterizador grava como estão
        ("splash", "SPLASH", [".TIM"]), // imagem da abertura do estúdio: vai direto para a tela (não ocupa a VRAM das texturas)
        ("fonts", "FONTS", [".TIM"]), // atlas das fontes (FontBuilder): na VRAM depois das texturas
        ("covers", "COVERS", [".TIM"]), // capas da sala de som (MusicCovers): vão direto para a tela, como a abertura
        ("fundos_tim", "FUNDOS", [".TIM"]), // fundos pré-renderizados 320x240 por câmera (Ps1FundoPreBuilder)
        ("xa", "XA", [".XA"]), // músicas XA intercaladas (XaMusic): setores de 2336 que o masterizador grava como estão
        ("chars", "CHARS", [".CHR"]), // malha e poses dos personagens (CharacterBuilder): o jogo lê quando precisa
    ];

    /// <summary>
    /// As TIM de assets/textures que o <see cref="Stage"/> leva para a VRAM (mesma ordem, validação e nome 8.3), para
    /// quem precisa da posição antes da cópia (o TMD com textura usa a página e a paleta). Inválidas e repetidas ficam
    /// de fora, como no Stage.
    /// </summary>
    public static List<(string CdName, string File, byte[] Data)> TextureInputs(string projectDir) => TextureInputs(projectDir, []);

    /// <summary>Igual; <paramref name="avisos"/> recebe as texturas que ganharam um número no nome do CD (DT-311).</summary>
    public static List<(string CdName, string File, byte[] Data)> TextureInputs(string projectDir, List<string> avisos)
    {
        var list = new List<(string, string, byte[])>();
        string src = Path.Combine(projectDir, "assets", "textures");
        if (!Directory.Exists(src)) return list;
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.GetFiles(src).OrderBy(f => f, StringComparer.Ordinal))
        {
            string ext = Path.GetExtension(file).ToUpperInvariant();
            if (ext != ".TIM" || Hud.GameHud.PortraitLeftOut(projectDir, file)) continue;
            byte[] data = File.ReadAllBytes(file);
            if (AssetValidator.Validate(file, data).Count > 0) continue;
            string baseName = UniqueIsoBase(Path.GetFileNameWithoutExtension(file), ext, used);
            if (baseName != ToIsoBase(Path.GetFileNameWithoutExtension(file)))
                avisos.Add($"{Path.GetFileName(file)}: o nome curto do CD ({ToIsoBase(Path.GetFileNameWithoutExtension(file))}{ext}) já era de outra textura; vai como {baseName}{ext}.");
            list.Add((baseName + ext, file, data));
        }
        return list;
    }

    /// <summary>
    /// DT-311 (23/10): o nome 8.3 livre para o arquivo. O nome curto já usado ganha um número no fim, no lugar das últimas
    /// letras (<c>TEX_ROST</c>, depois <c>TEX_ROS1</c>, <c>TEX_ROS2</c>...), na ordem dos nomes (sempre o mesmo resultado).
    /// O nome escolhido entra em <paramref name="used"/>.
    /// </summary>
    public static string UniqueIsoBase(string name, string ext, HashSet<string> used)
    {
        string baseName = ToIsoBase(name);
        if (used.Add(baseName + ext)) return baseName;
        for (int n = 1; ; n++)
        {
            string num = n.ToString(CultureInfo.InvariantCulture);
            string c = baseName[..Math.Min(baseName.Length, 8 - num.Length)] + num;
            if (used.Add(c + ext)) return c;
        }
    }

    public static AssetStageResult Stage(string projectDir)
    {
        ArgumentNullException.ThrowIfNull(projectDir);
        var result = new AssetStageResult();
        var usedCdNames = new HashSet<string>(StringComparer.Ordinal);
        var pendingTims = new List<(string CdName, string Target, byte[] Data)>();
        var pendingFonts = new List<(string CdName, string Target, byte[] Data)>();
        // as texturas com o nome do CD que o plano das texturas usa (o mesmo número no nome quando dois caem no mesmo)
        var texNames = TextureInputs(projectDir, result.Warnings).ToDictionary(t => Path.GetFullPath(t.File), t => Path.GetFileNameWithoutExtension(t.CdName), StringComparer.OrdinalIgnoreCase);

        foreach (var (folder, cdFolder, exts) in Categories)
        {
            string src = Path.Combine(projectDir, "assets", folder);
            if (!Directory.Exists(src))
            {
                continue;
            }
            string dst = Path.Combine(projectDir, "cd", "ASSETS", cdFolder);
            foreach (string file in Directory.GetFiles(src).OrderBy(f => f, StringComparer.Ordinal))
            {
                string ext = Path.GetExtension(file).ToUpperInvariant();
                if (!exts.Contains(ext))
                {
                    continue;
                }
                if (folder == "textures" && Hud.GameHud.PortraitLeftOut(projectDir, file))
                {
                    // o retrato da barra de vida sem o estilo Rosto: fora do disco (sai a cópia de um build antigo)
                    string velho = Path.Combine(dst, ToIsoBase(Path.GetFileNameWithoutExtension(file)) + ext);
                    if (File.Exists(velho)) File.Delete(velho);
                    continue;
                }
                byte[] data = File.ReadAllBytes(file);
                List<string> problems = AssetValidator.Validate(file, data);
                if (problems.Count > 0)
                {
                    result.Errors.Add($"{Path.GetRelativePath(projectDir, file)}: {string.Join("; ", problems)}");
                    continue;
                }
                string baseName = folder == "textures" && texNames.TryGetValue(Path.GetFullPath(file), out string? tn)
                    ? tn
                    : ToIsoBase(Path.GetFileNameWithoutExtension(file));
                string cdName = baseName + ext;
                if (!usedCdNames.Add(cdFolder + "/" + cdName))
                {
                    result.Errors.Add($"{Path.GetRelativePath(projectDir, file)}: o nome 8.3 '{cdName}' colide com outro asset em ASSETS/{cdFolder}. Renomeie um deles.");
                    continue;
                }
                if (ext == ".TIM" && folder == "fonts")
                {
                    pendingFonts.Add(("FONT_" + cdName, Path.Combine(dst, cdName), data));
                }
                else if (ext == ".TIM" && folder == "textures")
                {
                    pendingTims.Add((cdName, Path.Combine(dst, cdName), data));
                }
                else
                {
                    Directory.CreateDirectory(dst);
                    string targetPath = Path.Combine(dst, cdName);
                    if (!File.Exists(targetPath) || !File.ReadAllBytes(targetPath).AsSpan().SequenceEqual(data))
                        File.WriteAllBytes(targetPath, data);
                }
                result.Staged.Add(new StagedAsset(Path.GetRelativePath(projectDir, file), $"\\ASSETS\\{cdFolder}\\{cdName};1",
                    $"CD_ASSET_{cdFolder}_{baseName}", data.Length));
            }
            // 25/10: o que ficou de um build antigo (a fonte saiu de assets/) sai do CD: senão ia para o disco sem uso (no
            // Hollow Creek, as 22 texturas do modelo casa continuavam em cd/ASSETS/TEXTURES depois de trocadas)
            if (Directory.Exists(dst))
            {
                foreach (string velho in Directory.GetFiles(dst))
                {
                    if (!exts.Contains(Path.GetExtension(velho).ToUpperInvariant()) || usedCdNames.Contains(cdFolder + "/" + Path.GetFileName(velho))) continue;
                    File.Delete(velho);
                    result.Warnings.Add($"cd/ASSETS/{cdFolder}/{Path.GetFileName(velho)}: saiu do disco (não existe mais em assets/{folder}).");
                }
            }
        }

        // DT-12: cada TIM recebe uma posição própria na VRAM (gravada no cabeçalho da cópia do CD)
        var (screenW, screenH) = World.ScreenMode.Of(projectDir);
        Textures.VramLayout vram = Textures.VramAllocator.Allocate(pendingTims.Select(t => (t.CdName, t.Data)), pendingFonts.Select(t => (t.CdName, t.Data)), screenW, screenH);
        result.Vram = vram;
        result.Errors.AddRange(vram.Errors);
        result.Errors.AddRange(Textures.VramAllocator.FindOverlaps(vram));
        // DT-421: as texturas dos objetos misturados (a lista do build do mundo) com o bit STP na cópia do CD
        HashSet<string> stp = Ps1Engine.Core.Textures.TexturaStp.LerLista(projectDir);
        foreach (var (cdName, target, data) in pendingTims.Concat(pendingFonts))
        {
            Textures.VramPlacement? place = vram.Placements.FirstOrDefault(p => p.Name == cdName);
            if (place != null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                byte[] tim = Textures.VramAllocator.Relocate(data, place);
                if (stp.Contains(Path.GetFileNameWithoutExtension(cdName).ToUpperInvariant())) tim = Ps1Engine.Core.Textures.TexturaStp.LigarStp(tim);
                File.WriteAllBytes(target, tim);
            }
        }

        if (result.Success)
        {
            WriteHeader(Path.Combine(projectDir, "include", "assets_cd_paths.h"), result.Staged);
        }
        return result;
    }

    /// <summary>Nome base ISO9660 (até 8 caracteres A-Z, 0-9, _), determinístico.</summary>
    public static string ToIsoBase(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        string upper = name.Normalize(NormalizationForm.FormD).ToUpperInvariant();
        var sb = new StringBuilder();
        foreach (char c in upper)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(c is >= 'A' and <= 'Z' or >= '0' and <= '9' ? c : '_');
        }
        string s = sb.ToString().Trim('_');
        if (s.Length == 0) s = "ASSET";
        // o corte em 8 não termina em "_" (25/10: "Fusivel de 30A" dava FUSIVEL_, e o nome do arquivo, passado de novo
        // por aqui, virava FUSIVEL: o jogo pedia um arquivo que o CD não tinha)
        return s.Length <= 8 ? s : s[..8].TrimEnd('_');
    }

    private static void WriteHeader(string path, List<StagedAsset> staged)
    {
        var sb = new StringBuilder();
        sb.Append("/* GERADO por Ps1Engine.Core.Assets.AssetCdStager (passo 3 do pipeline). Não editar à mão. */\n");
        sb.Append("#ifndef ASSETS_CD_PATHS_H\n#define ASSETS_CD_PATHS_H\n\n");
        foreach (StagedAsset a in staged)
        {
            sb.Append(CultureInfo.InvariantCulture, $"/* {a.Source.Replace('\\', '/')} ({a.Bytes} bytes) */\n");
            sb.Append(CultureInfo.InvariantCulture, $"#define {a.Macro} \"{a.CdPath.Replace("\\", "\\\\", StringComparison.Ordinal)}\"\n");
        }
        sb.Append("\n#endif /* ASSETS_CD_PATHS_H */\n");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string text = sb.ToString();
        if (!File.Exists(path) || File.ReadAllText(path) != text)
        {
            File.WriteAllText(path, text);
        }
    }
}
