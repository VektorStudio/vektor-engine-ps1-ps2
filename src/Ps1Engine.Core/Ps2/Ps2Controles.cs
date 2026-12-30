using System.Globalization;
using System.Text;
using Ps1Engine.Core.Input;

namespace Ps1Engine.Core.Ps2;

/// <summary>
/// Paridade entre o <c>controls.json</c> do PS1 (<see cref="ControlsFile"/>) e o DualShock 2 do PS2:
/// lê os mesmos nomes de botões/ações/analógicos, valida contra os botões do <c>libpad</c> e gera um módulo Lua
/// determinístico (<c>controles_ps2.lua</c>) pronto para uso no jogo (remapeamento + zona morta + curva exponencial).
/// </summary>
public static class Ps2Controles
{
    private static readonly Dictionary<string, string> s_mapaBotoes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CIMA"] = "cima",
        ["BAIXO"] = "baixo",
        ["ESQUERDA"] = "esquerda",
        ["DIREITA"] = "direita",
        ["XIS"] = "x",
        ["CIRCULO"] = "bola",
        ["QUADRADO"] = "quadrado",
        ["TRIANGULO"] = "triangulo",
        ["L1"] = "l1",
        ["R1"] = "r1",
        ["L2"] = "l2",
        ["R2"] = "r2",
        ["L3"] = "l3",
        ["R3"] = "r3",
        ["START"] = "start",
        ["SELECT"] = "select"
    };

    /// <summary>Carrega <c>controls.json</c> (ou os padrões do PS1 se ausente) e devolve o mapa PS2.</summary>
    public static ControlsFile Carregar(string projectDir)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDir);
        return ControlsFile.LoadOrDefaults(projectDir);
    }

    /// <summary>Converte o ID de botão do <c>controls.json</c> para o nome aceito por <c>ps2.botao()</c>/<c>ps2.trocar_botao()</c>.</summary>
    public static string? BotaoParaPs2(string? id) =>
        !string.IsNullOrWhiteSpace(id) && s_mapaBotoes.TryGetValue(id.Trim(), out string? nome) ? nome : null;

    /// <summary>Valida todas as associações do <see cref="ControlsFile"/> para compatibilidade com DualShock 2.</summary>
    public static List<string> Validar(ControlsFile cfg)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        var erros = new List<string>();
        foreach (var (acao, botoes) in cfg.Bindings)
        {
            if (botoes.Count > 2)
                erros.Add($"Ação '{acao}': máximo de 2 botões simultâneos ({botoes.Count} definidos).");
            foreach (string b in botoes)
            {
                if (BotaoParaPs2(b) == null)
                    erros.Add($"Ação '{acao}': botão desconhecido para DualShock 2 '{b}'.");
            }
        }
        if (cfg.Analog.DeadzonePercent < 0 || cfg.Analog.DeadzonePercent > 60)
            erros.Add($"Zona morta analógica fora da faixa segura (0..60%): {cfg.Analog.DeadzonePercent}%.");
        return erros;
    }

    /// <summary>
    /// Gera Lua determinístico com o mapa de ações, zona morta/eixos analógicos e consulta <c>Controles.acao(nome)</c>.
    /// Compatível com <c>ps2.botao</c>, <c>ps2.analogico</c> e <c>ps2.curva_analogico</c> (Item 7/15).
    /// </summary>
    public static string GerarLua(ControlsFile cfg, bool inverterY = false, float expoenteCurva = 1.6f)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        var ci = CultureInfo.InvariantCulture;
        float dz = Math.Clamp(cfg.Analog.DeadzonePercent, 0, 60) / 100f;
        float exp = Math.Clamp(expoenteCurva, 1.0f, 3.0f);

        var sb = new StringBuilder();
        sb.AppendLine("-- Gerado automaticamente por Ps2Controles (paridade controls.json -> DualShock 2)");
        sb.AppendLine("local Controles = {");
        sb.AppendLine(ci, $"    zona_morta = {dz:0.00},");
        sb.AppendLine(ci, $"    curva_exp = {exp:0.00},");
        sb.AppendLine(ci, $"    inverter_y = {(inverterY ? "true" : "false")},");
        sb.AppendLine(ci, $"    atirar_precisa_mirar = {(cfg.FireNeedsAim ? "true" : "false")},");
        sb.AppendLine(ci, $"    analogico = {{ ativo = {(cfg.Analog.Enabled ? "true" : "false")}, correr_na_borda = {(cfg.Analog.RunAtEdge ? "true" : "false")}, lx = \"{cfg.Analog.LeftX}\", ly = \"{cfg.Analog.LeftY}\", rx = \"{cfg.Analog.RightX}\", ry = \"{cfg.Analog.RightY}\" }},");
        sb.AppendLine("    acoes = {");

        foreach (var (acao, botoes) in cfg.Bindings.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            List<string> ps2Btns = [];
            foreach (string b in botoes)
            {
                if (BotaoParaPs2(b) is { } nome)
                    ps2Btns.Add($"\"{nome}\"");
            }
            sb.AppendLine(ci, $"        {acao} = {{ {string.Join(", ", ps2Btns)} }},");
        }

        sb.AppendLine("    },");
        sb.AppendLine("}");
        sb.AppendLine();
        sb.AppendLine("function Controles.acao(nome)");
        sb.AppendLine("    local lista = Controles.acoes[nome]");
        sb.AppendLine("    if not lista or #lista == 0 then return false end");
        sb.AppendLine("    for i = 1, #lista do");
        sb.AppendLine("        if not ps2.botao(lista[i]) then return false end");
        sb.AppendLine("    end");
        sb.AppendLine("    return true");
        sb.AppendLine("end");
        sb.AppendLine();
        sb.AppendLine("function Controles.analogico_filtrado()");
        sb.AppendLine("    if not Controles.analogico.ativo then return 0, 0, 0, 0 end");
        sb.AppendLine("    local lx, ly, rx, ry = ps2.analogico()");
        sb.AppendLine("    local op = ps2.opcoes()");
        sb.AppendLine("    local inv = Controles.inverter_y or (op and op.cam_inverter)");
        sb.AppendLine("    local dz, ex = Controles.zona_morta, Controles.curva_exp");
        sb.AppendLine("    lx = ps2.curva_analogico(lx, dz, ex)");
        sb.AppendLine("    ly = ps2.curva_analogico(ly, dz, ex)");
        sb.AppendLine("    rx = ps2.curva_analogico(rx, dz, ex)");
        sb.AppendLine("    ry = ps2.curva_analogico(inv and -ry or ry, dz, ex)");
        sb.AppendLine("    return lx, ly, rx, ry");
        sb.AppendLine("end");
        sb.AppendLine();
        sb.AppendLine("return Controles");
        return sb.ToString();
    }

    /// <summary>Exporta <c>controles_ps2.lua</c> para a pasta <c>scripts/</c> do projeto PS2.</summary>
    public static string ExportarParaProjeto(string projectDir, bool inverterY = false, float expoenteCurva = 1.6f)
    {
        ControlsFile cfg = Carregar(projectDir);
        List<string> erros = Validar(cfg);
        if (erros.Count > 0)
            throw new InvalidDataException("controls.json inválido para PS2: " + string.Join(" ", erros));
        string scriptsDir = Path.Combine(projectDir, "scripts");
        Directory.CreateDirectory(scriptsDir);
        string outFile = Path.Combine(scriptsDir, "controles_ps2.lua");
        File.WriteAllText(outFile, GerarLua(cfg, inverterY, expoenteCurva), new UTF8Encoding(false));
        return outFile;
    }
}
