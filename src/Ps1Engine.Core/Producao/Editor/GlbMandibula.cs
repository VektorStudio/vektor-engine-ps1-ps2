using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using Ps1Engine.Core.Ps2;

namespace Ps1Engine.Core.Producao.Editor;

/// <summary>O que o <see cref="GlbMandibula.Adicionar"/> fez: o .glb novo, o osso novo (na lista do skin), quantos
/// vértices (cantos) passaram para ele e o nome do osso da cabeça.</summary>
public sealed record GlbMandibulaResultado(byte[] Glb, int Osso, int Vertices, string Cabeca);

/// <summary>
/// Acrescenta o osso "Mandíbula" a um .glb com esqueleto que já existe (DT-180), sem refazer o personagem: a malha, a
/// textura, as animações e os outros ossos ficam iguais. Com código próprio:
/// <list type="bullet">
/// <item>a cabeça é o osso com "cabeca" ou "head" no nome; a caixa dela são os vértices em que ela pesa mais;</item>
/// <item>a junta da mandíbula fica no meio da caixa, a 40% da altura da cabeça; o queixo são os vértices da cabeça abaixo
/// da junta e na frente do meio (a frente em +Z, a dos personagens do Studio); neles o peso da cabeça passa para a
/// mandíbula (o resto do peso, o do pescoço, fica);</item>
/// <item>o nó novo é filho da cabeça, sem giro, e a matriz inversa de ligação dele é a da cabeça deslocada até a junta:
/// parada, a mandíbula anda exatamente com a cabeça (o skin dela é igual ao da cabeça em todo quadro); na fala, o
/// lip-sync do jogo gira só ela.</item>
/// </list>
/// Aceita os índices dos ossos em 8 ou 16 bits e os pesos em float (o que o Studio grava e o Blender exporta).
/// </summary>
public static class GlbMandibula
{
    public const string Nome = "Mandíbula";

    /// <summary>A junta na altura da cabeça (0 = o fundo da caixa, 1 = o alto).</summary>
    public const float AlturaDaJunta = 0.4f;

    public static GlbMandibulaResultado Adicionar(byte[] glb)
    {
        if (glb.Length < 20 || BitConverter.ToUInt32(glb, 0) != 0x46546C67) throw new IaException("O arquivo não é um .glb (glTF binário).");
        int jsonTam = BitConverter.ToInt32(glb, 12);
        if (BitConverter.ToUInt32(glb, 16) != 0x4E4F534A) throw new IaException("O .glb não começa pelo JSON.");
        JsonNode raiz = JsonNode.Parse(Encoding.UTF8.GetString(glb, 20, jsonTam)) ?? throw new IaException("O JSON do .glb está vazio.");
        int o = 20 + jsonTam;
        if (o + 8 > glb.Length || BitConverter.ToUInt32(glb, o + 4) != 0x004E4942) throw new IaException("O .glb não tem a parte binária.");
        byte[] dados = glb.AsSpan(o + 8, BitConverter.ToInt32(glb, o)).ToArray();

        JsonArray nos = raiz["nodes"]?.AsArray() ?? throw new IaException("O .glb não tem nós.");
        JsonNode skin = raiz["skins"]?.AsArray().FirstOrDefault() ?? throw new IaException("O .glb não tem esqueleto (skin).");
        JsonArray juntas = skin["joints"]!.AsArray();
        string NomeDe(int j) => nos[juntas[j]!.GetValue<int>()]?["name"]?.GetValue<string>() ?? "";
        for (int j = 0; j < juntas.Count; j++)
        {
            string s = Ps2Personagem.NomeSimples(NomeDe(j));
            if (s.Contains("mandib", StringComparison.Ordinal) || s.Contains("queixo", StringComparison.Ordinal) || s.Contains("jaw", StringComparison.Ordinal))
                throw new IaException($"O .glb já tem a mandíbula (o osso \"{NomeDe(j)}\").");
        }
        int cab = Enumerable.Range(0, juntas.Count).FirstOrDefault(j => Ps2Personagem.NomeSimples(NomeDe(j)) is var s && (s.Contains("cabeca", StringComparison.Ordinal) || s.Contains("head", StringComparison.Ordinal)), -1);
        if (cab < 0) throw new IaException("O .glb não tem o osso da cabeça (um nome com \"cabeça\" ou \"head\").");
        int novo = juntas.Count;

        // as matrizes inversas de ligação (no glTF, coluna por coluna: lidas em ordem, dão a matriz do System.Numerics)
        JsonArray acessores = raiz["accessors"]!.AsArray(), views = raiz["bufferViews"]!.AsArray();
        Matrix4x4[] inv = new Matrix4x4[juntas.Count];
        if (skin["inverseBindMatrices"] is JsonNode ib)
        {
            var (ini, passo) = Lugar(acessores, views, ib.GetValue<int>(), 64);
            for (int j = 0; j < inv.Length; j++)
            {
                var f = new float[16];
                for (int k = 0; k < 16; k++) f[k] = BitConverter.ToSingle(dados, ini + j * passo + k * 4);
                inv[j] = new Matrix4x4(f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7], f[8], f[9], f[10], f[11], f[12], f[13], f[14], f[15]);
            }
        }
        else Array.Fill(inv, Matrix4x4.Identity);

