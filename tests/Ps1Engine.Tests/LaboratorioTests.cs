using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.CdRom;
using Ps1Engine.Core.Controllers;
using Ps1Engine.Core.Silicon;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// O Laboratório do PS1 (decisão D4, 2026-10-16): cada teste abre a janela, chama a conta como o botão chama e lê o
/// número que a TELA mostra, conferindo contra uma fonte independente — a conta refeita aqui em ponto flutuante ou por
/// força bruta, o psx-spx (citado em cada valor) ou a nota técnica da Sony. A lista das provas está em
/// <see cref="LaboratorioProvas"/> (a aba 📜 Provas) e em docs/LABORATORIO.md.
/// </summary>
public class LaboratorioTests
{
    private static readonly CultureInfo C = CultureInfo.InvariantCulture;

    private static LaboratorioWindow Abrir()
    {
        var w = new LaboratorioWindow();
        w.Show();
        return w;
    }

    /// <summary>Chama o mesmo método que o botão chama (o XAML liga o botão a ele; o compilador do XAML confere o nome).</summary>
    private static void Chamar(LaboratorioWindow w, string metodo)
    {
        MethodInfo m = typeof(LaboratorioWindow).GetMethod(metodo, BindingFlags.Instance | BindingFlags.NonPublic, [typeof(object), typeof(Avalonia.Interactivity.RoutedEventArgs)])
            ?? throw new InvalidOperationException(metodo);
        m.Invoke(w, [null, null]);
    }

    private static void Por(LaboratorioWindow w, string caixa, object valor) =>
        w.FindControl<TextBox>(caixa)!.Text = Convert.ToString(valor, C);

    private static string Texto(LaboratorioWindow w, string nome) =>
        w.FindControl<Control>(nome) switch
        {
            TextBlock t => t.Text ?? string.Empty,
            TextBox b => b.Text ?? string.Empty,
            _ => throw new InvalidOperationException(nome),
        };

    private static int[] Numeros(string s) => [.. Regex.Matches(s, @"-?\d+").Select(m => int.Parse(m.Value, C))];

    [Fact]
    public void CadaProvaCitaUmTesteQueExiste()
    {
        Assembly testes = typeof(LaboratorioTests).Assembly;
        foreach (LaboratorioProvas.Prova p in LaboratorioProvas.Todas)
        {
            foreach (string t in p.Testes)
            {
                string[] partes = t.Split('.');
                Type? tipo = testes.GetType("Ps1Engine.Tests." + partes[0]);
                Assert.True(tipo != null, $"{p.Painel}: a classe {partes[0]} não existe");
                Assert.True(tipo!.GetMethod(partes[1]) != null, $"{p.Painel}: o teste {t} não existe");
            }
        }
        // nenhum painel sem prova: o árbitro de DMA, o único sem fonte, saiu (DT-116)
        Assert.Empty(LaboratorioProvas.Todas.Where(p => p.Testes.Length == 0).Select(p => p.Painel));
    }

    [AvaloniaFact]
    public void CadaTeclaAbreOBlocoCertoEAsProvasAparecem()
    {
        var w = Abrir();
        string pasta = Environment.GetEnvironmentVariable("VP_SHOTS") ?? Path.GetTempPath();
        string[] abas = ["TabPhysicsManifolds", "TabBlock2Silicon", "TabBlock3Silicon", "TabBlock4Silicon"];
        TabControl tabs = w.FindControl<TabControl>("LabTabs")!;
        for (int b = 0; b < 4; b++)
        {
            w.MostrarBloco(b);
            Assert.Same(w.FindControl<TabItem>(abas[b]), tabs.SelectedItem);
            w.CaptureRenderedFrame()?.Save(Path.Combine(pasta, $"laboratorio_f{7 + b}.png"));
        }
        tabs.SelectedItem = w.FindControl<TabItem>("TabProvas");
        StackPanel provas = w.FindControl<StackPanel>("ProvasPanel")!;
        Assert.Equal(LaboratorioProvas.Todas.Length + 1, provas.Children.Count); // a explicação + um quadro por painel
        w.CaptureRenderedFrame()?.Save(Path.Combine(pasta, "laboratorio_provas.png"));
        w.Close();
    }

