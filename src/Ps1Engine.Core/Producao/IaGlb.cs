using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ps1Engine.Core.Producao;

/// <summary>Um triângulo do personagem para o .glb: os 3 cantos com a posição, a cor (0..1), o S,T (null = sem textura), os ossos e os pesos.</summary>
public sealed record IaGlbCanto(Vector3 Pos, Vector3 Cor, Vector2? St, int[] Ossos, float[] Pesos);

/// <summary>Um alvo de morph (uma expressão do rosto, item 53e): o nome e o deslocamento de cada canto (na mesma ordem dos
/// cantos do <see cref="IaGlb.Gravar"/>; no <see cref="IaHumanoBase"/>, de cada vértice).</summary>
public sealed record IaGlbMorph(string Nome, Vector3[] Delta);

/// <summary>
/// A textura em índices com as paletas por faixa (53f): o lado, o índice de cada texel e as paletas (256 cores 0xRRGGBB,
/// na ordem dos índices; a 1ª é a base, as outras as variações). Vai no <c>extras.paleta_faixas</c> do .glb; o leitor
/// do PS2 usa os índices como estão e leva todas as paletas ao jogo (a troca é só da CLUT).
/// </summary>
/// <remarks><c>Transparente</c> (DT-230): o índice que o PS2 leva com o alfa 0 em todas as paletas (as pontas das mechas,
/// recortadas pelo teste de alfa); -1 = nenhum.</remarks>
public sealed record IaGlbPaleta(int Lado, byte[] Indices, IReadOnlyList<uint[]> Paletas, IReadOnlyList<string> Nomes, int Transparente = -1);

/// <summary>
/// Grava o personagem da IA num .glb (glTF 2.0 binário), com código próprio: a malha em 2 partes (a que usa a textura e
/// a que fica só com a cor de cada vértice), o esqueleto (um nó por osso, o skin com as matrizes inversas de ligação),
/// até 4 ossos por vértice no formato (aqui só 2 têm peso), a textura PNG dentro do arquivo e os clipes (a rotação de
/// cada osso e a posição da raiz, um quadro a cada 1/30 s, interpolação linear). O <c>extras.laco</c> de cada clipe
/// diz se ele repete. É o que <see cref="Ps2.Ps2Personagem"/> lê (jogador) e o que <c>atores.json</c> aponta (ator);
/// o Blender também abre.
/// </summary>
public static class IaGlb
{
    private sealed class Bin : IDisposable
    {
        public readonly MemoryStream Dados = new();

        public void Dispose() => Dados.Dispose();
        public readonly JsonArray Views = [];
        public readonly JsonArray Acessores = [];

        private int View(byte[] b)
        {
            while (Dados.Length % 4 != 0) Dados.WriteByte(0);
            var v = new JsonObject { ["buffer"] = 0, ["byteOffset"] = Dados.Length, ["byteLength"] = b.Length };
            Dados.Write(b);
            Views.Add(v);
            return Views.Count - 1;
        }

        public int Imagem(byte[] png) => View(png);

        public int Floats(IReadOnlyList<float[]> itens, string tipo, bool minMax = false)
        {
            int comps = itens.Count > 0 ? itens[0].Length : 1;
            var b = new byte[itens.Count * comps * 4];
            for (int i = 0; i < itens.Count; i++)
                for (int c = 0; c < comps; c++) BitConverter.TryWriteBytes(b.AsSpan((i * comps + c) * 4), itens[i][c]);
            var a = new JsonObject { ["bufferView"] = View(b), ["componentType"] = 5126, ["count"] = itens.Count, ["type"] = tipo };
            if (minMax && itens.Count > 0)
            {
                a["min"] = new JsonArray([.. Enumerable.Range(0, comps).Select(c => (JsonNode)itens.Min(x => x[c]))]);
                a["max"] = new JsonArray([.. Enumerable.Range(0, comps).Select(c => (JsonNode)itens.Max(x => x[c]))]);
            }
            Acessores.Add(a);
            return Acessores.Count - 1;
        }

        public int Bytes4(IReadOnlyList<int[]> itens)
        {
            var b = new byte[itens.Count * 4];
            for (int i = 0; i < itens.Count; i++)
                for (int c = 0; c < 4; c++) b[i * 4 + c] = (byte)(c < itens[i].Length ? itens[i][c] : 0);
            Acessores.Add(new JsonObject { ["bufferView"] = View(b), ["componentType"] = 5121, ["count"] = itens.Count, ["type"] = "VEC4" });
            return Acessores.Count - 1;
        }
    }

    private static float[] M(Matrix4x4 m) =>
        [m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44];

