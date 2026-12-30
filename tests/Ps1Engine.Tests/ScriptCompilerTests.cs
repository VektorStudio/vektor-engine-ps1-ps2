using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Studio;
using Xunit;

namespace Ps1Engine.Tests;

/// <summary>
/// Linguagem de eventos (eventos.ps1s) → bytecode da VM do PS1: os "quando", as instruções, os saltos do se/senao/fim,
/// os erros com linha, o C gerado e o editor do Studio. O comportamento no console é o VMTEST do emulador.
/// </summary>
[Collection("Studio")]
public sealed class ScriptCompilerTests : IDisposable
{
    private readonly string _project;
    private readonly string _oldCwd;

    public ScriptCompilerTests()
    {
        _project = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(_project, "..", ".."));
        _oldCwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(root);
        File.WriteAllText(Path.Combine(root, "config.ini"), "[Project]\nlast_project_path = " + _project + "\n");
        ProjectContext.SetProject(_project);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(_oldCwd);
        try
        {
            CliContractsTests.DeleteTempProject(_project);
        }
        catch (IOException)
        {
            // pasta temporária
        }
    }

    [Fact]
    public void CompilesHandlersInstructionsAndJumps()
    {
        CompiledScript s = ScriptCompiler.Compile("""
            # comentário
            quando entrar_sala 2
              se_flag 1
                parar
              fim
              ligar_flag 1
              mensagem "OLA" | "MUNDO"
              esperar 30
              som sino
            quando sinal 99
              se_item 3
                dar_item 4
              senao
                ligar_flag 28
              fim
              emitir 98
              teleportar 1.5 -2
              clarear 20
            """);
        Assert.True(s.Ok, string.Join("; ", s.Errors));
        Assert.Equal(2, s.Handlers.Count);
        Assert.Equal((ScriptEvent.EntrarSala, 2, 0), (s.Handlers[0].Event, s.Handlers[0].Arg, s.Handlers[0].Offset));
        Assert.Equal(ScriptEvent.Sinal, s.Handlers[1].Event);
        Assert.Equal(["OLA", "MUNDO", "SINO"], s.Strings);
        byte[] c = s.Code;
        // se_flag 1 → salto (para depois do "fim") quando a flag está desligada
        Assert.Equal((byte)ScriptOp.PularSeNaoFlag, c[0]);
        Assert.Equal(1, c[1]);
        int target = c[2] | c[3] << 8;
        Assert.Equal((byte)ScriptOp.Fim, c[4]);         // parar
        Assert.Equal(5, target);                        // o "fim" do bloco
        Assert.Equal((byte)ScriptOp.LigarFlag, c[5]);
        Assert.Equal((byte)ScriptOp.Mensagem, c[7]);
        Assert.Equal(2, c[8]);
        // o primeiro "quando" acaba com Fim antes do segundo começar
        Assert.Equal((byte)ScriptOp.Fim, c[s.Handlers[1].Offset - 1]);
        // se/senao: o "se" falso pula para o senao; o fim do "se" pula por cima do senao
        int h2 = s.Handlers[1].Offset;
        Assert.Equal((byte)ScriptOp.PularSeNaoItem, c[h2]);
        int elseAt = c[h2 + 2] | c[h2 + 3] << 8;
        Assert.Equal((byte)ScriptOp.DarItem, c[h2 + 4]);
        Assert.Equal((byte)ScriptOp.Pular, c[h2 + 6]);
        Assert.Equal(h2 + 9, elseAt);
        Assert.Equal((byte)ScriptOp.LigarFlag, c[elseAt]);
        int after = c[h2 + 7] | c[h2 + 8] << 8;
        Assert.Equal((byte)ScriptOp.Emitir, c[after]);
        // teleportar em unidades (1 m = 1024), 32 bits
        int tp = Array.IndexOf(c, (byte)ScriptOp.Teleportar, after);
        Assert.Equal(1536, BitConverter.ToInt32(c, tp + 1));
        Assert.Equal(-2048, BitConverter.ToInt32(c, tp + 5));
        Assert.Equal((byte)ScriptOp.Escurecer, c[tp + 9]);
        Assert.Equal(-20, (short)(c[tp + 10] | c[tp + 11] << 8)); // clarear = escurecer negativo

        string code = ScriptCompiler.Codegen(s);
        Assert.Contains("const uint32_t g_ScriptHandlerCount = 2;", code, StringComparison.Ordinal);
        Assert.Contains("{ 2, 2, 0 }, /* linha 2 */", code, StringComparison.Ordinal);
        Assert.Contains("\"MUNDO\",", code, StringComparison.Ordinal);
    }

    [Fact]
    public void AreasDeEventoViramATabelaEOsQuando()
    {
        // P34: "area N sala R x0 z0 x1 z1 [cada Q] [uma_vez]" (metros) e os quando entrar_area/ficar_area/sair_area N
        CompiledScript s = ScriptCompiler.Compile("""
            area 1 sala 5 0 0 2 2 cada 4
            area 2 sala 5 6 2 4 0 uma_vez
            quando entrar_area 1
              ligar_flag 1
            quando ficar_area 1
              ligar_flag 2
            quando sair_area 1
              ligar_flag 3
            """);
        Assert.True(s.Ok, string.Join("; ", s.Errors));
        Assert.Equal([ScriptEvent.AreaEntrar, ScriptEvent.AreaFicar, ScriptEvent.AreaSair], s.Handlers.Select(h => h.Event).ToArray());
        Assert.All(s.Handlers, h => Assert.Equal(1, h.Arg));
        Assert.Equal(2, s.Areas.Count);
        Assert.Equal((1, 5, 0, 0, 2048, 2048, 4, false), (s.Areas[0].Id, s.Areas[0].Room, s.Areas[0].X0, s.Areas[0].Z0, s.Areas[0].X1, s.Areas[0].Z1, s.Areas[0].Cada, s.Areas[0].UmaVez));
        // os cantos em qualquer ordem viram o menor e o maior; o "uma vez" e o cada padrão (30)
        Assert.Equal((4096, 0, 6144, 2048, 30, true), (s.Areas[1].X0, s.Areas[1].Z0, s.Areas[1].X1, s.Areas[1].Z1, s.Areas[1].Cada, s.Areas[1].UmaVez));
        string c = ScriptCompiler.Codegen(s);
        Assert.Contains("const ScriptArea g_ScriptAreas[2] = {", c, StringComparison.Ordinal);
        Assert.Contains("{ .id = 1, .room = 5, .x0 = 0, .z0 = 0, .x1 = 2048, .z1 = 2048, .cada = 4, .uma_vez = 0 }", c, StringComparison.Ordinal);
        Assert.Contains("const uint32_t g_ScriptAreaCount = 2;", c, StringComparison.Ordinal);
        // sem áreas, a tabela não sai (as engines antigas não têm o tipo ScriptArea)
        Assert.DoesNotContain("g_ScriptAreas", ScriptCompiler.Codegen(ScriptCompiler.Compile("quando inicio\n  ligar_flag 1\n")), StringComparison.Ordinal);
        // erros: a área repetida, sem a sala, o cada fora da faixa
        Assert.False(ScriptCompiler.Compile("area 1 sala 5 0 0 1 1\narea 1 sala 5 0 0 1 1\n").Ok);
        Assert.False(ScriptCompiler.Compile("area 1 5 0 0 1 1\n").Ok);
        Assert.False(ScriptCompiler.Compile("area 1 sala 5 0 0 1 1 cada 0\n").Ok);
    }

    [Fact]
    public void InteragirComASala()
    {
        // 25/10: "quando interagir SALA N" = sala * 16 + N (o jogo manda assim); "quando interagir N" fica N
        CompiledScript s = ScriptCompiler.Compile("quando interagir 3 2\n  ligar_flag 1\nquando interagir 2\n  ligar_flag 2\n");
        Assert.True(s.Ok, string.Join("; ", s.Errors));
        Assert.Equal(3 * 16 + 2, s.Handlers[0].Arg);
        Assert.Equal(2, s.Handlers[1].Arg);
        Assert.False(ScriptCompiler.Compile("quando interagir 3 9\n  ligar_flag 1\n").Ok); // até 8 por sala
        CompiledScript c = ScriptCompiler.Compile("quando inicio\n  curar 60\n");
        Assert.Equal([(byte)ScriptOp.Curar, 60, (byte)ScriptOp.Fim], c.Code);
        CompiledScript m = ScriptCompiler.Compile("quando inicio\n  ferir 200\n  matar_inimigos\n");
        Assert.Equal([(byte)ScriptOp.Ferir, 200, (byte)ScriptOp.MatarInimigos, (byte)ScriptOp.Fim], m.Code);
        Assert.False(ScriptCompiler.Compile("quando inicio\n  matar_inimigos 3\n").Ok);
        // 25/10: os 3 finais: final N (0..3) e terminar
        CompiledScript f = ScriptCompiler.Compile("quando inicio\n  final 2\n  terminar\n");
        Assert.Equal([(byte)ScriptOp.Final, 2, (byte)ScriptOp.Terminar, (byte)ScriptOp.Fim], f.Code);
        Assert.False(ScriptCompiler.Compile("quando inicio\n  final 4\n").Ok);
        string c2 = Ps1Engine.Core.World.GameFlowCodegen.Source(new Ps1Engine.Core.World.GameFlowDef { EndingRoom = 1, OtherEndings = [["A", "B"], ["C"]] });
        Assert.Contains("const uint32_t g_GameFlowEndingCount = 2;", c2, StringComparison.Ordinal);
        Assert.Contains("{ 2, s_EndingAlt1 },", c2, StringComparison.Ordinal);
        Assert.Contains("{ 0, NULL }", Ps1Engine.Core.World.GameFlowCodegen.Source(new Ps1Engine.Core.World.GameFlowDef()), StringComparison.Ordinal);
    }

    [Fact]
    public void DarItemComQuantidadeSomaNoInventario()
    {
        // 25/10 (o Hollow Creek): dar_item N Q soma Q ao inventário (a caixa de munição); sem Q fica o dar_item de sempre
        CompiledScript s = ScriptCompiler.Compile("quando inicio\n  dar_item 5 12\n  dar_item 4\n");
        Assert.True(s.Ok, string.Join("; ", s.Errors));
        Assert.Equal([(byte)ScriptOp.SomarItem, 5, 12, (byte)ScriptOp.DarItem, 4, (byte)ScriptOp.Fim], s.Code);
        CompiledScript ruim = ScriptCompiler.Compile("quando inicio\n  dar_item 5 0\n  dar_item 17 3\n");
        Assert.False(ruim.Ok);
        Assert.Contains(ruim.Errors, e => e.StartsWith("linha 2:", StringComparison.Ordinal));
        Assert.Contains(ruim.Errors, e => e.StartsWith("linha 3:", StringComparison.Ordinal));
    }

    [Fact]
    public void AsFlagsVaoAte255()
    {
        // 30/10: 255 flags (o byte do bytecode; a VM guarda 8 palavras e o save leva as de cima no bloco "FLG2")
        CompiledScript s = ScriptCompiler.Compile("quando inicio\n  ligar_flag 255\n  se_flag 200\n    desligar_flag 33\n  fim\n");
        Assert.True(s.Ok, string.Join("; ", s.Errors));
        Assert.Equal((byte)ScriptOp.LigarFlag, s.Code[0]);
        Assert.Equal(255, s.Code[1]);
        Assert.Equal((byte)ScriptOp.PularSeNaoFlag, s.Code[2]);
        Assert.Equal(200, s.Code[3]);
        Assert.Equal(33, s.Code[7]);
        Assert.False(ScriptCompiler.Compile("quando inicio\n  se_flag 256\n  fim\n").Ok);
        Assert.False(ScriptCompiler.Compile("quando inicio\n  ligar_flag 0\n").Ok);
    }

    [Fact]
    public void ReportsErrorsWithTheLine()
    {
        CompiledScript s = ScriptCompiler.Compile("ligar_flag 1\nquando voar\nquando inicio\n  ligar_flag 256\n  se_flag 2\n  pular\n  mensagem sem aspas\n  senao\n");
        Assert.False(s.Ok);
        Assert.Contains(s.Errors, e => e.StartsWith("linha 1:", StringComparison.Ordinal) && e.Contains("antes de qualquer", StringComparison.Ordinal));
        Assert.Contains(s.Errors, e => e.StartsWith("linha 2:", StringComparison.Ordinal) && e.Contains("evento desconhecido", StringComparison.Ordinal));
        Assert.Contains(s.Errors, e => e.StartsWith("linha 4:", StringComparison.Ordinal) && e.Contains("1 a 255", StringComparison.Ordinal));
        Assert.Contains(s.Errors, e => e.StartsWith("linha 6:", StringComparison.Ordinal) && e.Contains("desconhecido", StringComparison.Ordinal));
        Assert.Contains(s.Errors, e => e.StartsWith("linha 7:", StringComparison.Ordinal) && e.Contains("aspas", StringComparison.Ordinal));
        Assert.Contains(s.Errors, e => e.StartsWith("linha 5:", StringComparison.Ordinal) && e.Contains("sem 'fim'", StringComparison.Ordinal));
        Assert.True(ScriptCompiler.Compile(string.Empty).Ok);
    }

    [Fact]
    public void TheExampleProjectCompilesAndHasTheTestHandlers()
    {
        CompiledScript s = ScriptCompiler.BuildProject(_project);
        Assert.True(s.Ok, string.Join("; ", s.Errors));
        Assert.Contains(s.Handlers, h => h.Event == ScriptEvent.Sinal && h.Arg == 99);
        Assert.Contains(s.Handlers, h => h.Event == ScriptEvent.EntrarSala && h.Arg == 2);
        Assert.True(File.Exists(Path.Combine(_project, "src", "scripts_data.c")));
    }

    [Fact]
    public void HideShowSpinAndLightCommands()
    {
        // o bytecode: esconder/mostrar (8 bytes), girar (11), apagar/acender_luz (5), com o número do nome (FNV-1a)
        CompiledScript s = ScriptCompiler.Compile("quando sinal 1\n  esconder \"Porta secreta\"\n  mostrar 3 \"Baú\"\n  girar 2 \"Portão\" -90 45\n  apagar_luz 2\n  acender_luz 3 4\n");
        Assert.True(s.Ok, string.Join("; ", s.Errors));
        byte[] c = s.Code;
        Assert.Equal((byte)ScriptOp.Objeto, c[0]);
        Assert.Equal(0, c[1]);                                                      // esconder
        Assert.Equal(0, BitConverter.ToUInt16(c, 2));                               // a sala atual
        Assert.Equal(ScriptCompiler.NomeHash("Porta secreta"), BitConverter.ToUInt32(c, 4));
        Assert.Equal((byte)ScriptOp.Objeto, c[8]);
        Assert.Equal((1, 3), (c[9], BitConverter.ToUInt16(c, 10)));                // mostrar na sala 3
        Assert.Equal(ScriptCompiler.NomeHash("Baú"), BitConverter.ToUInt32(c, 12));
        Assert.Equal((byte)ScriptOp.Girar, c[16]);
        Assert.Equal(2, BitConverter.ToUInt16(c, 17));
        Assert.Equal(ScriptCompiler.NomeHash("Portão"), BitConverter.ToUInt32(c, 19));
        Assert.Equal((-90, 45), (BitConverter.ToInt16(c, 23), BitConverter.ToUInt16(c, 25)));
        Assert.Equal((byte)ScriptOp.Luz, c[27]);
        Assert.Equal((0, 2, 0), (BitConverter.ToUInt16(c, 28), c[30], c[31]));    // apagar a luz 2 da sala atual
        Assert.Equal((byte)ScriptOp.Luz, c[32]);
        Assert.Equal((3, 4, 1), (BitConverter.ToUInt16(c, 33), c[35], c[36]));    // acender a luz 4 da sala 3
        Assert.Equal((byte)ScriptOp.Fim, c[37]);
        Assert.Equal(3, s.Objetos.Count);
        // a expressão do rosto (DT-312): a frase com o nome, sem mudar o texto (os acentos ficam)
        CompiledScript ex = ScriptCompiler.Compile("quando inicio\n  expressao \"medo\"\n  expressao \"surpresa à toa\"\n");
        Assert.True(ex.Ok, string.Join("; ", ex.Errors));
        Assert.Equal((byte)ScriptOp.Expressao, ex.Code[0]);
        Assert.Equal("medo", ex.Strings[BitConverter.ToUInt16(ex.Code, 1)]);
        Assert.Equal("surpresa à toa", ex.Strings[BitConverter.ToUInt16(ex.Code, 4)]);
        Assert.Contains(ScriptCompiler.Compile("quando inicio\n  expressao medo\n").Errors, e => e.Contains("expressao \"nome", StringComparison.Ordinal));
        // virar o sprite 2 da sala para -90 graus (DT-340): o opcode 21, o número e os graus em 16 bits com sinal
        CompiledScript vs = ScriptCompiler.Compile("quando inicio\n  virar_sprite 2 -90\n");
        Assert.True(vs.Ok, string.Join("; ", vs.Errors));
        Assert.Equal(new byte[] { 21, 2, 0xA6, 0xFF, 0 }, vs.Code);
        Assert.Contains(ScriptCompiler.Compile("quando inicio\n  virar_sprite 0 90\n").Errors, e => e.Contains("sprite", StringComparison.Ordinal));
        Assert.Contains(ScriptCompiler.Compile("quando inicio\n  virar_sprite 1\n").Errors, e => e.Contains("virar_sprite <número", StringComparison.Ordinal));
        Assert.Contains("virar_sprite N graus", ScriptCompiler.CommandNames);
        // o relâmpago (item 58, 1c): o opcode 22, os quadros e a força (200 se faltar)
        Assert.Equal(new byte[] { 22, 30, 255, 22, 12, 200, 0 }, ScriptCompiler.Compile("quando inicio\n  relampago 30 255\n  relampago 12\n").Code);
        Assert.Contains(ScriptCompiler.Compile("quando inicio\n  relampago 0\n").Errors, e => e.Contains("quadros", StringComparison.Ordinal));
        Assert.Contains(ScriptCompiler.Compile("quando inicio\n  relampago 10 300\n").Errors, e => e.Contains("força", StringComparison.Ordinal));
        Assert.Contains("relampago quadros [força]", ScriptCompiler.CommandNames);
        // o rastro e a distorção (item 58, 2a/2b): os opcodes 23 e 24, os quadros em 16 bits e a força (4 se faltar)
        Assert.Equal(new byte[] { 23, 0x2C, 0x01, 24, 90, 0, 6, 24, 30, 0, 4, 0 },
            ScriptCompiler.Compile("quando inicio\n  rastro 300\n  distorcer 90 6\n  distorcer 30\n").Code);
        Assert.Contains(ScriptCompiler.Compile("quando inicio\n  rastro 601\n").Errors, e => e.Contains("quadros", StringComparison.Ordinal));
        Assert.Contains(ScriptCompiler.Compile("quando inicio\n  distorcer 10 17\n").Errors, e => e.Contains("força", StringComparison.Ordinal));
        Assert.Contains("rastro quadros", ScriptCompiler.CommandNames);
        Assert.Contains("distorcer quadros [força]", ScriptCompiler.CommandNames);
        // o FNV-1a de 32 bits conferido com um valor conhecido ("a" = 0xE40C292C)
        Assert.Equal(0xE40C292Cu, ScriptCompiler.NomeHash("a"));
        // os erros de escrita
        Assert.Contains(ScriptCompiler.Compile("quando inicio\n  esconder Porta\n").Errors, e => e.Contains("esconder [sala]", StringComparison.Ordinal));
        Assert.Contains(ScriptCompiler.Compile("quando inicio\n  girar \"P\" 90\n").Errors, e => e.Contains("girar [sala]", StringComparison.Ordinal));
        Assert.Contains(ScriptCompiler.Compile("quando inicio\n  apagar_luz 5\n").Errors, e => e.Contains("luz pontual", StringComparison.Ordinal));
    }

    [Fact]
    public void TheBuildChecksTheNamesAgainstTheRoomsAndTheGameDataCarriesThem()
    {
        // o jogo de referência: o "Bau" é uma entidade da sala 1 e a sala 3 tem 3 luzes pontuais
        string eventos = Path.Combine(_project, ScriptCompiler.FileName);
        string original = File.ReadAllText(eventos);
        Assert.True(ScriptCompiler.BuildProject(_project).Ok);
        File.WriteAllText(eventos, original + "\nquando sinal 50\n  esconder 2 \"Bau\"\n  girar \"Parede inexistente\" 10 1\n  apagar_luz 1 1\n  apagar_luz 3 4\n");
        CompiledScript ruim = ScriptCompiler.BuildProject(_project);
        Assert.Contains(ruim.Errors, e => e.Contains("\"Bau\" não é uma entidade", StringComparison.Ordinal) && e.Contains("sala 2", StringComparison.Ordinal));
        Assert.Contains(ruim.Errors, e => e.Contains("\"Parede inexistente\"", StringComparison.Ordinal) && e.Contains("nenhuma sala", StringComparison.Ordinal));
        Assert.Contains(ruim.Errors, e => e.Contains("a sala 1 tem a luz pontual 1", StringComparison.Ordinal) || e.Contains("sala 1", StringComparison.Ordinal) && e.Contains("luz pontual 1", StringComparison.Ordinal));
        Assert.Contains(ruim.Errors, e => e.Contains("luz pontual 4", StringComparison.Ordinal));
        File.WriteAllText(eventos, original);
        // o mundo gerado: cada entidade com o número do nome e a caixa do baú apontando para ele
        var r = Ps1Engine.Core.World.WorldBuilder.BuildIfPresent(_project);
        Assert.True(r is { Ok: true }, r == null ? "sem mundo" : string.Join("; ", r.Problems));
        string c = File.ReadAllText(Path.Combine(_project, "src", "world_rooms_data.c"));
        Assert.Contains($"{ScriptCompiler.NomeHash("Bau")}u, 0, {{ 0, 0, 0 }} }}", c, StringComparison.Ordinal); // depois: o reflexo (item 60e)
        string h = File.ReadAllText(Path.Combine(_project, "include", "world_rooms.h"));
        Assert.Contains("uint32_t name_hash;", h, StringComparison.Ordinal);
        Assert.Contains("#define COLLIDER_ENTITY(b)", h, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void StudioEditorSavesAndShowsErrors()
    {
        var w = new MainWindow { Width = 1600, Height = 900 };
        w.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Contains("quando sinal 99", w.ScriptEditorText, StringComparison.Ordinal);
        Assert.False(w.SaveScripts("quando inicio\n  ligar_flag 300\n"));       // erro: não grava
        Assert.Contains("linha 2", w.ScriptStatusText, StringComparison.Ordinal);
        Assert.DoesNotContain("ligar_flag 300", File.ReadAllText(Path.Combine(_project, ScriptCompiler.FileName)), StringComparison.Ordinal);
        Assert.True(w.SaveScripts("quando inicio\n  ligar_flag 3\n"));
        Assert.Contains("1 'quando'", w.ScriptStatusText, StringComparison.Ordinal);
        Assert.Contains("ligar_flag 3", File.ReadAllText(Path.Combine(_project, ScriptCompiler.FileName)), StringComparison.Ordinal);
        w.Close();
    }
}
