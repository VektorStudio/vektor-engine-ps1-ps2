using System.Globalization;
using System.Text;
using System.Text.Json;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.CdRom;

/// <summary>Uma sala e o disco onde ela fica, com os arquivos do CD que ela usa (TMD, células, entidades, texturas).</summary>
public sealed record SalaNoDisco(uint Id, string Nome, int Disco, List<string> Arquivos);

/// <summary>O plano do Multi-CD: a identidade do jogo, quantos discos e as salas de cada um.</summary>
public sealed record PlanoDeDiscos(string IdDoJogo, int Total, List<SalaNoDisco> Salas);

/// <summary>Um disco gravado: o número, a imagem, quantos arquivos e quais ficaram de fora (são de outro disco).</summary>
public sealed record DiscoGravado(int Numero, string BinPath, string CuePath, long BinBytes, int Arquivos, int ArquivosDeFora);

public sealed class MultiDiscoResult
{
    public bool Ok => Erros.Count == 0;
    public int Total { get; set; } = 1;
    public string M3uPath { get; set; } = string.Empty;
    public List<DiscoGravado> Discos { get; } = [];
    public List<string> Erros { get; } = [];
    public List<string> Log { get; } = [];
}

/// <summary>
/// O jogo em mais de um disco (DT-119). Cada sala do rooms.json diz em que disco fica (<see cref="WorldRoomDef.Disco"/>).
/// Os dados das salas ficam no MAIN.EXE, que vai em todos os discos; os arquivos de uma sala (o TMD, as células, as
/// entidades e as texturas) só vão nos discos que têm uma sala que os usa. O resto do cd/ (personagens, sons, fontes,
/// vídeos, as faixas de música) vai em todos. Cada disco leva o <see cref="ArquivoId"/> com a identidade do jogo e o
/// número do disco; o jogo (discos.c) lê esse arquivo para saber que disco está no leitor e, ao precisar de outro,
/// mostra "INSIRA O DISCO N", espera a tampa abrir e fechar (o bit ShellOpen do status, lido com o CdlNop, como o
/// psx-spx descreve em "CDROM - Status Commands") e confere a identidade antes de seguir.
/// <para>A imagem de sempre (output/game.bin, do <c>make iso</c>) continua com tudo e sem o DISCO.ID: o jogo a trata
/// como disco único e nunca pede troca (bom para testar o jogo inteiro).</para>
/// </summary>
public static class Ps1MultiDisco
{
    /// <summary>Até 4 discos: escolha do Studio (os jogos da época iam até 4); o console não tem esse limite.</summary>
    public const int MaxDiscos = 4;

    public const string ArquivoId = "DISCO.ID";
    public const string Manifesto = "discos.json";
    public const string Cabecalho = "PS1DISCO";

    /// <summary>Caminho do plano gravado pelo build do mundo (build/discos.json).</summary>
    public static string ManifestoEm(string projectDir) => Path.Combine(projectDir, "build", Manifesto);

    /// <summary>O disco de uma sala: 0 (o campo ausente) e 1 são o disco 1.</summary>
    public static int DiscoDa(WorldRoomDef r) => Math.Max(1, (int)r.Disco);

    /// <summary>A identidade do jogo nos discos: FNV-1a de 32 bits do título do rooms.json, em 8 dígitos hexadecimais.</summary>
    public static string IdDoJogo(string title)
    {
        uint h = 2166136261;
        foreach (byte b in Encoding.UTF8.GetBytes(title ?? string.Empty))
        {
            h = (h ^ b) * 16777619;
        }
        return h.ToString("X8", CultureInfo.InvariantCulture);
    }

    /// <summary>O conteúdo do DISCO.ID: "PS1DISCO", o id do jogo, o disco e o total, uma coisa por linha.</summary>
    public static byte[] ConteudoDoId(string idDoJogo, int disco, int total) =>
        Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{Cabecalho}\n{idDoJogo}\n{disco}\n{total}\n"));

    /// <summary>Lê um DISCO.ID (o mesmo formato que o discos.c lê); null se não for um.</summary>
    public static (string Id, int Disco, int Total)? LerId(byte[] dados)
    {
        string[] l = Encoding.ASCII.GetString(dados).Split('\n');
        if (l.Length < 4 || l[0] != Cabecalho || l[1].Length != 8) return null;
        if (!int.TryParse(l[2], NumberStyles.None, CultureInfo.InvariantCulture, out int d) ||
            !int.TryParse(l[3], NumberStyles.None, CultureInfo.InvariantCulture, out int t)) return null;
        return (l[1], d, t);
    }

    /// <summary>Quantos discos o mundo usa (o maior número de disco das salas).</summary>
    public static int TotalDe(WorldFile w) => w.Rooms.Count == 0 ? 1 : w.Rooms.Max(DiscoDa);

