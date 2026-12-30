using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>As contas do 🔬 Laboratório do PS2 (Ps2Laboratorio), conferidas à mão, e a janela que as mostra.</summary>
[Collection("Ps2")]
public sealed class Ps2LaboratorioTests
{
    [Fact]
    public void VramDeUmaTexturaDe8BitsDe256()
    {
        // 256 x 256 x 8 / 8 = 65.536 bytes (já múltiplo de 256);
        // página do PSMT8 = 128x64: ⌈256/128⌉ = 2 x ⌈256/64⌉ = 4 = 8 páginas x 8.192 = 65.536
        Ps2VramConta c = Ps2Laboratorio.Vram(256, 256, Ps2FormatoGs.Psmt8);
        Assert.Equal(8, c.BitsPorPixel);
        Assert.Equal(65_536, c.Bytes);
        Assert.Equal(65_536, c.BytesBlocos);
        Assert.Equal(2, c.PaginasLargura);
        Assert.Equal(4, c.PaginasAltura);
        Assert.Equal(65_536, c.BytesPaginas);
    }

    [Fact]
    public void VramArredondaAoBlocoEAPagina()
    {
        // PSMT4 100 x 10: 1.000 x 4 / 8 = 500 bytes; bloco: ⌈500/256⌉ = 2 x 256 = 512; página 128x128: 1 x 1 = 8.192
        Ps2VramConta t4 = Ps2Laboratorio.Vram(100, 10, Ps2FormatoGs.Psmt4);
        Assert.Equal(500, t4.Bytes);
        Assert.Equal(512, t4.BytesBlocos);
        Assert.Equal(8_192, t4.BytesPaginas);

        // PSMCT16 64 x 64: 4.096 x 2 = 8.192 bytes = 1 página de 64x64
        Ps2VramConta c16 = Ps2Laboratorio.Vram(64, 64, Ps2FormatoGs.Psmct16);
        Assert.Equal(8_192, c16.Bytes);
        Assert.Equal(1, c16.PaginasLargura * c16.PaginasAltura);

        // PSMCT32 65 x 33: 2.145 x 4 = 8.580 bytes; bloco: ⌈8.580/256⌉ = 34 x 256 = 8.704;
        // página 64x32: ⌈65/64⌉ = 2 x ⌈33/32⌉ = 2 = 4 páginas = 32.768
        Ps2VramConta c32 = Ps2Laboratorio.Vram(65, 33, Ps2FormatoGs.Psmct32);
        Assert.Equal(8_580, c32.Bytes);
        Assert.Equal(8_704, c32.BytesBlocos);
        Assert.Equal(32_768, c32.BytesPaginas);
    }

    [Fact]
    public void VramLivreBateComOOrcamento()
    {
        // tela 640x448 em 32 bits: página 64x32 -> 10 x 14 = 140 páginas = 1.146.880 bytes (= 640 x 448 x 4);
        // 4.194.304 - 3 x 1.146.880 = 753.664
        Assert.Equal(1_146_880, Ps2Laboratorio.Vram(640, 448, Ps2FormatoGs.Psmct32).BytesPaginas);
        Assert.Equal(753_664, Ps2Laboratorio.VramLivreTela(false));
        Assert.Equal(Ps2Orcamento.VramLivre("32"), Ps2Laboratorio.VramLivreTela(false));
        // em 16 bits: página 64x64 -> 10 x 7 = 70 páginas = 573.440; 4.194.304 - 3 x 573.440 = 2.473.984
        Assert.Equal(2_473_984, Ps2Laboratorio.VramLivreTela(true));
        Assert.Equal(Ps2Orcamento.VramLivre("16"), Ps2Laboratorio.VramLivreTela(true));
    }

