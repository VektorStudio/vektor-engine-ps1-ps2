using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Ps1Engine.Core.Audio;
using Ps1Engine.Core.Build;
using Ps1Engine.Core.Common;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

[Collection("Studio")]
public sealed class CockpitELinuxTests
{
    private static void Pumps(int n = 6)
    {
        for (int i = 0; i < n; i++) Dispatcher.UIThread.RunJobs();
    }

    private static string SalvarCaptura(Window w, string pasta, string nome, double escala = 1.75)
    {
        Pumps(10);
        double bw = w.Bounds.Width > 0 ? w.Bounds.Width : w.Width;
        double bh = w.Bounds.Height > 0 ? w.Bounds.Height : w.Height;
        int pxW = Math.Max(640, (int)Math.Round(bw * escala));
        int pxH = Math.Max(480, (int)Math.Round(bh * escala));
        string arq = Path.Combine(pasta, nome);
        using var rtb = new RenderTargetBitmap(
            new PixelSize(pxW, pxH),
            new Vector(96.0 * escala, 96.0 * escala));
        rtb.Render(w);
        rtb.Save(arq);
        return arq;
    }

    [Fact]
    public void AnalisarPs1RetornaMetricasReaisEBriefingIa()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "vektor_test_ps1_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            File.WriteAllText(Path.Combine(tmp, "world.json"), "{ \"rooms\": [ { \"id\": 1, \"name\": \"Corredor\", \"objects\": [ {}, {} ] } ] }");
            RelatorioCockpitConsole rel = CockpitProducaoConsole.AnalisarPs1(tmp);
            Assert.Equal(PlataformaConsole.Ps1, rel.Plataforma);
            Assert.InRange(rel.PontuacaoProntidao, 5, 100);
            Assert.Equal(4, rel.Metricas.Count);
            Assert.Contains("Q12", rel.BriefingIaMarkdown, StringComparison.Ordinal);

            (bool ok, _) = CockpitProducaoConsole.AplicarPreset(tmp, PlataformaConsole.Ps1, "ps1_terror_30");
            Assert.True(ok);
            Assert.True(File.Exists(Path.Combine(tmp, "perfil_console.json")));