    /// <summary>
    /// O .glb: os triângulos (3 cantos cada, já no espaço de ligação), o rig e a textura PNG (null = sem textura; os
    /// cantos com S,T vão para a parte com textura).
    /// </summary>
    public static byte[] Gravar(IReadOnlyList<IaGlbCanto> cantos, IaRigResultado rig, byte[]? texturaPng, string nome, IReadOnlyList<IaGlbMorph>? morphs = null,
        IaGlbPaleta? paleta = null)
    {
        if (paleta != null && (paleta.Indices.Length != paleta.Lado * paleta.Lado || paleta.Paletas.Count == 0 || paleta.Paletas.Any(x => x.Length != 256)))
            throw new IaException("A paleta por faixas precisa de um índice por texel e de paletas de 256 cores.");
        if (morphs != null && morphs.Any(m => m.Delta.Length != cantos.Count)) throw new IaException("Cada alvo de morph precisa de um deslocamento por canto.");
        if (cantos.Count == 0 || cantos.Count % 3 != 0) throw new IaException("O personagem precisa de triângulos inteiros (3 cantos cada).");
        if (rig.Ossos.Length > 255) throw new IaException("Ossos demais para o .glb (até 255).");
        using var bin = new Bin();
        var nos = new JsonArray();
        IaOsso[] ossos = rig.Ossos;
        for (int b = 0; b < ossos.Length; b++)
        {
            Quaternion r = IaRig.RotacaoLocalDeLiga(ossos, b);
            var no = new JsonObject
            {
                ["name"] = ossos[b].Nome,
                ["translation"] = new JsonArray(ossos[b].Local.X, ossos[b].Local.Y, ossos[b].Local.Z),
                ["rotation"] = new JsonArray(r.X, r.Y, r.Z, r.W),
            };
            int[] filhos = [.. Enumerable.Range(0, ossos.Length).Where(f => ossos[f].Pai == b)];
            if (filhos.Length > 0) no["children"] = new JsonArray([.. filhos.Select(f => (JsonNode)f)]);
            nos.Add(no);
        }
        int noMalha = nos.Count;
        nos.Add(new JsonObject { ["name"] = nome, ["mesh"] = 0, ["skin"] = 0 });
        int[] raizes = [.. Enumerable.Range(0, ossos.Length).Where(b => ossos[b].Pai < 0)];

        var inversas = new List<float[]>();
        foreach (IaOsso o in ossos)
        {
            if (!Matrix4x4.Invert(o.Liga, out Matrix4x4 inv)) throw new IaException($"A ligação do osso {o.Nome} não se inverte.");
            inversas.Add(M(inv));
        }
        int accInv = bin.Floats(inversas, "MAT4");

        var prims = new JsonArray();
        var materiais = new JsonArray();
        bool comTextura = texturaPng != null && cantos.Any(c => c.St != null);
        foreach (bool parteTex in new[] { true, false })
        {
            var tri = new List<IaGlbCanto>();
            var idx = new List<int>();
            for (int i = 0; i < cantos.Count; i += 3)
            {
                bool t = comTextura && cantos[i].St != null && cantos[i + 1].St != null && cantos[i + 2].St != null;
                if (t == parteTex)
                {
                    tri.AddRange([cantos[i], cantos[i + 1], cantos[i + 2]]);
                    idx.AddRange([i, i + 1, i + 2]);
                }
            }
            if (tri.Count == 0) continue;
            var at = new JsonObject
            {
                ["POSITION"] = bin.Floats([.. tri.Select(c => new[] { c.Pos.X, c.Pos.Y, c.Pos.Z })], "VEC3", minMax: true),
                ["COLOR_0"] = bin.Floats([.. tri.Select(c => new[] { c.Cor.X, c.Cor.Y, c.Cor.Z })], "VEC3"),
                ["JOINTS_0"] = bin.Bytes4([.. tri.Select(c => c.Ossos)]),
                ["WEIGHTS_0"] = bin.Floats([.. tri.Select(c => Enumerable.Range(0, 4).Select(k => k < c.Pesos.Length ? c.Pesos[k] : 0f).ToArray())], "VEC4"),
            };
            if (parteTex) at["TEXCOORD_0"] = bin.Floats([.. tri.Select(c => new[] { c.St!.Value.X, c.St.Value.Y })], "VEC2");
            var pbr = new JsonObject { ["baseColorFactor"] = new JsonArray(1, 1, 1, 1), ["metallicFactor"] = 0, ["roughnessFactor"] = 1 };
            if (parteTex) pbr["baseColorTexture"] = new JsonObject { ["index"] = 0 };
            materiais.Add(new JsonObject { ["name"] = parteTex ? "textura" : "cor", ["pbrMetallicRoughness"] = pbr });
            var prim = new JsonObject { ["attributes"] = at, ["material"] = materiais.Count - 1, ["mode"] = 4 };
            if (morphs is { Count: > 0 })
                prim["targets"] = new JsonArray([.. morphs.Select(m => (JsonNode)new JsonObject
                {
                    ["POSITION"] = bin.Floats([.. idx.Select(i => new[] { m.Delta[i].X, m.Delta[i].Y, m.Delta[i].Z })], "VEC3", minMax: true),
                })]);
            prims.Add(prim);
        }

        var anims = new JsonArray();
        int raiz = Array.FindIndex(ossos, o => o.Pai < 0);
        foreach (IaClipeRig c in rig.Clipes)
        {
            int q = c.Rot.Length;
            int tempo = bin.Floats([.. Enumerable.Range(0, q).Select(f => new[] { f / (float)Ps2.Ps2Personagem.Fps })], "SCALAR", minMax: true);
            var amostras = new JsonArray();
            var canais = new JsonArray();
            for (int b = 0; b < ossos.Length; b++)
            {
                int rot = bin.Floats([.. Enumerable.Range(0, q).Select(f => new[] { c.Rot[f][b].X, c.Rot[f][b].Y, c.Rot[f][b].Z, c.Rot[f][b].W })], "VEC4");
                amostras.Add(new JsonObject { ["input"] = tempo, ["output"] = rot, ["interpolation"] = "LINEAR" });
                canais.Add(new JsonObject { ["sampler"] = amostras.Count - 1, ["target"] = new JsonObject { ["node"] = b, ["path"] = "rotation" } });
            }
            int pos = bin.Floats([.. c.Raiz.Select(p => new[] { p.X, p.Y, p.Z })], "VEC3");
            amostras.Add(new JsonObject { ["input"] = tempo, ["output"] = pos, ["interpolation"] = "LINEAR" });
            canais.Add(new JsonObject { ["sampler"] = amostras.Count - 1, ["target"] = new JsonObject { ["node"] = raiz, ["path"] = "translation" } });
            anims.Add(new JsonObject { ["name"] = c.Nome, ["samplers"] = amostras, ["channels"] = canais, ["extras"] = new JsonObject { ["laco"] = c.Laco } });
        }

        var raizJson = new JsonObject
        {
            ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "Vektor Engine, Produção IA (personagem por IA)" },
            ["scene"] = 0,
            ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray([.. raizes.Select(r => (JsonNode)r), noMalha]) }),
            ["nodes"] = nos,
            ["meshes"] = new JsonArray(morphs is { Count: > 0 }
                ? new JsonObject { ["name"] = nome, ["primitives"] = prims, ["extras"] = new JsonObject { ["targetNames"] = new JsonArray([.. morphs.Select(m => (JsonNode)m.Nome)]) } }
                : new JsonObject { ["name"] = nome, ["primitives"] = prims }),
            ["materials"] = materiais,
            ["skins"] = new JsonArray(new JsonObject { ["joints"] = new JsonArray([.. Enumerable.Range(0, ossos.Length).Select(b => (JsonNode)b)]), ["inverseBindMatrices"] = accInv, ["skeleton"] = raiz }),
            ["animations"] = anims,
        };
        // a altura do personagem em metros (DT-126): a dos cantos na ligação, que o Studio já grava em metros (a altura pedida
        // na Produção IA, a do editor de personagem); o leitor do PS2 leva o ator para ela (o jogador fica em 1,70 m)
        var extrasRaiz = new JsonObject { ["altura"] = MathF.Round(cantos.Max(c => c.Pos.Y) - cantos.Min(c => c.Pos.Y), 3) };
        if (comTextura && paleta != null)
        {
            extrasRaiz["paleta_faixas"] = new JsonObject
            {
                ["lado"] = paleta.Lado,
                ["indices"] = bin.Imagem(paleta.Indices),
                ["paletas"] = new JsonArray([.. paleta.Paletas.Select(p => (JsonNode)new JsonArray([.. p.Select(c => (JsonNode)c)]))]),
                ["nomes"] = new JsonArray([.. paleta.Nomes.Select(n => (JsonNode)n)]),
            };
            if (paleta.Transparente >= 0) ((JsonObject)extrasRaiz["paleta_faixas"]!)["transparente"] = paleta.Transparente;
        }
        raizJson["extras"] = extrasRaiz;
        if (comTextura)
        {
            int img = bin.Imagem(texturaPng!);
            raizJson["images"] = new JsonArray(new JsonObject { ["bufferView"] = img, ["mimeType"] = "image/png" });
            raizJson["samplers"] = new JsonArray(new JsonObject { ["magFilter"] = 9728, ["minFilter"] = 9728, ["wrapS"] = 33071, ["wrapT"] = 33071 });
            raizJson["textures"] = new JsonArray(new JsonObject { ["source"] = 0, ["sampler"] = 0 });
        }
        raizJson["accessors"] = bin.Acessores;
        raizJson["bufferViews"] = bin.Views;
        while (bin.Dados.Length % 4 != 0) bin.Dados.WriteByte(0);
        raizJson["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = bin.Dados.Length });

        byte[] json = Encoding.UTF8.GetBytes(raizJson.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
        int jsonTam = (json.Length + 3) & ~3;
        byte[] dados = bin.Dados.ToArray();
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(0x46546C67u); // "glTF"
        w.Write(2u);
        w.Write((uint)(12 + 8 + jsonTam + 8 + dados.Length));
        w.Write((uint)jsonTam);
        w.Write(0x4E4F534Au); // "JSON"
        w.Write(json);
        for (int i = json.Length; i < jsonTam; i++) w.Write((byte)' ');
        w.Write((uint)dados.Length);
        w.Write(0x004E4942u); // "BIN"
        w.Write(dados);
        w.Flush();
        return ms.ToArray();
    }
}
