using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Ps1Engine.Core.Ps2;
using Ps1Engine.Studio.ViewModels;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps2Engine.Tests;

/// <summary>
/// HE16 (22/11/2026): o modo de sala do RenderWare no Studio (<see cref="Ps2RwSala"/>): o json de ida e volta, os nomes 8.3
/// do disco, o orçamento pela conta do rw.c (a arena de 4 MB e os 256 KB de VRAM), o Lua gerado rodado no Lua do PC com
/// um <c>ps2</c> de mentira, o salvar (disco/RW, json e Lua), o ps1cli --de e a tela do Studio (com as duas fotos).
/// </summary>
[Collection("Ps2")]
public sealed class RwSalaTests : IDisposable
{
    private readonly string _dir;

    public RwSalaTests()
    {
        string raiz = Path.GetTempPath();
        _dir = Path.Combine(raiz, "testes_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static string Fotos => Environment.GetEnvironmentVariable("HE16_FOTOS") is { Length: > 0 } e ? e : "";

    private static string DadosRw => Path.Combine(Raiz.Repo(), "tests", "Ps2Engine.Tests", "dados", "rw_ps2");

    /// <summary>Um mundo (.bsp) só com o cabeçalho: o bloco 0x0B e o struct dele (o formato novo, 64 bytes, sem as propriedades de superfície).</summary>
    private static byte[] BspDeTeste(int triangulos)
    {
        var st = new byte[64];
        BinaryPrimitives.WriteInt32LittleEndian(st, 1); // a raiz é um setor atômico
        BinaryPrimitives.WriteUInt32LittleEndian(st.AsSpan(16), (uint)triangulos);
        BinaryPrimitives.WriteUInt32LittleEndian(st.AsSpan(20), (uint)triangulos * 3);
        var d = new byte[24 + st.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(d, 0x0B);
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(4), 12 + st.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(8), 0x1C02000A);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(12), 0x01);
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(16), st.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(20), 0x1C02000A);
        st.CopyTo(d, 24);
        return d;
    }

    /// <summary>Um projeto com uma parede (.dff de 1 triângulo), um chão (.bsp de 500) e um .txd de 2 texturas, fora do projeto.</summary>
    private (string Proj, Ps2RwSalaDoc Doc) ProjetoDeTeste()
    {
        string proj = Path.Combine(_dir, "Jogo");
        string fora = Path.Combine(_dir, "fora");
        Directory.CreateDirectory(proj);
        Directory.CreateDirectory(fora);
        File.WriteAllBytes(Path.Combine(fora, "parede velha.dff"), RwDffTests.DffDeTeste());
        File.WriteAllBytes(Path.Combine(fora, "chao.bsp"), BspDeTeste(500));
        File.WriteAllBytes(Path.Combine(fora, "tijolos.txd"), RwTxdTests.TxdDeTeste());
        var d = new Ps2RwSalaDoc
        {
            Sala = "porão",
            Texturas = [new Ps2RwTxdSala { Arquivo = Path.Combine(fora, "tijolos.txd") }],
            Modelos =
            [
                new Ps2RwModeloSala { Arquivo = Path.Combine(fora, "chao.bsp") },
                new Ps2RwModeloSala
                {
                    Arquivo = Path.Combine(fora, "parede velha.dff"), X = 1, Y = 0, Z = 2, Sombra = true,
                    Copias = [new Ps2RwCopia { X = -2, Z = 3, Giro = 90 }, new Ps2RwCopia { X = 4.25, Y = 0.5, Z = -1, Giro = 180 }],
                },
            ],
        };
        return (proj, d);
    }