    /// <summary>Os problemas da divisão em discos: número fora de 1..4 ou um disco sem nenhuma sala.</summary>
    public static List<string> Validar(WorldFile w)
    {
        var p = new List<string>();
        foreach (WorldRoomDef r in w.Rooms.Where(r => r.Disco > MaxDiscos))
        {
            p.Add($"Sala {r.Id} ({r.Name}): disco {r.Disco}; o Studio aceita de 1 a {MaxDiscos} discos.");
        }
        if (p.Count > 0) return p;
        int total = TotalDe(w);
        for (int d = 1; d <= total; d++)
        {
            if (!w.Rooms.Any(r => DiscoDa(r) == d)) p.Add($"Multi-CD: o disco {d} não tem nenhuma sala (os discos vão de 1 a {total} sem pular).");
        }
        return p;
    }

    /// <summary>Os arquivos do CD que uma sala usa, no formato do cd/ (ex.: <c>ASSETS/MODELS/SALA001.TMD</c>).</summary>
    public static List<string> ArquivosDa(RoomGraphRoom r)
    {
        ArgumentNullException.ThrowIfNull(r);
        var cd = new List<string?> { r.TmdCdPath };
        cd.AddRange(r.Cells.Select(c => c.TmdCdPath));
        foreach (RoomEntityExport e in r.Entities)
        {
            cd.Add(e.MeshCdPath);
            cd.AddRange(e.LodCdPaths);
        }
        cd.AddRange(r.Textures);
        return [.. cd.Where(s => !string.IsNullOrEmpty(s)).Select(s => DoCaminhoDoCd(s!)).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary><c>\ASSETS\MODELS\X.TMD;1</c> → <c>ASSETS/MODELS/X.TMD</c>.</summary>
    public static string DoCaminhoDoCd(string cdPath)
    {
        string s = cdPath.Replace('\\', '/').TrimStart('/');
        int v = s.IndexOf(';', StringComparison.Ordinal);
        return (v >= 0 ? s[..v] : s).ToUpperInvariant();
    }

    public static PlanoDeDiscos PlanoDe(WorldFile w, IReadOnlyList<RoomGraphRoom> rooms)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(rooms);
        var salas = rooms.Select(r => new SalaNoDisco(r.Id, r.Name, r.Disc, ArquivosDa(r))).ToList();
        return new PlanoDeDiscos(IdDoJogo(w.Title), TotalDe(w), salas);
    }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static void GravarManifesto(string projectDir, PlanoDeDiscos plano)
    {
        string path = ManifestoEm(projectDir);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(plano, Json));
    }

    public static PlanoDeDiscos? LerManifesto(string projectDir)
    {
        string path = ManifestoEm(projectDir);
        return File.Exists(path) ? JsonSerializer.Deserialize<PlanoDeDiscos>(File.ReadAllText(path), Json) : null;
    }