            string md = CockpitProducaoConsole.SalvarBriefingIaNoProjeto(rel);
            Assert.True(File.Exists(md));
        }
        finally
        {
            Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public void AnalisarPs2Preset16BitLiberaMaisVramGsPreservandoCampos()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "vektor_test_ps2_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            File.WriteAllText(Path.Combine(tmp, "ps2projeto.json"), "{ \"nome\": \"NoirCidade\", \"tela\": \"32\", \"desenho\": \"vu1\", \"campoCustom\": 42 }");
            RelatorioCockpitConsole rel32 = CockpitProducaoConsole.AnalisarPs2(tmp);
            double lim32 = rel32.Metricas[0].Limite;
            Assert.InRange(lim32, 700, 800);

            (bool ok, _) = CockpitProducaoConsole.AplicarPreset(tmp, PlataformaConsole.Ps2, "ps2_16bit_vram");
            Assert.True(ok);
            string jsonNovo = File.ReadAllText(Path.Combine(tmp, "ps2projeto.json"));
            Assert.Contains("\"campoCustom\": 42", jsonNovo, StringComparison.Ordinal);

            RelatorioCockpitConsole rel16 = CockpitProducaoConsole.AnalisarPs2(tmp);
            double lim16 = rel16.Metricas[0].Limite;
            Assert.True(lim16 > lim32 + 1500, $"Esperava ganho > 1.5 MB em 16-bit (32-bit={lim32}, 16-bit={lim16})");
        }
        finally
        {
            Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public void Ps2RealismoEngineRaytracingBakeVktPakEMapaVram4Mb()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "vektor_test_realismo_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            File.WriteAllText(Path.Combine(tmp, "ps2projeto.json"), "{ \"nome\": \"RealismoPS2\", \"tela\": \"16\", \"desenho\": \"vu1\" }");
            File.WriteAllText(
                Path.Combine(tmp, "cena.json"),
                "[ { \"nome\": \"galpao\", \"objetos\": [ { \"modelo\": \"caixa\", \"x\": 1.5, \"y\": 0, \"z\": 0, \"escala\": 1.0, \"colide\": true } ], \"luzes\": [ { \"x\": 0, \"y\": 2.6, \"z\": 0, \"r\": 1.0, \"g\": 0.9, \"b\": 0.7, \"alcance\": 8.0, \"sombra\": true } ], \"portas\": [] } ]");

            AnaliseRaytracingPs2 rt = Ps2RealismoEngine.AnalisarRaytracingPs2(tmp);
            Assert.True(rt.MultiplicadorSobrecargaBruta > 25.0);
            Assert.True(rt.CustoRaiosEsparsosPercentualEe < 5.0);
            Assert.True(rt.MargemLivreConsolePercentual >= 80.0);

            ResultadoBakePrtPs2 bake = Ps2RealismoEngine.AssarIluminacaoPrtRaytracing(tmp, raiosHemisferio: 16);
            Assert.Equal(1, bake.SalasProcessadas);
            Assert.True(bake.SondasGeradas >= 3);
            Assert.True(bake.RaiosTracadosTotal > 40);
            Assert.True(File.Exists(bake.CaminhoHeaderC99));
            Assert.Contains("VktPrtProbe", File.ReadAllText(bake.CaminhoHeaderC99), StringComparison.Ordinal);

            ResultadoVktPak pak = Ps2RealismoEngine.CompilarVktPak(tmp);
            Assert.Equal(0, pak.TotalBytes % 128);
            Assert.Equal(5, pak.Secoes);
            byte[] bytes = File.ReadAllBytes(pak.CaminhoArquivo);
            (bool valido, _) = Ps2RealismoEngine.ValidarVktPak(bytes);
            Assert.True(valido);

            // Corromper 1 byte deve reprovar imediatamente no CRC32 IEEE
            bytes[^1] ^= 0xFF;
            (bool validoCorrompido, _) = Ps2RealismoEngine.ValidarVktPak(bytes);
            Assert.False(validoCorrompido);

            RelatorioVramGs4Mb vram = Ps2RealismoEngine.EmpacotarVramGs4Mb(tmp);
            Assert.Equal(512, vram.PaginasTotais);
            Assert.True(vram.PaginasLivres > 250);
            string png = Ps2RealismoEngine.RenderizarMapaVramPng(vram, Path.Combine(tmp, "build", "vram.png"));
            Assert.True(new FileInfo(png).Length > 3000);

            (bool matOk, _, string matHdr) = Ps2RealismoEngine.AplicarMaterialCena(tmp, "parede_umida_noir", 0.7f);
            Assert.True(matOk);
            Assert.True(File.Exists(matHdr));

            AuditoriaRealismoPs2 aud = Ps2RealismoEngine.AuditarBiomasEArenas32Mb(tmp);
            Assert.Equal(5, aud.Arenas32Mb.Count);
            Assert.Equal(5, aud.Biomas.Count);
            Assert.Equal("parede_umida_noir", aud.MaterialAtivoId);
        }
        finally
        {
            Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public void CatalogoModelosPadraoEConversorLowPolyPs2()
    {
        List<ModeloPadraoPs2> todos = Ps2ModelosPadrao.Listar();
        Assert.True(todos.Count >= 26, $"Esperava >= 26 modelos padrão PS2, vieram {todos.Count}");
        Assert.Contains(todos, m => m.Categoria == "Armas");
        Assert.Contains(todos, m => m.Categoria == "Acessórios");
        Assert.Contains(todos, m => m.Categoria == "Cenários");

        string tmp = Path.Combine(Path.GetTempPath(), "vektor_test_lowpoly_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            File.WriteAllText(Path.Combine(tmp, "ps2projeto.json"), "{ \"nome\": \"LowPolyPS2\", \"tela\": \"16\", \"desenho\": \"vu1\" }");
            var (item, imp, _) = Ps2ModelosPadrao.ImportarParaProjeto(tmp, "ak47", "rifle_ak", otimizarParaPs2: true);
            Assert.Equal("ak47", item.Id);
            Assert.Equal("rifle_ak", imp.Objeto.Nome);

            // Testa conversão de malha esférica com LODs e AO leve
            string srcObj = Path.Combine(tmp, "denso.obj");
            Ps1Engine.Core.Scene.SceneMesh esfera = Ps1Engine.Core.Scene.Primitives.Create("Esfera");
            var refino = Ps1Engine.Core.Ps2.Modelagem.Ps2LowPolyConversor.ConverterArquivo(
                ExportarObjSimples(esfera, srcObj),
                Path.Combine(tmp, "denso_low.obj"),
                Ps1Engine.Core.Ps2.Modelagem.Ps2LowPolyConversor.OpcoesDoPerfil("prop", trisOverride: 24, gerarLods: true));
            Assert.True(refino.TriangulosDepois <= refino.TriangulosAntes);
            Assert.True(refino.CabeNoLimitePs2);
            Assert.Equal(3, refino.LodsGerados.Count);
        }
        finally
        {
            Directory.Delete(tmp, recursive: true);
        }
    }

    private static string ExportarObjSimples(Ps1Engine.Core.Scene.SceneMesh m, string path)
    {
        Ps1Engine.Core.Ps2.Modelagem.Ps2LowPolyConversor.SalvarObj(m, path);
        return path;
    }

    [Fact]
    public void BlinnPhongEBumpMappingGeramNormalMapMatcapELua()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "vektor_test_blinn_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            string texIn = Path.Combine(tmp, "rampa.png");
            using (var bmp = new SkiaSharp.SKBitmap(16, 16, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Unpremul))
            {
                for (int y = 0; y < 16; y++)
                    for (int x = 0; x < 16; x++)
                    {
                        byte v = (byte)(x * 16);
                        bmp.SetPixel(x, y, new SkiaSharp.SKColor(v, v, v, 255));
                    }
                using SkiaSharp.SKData data = SkiaSharp.SKImage.FromBitmap(bmp).Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                using FileStream fs = File.Create(texIn);
                data.SaveTo(fs);
            }

            ResultadoBlinnBumpPs2 res = Ps2BlinnBump.ExportarPacoteProjeto(tmp, "metal_matcap", texIn, 1.1f, 64f, 0.8f);
            Assert.True(File.Exists(res.CaminhoMatcapPng));
            Assert.True(File.Exists(res.CaminhoHeaderC99));
            Assert.NotNull(res.CaminhoNormalPng);
            Assert.True(File.Exists(res.CaminhoNormalPng));
            Assert.Equal(16384, res.BytesVramMatcap);

            using (SkiaSharp.SKBitmap nm = SkiaSharp.SKBitmap.Decode(res.CaminhoNormalPng))
            {
                SkiaSharp.SKColor pxRampa = nm.GetPixel(4, 8);
                Assert.True(pxRampa.Red < 120, $"Esperava inclinação negativa em X no Sobel, veio R={pxRampa.Red}");
                Assert.True(pxRampa.Blue > 128);
            }

            var sala = new SalaCena
            {
                Nome = "oficina",
                Objetos = [new ObjetoCena { Modelo = "armadura", X = 0f, Y = 0f, Z = 0f, BlinnForca = 1.1f, BlinnBrilho = 64f, BumpForca = 0.8f }]
            };
            string lua = Ps2Cena.Lua([sala], ["armadura"]);
            Assert.Contains("ps2.blinn_material(oid, 1.1, 64, 0.8)", lua, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public void SondasManuaisPrtFlagsObjetoEExportacaoLua()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "vektor_test_prt_manual_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            File.WriteAllText(Path.Combine(tmp, "ps2projeto.json"), "{ \"nome\": \"PrtManual\", \"tela\": \"16\", \"desenho\": \"vu1\" }");
            string jsonAntigo = "[ { \"nome\": \"sala_antiga\", \"objetos\": [ { \"modelo\": \"parede\", \"x\": 0, \"y\": 0, \"z\": 0 } ], \"luzes\": [], \"portas\": [] } ]";
            File.WriteAllText(Path.Combine(tmp, "cena.json"), jsonAntigo);
            List<SalaCena> lidas = Ps2Cena.Ler(tmp);
            Assert.Single(lidas);
            Assert.Empty(lidas[0].Sondas);
            Assert.True(lidas[0].Objetos[0].RecebeGi);
            Assert.True(lidas[0].Objetos[0].BloqueiaRaio);
            Assert.False(lidas[0].Objetos[0].AbafaSom);
            Assert.Equal("", lidas[0].Objetos[0].MaterialGs);

            var sala = new SalaCena
            {
                Nome = "corredor",
                Objetos =
                [
                    new ObjetoCena { Modelo = "vidro", X = 1.0f, Y = 1.0f, Z = 0.0f, Escala = 1.5f, RecebeGi = false, BloqueiaRaio = false, AbafaSom = true, MaterialGs = "parede_umida_noir" }
                ],
                Luzes = [new LuzCena { X = 3.0f, Y = 2.0f, Z = 0.0f, R = 1f, G = 0.8f, B = 0.6f, Alcance = 8f, Sombra = true }],
                Sondas =
                [
                    new SondaPrtCena { Nome = "porta_azul", X = 0.0f, Y = 1.4f, Z = 0.0f, Raio = 4.5f, UsaRebote = true, UsaAo = true },
                    new SondaPrtCena { Nome = "fundo_sem_ao", X = -2.0f, Y = 1.4f, Z = 1.0f, Raio = 3.0f, UsaRebote = false, UsaAo = false }
                ]
            };
            Ps2Cena.Salvar(tmp, [sala]);
            ResultadoBakePrtPs2 bake = Ps2RealismoEngine.AssarIluminacaoPrtRaytracing(tmp, raiosHemisferio: 16);
            Assert.Equal(2, bake.SondasGeradas);
            Assert.Equal(2, bake.SondasManuais);
            Assert.Equal(0, bake.SondasAuto);
            Assert.Equal(0, bake.BloqueadoresUsados);

            List<SondaPrtAssada> assadas = Ps2RealismoEngine.LerSondasAssadas(tmp);
            Assert.Equal(2, assadas.Count);
            Assert.Equal("porta_azul", assadas[0].Nome);
            Assert.True(assadas[0].Manual);
            Assert.Equal(4.5f, assadas[0].Raio, 2);
            Assert.Equal(1.0f, assadas[1].AoMedio, 3);

            string lua = Ps2Cena.Lua([sala], ["vidro"], null, assadas);
            Assert.Contains("ps2.prt_limpar()", lua, StringComparison.Ordinal);
            Assert.Contains("ps2.prt_sonda(", lua, StringComparison.Ordinal);
            Assert.Contains("ps2.objeto_gi(oid, false)", lua, StringComparison.Ordinal);
            Assert.Contains("abafa_som", lua, StringComparison.Ordinal);
            Assert.Contains("mat_gs=parede_umida_noir", lua, StringComparison.Ordinal);

            sala.Objetos[0].BloqueiaRaio = true;
            Ps2Cena.Salvar(tmp, [sala]);
            ResultadoBakePrtPs2 bakeBloq = Ps2RealismoEngine.AssarIluminacaoPrtRaytracing(tmp, raiosHemisferio: 16);
            Assert.Equal(1, bakeBloq.BloqueadoresUsados);
            List<SondaPrtAssada> assadasBloq = Ps2RealismoEngine.LerSondasAssadas(tmp);
            Assert.True(assadasBloq[0].AoMedio < assadas[0].AoMedio);
        }
        finally
        {
            Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public void SistemaOperacionalELeitorWavMicrofoneLinuxFuncionamSemCrash()
    {
        string? inexistente = SistemaOperacional.EncontrarExecutavelNoPath("__executavel_que_nao_existe_vektor__");
        Assert.Null(inexistente);

        short[] pcmOrig = SoundSynth.Generate("blip");
        byte[] wav = MainWindow.MakeWav(pcmOrig, SoundSynth.Rate);
        short[] lido = GravadorMicrofone.LerWavPcm16(wav);
        Assert.Equal(pcmOrig.Length, lido.Length);
        Assert.Equal(pcmOrig[0], lido[0]);
        Assert.False(string.IsNullOrWhiteSpace(EngineConfig.ObterDuckStationPadrao()));
    }

    [AvaloniaFact]
    public void CapturarProvasVisuaisCockpitEStudio()
    {
        string repo = WorkspaceLocator.FindRoot() ?? throw new InvalidOperationException("Raiz do repositório ausente.");
        string pastaDestino = Environment.GetEnvironmentVariable("VEKTOR_PROVAS_DIR")
            ?? Path.Combine(Path.GetTempPath(), "vektor_provas_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pastaDestino);

        string ps1Proj = CliContractsTests.CopyGameProjectToTemp();
        string tempRoot = Path.GetFullPath(Path.Combine(ps1Proj, "..", ".."));
        string ps2Proj = Path.Combine(tempRoot, "projects_ps2", "CidadeNoirPS2");
        Directory.CreateDirectory(ps2Proj);
        File.WriteAllText(Path.Combine(ps2Proj, "ps2projeto.json"), "{ \"nome\": \"CidadeNoirPS2\", \"desenho\": \"vu1\", \"tela\": \"16\", \"texturas\": \"auto\", \"recorte\": \"vu1\" }");
        string cuboNome = Ps2Primitivas.Criar(ps2Proj, Ps2Primitivas.Nomes[0], "poste");
        File.WriteAllText(
            Path.Combine(ps2Proj, "cena.json"),
            $"[ {{ \"nome\": \"beco_chuvoso\", \"objetos\": [ {{ \"modelo\": \"{cuboNome}\", \"x\": 0.0, \"y\": 0.0, \"z\": 0.0, \"escala\": 1.0, \"colide\": true, \"recebeGi\": true, \"bloqueiaRaio\": true, \"abafaSom\": false, \"materialGs\": \"parede_umida_noir\", \"blinnForca\": 0.85, \"blinnBrilho\": 48, \"bumpForca\": 0.75 }} ], \"luzes\": [ {{ \"x\": 2.0, \"y\": 3.0, \"z\": -1.0, \"r\": 1.0, \"g\": 0.85, \"b\": 0.6, \"alcance\": 9.0, \"sombra\": true }} ], \"sondas\": [ {{ \"nome\": \"entrada_beco\", \"x\": 0.0, \"y\": 1.4, \"z\": 0.0, \"raio\": 6.0, \"usaRebote\": true, \"usaAo\": true }}, {{ \"nome\": \"esquina_poste\", \"x\": 2.2, \"y\": 1.4, \"z\": -1.2, \"raio\": 5.0, \"usaRebote\": true, \"usaAo\": true }} ], \"portas\": [] }} ]");

        string oldCwd = Directory.GetCurrentDirectory();
        try
        {
            Directory.SetCurrentDirectory(tempRoot);
            ProjectContext.SetProject(ps1Proj);

            // 1. Tela Inicial
            var vmInicio = new InicioViewModel(tempRoot, EngineConfig.Load(), somente: null);
            var wInicio = new InicioWindow { DataContext = vmInicio, Width = 920, Height = 740 };
            wInicio.Show();
            string p1 = SalvarCaptura(wInicio, pastaDestino, "01_inicio_studio.png");
            wInicio.Close();

            // 2 & 3. PS1 Studio — Cockpit (Manual + IA) e Mapa da VRAM
            var wPs1 = new MainWindow { Width = 1360, Height = 860 };
            wPs1.Show();
            Pumps(10);
            if (wPs1.FindControl<TabControl>("MainTabControl") is { } mt && wPs1.FindControl<TabItem>("EtapaProjeto") is { } ep)
                mt.SelectedItem = ep;
            Pumps(4);
            if (wPs1.FindControl<TabControl>("EtapaProjetoSubTabs") is { } subPs1 && wPs1.FindControl<TabItem>("CockpitPs1Tab") is { } cp1)
                subPs1.SelectedItem = cp1;
            wPs1.CockpitPainel?.Atualizar();
            string p2 = SalvarCaptura(wPs1, pastaDestino, "02_ps1_cockpit_manual_ia.png");

            if (wPs1.FindControl<TabItem>("EtapaTestar") is { } et) et.IsSelected = true;
            if (wPs1.FindControl<TabItem>("VramTab") is { } vt) vt.IsSelected = true;
            string p3 = SalvarCaptura(wPs1, pastaDestino, "03_ps1_vram_mapa.png");
            wPs1.Close();

            // 4 & 5. PS2 Studio — Cockpit & Realismo (com GI PRT + VTPK + Mapa 4 MB GS gerados ao vivo!) e Hardware
            Ps2RealismoEngine.AssarIluminacaoPrtRaytracing(ps2Proj, raiosHemisferio: 24);
            Ps2RealismoEngine.CompilarVktPak(ps2Proj);
            RelatorioVramGs4Mb relVram = Ps2RealismoEngine.EmpacotarVramGs4Mb(ps2Proj);
            Ps2RealismoEngine.RenderizarMapaVramPng(relVram, Path.Combine(ps2Proj, "build", "mapa_vram_gs_4mb.png"));

            var wPs2 = new Ps2Window(ps2Proj, new Ps2Ferramentas(repo)) { Width = 1360, Height = 900, PerguntarAoFechar = false };
            wPs2.Show();
            Pumps(10);
            if (wPs2.FindControl<TabControl>("Abas") is { } abas && wPs2.FindControl<TabItem>("AbaProjeto") is { } ap)
                abas.SelectedItem = ap;
            if (wPs2.FindControl<TabItem>("AbaCockpitPs2") is { } cp2) cp2.IsSelected = true;
            wPs2.CockpitPanel?.Atualizar();
            if (wPs2.CockpitPanel?.FindControl<Button>("Ps2BtnBakePrt") is { } btnBake)
                btnBake.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            string p4 = SalvarCaptura(wPs2, pastaDestino, "04_ps2_cockpit_realismo_prt_vtpk.png");

            if (wPs2.CockpitPanel is { } pnlRealismo)
            {
                pnlRealismo.ScrollPrincipal.Offset = new Vector(0, 560);
            }
            string p8 = SalvarCaptura(wPs2, pastaDestino, "08_ps2_estudio_realismo_raytracing_vram4mb.png");

            if (wPs2.FindControl<TabControl>("Abas") is { } abas2 && wPs2.FindControl<TabItem>("AbaTestar") is { } at2)
                abas2.SelectedItem = at2;
            if (wPs2.FindControl<TabControl>("AbasTestar") is { } subT && wPs2.FindControl<TabItem>("AbaHardware") is { } ah)
                subT.SelectedItem = ah;
            string p5 = SalvarCaptura(wPs2, pastaDestino, "05_ps2_hardware_vram.png");

            // 10. PS2 Studio — Aba 🗺 Mundo → 🏠 Cena com Sondas PRT Manuais abertas e seção visível
            if (wPs2.FindControl<TabControl>("Abas") is { } abasMundo && wPs2.FindControl<TabItem>("AbaMundo") is { } am)
                abasMundo.SelectedItem = am;
            Pumps(4);
            if (wPs2.FindControl<TabControl>("AbasMundo") is { } subMundo && wPs2.FindControl<TabItem>("AbaCena") is { } ac)
                subMundo.SelectedItem = ac;
            Pumps(8);
            if (wPs2.FindControl<Ps2CenaPanel>("CenaPanel") is { } cenaPnl)
            {
                if (cenaPnl.FindControl<Avalonia.Controls.Primitives.ToggleButton>("CenaSecaoSondasAbre") is { } togSondas)
                    togSondas.IsChecked = true;
                if (cenaPnl.FindControl<Avalonia.Controls.Primitives.ToggleButton>("CenaSecaoObjetosAbre") is { } togObj)
                    togObj.IsChecked = false;
                if (cenaPnl.FindControl<Avalonia.Controls.Primitives.ToggleButton>("CenaSecaoConferirAbre") is { } togConf)
                    togConf.IsChecked = false;
                if (cenaPnl.FindControl<Button>("AssarGiPrtBotao") is { } btnAssar)
                    btnAssar.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Pumps(8);
                if (cenaPnl.FindControl<ScrollViewer>("CenaScroll") is { } scCena)
                    scCena.Offset = new Vector(0, 420);
                Pumps(6);
            }
            string p10 = SalvarCaptura(wPs2, pastaDestino, "10_ps2_cena_sondas_prt_manuais.png");

            // 11. PS2 Studio — Aba 🏠 Cena com objeto selecionado e painel Blinn-Phong + Bump Mapping visível
            if (wPs2.FindControl<Ps2CenaPanel>("CenaPanel") is { } cenaBlinn && cenaBlinn.DataContext is Ps2CenaViewModel vmCena)
            {
                if (cenaBlinn.FindControl<Avalonia.Controls.Primitives.ToggleButton>("CenaSecaoObjetosAbre") is { } togObj2)
                    togObj2.IsChecked = true;
                if (cenaBlinn.FindControl<Avalonia.Controls.Primitives.ToggleButton>("CenaSecaoSondasAbre") is { } togSondas2)
                    togSondas2.IsChecked = false;
                if (vmCena.Instancias.Count > 0) vmCena.InstanciaIndex = 0;
                if (cenaBlinn.FindControl<Button>("GerarBlinnBumpBotao") is { } btnBb)
                    btnBb.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Pumps(8);
                if (cenaBlinn.FindControl<ScrollViewer>("CenaScroll") is { } scCena2)
                    scCena2.Offset = new Vector(0, 260);
                Pumps(6);
            }
            string p11 = SalvarCaptura(wPs2, pastaDestino, "11_ps2_cena_blinn_bump.png");

            // 12. PS2 Studio — Aba 🧱 Modelos 3D → 📐 Criar e otimizar (Modelos padrão + Conversor Low-Poly)
            if (wPs2.FindControl<TabControl>("Abas") is { } abasMod && wPs2.FindControl<TabItem>("AbaModelos") is { } amod)
                abasMod.SelectedItem = amod;
            Pumps(4);
            if (wPs2.FindControl<TabControl>("AbasModelos") is { } subMod && wPs2.FindControl<TabItem>("AbaCriarOtimizar") is { } aco)
                subMod.SelectedItem = aco;
            Pumps(10);
            string p12 = SalvarCaptura(wPs2, pastaDestino, "12_ps2_modelagem_lowpoly_padrao.png");
            wPs2.Close();

            foreach (string png in new[] { p1, p2, p3, p4, p5, p8, p10, p11, p12 })
            {
                Assert.True(File.Exists(png), $"Captura não gerada: {png}");
                Assert.True(new FileInfo(png).Length > 20_000, $"Captura vazia ou truncada: {png}");
            }
        }
        finally
        {
            Directory.SetCurrentDirectory(oldCwd);
        }
    }

    [Fact]
    public void AbafaSomPonderadoGeraLuaERoundTrip()
    {
        var sala = new SalaCena
        {
            Nome = "corredor_acustico",
            Objetos =
            [
                new ObjetoCena { Modelo = "parede", X = 0f, Y = 0f, Z = 2f, AbafaSom = true, AbafaPeso = 0.35f },
                new ObjetoCena { Modelo = "porta_blindada", X = 2f, Y = 0f, Z = 5f, AbafaSom = true, AbafaPeso = 0.85f },
                new ObjetoCena { Modelo = "tapete", X = 0f, Y = 0f, Z = 0f, AbafaSom = false, Colide = false },
            ]
        };

        string lua = Ps2Cena.Lua([sala], ["parede", "porta_blindada", "tapete"]);
        Assert.Contains("ps2.objeto_abafa_som(oid, true, 0.35)", lua);
        Assert.Contains("ps2.objeto_abafa_som(oid, true, 0.85)", lua);
        Assert.DoesNotContain("-- abafa_som", lua);
        Assert.Contains("do local oid = ps2.objeto(\"parede\"", lua);
        Assert.Contains("ps2.objeto(\"tapete\"", lua);
    }

    [Fact]
    public void NormalMapRealGeraTabelaCPriorizandoNormalExplicito()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "vektor_nm_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            string modA = Path.Combine(tmp, "assets", "ia", "parede");
            string modB = Path.Combine(tmp, "assets", "ia", "metal");
            Directory.CreateDirectory(modA);
            Directory.CreateDirectory(modB);
            File.WriteAllText(Path.Combine(tmp, "cena.json"),
                "[ { \"nome\": \"sala\", \"objetos\": [ { \"modelo\": \"parede\", \"bumpForca\": 0.8 } ] } ]");

            using (var bmp = new SkiaSharp.SKBitmap(8, 8))
            {
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                        bmp.SetPixel(x, y, x < 4 ? new SkiaSharp.SKColor(20, 20, 20) : new SkiaSharp.SKColor(240, 240, 240));
                using var d = SkiaSharp.SKImage.FromBitmap(bmp).Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                using var fs = File.Create(Path.Combine(modA, "textura.png"));
                d.SaveTo(fs);
            }
            using (var bmpN = new SkiaSharp.SKBitmap(4, 4))
            {
                for (int y = 0; y < 4; y++)
                    for (int x = 0; x < 4; x++)
                        bmpN.SetPixel(x, y, new SkiaSharp.SKColor(128, 128, 255));
                using var d = SkiaSharp.SKImage.FromBitmap(bmpN).Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                using var fs = File.Create(Path.Combine(modB, "normal.png"));
                d.SaveTo(fs);
            }

            var (c, quantos, bytes) = Ps2BlinnBump.GerarTabelaNormaisC(tmp, [("parede", modA), ("metal", modB)], 64);
            Assert.Equal(2, quantos);
            Assert.Equal((8 * 8 + 4 * 4) * 3, bytes);
            Assert.Contains("const Ps2NormalIa g_NormaisIa[2]", c);
            Assert.Contains("\"parede\", 8, 8, s_nm0", c);
            Assert.Contains("\"metal\", 4, 4, s_nm1", c);
            Assert.Contains("const int g_NormaisIaCount = 2;", c);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public void Dt446RecorteAlfaFuncionaEmPngGrandeColoridoENaoQuadrado()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "vektor_dt446_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tmp);
            // 300x200 (não quadrado, >256 px) com >300 cores opacas e cantos transparentes (folhagem real!)
            using (var bmp = new SkiaSharp.SKBitmap(300, 200))
            {
                for (int y = 0; y < 200; y++)
                    for (int x = 0; x < 300; x++)
                    {
                        bool folha = (x - 150) * (x - 150) / 8000.0 + (y - 100) * (y - 100) / 4000.0 <= 1.0;
                        bmp.SetPixel(x, y, folha
                            ? new SkiaSharp.SKColor((byte)(30 + (x % 180)), (byte)(90 + (y % 150)), (byte)(20 + ((x + y) % 100)), 255)
                            : new SkiaSharp.SKColor(0, 0, 0, 0));
                    }
                using var d = SkiaSharp.SKImage.FromBitmap(bmp).Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                using var fs = File.Create(Path.Combine(tmp, "textura.png"));
                d.SaveTo(fs);
            }

            var problemas = new List<string>();
            var objAuto = new Ps1Engine.Core.Producao.IaObjeto { Nome = "folha", Textura = "textura.png", Transparencia = "" };
            Ps2Projeto.Ps2Textura? tex8 = Ps2Projeto.TexturaDoObjeto(tmp, objAuto, problemas, modo: "auto");
            Assert.NotNull(tex8);
            Assert.Empty(problemas);
            Assert.Equal(256, tex8!.Lado);
            Assert.Equal(8, tex8.Bits);
            Assert.Equal(0u, tex8.Clut[Ps2Projeto.PosicaoClut(0)] >> 24); // índice 0 transparente (GS alfa 0x00)
            Assert.Equal(0, tex8.Indices[0]); // canto transparente
            Assert.Contains(tex8.Clut, c => (c >> 24) == 0x80u); // pixels opacos com alfa GS 0x80

            // Verifica modo 4 bits preservando entrada 0 transparente
            Ps2Projeto.Ps2Textura? tex4 = Ps2Projeto.TexturaDoObjeto(tmp, objAuto, problemas, modo: "4bits");
            Assert.NotNull(tex4);
            Assert.Equal(4, tex4!.Bits);
            Assert.Equal(0u, tex4.Clut[0] >> 24);
            Assert.Contains(tex4.Clut, c => (c >> 24) == 0x80u);

            List<string> resumo = Ps1Engine.Core.Scene.MaterialConsole.ResumoPs2(tex8, 1234, 8);
            Assert.Contains(resumo, l => l.Contains("Recorte por alfa ativo no GS"));
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public void IaFsmEDialogosRamificadosValidamECompilamLua()
    {
        MaquinaIaPs2 fsm = Ps2IaDialogo.ExemploFsmStealth();
        Assert.Empty(Ps2IaDialogo.ValidarFsm(fsm));
        string luaFsm = Ps2IaDialogo.CompilarFsmLua(fsm);
        Assert.Contains("ps2.som_oclusao", luaFsm);
        Assert.Contains("ps2.sombra_mapa_testar_ponto", luaFsm);
        Assert.Contains("IA_FSM_guarda_noir.passo", luaFsm);

        // Detecta estado inalcançável e destino inexistente
        fsm.Estados.Add(new EstadoIaPs2 { Id = "isolado" });
        fsm.Estados[0].Transicoes.Add(new TransicaoIaPs2 { Condicao = "dist_menor", Valor = 1f, Destino = "fantasma" });
        List<string> errosFsm = Ps2IaDialogo.ValidarFsm(fsm);
        Assert.Contains(errosFsm, e => e.Contains("fantasma"));
        Assert.Contains(errosFsm, e => e.Contains("isolado"));

        ArvoreDialogoPs2 dlg = Ps2IaDialogo.ExemploDialogo();
        Assert.Empty(Ps2IaDialogo.ValidarDialogo(dlg));
        string luaDlg = Ps2IaDialogo.CompilarDialogoLua(dlg);
        Assert.Contains("ps2.dialogo(n.falante, n.texto, n.vel, ops)", luaDlg);
        Assert.Contains("tem_chave_galpao", luaDlg);
        Assert.Contains("DIALOGO_informante.ao_fechar", luaDlg);

        // Detecta limite de 4 escolhas do PS2 (DIALOGO_OPCOES)
        dlg.Nos[0].Escolhas.AddRange([
            new EscolhaDialogoPs2 { Texto = "3", Destino = "fundos" },
            new EscolhaDialogoPs2 { Texto = "4", Destino = "fundos" },
            new EscolhaDialogoPs2 { Texto = "5", Destino = "fundos" },
        ]);
        Assert.Contains(Ps2IaDialogo.ValidarDialogo(dlg), e => e.Contains("máximo do PS2: 4"));
    }

    [Fact]
    public void WorldBakerFatiaChunksPvsHlodEVchk128B()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "vektor_world_baker_" + Guid.NewGuid().ToString("N"));
        try
        {
            // Mundo de teste: 3 chunks ao longo de X — centros em (8, 2, 8), (24, 2, 8), (40, 2, 8)
            // dentro das células (0,0), (1,0) e (2,0) de 16×16m — e uma muralha oclusora gigante em x=15..17.
            var mundo = new Ps1Engine.Core.Scene.SceneMesh { Name = "cidade_teste" };
            foreach (float cx in new[] { 8f, 24f, 40f })
            {
                Ps1Engine.Core.Scene.SceneMesh esf = Ps1Engine.Core.Scene.Primitives.Create("Esfera");
                int baseIdx = mundo.Positions.Count;
                foreach (System.Numerics.Vector3 p in esf.Positions)
                    mundo.Positions.Add(new System.Numerics.Vector3(p.X + cx, p.Y + 2f, p.Z + 8f));
                foreach (Ps1Engine.Core.Scene.MeshTriangle t in esf.Triangles)
                    mundo.Triangles.Add(t with { I0 = t.I0 + baseIdx, I1 = t.I1 + baseIdx, I2 = t.I2 + baseIdx });
            }

            var oclusores = new[]
            {
                new OclusorPvs("muralha_central", new System.Numerics.Vector3(15f, -5f, -20f), new System.Numerics.Vector3(17f, 20f, 40f))
            };

            ResultadoWorldBaker res = Ps2WorldBaker.AssarMundo(
                mundo,
                tmp,
                oclusores,
                new OpcoesWorldBaker
                {
                    TamanhoChunkMetros = 16f,
                    DistanciaVisivelMetros = 80f,
                    DistanciaHlodMetros = 24f,
                    RazaoHlod = 0.25f,
                    MinTriangulosParaHlod = 12,
                    OrcamentoChunkBytes = 512 * 1024
                });

            Assert.Equal(3, res.Chunks.Count);
            Assert.True(File.Exists(res.CaminhoManifestoJson));
            Assert.True(File.Exists(res.CaminhoLuaHelper));

            // PVS: chunk 0 vê a si mesmo, NÃO vê chunk 1 nem chunk 2 por causa da muralha em x=10
            Assert.Contains(0, res.Chunks[0].VisiveisIds);
            Assert.DoesNotContain(1, res.Chunks[0].VisiveisIds);
            Assert.DoesNotContain(2, res.Chunks[0].VisiveisIds);
            // Chunk 1 e chunk 2 enxergam um ao outro (sem oclusor entre x=20 e x=40)
            Assert.Contains(2, res.Chunks[1].VisiveisIds);
            Assert.Contains(1, res.Chunks[2].VisiveisIds);
            Assert.True(res.ParesBloqueados >= 2);
            Assert.True(res.ParesVisiveis >= 1);

            // HLOD reduziu a contagem de triângulos em todos os chunks
            Assert.True(res.TriangulosTotalHlod < res.TriangulosEntrada);
            Assert.True(res.ReducaoHlodPercentual > 20.0);

            // Valida cada .vchk (alinhamento 128B, QWC 16B, CRC32 IEEE) e rejeita corrupção
            foreach (ChunkAssadoPs2 c in res.Chunks)
            {
                string arq = Path.Combine(tmp, c.ArquivoVchk);
                byte[] bytes = File.ReadAllBytes(arq);
                Assert.Equal(0, bytes.Length % 128);
                (bool ok, string diag) = Ps2WorldBaker.ValidarChunkVchk(bytes);
                Assert.True(ok, diag);

                bytes[^1] ^= 0x5A;
                (bool okCorr, _) = Ps2WorldBaker.ValidarChunkVchk(bytes);
                Assert.False(okCorr);
            }

            string lua = File.ReadAllText(res.CaminhoLuaHelper);
            Assert.Contains("StreamingPvs.consultar(px, pz)", lua, StringComparison.Ordinal);
            Assert.Contains("chunk_0_0.vchk", lua, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public void Ps2AcessibilidadeEQolControlesCheckpoint()
    {
        var cfg = Ps1Engine.Core.Input.ControlsFile.Defaults();
        Assert.Empty(Ps2Controles.Validar(cfg));
        Assert.Equal("x", Ps2Controles.BotaoParaPs2("XIS"));
        Assert.Equal("bola", Ps2Controles.BotaoParaPs2("CIRCULO"));
        Assert.Null(Ps2Controles.BotaoParaPs2("BOTAO_INEXISTENTE"));

        string lua = Ps2Controles.GerarLua(cfg, inverterY: true, expoenteCurva: 1.8f);
        Assert.Contains("inverter_y = true", lua, StringComparison.Ordinal);
        Assert.Contains("curva_exp = 1.80", lua, StringComparison.Ordinal);
        Assert.Contains("op.cam_inverter", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.curva_analogico(", lua, StringComparison.Ordinal);
        Assert.Contains("Controles.acao(nome)", lua, StringComparison.Ordinal);

        // Valida rejeição de botão inválido e zona morta exagerada
        cfg.Bindings["CUSTOM"] = ["TURBO_INVALIDO"];
        cfg.Analog.DeadzonePercent = 85;
        List<string> erros = Ps2Controles.Validar(cfg);
        Assert.Contains(erros, e => e.Contains("TURBO_INVALIDO", StringComparison.Ordinal));
        Assert.Contains(erros, e => e.Contains("85%", StringComparison.Ordinal));
    }
}
