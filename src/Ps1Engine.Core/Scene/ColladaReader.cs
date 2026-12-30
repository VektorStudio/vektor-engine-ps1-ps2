using System.Globalization;
using System.Numerics;
using System.Xml.Linq;

namespace Ps1Engine.Core.Scene;

/// <summary>
/// 10/11/2026 (o bloco J, a pasta de pacotes do usuário): o Collada (.dae, 1.4 e 1.5) lido sem programa de fora. O Blender
/// 5.0 tirou o importador de Collada, e boa parte dos pacotes de PS1 vem nele.
/// <list type="bullet">
/// <item>as geometrias (<c>triangles</c>, <c>polylist</c> e <c>polygons</c>; o polígono vira leque de triângulos), com a
/// posição pelo <c>VERTEX</c>, a UV pelo 1º <c>TEXCOORD</c>;</item>
/// <item>a cena (<c>visual_scene</c>): cada nó com a <c>matrix</c> ou os <c>translate</c>, <c>rotate</c> e <c>scale</c> na
/// ordem do arquivo, os filhos e os <c>instance_node</c>; uma geometria usada por vários nós sai uma vez por nó;</item>
/// <item>o material: o <c>bind_material</c> liga o símbolo do triângulo ao material, o material ao efeito, e o difuso do
/// efeito à imagem (pelo <c>sampler2D</c> e o <c>surface</c>, ou direto) ou à cor;</item>
/// <item>a unidade (<c>unit meter</c>) e o eixo (<c>up_axis</c>): sai em metros, Y para cima (o <see cref="ModelLoader"/>
/// leva para o PS1).</item>
/// </list>
/// Uma malha por nó e por imagem (como o <see cref="ObjSceneReader"/> faz por objeto e imagem).
/// </summary>
public static class ColladaReader
{
    private sealed record Material(string? Imagem, Vector4 Cor);

