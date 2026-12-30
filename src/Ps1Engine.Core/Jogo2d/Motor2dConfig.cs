using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Ps1Engine.Core.Jogo2d;

/// <summary>Definição de golpe de luta 2D exportável para <c>M2DFightMove</c> (<c>motor2d.h</c>).</summary>
public sealed class Motor2dFightMove
{
    public byte Startup { get; set; } = 3;
    public byte Active { get; set; } = 4;
    public byte Recovery { get; set; } = 6;
    public byte Damage { get; set; } = 8;
    public short HitDx { get; set; } = 18;
    public short HitDy { get; set; } = -32;
    public short HitW { get; set; } = 22;
    public short HitH { get; set; } = 14;
    public short Knockback { get; set; } = 4;
    public byte StunFrames { get; set; } = 12;
    public byte Chip { get; set; } = 1;
}

/// <summary>
/// Configuração de mapa e luta 2D nativa do PS1 (<c>motor2d.json</c> -> <c>src/motor2d_data.c</c>),
/// correspondente a <c>Motor2DMapData</c> e <c>M2DFightMove[3]</c> em <c>motor2d.h</c>.
/// </summary>
public sealed class Motor2dFile
{
    public const string FileName = "motor2d.json";
    public const int MapW = 48;
    public const int MapH = 15;

    public byte[] SkyTop { get; set; } = [18, 28, 62];
    public byte[] SkyBot { get; set; } = [64, 96, 148];
    public byte[] FarRgb { get; set; } = [32, 46, 78];
    public byte[] MidRgb { get; set; } = [46, 68, 108];

    /// <summary>Grade 15x48 de códigos de tile (0=vazio, 1=sólido, 2=plataforma, 3=perigo, 4=moeda, 5=meta).</summary>
    public int[][] Tiles { get; set; } = CreateEmptyGrid();

    /// <summary>3 golpes da engine de luta 2D (Leve, Forte, Especial).</summary>
    public Motor2dFightMove[] Moves { get; set; } =
    [
        new Motor2dFightMove { Startup = 3, Active = 4, Recovery = 6, Damage = 8, HitDx = 18, HitDy = -32, HitW = 22, HitH = 14, Knockback = 4, StunFrames = 12, Chip = 1 },
        new Motor2dFightMove { Startup = 7, Active = 5, Recovery = 11, Damage = 18, HitDx = 22, HitDy = -34, HitW = 28, HitH = 16, Knockback = 8, StunFrames = 20, Chip = 3 },
        new Motor2dFightMove { Startup = 9, Active = 8, Recovery = 14, Damage = 30, HitDx = 24, HitDy = -38, HitW = 36, HitH = 22, Knockback = 12, StunFrames = 28, Chip = 6 },
    ];

    public static int[][] CreateEmptyGrid()
    {
        var rows = new int[MapH][];
        for (int r = 0; r < MapH; r++) rows[r] = new int[MapW];
        return rows;
    }

    public static string PathIn(string projectDir) => Path.Combine(projectDir, FileName);

    public void Save(string projectDir)
    {
        Directory.CreateDirectory(projectDir);
        File.WriteAllText(PathIn(projectDir), JsonSerializer.Serialize(this, Jogo2dJson.Opcoes));
    }

    public static Motor2dFile? TryLoad(string projectDir)
    {
        string path = PathIn(projectDir);
        if (!File.Exists(path)) return null;
        return JsonSerializer.Deserialize<Motor2dFile>(File.ReadAllText(path), Jogo2dJson.Opcoes);
    }

    /// <summary>Converte um <see cref="Mapa2d"/> do Editor 2D para a grade 48x15 nativa do <c>motor2d.c</c>.</summary>
    public static Motor2dFile FromMapa2d(Mapa2d mapa)
    {
        ArgumentNullException.ThrowIfNull(mapa);
        byte[] skyBot = mapa.Fundo is { Length: >= 3 }
            ? [(byte)Math.Clamp(mapa.Fundo[0], 0, 255), (byte)Math.Clamp(mapa.Fundo[1], 0, 255), (byte)Math.Clamp(mapa.Fundo[2], 0, 255)]
            : [(byte)64, (byte)96, (byte)148];
        byte[] skyTop = [(byte)(skyBot[0] / 3), (byte)(skyBot[1] / 3), (byte)(skyBot[2] / 2)];
        byte[] farRgb = [(byte)(skyBot[0] / 2), (byte)(skyBot[1] / 2), (byte)Math.Min(255, skyBot[2] * 3 / 4)];
        byte[] midRgb = [(byte)Math.Min(255, skyBot[0] * 3 / 4), (byte)Math.Min(255, skyBot[1] * 3 / 4), skyBot[2]];

        int[][] grid = CreateEmptyGrid();
        int srcW = Math.Max(1, mapa.Largura);
        int srcH = Math.Max(1, mapa.Altura);
        int copyW = Math.Min(MapW, srcW);
        int copyH = Math.Min(MapH, srcH);

        // Camadas: camadas colidiveis viram blocos solidos (1) ou plataformas (2 conforme indice do tile),
        // enquanto blocos marcados em camadas nao-colidiveis sem nada por cima servem como referência visual ou perigo.
        foreach (Camada2d layer in mapa.Camadas)
        {
            for (int y = 0; y < copyH; y++)
            {
                for (int x = 0; x < copyW; x++)
                {
                    int idx = y * srcW + x;
                    if (idx >= layer.Dados.Count) continue;
                    int tile = layer.Dados[idx];
                    if (tile <= 0) continue;
                    if (layer.Colide)
                    {
                        grid[y][x] = tile == 2 ? 2 : 1;
                    }
                    else if (tile >= 3 && grid[y][x] == 0)
                    {
                        grid[y][x] = 3; // perigo decorativo
                    }
                }
            }
        }

        int tilePx = Math.Max(8, mapa.Bloco);
        foreach (Objeto2d obj in mapa.Objetos)
        {
            int gx = Math.Clamp(obj.X / tilePx, 0, MapW - 1);
            int gy = Math.Clamp(obj.Y / tilePx, 0, MapH - 1);
            string tipo = (obj.Tipo ?? "").ToLowerInvariant();
            if (tipo == "item" && grid[gy][gx] == 0) grid[gy][gx] = 4;
            else if (tipo == "saida" && grid[gy][gx] == 0) grid[gy][gx] = 5;
            else if (tipo == "inimigo" && grid[gy][gx] == 0) grid[gy][gx] = 3;
        }

        return new Motor2dFile
        {
            SkyTop = skyTop,
            SkyBot = skyBot,
            FarRgb = farRgb,
            MidRgb = midRgb,
            Tiles = grid,
        };
    }
}

