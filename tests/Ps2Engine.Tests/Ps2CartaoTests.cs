using System.Buffers.Binary;
using Ps1Engine.Core.Ps2;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// O cartão de memória do PS2 (Ps2Cartao, reescrito do mymc): formatar, gravar, ler, apagar, pastas que crescem além de
/// um cluster, .psu de ida e volta e o ECC. A prova contra a BIOS de verdade (o jogo salvando no cartão formatado aqui e
/// lendo um save gravado aqui) é a rodada do PCSX2 no gate ps2.
/// </summary>
public sealed class Ps2CartaoTests
{
    [Fact]
    public void FormatsLikeMymcWithEccAndTheStandardLayout()
    {
        Ps2Cartao c = Ps2Cartao.Formatar(agora: new DateTime(2026, 10, 13, 12, 0, 0, DateTimeKind.Utc));
        byte[] img = c.Imagem;
        Assert.Equal(Ps2Cartao.TamanhoComEcc, img.Length);
        Assert.Equal("Sony PS2 Memory Card Format ", System.Text.Encoding.ASCII.GetString(img, 0, 28));
        // o cartão padrão de 8 MB: 8192 clusters, área alocável a partir do 41, 8135 clusters, blocos bons 1023 e 1022
        Assert.Equal(8192u, BinaryPrimitives.ReadUInt32LittleEndian(img.AsSpan(48)));
        Assert.Equal(41u, BinaryPrimitives.ReadUInt32LittleEndian(img.AsSpan(52)));
        Assert.Equal(8135u, BinaryPrimitives.ReadUInt32LittleEndian(img.AsSpan(56)));
        Assert.Equal(1023u, BinaryPrimitives.ReadUInt32LittleEndian(img.AsSpan(64)));
        Assert.Equal(1022u, BinaryPrimitives.ReadUInt32LittleEndian(img.AsSpan(68)));
        Assert.Equal(8u, BinaryPrimitives.ReadUInt32LittleEndian(img.AsSpan(80))); // o 1º cluster indireto da FAT
        Assert.Equal(2, img[336]);
        Assert.Equal(0x2B, img[337]);
        // o ECC de uma página de zeros: 77 7F 7F em cada pedaço de 128 bytes (uma página do meio da área de dados)
        int pag = 5000 * 528;
        Assert.Equal(new byte[] { 0x77, 0x7F, 0x7F, 0x77, 0x7F, 0x7F }, img[(pag + 512)..(pag + 518)]);
        // o bloco de reserva fica apagado (0xFF)
        Assert.All(img[(1022 * 16 * 528)..(1023 * 16 * 528)], b => Assert.Equal(0xFF, b));

        Ps2Cartao d = Ps2Cartao.Abrir(img);
        Assert.Empty(d.Listar());
        Assert.Equal(8134 * 1024, d.Livre); // tudo menos o cluster da raiz
    }

    [Fact]
    public void WritesReadsReplacesAndDeletesFilesAndGrowsFolders()
    {
        Ps2Cartao c = Ps2Cartao.Formatar();
        int livre = c.Livre;
        c.CriarPasta("/BESLES-00000JOGO");
        var dados = new byte[5000];
        for (int i = 0; i < dados.Length; i++) dados[i] = (byte)(i * 31 + 7);
        c.Gravar("/BESLES-00000JOGO/SAVE.DAT", dados);
        // 12 arquivos: a pasta passa de 2 entradas por cluster e cresce
        for (int k = 0; k < 12; k++) c.Gravar($"/BESLES-00000JOGO/F{k:00}", [(byte)k, 1, 2, 3]);

        Ps2Cartao d = Ps2Cartao.Abrir((byte[])c.Imagem.Clone());
        Assert.Equal(dados, d.Ler("/BESLES-00000JOGO/SAVE.DAT"));
        Assert.Equal(new byte[] { 11, 1, 2, 3 }, d.Ler("/BESLES-00000JOGO/F11"));
        Assert.Equal(13, d.Listar("/BESLES-00000JOGO").Count);
        Assert.Contains(d.Listar(), e => e.Nome == "BESLES-00000JOGO" && e.Pasta);

        // substituir por um menor libera os clusters a mais
        int antes = d.Livre;
        d.Gravar("/BESLES-00000JOGO/SAVE.DAT", [9, 9]);
        Assert.Equal(antes + 4 * 1024, d.Livre);
        Assert.Equal(new byte[] { 9, 9 }, d.Ler("/BESLES-00000JOGO/SAVE.DAT"));

        // apagar a pasta devolve todo o espaço, menos o cluster que a raiz ganhou na 3ª entrada (pastas não encolhem)
        d.Apagar("/BESLES-00000JOGO");
        Assert.Empty(d.Listar());
        Assert.Equal(livre - 1024, d.Livre);
        Assert.Throws<FileNotFoundException>(() => d.Ler("/BESLES-00000JOGO/SAVE.DAT"));
        // a entrada apagada é reaproveitada
        d.CriarPasta("/OUTRA");
        Assert.Single(d.Listar());
    }

