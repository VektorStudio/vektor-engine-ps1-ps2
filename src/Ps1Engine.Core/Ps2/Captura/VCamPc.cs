using System.Numerics;
using System.Text.Json;

namespace Ps1Engine.Core.Ps2.Captura;

/// <summary>Um quadro de Câmera Virtual (VCam) recebido ao vivo via UDP ou lido de <c>camera/vcam_XX.json</c>.</summary>
public sealed record QuadroVCamPc(float T, Vector3 Posicao, Quaternion Giro, float FovGraus);

/// <summary>Uma tomada completa de Câmera Virtual (VCam 60 fps) gravada pelo app Android.</summary>
public sealed record TomadaVCamPc(string Nome, float Suavizacao, string TravaEixo, IReadOnlyList<QuadroVCamPc> Quadros)
{
    public float DuracaoSeg => Quadros.Count < 2 ? 0f : Math.Max(0f, Quadros[^1].T - Quadros[0].T);
}

/// <summary>
/// Leitor PC da Câmera Virtual (VCam) do app Android:
/// - arquivos <c>camera/vcam_XX.json</c> (gravados no celular);
/// - pacotes UDP ao vivo <c>{"vcam":1,"t":...,"cam":[tx,ty,tz,qx,qy,qz,qw],"fov":...}</c> na porta 47322.
/// </summary>
public static class VCamPc
{
    public static QuadroVCamPc? LerPacoteUdp(byte[] pacote)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(pacote);
            JsonElement r = doc.RootElement;
            if (!r.TryGetProperty("vcam", out JsonElement v) || v.ValueKind != JsonValueKind.Number || v.GetInt32() != 1)
                return null;
            if (!r.TryGetProperty("cam", out JsonElement c) || c.ValueKind != JsonValueKind.Array || c.GetArrayLength() < 7)
                return null;
            float t = r.TryGetProperty("t", out JsonElement tEl) ? tEl.GetSingle() : 0f;
            float fov = r.TryGetProperty("fov", out JsonElement fEl) ? fEl.GetSingle() : 50f;
            return new QuadroVCamPc(
                t,
                new Vector3(c[0].GetSingle(), c[1].GetSingle(), c[2].GetSingle()),
                new Quaternion(c[3].GetSingle(), c[4].GetSingle(), c[5].GetSingle(), c[6].GetSingle()),
                fov);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    public static TomadaVCamPc LerArquivo(string caminho) => LerJson(File.ReadAllText(caminho));

    public static TomadaVCamPc LerJson(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement r = doc.RootElement;
        if (r.TryGetProperty("tipo", out JsonElement tp) && tp.GetString() != "vcam")
            throw new InvalidDataException("O arquivo JSON não é uma tomada VCam.");
        string nome = r.TryGetProperty("nome", out JsonElement nEl) ? nEl.GetString() ?? "vcam" : "vcam";
        float suav = r.TryGetProperty("suavizacao", out JsonElement sEl) ? sEl.GetSingle() : 0f;
        string trava = r.TryGetProperty("trava_eixo", out JsonElement trEl) ? trEl.GetString() ?? "livre" : "livre";
        var quadros = new List<QuadroVCamPc>();
        if (r.TryGetProperty("quadros", out JsonElement arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement q in arr.EnumerateArray())
            {
                if (q.ValueKind != JsonValueKind.Array || q.GetArrayLength() < 9) continue;
                quadros.Add(new QuadroVCamPc(
                    q[0].GetSingle(),
                    new Vector3(q[1].GetSingle(), q[2].GetSingle(), q[3].GetSingle()),
                    new Quaternion(q[4].GetSingle(), q[5].GetSingle(), q[6].GetSingle(), q[7].GetSingle()),
                    q[8].GetSingle()));
            }
        }
        return new TomadaVCamPc(nome, suav, trava, quadros);
    }
}
