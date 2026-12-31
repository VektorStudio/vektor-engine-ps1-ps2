using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace Ps1Engine.Core.Build;

public sealed record ArquivoManifestoLite(string Caminho, string Sha256, long Tamanho);

public sealed record ManifestoLite(
    int SchemaVersion,
    string Plataforma,
    string Versao,
    DateTime DataUtc,
    string Executavel,
    List<ArquivoManifestoLite> Arquivos);

public sealed record ResultadoVerificacaoLite(
    bool Integro,
    int TotalArquivos,
    int Ausentes,
    int Divergentes,
    IReadOnlyList<string> Problemas);

public sealed record BackupModuloIaInfo(
    string Id,
    string Nome,
    string Caminho,
    DateTime DataUtc,
    int QuantidadeArquivos);

/// <summary>
/// Gestão de manifesto de integridade da edição Lite (<c>lite-manifesto.json</c>) e backup/rollback seguro dos módulos
/// de IA em <c>&lt;iaRoot&gt;/.vektor-rollback/</c>, sem nunca alterar projetos ou <c>assets/ia</c>.
/// </summary>
public static class AtualizarLite
{
    public const string NomeManifesto = "lite-manifesto.json";
    public const string PastaRollbackIa = ".vektor-rollback";
    private const string ArquivoMetaBackupIa = ".vektor-backup.json";
    private static readonly JsonSerializerOptions JsonOpcoes = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

