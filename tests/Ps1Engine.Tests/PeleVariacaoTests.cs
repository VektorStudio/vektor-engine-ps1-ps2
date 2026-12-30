using Ps1Engine.Core.Assets.Textures;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Core.World;
using SkiaSharp;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// As variações da pele (29/10, a máscara arrancada do Otis): a imagem do tamanho da pele vira só o retângulo que muda,
/// alinhado às unidades de 16 bits da VRAM e nas cores da paleta da pele; o transparente e a cor igual não mudam nada; a
/// imagem de outro tamanho e a que não muda nada são recusadas; e o comando pele do roteiro sai com as duas frases.
/// </summary>
public sealed class PeleVariacaoTests
{
    /// <summary>Uma pele de 16x8 em 8 bits, toda na cor 1 (cinza); a paleta: 0 escuro, 1 cinza, 2 vermelho, 3 azul.</summary>
    private const int Cinza = 1, Vermelho = 2;

    /// <summary>30/10: o PNG da pasta temporária às vezes fica preso um instante (o antivírus lendo o arquivo novo): apagar
    /// não pode reprovar o teste.</summary>
    private static void Apagar(string arq)
    {
        try
        {
            File.Delete(arq);
        }
        catch (IOException)
        {
            // fica na pasta temporária
        }
    }

    private static byte[] Pele()
    {
        var idx = new byte[16 * 8];
        Array.Fill(idx, (byte)Cinza);
        var paleta = new ushort[256]; // 8 bits: a paleta inteira; as que sobram, o escuro da cor 0
        Array.Fill(paleta, (ushort)0x0421);
        paleta[Cinza] = 16 | (16 << 5) | (16 << 10);
        paleta[Vermelho] = 31;
        paleta[3] = 31 << 10;
        return TimTextureCompiler.CompileIndexed(16, 8, idx, paleta, TimBppMode.Bpp8);
    }

