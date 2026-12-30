using System.Diagnostics;
using Ps1Engine.Core.Scripting;

namespace Ps1Engine.Cli;

public static partial class Program
{
    /// <summary>
    /// ps1cli nos gerar &lt;arquivo.nos.json&gt;: gera o texto do script visual por nós (item 52c) ao lado do grafo
    /// (eventos.ps1s, ia/&lt;nome&gt;.ps1ia ou jogo.lua), conferido no compilador do PS1 ou, no PS2, no validar.lua pelo Lua do
    /// PC (tools/ps2/lua_pc), e grava. Com erro, não grava nada e sai com 1.
    /// </summary>
    private static int ExecuteNos(string[] args)
    {
        if (args.Length >= 2 && args[0].Equals("ler", StringComparison.OrdinalIgnoreCase)) return ExecuteNosLer(args[1]);
        if (args.Length < 2 || !args[0].Equals("gerar", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Uso: ps1cli nos gerar <arquivo.nos.json>");
            Console.Error.WriteLine("     ps1cli nos ler <eventos.ps1s | ia/<nome>.ps1ia | scripts/jogo.lua | arquivo.nos.json>");
            return 2;
        }
        string caminho = Path.GetFullPath(args[1]);
        GrafoScript g;
        try
        {
            g = GrafoScript.Ler(caminho);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"ERRO: não li o grafo: {ex.Message}");
            return 1;
        }
        TextoGerado prev = g.Gerar();
        if (prev.Ok && g.Alvo == AlvoGrafo.Ps2Lua)
        {
            // o Lua do PC do repositório do grafo ou, numa cópia sem as ferramentas (o gate), o da pasta onde o ps1cli roda
            static string LuaDe(string? r) => r == null ? "" : Path.Combine(r, "tools", "ps2", "lua_pc", OperatingSystem.IsWindows() ? "lua.exe" : "lua");
            string? raiz = new[] { FindWorkspaceRoot(Path.GetDirectoryName(caminho)!), FindWorkspaceRoot(Directory.GetCurrentDirectory()) }
                .FirstOrDefault(r => File.Exists(LuaDe(r)) && File.Exists(Path.Combine(r!, "tools", "ps2_lua", "validar.lua")));
            string lua = LuaDe(raiz);
            if (!File.Exists(lua))
            {
                Console.Error.WriteLine("ERRO: falta o Lua do PC para conferir o script (sh tools/ps2_setup/lua_pc.sh)");
                return 1;
            }
            string tmp = Path.Combine(Path.GetTempPath(), "nos_" + Guid.NewGuid().ToString("N")[..8] + ".lua");
            File.WriteAllText(tmp, prev.Texto);
            try
            {
                var psi = new ProcessStartInfo(lua, [Path.Combine(raiz!, "tools", "ps2_lua", "validar.lua"), tmp, "300"])
                {
                    RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
                };
                using Process p = Process.Start(psi)!;
                string saida = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit(60000);
                string linha = saida.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("VALIDO", StringComparison.Ordinal) || l.StartsWith("ERRO", StringComparison.Ordinal)) ?? saida.Trim();
                if (p.ExitCode != 0 || !linha.StartsWith("VALIDO", StringComparison.Ordinal))
                {
                    Console.Error.WriteLine("ERRO: o validar.lua recusou o script: " + linha.Replace(tmp, "jogo.lua", StringComparison.Ordinal));
                    return 1;
                }
                Console.WriteLine("Conferência no Lua do PC: " + linha);
            }
            finally
            {
                File.Delete(tmp);
            }
        }
        TextoGerado r;
        try
        {
            r = ArquivoNos.GerarEGravar(g, caminho);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
        foreach (string a in r.Avisos) Console.WriteLine("aviso: " + a);
        if (!r.Ok)
        {
            foreach (string e in r.Erros) Console.Error.WriteLine("ERRO: " + e);
            return 1;
        }
        Console.WriteLine($"[NOS OK] {GrafoScript.ArquivoDoTexto(caminho, g.Alvo)} ({r.Texto.Split('\n').Length - 1} linhas, {g.Nos.Count} nós)");
        return 0;
    }