    [AvaloniaFact]
    public void EsferaContraEsferaNaTelaBateComAGeometria()
    {
        var w = Abrir();
        foreach (var (a, ra, b, rb) in new[] { ((0, 0, 0), 2000, (3000, 0, 0), 2000), ((100, -300, 50), 1500, (900, 400, -700), 1200), ((0, 0, 0), 500, (4000, 4000, 0), 500) })
        {
            Por(w, "Sp1XBox", a.Item1); Por(w, "Sp1YBox", a.Item2); Por(w, "Sp1ZBox", a.Item3); Por(w, "Sp1RBox", ra);
            Por(w, "Sp2XBox", b.Item1); Por(w, "Sp2YBox", b.Item2); Por(w, "Sp2ZBox", b.Item3); Por(w, "Sp2RBox", rb);
            Chamar(w, "OnCalcSphereSphereClick");
            double dx = b.Item1 - a.Item1, dy = b.Item2 - a.Item2, dz = b.Item3 - a.Item3, d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            Assert.InRange(Numeros(Texto(w, "TxtSphereSphereDistance"))[0], d - 1, d + 1);
            bool colide = d <= ra + rb;
            Assert.Equal(colide, Texto(w, "TxtSphereSphereStatus").Contains("COLISÃO DETECTADA", StringComparison.Ordinal));
            if (!colide) continue;
            Assert.InRange(Numeros(Texto(w, "TxtSphereSpherePenetration"))[0], ra + rb - d - 2, ra + rb - d + 2);
            int[] n = Numeros(Texto(w, "TxtSphereSphereNormal"));
            Assert.InRange(n[0], dx / d * 4096 - 8, dx / d * 4096 + 8);
            Assert.InRange(n[1], dy / d * 4096 - 8, dy / d * 4096 + 8);
            Assert.InRange(n[2], dz / d * 4096 - 8, dz / d * 4096 + 8);
            int[] pa = Numeros(Texto(w, "TxtSphereSphereContactA"))[^3..];
            Assert.InRange(pa[0], a.Item1 + dx / d * ra - 4, a.Item1 + dx / d * ra + 4);
            int[] pb = Numeros(Texto(w, "TxtSphereSphereContactB"))[^3..];
            Assert.InRange(pb[2], b.Item3 - dz / d * rb - 4, b.Item3 - dz / d * rb + 4);
        }
        Assert.Null(w.FindControl<TextBlock>("TxtSphereSphereImpulse")); // o "impulso J" sem fonte saiu
        w.Close();
    }

    [AvaloniaFact]
    public void AabbNaTelaBateComAForcaBruta()
    {
        static bool Sobrepoe(int[] a, int[] b) => a[3] > b[0] && b[3] > a[0] && a[4] > b[1] && b[4] > a[1] && a[5] > b[2] && b[5] > a[2];
        var w = Abrir();
        string[] nomes = ["AabbAMinX", "AabbAMinY", "AabbAMinZ", "AabbAMaxX", "AabbAMaxY", "AabbAMaxZ", "AabbBMinX", "AabbBMinY", "AabbBMinZ", "AabbBMaxX", "AabbBMaxY", "AabbBMaxZ"];
        var rnd = new Random(7);
        int colisoes = 0;
        for (int i = 0; i < 150; i++)
        {
            int[] Caixa()
            {
                int x = rnd.Next(0, 100), y = rnd.Next(0, 100), z = rnd.Next(0, 100);
                return [x, y, z, x + rnd.Next(5, 70), y + rnd.Next(5, 70), z + rnd.Next(5, 70)];
            }
            int[] a = Caixa(), b = Caixa();
            for (int k = 0; k < 6; k++)
            {
                Por(w, nomes[k], a[k]);
                Por(w, nomes[k + 6], b[k]);
            }
            Chamar(w, "OnCalcAabbAabbClick");
            Assert.Equal(Sobrepoe(a, b), Texto(w, "TxtAabbStatus").Contains("COLISÃO DETECTADA", StringComparison.Ordinal));
            if (!Sobrepoe(a, b)) continue;
            colisoes++;
            // a força bruta: empurra B de 1 em 1 em cada eixo e sentido até separar; a menor distância é a penetração
            int melhor = int.MaxValue;
            var direcoes = new List<(int Eixo, int Sentido)>();
            for (int eixo = 0; eixo < 3; eixo++)
            {
                foreach (int sentido in new[] { -1, 1 })
                {
                    int t = 0;
                    int[] m = (int[])b.Clone();
                    while (Sobrepoe(a, m))
                    {
                        t++;
                        m[eixo] += sentido;
                        m[eixo + 3] += sentido;
                    }
                    if (t < melhor)
                    {
                        melhor = t;
                        direcoes.Clear();
                    }
                    if (t == melhor) direcoes.Add((eixo, sentido));
                }
            }
            Assert.Equal(melhor, Numeros(Texto(w, "TxtAabbPenetration"))[0]);
            // a resolução: a tela manda mover A (ou B pelo contrário); B andando ao contrário dela tem de ser um dos eixos e
            // sentidos mínimos da força bruta
            int[] res = Numeros(Texto(w, "TxtAabbResolution"));
            Assert.True(direcoes.Any(d => -res[d.Eixo] == d.Sentido * melhor && res.Where((_, k) => k != d.Eixo).All(v => v == 0)),
                $"caixa {i}: resolução ({string.Join(", ", res)}), força bruta {melhor} em {string.Join("; ", direcoes)}");
        }
        Assert.True(colisoes > 5, $"{colisoes} colisões");
        w.Close();
    }