    private static string Imagem(Action<SKBitmap> pintar)
    {
        using var bmp = new SKBitmap(16, 8, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        bmp.Erase(SKColors.Transparent);
        pintar(bmp);
        string arq = Path.Combine(Path.GetTempPath(), $"pele_var_{Guid.NewGuid():N}.png");
        using SKData d = bmp.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(arq, d.ToArray());
        return arq;
    }

    [Fact]
    public void SoORetanguloQueMudaNaPaletaDaPele()
    {
        byte[] tim = Pele();
        // um vermelho quase puro em (5,3) e (6,4): a cor mais perto da paleta é o vermelho; o resto transparente
        string arq = Imagem(b =>
        {
            b.SetPixel(5, 3, new SKColor(250, 10, 5));
            b.SetPixel(6, 4, new SKColor(240, 0, 0));
            b.SetPixel(9, 6, new SKColor(128, 128, 128)); // o mesmo cinza: não muda
        });
        try
        {
            BakedSkinPatch? p = CharacterBuilder.SkinPatch(tim, arq, "ferida", out string? erro);
            Assert.True(p != null, erro);
            // 8 bits: 2 texels por unidade; os x 5 e 6 ficam nas unidades 2 e 3, as linhas 3 e 4
            Assert.Equal((2, 3, 2, 2), (p!.X, p.Y, p.W, p.H));
            Assert.Equal(0, p.Words.Length % 2); // a área sempre par (o DMA da GPU anda de 32 em 32 bits)
            Assert.Equal(4, p.Words.Length);
            int vermelho = Vermelho, cinza = Cinza;
            // a unidade 2 da linha 3 tem os texels 4 e 5: o 5 (byte de cima) vira o vermelho, o 4 continua cinza
            Assert.Equal((ushort)(cinza | (vermelho << 8)), p.Words[0]);
            // a unidade 3 da linha 4 tem os texels 6 e 7: o 6 (byte de baixo) vira o vermelho
            Assert.Equal((ushort)(vermelho | (cinza << 8)), p.Words[3]);
            Assert.NotEqual(Ps1Engine.Core.Producao.Editor.RostoPs1.SomaPixels(tim), p.Sum);
        }
        finally
        {
            Apagar(arq);
        }
    }

    [Fact]
    public void AAreaImparGanhaUmaColuna()
    {
        // 1 pixel só: 1 x 1 palavra (ímpar) vira 2 x 1 (a coluna da direita entra, com os índices de antes)
        string arq = Imagem(b => b.SetPixel(5, 3, new SKColor(250, 10, 5)));
        try
        {
            BakedSkinPatch? p = CharacterBuilder.SkinPatch(Pele(), arq, "um", out string? erro);
            Assert.True(p != null, erro);
            Assert.Equal((2, 3, 2, 1), (p!.X, p.Y, p.W, p.H));
            Assert.Equal((ushort)(Cinza | (Cinza << 8)), p.Words[1]);
            // o original do mesmo retângulo: tudo cinza (a volta no PS1)
            Assert.Equal(new ushort[] { (ushort)(Cinza | (Cinza << 8)), (ushort)(Cinza | (Cinza << 8)) }, p.Original);
        }
        finally
        {
            Apagar(arq);
        }
    }

    [Fact]
    public void ARecusaDaImagemQueNaoServe()
    {
        byte[] tim = Pele();
        string igual = Imagem(b => b.SetPixel(3, 3, new SKColor(128, 128, 128)));
        try
        {
            Assert.Null(CharacterBuilder.SkinPatch(tim, igual, "nada", out string? e1));
            Assert.Contains("nada muda", e1!, StringComparison.Ordinal);
            Assert.Null(CharacterBuilder.SkinPatch(tim, Path.Combine(Path.GetTempPath(), "nao_existe_pele.png"), "x", out string? e2));
            Assert.Contains("não existe", e2!, StringComparison.Ordinal);
        }
        finally
        {
            Apagar(igual);
        }
        using var grande = new SKBitmap(32, 8);
        string arq = Path.Combine(Path.GetTempPath(), $"pele_grande_{Guid.NewGuid():N}.png");
        using (SKData d = grande.Encode(SKEncodedImageFormat.Png, 100)) File.WriteAllBytes(arq, d.ToArray());
        try
        {
            Assert.Null(CharacterBuilder.SkinPatch(tim, arq, "x", out string? e3));
            Assert.Contains("32x8", e3!, StringComparison.Ordinal);
        }
        finally
        {
            Apagar(arq);
        }
    }

    [Fact]
    public void OComandoPeleDoRoteiro()
    {
        CompiledScript s = ScriptCompiler.Compile("quando inicio\n  pele \"Otis\" \"sem_mascara\"\n  pele \"Otis\" \"\"\n");
        Assert.True(s.Ok, string.Join("; ", s.Errors));
        Assert.Equal((byte)ScriptOp.Pele, s.Code[0]);
        Assert.Equal(33, s.Code[0]);
        Assert.Equal("Otis", s.Strings[BitConverter.ToUInt16(s.Code, 1)]);
        Assert.Equal("sem_mascara", s.Strings[BitConverter.ToUInt16(s.Code, 3)]);
        Assert.Equal((byte)ScriptOp.Pele, s.Code[5]);
        Assert.Equal("", s.Strings[BitConverter.ToUInt16(s.Code, 8)]);
        Assert.Contains(ScriptCompiler.Compile("quando inicio\n  pele Otis sem_mascara\n").Errors, e => e.Contains("pele \"Personagem\"", StringComparison.Ordinal));
        Assert.Contains("pele \"Personagem\" \"variação\"", ScriptCompiler.CommandNames);
    }

    [Fact]
    public void OComandoQueimarInimigos()
    {
        // 29/10: o opcode 34 e os segundos (4 se faltar); fora de 1..60 é erro
        Assert.Equal(new byte[] { 34, 4, 34, 10, 0 }, ScriptCompiler.Compile("quando inicio\n  queimar_inimigos\n  queimar_inimigos 10\n").Code);
        Assert.Equal(34, (int)ScriptOp.Queimar);
        Assert.False(ScriptCompiler.Compile("quando inicio\n  queimar_inimigos 0\n").Ok);
        Assert.False(ScriptCompiler.Compile("quando inicio\n  queimar_inimigos 61\n").Ok);
        Assert.False(ScriptCompiler.Compile("quando inicio\n  queimar_inimigos 2 3\n").Ok);
        Assert.Contains("queimar_inimigos [segundos]", ScriptCompiler.CommandNames);
    }

    [Fact]
    public void OComandoEscolha()
    {
        // EF59 (03/12): o opcode 35, a 1ª flag, o número de opções e as frases; 1 opção, 4 opções ou a flag além de 255 é erro
        var c = ScriptCompiler.Compile("quando inicio\n  escolha 40 \"SIM\" | \"NAO\"\n");
        Assert.True(c.Ok, string.Join("; ", c.Errors));
        Assert.Equal(new byte[] { 35, 40, 2 }, c.Code[..3]);
        Assert.Equal("SIM", c.Strings[c.Code[3] | (c.Code[4] << 8)]);
        Assert.Equal("NAO", c.Strings[c.Code[5] | (c.Code[6] << 8)]);
        Assert.Equal(35, (int)ScriptOp.Escolha);
        Assert.False(ScriptCompiler.Compile("quando inicio\n  escolha 40 \"SO\"\n").Ok);
        Assert.False(ScriptCompiler.Compile("quando inicio\n  escolha 40 \"A\" | \"B\" | \"C\" | \"D\"\n").Ok);
        Assert.False(ScriptCompiler.Compile("quando inicio\n  escolha 255 \"A\" | \"B\"\n").Ok);
        Assert.True(ScriptCompiler.Compile("quando inicio\n  escolha 253 \"A\" | \"B\" | \"C\"\n").Ok);
        Assert.Contains("escolha N \"opção\" | \"opção\"", ScriptCompiler.CommandNames);
    }

    [Fact]
    public void OComandoRetrato()
    {
        // EF59 (04/12): o opcode 36, o atlas (1 a 8; 0 = nenhum) e o quadro; o atlas 9 é erro
        Assert.Equal(new byte[] { 36, 2, 5 }, ScriptCompiler.Compile("quando inicio\n  retrato 2 5\n").Code[..3]);
        Assert.Equal(new byte[] { 36, 1, 0 }, ScriptCompiler.Compile("quando inicio\n  retrato 1\n").Code[..3]);
        Assert.Equal(new byte[] { 36, 0, 0 }, ScriptCompiler.Compile("quando inicio\n  retrato nenhum\n").Code[..3]);
        Assert.False(ScriptCompiler.Compile("quando inicio\n  retrato 9\n").Ok);
        Assert.Contains("retrato atlas [quadro]", ScriptCompiler.CommandNames);
    }

    [Fact]
    public void OComandoSalvar()
    {
        // EF58 (04/12): o opcode 37 sem argumento (o autosave no entrar_sala); com número é erro
        var c = ScriptCompiler.Compile("quando entrar_sala 2\n  salvar\n");
        Assert.True(c.Ok, string.Join("; ", c.Errors));
        Assert.Equal(37, c.Code[0]);
        Assert.Equal(37, (int)ScriptOp.Salvar);
        Assert.False(ScriptCompiler.Compile("quando inicio\n  salvar 1\n").Ok);
        Assert.Contains("salvar", ScriptCompiler.CommandNames);
    }
}
