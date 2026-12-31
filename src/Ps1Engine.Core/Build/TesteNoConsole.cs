using System.Diagnostics;
using System.Text.Json;

namespace Ps1Engine.Core.Build;

/// <summary>O último teste no console de verdade (o SCPH-90006): o commit que rodou nele, a data e o que foi testado.</summary>
public sealed record TesteNoConsoleMarca(string Commit, string Data, string OQue);

/// <summary>
/// ES12 (28/11/2026): "o que mudou desde o último teste no console". O usuário marca o commit que rodou no aparelho
/// (<c>dados/teste_no_console.json</c>, no repositório); o painel da aba 📡 Console do PS2 e o <c>ps1cli console-teste</c>
/// listam os commits que vieram depois e ainda não rodaram nele.
/// </summary>
public static class TesteNoConsole
{
    public static string Arquivo(string repo) => Path.Combine(repo, "dados", "teste_no_console.json");

    public static TesteNoConsoleMarca? Ler(string repo)
    {
        string f = Arquivo(repo);
        if (!File.Exists(f)) return null;
        try
        {
            using JsonDocument d = JsonDocument.Parse(File.ReadAllText(f));
            JsonElement r = d.RootElement;
            string S(string k) => r.TryGetProperty(k, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            return S("commit") is { Length: > 0 } c ? new TesteNoConsoleMarca(c, S("data"), S("oQue")) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Marca o commit atual (HEAD) como testado no console agora. Devolve a marca ou null sem o git.</summary>
    public static TesteNoConsoleMarca? Marcar(string repo, string oQue, DateTime? quando = null)
    {
        string? head = Git(repo, "rev-parse", "--short=8", "HEAD")?.Trim();
        if (string.IsNullOrEmpty(head)) return null;
        var m = new TesteNoConsoleMarca(head, (quando ?? DateTime.Now).ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture), oQue.Trim());
        Directory.CreateDirectory(Path.GetDirectoryName(Arquivo(repo))!);
        File.WriteAllText(Arquivo(repo), JsonSerializer.Serialize(new { commit = m.Commit, data = m.Data, oQue = m.OQue }, Json) + "\n");
        return m;
    }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Os commits depois do último teste no console (o mais novo primeiro, "hash assunto"); null sem a marca ou sem o git.</summary>
    public static List<string>? CommitsDepois(string repo, int max = 200)
    {
        TesteNoConsoleMarca? m = Ler(repo);
        if (m == null) return null;
        string? log = Git(repo, "log", "--oneline", "--no-decorate", $"-{max}", $"{m.Commit}..HEAD");
        return log?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }

    /// <summary>O texto do painel (o mesmo no Studio e no ps1cli).</summary>
    public static string Texto(string repo)
    {
        TesteNoConsoleMarca? m = Ler(repo);
        if (m == null) return "Nenhum teste no console marcado ainda: depois de rodar no aparelho, marque o commit (✔ Testei no console).";
        List<string>? c = CommitsDepois(repo);
        string cab = $"Último teste no console: {m.Data}, o commit {m.Commit}" + (m.OQue.Length > 0 ? $" ({m.OQue})" : "") + ".";
        if (c == null) return cab + " Sem o git (ou o commit sumiu do histórico): a lista não sai.";
        if (c.Count == 0) return cab + " Nada mudou desde então.";
        return cab + $" {c.Count} commit(s) ainda não rodaram no console:\n" + string.Join("\n", c);
    }

    private static string? Git(string repo, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo("git") { WorkingDirectory = repo, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (string a in args) psi.ArgumentList.Add(a);
            psi.StandardOutputEncoding = System.Text.Encoding.UTF8;
            using Process? p = Process.Start(psi);
            if (p == null) return null;
            string o = p.StandardOutput.ReadToEnd();
            p.WaitForExit(10000);
            return p.ExitCode == 0 ? o : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
