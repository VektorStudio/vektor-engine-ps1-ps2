using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Ps1Engine.Core.Ps2.Prds;

/// <summary>Uma medida do hardware que a Central mandou (PRDS:HW &lt;nome&gt; &lt;valor...&gt; &lt;classe&gt;).</summary>
public sealed record PrdsMedida(string Nome, string Valor, string Classe);

/// <summary>PRDS13: uma sessão gravada (o sessao.json do tools/prds/sessoes.py).</summary>
public sealed record PrdsSessao(string Nome, string Gravada, int Linhas, string Alertas, string Pasta);

/// <summary>O estado da sessão da Central PRDS pelo registro do lado do PC (o tools/prds/central_pc.py).</summary>
public sealed class PrdsEstado
{
    /// <summary>A Central está conectada agora (a última linha de conexão foi a de entrada).</summary>
    public bool Conectada { get; set; }
    /// <summary>As vezes que a Central conectou de novo depois da primeira (a volta depois de cair, o PRDS3).</summary>
    public int Voltas { get; set; }
    public bool BatidaVista { get; set; }
    /// <summary>As capacidades em comum (o OLA do PRDS5), ou null se a Central ainda não disse.</summary>
    public string? Capacidades { get; set; }
    public string? Ping { get; set; }
    public double? FpsCentral { get; set; }
    public string? Iop { get; set; }
    public string? Quadros { get; set; }
    public Dictionary<string, PrdsMedida> Hardware { get; } = new(StringComparer.Ordinal);
    public int LinhasTelemetriaJogo { get; set; }
    /// <summary>PRDS9: a última leitura da memória (o PC:MEM do central_pc.py).</summary>
    public string? UltimaLeitura { get; set; }
    public int Linhas { get; set; }
}

/// <summary>
/// PRDS6 (28/11/2026): a Central PRDS dentro do Studio (a decisão do usuário de 18/11: a aba do PS2, crescendo do 📡
/// Console). O lado do PC continua sendo o <c>tools/prds/central_pc.py</c> (o gate usa o mesmo): o Studio o liga e o
/// para, e lê o registro que ele grava (um arquivo por sessão em <c>tools/prds/saida</c>). Aqui só se lê: as linhas
/// viram o estado da sessão.
/// </summary>
public static partial class Ps2CentralPrds
{
    /// <summary>A pasta dos registros, relativa à raiz do repositório.</summary>
    public static readonly string PastaSaida = Path.Combine("tools", "prds", "saida");

    [GeneratedRegex(@"^PRDS:HW\s+(\S+)\s+(.*)\s+(\S+)$")]
    private static partial Regex Hw();

    [GeneratedRegex(@"enviados=(\d+) recebidos=(\d+) min_ms=([\d.]+) med_ms=([\d.]+) max_ms=([\d.]+) desvio_ms=([\d.]+)")]
    private static partial Regex PingRx();

    [GeneratedRegex(@"\bfps=([\d.]+)")]
    private static partial Regex Fps();

    [GeneratedRegex(@"^PC:CAPS em comum \S+ \((.*)\)$")]
    private static partial Regex Caps();

    /// <summary>O estado da sessão pelas linhas do registro, na ordem.</summary>
    public static PrdsEstado Ler(IEnumerable<string> linhas)
    {
        var e = new PrdsEstado();
        int conexoes = 0;
        foreach (string l in linhas)
        {
            e.Linhas++;
            if (l.StartsWith("PC:CONEXAO a Central conectou", StringComparison.Ordinal))
            {
                e.Conectada = true;
                conexoes++;
            }
            else if (l.StartsWith("PC:CONEXAO a Central desconectou", StringComparison.Ordinal)) e.Conectada = false;
            else if (l.StartsWith("PC:BATIDA", StringComparison.Ordinal)) e.BatidaVista = true;
            else if (Caps().Match(l) is { Success: true } c) e.Capacidades = c.Groups[1].Value;
            else if (l.StartsWith("PC:QUADROS ", StringComparison.Ordinal)) e.Quadros = l[11..];
            else if (l.StartsWith("PRDS:PING ", StringComparison.Ordinal) && PingRx().Match(l) is { Success: true } p)
                e.Ping = $"{p.Groups[2].Value}/{p.Groups[1].Value}, médio {p.Groups[4].Value} ms (mín. {p.Groups[3].Value}, máx. {p.Groups[5].Value}, desvio {p.Groups[6].Value})";
            else if (l.StartsWith("PRDS:CENTRAL ", StringComparison.Ordinal) && Fps().Match(l) is { Success: true } f)
                e.FpsCentral = double.Parse(f.Groups[1].Value, CultureInfo.InvariantCulture);
            else if (l.StartsWith("PRDS:IOP", StringComparison.Ordinal)) e.Iop = l[5..];
            else if (l.StartsWith("PC:MEM ", StringComparison.Ordinal)) e.UltimaLeitura = l[7..];
            else if (Hw().Match(l) is { Success: true } h) e.Hardware[h.Groups[1].Value] = new PrdsMedida(h.Groups[1].Value, h.Groups[2].Value, h.Groups[3].Value);
            else if (l.StartsWith("PRDS:POS ", StringComparison.Ordinal) || l.StartsWith("PRDS:EVT ", StringComparison.Ordinal)) e.LinhasTelemetriaJogo++;
        }
        e.Voltas = Math.Max(0, conexoes - 1);
        return e;
    }