    [AvaloniaFact]
    public void CaixaContraEsferaNaTelaBateComAGeometria()
    {
        var w = Abrir();
        int[] caixa = [-50, -50, -50, 50, 50, 50];
        string[] nomes = ["BoxSpMinX", "BoxSpMinY", "BoxSpMinZ", "BoxSpMaxX", "BoxSpMaxY", "BoxSpMaxZ"];
        for (int k = 0; k < 6; k++) Por(w, nomes[k], caixa[k]);
        foreach (var (s, r) in new[] { ((60, 0, 0), 25), ((70, 65, 0), 30), ((60, 60, 60), 20), ((0, 90, 10), 50), ((200, 0, 0), 10) })
        {
            Por(w, "BoxSpPosX", s.Item1); Por(w, "BoxSpPosY", s.Item2); Por(w, "BoxSpPosZ", s.Item3); Por(w, "BoxSpRad", r);
            Chamar(w, "OnCalcBoxSphereClick");
            double cx = Math.Clamp(s.Item1, -50, 50), cy = Math.Clamp(s.Item2, -50, 50), cz = Math.Clamp(s.Item3, -50, 50);
            double dx = s.Item1 - cx, dy = s.Item2 - cy, dz = s.Item3 - cz, d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            Assert.Equal(new[] { (int)cx, (int)cy, (int)cz }, Numeros(Texto(w, "TxtBoxSphereClamp")));
            Assert.InRange(Numeros(Texto(w, "TxtBoxSphereDist"))[0], d - 1, d + 1);
            bool colide = d <= r;
            Assert.Equal(colide, Texto(w, "TxtBoxSphereStatus").Contains("COLISÃO DETECTADA", StringComparison.Ordinal));
            if (!colide) continue;
            Assert.InRange(Numeros(Texto(w, "TxtBoxSpherePen"))[0], r - d - 1, r - d + 1);
            int[] n = Numeros(Texto(w, "TxtBoxSphereNormal"));
            Assert.InRange(n[0], dx / d * 4096 - 8, dx / d * 4096 + 8); // do ponto da caixa para o centro da esfera
            Assert.InRange(n[1], dy / d * 4096 - 8, dy / d * 4096 + 8);
            Assert.InRange(n[2], dz / d * 4096 - 8, dz / d * 4096 + 8);
        }
        w.Close();
    }

    [AvaloniaFact]
    public void CcdNaTelaBateComASolucaoAnalitica()
    {
        var w = Abrir();
        Chamar(w, "OnCalcCcdSweptSphereClick"); // os valores da tela: x de -200 a +300, raio 20, parede de x 100 a 110
        // o primeiro contato: o centro chega a 100 - 20 = 80, t = (80 - (-200)) / 500 = 0,56
        int t = int.Parse(Regex.Match(Texto(w, "TxtCcdHitTime"), @"\((\d+) / 4096").Groups[1].Value, C);
        Assert.InRange(t, (int)(0.56 * 4096) - 1, (int)(0.56 * 4096) + 1);
        Assert.InRange(Numeros(Texto(w, "TxtCcdHitPoint"))[0], 79, 81);
        Assert.Equal(new[] { 80, -70, -70, 130, 70, 70 }, Numeros(Texto(w, "TxtCcdMinkowski"))); // a parede + 20 em cada lado
        // a esfera que passa por cima da parede não acerta
        Por(w, "CcdPosY", 200);
        Chamar(w, "OnCalcCcdSweptSphereClick");
        Assert.Contains("TRAJETÓRIA LIVRE", Texto(w, "TxtCcdStatus"), StringComparison.Ordinal);
        w.Close();
    }

