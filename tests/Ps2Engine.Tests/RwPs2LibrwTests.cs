using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Security.Cryptography;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O RenderWare de PS2 conferido contra o librw (MIT): os arquivos de tests/Ps2Engine.Tests/dados/rw_ps2 foram gravados e
/// relidos pelo próprio librw (tools/ps2_gs/rw_nativo/gera_referencias_rw.py). O esperado.txt tem o SHA-256 do RGBA de
/// cada nível de cada .txd (DT-106) e os vértices do personagem animados pelo skin do librw (DT-109).
/// </summary>
public sealed class RwPs2LibrwTests
{
    private static string Pasta => Path.Combine(Raiz.Repo(), "tests", "Ps2Engine.Tests", "dados", "rw_ps2");

    private static List<string[]> Esperado(string tipo) =>
        [.. File.ReadAllLines(Path.Combine(Pasta, "esperado.txt")).Where(l => l.StartsWith(tipo + " ", StringComparison.Ordinal)).Select(l => l.Split(' '))];

    private static byte[] Arquivo(string nome)
    {
        byte[] d = File.ReadAllBytes(Path.Combine(Pasta, nome));
        if (!nome.EndsWith(".gz", StringComparison.Ordinal)) return d;
        using var gz = new GZipStream(new MemoryStream(d), CompressionMode.Decompress);
        using var ms = new MemoryStream();
        gz.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>A textura nativa (o bloco 0x15) do 1º item do dicionário.</summary>
    private static RwTexturaPs2 Textura(byte[] txd)
    {
        int o = 12;
        while (BitConverter.ToUInt32(txd, o) != RwTxd.TipoTexturaNativa) o += 12 + BitConverter.ToInt32(txd, o + 4);
        return RwTxdPs2.LerTudo(txd, o + 12, o + 12 + BitConverter.ToInt32(txd, o + 4));
    }

    [Fact]
    public void Ps2TexturesMatchWhatLibrwReadsLevelByLevel()
    {
        List<string[]> linhas = Esperado("txd");
        Assert.True(linhas.Count >= 30, $"o esperado.txt tem só {linhas.Count} níveis de textura");
        var falhas = new List<string>();
        foreach (var grupo in linhas.GroupBy(l => l[1]))
        {
            RwTexturaPs2 t = Textura(Arquivo(grupo.Key));
            if (!t.Conferido) falhas.Add($"{grupo.Key}: os registradores não batem com a conta do librw: {t.Diferencas}");
            if (t.Niveis.Count != grupo.Count()) falhas.Add($"{grupo.Key}: {t.Niveis.Count} níveis, o librw leu {grupo.Count()}");
            foreach (string[] l in grupo)
            {
                int n = int.Parse(l[2], CultureInfo.InvariantCulture);
                if (n >= t.Niveis.Count) continue;
                RwNivelPs2 nv = t.Niveis[n];
                string sha = Convert.ToHexString(SHA256.HashData(nv.Rgba)).ToLowerInvariant();
                if ((nv.Largura, nv.Altura) != (int.Parse(l[3], CultureInfo.InvariantCulture), int.Parse(l[4], CultureInfo.InvariantCulture)))
                    falhas.Add($"{grupo.Key} nível {n}: {nv.Largura}x{nv.Altura}, o librw {l[3]}x{l[4]}");
                else if (sha != l[5]) falhas.Add($"{grupo.Key} nível {n} ({nv.Largura}x{nv.Altura}): os texels não batem com os do librw");
            }
        }
        Assert.True(falhas.Count == 0, string.Join("\n", falhas));
    }

    [Fact]
    public void Ps2TextureFlagsFollowTheLibrwRules()
    {
        // os 4 bits só são arrumados depois da 3.1; os 8 bits sempre; o grande demais para um pacote vem sem os cabeçalhos
        Assert.Equal(RwTxdPs2.NovoEstilo | RwTxdPs2.Arrumado4, Textura(Arquivo("pal4_128x64_mip.txd")).Flags);
        Assert.Equal(RwTxdPs2.NovoEstilo, Textura(Arquivo("pal4_64x64_mip_v31.txd")).Flags);
        Assert.Equal(RwTxdPs2.NovoEstilo | RwTxdPs2.Arrumado8, Textura(Arquivo("pal8_64x64.txd")).Flags);
        Assert.Equal(RwTxdPs2.Arrumado8, Textura(Arquivo("pal8_1024x512_antigo.txd.gz")).Flags);
        Assert.Equal(RwTxdPs2.NovoEstilo, Textura(Arquivo("c32_64x32_mip.txd")).Flags);
        // e o dicionário inteiro também abre pelo RwTxd (o nível 0)
        RwTextura t = Assert.Single(RwTxd.Ler(Arquivo("pal8_256x128_mip.txd")));
        Assert.Equal(("pal8_256x128_mip", 256, 128), (t.Nome, t.Largura, t.Altura));
    }

    [Fact]
    public void Ps2TextureWithWrongRegistersIsReadButMarked()
    {
        byte[] d = Arquivo("pal8_64x64.txd");
        // o TEX0 está no struct de 64 bytes: estraga o TW (largura) e confere que a leitura avisa
        int o = 12;
        while (BitConverter.ToUInt32(d, o) != RwTxd.TipoTexturaNativa) o += 12 + BitConverter.ToInt32(d, o + 4);
        int p = new ReadOnlySpan<byte>(d, o, d.Length - o).IndexOf("PS2\0"u8) + o;
        int raster = Enumerable.Range(p, d.Length - p - 80).First(i => BitConverter.ToInt32(d, i) == 1 && BitConverter.ToInt32(d, i + 4) == 64 && BitConverter.ToInt32(d, i + 12) == 64);
        d[raster + 12 + 16 + 3] ^= 0x10;
        RwTexturaPs2 t = Textura(d);
        Assert.False(t.Conferido);
        Assert.Contains("TEX0", t.Diferencas, StringComparison.Ordinal);
    }

    [Fact]
    public void LibrwSwizzleMatchesTheGsTablesOnFullPages()
    {
        // o arranjo de 8 bits do librw (a fórmula) contra a tabela medida no GS (Ps2GsTabelas.T8) numa página inteira
        // (128x64 de 8 bits = 64x32 de 32 bits): as duas têm de pôr cada texel no mesmo byte
        const int w = 128, h = 64;
        var arrumado = new byte[w * h];
        for (int v = 0; v < h; v++)
            for (int u = 0; u < w; u++)
            {
                int pos = Ps2GsTabelas.T8[v * 128 + u];
                int x = (pos >> 2) % 64, y = (pos >> 2) / 64;
                arrumado[(y * 64 + x) * 4 + (pos & 3)] = (byte)((u * 7 + v * 13) & 0xFF);
            }
        RwTxdPs2.Desarrumar(arrumado, w, h, 8, RwTxdPs2.NovoEstilo | RwTxdPs2.Arrumado8);
        for (int v = 0; v < h; v++)
            for (int u = 0; u < w; u++)
                Assert.Equal((byte)((u * 7 + v * 13) & 0xFF), arrumado[v * w + u]);
    }

    // ------------------------------------------------------------------ o personagem (DT-109)

    private static string[] Anms => ["andar", "parado", "pular"];

    [Fact]
    public void SkinnedDffAndAnmMatchTheLibrwSkinVertexByVertex()
    {
        byte[] dff = Arquivo("personagem.dff");
        string[] anms = [.. Anms.Select(a => Path.Combine(Pasta, a + ".anm"))];
        List<string[]> linhas = Esperado("personagem");
        Assert.True(linhas.Count > 300, $"o esperado.txt tem só {linhas.Count} vértices do personagem");
        float pior = 0;
        string onde = "";
        foreach (var grupo in linhas.GroupBy(l => (l[1], int.Parse(l[2], CultureInfo.InvariantCulture))))
        {
            int clipe = Array.IndexOf(Anms, grupo.Key.Item1);
            Assert.True(clipe >= 0, $"clipe {grupo.Key.Item1} fora da lista");
            List<Vector3> nossos = Ps2Personagem.VerticesDoDff(dff, anms, clipe, grupo.Key.Item2);
            // os vértices do librw são os do .dff (36, um por canto de triângulo); os nossos vêm por triângulo, na mesma ordem
            foreach (string[] l in grupo)
            {
                int v = int.Parse(l[3], CultureInfo.InvariantCulture);
                var e = new Vector3(float.Parse(l[4], CultureInfo.InvariantCulture), float.Parse(l[5], CultureInfo.InvariantCulture), float.Parse(l[6], CultureInfo.InvariantCulture));
                float dist = Vector3.Distance(e, nossos[v]);
                if (dist > pior)
                {
                    pior = dist;
                    onde = $"{grupo.Key.Item1} quadro {grupo.Key.Item2} vértice {v}: {nossos[v]} (librw {e})";
                }
            }
        }
        Assert.True(pior < 1e-4f, $"o pior vértice ficou a {pior} do librw: {onde}");
    }

    [Fact]
    public void SkinnedDffBecomesTheSameCharacterAsTheGlb()
    {
        // o .dff + .anm (gravados pelo librw a partir do personagem de teste) tem de virar o mesmo personagem do jogo que o
        // próprio .glb: os mesmos vértices em todos os quadros dos 3 clipes, com os 2 ossos de maior peso
        string dir = Path.Combine(Path.GetTempPath(), "rwpers_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(dir);
            File.Copy(Path.Combine(Pasta, "personagem.dff"), Path.Combine(dir, "personagem.dff"));
            foreach (string a in Anms) File.Copy(Path.Combine(Pasta, a + ".anm"), Path.Combine(dir, a + ".anm"));
            var problemas = new List<string>();
            Ps2PersonagemDados? rw = Ps2Personagem.Ler(Path.Combine(dir, "personagem.dff"), problemas);
            Ps2PersonagemDados? glb = Ps2Personagem.Ler(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "teste", "personagem_teste.glb"), problemas);
            Assert.True(rw != null && glb != null, string.Join("; ", problemas));
            Assert.Equal(glb!.Pos.Count, rw!.Pos.Count);
            Assert.Equal(glb.NOssos, rw.NOssos);
            Assert.Equal(["andar", "parado", "pular"], rw.Clipes.Select(c => c.Nome));
            Assert.False(rw.Clipes[2].Laco); // o pulo não repete
            Assert.Equal(glb.Esqueleto!.Pais, rw.Esqueleto!.Pais);
            float pior = 0;
            foreach (Ps2PersClipe c in rw.Clipes)
            {
                int cg = glb.Clipes.FindIndex(x => x.Nome == c.Nome);
                Assert.Equal(glb.Clipes[cg].Quadros.Count, c.Quadros.Count);
                for (int f = 0; f < c.Quadros.Count; f++)
                    for (int v = 0; v < rw.Pos.Count; v++)
                        pior = Math.Max(pior, Vector3.Distance(Ps2Personagem.PosicaoNoJogo(rw, rw.Clipes.IndexOf(c), f, v), Ps2Personagem.PosicaoNoJogo(glb, cg, f, v)));
            }
            Assert.True(pior < 1e-3f, $"o personagem do .dff ficou a {pior} m do .glb");
            // os pesos em 255 avos com no máximo 2 ossos
            Assert.All(rw.Pesos, p => Assert.Equal(255, p[0] + p[1] + p[2] + p[3]));
            Assert.All(rw.Pesos, p => Assert.Equal(0, p[2] + p[3]));
            // o projeto acha o .dff em assets/personagem
            string proj = Path.Combine(dir, "proj");
            Directory.CreateDirectory(Path.Combine(proj, Ps2Personagem.PastaPersonagem));
            File.Copy(Path.Combine(dir, "personagem.dff"), Path.Combine(proj, Ps2Personagem.PastaPersonagem, "heroi.dff"));
            Assert.Equal(Path.Combine(proj, Ps2Personagem.PastaPersonagem, "heroi.dff"), Ps2Personagem.Fonte(proj));
        }
        finally
        {
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
                // pasta temporária
            }
        }
    }

    /// <summary>
    /// A prova extra com arquivos de fora (só leitura, nada vai para o git): a variável PS1ENGINE_RW_CONFERE aponta para
    /// um lista.txt com "modelo.dff|vértices do librw.txt|clipe.anm|..." por linha (o confere_exemplos_rw.py monta, com os
    /// exemplos de personagem que estiverem nas pastas do usuário). Sem a variável, não há o que conferir.
    /// </summary>
    [Fact]
    [Trait("Category", "Integration")]
    public void OutsideSkinnedModelsMatchTheLibrwSkin()
    {
        string? lista = Environment.GetEnvironmentVariable("PS1ENGINE_RW_CONFERE");
        if (lista == null || !File.Exists(lista)) return;
        var resumo = new List<string>();
        foreach (string linha in File.ReadAllLines(lista).Where(l => l.Contains('|')))
        {
            string[] p = linha.Split('|');
            byte[] dff = File.ReadAllBytes(p[0]);
            string[] anms = p[2..];
            var porQuadro = File.ReadLines(p[1]).Where(l => l.StartsWith("personagem ", StringComparison.Ordinal)).Select(l => l.Split(' '))
                .GroupBy(l => (l[1], int.Parse(l[2], CultureInfo.InvariantCulture)));
            float pior = 0, maior = 0, pior0 = 0;
            int n = 0;
            string onde = "";
            foreach (var g in porQuadro)
            {
                int clipe = Array.FindIndex(anms, a => Path.GetFileNameWithoutExtension(a) == g.Key.Item1);
                List<Vector3> nossos = Ps2Personagem.VerticesDoDff(dff, anms, clipe, g.Key.Item2);
                foreach (string[] l in g)
                {
                    var e = new Vector3(float.Parse(l[4], CultureInfo.InvariantCulture), float.Parse(l[5], CultureInfo.InvariantCulture), float.Parse(l[6], CultureInfo.InvariantCulture));
                    float dist = Vector3.Distance(e, nossos[int.Parse(l[3], CultureInfo.InvariantCulture)]);
                    if (dist > pior) onde = $"{g.Key.Item1} quadro {g.Key.Item2} canto {l[3]}";
                    pior = Math.Max(pior, dist);
                    if (g.Key.Item2 == 0) pior0 = Math.Max(pior0, dist);
                    maior = Math.Max(maior, e.Length());
                    n++;
                }
            }
            bool ok = pior <= 1e-4f * Math.Max(1f, maior);
            resumo.Add($"{(ok ? "OK" : "FAIL")} {Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(p[0])))}/{Path.GetFileName(p[0])}: " +
                $"{n} vértices, pior {pior:G3} em {onde} (no quadro 0: {pior0:G3}; tamanho {maior:G3})");
        }
        File.WriteAllLines(Path.Combine(Path.GetDirectoryName(lista)!, "resultado.txt"), resumo);
        Assert.True(resumo.All(r => r.StartsWith("OK", StringComparison.Ordinal)), string.Join("\n", resumo));
    }

    [Fact]
    public void HierarchyParentsComeFromPushAndPopFlags()
    {
        // raiz; quadril (PUSH: tem irmão depois) com a perna (POP); o peito e a cabeça (POP): pais -1, 0, 1, 0, 3
        Assert.Equal(new[] { -1, 0, 1, 0, 3 }, Ps2Personagem.PaisDaHierarquia([0, 2, 1, 0, 1]));
        Assert.Throws<InvalidDataException>(() => Ps2Personagem.PaisDaHierarquia([1, 1, 1]));
    }

    [Fact]
    public void AnmWithUnsupportedKeyTypeIsRefusedClearly()
    {
        byte[] d = File.ReadAllBytes(Path.Combine(Pasta, "andar.anm"));
        d[12 + 4] = 3; // tipo desconhecido (1 = normal e 2 = comprimido sao aceitos)
        var e = Assert.Throws<InvalidDataException>(() => Ps2Personagem.LerAnm(d, 2));
        Assert.Contains("tipo 3", e.Message, StringComparison.Ordinal);
    }
}
