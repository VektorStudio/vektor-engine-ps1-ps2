using System.Text.Json;
using Ps1Engine.Core.Filme3d;

namespace Ps1Engine.Core.Ps2.Captura;

/// <summary>Um registro de tomada lido de <c>tomadas/claquete.json</c> (gerado pelo Estúdio Completo do app).</summary>
public sealed record TomadaClaquete(
    int Numero,
    string Arquivo,
    string Personagem,
    string Cena,
    string Acao,
    int Quadros,
    float DuracaoSeg,
    string Nota,
    string Observacao,
    string VideoRef = "",
    float CorteInicioSeg = 0f,
    float CorteFimSeg = -1f);

/// <summary>
/// Lê a claquete digital (<c>tomadas/claquete.json</c>) enviada pelo app e exporta tomadas <c>.psmov3d</c>/<c>.skel32</c>
/// para <c>.bvh</c> padrão (Blender, Godot, Unity, Unreal) em 1 clique.
/// </summary>
public static class ClaqueteCaptura
{
    public const string NomeArquivo = "claquete.json";

    public static List<TomadaClaquete> Ler(string pastaSessao)
    {
        string arq = Path.Combine(pastaSessao, "tomadas", NomeArquivo);
        if (!File.Exists(arq)) arq = Path.Combine(pastaSessao, NomeArquivo);
        if (!File.Exists(arq)) return [];

        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(arq));
        var lista = new List<TomadaClaquete>();
        if (!doc.RootElement.TryGetProperty("tomadas", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
            return lista;
        foreach (JsonElement t in arr.EnumerateArray())
        {
            lista.Add(new TomadaClaquete(
                t.TryGetProperty("numero", out JsonElement n) ? n.GetInt32() : lista.Count + 1,
                t.TryGetProperty("arquivo", out JsonElement a) ? a.GetString() ?? "" : "",
                t.TryGetProperty("personagem", out JsonElement p) ? p.GetString() ?? "ator" : "ator",
                t.TryGetProperty("cena", out JsonElement c) ? c.GetString() ?? "cena_01" : "cena_01",
                t.TryGetProperty("acao", out JsonElement ac) ? ac.GetString() ?? "acao" : "acao",
                t.TryGetProperty("quadros", out JsonElement q) ? q.GetInt32() : 0,
                t.TryGetProperty("duracao_s", out JsonElement d) ? d.GetSingle() : 0f,
                t.TryGetProperty("nota", out JsonElement nt) ? nt.GetString() ?? "pendente" : "pendente",
                t.TryGetProperty("observacao", out JsonElement ob) ? ob.GetString() ?? "" : "",
                t.TryGetProperty("video_ref", out JsonElement vr) ? vr.GetString() ?? "" : "",
                t.TryGetProperty("in_s", out JsonElement ins) ? ins.GetSingle() : 0f,
                t.TryGetProperty("out_s", out JsonElement outs) ? outs.GetSingle() : -1f));
        }
        return lista;
    }

    /// <summary>Exporta uma única tomada <c>.psmov3d</c>/<c>.skel32</c> para <c>.bvh</c>, aplicando corte opcional [IN, OUT].</summary>
    public static string ExportarArquivoBvh(string origem, string? destino = null, float corteInicioSeg = 0f, float corteFimSeg = -1f)
    {
        string bvh;
        if (corteInicioSeg > 0f || corteFimSeg >= 0f)
        {
            string ext = Path.GetExtension(origem).ToLowerInvariant();
            Psmov3d t = ext == ".skel32" ? Psmov3d.LerSkel32(origem) : Psmov3d.Ler(origem);
            float t0 = t.Quadros.Count > 0 ? t.Quadros[0].T : 0f;
            var filtrados = t.Quadros
                .Where(q =>
                {
                    float rel = q.T - t0;
                    return rel + 1e-4f >= corteInicioSeg && (corteFimSeg < 0f || rel - 1e-4f <= corteFimSeg);
                })
                .ToList();
            if (filtrados.Count == 0)
                throw new InvalidDataException($"O corte [{corteInicioSeg:0.0}s .. {(corteFimSeg >= 0 ? corteFimSeg.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "s" : "fim")}] não deixou nenhum quadro.");

            float novoT0 = filtrados[0].T;
            long novaA0 = filtrados[0].Amostra;
            var reajustados = filtrados
                .Select(q => q with { T = q.T - novoT0, Amostra = q.Amostra - novaA0 })
                .ToList();
            string tmp = Path.Combine(Path.GetTempPath(), $"psmov_trim_{Guid.NewGuid():N}.psmov3d");
            try
            {
                Psmov3d.Gravar(tmp, t.TaxaAudio, t.Fps > 0 ? t.Fps : 30, t.ModoCamera,
                    t.Nomes.Count > 0 ? t.Nomes : Filme3dAssar.Feicoes52, t.TomadaJson, reajustados);
                bvh = Filme3dParaBvh.ConverterArquivo(tmp);
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (IOException) { }
            }
        }
        else
        {
            bvh = Filme3dParaBvh.ConverterArquivo(origem);
        }

        string alvo = destino ?? Path.ChangeExtension(origem, ".bvh");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(alvo))!);
        File.WriteAllText(alvo, bvh);
        return alvo;
    }

    /// <summary>
    /// Exporta todas as tomadas válidas de uma sessão para <c>.bvh</c>, pulando as marcadas como <c>"descartar"</c>
    /// (ou exportando apenas <c>"boa"</c> quando <paramref name="apenasBoas"/> for verdadeiro) e aplicando os cortes
    /// <c>[in_s, out_s]</c> registrados no Replay do celular.
    /// </summary>
    public static (int Exportados, int Pulados, List<string> Arquivos) ExportarSessaoParaBvh(string pastaSessao, string pastaDestino, bool apenasBoas = false)
    {
        List<TomadaClaquete> meta = Ler(pastaSessao);
        var porArquivo = meta.ToDictionary(m => m.Arquivo.Replace('\\', '/'), m => m, StringComparer.OrdinalIgnoreCase);
        var fontes = Directory.Exists(pastaSessao)
            ? Directory.EnumerateFiles(pastaSessao, "*.psmov3d", SearchOption.AllDirectories)
                .Concat(Directory.EnumerateFiles(pastaSessao, "*.skel32", SearchOption.AllDirectories))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList()
            : [];

        Directory.CreateDirectory(pastaDestino);
        var gerados = new List<string>();
        int pulados = 0;
        foreach (string f in fontes)
        {
            float corteIn = 0f;
            float corteOut = -1f;
            string rel = Path.GetRelativePath(pastaSessao, f).Replace('\\', '/');
            if (porArquivo.TryGetValue(rel, out TomadaClaquete? info))
            {
                if (info.Nota.Equals("descartar", StringComparison.OrdinalIgnoreCase) ||
                    (apenasBoas && !info.Nota.Equals("boa", StringComparison.OrdinalIgnoreCase)))
                {
                    pulados++;
                    continue;
                }
                corteIn = info.CorteInicioSeg;
                corteOut = info.CorteFimSeg;
            }
            else if (apenasBoas)
            {
                pulados++;
                continue;
            }
            string dest = Path.Combine(pastaDestino, Path.GetFileNameWithoutExtension(f) + ".bvh");
            ExportarArquivoBvh(f, dest, corteIn, corteOut);
            gerados.Add(dest);
        }
        return (gerados.Count, pulados, gerados);
    }
}
