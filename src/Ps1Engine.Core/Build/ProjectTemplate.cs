using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Build;

/// <summary>
/// Cria um projeto novo copiando o jogo de referência (DT-39). Antes o Studio montava o projeto com textos
/// internos dos editores (main.c, assets.c, Makefile) que nunca foram compilados nem testados. O jogo de
/// referência é compilado e roda no DuckStation em toda verificação (<c>verify.py game/emulator</c>), então a
/// cópia nasce compilando. O projeto novo fica em <c>projects/&lt;nome&gt;</c> para usar <c>../../sdk</c> e
/// <c>../../tools</c> como o original.
/// </summary>
public static partial class ProjectTemplate
{
    public const string ReferenceProjectName = "MeuJogoPS1";

    /// <summary>O jogo de referência da engine 2D do PS1 (item 51d): o exemplo "Quatro Mundos".</summary>
    public const string Reference2dProjectName = "MeuJogoPS1_2D";

    /// <summary>Pastas de primeiro nível que são geradas pelo build ou são pessoais (não entram na cópia).</summary>
    private static readonly string[] s_skipTopDirs = ["build", "output", "cache", "bios", ".tmp", "music", "ia"]; // ia/: a IA é dos personagens do exemplo // music/: faixas convertidas pelo build (o projeto novo converte as dele)

    /// <summary>Arquivos gerados pelo build/AssetCdStager (caminhos relativos com '/').</summary>
    private static readonly string[] s_skipFiles = ["MAIN.EXE", "cd/MAIN.EXE", "cd/SYSTEM.CNF", "include/assets_cd_paths.h"];
    private static readonly string[] s_skipPrefixes = ["cd/ASSETS/TEXTURES/", "cd/ASSETS/MODELS/", "cd/ASSETS/AUDIO/"];

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_-]{0,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex NameRegex();

    /// <summary>
    /// Copia o projeto de referência para <c>projects/&lt;nome&gt;</c> e devolve o caminho criado.
    /// Lança <see cref="ArgumentException"/> para nome inválido e <see cref="IOException"/> se o destino já existir
    /// ou o projeto de referência não for encontrado. Nunca sobrescreve nada.
    /// </summary>
    public static string Create(string workspaceRoot, string name) => Create(workspaceRoot, name, ProjectStarter.Referencia);

    /// <summary>Cria o projeto pelo modelo: a cópia do jogo de referência e, para um jogo pronto, o mundo dele (<see cref="StarterGames"/>).</summary>
    public static string Create(string workspaceRoot, string name, ProjectStarter starter)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workspaceRoot);
        if (string.IsNullOrEmpty(name) || !NameRegex().IsMatch(name))
        {
            throw new ArgumentException("Nome de projeto inválido: use letras, números, '_' ou '-' (até 32, começando por letra).", nameof(name));
        }
        string source = Path.Combine(workspaceRoot, "projects", starter == ProjectStarter.Jogo2d ? Reference2dProjectName : ReferenceProjectName);
        string? liteHome = AtualizarEngine.LiteHomePs1();
        string liteStarter = Path.Combine(liteHome ?? string.Empty, "templates", starter == ProjectStarter.Jogo2d ? "starter_2d" : "starter");
        bool usarLite = liteHome != null && Directory.Exists(liteStarter) &&
                        (Environment.GetEnvironmentVariable("PS1ENGINE_LITE") == "1" || !File.Exists(Path.Combine(source, "Makefile")));
        string starterDir = usarLite ? liteStarter : source;
        if (!Directory.Exists(starterDir) || (!usarLite && !File.Exists(Path.Combine(starterDir, "Makefile"))))
        {
            throw new IOException($"Projeto de referência não encontrado em {source}.");
        }
        string target = Path.Combine(workspaceRoot, "projects", name);
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any())
        {
            throw new IOException($"O projeto '{name}' já existe em {target}; nada foi sobrescrito.");
        }

        foreach (string file in Directory.EnumerateFiles(starterDir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(starterDir, file).Replace('\\', '/');
            if (Skip(rel))
            {
                continue;
            }
            string to = Path.Combine(target, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }
        if (usarLite)
        {
            foreach (string tpl in new[] { "Makefile", "ps1_custom.ld" })
            {
                string tplSrc = Path.Combine(liteHome!, "templates", tpl);
                string tplDst = Path.Combine(target, tpl);
                if (File.Exists(tplSrc) && !File.Exists(tplDst))
                {
                    File.Copy(tplSrc, tplDst);
                }
            }
        }
        // pastas usadas pelo Studio/AssetCdStager mesmo vazias
        foreach (string dir in starter == ProjectStarter.Jogo2d ? new[] { "cd" } : new[] { "assets/textures", "assets/models", "assets/audio", "cd" })
        {
            Directory.CreateDirectory(Path.Combine(target, dir));
        }
        if (starter == ProjectStarter.CasaFechada)
        {
            if (File.Exists(Path.Combine(starterDir, "scenes", "sala_2.ps1scene.json")))
                StarterGames.CreateHouse(target, starterDir);
            else if (File.Exists(Path.Combine(source, "scenes", "sala_2.ps1scene.json")))
                StarterGames.CreateHouse(target, source);
        }
        GddInicial.Escrever(target, name, ps2: false); // E1: a filosofia e o mapa do jogo com o perfil do console
        return target;
    }

    private static bool Skip(string rel)
    {
        string first = rel.Split('/')[0];
        if (rel.Contains('/') && s_skipTopDirs.Contains(first, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }
        if (s_skipFiles.Contains(rel, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }
        // P07: a bancada de diagnóstico é do MeuJogoPS1 (a pasta bancada/ e os src/bancada_*), não do jogo novo; a engine
        // fica em engines/ps1 (o Makefile do modelo aponta ENGINE_DIR para ../../engines/ps1), nada dela é copiado
        if (first.Equals("bancada", StringComparison.OrdinalIgnoreCase) ||
            rel.StartsWith("src/bancada_", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (s_skipPrefixes.Any(p => rel.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }
        string ext = Path.GetExtension(rel);
        return ext.Equals(".o", StringComparison.OrdinalIgnoreCase) || ext.Equals(".d", StringComparison.OrdinalIgnoreCase);
    }
}