    [AvaloniaFact]
    public void QuaternioNaTelaBateComRodrigues()
    {
        var w = Abrir();
        foreach (var (graus, eixo, v) in new[] { (45, (0, 4096, 0), (1000, 0, 0)), (90, (4096, 0, 0), (0, 1000, 0)), (30, (4096, 4096, 0), (300, -200, 900)), (180, (0, 0, 4096), (1000, 500, 0)) })
        {
            Por(w, "QuatAngleDegBox", graus);
            Por(w, "QuatAxisXBox", eixo.Item1); Por(w, "QuatAxisYBox", eixo.Item2); Por(w, "QuatAxisZBox", eixo.Item3);
            Por(w, "QuatVecXBox", v.Item1); Por(w, "QuatVecYBox", v.Item2); Por(w, "QuatVecZBox", v.Item3);
            Chamar(w, "OnCalcQuaternionClick");
            // Rodrigues em double (o mesmo ângulo que a tela usa: graus para 4096 avos de volta, inteiro)
            double ang = (int)((long)graus * 4096 / 360 & 4095) / 4096.0 * 2 * Math.PI;
            double len = Math.Sqrt((double)eixo.Item1 * eixo.Item1 + (double)eixo.Item2 * eixo.Item2 + (double)eixo.Item3 * eixo.Item3);
            double ux = eixo.Item1 / len, uy = eixo.Item2 / len, uz = eixo.Item3 / len, c = Math.Cos(ang), s = Math.Sin(ang), k = 1 - c;
            double[,] r =
            {
                { c + ux * ux * k, ux * uy * k - uz * s, ux * uz * k + uy * s },
                { uy * ux * k + uz * s, c + uy * uy * k, uy * uz * k - ux * s },
                { uz * ux * k - uy * s, uz * uy * k + ux * s, c + uz * uz * k },
            };
            // o quatérnio: W = cos(a/2), (X, Y, Z) = eixo * sen(a/2), e |q| = 4096
            int[] q = Numeros(Texto(w, "TxtQuatValues"));
            Assert.InRange(q[1], Math.Cos(ang / 2) * 4096 - 8, Math.Cos(ang / 2) * 4096 + 8);
            Assert.InRange(q[3], uy * Math.Sin(ang / 2) * 4096 - 8, uy * Math.Sin(ang / 2) * 4096 + 8);
            Assert.InRange(q[^1], 4096 - 8, 4096 + 8);
            int[] girado = Numeros(Texto(w, "TxtQuatRotatedVec"))[3..6]; // depois do vetor de entrada (e antes do "Q12")
            double[] vv = [v.Item1, v.Item2, v.Item3];
            for (int i = 0; i < 3; i++)
            {
                double esperado = r[i, 0] * vv[0] + r[i, 1] * vv[1] + r[i, 2] * vv[2];
                Assert.InRange(girado[i], esperado - 8, esperado + 8);
            }
            int[] m = Numeros(Texto(w, "TxtQuatGteMatrix"));
            for (int i = 0; i < 9; i++) Assert.InRange(m[i], r[i / 3, i % 3] * 4096 - 48, r[i / 3, i % 3] * 4096 + 48);
        }
        w.Close();
    }

    [AvaloniaFact]
    public void RegistradoresBatemComOPsxSpx()
    {
        // psx-spx, "I/O Map" e "Memory Map" (os endereços) — valores escritos aqui a partir do documento, não do Core
        (uint Valor, uint Psx)[] enderecos =
        [
            (Ps1HardwareRegisters.ScratchpadBase, 0x1F800000), (Ps1HardwareRegisters.IoBase, 0x1F801000),
            (Ps1HardwareRegisters.BiosBase, 0xBFC00000), (Ps1HardwareRegisters.RegIStat, 0x1F801070),
            (Ps1HardwareRegisters.RegIMask, 0x1F801074), (Ps1HardwareRegisters.RegDpcr, 0x1F8010F0),
            (Ps1HardwareRegisters.RegDicr, 0x1F8010F4), (Ps1HardwareRegisters.RegTimer0Current, 0x1F801100),
            (Ps1HardwareRegisters.RegTimer1Current, 0x1F801110), (Ps1HardwareRegisters.RegTimer2Current, 0x1F801120),
            (Ps1HardwareRegisters.RegGp0, 0x1F801810), (Ps1HardwareRegisters.RegGp1, 0x1F801814),
            (Ps1HardwareRegisters.RegSpuBase, 0x1F801C00),
        ];
        Assert.All(enderecos, e => Assert.Equal(e.Psx, e.Valor));
        Assert.Equal((2u * 1024 * 1024, 0x400u, 0x80000u), (Ps1HardwareRegisters.RamSize, Ps1HardwareRegisters.ScratchpadSize, Ps1HardwareRegisters.BiosSize));
        var w = Abrir();
        w.MostrarBloco(0);
        Chamar(w, "OnSimulateHardwareRegistersClick");
        string t = Texto(w, "TxtRegistersLog");
        foreach (var (valor, _) in enderecos) Assert.Contains(valor.ToString("X8", C) + "h", t, StringComparison.Ordinal);
        Assert.Contains("07654321h", t, StringComparison.Ordinal); // psx-spx, DMA: "Initial value on reset is 07654321h"
        // psx-spx, "Interrupts": IRQ0 VBLANK ... IRQ10 lightpen/PIO, nesta ordem
        string[] irq = ["IRQ0 VBLANK", "IRQ1 GPU", "IRQ2 CDROM", "IRQ3 DMA", "IRQ4 TMR0", "IRQ5 TMR1", "IRQ6 TMR2", "IRQ7", "IRQ8 SIO", "IRQ9 SPU", "IRQ10"];
        for (int b = 0; b < irq.Length; b++)
        {
            var (bit, nome) = LaboratorioWindow.Interrupcoes[b];
            Assert.Equal(b, bit);
            Assert.StartsWith(irq[b], nome, StringComparison.Ordinal);
        }
        // psx-spx, "DMA Channels": 0 MDECin, 1 MDECout, 2 GPU, 3 CDROM, 4 SPU, 5 PIO, 6 OTC
        Assert.Equal(["MDECin", "MDECout", "GPU", "CDROM", "SPU", "PIO", "OTC"], LaboratorioWindow.CanaisDma.OrderBy(c => c.Canal).Select(c => c.Nome));
        Assert.Equal([0, 1, 2, 3, 4, 5, 6], LaboratorioWindow.CanaisDma.Select(c => c.Canal).Order());
        // nenhum estado inventado
        foreach (string proibido in new[] { "HABILITADO", "CONFORME", "ATIVO", "PRONTO" }) Assert.DoesNotContain(proibido, t, StringComparison.Ordinal);
        w.Close();
    }