        // os vértices de cada malha com esse skin: a posição, os ossos e os pesos
        var prims = new List<(int Pos, int Jun, int Pes)>();
        foreach (JsonNode? no in nos)
            if (no?["mesh"] is JsonNode mi && no["skin"] is JsonNode si && si.GetValue<int>() == 0)
                foreach (JsonNode? p in raiz["meshes"]![mi.GetValue<int>()]!["primitives"]!.AsArray())
                {
                    JsonNode at = p!["attributes"]!;
                    if (at["POSITION"] is JsonNode po && at["JOINTS_0"] is JsonNode jo && at["WEIGHTS_0"] is JsonNode we)
                        prims.Add((po.GetValue<int>(), jo.GetValue<int>(), we.GetValue<int>()));
                }
        if (prims.Count == 0) throw new IaException("O .glb não tem malha com os pesos dos ossos (JOINTS_0 e WEIGHTS_0).");
        var verts = new List<(Vector3 P, int JIni, int Tam8, float[] W)>();
        var vistos = new HashSet<int>();
        foreach (var (pa, ja, wa) in prims)
        {
            if (!vistos.Add(ja)) continue; // o mesmo acessor em 2 partes: uma vez só
            int n = acessores[pa]!["count"]!.GetValue<int>();
            int tipoJ = acessores[ja]!["componentType"]!.GetValue<int>();
            if (tipoJ is not (5121 or 5123)) throw new IaException("Os índices dos ossos têm de ser de 8 ou 16 bits.");
            if (acessores[wa]!["componentType"]!.GetValue<int>() != 5126) throw new IaException("Os pesos dos ossos têm de ser float.");
            int tam = tipoJ == 5121 ? 1 : 2;
            if (tam == 1 && novo > 255) throw new IaException("Ossos demais para o índice de 8 bits.");
            var (pi, pp) = Lugar(acessores, views, pa, 12);
            var (ji, jp) = Lugar(acessores, views, ja, 4 * tam);
            var (wi, wp) = Lugar(acessores, views, wa, 16);
            for (int v = 0; v < n; v++)
            {
                var pos = new Vector3(BitConverter.ToSingle(dados, pi + v * pp), BitConverter.ToSingle(dados, pi + v * pp + 4), BitConverter.ToSingle(dados, pi + v * pp + 8));
                float[] w = [.. Enumerable.Range(0, 4).Select(k => BitConverter.ToSingle(dados, wi + v * wp + k * 4))];
                verts.Add((pos, ji + v * jp, tam, w));
            }
        }
        int Junta(int ini, int tam, int k) => tam == 1 ? dados[ini + k] : BitConverter.ToUInt16(dados, ini + k * 2);
        int Maior(float[] w) => Array.IndexOf(w, w.Max());