public sealed record Motor2dCodegenResult(bool Ok, List<string> Problems, List<string> Log);

public static class Motor2dCodegen
{
    public const string RelPath = "src/motor2d_data.c";

    private static string ByteTriple(byte[]? c, byte r, byte g, byte b) =>
        c is { Length: >= 3 }
            ? string.Create(CultureInfo.InvariantCulture, $"{{ {c[0]}, {c[1]}, {c[2]} }}")
            : string.Create(CultureInfo.InvariantCulture, $"{{ {r}, {g}, {b} }}");

    public static Motor2dCodegenResult BuildIfPresent(string projectDir)
    {
        var problems = new List<string>();
        var log = new List<string>();
        string cPath = Path.Combine(projectDir, RelPath.Replace('/', Path.DirectorySeparatorChar));
        Motor2dFile? cfg;
        try
        {
            cfg = Motor2dFile.TryLoad(projectDir);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
        {
            problems.Add($"{Motor2dFile.FileName} inválido: {ex.Message}");
            return new Motor2dCodegenResult(false, problems, log);
        }
        if (cfg == null)
        {
            if (File.Exists(cPath)) File.Delete(cPath);
            return new Motor2dCodegenResult(true, problems, log);
        }
        WriteToProject(projectDir, cfg);
        log.Add($"Motor 2D PS1: mapa {Motor2dFile.MapW}x{Motor2dFile.MapH} e {Math.Min(3, cfg.Moves.Length)} golpe(s) gravados em {RelPath}.");
        return new Motor2dCodegenResult(true, problems, log);
    }

    public static void WriteToProject(string projectDir, Motor2dFile cfg)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDir);
        ArgumentNullException.ThrowIfNull(cfg);
        string cPath = Path.Combine(projectDir, RelPath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(cPath)!);

        var sb = new StringBuilder();
        sb.AppendLine("/* Gerado pelo Studio (Motor2dFile) - nao editar manualmente */");
        sb.AppendLine("#include \"motor2d.h\"");
        sb.AppendLine();
        sb.AppendLine("const Motor2DMapData g_Motor2DMap = {");
        sb.AppendLine(CultureInfo.InvariantCulture, $"    {ByteTriple(cfg.SkyTop, 18, 28, 62)}, {ByteTriple(cfg.SkyBot, 64, 96, 148)},");
        sb.AppendLine(CultureInfo.InvariantCulture, $"    {ByteTriple(cfg.FarRgb, 32, 46, 78)}, {ByteTriple(cfg.MidRgb, 46, 68, 108)},");
        sb.AppendLine("    {");
        for (int r = 0; r < Motor2dFile.MapH; r++)
        {
            int[] row = r < cfg.Tiles.Length && cfg.Tiles[r] != null ? cfg.Tiles[r] : [];
            sb.Append("        { ");
            for (int c = 0; c < Motor2dFile.MapW; c++)
            {
                int v = c < row.Length ? Math.Clamp(row[c], 0, 5) : 0;
                sb.Append(v.ToString(CultureInfo.InvariantCulture));
                if (c < Motor2dFile.MapW - 1) sb.Append(',');
            }
            sb.AppendLine(" },");
        }
        sb.AppendLine("    }");
        sb.AppendLine("};");
        sb.AppendLine();
        sb.AppendLine("const M2DFightMove g_Motor2DMoves[3] = {");
        Motor2dFightMove[] defaults = new Motor2dFile().Moves;
        for (int i = 0; i < 3; i++)
        {
            Motor2dFightMove m = i < cfg.Moves.Length && cfg.Moves[i] != null ? cfg.Moves[i] : defaults[i];
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"    {{ {m.Startup}, {m.Active}, {m.Recovery}, {m.Damage}, {m.HitDx}, {m.HitDy}, {m.HitW}, {m.HitH}, {m.Knockback}, {m.StunFrames}, {m.Chip} }},");
        }
        sb.AppendLine("};");
        File.WriteAllText(cPath, sb.ToString());
    }
}