    /// <summary>
    /// ps1cli nos ler &lt;texto | arquivo.nos.json&gt;: lê o eventos.ps1s, o ia/&lt;nome&gt;.ps1ia ou o jogo.lua de volta para
    /// os nós (DT-210) e grava o grafo ao lado (eventos.nos.json...) no lugar do antigo. O que nenhum nó escreve vira um nó
    /// de texto livre, que volta igual ao gerar. O texto não muda. Com erro, não grava nada e sai com 1.
    /// </summary>
    private static int ExecuteNosLer(string arquivo)
    {
        string caminho = Path.GetFullPath(arquivo);
        AlvoGrafo alvo;
        string texto, grafo;
        try
        {
            if (caminho.EndsWith(GrafoScript.Extensao, StringComparison.OrdinalIgnoreCase))
            {
                // o grafo diz o alvo (se ainda não existe, o alvo vem do texto ao lado)
                grafo = caminho;
                string sem = caminho[..^GrafoScript.Extensao.Length];
                alvo = File.Exists(caminho) ? GrafoScript.Ler(caminho).Alvo
                    : File.Exists(sem + ".ps1s") ? AlvoGrafo.Ps1Eventos : File.Exists(sem + AiCompiler.Extension) ? AlvoGrafo.Ps1Ia : AlvoGrafo.Ps2Lua;
                texto = GrafoScript.ArquivoDoTexto(caminho, alvo);
            }
            else
            {
                string ext = Path.GetExtension(caminho).ToLowerInvariant();
                alvo = ext switch
                {
                    ".ps1s" => AlvoGrafo.Ps1Eventos,
                    ".ps1ia" => AlvoGrafo.Ps1Ia,
                    ".lua" => AlvoGrafo.Ps2Lua,
                    _ => throw new InvalidDataException($"não sei ler {Path.GetFileName(caminho)} (use um .ps1s, .ps1ia, .lua ou .nos.json)"),
                };
                texto = caminho;
                grafo = GrafoScript.ArquivoDoGrafo(caminho);
            }
            if (!File.Exists(texto)) throw new InvalidDataException($"não achei o texto {texto}");
            string conteudo = File.ReadAllText(texto);
            // na IA, o nome do personagem (se o texto não tiver o "personagem") é o do arquivo
            LeituraTexto r = ArquivoNos.LerEGravar(alvo, conteudo, grafo, alvo == AlvoGrafo.Ps1Ia ? Path.GetFileNameWithoutExtension(texto) : "");
            if (!r.Ok)
            {
                foreach (string e in r.Erros) Console.Error.WriteLine("ERRO: " + e);
                return 1;
            }
            Console.WriteLine($"[NOS LIDO] {grafo} ({r.Nos} nós, {r.Livres} de texto livre; gerar de novo dá " +
                              (r.Exato ? "o mesmo texto)" : "as mesmas linhas, com o recuo e as linhas em branco do editor)"));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }
}

public static partial class Program
{
    /// <summary>
    /// ps1cli porta cortar &lt;projeto&gt; --sala N --parede "Nome" --em X --para M [--largura 1] [--altura 2.1]: põe a porta
    /// do Studio na parede da cena da sala (no ponto X do comprimento dela, metros), recorta a malha e faz do portal da sala
    /// N para a M o portal do vão (item 52c); grava a cena e o rooms.json. O mesmo que soltar a porta no viewport.
    /// </summary>
    /// <summary>H8: ps1cli prova &lt;projeto&gt;: a prova de que o jogo pode ser terminado (os scripts, as portas e o final).</summary>
    private static int ExecuteProva(string[] args)
    {
        if (args.Length < 1 || !Directory.Exists(args[0]))
        {
            Console.Error.WriteLine("Uso: ps1cli prova <projeto>");
            return 2;
        }
        var r = Ps1Engine.Core.Scripting.ProvaDoFinal.Analisar(args[0]);
        foreach (string l in Ps1Engine.Core.Scripting.ProvaDoFinal.Linhas(r)) Console.WriteLine(l);
        if (r.Caminho.Count > 0) Console.WriteLine("O caminho mais curto até o final: " + string.Join(" → ", r.Caminho));
        Console.WriteLine(r.Ok ? "[PROVA OK]" : "[PROVA FALHOU]");
        return r.Ok ? 0 : 1;
    }

    /// <summary>
    /// H1 (11/11/2026): ps1cli simular &lt;projeto&gt;: o jogo conferido sem emulador, em segundos: a prova do final (o
    /// softlock) e o robô com a colisão do jogo em todas as salas (o andar, a queda para fora, os inimigos, as interações
    /// e as portas). O gate verify.py headless roda em todos os jogos.
    /// </summary>
    private static int ExecuteSimular(string[] args)
    {
        if (args.Length < 1 || !Directory.Exists(args[0]))
        {
            Console.Error.WriteLine("Uso: ps1cli simular <projeto>");
            return 2;
        }
        Console.OutputEncoding = System.Text.Encoding.UTF8; // os acentos certos no gate (o console do Windows usa outra página)
        var r = Ps1Engine.Core.World.SimuladorSemEmulador.Simular(args[0]);
        foreach (string l in Ps1Engine.Core.World.SimuladorSemEmulador.Linhas(r)) Console.WriteLine(l);
        Console.WriteLine(r.Ok ? "[SIMULAR OK]" : "[SIMULAR FALHOU]");
        return r.Ok ? 0 : 1;
    }