    [AvaloniaFact]
    public void NeblinaNaTelaBateComOModelo1SobreZ()
    {
        var w = Abrir();
        foreach (var (near, far, h, sz) in new[] { (200, 500, 240, 250), (300, 2000, 240, 900), (256, 4096, 256, 3000), (500, 2000, 320, 1999) })
        {
            Por(w, "FogNearZ", near); Por(w, "FogFarZ", far); Por(w, "FogScreenH", h); Por(w, "FogVertexSz", sz);
            Chamar(w, "OnCalcFogClick");
            // psx-spx, GTE: IR0 = DQB + DQA × H/SZ. Com 0 em near e 4096 em far, o fator é linear em 1/z
            double esperado = Math.Min(4096, 4096.0 * (1.0 / near - 1.0 / sz) / (1.0 / near - 1.0 / far));
            double folga = 0.5 * (h * 65536.0 / sz) / 4096.0 + 2;
            int p = Numeros(Texto(w, "TxtFogFactorP"))[1];
            Assert.InRange(p, esperado - folga, esperado + folga);
            // a cor: a mistura linear entre a do vértice e a distante pelo fator (o DPCS da GTE)
            int[] cor = Numeros(Texto(w, "TxtFogColorResult"));
            (int V, int F)[] canais = [(255, 20), (200, 20), (50, 35)];
            for (int i = 0; i < 3; i++)
            {
                double mistura = canais[i].V + (canais[i].F - canais[i].V) * (p / 4096.0);
                Assert.InRange(cor[i], mistura - 1, mistura + 1);
            }
        }
        w.Close();
    }

    [AvaloniaFact]
    public void SoundRamNaTelaBateComOMapaDoPsxSpx()
    {
        // a tabela de tamanhos das áreas de reverb da Sony (Run-time Library 3.0 Reference, p. 638), em bytes
        int[] sony = [0, 9920, 8000, 18496, 28640, 44512, 63168, 98368, 98368, 15360];
        var w = Abrir();
        for (int modo = 0; modo < 10; modo++)
        {
            w.FindControl<ComboBox>("VabReverbModeCombo")!.SelectedIndex = modo;
            Por(w, "VabWaveformSizeBox", 100000);
            Chamar(w, "OnCalcVabMemoryClick");
            // psx-spx, SPU: as amostras ADPCM começam em 01000h (antes ficam os buffers do CD e das vozes 1 e 3)
            Assert.Contains("0x001000", Texto(w, "TxtVabBaseAddr"), StringComparison.Ordinal);
            int reservado = (sony[modo] + 2047) / 2048 * 2048; // a engine reserva em blocos de 2 KB
            Assert.Equal(reservado, Numeros(Texto(w, "TxtVabReverbSize"))[1]);
            Assert.Equal(0x80000 - reservado - 0x1000 - 100000, Numeros(Texto(w, "TxtVabFreeRam"))[0]);
        }
        Por(w, "VabWaveformSizeBox", 0x80000);
        Chamar(w, "OnCalcVabMemoryClick");
        Assert.Contains("Transbordo", Texto(w, "TxtVabSpuStatus"), StringComparison.Ordinal);
        w.Close();
    }

