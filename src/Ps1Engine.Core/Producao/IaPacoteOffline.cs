using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace Ps1Engine.Core.Producao;

public sealed record ItemPacoteIaOffline(string Caminho, long Tamanho, string Sha256);

public sealed record ManifestoPacoteIaOffline(
    int SchemaVersion,
    DateTime DataUtc,
    int TotalArquivos,
    long TotalBytes,
    List<ItemPacoteIaOffline> Arquivos);

public sealed record ResultadoPacoteIaOffline(
    bool Sucesso,
    int Processados,
    int Ignorados,
    long BytesTransferidos,
    string PastaPacote,
    IReadOnlyList<string> Erros)
{
    public string Resumo => Sucesso
        ? $"✔ {Processados} arquivo(s) processado(s) ({BytesTransferidos / (1024.0 * 1024.0):F2} MiB), {Ignorados} já atualizado(s)."
        : $"✖ {Erros.Count} erro(s): {string.Join(" | ", Erros.Take(3))}";
}

/// <summary>
/// Exporta e importa os pesos/modelos de IA entre o PC principal e notebooks em viagem via pendrive/pasta offline,
/// conferindo integridade por SHA-256 e medindo espaço livre em disco antes de baixar ou copiar.
/// </summary>
public static class IaPacoteOffline
{
    public const string NomeManifesto = "vektor-ia-pacote.json";
    private static readonly JsonSerializerOptions JsonOpcoes = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

    public static long EspacoLivreBytes(string pasta)
    {
        if (string.IsNullOrWhiteSpace(pasta)) return -1;
        try
        {
            string full = Path.GetFullPath(pasta);
            string? root = Path.GetPathRoot(full);
            if (string.IsNullOrWhiteSpace(root)) return -1;
            var drive = new DriveInfo(root);
            return drive.IsReady ? drive.AvailableFreeSpace : -1;
        }
        catch (ArgumentException) { return -1; }
        catch (IOException) { return -1; }
    }

    public static string FormatarEspacoLivre(string pasta)
    {
        long bytes = EspacoLivreBytes(pasta);
        if (bytes < 0) return "espaço livre indisponível";
        string unidade = Path.GetPathRoot(Path.GetFullPath(pasta)) ?? pasta;
        double gib = bytes / (1024.0 * 1024.0 * 1024.0);
        return string.Create(CultureInfo.InvariantCulture, $"Espaço livre em {unidade}: {gib:F2} GiB");
    }