    public static LoadedModel Read(string path)
    {
        XDocument doc = XDocument.Load(path);
        XElement root = doc.Root ?? throw new InvalidDataException("O .dae está vazio.");
        XNamespace ns = root.Name.Namespace;
        string pasta = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
        var model = new LoadedModel { SourcePath = path, Format = "Collada" };

        // a unidade e o eixo
        XElement? asset = root.Element(ns + "asset");
        float metros = 1f;
        if (asset?.Element(ns + "unit")?.Attribute("meter")?.Value is { } um && float.TryParse(um, NumberStyles.Float, CultureInfo.InvariantCulture, out float u) && u > 0)
            metros = u;
        string eixo = asset?.Element(ns + "up_axis")?.Value.Trim().ToUpperInvariant() ?? "Y_UP";

        // as imagens: id -> caminho
        var imagens = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (XElement im in root.Descendants(ns + "image"))
        {
            string? id = im.Attribute("id")?.Value;
            XElement? ini = im.Element(ns + "init_from");
            string? arq = ini?.Element(ns + "ref")?.Value ?? ini?.Value;
            if (id != null && !string.IsNullOrWhiteSpace(arq)) imagens[id] = arq.Trim();
        }

        // os efeitos: id -> material (a imagem do difuso ou a cor)
        var efeitos = new Dictionary<string, Material>(StringComparer.Ordinal);
        foreach (XElement ef in root.Descendants(ns + "effect"))
        {
            string? id = ef.Attribute("id")?.Value;
            if (id == null) continue;
            var parametros = ef.Descendants(ns + "newparam").Where(p => p.Attribute("sid") != null)
                .GroupBy(p => p.Attribute("sid")!.Value).ToDictionary(g => g.Key, g => g.First());
            XElement? difuso = ef.Descendants(ns + "diffuse").FirstOrDefault();
            string? imagem = null;
            if (difuso?.Element(ns + "texture")?.Attribute("texture")?.Value is { } tex)
            {
                string chave = tex;
                // sampler2D -> source (o surface) -> init_from (a imagem); no 1.5 o sampler aponta a imagem direto
                for (int i = 0; i < 3 && parametros.TryGetValue(chave, out XElement? p); i++)
                {
                    XElement? s2d = p.Element(ns + "sampler2D");
                    XElement? surf = p.Element(ns + "surface");
                    if (s2d?.Element(ns + "source")?.Value is { } src) chave = src.Trim();
                    else if (s2d?.Element(ns + "instance_image")?.Attribute("url")?.Value is { } url) { chave = url.TrimStart('#'); break; }
                    else if (surf?.Element(ns + "init_from")?.Value is { } ini) { chave = ini.Trim(); break; }
                    else break;
                }
                if (imagens.ContainsKey(chave)) imagem = chave;
            }
            Vector4 cor = Vector4.One;
            if (difuso?.Element(ns + "color")?.Value is { } c)
            {
                float[] v = Numeros(c);
                if (v.Length >= 3) cor = new Vector4(v[0], v[1], v[2], v.Length > 3 ? v[3] : 1f);
            }
            efeitos[id] = new Material(imagem, cor);
        }

        // os materiais: id -> efeito
        var materiais = new Dictionary<string, Material>(StringComparer.Ordinal);
        foreach (XElement mat in root.Descendants(ns + "material"))
        {
            string? id = mat.Attribute("id")?.Value;
            string? url = mat.Element(ns + "instance_effect")?.Attribute("url")?.Value?.TrimStart('#');
            if (id != null && url != null && efeitos.TryGetValue(url, out Material? m)) materiais[id] = m;
        }

        var geometrias = root.Descendants(ns + "geometry").Where(g => g.Attribute("id") != null)
            .GroupBy(g => g.Attribute("id")!.Value).ToDictionary(g => g.Key, g => g.First());
        var nosSoltos = root.Element(ns + "library_nodes")?.Elements(ns + "node").Where(n => n.Attribute("id") != null)
            .GroupBy(n => n.Attribute("id")!.Value).ToDictionary(g => g.Key, g => g.First()) ?? [];
        var imagemLida = new Dictionary<string, ImportedImage?>(StringComparer.Ordinal);

        // a cena: a visual_scene da instance_visual_scene (ou a 1ª)
        string? cenaUrl = root.Element(ns + "scene")?.Element(ns + "instance_visual_scene")?.Attribute("url")?.Value?.TrimStart('#');
        XElement? cena = root.Descendants(ns + "visual_scene").FirstOrDefault(v => cenaUrl == null || v.Attribute("id")?.Value == cenaUrl)
                         ?? root.Descendants(ns + "visual_scene").FirstOrDefault();
        Matrix4x4 baseM = Matrix4x4.CreateScale(metros);
        if (eixo == "Z_UP") baseM *= new Matrix4x4(1, 0, 0, 0, 0, 0, -1, 0, 0, 1, 0, 0, 0, 0, 0, 1); // (x, y, z) -> (x, z, -y)
        else if (eixo == "X_UP") baseM *= new Matrix4x4(0, 1, 0, 0, -1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);

        void Visitar(XElement no, Matrix4x4 pai, int profundidade)
        {
            if (profundidade > 64) return;
            Matrix4x4 local = Transformacao(no, ns);
            Matrix4x4 mundo = local * pai;
            foreach (XElement ig in no.Elements(ns + "instance_geometry"))
            {
                string? gid = ig.Attribute("url")?.Value?.TrimStart('#');
                if (gid == null || !geometrias.TryGetValue(gid, out XElement? g)) continue;
                var simbolos = new Dictionary<string, Material>(StringComparer.Ordinal);
                foreach (XElement im in ig.Descendants(ns + "instance_material"))
                {
                    string? sym = im.Attribute("symbol")?.Value;
                    string? alvo = im.Attribute("target")?.Value?.TrimStart('#');
                    if (sym != null && alvo != null && materiais.TryGetValue(alvo, out Material? m)) simbolos[sym] = m;
                }
                string nome = no.Attribute("name")?.Value ?? no.Attribute("id")?.Value ?? gid;
                LerGeometria(g, ns, nome, mundo, simbolos, materiais, imagens, imagemLida, pasta, model);
            }
            foreach (XElement inode in no.Elements(ns + "instance_node"))
            {
                string? nid = inode.Attribute("url")?.Value?.TrimStart('#');
                if (nid != null && nosSoltos.TryGetValue(nid, out XElement? n)) Visitar(n, mundo, profundidade + 1);
            }
            foreach (XElement filho in no.Elements(ns + "node")) Visitar(filho, mundo, profundidade + 1);
        }

        if (cena != null)
        {
            foreach (XElement no in cena.Elements(ns + "node")) Visitar(no, baseM, 0);
        }
        else
        {
            // sem cena: as geometrias como estão
            foreach (XElement g in geometrias.Values)
                LerGeometria(g, ns, g.Attribute("name")?.Value ?? g.Attribute("id")!.Value, baseM, [], materiais, imagens, imagemLida, pasta, model);
        }
        return model;
    }

