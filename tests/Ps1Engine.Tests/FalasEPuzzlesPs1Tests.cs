using Avalonia.Headless.XUnit;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Core.World;
using Ps1Engine.Studio;
using Ps1Engine.Studio.Views;
using Xunit;

namespace Ps1Engine.Tests;

[Collection("Studio")]
public sealed class FalasEPuzzlesPs1Tests
{
    [Fact]
    public void ScriptCompilerCompilaFalarEEnigmaParaBytecodeExato()
    {
        string src = """
            quando inicio
              falar homem "QUE LUGAR FRIO." | "PRECISO ACHAR A CHAVE."
              enigma charada 15 4 "ESFINGE" "1+1?|1|2|3|2" "CONTA SIMPLES"
              falar sem_voz "TUDO CERTO."
            """;

        CompiledScript res = ScriptCompiler.Compile(src);

        Assert.True(res.Ok, string.Join("\n", res.Errors));
        Assert.Equal((byte)ScriptOp.Falar, res.Code[0]);
        Assert.Equal(0, res.Code[1]); // homem = VOZ_HOMEM = 0
        Assert.Equal(2, res.Code[2]); // 2 linhas

        // OP_ENIGMA começa depois de OP_FALAR (1 + 1 + 1 + 4 = 7 bytes)
        int enigmaOff = 7;
        Assert.Equal((byte)ScriptOp.Enigma, res.Code[enigmaOff]);
        Assert.Equal(6, res.Code[enigmaOff + 1]);  // charada = 6
        Assert.Equal(15, res.Code[enigmaOff + 2]); // flag_ok = 15
        Assert.Equal(4, res.Code[enigmaOff + 3]);  // item_ok = 4

        // ItensDados reconhece item entregue por enigma
        List<(uint Room, byte Item)> itens = ScriptCompiler.ItensDados(src);
        Assert.Contains((0u, (byte)4), itens);
    }

    [Fact]
    public void ScriptCompilerRejeitaFalarEEnigmaInvalidos()
    {
        string src = """
            quando inicio
              falar alien "OLA"
              enigma desconhecido 1 0 "A" "B"
            """;
        CompiledScript res = ScriptCompiler.Compile(src);
        Assert.False(res.Ok);
        Assert.Equal(2, res.Errors.Count);
    }

    [Fact]
    public void AcoesObjetoGeraScriptParaItemComFalaFalaCenaESetePuzzles()
    {
        var world = new WorldFile();
        var sala = new WorldRoomDef { Id = 1, Name = "Hall" };
        var sala2 = new WorldRoomDef { Id = 2, Name = "Cofre" };

        // 1) Item com fala + audio
        sala.Interactions.Add(new WorldInteractionDef
        {
            Kind = InteractionKind.Item,
            ItemId = 3,
            Lines = ["CHAVE DO PORAO"],
            FalaTexto = ["FINALMENTE ENCONTREI A CHAVE!"],
            FalaTimbre = 1, // Homem
            FalaAudio = "VOZ_CHAVE",
        });

        // 2) Fala automatica ao entrar em area
        sala.Interactions.Add(new WorldInteractionDef
        {
            Kind = InteractionKind.FalaCena,
            Min = [-2f, -2f, -2f],
            Max = [2f, 0f, 2f],
            Lines = ["FALA"],
            FalaTexto = ["ESTA ESCURO AQUI DENTRO..."],
            FalaTimbre = 2, // Mulher
            FalaAudio = "VOZ_HALL",
            FalaAoEntrar = true,
            FalaUmaVez = true,
            CenaId = "INTRO",
        });

        // 3..9) Todos os 7 arquetipos de puzzle (max 8 interacoes por sala -> distribui entre sala 1 e sala 2)
        foreach (EnigmaModelo m in AcoesObjeto.EnigmaModelos)
        {
            WorldRoomDef destino = m.Tipo < 5 ? sala : sala2;
            destino.Interactions.Add(new WorldInteractionDef
            {
                Kind = InteractionKind.Enigma,
                Lines = [m.ExemploTitulo],
                EnigmaTipo = m.Tipo,
                EnigmaTitulo = m.ExemploTitulo,
                EnigmaDados = m.ExemploDados,
                EnigmaDica = m.ExemploDica,
                EnigmaRecompensaItem = m.Tipo == 0 ? (byte)5 : (byte)0,
                FalaTexto = m.Tipo == 6 ? ["A PORTA DESTRANCOU!"] : ["", "", ""],
                FalaTimbre = 1,
            });
        }
        world.Rooms.Add(sala);
        world.Rooms.Add(sala2);

        foreach (WorldRoomDef sr in world.Rooms)
            foreach (WorldInteractionDef it in sr.Interactions)
                Assert.Empty(it.Validate());

        // Simula usuario ja usando area 32 e flag 255
        string scriptUsuario = "area 32 sala 1 0 0 1 1\nquando inicio\nligar_flag 255\n";
        string gerado = AcoesObjeto.GerarScript(world, scriptUsuario);

        Assert.Contains("quando pegar_item 3", gerado);
        Assert.Contains("som VOZ_CHAVE", gerado);
        Assert.Contains("falar homem \"FINALMENTE ENCONTREI A CHAVE!\"", gerado);
        Assert.Contains("area 31 sala 1", gerado); // evitou colisao com area 32
        Assert.Contains("quando entrar_area 31", gerado);
        Assert.Contains("falar mulher \"ESTA ESCURO AQUI DENTRO...\"", gerado);
        Assert.DoesNotContain("ligar_flag 255", gerado); // evitou colisao com flag 255

        foreach (EnigmaModelo m in AcoesObjeto.EnigmaModelos)
            Assert.Contains($"enigma {m.Id} ", gerado);

        CompiledScript compiled = ScriptCompiler.Compile(scriptUsuario + gerado);
        Assert.True(compiled.Ok, string.Join("\n", compiled.Errors));
    }

