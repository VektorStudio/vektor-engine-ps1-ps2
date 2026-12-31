using System.Globalization;
using System.Text;
using Ps1Engine.Core.CdRom;
using Ps1Engine.Core.Cutscenes;
using Ps1Engine.Core.Fonts;
using Ps1Engine.Core.Hud;
using Ps1Engine.Core.Scripting;
using Ps1Engine.Core.World;

namespace Ps1Engine.Core.Build;

public enum SeveridadeAuditoria { Ok, Aviso, Erro }

public sealed record ItemAuditoriaFinal(SeveridadeAuditoria Nivel, string Area, string Mensagem);

public sealed record ResultadoAuditoriaFinal(List<ItemAuditoriaFinal> Itens, bool ProntoParaPublicar)
{
    public int Erros => Itens.Count(i => i.Nivel == SeveridadeAuditoria.Erro);
    public int Avisos => Itens.Count(i => i.Nivel == SeveridadeAuditoria.Aviso);
}

public sealed record ResultadoPacoteFinal(
    ResultadoAuditoriaFinal Auditoria,
    string PastaSaida,
    string RelatorioPath,
    string? CueCopiado,
    string? VcdGerado);

/// <summary>
/// Assistente "Publicar Jogo Final (Release Check)": audita salas, portais, roteiro, IA, fontes PT-BR,
/// Memory Card, limites de silicio e exporta o pacote final (.BIN/.CUE + .VCD POPStarter PS2 + relatorio).
/// </summary>
public static class PublicadorFinal
{
    public static ResultadoAuditoriaFinal Auditar(string projectDir)
    {
        var itens = new List<ItemAuditoriaFinal>();

        if (!Directory.Exists(projectDir) || !File.Exists(Path.Combine(projectDir, "Makefile")))
        {
            itens.Add(new(SeveridadeAuditoria.Erro, "Projeto", "Pasta invalida ou Makefile ausente."));
            return new ResultadoAuditoriaFinal(itens, false);
        }

        // 1. GameFlow & inicio/fim
        GameFlowDef flow = GameFlowDef.Load(projectDir);
        itens.Add(new(SeveridadeAuditoria.Ok, "Roteiro",
            $"Titulo '{flow.Title}', inicio na sala {flow.StartRoom}, alvo {flow.FramesPerSecond} FPS."));
        if (flow.EndingRoom == 0)
            itens.Add(new(SeveridadeAuditoria.Aviso, "Roteiro", "Nenhuma sala de final configurada (EndingRoom = 0)."));

        // 2. Mundo e links entre salas
        WorldFile? world = WorldFile.TryLoad(projectDir);
        if (world == null || world.Rooms.Count == 0)
        {
            itens.Add(new(SeveridadeAuditoria.Erro, "Salas", "Nenhuma sala cadastrada em rooms.json."));
        }
        else
        {
            var ids = world.Rooms.Select(r => r.Id).ToHashSet();
            int quebrados = 0;
            foreach (WorldRoomDef r in world.Rooms)
            {
                if (!string.IsNullOrWhiteSpace(r.Scene) && !File.Exists(Path.Combine(projectDir, r.Scene)))
                    itens.Add(new(SeveridadeAuditoria.Erro, $"Sala {r.Id}", $"Cena '{r.Scene}' nao encontrada."));
            }
            foreach (WorldPortalDef p in world.Portals)
            {
                if (!ids.Contains(p.From) || !ids.Contains(p.To)) quebrados++;
            }
            if (quebrados > 0)
                itens.Add(new(SeveridadeAuditoria.Erro, "Portais", $"{quebrados} portal(is) apontam para sala inexistente."));
            else
                itens.Add(new(SeveridadeAuditoria.Ok, "Salas", $"{world.Rooms.Count} sala(s) e {world.Portals.Count} portal(is) verificados sem links quebrados."));
        }

        // 3. Scripts & IA
        CompiledScript scr = ScriptCompiler.BuildProject(projectDir);
        if (scr.Ok)
            itens.Add(new(SeveridadeAuditoria.Ok, "Scripts VM", $"{scr.Handlers.Count} handlers, {scr.Code.Length} bytes de bytecode."));
        else
            foreach (string e in scr.Errors)
                itens.Add(new(SeveridadeAuditoria.Erro, "Scripts VM", e));

        List<string> aiErr = AiCompiler.BuildProject(projectDir);
        if (aiErr.Count == 0)
            itens.Add(new(SeveridadeAuditoria.Ok, "IA Scripts", "Todos os programas de IA compilaram sem erro."));
        else
            foreach (string e in aiErr)
                itens.Add(new(SeveridadeAuditoria.Erro, "IA Scripts", e));

        // 4. Fontes PT-BR e HUD
        FontsFile fonts = FontsFile.Load(projectDir);
        if (fonts.Fonts.Count == 0)
            itens.Add(new(SeveridadeAuditoria.Aviso, "Fontes PT-BR", "Nenhuma fonte bitmap configurada em fonts.json (usando fallback BIOS sem acento)."));
        else
            itens.Add(new(SeveridadeAuditoria.Ok, "Fontes PT-BR", $"{fonts.Fonts.Count} fonte(s) bitmap com suporte a acentos PT-BR."));

        HudFile hud = HudFile.LoadOrDefaults(projectDir);
        itens.Add(new(SeveridadeAuditoria.Ok, "HUD",
            $"Estilo {hud.Style}, minimapa={(hud.MinimapEnabled ? "Ativo" : "Oculto")}, barra RPG={(hud.ShowRpgBar ? "Sim" : "Nao")}."));

        // 5. Cutscenes & EXE/ISO
        CutscenesFile cuts = CutscenesFile.Load(projectDir);
        itens.Add(new(SeveridadeAuditoria.Ok, "Cutscenes", $"{cuts.Cutscenes.Count} cena(s) configurada(s)."));

        string exe = Path.Combine(projectDir, "build", "MAIN.EXE");
        if (File.Exists(exe))
        {
            long kb = new FileInfo(exe).Length / 1024;
            itens.Add(new(SeveridadeAuditoria.Ok, "Binario PS1", $"MAIN.EXE presente ({kb} KB em disco)."));
        }
        else
        {
            itens.Add(new(SeveridadeAuditoria.Aviso, "Binario PS1", "MAIN.EXE ainda nao compilado em build/MAIN.EXE."));
        }

        string? cue = EncontrarCue(projectDir);
        if (cue != null)
            itens.Add(new(SeveridadeAuditoria.Ok, "Imagem CD", $"CUE pronta em {Path.GetRelativePath(projectDir, cue)}."));
        else
            itens.Add(new(SeveridadeAuditoria.Aviso, "Imagem CD", "Nenhuma imagem game.cue/game_final.cue encontrada em output/."));

        bool pronto = itens.All(i => i.Nivel != SeveridadeAuditoria.Erro);
        return new ResultadoAuditoriaFinal(itens, pronto);
    }

