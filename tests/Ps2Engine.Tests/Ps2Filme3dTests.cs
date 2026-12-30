using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Ps1Engine.Core.Filme3d;
using Ps1Engine.Core.Ps2.Captura;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O Filme 3D no PS2: as contas do console (<c>filme_mat.c</c>, o autoteste FILMEMAT, item 54a) usam as mesmas tabelas e
/// limites do Studio (<see cref="CentroDeMassa"/>, <see cref="Quaternios"/>, <see cref="GradeDeTempo"/>); e a tomada
/// .PSMOV3D do app (item 54b) chega pelo <see cref="Recebimento"/> e é lida pelo nome das feições.
/// </summary>
public sealed partial class Ps2Filme3dTests
{
    private static string Fonte() => File.ReadAllText(Path.Combine(Raiz.Repo(), "engines", "ps2", "modelo3d", "src", "filme_mat.c"));

    [Fact]
    public void ATabelaDoCentroDeMassaEAMesmaDoStudio()
    {
        var linhas = Segmento().Matches(Fonte()).Select(m => (De: int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), Ate: int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
            Massa: double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture), Centro: double.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture))).ToList();
        Assert.Equal(CentroDeMassa.Tabela.Length, linhas.Count);
        for (int i = 0; i < linhas.Count; i++)
        {
            var s = CentroDeMassa.Tabela[i];
            Assert.Equal((s.De, s.Ate, s.Massa, s.Centro), linhas[i]);
        }
    }

    [Fact]
    public void OLimiteDoSlerpEAGradeSaoOsMesmos()
    {
        string c = Fonte();
        Assert.Contains($"#define FILME_LIMITE_LINEAR {Quaternios.LimiteLinear.ToString(CultureInfo.InvariantCulture)}f", c, StringComparison.Ordinal);
        var ntsc = new GradeDeTempo(ModoVideo.Ntsc);
        var pal = new GradeDeTempo(ModoVideo.Pal);
        // os mesmos números nas duas funções do console
        Assert.Contains($"num = modo == FILME_PAL ? {pal.Numerador} : {ntsc.Numerador}, den = modo == FILME_PAL ? {pal.Denominador} : {ntsc.Denominador};", c, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Matches(c, "num = modo == FILME_PAL").Count);
    }

    private static string Exemplo() => Path.Combine(Raiz.Repo(), "tests", "Ps2Engine.Tests", "Data", "filme3d_exemplo.psmov3d");

    [Fact]
    public void LeATomadaGravadaPeloApp()
    {
        // o arquivo gravado pelo GravadorPsmov3d do app (o teste Filme3dTest.exemploParaOStudioIgualAoGravador confere os bytes)
        Psmov3d t = Psmov3d.Ler(Exemplo());
        Assert.Equal(48000, t.TaxaAudio);
        Assert.Equal(30, t.Fps);
        Assert.Equal(Psmov3d.CameraArCore, t.ModoCamera);
        Assert.Equal(52, t.Nomes.Count);
        Assert.Equal("_neutral", t.Nomes[0]);
        Assert.Contains("\"altura_ator_m\":1.7", t.TomadaJson, StringComparison.Ordinal);
        Assert.Equal(3, t.Quadros.Count);
        Assert.Equal([1L, 1601L, 3201L], t.Quadros.Select(q => q.Amostra));
        Assert.Equal(0.4f, t.Feicao(t.Quadros[1], "jawOpen"));
        Assert.Equal(0.6f, t.Feicao(t.Quadros[2], "jawOpen"), 5);
        Assert.True(float.IsNaN(t.Feicao(t.Quadros[0], "tongueOut"))); // o Face Landmarker não tem: sem medida
        Assert.NotNull(t.Quadros[0].Camera);
        Assert.Null(t.Quadros[1].Camera);
        Assert.Equal(1.5f, t.Quadros[0].Camera!.Value.Posicao.Y);
        Assert.Null(t.Quadros[2].MaoDireita);
        Assert.Equal(0.002f * 20, t.Quadros[0].MaoEsquerda![20].Y, 5);
        Assert.Equal(1f + 31 * 0.02f, t.Quadros[0].Corpo![31].P.Y, 5);
        // 31/10 (DT-334): os pontos na imagem no fim do quadro (o app novo); o 3º quadro veio sem eles
        Assert.Equal(0.31f, t.Quadros[1].Imagem![1].Y, 5);
        Assert.Equal(0.8f, t.Quadros[0].Imagem![31].Vis);
        Assert.Null(t.Quadros[2].Imagem);
        Assert.InRange(t.Segundos, 3200.0 / 48000 - 1e-9, 3200.0 / 48000 + 1e-9);
        // o áudio: não carregado, copiado aos pedaços, e o .wav embutido com a mesma taxa
        Assert.True(t.AudioBytes > 44);
        Assert.Equal(48000, t.TaxaDoWav());
        using var ms = new MemoryStream();
        Assert.Equal(t.AudioBytes, t.CopiarAudio(ms));
        Assert.Equal("RIFF", Encoding.ASCII.GetString(ms.ToArray(), 0, 4));
    }

    [Fact]
    public void RecusaABigEndianEAVersaoErrada()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "psmov3d_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            byte[] d = File.ReadAllBytes(Exemplo());
            // a versão errada (o DataOutputStream do código colado): o inteiro 1 em big-endian
            byte[] be = (byte[])d.Clone();
            BinaryPrimitives.WriteInt32BigEndian(be.AsSpan(4), 1);
            File.WriteAllBytes(Path.Combine(tmp, "be.psmov3d"), be);
            var e = Assert.Throws<InvalidDataException>(() => Psmov3d.Ler(Path.Combine(tmp, "be.psmov3d")));
            Assert.Contains("big-endian", e.Message, StringComparison.Ordinal);
            byte[] v2 = (byte[])d.Clone();
            BinaryPrimitives.WriteInt32LittleEndian(v2.AsSpan(4), 2);
            File.WriteAllBytes(Path.Combine(tmp, "v2.psmov3d"), v2);
            Assert.Contains("versão 2", Assert.Throws<InvalidDataException>(() => Psmov3d.Ler(Path.Combine(tmp, "v2.psmov3d"))).Message, StringComparison.Ordinal);
            // cortado no meio dos quadros
            File.WriteAllBytes(Path.Combine(tmp, "corte.psmov3d"), d[..(d.Length / 3)]);
            Assert.Throws<InvalidDataException>(() => Psmov3d.Ler(Path.Combine(tmp, "corte.psmov3d")));
        }
        finally
        {
            Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public void AsFeicoesSaoLidasPeloNomeDaTabelaDoArquivo()
    {
        // a mesma tomada com a tabela de nomes em outra ordem (o jawOpen e o _neutral trocados de lugar): o valor segue o nome
        string tmp = Path.Combine(Path.GetTempPath(), "psmov3d_" + Guid.NewGuid().ToString("N") + ".psmov3d");
        try
        {
            byte[] d = File.ReadAllBytes(Exemplo());
            int nome = IndiceDoBloco(d, "NOME");
            var nomes = new List<(int Pos, string Nome)>();
            int o = nome + 8 + 4;
            for (int i = 0; i < 52; i++)
            {
                int l = d[o];
                nomes.Add((o, Encoding.ASCII.GetString(d, o + 1, l)));
                o += 1 + l;
            }
            // reescreve a tabela com o 0 e o 25 trocados (os dois nomes têm 8 e 7 letras: monta de novo)
            var trocada = nomes.Select(n => n.Nome).ToList();
            (trocada[0], trocada[25]) = (trocada[25], trocada[0]);
            var nova = new MemoryStream();
            nova.Write(d, 0, nome + 8);
            nova.Write(BitConverter.GetBytes(52));
            foreach (string n in trocada)
            {
                nova.WriteByte((byte)n.Length);
                nova.Write(Encoding.ASCII.GetBytes(n));
            }
            int fimNome = o;
            nova.Write(d, fimNome, d.Length - fimNome);
            byte[] r = nova.ToArray();
            File.WriteAllBytes(tmp, r);
            Psmov3d t = Psmov3d.Ler(tmp);
            Assert.Equal("jawOpen", t.Nomes[0]);
            // no arquivo, o valor 0,4 está na posição 25, que agora se chama _neutral: pelo nome, o jawOpen lê a posição 0
            Assert.Equal(0.4f, t.Feicao(t.Quadros[1], "_neutral"));
            Assert.Equal(0f, t.Feicao(t.Quadros[1], "jawOpen"));
        }
        finally
        {
            File.Delete(tmp);
        }
    }

    [Fact]
    public void ORecebimentoConfereATomada()
    {
        var relatorio = new List<string>();
        var problemas = new List<string>();
        var a = new ArquivoCaptura("tomadas/tomada_01.psmov3d", new FileInfo(Exemplo()).Length, "");
        Recebimento.ConferirMidia(Exemplo(), a, relatorio, problemas);
        Assert.Empty(problemas);
        Assert.Contains(relatorio, l => l.Contains("tomada conferida (3 quadros", StringComparison.Ordinal) && l.Contains("48000 Hz", StringComparison.Ordinal)
            && l.Contains("pelo ARCore em 2", StringComparison.Ordinal));
    }

    private static int IndiceDoBloco(byte[] d, string id)
    {
        int o = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(8));
        while (o + 8 <= d.Length)
        {
            if (Encoding.ASCII.GetString(d, o, 4) == id) return o;
            o += 8 + BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(o + 4));
        }
        throw new InvalidDataException(id);
    }

    [GeneratedRegex(@"\{\s*(\d+),\s*(\d+),\s*([0-9.]+)f,\s*([0-9.]+)f\s*\},\s*/\*")]
    private static partial Regex Segmento();
}