        // a caixa da cabeça e a junta
        var daCabeca = verts.Where(x => Junta(x.JIni, x.Tam8, Maior(x.W)) == cab && x.W.Max() > 0).ToList();
        if (daCabeca.Count == 0) throw new IaException("Nenhum vértice tem a cabeça como osso principal.");
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (var x in daCabeca)
        {
            mn = Vector3.Min(mn, x.P);
            mx = Vector3.Max(mx, x.P);
        }
        Vector3 c = (mn + mx) / 2;
        var junta = new Vector3(c.X, mn.Y + AlturaDaJunta * (mx.Y - mn.Y), c.Z);

        // o queixo: os vértices da cabeça abaixo da junta e na frente do meio; o peso da cabeça passa para a mandíbula
        int movidos = 0;
        foreach (var x in daCabeca)
        {
            if (x.P.Y >= junta.Y || x.P.Z <= c.Z) continue;
            for (int k = 0; k < 4; k++)
            {
                if (x.W[k] <= 0 || Junta(x.JIni, x.Tam8, k) != cab) continue;
                if (x.Tam8 == 1) dados[x.JIni + k] = (byte)novo;
                else BitConverter.GetBytes((ushort)novo).CopyTo(dados, x.JIni + k * 2);
            }
            movidos++;
        }
        if (movidos == 0) throw new IaException("Não achei o queixo (vértices da cabeça abaixo da junta e na frente).");

        // o nó novo, filho da cabeça, sem giro: a junta no espaço da cabeça
        Vector3 local = Vector3.Transform(junta, inv[cab]);
        int noCab = juntas[cab]!.GetValue<int>();
        int noNovo = nos.Count;
        nos.Add(new JsonObject { ["name"] = Nome, ["translation"] = new JsonArray(local.X, local.Y, local.Z) });
        JsonNode cabNo = nos[noCab]!;
        if (cabNo["children"] is not JsonArray filhos) cabNo["children"] = filhos = [];
        filhos.Add(noNovo);
        juntas.Add(noNovo);

        // as matrizes inversas com a da mandíbula: inv(T(local) · ligação da cabeça) = inv(cabeça) · T(-local)
        Matrix4x4 invMand = inv[cab] * Matrix4x4.CreateTranslation(-local);
        var bytes = new List<byte>();
        foreach (Matrix4x4 m in inv.Append(invMand))
            foreach (float f in new[] { m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44 })
                bytes.AddRange(BitConverter.GetBytes(f));
        var final = new List<byte>(dados);
        while (final.Count % 4 != 0) final.Add(0);
        views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = final.Count, ["byteLength"] = bytes.Count });
        final.AddRange(bytes);
        acessores.Add(new JsonObject { ["bufferView"] = views.Count - 1, ["componentType"] = 5126, ["count"] = inv.Length + 1, ["type"] = "MAT4" });
        skin["inverseBindMatrices"] = acessores.Count - 1;
        while (final.Count % 4 != 0) final.Add(0);
        raiz["buffers"]![0]!["byteLength"] = final.Count;

        byte[] json = Encoding.UTF8.GetBytes(raiz.ToJsonString());
        int jsonPad = (json.Length + 3) & ~3;
        using var ms = new MemoryStream();
        using var w2 = new BinaryWriter(ms);
        w2.Write(0x46546C67u);
        w2.Write(2u);
        w2.Write(12 + 8 + jsonPad + 8 + final.Count);
        w2.Write(jsonPad);
        w2.Write(0x4E4F534Au);
        w2.Write(json);
        for (int i = json.Length; i < jsonPad; i++) w2.Write((byte)' ');
        w2.Write(final.Count);
        w2.Write(0x004E4942u);
        w2.Write(final.ToArray());
        return new GlbMandibulaResultado(ms.ToArray(), novo, movidos, NomeDe(cab));
    }

    /// <summary>O começo dos dados de um acessor e o passo entre os itens (o byteStride da view, senão o tamanho do item).</summary>
    private static (int Inicio, int Passo) Lugar(JsonArray acessores, JsonArray views, int a, int tamItem)
    {
        JsonNode ac = acessores[a]!;
        JsonNode vw = views[ac["bufferView"]!.GetValue<int>()]!;
        int ini = (vw["byteOffset"]?.GetValue<int>() ?? 0) + (ac["byteOffset"]?.GetValue<int>() ?? 0);
        return (ini, vw["byteStride"]?.GetValue<int>() ?? tamItem);
    }
}
