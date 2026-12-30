using System.Text.Json;

namespace Ps1Engine.Core.World;

/// <summary>
/// QH5 (12/11/2026): o orçamento medido de cada sala. O gate de sala (<c>verify.py sala</c>) grava no
/// <c>orcamento_medido.json</c> do projeto o pior ponto do robô de QA (as linhas do quadro com e sem a lanterna e onde); a
/// certificação põe esse número ao lado da estimativa, e o gate <c>orcamento</c> reprova a sala que passa do limite do FPS
/// do jogo (<see cref="Ps1Budget.WarnLines"/>).
/// </summary>
public static class OrcamentoMedido
{
    public const string Arquivo = "orcamento_medido.json";

    /// <summary>O pior ponto de uma sala no gate de sala.</summary>
    public sealed record Sala(int ComLanterna, int SemLanterna, float X, float Z, int Pontos, string Data);

    /// <summary>As salas medidas do projeto (vazio sem o arquivo ou com o arquivo estragado).</summary>
    public static Dictionary<uint, Sala> Load(string projectDir)
    {
        var r = new Dictionary<uint, Sala>();
        string path = Path.Combine(projectDir, Arquivo);
        if (!File.Exists(path)) return r;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("salas", out JsonElement salas) || salas.ValueKind != JsonValueKind.Object) return r;
            foreach (JsonProperty p in salas.EnumerateObject())
            {
                if (!uint.TryParse(p.Name, out uint id)) continue;
                JsonElement e = p.Value;
                int Int(string k) => e.TryGetProperty(k, out JsonElement v) && v.TryGetInt32(out int n) ? n : 0;
                float Float(string k) => e.TryGetProperty(k, out JsonElement v) && v.TryGetSingle(out float f) ? f : 0;
                string Texto(string k) => e.TryGetProperty(k, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                int com = Int("comLanterna");
                if (com <= 0) continue;
                r[id] = new Sala(com, Int("semLanterna"), Float("x"), Float("z"), Int("pontos"), Texto("data"));
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new Dictionary<uint, Sala>();
        }
        return r;
    }
}
