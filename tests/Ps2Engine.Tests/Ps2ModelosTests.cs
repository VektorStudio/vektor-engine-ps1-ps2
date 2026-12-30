using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Producao;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using SkiaSharp;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// A aba 🧱 Modelos 3D e a importação de modelos do PS2 (aval de 2026-10-16): antes, o Importar só aceitava .dff e
/// .glb, e todo .glb trocava o jogador. Agora .obj, .fbx, .gltf, .glb e .ply viram objeto com a textura; um modelo
/// com esqueleto pergunta (o jogador, um ator ou um objeto parado); e a aba abre o modelo escolhido na vista 3D.
/// </summary>
[Collection("Ps2")]
public sealed class Ps2ModelosTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ps2modelos_" + Guid.NewGuid().ToString("N")[..8]);
    private readonly Ps2Ferramentas _f = new(Raiz.Repo());

    public Ps2ModelosTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private string Glb => Path.Combine(_f.Modelos, "modelo3d", "teste", "personagem_teste.glb");

    /// <summary>Uma caixa .obj de 2 m com o .mtl e a textura ao lado (16x16, metade vermelha, metade azul).</summary>
    private string CaixaObj()
    {
        string pasta = Path.Combine(_dir, "fora");
        Directory.CreateDirectory(pasta);
        using (var bmp = new SKBitmap(16, 16))
        {
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++) bmp.SetPixel(x, y, x < 8 ? SKColors.Red : SKColors.Blue);
            using SKData d = bmp.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(pasta, "caixa.png"), d.ToArray());
        }
        File.WriteAllText(Path.Combine(pasta, "caixa.mtl"), "newmtl m\nmap_Kd caixa.png\n");
        File.WriteAllText(Path.Combine(pasta, "caixa.obj"), """
            mtllib caixa.mtl
            v -1 0 -1
            v 1 0 -1
            v 1 2 -1
            v -1 2 -1
            v -1 0 1
            v 1 0 1
            v 1 2 1
            v -1 2 1
            vt 0 0
            vt 1 0
            vt 1 1
            vt 0 1
            usemtl m
            f 1/1 2/2 3/3 4/4
            f 5/1 8/4 7/3 6/2
            f 1/1 5/2 6/3 2/4
            f 4/1 3/2 7/3 8/4
            f 1/1 4/2 8/3 5/4
            f 2/1 6/2 7/3 3/4
            """);
        return Path.Combine(pasta, "caixa.obj");
    }

    [Fact]
    public void ObjComTexturaViraObjetoDoJogo()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoObj");
        Ps2Importacao r = Ps2Importar.Modelo(p, CaixaObj(), alturaMetros: 2f);
        Assert.Equal(12, r.Triangulos);
        Assert.Equal(1, r.Texturas);
        Assert.Equal("caixa", Path.GetFileName(r.Pasta));
        Assert.True(File.Exists(Path.Combine(r.Pasta, "textura.png")));
        // a prévia do PS2 lê: a malha com UV em todos os triângulos, de pé no chão e com 2 m
        PreviaPs2 pv = Ps2Previa.De(p, "caixa");
        Assert.NotNull(pv.Malha);
        Assert.All(pv.Malha!.Triangles, t => Assert.NotNull(t.Uv));
        var (min, max) = pv.Malha.Bounds();
        Assert.Equal(2f, max.Y - min.Y, 3);
        Assert.Equal(0f, max.Y, 3); // Y para baixo no Studio: o chão é o maior Y
        Assert.NotNull(pv.Textura);
        Assert.Empty(pv.Problemas);
        Assert.False(Ps2Importar.TemEsqueleto(CaixaObj()));
    }

    [Fact]
    public void GlbComEsqueletoPerguntaEViraAtor()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoAtor");
        var vm = new Ps2ProjetoViewModel(p, _f);
        Assert.True(Ps2Importar.TemEsqueleto(Glb));
        // sem escolher: nada muda (nem o jogador, nem os atores, nem os objetos)
        Assert.StartsWith("❓", vm.Importar(Glb), StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(p, "assets", "personagem")) && Directory.EnumerateFiles(Path.Combine(p, "assets", "personagem"), "*.glb").Any());
        Assert.Empty(Ps2Atores.Ler(p));
        // como ator: assets/atores e o atores.json
        Assert.StartsWith("✔", vm.Importar(Glb, DestinoModelo.Ator), StringComparison.Ordinal);
        AtorDef a = Assert.Single(Ps2Atores.Ler(p));
        Assert.Equal(("personagem_teste", "assets/atores/personagem_teste.glb"), (a.Nome, a.Fonte));
        Assert.True(File.Exists(Path.Combine(p, "assets", "atores", "personagem_teste.glb")));
        Assert.StartsWith("✖", vm.Importar(Glb, DestinoModelo.Ator), StringComparison.Ordinal); // o mesmo nome de novo
        // como objeto parado: assets/ia, com o aviso do esqueleto
        string msg = vm.Importar(Glb, DestinoModelo.Objeto);
        Assert.StartsWith("✔", msg, StringComparison.Ordinal);
        Assert.Contains("esqueleto", msg, StringComparison.Ordinal);
        Assert.Contains("personagem_teste", vm.Objetos);
        // o jogador e os atores só de .glb
        Assert.StartsWith("✖", vm.Importar(CaixaObj(), DestinoModelo.Jogador), StringComparison.Ordinal);
        Assert.StartsWith("✖", vm.Importar(Path.Combine(p, "ps2projeto.json")), StringComparison.Ordinal);
    }

    /// <summary>
    /// DT-118: o .gltf (o JSON com o .bin e a imagem ao lado, como o Blender grava no "glTF Separado") entra como o
    /// jogador e como ator, juntado num .glb; o personagem lido é o mesmo do .glb original.
    /// </summary>
    [Fact]
    public void GltfComBinAoLadoViraOJogadorEOAtorComoOGlb()
    {
        // o GLB de teste separado em heroi.gltf + heroi.bin + pele.png
        byte[] d = File.ReadAllBytes(Glb);
        int jt = BitConverter.ToInt32(d, 12);
        var j = System.Text.Json.Nodes.JsonNode.Parse(System.Text.Encoding.UTF8.GetString(d, 20, jt))!.AsObject();
        int bo = 20 + jt;
        byte[] bin = d.AsSpan(bo + 8, BitConverter.ToInt32(d, bo)).ToArray();
        string fora = Path.Combine(_dir, "gltf_separado");
        Directory.CreateDirectory(fora);
        File.WriteAllBytes(Path.Combine(fora, "heroi.bin"), bin);
        j["buffers"]![0]!["uri"] = "heroi.bin";
        var img = j["images"]![0]!.AsObject();
        var bv = j["bufferViews"]![img["bufferView"]!.GetValue<int>()]!;
        int ini = bv["byteOffset"]?.GetValue<int>() ?? 0;
        File.WriteAllBytes(Path.Combine(fora, "pele.png"), bin.AsSpan(ini, bv["byteLength"]!.GetValue<int>()).ToArray());
        img.Remove("bufferView");
        img.Remove("mimeType");
        img["uri"] = "pele.png";
        string gltf = Path.Combine(fora, "heroi.gltf");
        File.WriteAllText(gltf, j.ToJsonString());
        Assert.True(Ps2Importar.TemEsqueleto(gltf));

        string p = Ps2Projeto.Criar(_f, _dir, "JogoGltf");
        var vm = new Ps2ProjetoViewModel(p, _f);
        Assert.StartsWith("❓", vm.Importar(gltf), StringComparison.Ordinal);
        Assert.StartsWith("✔", vm.Importar(gltf, DestinoModelo.Jogador), StringComparison.Ordinal);
        Assert.StartsWith("✔", vm.Importar(gltf, DestinoModelo.Ator), StringComparison.Ordinal);
        Assert.Equal("assets/atores/heroi.glb", Assert.Single(Ps2Atores.Ler(p)).Fonte);

        var prob = new List<string>();
        Ps2PersonagemDados orig = Ps2Personagem.Ler(Glb, prob)!;
        foreach (string glb in new[] { Path.Combine(p, "assets", "personagem", "personagem.glb"), Path.Combine(p, "assets", "atores", "heroi.glb") })
        {
            Ps2PersonagemDados novo = Ps2Personagem.Ler(glb, prob)!;
            Assert.NotNull(novo);
            Assert.Equal(orig.Pos, novo.Pos);
            Assert.Equal(orig.NOssos, novo.NOssos);
            Assert.Equal(orig.Clipes.Count, novo.Clipes.Count);
            Assert.NotNull(novo.Textura); // a imagem de fora foi junto, dentro do .glb
            Assert.Equal(orig.Textura!.Indices, novo.Textura!.Indices);
        }
        Assert.Empty(prob);

        // sem o .bin ao lado: o erro diz o que falta e nada muda
        File.Delete(Path.Combine(fora, "heroi.bin"));
        string msg = vm.Importar(gltf, DestinoModelo.Jogador);
        Assert.StartsWith("✖", msg, StringComparison.Ordinal);
        Assert.Contains("heroi.bin", msg, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(p, "assets", "personagem", "personagem.glb")));
    }

    private string Fbx => Path.Combine(_f.Modelos, "modelo3d", "teste", "personagem_teste.fbx");

    /// <summary>
    /// DT-118: o personagem de teste exportado pelo Blender 5.0.1 em FBX binário (tools/ps2_personagem/exporta_fbx.py)
    /// passa pelo leitor próprio (Ps2Fbx) e dá o mesmo personagem do .glb original: os ossos (nome e pai), os pesos, o S,T,
    /// a textura e, em todos os quadros dos 3 clipes, cada vértice no espaço do jogo a menos de 1 mm. A rotação do "andar"
    /// é comparada com o .glb na interpolação que o Blender usa ao importá-lo (ele junta os quatérnios componente a
    /// componente e normaliza; o glTF pede slerp): as chaves que o Blender grava no FBX são essas (6,913 graus no 1º quadro
    /// de 24, contra 7,5 do slerp), e com o slerp a diferença chega a 10 mm. Depois entra como o jogador e como ator.
    /// </summary>
    [Fact]
    public void FbxDoBlenderDaOMesmoPersonagemDoGlbEViraOJogadorEOAtor()
    {
        Assert.True(Ps2Importar.TemEsqueleto(Fbx));
        var avisos = new List<string>();
        string convertido = Path.Combine(_dir, "do_fbx.glb");
        File.WriteAllBytes(convertido, Ps2Fbx.ParaGlb(Fbx, avisos));
        Assert.Empty(avisos);
        var prob = new List<string>();
        Ps2PersonagemDados orig = Ps2Personagem.Ler(GlbComAndarComoOBlender(), prob)!, novo = Ps2Personagem.Ler(convertido, prob)!;
        Assert.Empty(prob);

        // o esqueleto
        Assert.Equal(orig.NOssos, novo.NOssos);
        Assert.Equal(orig.NomesOssos, novo.NomesOssos);
        Assert.Equal(orig.Esqueleto!.Pais, novo.Esqueleto!.Pais);
        // os vértices: os mesmos, na mesma ordem, com os mesmos ossos e pesos (em 255 avos) e o mesmo S,T
        Assert.Equal(orig.Pos.Count, novo.Pos.Count);
        for (int v = 0; v < orig.Pos.Count; v++)
        {
            Assert.Equal(orig.Ossos[v], novo.Ossos[v]);
            for (int k = 0; k < 4; k++) Assert.InRange(novo.Pesos[v][k] - orig.Pesos[v][k], -1, 1);
            Assert.True(System.Numerics.Vector2.Distance(orig.St![v], novo.St![v]) < 1e-4f, $"S,T do vértice {v}: {orig.St[v]} x {novo.St[v]}");
        }
        Assert.NotNull(novo.Textura);
        Assert.Equal(orig.Textura!.Indices, novo.Textura!.Indices);
        // os clipes pelo nome, com os mesmos quadros, e a pose de cada quadro
        Assert.Equal(orig.Clipes.Select(c => c.Nome).Order(StringComparer.Ordinal), novo.Clipes.Select(c => c.Nome).Order(StringComparer.Ordinal));
        float pior = 0;
        for (int ci = 0; ci < orig.Clipes.Count; ci++)
        {
            int cj = novo.Clipes.FindIndex(c => c.Nome == orig.Clipes[ci].Nome);
            Assert.Equal(orig.Clipes[ci].Laco, novo.Clipes[cj].Laco);
            Assert.Equal(orig.Clipes[ci].Quadros.Count, novo.Clipes[cj].Quadros.Count);
            for (int f = 0; f < orig.Clipes[ci].Quadros.Count; f++)
                for (int v = 0; v < orig.Pos.Count; v++)
                    pior = Math.Max(pior, System.Numerics.Vector3.Distance(Ps2Personagem.PosicaoNoJogo(orig, ci, f, v), Ps2Personagem.PosicaoNoJogo(novo, cj, f, v)));
        }
        Assert.True(pior < 0.001f, $"o vértice mais longe ficou a {pior * 1000:0.000} mm do .glb");
        // o "andar" mexe de verdade (o braço gira 90 graus no meio do clipe)
        int andar = Ps2Personagem.Escolher(novo.Clipes.Select(c => c.Nome).ToList(), "andar");
        Assert.True(Enumerable.Range(0, novo.Pos.Count).Max(v => System.Numerics.Vector3.Distance(
            Ps2Personagem.PosicaoNoJogo(novo, andar, 15, v), Ps2Personagem.PosicaoNoJogo(novo, andar, 0, v))) > 0.3f);

        // pela tela: pergunta, depois o jogador e o ator
        string p = Ps2Projeto.Criar(_f, _dir, "JogoFbx");
        var vm = new Ps2ProjetoViewModel(p, _f);
        Assert.StartsWith("❓", vm.Importar(Fbx), StringComparison.Ordinal);
        Assert.StartsWith("✔", vm.Importar(Fbx, DestinoModelo.Jogador), StringComparison.Ordinal);
        Assert.StartsWith("✔", vm.Importar(Fbx, DestinoModelo.Ator), StringComparison.Ordinal);
        Assert.Equal("assets/atores/personagem_teste.glb", Assert.Single(Ps2Atores.Ler(p)).Fonte);
        foreach (string glb in new[] { Path.Combine(p, "assets", "personagem", "personagem.glb"), Path.Combine(p, "assets", "atores", "personagem_teste.glb") })
        {
            Ps2PersonagemDados d = Ps2Personagem.Ler(glb, prob)!;
            Assert.Equal(orig.Pos.Count, d.Pos.Count);
            Assert.Equal(orig.Clipes.Count, d.Clipes.Count);
        }
        Assert.Empty(prob);
        // o projeto gera o personagem_ia.c com ele (o caminho do build)
        Assert.Equal(orig.Pos.Count, Ps2Personagem.Gerar(p, prob));
        Assert.Empty(prob);
    }

    /// <summary>
    /// DT-118: a pré-rotação, a pós-rotação e a ordem de rotação (que o Mixamo grava e o Blender não). O FBX do Blender
    /// com essas propriedades no osso "braco" e 25 graus em X no "andar" (tools/ps2_personagem/fbx_prerotacao.py) foi
    /// lido pelo importador FBX do Blender 5.0.1 e exportado como .glb: o leitor próprio dá a mesma pose em todos os
    /// quadros dos 3 clipes, a menos de 1 mm (os vértices casados pela posição e pelo S,T no 1º quadro do "parado").
    /// </summary>
    [Fact]
    public void FbxComPreRotacaoEOrdemDeRotacaoDaOMesmoQueOImportadorDoBlender()
    {
        string pasta = Path.Combine(_f.Modelos, "modelo3d", "teste");
        var avisos = new List<string>();
        string convertido = Path.Combine(_dir, "prerotacao.glb");
        File.WriteAllBytes(convertido, Ps2Fbx.ParaGlb(Path.Combine(pasta, "personagem_prerotacao.fbx"), avisos));
        Assert.Empty(avisos);
        var prob = new List<string>();
        Ps2PersonagemDados blender = Ps2Personagem.Ler(Path.Combine(pasta, "personagem_prerotacao_blender.glb"), prob)!, novo = Ps2Personagem.Ler(convertido, prob)!;
        Assert.Empty(prob);
        Assert.Equal(blender.NomesOssos, novo.NomesOssos);
        Assert.Equal(blender.Pos.Count, novo.Pos.Count);
        // o vértice do Blender que corresponde a cada um daqui (a mesma posição e o mesmo S,T na pose de referência)
        int parado = Ps2Personagem.Escolher(novo.Clipes.Select(c => c.Nome).ToList(), "parado");
        int paradoB = Ps2Personagem.Escolher(blender.Clipes.Select(c => c.Nome).ToList(), "parado");
        int[] par = [.. Enumerable.Range(0, novo.Pos.Count).Select(v => Enumerable.Range(0, blender.Pos.Count).MinBy(b =>
            System.Numerics.Vector3.Distance(Ps2Personagem.PosicaoNoJogo(novo, parado, 0, v), Ps2Personagem.PosicaoNoJogo(blender, paradoB, 0, b))
            + System.Numerics.Vector2.Distance(novo.St![v], blender.St![b])))];
        float pior = 0;
        foreach (string papel in new[] { "parado", "andar", "pular" })
        {
            int ci = Ps2Personagem.Escolher(novo.Clipes.Select(c => c.Nome).ToList(), papel);
            int cb = Ps2Personagem.Escolher(blender.Clipes.Select(c => c.Nome).ToList(), papel);
            Assert.Equal(blender.Clipes[cb].Quadros.Count, novo.Clipes[ci].Quadros.Count);
            for (int f = 0; f < novo.Clipes[ci].Quadros.Count; f++)
                for (int v = 0; v < novo.Pos.Count; v++)
                    pior = Math.Max(pior, System.Numerics.Vector3.Distance(Ps2Personagem.PosicaoNoJogo(novo, ci, f, v), Ps2Personagem.PosicaoNoJogo(blender, cb, f, par[v])));
        }
        Assert.True(pior < 0.001f, $"o vértice mais longe ficou a {pior * 1000:0.000} mm do Blender");
        // e a pré-rotação mudou mesmo a pose (o mesmo quadro do .fbx sem ela fica longe)
        Ps2PersonagemDados semPre = Ps2Personagem.Ler(Glb, prob)!;
        int a1 = Ps2Personagem.Escolher(novo.Clipes.Select(c => c.Nome).ToList(), "andar"), a0 = Ps2Personagem.Escolher(semPre.Clipes.Select(c => c.Nome).ToList(), "andar");
        Assert.True(Enumerable.Range(0, novo.Pos.Count).Max(v => System.Numerics.Vector3.Distance(
            Ps2Personagem.PosicaoNoJogo(novo, a1, 15, v), Ps2Personagem.PosicaoNoJogo(semPre, a0, 15, v))) > 0.1f);
    }

    /// <summary>
    /// O personagem de teste com o "andar" como o Blender o lê: a rotação de cada quadro (30 por segundo) é a soma linear
    /// dos quatérnios das chaves, normalizada, em vez do slerp do glTF. O resto do .glb fica igual.
    /// </summary>
    private string GlbComAndarComoOBlender()
    {
        byte[] d = File.ReadAllBytes(Glb);
        int jt = BitConverter.ToInt32(d, 12);
        var j = System.Text.Json.Nodes.JsonNode.Parse(System.Text.Encoding.UTF8.GetString(d, 20, jt))!.AsObject();
        var bin = new List<byte>(d.AsSpan(20 + jt + 8, BitConverter.ToInt32(d, 20 + jt)).ToArray());
        var acessores = j["accessors"]!.AsArray();
        var vistas = j["bufferViews"]!.AsArray();
        float[] Floats(int a)
        {
            var ac = acessores[a]!;
            var bv = vistas[ac["bufferView"]!.GetValue<int>()]!;
            int ini = bv["byteOffset"]?.GetValue<int>() ?? 0, n = ac["count"]!.GetValue<int>() * (ac["type"]!.GetValue<string>() == "VEC4" ? 4 : 1);
            return [.. Enumerable.Range(0, n).Select(k => BitConverter.ToSingle(bin.ToArray(), ini + 4 * k))];
        }
        int Novo(float[] v, string tipo)
        {
            vistas.Add(new System.Text.Json.Nodes.JsonObject { ["buffer"] = 0, ["byteOffset"] = bin.Count, ["byteLength"] = v.Length * 4 });
            bin.AddRange(v.SelectMany(BitConverter.GetBytes));
            acessores.Add(new System.Text.Json.Nodes.JsonObject
            {
                ["bufferView"] = vistas.Count - 1, ["componentType"] = 5126, ["count"] = tipo == "VEC4" ? v.Length / 4 : v.Length, ["type"] = tipo,
            });
            return acessores.Count - 1;
        }
        var andar = j["animations"]!.AsArray().First(a => a!["name"]!.GetValue<string>() == "andar")!["samplers"]![0]!;
        float[] t = Floats(andar["input"]!.GetValue<int>()), q = Floats(andar["output"]!.GetValue<int>());
        int quadros = (int)Math.Round(t[^1] * Ps2Personagem.Fps) + 1;
        var tempos = new float[quadros];
        var quat = new float[quadros * 4];
        for (int f = 0; f < quadros; f++)
        {
            float tf = (float)f / Ps2Personagem.Fps;
            int i = Math.Min(Array.FindLastIndex(t, x => x <= tf), t.Length - 2);
            float u = (tf - t[i]) / (t[i + 1] - t[i]);
            var r = System.Numerics.Quaternion.Normalize(new System.Numerics.Quaternion(
                q[4 * i] + (q[4 * i + 4] - q[4 * i]) * u, q[4 * i + 1] + (q[4 * i + 5] - q[4 * i + 1]) * u,
                q[4 * i + 2] + (q[4 * i + 6] - q[4 * i + 2]) * u, q[4 * i + 3] + (q[4 * i + 7] - q[4 * i + 3]) * u));
            tempos[f] = tf;
            (quat[4 * f], quat[4 * f + 1], quat[4 * f + 2], quat[4 * f + 3]) = (r.X, r.Y, r.Z, r.W);
        }
        andar["input"] = Novo(tempos, "SCALAR");
        andar["output"] = Novo(quat, "VEC4");
        j["buffers"]![0]!["byteLength"] = bin.Count;
        byte[] json = System.Text.Encoding.UTF8.GetBytes(j.ToJsonString());
        int jtam = (json.Length + 3) & ~3;
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write(0x46546C67u);
            w.Write(2u);
            w.Write((uint)(12 + 8 + jtam + 8 + bin.Count));
            w.Write((uint)jtam);
            w.Write(0x4E4F534Au);
            w.Write(json);
            for (int k = json.Length; k < jtam; k++) w.Write((byte)0x20);
            w.Write((uint)bin.Count);
            w.Write(0x004E4942u);
            w.Write(bin.ToArray());
        }
        string f2 = Path.Combine(_dir, "referencia_blender.glb");
        File.WriteAllBytes(f2, ms.ToArray());
        return f2;
    }

    /// <summary>
    /// DT-118: um FBX cortado no meio não tem esqueleto nem serve de jogador (a mensagem é de erro e nada muda no projeto),
    /// e um modelo sem esqueleto não vira ator.
    /// </summary>
    [Fact]
    public void FbxQuebradoOuModeloSemEsqueletoNaoViraOJogadorNemAtor()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoFbxRuim");
        var vm = new Ps2ProjetoViewModel(p, _f);
        string quebrado = Path.Combine(_dir, "quebrado.fbx");
        File.WriteAllBytes(quebrado, File.ReadAllBytes(Fbx).AsSpan(0, 2000).ToArray());
        Assert.False(Ps2Importar.TemEsqueleto(quebrado));
        Assert.StartsWith("✖", vm.Importar(quebrado, DestinoModelo.Jogador), StringComparison.Ordinal);
        Assert.StartsWith("✖", vm.Importar(CaixaObj(), DestinoModelo.Ator), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(p, "assets", "personagem", "personagem.glb")));
        Assert.Empty(Ps2Atores.Ler(p));
    }

    [AvaloniaFact]
    public async Task AbaModelosAbreOModeloNaVistaEImportaPelaPergunta()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoAba");
        var w = new Ps2Window(p, _f) { Width = 1280, Height = 800 };
        w.Show();
        // as 6 abas na ordem do trabalho
        var topo = w.FindControl<TabControl>("Abas")!;
        // (07/11: o porte das telas do PS1 pôs as Fontes, os Controles e o Diretor entre as abas de etapa)
        Assert.Equal(["⚙ Projeto", "🔤 Fontes", "🎮 Controles", "🧱 Modelos 3D", "🗺 Mundo", "🎬 Diretor", "🔊 Som", "📜 Lógica (Lua)", "▶ Testar e lançar"],
            topo.Items.OfType<TabItem>().Select(t => (string)t.Header!).ToList());
        topo.SelectedItem = w.FindControl<TabItem>("AbaModelos");
        var painel = w.FindControl<Ps2ModelosPanel>("ModelosPanel")!;
        // importar o .obj pela aba: o objeto novo já fica aberto na vista 3D, com a textura
        string msg = await painel.ImportarAsync(CaixaObj());
        Assert.StartsWith("✔", msg, StringComparison.Ordinal);
        Assert.Equal("caixa", painel.Aberto);
        var vista = painel.FindControl<Ps1Engine.Studio.Viewport3DControl>("ModeloVista")!;
        Assert.Single(vista.Scene.Objects);
        Assert.NotNull(vista.Scene.Objects[0].Texture);
        Assert.True(vista.EixosPs2);
        Assert.Contains("12", painel.FindControl<TextBlock>("ModeloInfoText")!.Text, StringComparison.Ordinal);
        // o .glb com esqueleto passa pela pergunta: cancelar não muda nada; escolher o jogador troca o personagem
        painel.PerguntarDestino = _ => Task.FromResult<DestinoModelo?>(null);
        Assert.Contains("cancelada", await painel.ImportarAsync(Glb), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(p, "assets", "personagem", "personagem.glb")));
        painel.PerguntarDestino = _ => Task.FromResult<DestinoModelo?>(DestinoModelo.Jogador);
        Assert.StartsWith("✔", await painel.ImportarAsync(Glb), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(p, "assets", "personagem", "personagem.glb")));
        // tirar do jogo e trazer de volta pela aba
        painel.Escolher("caixa");
        painel.TrocarFora();
        Assert.True(painel.Previa!.ForaDoJogo);
        Assert.Contains(Ps2ProjetoViewModel.PrefixoFora + "caixa", w.Vm!.Objetos);
        painel.TrocarFora();
        Assert.False(painel.Previa!.ForaDoJogo);
        w.CaptureRenderedFrame()?.Save(Path.Combine(Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath(), "ps2_modelos.png"));
        w.Close();
    }

    [AvaloniaFact]
    public void ManuaisDoTopoAbremASubAba()
    {
        string p = Ps2Projeto.Criar(_f, _dir, "JogoManuaisTopo");
        var w = new Ps2Window(p, _f);
        w.Show();
        w.FindControl<Button>("ManuaisTopoBotao")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Same(w.FindControl<TabItem>("AbaTestar"), w.FindControl<TabControl>("Abas")!.SelectedItem);
        Assert.Same(w.FindControl<TabItem>("AbaManuais"), w.FindControl<TabControl>("AbasTestar")!.SelectedItem);
        w.Close();
    }
}
