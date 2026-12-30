using System.Globalization;
using System.Numerics;
using System.Text;
using Ps1Engine.Core.Producao.Editor;
using SkiaSharp;

namespace EngineTests.Comum;

/// <summary>
/// Uma "malha exata" de teste (item 57) no formato que a fotogrametria do PC grava (tools/captura_pc/fotogrametria.py:
/// o .obj em metros, Y para cima, os pés em Y = 0, a frente em +Z, com o .mtl e a textura): o humano pronto do Studio,
/// subdividido até passar de 6.000 triângulos (para a redução de cada console ter trabalho), com a UV pela frente.
/// </summary>
public static class MalhaExataDeTeste
{
    public static string Gravar(string pasta, string nome = "modelo_leve")
    {
        Directory.CreateDirectory(pasta);
        PersonagemEditavel p = PersonagemEditavel.DePronto("Humano", 1.74f);
        var v = new List<Vector3>(p.Pos);
        var t = p.Tris.ToList();
        while (t.Count < 6000)
        {
            var meio = new Dictionary<(int, int), int>();
            int M(int a, int b)
            {
                var k = a < b ? (a, b) : (b, a);
                if (!meio.TryGetValue(k, out int i))
                {
                    i = v.Count;
                    v.Add((v[a] + v[b]) / 2);
                    meio[k] = i;
                }
                return i;
            }
            var n = new List<(int, int, int)>(t.Count * 4);
            foreach (var (a, b, c) in t)
            {
                int ab = M(a, b), bc = M(b, c), ca = M(c, a);
                n.AddRange([(a, ab, ca), (ab, b, bc), (ca, bc, c), (ab, bc, ca)]);
            }
            t = n;
        }
        float xmin = v.Min(x => x.X), xmax = v.Max(x => x.X), ymax = v.Max(x => x.Y);
        var s = new StringBuilder();
        s.Append("mtllib ").Append(nome).Append(".mtl\nusemtl pele\n");
        foreach (Vector3 x in v) s.Append(CultureInfo.InvariantCulture, $"v {x.X:0.00000} {x.Y:0.00000} {x.Z:0.00000}\n");
        // a UV pela frente (a projeção em X e Y), no padrão do .obj (o V de baixo para cima)
        foreach (Vector3 x in v) s.Append(CultureInfo.InvariantCulture, $"vt {(x.X - xmin) / (xmax - xmin):0.00000} {x.Y / ymax:0.00000}\n");
        foreach (var (a, b, c) in t) s.Append(CultureInfo.InvariantCulture, $"f {a + 1}/{a + 1} {b + 1}/{b + 1} {c + 1}/{c + 1}\n");
        File.WriteAllText(Path.Combine(pasta, nome + ".obj"), s.ToString());
        File.WriteAllText(Path.Combine(pasta, nome + ".mtl"), $"newmtl pele\nKd 1 1 1\nmap_Kd {nome}.png\n");
        // a textura: o tronco azul em cima e as pernas verdes embaixo (dá para conferir o V virado)
        using var bmp = new SKBitmap(64, 64);
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
                bmp.SetPixel(x, y, y < 32 ? new SKColor(40, 60, 200) : new SKColor(40, 170, 60));
        using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(pasta, nome + ".png"), png.ToArray());
        return Path.Combine(pasta, nome + ".obj");
    }
}