    [Fact]
    public void RwSalaJsonIdaEVolta()
    {
        var (proj, d) = ProjetoDeTeste();
        Ps2RwSala.Nomear(proj, d);
        string json = Ps2RwSala.Serializar(d);
        Ps2RwSalaDoc e = Ps2RwSala.Desserializar(json);
        Assert.Equal(json, Ps2RwSala.Serializar(e));
        Assert.Equal(("porão", "TIJOLOS.TXD", "CHAO.BSP", "PAREDEVE.DFF"), (e.Sala, e.Texturas[0].Disco, e.Modelos[0].Disco, e.Modelos[1].Disco));
        Assert.Equal((4.25, 0.5, -1.0, 180.0), (e.Modelos[1].Copias[1].X, e.Modelos[1].Copias[1].Y, e.Modelos[1].Copias[1].Z, e.Modelos[1].Copias[1].Giro));
        Assert.True(e.Modelos[1].Sombra);
        Assert.Contains("\"copias\"", json, StringComparison.Ordinal);
        Assert.Equal(Path.Combine(proj, "rw_salas", "porão.json"), Ps2RwSala.CaminhoJson(proj, "porão"));
        Assert.Equal("sala_2", Ps2RwSala.NomeArquivo("sala/2"));
    }

    [Fact]
    public void RwSalaNomesDoDiscoSao83()
    {
        var vazio = new Dictionary<string, string>();
        Assert.Equal("CARRO.DFF", Ps2RwSala.NomeDisco(@"C:\x\carro.dff", vazio));
        Assert.Equal("CAMINHAO.BSP", Ps2RwSala.NomeDisco(@"C:\x\caminhão do zé.bsp", vazio));
        Assert.Equal("RW.TXD", Ps2RwSala.NomeDisco(@"C:\x\---.txd", vazio));
        // o mesmo nome de outra fonte: os 2 últimos viram um número; a mesma fonte fica com o nome
        var tomados = new Dictionary<string, string> { ["CASAAZUL.DFF"] = Path.GetFullPath(@"C:\a\casa azul.dff") };
        Assert.Equal("CASAAZ01.DFF", Ps2RwSala.NomeDisco(@"C:\b\casaazul.dff", tomados));
        Assert.Equal("CASAAZUL.DFF", Ps2RwSala.NomeDisco(@"C:\a\casa azul.dff", tomados));
        Assert.Throws<ArgumentException>(() => Ps2RwSala.NomeDisco(@"C:\x\carro.obj", vazio));
        foreach (string ok in new[] { "A.DFF", "ABCDEFGH.BSP", "X_1.TXD" }) Assert.True(Ps2RwSala.NomeDiscoValido(ok), ok);
        foreach (string ruim in new[] { "ABCDEFGHI.DFF", "a.dff", "A B.DFF", "A.OBJ", ".DFF", "A.B.DFF" }) Assert.False(Ps2RwSala.NomeDiscoValido(ruim), ruim);
    }