    public static ResultadoPacoteIaOffline Exportar(
        string iaRoot,
        string pastaDestino,
        IProgress<(int pct, string msg)>? progresso = null,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(iaRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(pastaDestino);

        string modelosDir = Path.GetFullPath(Path.Combine(iaRoot, "modelos"));
        string destDir = Path.GetFullPath(pastaDestino);
        if (!Directory.Exists(modelosDir))
            return new ResultadoPacoteIaOffline(false, 0, 0, 0, destDir, [$"Pasta de modelos não existe: {modelosDir}"]);

        List<string> arquivos = Directory.EnumerateFiles(modelosDir, "*", SearchOption.AllDirectories)
            .Where(f => !Path.GetFileName(f).StartsWith('.'))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (arquivos.Count == 0)
            return new ResultadoPacoteIaOffline(false, 0, 0, 0, destDir, ["Nenhum modelo/peso encontrado em tools/ia/modelos para exportar."]);

        long totalNecessario = arquivos.Sum(f => new FileInfo(f).Length);
        Directory.CreateDirectory(destDir);
        long livre = EspacoLivreBytes(destDir);
        if (livre >= 0 && livre < totalNecessario)
        {
            double reqGiB = totalNecessario / (1024.0 * 1024.0 * 1024.0);
            double freeGiB = livre / (1024.0 * 1024.0 * 1024.0);
            return new ResultadoPacoteIaOffline(false, 0, 0, 0, destDir,
                [$"Espaço livre insuficiente no destino ({freeGiB:F2} GiB livres, precisa de {reqGiB:F2} GiB)."]);
        }

        var itens = new List<ItemPacoteIaOffline>(arquivos.Count);
        int processados = 0, ignorados = 0;
        long bytes = 0;

        for (int i = 0; i < arquivos.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            string src = arquivos[i];
            string rel = Path.GetRelativePath(modelosDir, src).Replace('\\', '/');
            string dst = ResolverSeguro(destDir, rel);
            string sha = Sha256Arquivo(src);
            long tam = new FileInfo(src).Length;

            int pct = (int)Math.Round((i + 1) * 100.0 / arquivos.Count);
            progresso?.Report((pct, $"Exportando {rel} ({tam / (1024.0 * 1024.0):F1} MiB)..."));

            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            if (File.Exists(dst) && new FileInfo(dst).Length == tam && Sha256Arquivo(dst).Equals(sha, StringComparison.OrdinalIgnoreCase))
            {
                ignorados++;
            }
            else
            {
                string tmp = dst + ".tmp";
                File.Copy(src, tmp, overwrite: true);
                File.Move(tmp, dst, overwrite: true);
                processados++;
                bytes += tam;
            }
            itens.Add(new ItemPacoteIaOffline(rel, tam, sha));
        }

        var man = new ManifestoPacoteIaOffline(1, DateTime.UtcNow, itens.Count, itens.Sum(x => x.Tamanho), itens);
        string manPath = Path.Combine(destDir, NomeManifesto);
        string manTmp = manPath + ".tmp";
        File.WriteAllText(manTmp, JsonSerializer.Serialize(man, JsonOpcoes));
        File.Move(manTmp, manPath, overwrite: true);

        return new ResultadoPacoteIaOffline(true, processados, ignorados, bytes, destDir, []);
    }

    public static ResultadoPacoteIaOffline Importar(
        string pastaOrigem,
        string iaRoot,
        IProgress<(int pct, string msg)>? progresso = null,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pastaOrigem);
        ArgumentException.ThrowIfNullOrWhiteSpace(iaRoot);

        string srcDir = Path.GetFullPath(pastaOrigem);
        string modelosDir = Path.GetFullPath(Path.Combine(iaRoot, "modelos"));
        string manPath = Path.Combine(srcDir, NomeManifesto);
        if (!File.Exists(manPath))
            return new ResultadoPacoteIaOffline(false, 0, 0, 0, srcDir, [$"Manifesto {NomeManifesto} não encontrado em {srcDir}."]);

        ManifestoPacoteIaOffline? man;
        try
        {
            man = JsonSerializer.Deserialize<ManifestoPacoteIaOffline>(File.ReadAllText(manPath), JsonOpcoes);
        }
        catch (JsonException ex)
        {
            return new ResultadoPacoteIaOffline(false, 0, 0, 0, srcDir, [$"Manifesto inválido: {ex.Message}"]);
        }
        if (man == null || man.SchemaVersion != 1 || man.Arquivos.Count == 0)
            return new ResultadoPacoteIaOffline(false, 0, 0, 0, srcDir, ["Manifesto offline vazio ou incompatível."]);

        Directory.CreateDirectory(modelosDir);
        long livre = EspacoLivreBytes(modelosDir);
        if (livre >= 0 && livre < man.TotalBytes)
        {
            double reqGiB = man.TotalBytes / (1024.0 * 1024.0 * 1024.0);
            double freeGiB = livre / (1024.0 * 1024.0 * 1024.0);
            return new ResultadoPacoteIaOffline(false, 0, 0, 0, srcDir,
                [$"Espaço livre insuficiente em {modelosDir} ({freeGiB:F2} GiB livres, pacote tem {reqGiB:F2} GiB)."]);
        }

        int processados = 0, ignorados = 0;
        long bytes = 0;
        var erros = new List<string>();

        for (int i = 0; i < man.Arquivos.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            ItemPacoteIaOffline item = man.Arquivos[i];
            string src, dst;
            try
            {
                src = ResolverSeguro(srcDir, item.Caminho);
                dst = ResolverSeguro(modelosDir, item.Caminho);
            }
            catch (InvalidDataException ex)
            {
                erros.Add(ex.Message);
                continue;
            }

            if (!File.Exists(src))
            {
                erros.Add("ausente: " + item.Caminho);
                continue;
            }

            long tam = new FileInfo(src).Length;
            string sha = Sha256Arquivo(src);
            if (tam != item.Tamanho || !sha.Equals(item.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                erros.Add("SHA-256 divergente (arquivo corrompido): " + item.Caminho);
                continue;
            }

            int pct = (int)Math.Round((i + 1) * 100.0 / man.Arquivos.Count);
            progresso?.Report((pct, $"Importando {item.Caminho}..."));

            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            if (File.Exists(dst) && new FileInfo(dst).Length == tam && Sha256Arquivo(dst).Equals(sha, StringComparison.OrdinalIgnoreCase))
            {
                ignorados++;
                continue;
            }

            string tmp = dst + ".tmp";
            File.Copy(src, tmp, overwrite: true);
            File.Move(tmp, dst, overwrite: true);
            processados++;
            bytes += tam;
        }

        return new ResultadoPacoteIaOffline(erros.Count == 0, processados, ignorados, bytes, srcDir, erros);
    }

    private static string ResolverSeguro(string baseDir, string rel)
    {
        if (string.IsNullOrWhiteSpace(rel) || Path.IsPathRooted(rel))
            throw new InvalidDataException($"Caminho inválido no pacote offline: '{rel}'");
        string full = Path.GetFullPath(Path.Combine(baseDir, rel.Replace('/', Path.DirectorySeparatorChar)));
        string prefixo = baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Caminho fora da pasta permitida: '{rel}'");
        return full;
    }

    private static string Sha256Arquivo(string path)
    {
        using FileStream fs = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }
}