    /// <summary>A matriz local do nó (vetor-linha, como o System.Numerics): os elementos na ordem do arquivo.</summary>
    private static Matrix4x4 Transformacao(XElement no, XNamespace ns)
    {
        Matrix4x4 m = Matrix4x4.Identity;
        foreach (XElement e in no.Elements())
        {
            float[] v = e.Name.LocalName is "matrix" or "translate" or "rotate" or "scale" ? Numeros(e.Value) : [];
            Matrix4x4 t;
            switch (e.Name.LocalName)
            {
                case "matrix" when v.Length >= 16:
                    // o Collada é por colunas (p' = M p, as linhas do arquivo): no vetor-linha, a transposta
                    t = new Matrix4x4(v[0], v[4], v[8], v[12], v[1], v[5], v[9], v[13], v[2], v[6], v[10], v[14], v[3], v[7], v[11], v[15]);
                    break;
                case "translate" when v.Length >= 3:
                    t = Matrix4x4.CreateTranslation(v[0], v[1], v[2]);
                    break;
                case "rotate" when v.Length >= 4:
                    var eixo = new Vector3(v[0], v[1], v[2]);
                    if (eixo.LengthSquared() < 1e-12f) continue;
                    t = Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(eixo), v[3] * MathF.PI / 180f);
                    break;
                case "scale" when v.Length >= 3:
                    t = Matrix4x4.CreateScale(v[0], v[1], v[2]);
                    break;
                default:
                    continue;
            }
            // no Collada a transformação mais à direita (a última) age primeiro: M = T1 · T2 · ...; no vetor-linha, ... · T2 · T1
            m = t * m;
        }
        return m;
    }

    private static float[] Numeros(string s) =>
        s.Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries)
         .Select(x => float.Parse(x, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();

    private static int[] Inteiros(string s) =>
        s.Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries)
         .Select(x => int.Parse(x, NumberStyles.Integer, CultureInfo.InvariantCulture)).ToArray();

    private sealed record Fonte(float[] Dados, int Passo);

    private static void LerGeometria(XElement g, XNamespace ns, string nome, Matrix4x4 mundo, Dictionary<string, Material> simbolos,
                                     Dictionary<string, Material> materiais, Dictionary<string, string> imagens,
                                     Dictionary<string, ImportedImage?> imagemLida, string pasta, LoadedModel model)
    {
        XElement? mesh = g.Element(ns + "mesh");
        if (mesh == null) return; // spline, convex_mesh: fora
        var fontes = new Dictionary<string, Fonte>(StringComparer.Ordinal);
        foreach (XElement s in mesh.Elements(ns + "source"))
        {
            string? id = s.Attribute("id")?.Value;
            XElement? fa = s.Element(ns + "float_array");
            if (id == null || fa == null) continue;
            int passo = int.TryParse(s.Descendants(ns + "accessor").FirstOrDefault()?.Attribute("stride")?.Value, out int st) && st > 0 ? st : 3;
            fontes[id] = new Fonte(Numeros(fa.Value), passo);
        }
        // VERTEX -> a fonte da posição
        var vertices = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (XElement v in mesh.Elements(ns + "vertices"))
        {
            string? id = v.Attribute("id")?.Value;
            string? pos = v.Elements(ns + "input").FirstOrDefault(i => i.Attribute("semantic")?.Value == "POSITION")?.Attribute("source")?.Value?.TrimStart('#');
            if (id != null && pos != null) vertices[id] = pos;
        }
        var porImagem = new Dictionary<string, SceneMesh>(StringComparer.Ordinal);
        foreach (XElement prim in mesh.Elements())
        {
            string tipo = prim.Name.LocalName;
            if (tipo is not ("triangles" or "polylist" or "polygons")) continue;
            var entradas = prim.Elements(ns + "input").ToList();
            int nOff = entradas.Count == 0 ? 1 : entradas.Max(i => int.TryParse(i.Attribute("offset")?.Value, out int o) ? o : 0) + 1;
            Fonte? fPos = null, fUv = null;
            int oPos = 0, oUv = -1;
            foreach (XElement i in entradas)
            {
                string sem = i.Attribute("semantic")?.Value ?? "";
                string src = i.Attribute("source")?.Value?.TrimStart('#') ?? "";
                int off = int.TryParse(i.Attribute("offset")?.Value, out int o) ? o : 0;
                if (sem == "VERTEX" && vertices.TryGetValue(src, out string? ps) && fontes.TryGetValue(ps, out Fonte? fp)) { fPos = fp; oPos = off; }
                else if (sem == "TEXCOORD" && fUv == null && fontes.TryGetValue(src, out Fonte? fu)) { fUv = fu; oUv = off; }
            }
            if (fPos == null) continue;
            // os polígonos: a lista de índices de cada um
            var poligonos = new List<int[]>();
            if (tipo == "triangles")
            {
                int[] p = Inteiros(prim.Element(ns + "p")?.Value ?? "");
                for (int k = 0; k + 3 * nOff <= p.Length; k += 3 * nOff) poligonos.Add(p[k..(k + 3 * nOff)]);
            }
            else if (tipo == "polylist")
            {
                int[] vc = Inteiros(prim.Element(ns + "vcount")?.Value ?? "");
                int[] p = Inteiros(prim.Element(ns + "p")?.Value ?? "");
                int at = 0;
                foreach (int n in vc)
                {
                    if (at + n * nOff > p.Length) break;
                    poligonos.Add(p[at..(at + n * nOff)]);
                    at += n * nOff;
                }
            }
            else
            {
                foreach (XElement pe in prim.Elements(ns + "p")) poligonos.Add(Inteiros(pe.Value));
            }

            string? sym = prim.Attribute("material")?.Value;
            Material? mat = sym != null && simbolos.TryGetValue(sym, out Material? m1) ? m1 : sym != null && materiais.TryGetValue(sym, out Material? m2) ? m2 : null;
            ImportedImage? img = null;
            if (mat?.Imagem is { } imId)
            {
                if (!imagemLida.TryGetValue(imId, out img))
                {
                    string arq = Uri.UnescapeDataString(imagens[imId].Replace("file:///", "").Replace("file://", ""));
                    string cam = Path.IsPathRooted(arq) ? arq : Path.Combine(pasta, arq);
                    if (!File.Exists(cam)) cam = Path.Combine(pasta, Path.GetFileName(arq)); // o caminho do autor: a imagem ao lado
                    img = File.Exists(cam) ? new ImportedImage(Path.GetFileNameWithoutExtension(cam), File.ReadAllBytes(cam)) : null;
                    if (img == null) model.Warnings.Add($"Imagem de textura não encontrada: {arq} (o objeto fica sem textura).");
                    imagemLida[imId] = img;
                }
            }
            string chave = img?.Name ?? "";
            if (!porImagem.TryGetValue(chave, out SceneMesh? sm))
            {
                sm = new SceneMesh { Name = img == null ? nome : $"{nome} ({img.Name})", SourceImage = img };
                porImagem[chave] = sm;
                model.Meshes.Add(sm);
            }
            (byte R, byte G, byte B) cor = img != null ? ((byte)128, (byte)128, (byte)128)
                : (ModelLoader.ToByte(mat?.Cor.X ?? 0.8f), ModelLoader.ToByte(mat?.Cor.Y ?? 0.8f), ModelLoader.ToByte(mat?.Cor.Z ?? 0.8f));
            foreach (int[] poli in poligonos)
            {
                int n = poli.Length / nOff;
                if (n < 3) continue;
                int[] idx = new int[n];
                Vector2[] uv = new Vector2[n];
                bool temUv = img != null && fUv != null && oUv >= 0;
                for (int k = 0; k < n; k++)
                {
                    int ip = poli[k * nOff + oPos];
                    if ((ip + 1) * fPos.Passo > fPos.Dados.Length) { temUv = false; idx = []; break; }
                    var p = new Vector3(fPos.Dados[ip * fPos.Passo], fPos.Dados[ip * fPos.Passo + 1], fPos.Dados[ip * fPos.Passo + 2]);
                    idx[k] = sm.Positions.Count;
                    sm.Positions.Add(Vector3.Transform(p, mundo));
                    if (temUv)
                    {
                        int iu = poli[k * nOff + oUv];
                        if ((iu + 1) * fUv!.Passo <= fUv.Dados.Length) uv[k] = new Vector2(fUv.Dados[iu * fUv.Passo], fUv.Dados[iu * fUv.Passo + 1]);
                        else temUv = false;
                    }
                }
                if (idx.Length == 0) continue;
                for (int k = 1; k + 1 < n; k++)
                {
                    var tri = new MeshTriangle(idx[0], idx[k], idx[k + 1], cor.R, cor.G, cor.B);
                    if (temUv) tri = tri with { Uv = TriangleUv.FromTexcoords(uv[0], uv[k], uv[k + 1], flipV: true) };
                    sm.Triangles.Add(tri);
                }
            }
        }
    }
}