    [Fact]
    public void RwSalaOrcamentoPelaContaDoRwC()
    {
        // o lado na VRAM (de 8 a 256, a potência de 2 de baixo) e o buffer de 64 de largura no mínimo
        Assert.Equal((8, 8, 64, 128, 256), (Ps2RwSala.Lado(1), Ps2RwSala.Lado(15), Ps2RwSala.Lado(100), Ps2RwSala.Lado(128), Ps2RwSala.Lado(512)));
        Assert.Equal(64L * 8, Ps2RwSala.PalavrasVram(2, 2));
        Assert.Equal(256L * 256, Ps2RwSala.PalavrasVram(256, 256));
        Assert.Equal(64L * 32, Ps2RwSala.PalavrasVram(32, 32));
        Assert.Equal(500, Ps2RwSala.TriangulosBsp(BspDeTeste(500)));
        var (proj, d) = ProjetoDeTeste();
        Ps2RwSala.Nomear(proj, d);
        Ps2RwOrcamento o = Ps2RwSala.Orcamento(proj, d);
        // 501 triângulos x 3 vértices x 96 bytes; 2 texturas de 2x2 e 1x1 (cada uma 64 x 8 palavras de 4 bytes)
        Assert.Equal(501L * 3 * 96, o.RamBytes);
        Assert.Equal(2L * 64 * 8 * 4, o.VramBytes);
        Assert.True(o.RamCompleta && o.VramCompleta && o.Cabe, string.Join("; ", o.Avisos));
        Assert.Equal((2, 2, 2), (o.Modelos, o.Texturas, o.Copias));
        Assert.Contains("RAM da sala (arena)", Ps2RwSala.Texto(o), StringComparison.Ordinal);
        // passou dos limites: a arena (um mundo de 10 mil triângulos = 2,88 MB, dois passam de 4 MB), as cópias e o modelo grande
        File.WriteAllBytes(Path.Combine(_dir, "fora", "grande.bsp"), BspDeTeste(10000));
        File.WriteAllBytes(Path.Combine(_dir, "fora", "demais.bsp"), BspDeTeste(10001));
        d.Modelos.Add(new Ps2RwModeloSala { Arquivo = Path.Combine(_dir, "fora", "grande.bsp") });
        d.Modelos.Add(new Ps2RwModeloSala { Arquivo = Path.Combine(_dir, "fora", "demais.bsp") });
        for (int i = 0; i < 65; i++) d.Modelos[1].Copias.Add(new Ps2RwCopia { X = i });
        Ps2RwSala.Nomear(proj, d);
        o = Ps2RwSala.Orcamento(proj, d);
        Assert.False(o.Cabe);
        Assert.Contains(o.Avisos, a => a.Contains("passa da arena", StringComparison.Ordinal));
        Assert.Contains(o.Avisos, a => a.Contains("10001 triângulos", StringComparison.Ordinal));
        Assert.Contains(o.Avisos, a => a.Contains("67 cópias", StringComparison.Ordinal));
        // o arquivo que não abre: não medido, com o aviso
        d.Modelos.Add(new Ps2RwModeloSala { Arquivo = Path.Combine(_dir, "fora", "nao_existe.dff"), Disco = "NAOEXIST.DFF" });
        o = Ps2RwSala.Orcamento(proj, d);
        Assert.False(o.RamCompleta);
        Assert.Contains(o.Avisos, a => a.Contains("não foi medida", StringComparison.Ordinal));
    }