    [Fact]
    public void PsuRoundTripAndEngineSaveHeader()
    {
        Ps2Cartao c = Ps2Cartao.Formatar();
        c.CriarPasta(Ps2Cartao.PastaDaEngine);
        byte[] save = Ps2Cartao.SaveDaEngine([1, 2, 3, 4, 5]);
        c.Gravar(Ps2Cartao.PastaDaEngine + "/A.SAV", save);
        c.Gravar(Ps2Cartao.PastaDaEngine + "/B.BIN", new byte[1500]);
        byte[] psu = c.ExportarPsu(Ps2Cartao.PastaDaEngine);
        Assert.Equal(512 * 3 + (512 + 1024) + (512 + 2048), psu.Length);

        Ps2Cartao d = Ps2Cartao.Formatar();
        Assert.Equal("PS2ENGINE", d.ImportarPsu(psu));
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, Ps2Cartao.DadosDoSave(d.Ler("/PS2ENGINE/A.SAV")));
        Assert.Equal(1500, d.Ler("/PS2ENGINE/B.BIN").Length);
        Assert.Throws<IOException>(() => d.ImportarPsu(psu));
        Assert.Equal("PS2ENGINE", d.ImportarPsu(psu, substituir: true));

        save[20] ^= 1;
        Assert.Throws<InvalidDataException>(() => Ps2Cartao.DadosDoSave(save));
    }

    [Fact]
    public void EccCorrectsOneBitAndRejectsGarbage()
    {
        Ps2Cartao c = Ps2Cartao.Formatar();
        c.CriarPasta("/X");
        c.Gravar("/X/Y", [0x10, 0x20, 0x30]);
        byte[] img = (byte[])c.Imagem.Clone();
        // acha o byte 0x20 do arquivo (dentro da área alocável) e troca um bit: o ECC corrige na leitura
        int pos = -1;
        for (int p = 41 * 2; p < 16384 && pos < 0; p++)
        {
            int o = p * 528;
            if (img[o] == 0x10 && img[o + 1] == 0x20 && img[o + 2] == 0x30) pos = o + 1;
        }
        Assert.True(pos > 0);
        img[pos] ^= 0x04;
        Assert.Equal(new byte[] { 0x10, 0x20, 0x30 }, Ps2Cartao.Abrir(img).Ler("/X/Y"));
        // dois bits no mesmo pedaço: não dá para corrigir
        img[pos] ^= 0x04 | 0x01;
        img[pos + 1] ^= 0x80;
        Assert.Throws<InvalidDataException>(() => Ps2Cartao.Abrir(img).Ler("/X/Y"));

        // o cartão vazio que o PCSX2 cria (tudo 0xFF) e tamanhos errados
        byte[] vazio = new byte[Ps2Cartao.TamanhoComEcc];
        Array.Fill(vazio, (byte)0xFF);
        Assert.Throws<InvalidDataException>(() => Ps2Cartao.Abrir(vazio));
        Assert.Throws<InvalidDataException>(() => Ps2Cartao.Abrir(new byte[1000]));
        Assert.Throws<ArgumentException>(() => c.CriarPasta("/" + new string('A', 40)));
    }

    /// <summary>
    /// P32 (12/11/2026): o save da engine em duas cópias. A versão 2 do cabeçalho (32 bytes: a sequência e o complemento
    /// dela) é lida como a 1; o cabeçalho rasgado (a sequência sem o complemento) não passa; e o nome da cópia B segue o
    /// NomeB do cartao.c.
    /// </summary>
    [Fact]
    public void OSaveDaVersao2ComASequencia()
    {
        byte[] dados = [.. Enumerable.Range(0, 40).Select(i => (byte)(i * 3))];
        byte[] v2 = new byte[32 + dados.Length];
        "PS2S"u8.CopyTo(v2);
        BinaryPrimitives.WriteUInt32LittleEndian(v2.AsSpan(4), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(v2.AsSpan(8), (uint)dados.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(v2.AsSpan(12), Ps2Projeto.Fnv1a(dados));
        BinaryPrimitives.WriteUInt32LittleEndian(v2.AsSpan(16), 5);
        BinaryPrimitives.WriteUInt32LittleEndian(v2.AsSpan(20), ~5u);
        dados.CopyTo(v2, 32);
        Assert.Equal(dados, Ps2Cartao.DadosDoSave(v2));
        Assert.Equal(5u, Ps2Cartao.SequenciaDoSave(v2));
        // a versão 1 (a de antes e a que o Studio grava) continua lida, com a sequência 0
        byte[] v1 = Ps2Cartao.SaveDaEngine(dados);
        Assert.Equal(dados, Ps2Cartao.DadosDoSave(v1));
        Assert.Equal(0u, Ps2Cartao.SequenciaDoSave(v1));
        // o cabeçalho rasgado: a sequência não bate com o complemento
        BinaryPrimitives.WriteUInt32LittleEndian(v2.AsSpan(20), 0);
        Assert.Null(Ps2Cartao.SequenciaDoSave(v2));
        Assert.Throws<InvalidDataException>(() => Ps2Cartao.DadosDoSave(v2));
        Assert.Equal("JOGO.SAVB", Ps2Cartao.NomeCopiaB("JOGO.SAV"));
        string longo = new('X', 31);
        Assert.Equal(new string('X', 30) + "B", Ps2Cartao.NomeCopiaB(longo));
    }
}