    [AvaloniaFact]
    public void CartaoNaTelaBateComOFormato()
    {
        var w = Abrir();
        Chamar(w, "OnGenerateSaveBlockClick");
        Assert.Contains("✔", Texto(w, "TxtSaveStatus"), StringComparison.Ordinal);
        // psx-spx, cartão de memória: o quadro de título começa com "SC", o 2º byte é 11h (ícone de 1 quadro) e o 3º
        // o número de blocos (1 a 15)
        string magic = Texto(w, "TxtSaveMagic");
        Assert.Contains("Magic: 'SC'", magic, StringComparison.Ordinal);
        Assert.Contains("Tipo: 0x11", magic, StringComparison.Ordinal);
        Assert.InRange(Numeros(magic.Split("Blocos:")[1])[0], 1, 15);
        // o checksum do quadro de diretório: o XOR dos bytes 0..126 do quadro (refeito aqui sobre a imagem do cartão)
        byte[] bloco = new byte[Ps1Engine.Core.Assets.Save.MemoryCardFormat.BlockSize];
        Ps1Engine.Core.Assets.Save.MemoryCardFormat.BuildSaveHeader(new Ps1Engine.Core.Assets.Save.SaveHeaderInfo("MEU_JOGO_PS1_SAVE_01", new ushort[16], [new byte[128]])).CopyTo(bloco, 0);
        byte[] cartao = Ps1Engine.Core.Assets.Save.MemoryCardFormat.BuildCardImage([new Ps1Engine.Core.Assets.Save.MemoryCardFile("BASLUS-00000DEMO", bloco)]);
        int f = Ps1Engine.Core.Assets.Save.MemoryCardFormat.FrameSize;
        byte xor = 0;
        for (int i = 0; i < 127; i++) xor ^= cartao[f + i];
        Assert.Equal(xor, cartao[f + 127]);
        Assert.Contains($"0x{xor:X2}", Texto(w, "TxtSaveChecksum"), StringComparison.Ordinal);
        w.Close();
    }

    [AvaloniaFact]
    public void XaNaTelaBateComOPsxSpx()
    {
        var w = Abrir();
        // psx-spx, CD-ROM: "1/8 37800Hz Stereo, 1/16 18900Hz Stereo, 1/16 37800Hz Mono, 1/32 18900Hz Mono" em velocidade
        // dupla; em velocidade normal a metade
        foreach (var (dupla, k18, estereo, intercalacao) in new[] { (true, false, true, 8), (true, true, true, 16), (true, false, false, 16), (true, true, false, 32), (false, false, true, 4), (false, true, false, 16) })
        {
            w.FindControl<ComboBox>("CdXaSpeedCombo")!.SelectedIndex = dupla ? 0 : 1;
            w.FindControl<ComboBox>("CdXaSampleRateCombo")!.SelectedIndex = k18 ? 1 : 0;
            w.FindControl<ComboBox>("CdXaStereoCombo")!.SelectedIndex = estereo ? 0 : 1;
            Por(w, "CdXaActiveChannelBox", 3);
            Chamar(w, "OnCalcCdXaInterleaveClick");
            Assert.Equal(intercalacao, Numeros(Texto(w, "TxtCdXaGapRatio"))[^1]);
            Assert.Equal(intercalacao, Numeros(Texto(w, "TxtCdXaChannelsMax"))[0]); // "one file with eight 1/8 audio channels"
            // psx-spx, subcabeçalho: submode bit 2 Audio, bit 5 Form2, bit 6 Real Time = 64h; codinginfo bit 0 estéreo,
            // bit 2 18900 Hz
            string sub = Texto(w, "TxtCdXaSubheaderDump");
            Assert.Contains("Chan=0x03", sub, StringComparison.Ordinal);
            Assert.Contains("Submode=0x64", sub, StringComparison.Ordinal);
            Assert.Contains($"Coding=0x{(estereo ? 1 : 0) | (k18 ? 4 : 0):X2}", sub, StringComparison.Ordinal);
        }
        Por(w, "CdMixVolLeft", -5); Por(w, "CdMixVolRight", 99999);
        Chamar(w, "OnCalcCdXaInterleaveClick");
        Assert.Contains("Left=0 | Right=32767", Texto(w, "TxtCdXaVolumeStatus"), StringComparison.Ordinal);
        w.Close();
    }