    [Fact]
    public void RwSalaLuaGeradoRodaNoLuaDoPc()
    {
        var (proj, d) = ProjetoDeTeste();
        Ps2RwSala.Nomear(proj, d);
        var b = new Ps2RwSalaDoc { Sala = "sala \"2\"", Modelos = [new Ps2RwModeloSala { Disco = "FALTA.DFF", X = -1.5 }] };
        string lua = Ps2RwSala.GerarLua([d, b]);
        Assert.Contains("ps2.rw_texturas(\"RW/TIJOLOS.TXD\")", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.rw_modelo(\"RW/PAREDEVE.DFF\", 1, 0, 2)", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.rw_instancias(n, { -2, 0, 3, 1.5708, 4.25, 0.5, -1, 3.1416 })", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.rw_sombra(n, true)", lua, StringComparison.Ordinal);
        Assert.EndsWith("return M\n", lua, StringComparison.Ordinal);
        string? exe = Ps2Oclusao.LuaPc(Raiz.Repo());
        Assert.True(exe != null, "o Lua do PC (tools/ps2/lua_pc) não está no repositório");
        // o módulo como o Studio junta (uma função que o require chama) e um ps2 de mentira que anota as chamadas
        string teste = "local chamadas, proximo = {}, 0\n"
            + "local function anota(s) chamadas[#chamadas + 1] = s end\n"
            + "ps2 = {\n"
            + "  rw_texturas = function(c) anota('tex ' .. c) return 2, 0 end,\n"
            + "  rw_modelo = function(c, x, y, z) anota('mod ' .. c .. ' ' .. x .. ' ' .. y .. ' ' .. z)\n"
            + "    if c == 'RW/FALTA.DFF' then return nil, 'nao achei' end\n    proximo = proximo + 1\n    return proximo end,\n"
            + "  rw_instancias = function(n, t) anota('inst ' .. n .. ' ' .. table.concat(t, ' ')) return true end,\n"
            + "  rw_sombra = function(n, l) anota('sombra ' .. n .. ' ' .. tostring(l)) return true end }\n"
            + "local rw = (function(...)\n" + lua + "end)()\n"
            + "local nada = rw.montar('cozinha')\nlocal tem = rw.montar('porão')\n"
            + "print(tem, nada, rw.num['CHAO.BSP'], rw.num['PAREDEVE.DFF'], #rw.erros)\n"
            + "print(rw.montar('sala \"2\"'), #rw.erros, rw.erros[1])\n"
            + "for _, c in ipairs(chamadas) do print(c) end\n";
        string arq = Path.Combine(_dir, "teste_rw.lua");
        File.WriteAllText(arq, teste, new UTF8Encoding(false));
        var psi = new ProcessStartInfo(exe!) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        psi.ArgumentList.Add(arq);
        using Process p = Process.Start(psi)!;
        string saida = p.StandardOutput.ReadToEnd().Replace("\r", "", StringComparison.Ordinal), erro = p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.True(p.ExitCode == 0, erro);
        string[] l = saida.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("true\tfalse\t1\t2\t0", l[0]);
        Assert.Equal("true\t1\tRW/FALTA.DFF: nao achei", l[1]);
        // a ordem: o .txd antes dos modelos; as cópias e a sombra do modelo 2
        Assert.Equal("tex RW/TIJOLOS.TXD", l[2]);
        Assert.Equal("mod RW/CHAO.BSP 0 0 0", l[3]);
        Assert.Equal("mod RW/PAREDEVE.DFF 1 0 2", l[4]);
        Assert.Equal("inst 2 -2 0 3 1.5708 4.25 0.5 -1 3.1416", l[5]);
        Assert.Equal("sombra 2 true", l[6]);
        Assert.Equal("mod RW/FALTA.DFF -1.5 0 0", l[7]);
        Assert.Equal(8, l.Length);
    }

    [Fact]
    public void RwSalaSalvarCopiaParaODiscoEGravaOJsonEOLua()
    {
        var (proj, d) = ProjetoDeTeste();
        Ps2RwSalaResultado r = Ps2RwSala.Salvar(proj, d);
        string rw = Path.Combine(proj, "disco", "RW");
        Assert.Equal("CHAO.BSP PAREDEVE.DFF TIJOLOS.TXD", string.Join(' ', Directory.GetFiles(rw).Select(Path.GetFileName).Order(StringComparer.Ordinal)));
        Assert.Equal(RwDffTests.DffDeTeste(), File.ReadAllBytes(Path.Combine(rw, "PAREDEVE.DFF")));
        Assert.Equal(3, r.Copiados.Count);
        Assert.Equal(Ps2RwSala.Serializar(d), Ps2RwSala.Serializar(Ps2RwSala.Ler(r.Json)));
        string lua = File.ReadAllText(Path.Combine(proj, "scripts", "rw_gerado.lua"));
        Assert.Contains("M.salas[\"porão\"]", lua, StringComparison.Ordinal);
        // a 2ª sala usa a mesma parede (o mesmo nome no disco) e um chão de outra pasta com o mesmo nome (ganha outro nome)
        string outra = Path.Combine(_dir, "outra");
        Directory.CreateDirectory(outra);
        File.WriteAllBytes(Path.Combine(outra, "chao.bsp"), BspDeTeste(7));
        var e = new Ps2RwSalaDoc
        {
            Sala = "sotao",
            Modelos = [new Ps2RwModeloSala { Arquivo = d.Modelos[1].Arquivo }, new Ps2RwModeloSala { Arquivo = Path.Combine(outra, "chao.bsp") }],
        };
        Ps2RwSala.Salvar(proj, e);
        Assert.Equal(("PAREDEVE.DFF", "CHAO01.BSP"), (e.Modelos[0].Disco, e.Modelos[1].Disco));
        lua = File.ReadAllText(Path.Combine(proj, "scripts", "rw_gerado.lua"));
        Assert.Contains("M.salas[\"sotao\"]", lua, StringComparison.Ordinal);
        Assert.Contains("M.salas[\"porão\"]", lua, StringComparison.Ordinal);
        // sem a fonte, a cópia do disco basta; sem as duas, o salvar recusa sem gravar nada
        File.Delete(Path.Combine(outra, "chao.bsp"));
        Ps2RwSala.Salvar(proj, e);
        e.Modelos.Add(new Ps2RwModeloSala { Arquivo = Path.Combine(outra, "sumiu.dff") });
        string antes = File.ReadAllText(Ps2RwSala.CaminhoJson(proj, "sotao"));
        Assert.Throws<FileNotFoundException>(() => Ps2RwSala.Salvar(proj, e));
        Assert.Equal(antes, File.ReadAllText(Ps2RwSala.CaminhoJson(proj, "sotao")));
    }

    [Fact]
    public void RwSalaPs1cliRefazDoJson()
    {
        var (proj, d) = ProjetoDeTeste();
        Ps2RwSala.Nomear(proj, d);
        Ps2RwSala.Gravar(Ps2RwSala.CaminhoJson(proj, d.Sala), d);
        int saida = Ps1Engine.Cli.Program.Main(["ps2", "rw-sala", proj, "--de", "rw_salas/porão.json"]);
        Assert.Equal(0, saida);
        Assert.True(File.Exists(Path.Combine(proj, "disco", "RW", "PAREDEVE.DFF")));
        Assert.Contains("ps2.rw_modelo(\"RW/CHAO.BSP\"", File.ReadAllText(Path.Combine(proj, "scripts", "rw_gerado.lua")), StringComparison.Ordinal);
        Assert.Equal(1, Ps1Engine.Cli.Program.Main(["ps2", "rw-sala", proj, "--de", "rw_salas/naoexiste.json"]));
        Assert.Equal(2, Ps1Engine.Cli.Program.Main(["ps2", "rw-sala", proj]));
    }

    /// <summary>A foto do que o Studio já tinha de RenderWare: o .dff importado como objeto na aba 🧱 Modelos 3D.</summary>
    [AvaloniaFact]
    public void RwSalaFotoDaAbaModelosComODff()
    {
        var f = new Ps2Ferramentas(Raiz.Repo());
        string p = Ps2Projeto.Criar(f, _dir, "JogoRw");
        string dff = Path.Combine(_dir, "parede.dff");
        File.WriteAllBytes(dff, RwDffTests.DffDeTeste());
        Ps2Importacao imp = Ps2Importar.Dff(p, dff, "parede");
        var w = new Ps2Window(p, f) { Width = 1400, Height = 860 };
        w.Show();
        w.FindControl<TabItem>("AbaModelos")!.IsSelected = true;
        var painel = w.FindControl<Ps2ModelosPanel>("ModelosPanel")!;
        ((Ps2ProjetoViewModel)w.DataContext!).AtualizarConteudo();
        painel.Escolher(Path.GetFileName(imp.Pasta));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.NotNull(painel.Aberto);
        if (Fotos.Length > 0) w.CaptureRenderedFrame()?.Save(Path.Combine(Fotos, "antes_rw.png"));
        w.Close();
    }

    /// <summary>A tela nova: os arquivos de teste do repositório (o personagem.dff e um .txd do librw) numa sala, as cópias pelo clique na vista e o salvar.</summary>
    [AvaloniaFact]
    public void RwSalaTelaDoStudioMontaESalva()
    {
        var f = new Ps2Ferramentas(Raiz.Repo());
        string p = Ps2Projeto.Criar(f, _dir, "JogoRwSala");
        string parede = Path.Combine(_dir, "parede.dff");
        File.WriteAllBytes(parede, RwDffTests.DffDeTeste());
        var w = new Ps2Window(p, f) { Width = 1400, Height = 860 };
        w.Show();
        var cena = w.GetLogicalDescendants().OfType<Ps2CenaPanel>().First();
        var vm = Assert.IsType<Ps2RwSalaViewModel>(cena.FindControl<Ps2RwSalaPanel>("RwSalaPanel")!.DataContext);
        w.FindControl<TabItem>("AbaMundo")!.IsSelected = true;
        w.GetLogicalDescendants().OfType<TabItem>().First(t => Equals(t.Header, "🏠 Cena")).IsSelected = true;
        cena.FindControl<TabItem>("AbaRwSala")!.IsSelected = true;
        vm.Sala = "deposito";
        vm.Adicionar(Path.Combine(DadosRw, "pal8_64x64.txd"));
        vm.Adicionar(Path.Combine(DadosRw, "personagem.dff"));
        vm.Adicionar(parede);
        Assert.Equal(2, vm.Modelos.Count);
        Assert.Single(vm.Texturas);
        // o personagem: a posição pelo Shift + clique; a parede: 4 cópias pelo clique, a última girada
        vm.ModeloIndex = 0;
        vm.CliqueVista(-3, 2, true);
        Assert.Equal((-3.0, 2.0), (vm.Doc.Modelos[0].X, vm.Doc.Modelos[0].Z));
        vm.Sombra = true;
        vm.ModeloIndex = 1;
        foreach (var (x, z) in new[] { (2.0, -2.0), (4.0, -2.0), (6.0, -2.0), (4.0, 3.0) }) vm.CliqueVista(x, z, false);
        vm.CopiaGiro = 90;
        Assert.Equal(4, vm.Doc.Modelos[1].Copias.Count);
        Assert.Equal(90, vm.Doc.Modelos[1].Copias[3].Giro);
        Assert.Equal(5, vm.Pontos.Count);
        vm.Salvar();
        Assert.StartsWith("💾", vm.Status, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(p, "rw_salas", "deposito.json")));
        Assert.True(File.Exists(Path.Combine(p, "disco", "RW", "PERSONAG.DFF")));
        Assert.True(File.Exists(Path.Combine(p, "disco", "RW", "PAL8_64X.TXD")));
        string lua = File.ReadAllText(Path.Combine(p, "scripts", "rw_gerado.lua"));
        Assert.Contains("ps2.rw_modelo(\"RW/PERSONAG.DFF\", -3, 0, 2)", lua, StringComparison.Ordinal);
        Assert.Contains("ps2.rw_instancias(n, { 2, 0, -2, 0, 4, 0, -2, 0, 6, 0, -2, 0, 4, 0, 3, 1.5708 })", lua, StringComparison.Ordinal);
        Assert.Contains("RAM da sala (arena)", vm.Orcamento, StringComparison.Ordinal);
        // reabrir a sala lê o json de volta
        vm.Abrir("deposito");
        Assert.Equal(4, vm.Doc.Modelos[1].Copias.Count);
        Assert.Contains("deposito", vm.Salas);
        vm.ModeloIndex = 1;
        vm.CopiaIndex = 3;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        if (Fotos.Length > 0) w.CaptureRenderedFrame()?.Save(Path.Combine(Fotos, "depois_rw.png"));
        // a coluna rolada até o fim: o orçamento e o salvar
        cena.FindControl<Ps2RwSalaPanel>("RwSalaPanel")!.GetLogicalDescendants().OfType<ScrollViewer>().First().ScrollToEnd();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        if (Fotos.Length > 0) w.CaptureRenderedFrame()?.Save(Path.Combine(Fotos, "depois_rw_orcamento.png"));
        w.Close();
    }
}