    private static int ExecutePorta(string[] args)
    {
        string? Opt(string name)
        {
            int i = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        if (args.Length < 2 || !args[0].Equals("cortar", StringComparison.OrdinalIgnoreCase) || Opt("--sala") is not { } salaS || Opt("--parede") is not { } nomeParede ||
            Opt("--em") is not { } emS || Opt("--para") is not { } paraS || !uint.TryParse(salaS, ci, out uint sala) || !uint.TryParse(paraS, ci, out uint para) ||
            !float.TryParse(emS, System.Globalization.NumberStyles.Float, ci, out float em) ||
            !float.TryParse(Opt("--largura") ?? "1", System.Globalization.NumberStyles.Float, ci, out float largura) ||
            !float.TryParse(Opt("--altura") ?? "2.1", System.Globalization.NumberStyles.Float, ci, out float altura))
        {
            Console.Error.WriteLine("Uso: ps1cli porta cortar <projeto> --sala N --parede \"Nome\" --em X --para M [--largura 1] [--altura 2.1]");
            return 2;
        }
        string projeto = Path.GetFullPath(args[1]);
        try
        {
            Ps1Engine.Core.World.WorldFile w = Ps1Engine.Core.World.WorldFile.TryLoad(projeto) ?? throw new InvalidDataException("o projeto não tem rooms.json");
            Ps1Engine.Core.World.WorldRoomDef r = w.Rooms.FirstOrDefault(x => x.Id == sala) ?? throw new InvalidDataException($"a sala {sala} não existe");
            if (!w.Rooms.Any(x => x.Id == para)) throw new InvalidDataException($"a sala {para} não existe");
            string cena = Path.Combine(projeto, r.Scene.Length > 0 ? r.Scene : Ps1Engine.Core.World.WorldRoomDef.DefaultScenePath(sala));
            var doc = new Ps1Engine.Core.Scene.SceneDocument();
            doc.ReplaceAll(Ps1Engine.Core.Scene.SceneFile.Load(cena));
            Ps1Engine.Core.Scene.SceneObject parede = doc.Objects.FirstOrDefault(o => o.Name == nomeParede) ?? throw new InvalidDataException($"a cena da sala {sala} não tem '{nomeParede}'");
            var res = Ps1Engine.Core.World.PortaRecortada.NaCena(doc, parede, em, largura, altura, out string erro) ?? throw new InvalidDataException(erro);
            Ps1Engine.Core.World.WorldPortalDef p = Ps1Engine.Core.World.PortaRecortada.Portal(w, sala, para, res.Corte.Vao);
            Ps1Engine.Core.Scene.SceneFile.Save(doc, cena);
            w.Save(Ps1Engine.Core.World.WorldFile.PathIn(projeto));
            Console.WriteLine(string.Create(ci, $"[PORTA OK] sala {sala}, '{nomeParede}': vão de {res.Corte.Vao.Largura:0.##} x {res.Corte.Vao.Altura:0.##} m; portal {sala} -> {para} de ({string.Join(", ", p.TriggerMin.Select(v => v.ToString("0.##", ci)))}) a ({string.Join(", ", p.TriggerMax.Select(v => v.ToString("0.##", ci)))})"));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }
}

public static partial class Program
{
    /// <summary>
    /// ps1cli ps2 porta cortar &lt;projeto&gt; --sala S --objeto N --em X --para D [--largura 1] [--altura 2.1]: o objeto N
    /// da sala S do cena.json vira a parede cortada por uma porta no ponto X do comprimento (metros, no mundo) e a sala
    /// ganha a porta para D (item 52c). O mesmo que soltar a porta no editor de cena do PS2.
    /// </summary>
    private static int ExecutePortaPs2(string[] args)
    {
        string? Opt(string name)
        {
            int i = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var num = System.Globalization.NumberStyles.Float;
        if (args.Length < 2 || !args[0].Equals("cortar", StringComparison.OrdinalIgnoreCase) || Opt("--sala") is not { } sala || Opt("--para") is not { } para ||
            !int.TryParse(Opt("--objeto") ?? "", ci, out int objeto) || !float.TryParse(Opt("--em") ?? "", num, ci, out float em) ||
            !float.TryParse(Opt("--largura") ?? "1", num, ci, out float largura) || !float.TryParse(Opt("--altura") ?? "2.1", num, ci, out float altura))
        {
            Console.Error.WriteLine("Uso: ps1cli ps2 porta cortar <projeto> --sala S --objeto N --em X --para D [--largura 1] [--altura 2.1]");
            return 2;
        }
        try
        {
            Ps1Engine.Core.Ps2.PortaCena p = Ps1Engine.Core.Ps2.Ps2PortaRecortada.CortarNoProjeto(Path.GetFullPath(args[1]), sala, objeto, em, largura, altura, para);
            Console.WriteLine(string.Create(ci, $"[PS2 PORTA OK] sala {sala}, objeto {objeto}: porta -> {p.Destino} de ({string.Join(", ", p.Min.Select(v => v.ToString("0.##", ci)))}) a ({string.Join(", ", p.Max.Select(v => v.ToString("0.##", ci)))})"));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ERRO: " + ex.Message);
            return 1;
        }
    }
}