    [Fact]
    public void AcoesObjetoValidacaoDetectaPuzzlesInvalidos()
    {
        var invalidoCodigo = new WorldInteractionDef { Kind = InteractionKind.Enigma, EnigmaTipo = 2, EnigmaTitulo = "COD", EnigmaDados = "12" };
        var invalidoDesliz = new WorldInteractionDef { Kind = InteractionKind.Enigma, EnigmaTipo = 4, EnigmaTitulo = "DES", EnigmaDados = "112345678" };
        var invalidoLuzes = new WorldInteractionDef { Kind = InteractionKind.Enigma, EnigmaTipo = 5, EnigmaTitulo = "LUZ", EnigmaDados = "102" };
        var invalidoCharada = new WorldInteractionDef { Kind = InteractionKind.Enigma, EnigmaTipo = 6, EnigmaTitulo = "CHA", EnigmaDados = "SO PERGUNTA" };

        Assert.NotEmpty(AcoesObjeto.ValidarEnigma(invalidoCodigo));
        Assert.NotEmpty(AcoesObjeto.ValidarEnigma(invalidoDesliz));
        Assert.NotEmpty(AcoesObjeto.ValidarEnigma(invalidoLuzes));
        Assert.NotEmpty(AcoesObjeto.ValidarEnigma(invalidoCharada));
    }

    [Fact]
    public void GrafoNosExpoeNosFalarEEnigma()
    {
        var grafo = new GrafoScript { Alvo = AlvoGrafo.Ps1Eventos };
        NoGrafo ev = grafo.Adicionar("quando_inicio", 0, 0);
        NoGrafo fala = grafo.Adicionar("falar", 100, 0);
        fala.Valores["timbre"] = "radio";
        fala.Valores["l1"] = "CAMBIO, ESTOU NA TORRE.";
        NoGrafo eng = grafo.Adicionar("enigma", 200, 0);
        eng.Valores["tipo"] = "luzes";
        eng.Valores["flag"] = "12";
        eng.Valores["item"] = "0";
        eng.Valores["titulo"] = "PAINEL";
        eng.Valores["dados"] = "101000101";

        Assert.True(grafo.Ligar(ev.Id, GrafoScript.Seguinte, fala.Id));
        Assert.True(grafo.Ligar(fala.Id, GrafoScript.Seguinte, eng.Id));

        TextoGerado tg = grafo.Gerar();
        Assert.True(tg.Ok, string.Join("\n", tg.Erros));
        Assert.Contains("falar radio \"CAMBIO, ESTOU NA TORRE.\"", tg.Texto);
        Assert.Contains("enigma luzes 12 0 \"PAINEL\" \"101000101\" \"\"", tg.Texto);
    }

    [AvaloniaFact]
    public void AcaoObjetoPanelExpoeFalaEmCenaESeteExemplosDePuzzle()
    {
        string proj = CliContractsTests.CopyGameProjectToTemp();
        string root = Path.GetFullPath(Path.Combine(proj, "..", ".."));
        string oldCwd = Directory.GetCurrentDirectory();
        try
        {
            Directory.SetCurrentDirectory(root);
            ProjectContext.SetProject(proj);

            var win = new MainWindow { Width = 1600, Height = 900 };
            win.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var panel = win.AbrirAcaoObjeto();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            Assert.Equal(7, panel._acao.ItemCount);
            Assert.Equal(7, panel._enigmaTipo.ItemCount);

            panel._acao.SelectedIndex = 6; // Puzzle
            for (int i = 0; i < AcoesObjeto.EnigmaModelos.Count; i++)
            {
                panel._enigmaTipo.SelectedIndex = i;
                panel.AplicarExemploEnigma();
                Assert.Equal(AcoesObjeto.EnigmaModelos[i].ExemploTitulo, panel._enigmaTitulo.Text);
                Assert.Equal(AcoesObjeto.EnigmaModelos[i].ExemploDados, panel._enigmaDados.Text);
            }

            panel._acao.SelectedIndex = 5; // Fala em cena/area
            Assert.True(panel._falaAoEntrar.IsChecked);
            win.Close();
        }
        finally
        {
            Directory.SetCurrentDirectory(oldCwd);
            try { CliContractsTests.DeleteTempProject(proj); } catch (IOException) { }
        }
    }
}