    /// <summary>
    /// Os arquivos que ficam fora do disco <paramref name="disco"/>: os usados só por salas de outros discos. Um arquivo
    /// que nenhuma sala usa (personagem, som, fonte...) vai em todos os discos.
    /// </summary>
    public static HashSet<string> ForaDoDisco(PlanoDeDiscos plano, int disco)
    {
        ArgumentNullException.ThrowIfNull(plano);
        var aqui = new HashSet<string>(plano.Salas.Where(s => s.Disco == disco).SelectMany(s => s.Arquivos), StringComparer.OrdinalIgnoreCase);
        return new HashSet<string>(plano.Salas.Where(s => s.Disco != disco).SelectMany(s => s.Arquivos).Where(a => !aqui.Contains(a)),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Grava um disco por vez (build/discos/DISCO{N} → output/game_disco{N}.bin/.cue) e o output/game.m3u (a lista que o
    /// DuckStation abre para trocar de disco). Precisa do cd/ já pronto (depois do <c>make all</c>). Com um disco só não
    /// faz nada. O <paramref name="python"/> roda o tools/cdrom_master.py, o mesmo do <c>make iso</c>.
    /// </summary>
    public static MultiDiscoResult Masterizar(string projectDir, string python, Action<string>? log = null)
    {
        var res = new MultiDiscoResult();
        void Log(string s)
        {
            res.Log.Add(s);
            log?.Invoke(s);
        }
        PlanoDeDiscos? plano = LerManifesto(projectDir);
        if (plano == null)
        {
            res.Erros.Add($"Multi-CD: {ManifestoEm(projectDir)} não existe (compile o mundo antes: ps1cli assets ou o build).");
            return res;
        }
        res.Total = plano.Total;
        if (plano.Total <= 1)
        {
            Log("Multi-CD: o jogo cabe num disco só (nenhuma sala está no disco 2); só o output/game.bin.");
            return res;
        }
        string cdDir = Path.Combine(projectDir, "cd");
        if (!File.Exists(Path.Combine(cdDir, "MAIN.EXE")) || !File.Exists(Path.Combine(cdDir, "SYSTEM.CNF")))
        {
            res.Erros.Add("Multi-CD: cd/MAIN.EXE ou cd/SYSTEM.CNF não existe (rode o make all antes).");
            return res;
        }
        string? master = AcharCdromMaster(projectDir);
        if (master == null)
        {
            res.Erros.Add("Multi-CD: tools/cdrom_master.py não encontrado.");
            return res;
        }
        string[] musicas = Directory.Exists(Path.Combine(projectDir, "music"))
            ? [.. Directory.GetFiles(Path.Combine(projectDir, "music"), "*.wav").OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal)]
            : [];
        string? licenca = Directory.Exists(Path.Combine(projectDir, "license"))
            ? Directory.GetFiles(Path.Combine(projectDir, "license")).Where(f => Path.GetFileName(f).StartsWith("LICENSE", StringComparison.OrdinalIgnoreCase)
                && f.EndsWith(".DAT", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal).FirstOrDefault()
            : null;
        string output = Path.Combine(projectDir, "output");
        Directory.CreateDirectory(output);
        var cues = new List<string>();
        for (int d = 1; d <= plano.Total; d++)
        {
            HashSet<string> fora = ForaDoDisco(plano, d);
            string stage = Path.Combine(projectDir, "build", "discos", $"DISCO{d}");
            if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true);
            int copiados = 0, deFora = 0;
            foreach (string f in Directory.EnumerateFiles(cdDir, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(cdDir, f).Replace('\\', '/');
                if (fora.Contains(rel.ToUpperInvariant()))
                {
                    deFora++;
                    continue;
                }
                string dst = Path.Combine(stage, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(f, dst);
                copiados++;
            }
            File.WriteAllBytes(Path.Combine(stage, ArquivoId), ConteudoDoId(plano.IdDoJogo, d, plano.Total));
            string bin = Path.Combine(output, $"game_disco{d}.bin"), cue = Path.Combine(output, $"game_disco{d}.cue");
            var args = new List<string> { master, "--cd-dir", stage, "--out-bin", bin, "--out-cue", cue };
            foreach (string m in musicas)
            {
                args.Add("--audio-track");
                args.Add(m);
            }
            if (licenca != null)
            {
                args.Add("--system-area");
                args.Add(licenca);
            }
            ProcessResult r = ProcessRunner.Run(python, args, projectDir, TimeSpan.FromMinutes(5), null, null);
            if (!r.Succeeded)
            {
                res.Erros.Add($"Multi-CD: o disco {d} não foi gravado ({r.StartError ?? $"cdrom_master saiu com {r.ExitCode}"}): {r.CombinedOutput.Trim()}");
                return res;
            }
            string? prob = Ps1ProjectBuilder.ValidateDisc(bin, cue);
            if (prob != null)
            {
                res.Erros.Add($"Multi-CD: disco {d}: {prob}");
                return res;
            }
            long bytes = new FileInfo(bin).Length;
            res.Discos.Add(new DiscoGravado(d, bin, cue, bytes, copiados + 1, deFora));
            cues.Add(Path.GetFileName(cue));
            int salas = plano.Salas.Count(s => s.Disco == d);
            Log(string.Create(CultureInfo.InvariantCulture,
                $"Multi-CD: disco {d} de {plano.Total}: {salas} sala(s), {copiados + 1} arquivo(s), {deFora} de outro disco ficaram de fora, {bytes / 1024} KB ({Path.GetFileName(bin)})."));
        }
        res.M3uPath = Path.Combine(output, "game.m3u");
        File.WriteAllText(res.M3uPath, string.Join("\n", cues) + "\n");
        Log($"Multi-CD: lista dos discos em {res.M3uPath} (abra no DuckStation para trocar de disco).");
        return res;
    }

    private static string? AcharCdromMaster(string projectDir)
    {
        if (AtualizarEngine.LiteHomePs1() is { } lite)
        {
            string noLite = Path.Combine(lite, "bin", "cdrom_master.py");
            if (File.Exists(noLite)) return noLite;
        }
        string aoLado = Path.Combine(AppContext.BaseDirectory, "bin", "cdrom_master.py");
        if (File.Exists(aoLado)) return aoLado;
        string perto = Path.GetFullPath(Path.Combine(projectDir, "..", "..", "tools", "cdrom_master.py"));
        if (File.Exists(perto)) return perto;
        string? root = WorkspaceLocator.FindRoot();
        string? noRepo = root != null ? Path.Combine(root, "tools", "cdrom_master.py") : null;
        return noRepo != null && File.Exists(noRepo) ? noRepo : null;
    }
}