    public static ManifestoLite GerarManifesto(string liteHome, string plataforma, string versao, string executavel, IEnumerable<string> caminhosRelativos)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(liteHome);
        string home = Path.GetFullPath(liteHome);
        var itens = new List<ArquivoManifestoLite>();
        foreach (string rel in caminhosRelativos.Select(c => c.Replace('\\', '/')).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.Ordinal))
        {
            string full = ResolverSeguro(home, rel);
            if (!File.Exists(full))
                throw new FileNotFoundException($"Arquivo ausente ao gerar manifesto Lite: {rel}", full);
            itens.Add(new ArquivoManifestoLite(rel, Sha256Arquivo(full), new FileInfo(full).Length));
        }
        return new ManifestoLite(1, plataforma, versao, DateTime.UtcNow, executavel, itens);
    }

    public static void GravarManifesto(string liteHome, ManifestoLite manifesto)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(liteHome);
        ArgumentNullException.ThrowIfNull(manifesto);
        string home = Path.GetFullPath(liteHome);
        Directory.CreateDirectory(home);
        string dest = Path.Combine(home, NomeManifesto);
        string tmp = dest + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(manifesto, JsonOpcoes));
            File.Move(tmp, dest, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    public static ManifestoLite? LerManifesto(string liteHome)
    {
        if (string.IsNullOrWhiteSpace(liteHome)) return null;
        string path = Path.Combine(Path.GetFullPath(liteHome), NomeManifesto);
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<ManifestoLite>(File.ReadAllText(path), JsonOpcoes);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static ResultadoVerificacaoLite VerificarIntegridade(string liteHome)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(liteHome);
        string home = Path.GetFullPath(liteHome);
        ManifestoLite? man = LerManifesto(home);
        if (man == null || man.SchemaVersion != 1 || man.Arquivos.Count == 0)
            return new ResultadoVerificacaoLite(false, 0, 0, 0, ["lite-manifesto.json ausente ou inválido."]);

        int ausentes = 0, divergentes = 0;
        var problemas = new List<string>();
        foreach (ArquivoManifestoLite arq in man.Arquivos)
        {
            string full;
            try
            {
                full = ResolverSeguro(home, arq.Caminho);
            }
            catch (InvalidDataException ex)
            {
                divergentes++;
                problemas.Add(ex.Message);
                continue;
            }
            if (!File.Exists(full))
            {
                ausentes++;
                problemas.Add("ausente: " + arq.Caminho);
                continue;
            }
            var info = new FileInfo(full);
            if (info.Length != arq.Tamanho || !Sha256Arquivo(full).Equals(arq.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                divergentes++;
                problemas.Add("divergente: " + arq.Caminho);
            }
        }
        return new ResultadoVerificacaoLite(ausentes == 0 && divergentes == 0, man.Arquivos.Count, ausentes, divergentes, problemas);
    }

    /// <summary>Cria um backup completo de uma pasta de módulo de IA gerenciado antes de atualizar ou remover.</summary>
    public static BackupModuloIaInfo BackupModuloIa(string iaRoot, string moduloId, string pastaModulo, DateTime? agora = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(iaRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(moduloId);
        ArgumentException.ThrowIfNullOrWhiteSpace(pastaModulo);

        string root = Path.GetFullPath(iaRoot);
        string src = Path.GetFullPath(pastaModulo);
        if (!Directory.Exists(src) || !Directory.EnumerateFileSystemEntries(src).Any())
            throw new DirectoryNotFoundException($"A pasta do módulo '{moduloId}' não existe ou está vazia: {src}");

        DateTime ts = (agora ?? DateTime.Now).ToUniversalTime();
        string basePasta = Path.Combine(root, PastaRollbackIa, SanitizarId(moduloId));
        Directory.CreateDirectory(basePasta);
        string nome = ts.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture);
        string destino = Path.Combine(basePasta, nome);
        int n = 1;
        while (Directory.Exists(destino)) destino = Path.Combine(basePasta, $"{nome}_{n++}");
        string finalNome = Path.GetFileName(destino);

        int count = 0;
        Directory.CreateDirectory(destino);
        foreach (string file in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
        {
            if (new FileInfo(file).LinkTarget != null) continue;
            string rel = Path.GetRelativePath(src, file);
            string to = Path.Combine(destino, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to, overwrite: true);
            count++;
        }
        var meta = new MetaBackupIa(moduloId, src, ts, count);
        File.WriteAllText(Path.Combine(destino, ArquivoMetaBackupIa), JsonSerializer.Serialize(meta, JsonOpcoes));
        return new BackupModuloIaInfo(moduloId, finalNome, destino, ts, count);
    }

    public static IReadOnlyList<BackupModuloIaInfo> ListarBackupsIa(string iaRoot, string? moduloId = null)
    {
        if (string.IsNullOrWhiteSpace(iaRoot)) return [];
        string rollbackRoot = Path.Combine(Path.GetFullPath(iaRoot), PastaRollbackIa);
        if (!Directory.Exists(rollbackRoot)) return [];

        IEnumerable<string> modDirs = !string.IsNullOrWhiteSpace(moduloId)
            ? [Path.Combine(rollbackRoot, SanitizarId(moduloId))]
            : Directory.GetDirectories(rollbackRoot);

        var lista = new List<BackupModuloIaInfo>();
        foreach (string modDir in modDirs)
        {
            if (!Directory.Exists(modDir)) continue;
            foreach (string snap in Directory.GetDirectories(modDir))
            {
                string metaPath = Path.Combine(snap, ArquivoMetaBackupIa);
                if (!File.Exists(metaPath)) continue;
                try
                {
                    MetaBackupIa? meta = JsonSerializer.Deserialize<MetaBackupIa>(File.ReadAllText(metaPath), JsonOpcoes);
                    if (meta == null) continue;
                    lista.Add(new BackupModuloIaInfo(meta.Id, Path.GetFileName(snap), snap, meta.DataUtc, meta.QuantidadeArquivos));
                }
                catch (JsonException)
                {
                    // backup malformado ignorado com segurança
                }
            }
        }
        return lista.OrderByDescending(b => b.DataUtc).ThenByDescending(b => b.Nome, StringComparer.Ordinal).ToArray();
    }

    /// <summary>Restaura o backup mais recente (ou especificado) de um módulo de IA para a pasta original.</summary>
    public static BackupModuloIaInfo RestaurarModuloIa(string iaRoot, string moduloId, string? pastaDestino = null, string? nomeBackup = null)
    {
        IReadOnlyList<BackupModuloIaInfo> backups = ListarBackupsIa(iaRoot, moduloId);
        BackupModuloIaInfo alvo = !string.IsNullOrWhiteSpace(nomeBackup)
            ? backups.FirstOrDefault(b => b.Nome.Equals(nomeBackup, StringComparison.OrdinalIgnoreCase))
              ?? throw new DirectoryNotFoundException($"Backup '{nomeBackup}' não encontrado para '{moduloId}'.")
            : (backups.Count > 0 ? backups[0] : throw new InvalidOperationException($"Nenhum backup disponível para o módulo '{moduloId}'."));

        MetaBackupIa? meta = JsonSerializer.Deserialize<MetaBackupIa>(File.ReadAllText(Path.Combine(alvo.Caminho, ArquivoMetaBackupIa)), JsonOpcoes);
        string destino = Path.GetFullPath(pastaDestino ?? meta?.DestinoOriginal
            ?? throw new InvalidDataException("Destino original ausente no backup do módulo."));

        Directory.CreateDirectory(destino);
        foreach (string file in Directory.EnumerateFiles(alvo.Caminho, "*", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file).Equals(ArquivoMetaBackupIa, StringComparison.OrdinalIgnoreCase)) continue;
            string rel = Path.GetRelativePath(alvo.Caminho, file).Replace('\\', '/');
            string to = ResolverSeguro(destino, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            string tmp = to + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
            try
            {
                File.Copy(file, tmp, overwrite: true);
                File.Move(tmp, to, overwrite: true);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }
        return alvo;
    }

    private static string SanitizarId(string id) =>
        string.Concat(id.Select(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_'));

    private static string ResolverSeguro(string baseDir, string rel)
    {
        string baseFull = Path.GetFullPath(baseDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string full = Path.GetFullPath(Path.Combine(baseFull, rel.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(baseFull, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Caminho fora da pasta permitida: '{rel}'.");
        return full;
    }

    private static string Sha256Arquivo(string caminho)
    {
        using var stream = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.SequentialScan);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private sealed record MetaBackupIa(string Id, string DestinoOriginal, DateTime DataUtc, int QuantidadeArquivos);
}