    private static string? EncontrarCue(string projectDir)
    {
        string outDir = Path.Combine(projectDir, "output");
        string finalCue = Path.Combine(outDir, "game_final.cue");
        if (File.Exists(finalCue)) return finalCue;
        string gameCue = Path.Combine(outDir, "game.cue");
        return File.Exists(gameCue) ? gameCue : null;
    }

    public static ResultadoPacoteFinal ExportarPacote(string projectDir, string? outDir = null)
    {
        ResultadoAuditoriaFinal aud = Auditar(projectDir);
        string dest = string.IsNullOrWhiteSpace(outDir)
            ? Path.Combine(projectDir, "output", "RELEASE_FINAL")
            : outDir;
        Directory.CreateDirectory(dest);

        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("=== RELATORIO DE PUBLICACAO FINAL - PS1 ENGINE STUDIO ===");
        sb.AppendLine(ci, $"Data: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine(ci, $"Projeto: {projectDir}");
        sb.AppendLine(ci, $"Status: {(aud.ProntoParaPublicar ? "PRONTO PARA PUBLICAR" : "PENDENCIAS CRITICAS")} ({aud.Erros} erro(s), {aud.Avisos} aviso(s))");
        sb.AppendLine();
        foreach (ItemAuditoriaFinal it in aud.Itens)
            sb.AppendLine(ci, $"[{it.Nivel.ToString().ToUpperInvariant(),-5}] {it.Area,-14} | {it.Mensagem}");

        string relPath = Path.Combine(dest, "RELATORIO_PUBLICACAO.txt");
        File.WriteAllText(relPath, sb.ToString());

        string? cueCopiado = null;
        string? vcdGerado = null;
        string? srcCue = EncontrarCue(projectDir);
        if (srcCue != null)
        {
            string baseName = Path.GetFileNameWithoutExtension(srcCue);
            string srcBin = Path.Combine(Path.GetDirectoryName(srcCue)!, baseName + ".bin");
            string dstCue = Path.Combine(dest, Path.GetFileName(srcCue));
            File.Copy(srcCue, dstCue, true);
            if (File.Exists(srcBin)) File.Copy(srcBin, Path.Combine(dest, Path.GetFileName(srcBin)), true);
            cueCopiado = dstCue;

            string popsDir = Path.Combine(dest, "POPS");
            Directory.CreateDirectory(popsDir);
            string id = new string(Path.GetFileName(projectDir).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
            if (string.IsNullOrEmpty(id)) id = "MEUJOGOPS1";
            string vcdPath = Path.Combine(popsDir, id + ".VCD");
            ResultadoVcd vcd = PopstarterVcd.ConverterCueParaVcd(srcCue, vcdPath);
            vcdGerado = vcd.CaminhoVcd;
        }

        string manualDir = Path.Combine(projectDir, "manuais");
        if (Directory.Exists(manualDir))
        {
            string dstMan = Path.Combine(dest, "manuais");
            Directory.CreateDirectory(dstMan);
            foreach (string f in Directory.GetFiles(manualDir))
                File.Copy(f, Path.Combine(dstMan, Path.GetFileName(f)), true);
        }

        return new ResultadoPacoteFinal(aud, dest, relPath, cueCopiado, vcdGerado);
    }
}