    [AvaloniaFact]
    public void ICacheNaTelaSegueOPsxSpx()
    {
        var w = Abrir();
        // psx-spx, i-Cache: 256 linhas de 16 bytes, a linha pelos bits 11..4; "80001234h e 800F1234h usam a linha 23h"
        foreach (var (a, b, conflito) in new[] { (0x80001234u, 0x800F1234u, true), (0x80001234u, 0x800F1238u, true), (0x80001234u, 0x80001238u, false), (0x80001234u, 0x80001244u, false), (0x80001234u, 0x00001234u, false) })
        {
            Por(w, "TxtICacheFuncA", "0x" + a.ToString("X8", C));
            Por(w, "TxtICacheFuncB", "0x" + b.ToString("X8", C));
            Chamar(w, "OnCheckICacheConflictClick");
            Assert.Contains($"linha {(a >> 4) & 0xFF:X2}h", Texto(w, "TxtICacheSlotA"), StringComparison.Ordinal);
            Assert.Contains($"linha {(b >> 4) & 0xFF:X2}h", Texto(w, "TxtICacheSlotB"), StringComparison.Ordinal);
            Assert.Equal(conflito, Texto(w, "TxtICacheResult").Contains("Conflito", StringComparison.Ordinal));
            Assert.Equal(conflito, Ps1CdXaStreamer.CheckICacheThrashing(a, b));
        }
        Assert.Equal(0x23, Ps1CdXaStreamer.ICacheLine(0x80001234));
        w.Close();
    }

    [AvaloniaFact]
    public void ControlesNaTelaSeguemAsFontes()
    {
        var w = Abrir();
        // psx-spx, rumble: o motor grande de 00h a FFh (começa a girar por volta de 50h-60h), o pequeno liga ou desliga
        w.FindControl<CheckBox>("ChkSmallMotor")!.IsChecked = true;
        w.FindControl<Slider>("SliderLargeMotor")!.Value = 0x40;
        Chamar(w, "OnDualshockMotorChanged");
        string st = Texto(w, "TxtDualShockWatchdogStatus");
        Assert.Contains("pequeno (M2, xx bit 0) = 1", st, StringComparison.Ordinal);
        Assert.Contains("grande (M1, yy) = 40h", st, StringComparison.Ordinal);
        Assert.Contains("abaixo de ~50h", st, StringComparison.Ordinal);
        w.FindControl<Slider>("SliderLargeMotor")!.Value = 0x80;
        Chamar(w, "OnDualshockMotorChanged");
        Assert.DoesNotContain("abaixo", Texto(w, "TxtDualShockWatchdogStatus"), StringComparison.Ordinal);
        Chamar(w, "OnSimulateWatchdogTimeoutClick");
        Assert.Contains("Motores parados", Texto(w, "TxtDualShockWatchdogStatus"), StringComparison.Ordinal);
        Assert.DoesNotContain("140", Texto(w, "TxtDualShockWatchdogStatus"), StringComparison.Ordinal);
        // a nota técnica NeGcon (nota 30): torção válida de 64 a 192 (fora disso, o mínimo ou o máximo), folga de 8 no
        // centro; botões de 16 a 192
        Assert.Equal(-4096, Ps1ControllerPalSubsystem.CalibrateNegconTwist(64));
        Assert.Equal(-4096, Ps1ControllerPalSubsystem.CalibrateNegconTwist(10));
        Assert.Equal(4096, Ps1ControllerPalSubsystem.CalibrateNegconTwist(192));
        Assert.Equal(4096, Ps1ControllerPalSubsystem.CalibrateNegconTwist(250));
        for (int v = 128 - 8; v <= 128 + 8; v++) Assert.Equal(0, Ps1ControllerPalSubsystem.CalibrateNegconTwist((byte)v));
        Assert.True(Ps1ControllerPalSubsystem.CalibrateNegconTwist(137) > 0 && Ps1ControllerPalSubsystem.CalibrateNegconTwist(119) < 0);
        Assert.Equal((0, 0, 4096, 4096), (Ps1ControllerPalSubsystem.CalibrateNegconButton(10), Ps1ControllerPalSubsystem.CalibrateNegconButton(16),
            Ps1ControllerPalSubsystem.CalibrateNegconButton(192), Ps1ControllerPalSubsystem.CalibrateNegconButton(255)));
        w.FindControl<Slider>("SliderNegconTwist")!.Value = 192;
        Assert.Contains("Q12 Calibrado: 4096", Texto(w, "TxtNegconTwistOut"), StringComparison.Ordinal);
        w.Close();
    }