    /// <summary>O registro mais novo da pasta (central_*.log), ou null.</summary>
    public static string? RegistroMaisNovo(string pastaSaida) =>
        Directory.Exists(pastaSaida)
            ? new DirectoryInfo(pastaSaida).GetFiles("central_*.log").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.FullName
            : null;

    /// <summary>As últimas <paramref name="n"/> linhas de um registro que o PC ainda está escrevendo (abre sem trancar).</summary>
    public static List<string> LerRegistro(string arq)
    {
        using var fs = new FileStream(arq, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs);
        var linhas = new List<string>();
        while (sr.ReadLine() is { } l) linhas.Add(l);
        return linhas;
    }

    /// <summary>A raiz do repositório (a pasta com o tools/prds/central_pc.py), subindo a partir das pastas dadas.</summary>
    public static string? AcharRaiz(params string[] comecos)
    {
        foreach (string c in comecos)
        {
            for (DirectoryInfo? d = new(c); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "tools", "prds", "central_pc.py"))) return d.FullName;
        }
        return null;
    }

    /// <summary>
    /// O comando do lado do PC: <c>python tools/prds/central_pc.py --quieto --registro &lt;arq&gt;</c> (com a janela do
    /// monitor, se pedida). O registro novo fica em <c>tools/prds/saida/central_&lt;data&gt;.log</c>.
    /// </summary>
    public static ProcessStartInfo Comando(string raiz, string registro, bool janela, string python = "python")
    {
        var psi = new ProcessStartInfo(python) { WorkingDirectory = raiz, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true };
        psi.ArgumentList.Add(Path.Combine(raiz, "tools", "prds", "central_pc.py"));
        psi.ArgumentList.Add("--quieto");
        psi.ArgumentList.Add("--registro");
        psi.ArgumentList.Add(registro);
        if (janela) psi.ArgumentList.Add("--janela");
        return psi;
    }

    /// <summary>
    /// PRDS9: o pedido de leitura da memória do console (só leitura), na entrada do central_pc.py: "ler &lt;endereço hex&gt;
    /// &lt;bytes&gt;". Null se o texto não for um endereço hexadecimal e um tamanho de 1 a 4096 (a Central recusa o resto).
    /// </summary>
    public static string? PedidoLer(string endereco, string bytes)
    {
        string e = endereco.Trim();
        if (e.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) e = e[2..];
        if (!uint.TryParse(e, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint a)) return null;
        if (!int.TryParse(bytes.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n < 1 || n > 4096) return null;
        return $"ler {a:X8} {n}";
    }

    /// <summary>PRDS13: as sessões gravadas (o sessao.json de cada pasta de tools/prds/saida/sessoes), da mais nova à mais velha.</summary>
    public static List<PrdsSessao> Sessoes(string raiz)
    {
        string pasta = Path.Combine(raiz, PastaSaida, "sessoes");
        var lista = new List<PrdsSessao>();
        if (!Directory.Exists(pasta)) return lista;
        foreach (string dir in Directory.GetDirectories(pasta))
        {
            string arq = Path.Combine(dir, "sessao.json");
            if (!File.Exists(arq)) continue;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(arq));
                var r = doc.RootElement;
                string alertas = r.TryGetProperty("alertas", out var a) && a.ValueKind == System.Text.Json.JsonValueKind.Object
                    ? string.Join(", ", a.EnumerateObject().Select(p => $"{p.Value.GetInt32()} {p.Name}"))
                    : "";
                lista.Add(new PrdsSessao(r.GetProperty("nome").GetString() ?? Path.GetFileName(dir), r.GetProperty("gravada").GetString() ?? "",
                    r.GetProperty("linhas").GetInt32(), alertas, dir));
            }
            catch (Exception e) when (e is System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException or IOException)
            {
                System.Diagnostics.Trace.TraceWarning($"[Ps2CentralPrds] Sessão inválida em {arq}: {e.Message}");
            }
        }
        return [.. lista.OrderByDescending(s => s.Gravada, StringComparer.Ordinal)];
    }

    /// <summary>PRDS13: o comando que grava o registro como uma sessão (o tools/prds/sessoes.py gravar).</summary>
    public static ProcessStartInfo ComandoGravar(string raiz, string registro, string python = "python")
    {
        var psi = new ProcessStartInfo(python) { WorkingDirectory = raiz, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        psi.ArgumentList.Add(Path.Combine(raiz, "tools", "prds", "sessoes.py"));
        psi.ArgumentList.Add("gravar");
        psi.ArgumentList.Add(registro);
        return psi;
    }

    /// <summary>O nome do registro de uma sessão nova (o mesmo padrão do central_pc.py).</summary>
    public static string RegistroNovo(string raiz, DateTime agora) =>
        Path.Combine(raiz, PastaSaida, $"central_{agora:yyyy-MM-dd_HHmmss}.log");
}