    [Fact]
    public void VramRecusaLadoForaDoGs()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Ps2Laboratorio.Vram(0, 64, Ps2FormatoGs.Psmct32));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ps2Laboratorio.Vram(64, 4096, Ps2FormatoGs.Psmct32));
    }

    [Fact]
    public void SomEmBlocosAdpcm()
    {
        // 28 amostras = 1 bloco = 16 bytes; 29 = 2 blocos = 32 bytes
        Assert.Equal(16, Ps2Laboratorio.Som(28, 22050).Bytes);
        Assert.Equal(32, Ps2Laboratorio.Som(29, 22050).Bytes);
        // 1 s a 22.050 Hz: 22.050 / 28 = 787,5 -> 788 blocos x 16 = 12.608 bytes; 12.608 / 2.097.152 = 0,6012%
        Ps2SomConta s = Ps2Laboratorio.SomSegundos(1, 22050);
        Assert.Equal(22_050, s.Amostras);
        Assert.Equal(788, s.Blocos);
        Assert.Equal(12_608, s.Bytes);
        Assert.Equal(0.6012, s.PorcentoSpu2, 4);
    }

    [Fact]
    public void SomContraOLimiteDosSonsDaEngine()
    {
        // SonsBytesMax = 1.500.000 = 93.750 blocos x 16 = 93.750 x 28 = 2.625.000 amostras: cabe certinho;
        // uma amostra a mais abre o bloco 93.751 = 1.500.016 bytes: não cabe
        Assert.Equal(1_500_000, Ps2Projeto.SonsBytesMax);
        Ps2SomConta certo = Ps2Laboratorio.Som(2_625_000, 22050);
        Assert.Equal(1_500_000, certo.Bytes);
        Assert.True(certo.CabeNoLimite);
        Assert.Equal(100.0, certo.PorcentoLimite, 6);
        Ps2SomConta passa = Ps2Laboratorio.Som(2_625_001, 22050);
        Assert.Equal(1_500_016, passa.Bytes);
        Assert.False(passa.CabeNoLimite);
        Assert.Throws<ArgumentOutOfRangeException>(() => Ps2Laboratorio.Som(0, 22050));
        Assert.Throws<ArgumentOutOfRangeException>(() => Ps2Laboratorio.Som(100, 96000));
    }

    [Fact]
    public void VideoEmMacroblocos()
    {
        // 640x448: 40 x 28 = 1.120 macroblocos (o limite do mpeg.h); RGBA 640 x 448 x 4 = 1.146.880 bytes
        Ps2VideoConta v = Ps2Laboratorio.Video(640, 448);
        Assert.Equal(1_120, v.Macroblocos);
        Assert.True(v.CabeNoLimite);
        Assert.Equal(1_146_880, v.BytesQuadroRgba);
        // 656x448: 41 x 28 = 1.148 > 1.120
        Assert.False(Ps2Laboratorio.Video(656, 448).CabeNoLimite);
        // 320x240: 20 x 15 = 300
        Assert.Equal(300, Ps2Laboratorio.Video(320, 240).Macroblocos);
    }

    [Fact]
    public void VideoRecusaLadoQueNaoEMultiploDe16()
    {
        Assert.Throws<ArgumentException>(() => Ps2Laboratorio.Video(650, 448));
        Assert.Throws<ArgumentException>(() => Ps2Laboratorio.Video(640, 450));
        Assert.Throws<ArgumentException>(() => Ps2Laboratorio.Video(0, 448));
    }

    [Fact]
    public void PacoteDoQuadroEARamDosVertices()
    {
        // 10.000 vértices: RAM 10.000 x 80 = 800.000 de 30.000 x 80 = 2.400.000;
        // pacote com textura 10.000 x 2 (recorte) x 2 = 40.000 qwords x 16 = 640.000 bytes <= 1.024 x 1.024 = 1.048.576
        Ps2PacoteConta c = Ps2Laboratorio.Pacote(10_000, true);
        Assert.Equal(800_000, c.BytesRam);
        Assert.Equal(2_400_000, c.BytesRamLimite);
        Assert.Equal(40_000, c.QwordsPacote);
        Assert.Equal(640_000, c.BytesPacote);
        Assert.Equal(1_048_576, c.BytesPacoteMinimo);
        Assert.True(c.CabeNoMinimo);
        // 20.000 com textura: 80.000 qwords = 1.280.000 bytes > 1.048.576; sem textura: 40.000 qwords = 640.000, cabe
        Assert.False(Ps2Laboratorio.Pacote(20_000, true).CabeNoMinimo);
        Ps2PacoteConta sem = Ps2Laboratorio.Pacote(20_000, false);
        Assert.Equal(40_000, sem.QwordsPacote);
        Assert.True(sem.CabeNoMinimo);
        Assert.Throws<ArgumentOutOfRangeException>(() => Ps2Laboratorio.Pacote(-1, false));
    }

    [AvaloniaFact]
    public void AJanelaCalculaEMostraAFormula()
    {
        var w = new Ps2LaboratorioWindow();
        w.Show();
        T Achar<T>(string nome) where T : Control => w.GetLogicalDescendants().OfType<T>().First(x => x.Name == nome);

        // abre já com as contas dos valores iniciais (vídeo 640x448)
        Assert.Contains("1.120 macroblocos", Achar<TextBlock>("LabVideoResultado").Text);
        Assert.Contains(w.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text?.StartsWith("Fórmula: macroblocos", StringComparison.Ordinal) == true);

        Achar<TextBox>("LabVramLargura").Text = "640";
        Achar<TextBox>("LabVramAltura").Text = "448";
        Achar<ComboBox>("LabVramFormato").SelectedIndex = 0;
        Achar<Button>("LabVramCalcular").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Contains("1.146.880", Achar<TextBlock>("LabVramResultado").Text);
        Assert.Contains("640x448", Achar<TextBlock>("LabStatus").Text);

        Achar<TextBox>("LabVideoLargura").Text = "650";
        Achar<Button>("LabVideoCalcular").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.StartsWith("✖", Achar<TextBlock>("LabVideoResultado").Text);
        Assert.Contains("múltipla de 16", Achar<TextBlock>("LabStatus").Text);

        Achar<TextBox>("LabSomValor").Text = "28";
        Achar<ComboBox>("LabSomUnidade").SelectedIndex = 1;
        Achar<Button>("LabSomCalcular").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Contains("1 bloco(s) ADPCM = 16 bytes", Achar<TextBlock>("LabSomResultado").Text);

        Achar<TextBox>("LabPacoteVertices").Text = "abc";
        Achar<Button>("LabPacoteCalcular").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Contains("número inteiro", Achar<TextBlock>("LabStatus").Text);
        w.Close();
    }
}