    [AvaloniaFact]
    public void LeitorDeCdSegueACdswitch()
    {
        // a nota CDSWITCH (SCEI, ago/1996): "Allow more than 3 vsync spacings" antes de mover a cabeça
        Assert.True(Ps1ControllerPalSubsystem.CdSpeedSwitchGuardFrames > 3);
        var w = Abrir();
        Chamar(w, "OnSwitchCdTo1xClick");
        // psx-spx, CD-ROM: 75 setores por segundo (150 em velocidade dupla), de 2048 bytes: 150 KB/s e 300 KB/s
        Assert.Contains("75 setores/s", Texto(w, "TxtCdCurrentSpeed"), StringComparison.Ordinal);
        Assert.Equal(150 * 1024, 75 * 2048);
        for (int vsync = 0; vsync <= 3; vsync++)
        {
            Chamar(w, "OnTryCdHeadMoveClick");
            Assert.Contains("Ainda não", Texto(w, "TxtCdHeadMoveResult"), StringComparison.Ordinal); // 0 a 3 vsyncs: cedo
            Chamar(w, "OnAdvanceVsyncCdGuardClick");
        }
        Chamar(w, "OnTryCdHeadMoveClick"); // depois de 4 (mais de 3)
        Assert.Contains("Depois da espera", Texto(w, "TxtCdHeadMoveResult"), StringComparison.Ordinal);
        Chamar(w, "OnSwitchCdTo2xClick");
        Assert.Contains("150 setores/s", Texto(w, "TxtCdCurrentSpeed"), StringComparison.Ordinal);
        w.Close();
    }

    [AvaloniaFact]
    public void PalNtscSegueOGuiaPal()
    {
        var w = Abrir();
        // o guia PAL da Sony: NTSC 320x240, 525 linhas, 60 Hz; PAL 256 linhas de altura, 625 linhas, 50 Hz; nada importante
        // a menos de 8 a 16 pixels das bordas
        Chamar(w, "OnSelectNtscClick");
        string ntsc = Texto(w, "TxtVideoRegionInfo");
        Assert.Contains("60 Hz", ntsc, StringComparison.Ordinal);
        Assert.Contains("320x240", ntsc, StringComparison.Ordinal);
        Assert.Contains("525", ntsc, StringComparison.Ordinal);
        Assert.Contains("(1.000x)", Texto(w, "TxtDeltaTimeScaleInfo"), StringComparison.Ordinal);
        int[] a = Numeros(Texto(w, "TxtActionSafeArea"))[^4..];
        Assert.InRange(a[0], 8, 16);
        Assert.Equal((320 - 2 * a[0], 240 - 2 * a[1]), (a[2], a[3]));
        Chamar(w, "OnSelectPalClick");
        string pal = Texto(w, "TxtVideoRegionInfo");
        Assert.Contains("50 Hz", pal, StringComparison.Ordinal);
        Assert.Contains("320x256", pal, StringComparison.Ordinal);
        Assert.Contains("625", pal, StringComparison.Ordinal);
        Assert.Contains("(1.200x)", Texto(w, "TxtDeltaTimeScaleInfo"), StringComparison.Ordinal); // 60 / 50
        int[] b = Numeros(Texto(w, "TxtActionSafeArea"))[^4..];
        Assert.InRange(b[1], 8, 16);
        Assert.Equal(256 - 2 * b[1], b[3]);
        w.Close();
    }

    [AvaloniaFact]
    public void ReverbESpuRamSeguemAsTabelas()
    {
        int[] sony = [0, 9920, 8000, 18496, 28640, 44512, 63168, 98368, 98368, 15360];
        var w = Abrir();
        for (int modo = 0; modo < 10; modo++)
        {
            w.FindControl<ComboBox>("CmbReverbMode")!.SelectedIndex = modo;
            Chamar2(w, "OnReverbModeSelectionChanged");
            int reservado = (sony[modo] + 2047) / 2048 * 2048;
            Assert.Equal(reservado, Numeros(Texto(w, "TxtReverbAllocSize").Replace(",", "", StringComparison.Ordinal).Replace(".", "", StringComparison.Ordinal))[0]);
            Assert.Contains($"0x{0x80000 - reservado:X5}", Texto(w, "TxtReverbStartAddr"), StringComparison.Ordinal);
        }
        // a nota SPURAM (SCEA, 1998): os últimos 16 bytes de cada VAG sem laço são o bloco de limpeza do IRQ
        w.FindControl<TextBox>("TxtVagSampleCount")!.Text = "37";
        Chamar2(w, "OnVagCountTextChanged");
        Assert.Equal(37 * 16, Numeros(Texto(w, "TxtVagClearSavings").Replace(",", "", StringComparison.Ordinal).Replace(".", "", StringComparison.Ordinal))[0]);
        w.Close();
    }

    private static void Chamar2(LaboratorioWindow w, string metodo)
    {
        MethodInfo m = typeof(LaboratorioWindow).GetMethod(metodo, BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new InvalidOperationException(metodo);
        m.Invoke(w, [null, null]);
    }
}
